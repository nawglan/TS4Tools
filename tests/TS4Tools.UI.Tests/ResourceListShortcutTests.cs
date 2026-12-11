using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The gestures of the Edit menu in the resource list of the real main window.
/// </summary>
/// <remarks>
/// The gestures are those of <see cref="MainWindowShortcuts"/>. Planned difference from legacy: in s4pe, Ctrl+C with
/// the focus in the list is "Copy ResourceKey" of the context menu of the list
/// (legacy_references/Sims4Tools/s4pe/MenuBarWidget/MenuBarWidget.Designer.cs lines 886-890), and Resource > Copy is
/// Ctrl+Shift+C (lines 414-419). Here Ctrl+C is Copy Resource: see the comment at the browser shortcuts of
/// <see cref="MainWindowShortcuts"/>.
/// </remarks>
public sealed class ResourceListShortcutTests
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3001);

    [Fact]
    public Task CtrlC_WithTheFocusInTheResourceList_RunsCopyResource() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
    {
        // The data grid has a copy of its own for Ctrl+C: it puts the text of the selected rows on the clipboard and
        // marks the key as handled, so the gesture of Edit > Copy Resource never ran from the list.
        var dialogs = new FakeDialogService();
        dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave);
        var clipboard = new FakeClipboardService();
        var viewModel = new MainWindowViewModel(new MockFileSystemService(), dialogs, _ => null)
        {
            ShellSettings = new AppSettings
            {
                AutoCheckForUpdates = false,
                LayoutVersion = MainWindow.CurrentLayoutVersion,
                WindowState = WindowPlacement.Normal,
                WindowWidth = 1270,
                WindowHeight = 800
            },
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ResourceOpsDialogs = new FakeResourceOpsDialogService(),
            Clipboard = clipboard
        };
        var window = new MainWindow(viewModel);
        try
        {
            window.Show();
            var package = DbpfPackage.CreateNew();
            package.AddResource(TextKey, "<I/>"u8.ToArray());
            await viewModel.AttachPackageAsync(package, "");
            viewModel.SelectedResource = viewModel.Resources.Single();
            await viewModel.PendingSelectionTask;
            window.UpdateLayout();
            var grid = window.FindControl<DataGrid>("ResourceGrid")!;
            grid.Focus().Should().BeTrue();

            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Dispatcher.UIThread.RunJobs();

            clipboard.Calls.Should().Equal(nameof(IClipboardService.SetResourcesAsync));
            clipboard.Resources.Should().NotBeNull("Ctrl+C in the list is Edit > Copy Resource");
            viewModel.StatusMessage.Should().StartWith("Copied resource");
        }
        finally
        {
            window.Close();
        }
    });
}
