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
/// process (<c>RadioButtonGroupManager.s_default</c>). The list holds weak references, so a button of an earlier test
/// stays in it until the garbage collector takes the button. A check of one button reads every button of that list
/// and unchecks the ones that are checked.
/// <para>
/// A headless session runs on a worker of the thread pool (<c>HeadlessUnitTestSession.StartNew</c>), and a control
/// belongs for good to the thread that made it (<c>Dispatcher.CheckAccess</c> compares threads). The test classes run
/// one at a time, but a later session can get another worker. Two intermittent failures of the UI tests came from
/// that (seen in CI on 2026-12-28):
/// </para>
/// <list type="bullet">
/// <item>The later session ran on another worker than the session of the older button. The read threw "The calling
/// thread cannot access this object because a different thread owns it" in the constructor of the toolbar
/// (BrowserListRebuildTests).</item>
/// <item>The later session ran on the same worker. The new toolbar unchecked the older button, and the older
/// toolbar stored "Auto: Off" in the settings that all tests share. A later test got no preview
/// (ClipboardFailureTests).</item>
/// </list>
/// <para>
/// The first test here fails in both cases when a toolbar has a group name: by the exception, or by its assertion.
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

        // The older toolbar is alive and in no window. With a group name, the check below reads its buttons: that
        // throws when this session runs on another thread, and unchecks the older button when it runs on the same.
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
            .Select(f => Path.GetRelativePath(root, f))
            .Where(f => SetsAGroupName(f, File.ReadAllText(Path.Combine(root, f))))
            .ToList();

        withGroupName.Should().BeEmpty(
            "a group name puts radio buttons that are in no window into one list for the whole process; put the "
            + "buttons of one group into a parent of their own, with no GroupName. A MenuItem with a GroupName has "
            + "no such list (its menu keeps the group), but this search cannot tell it from a radio button: for a "
            + "radio menu item, make the search skip it");
    }

    [Theory]
    [InlineData("View.axaml", "<RadioButton GroupName=\"A\" />", true)]
    [InlineData("View.axaml", "<RadioButton GroupName = \"A\" />", true)]
    [InlineData("View.axaml", "<Setter Property=\"GroupName\" Value=\"A\" />", true)]
    [InlineData("View.axaml", "<Setter Property=\"RadioButton.GroupName\" Value=\"A\" />", true)]
    [InlineData("View.axaml", "<Setter Property=\"(RadioButton.GroupName)\" Value=\"A\" />", true)]
    [InlineData("View.axaml", "<Setter Property='GroupName' Value='A' />", true)]
    [InlineData("View.axaml", "<RadioButton.GroupName>A</RadioButton.GroupName>", true)]
    [InlineData("View.axaml", "<!-- The radio buttons have no GroupName: one group for each parent. -->", false)]
    [InlineData("View.axaml", "<RadioButton Content=\"Off\" />", false)]
    [InlineData("View.axaml", "<TextBlock Text=\"{Binding GroupName}\" />", false)]
    [InlineData("View.axaml.cs", "var radio = new RadioButton { GroupName = \"A\" };", true)]
    [InlineData("View.axaml.cs", "RadioButton radio = Make(); radio.GroupName = name;", true)]
    [InlineData("View.axaml.cs", "radio.SetValue(RadioButton.GroupNameProperty, name);", true)]
    [InlineData("View.axaml.cs", "RadioButton radio = Make(); if (radio.GroupName == name) return;", false)]
    [InlineData("View.axaml.cs", "AutoOffRadio.GroupName = \"Auto\";", true)]
    [InlineData("View.axaml.cs", "AutoOffRadio.GroupName ??= \"Auto\";", true)]
    [InlineData("View.axaml.cs", "AutoOffRadio.SetValue(GroupNameProperty, name);", true)]
    [InlineData("View.axaml.cs", "if (AutoOffRadio.GroupName == name) return;", false)]
    [InlineData("Views/MainWindow.Shell.cs", "ControlPanel.AutoOffRadio.GroupName = \"Auto\";", true)]
    [InlineData("Views\\Controls\\Helper.cs", "AutoOffRadio.GroupName = \"Auto\";", true)]
    [InlineData("ViewModels/Views.cs", "GroupName = entry.Group;", false)]
    [InlineData("View.axaml", "<Setter Property=\"local:MyRadio.GroupName\" Value=\"A\" />", true)]
    [InlineData("Helper.cs", "RadioButton radio = Make(); radio.GroupName ??= name;", true)]
    [InlineData("RowViewModel.cs", "public string GroupName => $\"0x{Group:X8}\";", false)]
    [InlineData("RowViewModel.cs", "GroupName = entry.Group;", false)]
    public void TheSearchForAGroupName_FindsEachFormThatSetsIt(string fileName, string text, bool found) =>
        SetsAGroupName(fileName, text).Should().Be(found);

    /// <summary>
    /// Whether the text of a file gives a control a group name. In a view (.axaml) that is an attribute, a style
    /// setter (also with the owner type, and in parentheses) or a property element. In code it is an assignment
    /// (<c>=</c> or <c>??=</c>) or the property object. The code of a view always counts: a file .axaml.cs, and
    /// each C# file below a folder <c>Views</c> (a view can have more partial files, for example
    /// MainWindow.Shell.cs). Such code reaches its radio buttons through their names, and the type of those fields
    /// is only in the generated file. Other code counts only in a file that names <c>RadioButton</c>: a view model
    /// can have a property <c>GroupName</c> of its own (the group of a resource key). A comment that only names
    /// the property, a comparison and a binding do not count.
    /// </summary>
    /// <param name="relativePath">The path of the file below the folder of the UI project.</param>
    /// <param name="text">The text of the file.</param>
    private static bool SetsAGroupName(string relativePath, string text)
    {
        if (relativePath.EndsWith(".axaml", StringComparison.Ordinal))
            return GroupNameInAView().IsMatch(text);
        var folders = relativePath.Split('/', '\\')[..^1];
        if (relativePath.EndsWith(".axaml.cs", StringComparison.Ordinal) || folders.Contains("Views"))
            return GroupNameInCode().IsMatch(text);
        return RadioButtonName().IsMatch(text) && GroupNameInCode().IsMatch(text);
    }

    [GeneratedRegex(@"\bGroupName\s*=(?![=>])|Property\s*=\s*[""']\(?(?:\w+:)?(?:\w+\.)?GroupName\)?[""']|\.GroupName\s*>")]
    private static partial Regex GroupNameInAView();

    [GeneratedRegex(@"\bGroupName\s*(?:\?\?)?=(?![=>])|\bGroupNameProperty\b")]
    private static partial Regex GroupNameInCode();

    [GeneratedRegex(@"\bRadioButton\b")]
    private static partial Regex RadioButtonName();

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
