using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The View menu items that show and hide the resource list, the preview panel and the bottom strip of the
/// main window (issue #128), tested on the real <see cref="MainWindow"/> in a headless session.
/// </summary>
/// <remarks>
/// No legacy counterpart: the s4pe panes are fixed SplitContainers
/// (legacy_references/Sims4Tools/s4pe/MainForm.Designer.cs lines 89-125).
/// </remarks>
public sealed class PaneVisibilityTests
{
    private const int BrowserWidth = 500;
    private const int BottomHeight = 150;

    private sealed class Shell
    {
        public Shell(AppSettings settings)
        {
            Settings = settings;
            ViewModel = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
            {
                ShellSettings = settings,
                ResourceOpsDialogs = new FakeResourceOpsDialogService(),
                // Closing the window must not write the user's settings file
                SaveSettingsAsync = () => Task.CompletedTask
            };
            Window = new MainWindow(ViewModel);
            Window.Show();
            Window.UpdateLayout();
        }

        public AppSettings Settings { get; }
        public MainWindowViewModel ViewModel { get; }
        public MainWindow Window { get; }

        public Grid Outer => Find<Grid>("OuterLayoutGrid");
        public Grid Main => Find<Grid>("MainLayoutGrid");
        public Control BrowserPane => Find<Control>("BrowserPane");
        public Control PreviewPane => Find<Control>("PreviewPane");
        public Control BottomPane => Find<Control>("BottomPane");
        public Control BrowserSplitter => Find<Control>("BrowserSplitter");
        public Control BottomSplitter => Find<Control>("BottomSplitter");
        public double BrowserColumnWidth => Main.ColumnDefinitions[0].ActualWidth;
        public double BottomRowHeight => Outer.RowDefinitions[2].ActualHeight;

        public T Find<T>(string name) where T : Control => Window.FindControl<T>(name)!;

        public void Layout() => Window.UpdateLayout();
    }

    /// <summary>Settings with saved splitter positions, a fixed window size and no start-up update check.</summary>
    private static AppSettings SavedLayout() => new()
    {
        AutoCheckForUpdates = false,
        LayoutVersion = MainWindow.CurrentLayoutVersion,
        WindowState = WindowPlacement.Normal,
        WindowWidth = 1200,
        WindowHeight = 800,
        Splitter1Position = BrowserWidth,
        Splitter2Position = BottomHeight
    };

    private static Task WithShellAsync(AppSettings settings, Action<Shell> test) => PreviewLayoutTests.InSessionAsync(() =>
    {
        var shell = new Shell(settings);
        try
        {
            test(shell);
        }
        finally
        {
            shell.Window.Close();
        }
    });

    [Fact]
    public Task AllPanesAreShownByDefault() => WithShellAsync(SavedLayout(), shell =>
    {
        shell.BrowserPane.IsVisible.Should().BeTrue();
        shell.PreviewPane.IsVisible.Should().BeTrue();
        shell.BottomPane.IsVisible.Should().BeTrue();
        shell.BrowserSplitter.IsVisible.Should().BeTrue();
        shell.BottomSplitter.IsVisible.Should().BeTrue();
        shell.BrowserColumnWidth.Should().Be(BrowserWidth);
        shell.BottomRowHeight.Should().Be(BottomHeight);
        shell.Find<MenuItem>("ShowResourceListMenuItem").IsChecked.Should().BeTrue();
        shell.Find<MenuItem>("ShowPreviewPanelMenuItem").IsChecked.Should().BeTrue();
        shell.Find<MenuItem>("ShowBottomPanelMenuItem").IsChecked.Should().BeTrue();
    });

    [Fact]
    public Task HidingTheResourceList_GivesItsSpaceToThePreview_AndShowingRestoresTheWidth() => WithShellAsync(SavedLayout(), shell =>
    {
        shell.ViewModel.ToggleResourceListCommand.Execute(null);
        shell.Layout();

        shell.BrowserPane.IsVisible.Should().BeFalse();
        shell.BrowserSplitter.IsVisible.Should().BeFalse();
        shell.PreviewPane.Bounds.Width.Should().Be(shell.Main.Bounds.Width);
        shell.Find<MenuItem>("ShowResourceListMenuItem").IsChecked.Should().BeFalse();

        shell.ViewModel.ToggleResourceListCommand.Execute(null);
        shell.Layout();

        shell.BrowserPane.IsVisible.Should().BeTrue();
        shell.BrowserSplitter.IsVisible.Should().BeTrue();
        shell.BrowserColumnWidth.Should().Be(BrowserWidth);
        shell.PreviewPane.Bounds.Width.Should().BeLessThan(shell.Main.Bounds.Width - BrowserWidth + 1);
    });

    [Fact]
    public Task HidingThePreviewPanel_GivesItsSpaceToTheResourceList_AndShowingRestoresTheWidth() => WithShellAsync(SavedLayout(), shell =>
    {
        shell.ViewModel.TogglePreviewPanelCommand.Execute(null);
        shell.Layout();

        shell.PreviewPane.IsVisible.Should().BeFalse();
        shell.BrowserSplitter.IsVisible.Should().BeFalse();
        shell.BrowserPane.Bounds.Width.Should().Be(shell.Main.Bounds.Width);
        shell.Find<MenuItem>("ShowPreviewPanelMenuItem").IsChecked.Should().BeFalse();

        shell.ViewModel.TogglePreviewPanelCommand.Execute(null);
        shell.Layout();

        shell.PreviewPane.IsVisible.Should().BeTrue();
        shell.BrowserSplitter.IsVisible.Should().BeTrue();
        shell.BrowserColumnWidth.Should().Be(BrowserWidth);
    });

    [Fact]
    public Task HidingTheBottomPanel_GivesItsSpaceToTheTopPanes_AndShowingRestoresTheHeight() => WithShellAsync(SavedLayout(), shell =>
    {
        shell.ViewModel.ToggleBottomPanelCommand.Execute(null);
        shell.Layout();

        shell.BottomPane.IsVisible.Should().BeFalse();
        shell.BottomSplitter.IsVisible.Should().BeFalse();
        shell.Main.Bounds.Height.Should().Be(shell.Outer.Bounds.Height);
        shell.Find<MenuItem>("ShowBottomPanelMenuItem").IsChecked.Should().BeFalse();

        shell.ViewModel.ToggleBottomPanelCommand.Execute(null);
        shell.Layout();

        shell.BottomPane.IsVisible.Should().BeTrue();
        shell.BottomSplitter.IsVisible.Should().BeTrue();
        shell.BottomRowHeight.Should().Be(BottomHeight);
    });

    [Fact]
    public Task HidingTheSecondTopPane_ShowsTheFirstAgain() => WithShellAsync(SavedLayout(), shell =>
    {
        shell.ViewModel.ShowResourceList = false;
        shell.ViewModel.ShowPreviewPanel = false;
        shell.Layout();

        shell.BrowserPane.IsVisible.Should().BeTrue();
        shell.PreviewPane.IsVisible.Should().BeFalse();
        shell.BrowserPane.Bounds.Width.Should().Be(shell.Main.Bounds.Width);

        shell.ViewModel.ShowPreviewPanel = true;
        shell.Layout();

        shell.BrowserColumnWidth.Should().Be(BrowserWidth, "the width from before either pane was hidden comes back");
    });

    [Fact]
    public Task StoringTheSettingsWithHiddenPanes_KeepsTheirSizes() => WithShellAsync(SavedLayout(), shell =>
    {
        shell.Main.ColumnDefinitions[0].Width = new GridLength(420); // as dragging the splitters does
        shell.Outer.RowDefinitions[2].Height = new GridLength(180);
        shell.Layout();
        shell.ViewModel.ShowPreviewPanel = false;
        shell.ViewModel.ShowBottomPanel = false;
        shell.Layout();

        shell.Window.StoreShellSettings();

        shell.Settings.Splitter1Position.Should().Be(420);
        shell.Settings.Splitter2Position.Should().Be(180);
        shell.Settings.ShowResourceList.Should().BeTrue();
        shell.Settings.ShowPreviewPanel.Should().BeFalse();
        shell.Settings.ShowBottomPanel.Should().BeFalse();
    });

    [Fact]
    public Task PanesHiddenInTheSettings_StartHidden_AndGetTheirSavedSizesWhenShown()
    {
        var settings = SavedLayout();
        settings.ShowResourceList = false;
        settings.ShowBottomPanel = false;

        return WithShellAsync(settings, shell =>
        {
            shell.BrowserPane.IsVisible.Should().BeFalse();
            shell.BottomPane.IsVisible.Should().BeFalse();
            shell.PreviewPane.Bounds.Width.Should().Be(shell.Main.Bounds.Width);
            shell.Main.Bounds.Height.Should().Be(shell.Outer.Bounds.Height);
            shell.Find<MenuItem>("ShowResourceListMenuItem").IsChecked.Should().BeFalse();
            shell.Find<MenuItem>("ShowBottomPanelMenuItem").IsChecked.Should().BeFalse();

            shell.Window.StoreShellSettings();
            shell.Settings.Splitter1Position.Should().Be(BrowserWidth, "a pane that was never shown keeps its saved size");
            shell.Settings.Splitter2Position.Should().Be(BottomHeight);

            shell.ViewModel.ShowResourceList = true;
            shell.ViewModel.ShowBottomPanel = true;
            shell.Layout();

            shell.BrowserColumnWidth.Should().Be(BrowserWidth);
            shell.BottomRowHeight.Should().Be(BottomHeight);
        });
    }
}
