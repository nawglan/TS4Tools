using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using TS4Tools.UI.Views.Dialogs;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="HashCalculatorWindow"/>: the row "CLIP IID" shows the instance that the game gives a clip of
/// the typed name, and no label says that FNV-24 is a clip hash.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Tools/FNVHashDialog.cs lines 38-44. Planned difference from legacy:
/// legacy shows <c>FNV64CLIP.GetHash</c> in its field "CLIP IID". The game does not use that rule (see
/// <c>ClipInstanceRealDataTests</c> in TS4Tools.Wrappers.Tests).
/// </remarks>
public sealed class HashCalculatorWindowTests
{
    private static readonly string[] ResultNames =
    [
        "Fnv32Result", "Fnv32HexResult", "Fnv64Result", "Fnv64HexResult", "ClipIidResult", "Fnv24Result", "Fnv24HexResult"
    ];

    private static Task WithWindowAsync(Action<HashCalculatorWindow> test) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var window = new HashCalculatorWindow();
            try
            {
                window.Show();
                test(window);
            }
            finally
            {
                window.Close();
            }
        });

    private static string? Result(HashCalculatorWindow window, string name) =>
        window.FindControl<SelectableTextBlock>(name)!.Text;

    /// <summary>The text of each result row, from the top.</summary>
    private static List<string?> Rows(HashCalculatorWindow window) =>
        [.. ResultNames.Select(name => Result(window, name))];

    private static void Type(HashCalculatorWindow window, string text)
    {
        window.FindControl<TextBox>("InputTextBox")!.Text = text;
        // The text box raises TextChanged from the dispatcher, not from the setter.
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>
    /// The names are clips of the game, each with its instance there. The comment of a row gives the value of legacy
    /// (<c>FNV64CLIP.GetHash</c>) where it is another value. This test does not hold the legacy values:
    /// <c>ResourceOpsTests.ResourceDetails_ClipIid_IsTheInstanceOfTheClipInTheGame</c> does, for the same names.
    /// </summary>
    [Theory]
    [InlineData("a_motive_bladder_idle_dance_x", "0x2200D68D84C323C0")]
    [InlineData("c_motive_bladder_idle_dance_x", "0x777E318A4D1876B2")] // legacy: 0xA100D68D84C323C0
    [InlineData("a_react_dislike_handsOnFace_seated_x", "0xD2C0CED507689BE1")] // legacy: 0x52C0CED507689BE1
    public Task ClipIid_IsTheInstanceOfTheClipInTheGame(string name, string instance) => WithWindowAsync(window =>
    {
        Type(window, name);
        Result(window, "ClipIidResult").Should().Be(instance);
        Result(window, "Fnv64HexResult").Should().Be(instance, "the game stores a clip under FNV-64 of its name");

        // Each row is the hash of the lower-case text, so the upper-case name gives the same rows.
        var rows = Rows(window);
        Type(window, name.ToUpperInvariant());
        Result(window, "ClipIidResult").Should().Be(instance);
        Rows(window).Should().Equal(rows);
    });

    [Fact]
    public Task ClipIid_IsEmpty_WhenTheInputIsEmpty() => WithWindowAsync(window =>
    {
        Type(window, "a_idle_x");
        Result(window, "ClipIidResult").Should().NotBeNullOrEmpty();

        Type(window, string.Empty);
        Rows(window).Should().OnlyContain(text => text == string.Empty);
    });

    /// <summary>
    /// FNV-24 is not a clip hash in s4pe (its dialog has the fields "FNV24" and "CLIP IID"). The window has no check
    /// box: an option for letter case can do nothing, because each row is the hash of the lower-case text.
    /// </summary>
    [Fact]
    public Task Labels_NameTheClipRowOnly_AsAClipValue() => WithWindowAsync(window =>
    {
        window.UpdateLayout();
        window.GetVisualDescendants().OfType<CheckBox>().Should().BeEmpty();
        var labels = window.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => block is not SelectableTextBlock)
            .Select(block => block.Text ?? string.Empty)
            .ToList();

        labels.Should().Contain(["CLIP IID (hex):", "FNV-24:", "FNV-24 (hex):"]);
        labels.Where(label => label.Contains("CLIP", StringComparison.OrdinalIgnoreCase)).Should().Equal("CLIP IID (hex):");
    });
}
