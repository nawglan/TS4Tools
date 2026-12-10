// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it tests the clip picker of the state machine editor, which legacy does not have.

using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>Tests for <see cref="AsmClipPickerViewModel"/>: the list of known clips, where a typed name is, and what can be accepted.</summary>
public sealed class AsmClipPickerViewModelTests
{
    private static ulong Id(string name) => FnvHash.Fnv64Lower(name);

    private static readonly AsmClipIndex Clips = new(
        [Id("a_wave_x"), Id("c_wave_x")],
        new Dictionary<ulong, string> { [Id("a_game_x")] = "EP01" });

    [Fact]
    public void Matches_FilterTheKnownClips()
    {
        var picker = new AsmClipPickerViewModel(["c_wave_x", "a_wave_x", "A_Bow_x", "a_wave_x", "c_WAVE_x"], Clips, null);

        // In the order of their names, each name one time.
        picker.Matches.Should().Equal("A_Bow_x", "a_wave_x", "c_wave_x");

        var changed = new List<string?>();
        picker.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        picker.Search = "WAVE";
        picker.Matches.Should().Equal("a_wave_x", "c_wave_x");
        changed.Should().Contain(nameof(picker.Matches));

        picker.Search = "nothing";
        picker.Matches.Should().BeEmpty();
    }

    [Fact]
    public void FoundText_SaysWhereATypedNameIs()
    {
        var picker = new AsmClipPickerViewModel([], Clips, "a_wave_x");
        picker.Typed.Should().Be("a_wave_x");
        picker.FoundText.Should().Be("in this package");

        var changed = new List<string?>();
        picker.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        picker.Typed = "a_game_x";
        picker.FoundText.Should().Be("in the game: EP01");
        changed.Should().Contain([nameof(picker.FoundText), nameof(picker.CanAccept)]);

        // A name that is found nowhere can still be used.
        picker.Typed = "a_new_x";
        picker.FoundText.Should().Be("not found in this package or in the game");

        // Without the clips of the game (the scan runs, or no game was found), the text does not say "not in the game".
        var unchecked_ = new AsmClipPickerViewModel([], Clips.WithGame(null), picker.Typed);
        unchecked_.FoundText.Should().Be("not in this package (the game is not checked)");
        picker.CanAccept.Should().BeTrue();
    }

    [Fact]
    public void ANameThatIsNotValid_CannotBeAccepted()
    {
        var picker = new AsmClipPickerViewModel([], Clips, null);
        picker.Typed.Should().BeEmpty();
        picker.FoundText.Should().Be("not a valid clip name");
        picker.CanAccept.Should().BeFalse();

        foreach (var name in new[] { "a wave", "a,b", "clip=x", "a(b)", "\"a\"", " a_wave_x" })
        {
            picker.Typed = name;
            picker.FoundText.Should().Be("not a valid clip name", name);
            picker.CanAccept.Should().BeFalse(name);
        }

        picker.Typed = "a_wave_x";
        picker.CanAccept.Should().BeTrue();
    }
}
