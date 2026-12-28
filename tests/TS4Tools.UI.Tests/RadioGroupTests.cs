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
/// Avalonia 12.2 keeps the radio buttons that have a group name and are in no window in one list for the whole
/// process (<c>RadioButtonGroupManager.s_default</c>). A check of one button reads every button of that list and
/// unchecks the ones that are checked. Two intermittent failures of the UI tests came from it (seen in CI on
/// 2026-12-28):
/// <list type="bullet">
/// <item>A button of the list belonged to a headless session that was still alive. The read threw "The calling
/// thread cannot access this object because a different thread owns it" in the constructor of the toolbar
/// (BrowserListRebuildTests). The test classes run one at a time, and it was not found which session was still
/// alive.</item>
/// <item>A button of the list belonged to a toolbar whose session had ended. The new toolbar unchecked it, and the
/// older toolbar stored "Auto: Off" in the settings that all tests share. A later test got no preview
/// (ClipboardFailureTests).</item>
/// </list>
/// <para>
/// The first test here covers the list through the second failure, which needs no two sessions that are alive at
/// the same time. A test with two such sessions was not stable.
/// </para>
/// <para>
/// A radio button with no group name that is in no window still goes through the same process-wide manager when
/// it is checked. The manager then looks only at the buttons of the same parent, but its guard against re-entry is
/// one field for all threads. So a test that changes the choice puts the toolbar in a window first: a button in a
/// window uses the manager of that window.
/// </para>
/// <para>
/// Each toolbar here has a settings service of its own, because a toolbar stores and saves the Auto choice at each
/// change.
/// </para>
/// </remarks>
public sealed partial class RadioGroupTests
{
    [Fact]
    public async Task ANewToolbar_DoesNotChangeTheSettingsOfAnOlderToolbarThatIsInNoWindow()
    {
        var olderSettings = new AppSettings { AutoDisplayMode = 2 };
        ControlPanelToolbar? older = null;
        await HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(
            () => older = new ControlPanelToolbar(OwnService(olderSettings)));

        // The UI thread of the older toolbar ended, so a read of its buttons from another thread does not throw.
        await HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var newer = new ControlPanelToolbar(OwnService(new AppSettings { AutoDisplayMode = 2 }));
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
            var toolbar = new ControlPanelToolbar(OwnService(settings));

            // In a window, the buttons use the radio group manager of that window (see the remarks of the class).
            var window = new Window { Content = toolbar };
            window.Show();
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
            window.Close();
        });

    [Fact]
    public void NoViewAndNoCodeOfTheApplication_GivesAControlAGroupName()
    {
        var root = Path.Combine(RepositoryRoot(), "src", "TS4Tools.UI");
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".axaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .Where(f => !InBuildOutput(Path.GetRelativePath(root, f)))
            .ToList();
        files.Should().Contain(f => f.EndsWith("ControlPanelToolbar.axaml", StringComparison.Ordinal));
        files.Should().Contain(f => f.EndsWith("ControlPanelToolbar.axaml.cs", StringComparison.Ordinal));

        var withGroupName = files
            .Where(f => GroupNameUse().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();

        withGroupName.Should().BeEmpty(
            "a group name puts radio buttons (and radio menu items) that are in no window into one list for the whole "
            + "process; put the buttons of one group into a parent of their own, with no GroupName");
    }

    [Theory]
    [InlineData("<RadioButton GroupName=\"A\" />", true)]
    [InlineData("<RadioButton GroupName = \"A\" />", true)]
    [InlineData("<Setter Property=\"GroupName\" Value=\"A\" />", true)]
    [InlineData("<RadioButton.GroupName>A</RadioButton.GroupName>", true)]
    [InlineData("new RadioButton { GroupName = \"A\" }", true)]
    [InlineData("radio.GroupName = name;", true)]
    [InlineData("radio.SetValue(RadioButton.GroupNameProperty, name);", true)]
    [InlineData("<!-- The radio buttons have no GroupName: one group for each parent. -->", false)]
    [InlineData("<RadioButton Content=\"Off\" />", false)]
    public void TheSearchForAGroupName_FindsEachFormThatSetsIt(string text, bool found) =>
        GroupNameUse().IsMatch(text).Should().Be(found);

    /// <summary>
    /// The forms that set a group name: an attribute or an assignment (<c>GroupName=</c>), a style setter, a
    /// property element, and the property object in code. A comment that only names the property does not match.
    /// </summary>
    [GeneratedRegex(@"\bGroupName\s*=(?!=)|Property\s*=\s*""GroupName""|\.GroupName\s*>|\bGroupNameProperty\b")]
    private static partial Regex GroupNameUse();

    private static bool InBuildOutput(string relativePath)
    {
        var first = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        return first is "bin" or "obj";
    }

    /// <summary>A settings service of one test, over a file in the temp settings folder of the test process.</summary>
    private static SettingsService OwnService(AppSettings settings) => SettingsService.CreateForTesting(
        Path.Combine(TestAssemblySetup.SettingsFolder, "radio-" + Guid.NewGuid().ToString("N"), "settings.json"),
        settings);

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("TS4Tools.sln was not found above the test folder.");
    }
}
