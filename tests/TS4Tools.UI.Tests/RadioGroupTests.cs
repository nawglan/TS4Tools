// Source: legacy_references/Sims4Tools/s4pe/ControlPanel/ControlPanel.cs lines 286-305 (the Auto radio buttons
// rbOff, rbHex and rbPreview). Legacy has no counterpart for these tests: WinForms groups radio buttons by their
// parent, and it has no list of radio buttons that all windows of the process share.

using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Views.Controls;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The radio buttons of the application have no <c>GroupName</c>, so that they are one group for each parent.
/// </summary>
/// <remarks>
/// Avalonia keeps the radio buttons that have a group name and are in no window yet in one list for the whole
/// process (<c>RadioButtonGroupManager.s_default</c>). A check of one button reads every button of the list. When a
/// button of the list belongs to another UI thread that is still alive, that read throws "The calling thread cannot
/// access this object because a different thread owns it". The tests of this project run several UI threads at the
/// same time, so the window tests failed now and then (seen in CI on 2026-12-28 in BrowserListRebuildTests).
/// <para>
/// The same list did a second thing. A new toolbar that checked its button unchecked the same button of an older
/// toolbar that was in no window and whose UI thread had ended. The older toolbar then stored "Auto: Off" in the
/// settings that all tests share, and a later test got no preview (seen in the same CI run in
/// ClipboardFailureTests).
/// </para>
/// <para>
/// Both faults have the one cause, and the test of the second fault covers it: that test needs no two UI threads
/// that are alive at the same time, which a single test cannot hold in a stable way.
/// </para>
/// <para>
/// The tests here give each toolbar its own settings, because a toolbar stores the Auto choice in its settings at
/// each change.
/// </para>
/// </remarks>
public sealed partial class RadioGroupTests
{
    [Fact]
    public async Task ANewToolbar_DoesNotChangeTheSettingsOfAnOlderToolbarThatIsInNoWindow()
    {
        var olderSettings = new AppSettings { AutoDisplayMode = 2 };
        ControlPanelToolbar? older = null;
        await HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() => older = new ControlPanelToolbar(olderSettings));

        // The UI thread of the older toolbar ended, so a read of its buttons from another thread does not throw.
        await HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var newer = new ControlPanelToolbar(new AppSettings { AutoDisplayMode = 2 });
            newer.AutoChoice.Should().Be(2);
        });

        olderSettings.AutoDisplayMode.Should().Be(2, "the new toolbar must not uncheck the button of the older one");
        GC.KeepAlive(older);
    }

    [Fact]
    public Task TheAutoButtonsOfAToolbar_AreOneGroup() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var settings = new AppSettings { AutoDisplayMode = 0 };
            var toolbar = new ControlPanelToolbar(settings);
            var off = toolbar.FindControl<RadioButton>("AutoOffRadio")!;
            var hex = toolbar.FindControl<RadioButton>("AutoHexRadio")!;
            var preview = toolbar.FindControl<RadioButton>("AutoPreviewRadio")!;

            hex.IsChecked = true;
            (off.IsChecked, hex.IsChecked, preview.IsChecked).Should().Be((false, true, false));
            toolbar.AutoChoice.Should().Be(1);

            preview.IsChecked = true;
            (off.IsChecked, hex.IsChecked, preview.IsChecked).Should().Be((false, false, true));
            toolbar.AutoChoice.Should().Be(2);

            settings.AutoDisplayMode.Should().Be(2, "the toolbar stores the choice at each change");

            toolbar.AutoChoice = 0;
            (off.IsChecked, hex.IsChecked, preview.IsChecked).Should().Be((true, false, false));
            settings.AutoDisplayMode.Should().Be(0);
        });

    [Fact]
    public void NoViewOfTheApplication_GivesARadioButtonAGroupName()
    {
        var views = Path.Combine(RepositoryRoot(), "src", "TS4Tools.UI");
        var files = Directory.EnumerateFiles(views, "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        files.Should().NotBeEmpty();

        var withGroupName = files
            .Where(f => GroupNameAttribute().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(views, f))
            .ToList();

        withGroupName.Should().BeEmpty(
            "a group name puts radio buttons that are in no window into one list for the whole process; put the "
            + "buttons of one group into a parent of their own, with no GroupName");
    }

    [GeneratedRegex(@"\bGroupName\s*=")]
    private static partial Regex GroupNameAttribute();

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("TS4Tools.sln was not found above the test folder.");
    }
}
