using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The status bar of the main window keeps a long status readable (issue #251): the path of the package gives way
/// first, and a status that still does not fit is trimmed with an ellipsis and has a tooltip with the full text.
/// Tested on the real <see cref="MainWindow"/> in a headless session with real text measuring (Skia).
/// </summary>
/// <remarks>
/// No legacy counterpart: s4pe has no status bar for these texts. It only has the progress label lbProgress
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 107, 1985, 2056, 2064).
/// </remarks>
public sealed class StatusBarLayoutTests
{
    private const string LongStatus =
        "Hex editor changes not applied. Package is read-only. The edited data was kept: /home/user/.local/share/TS4Tools/kept/0333406C_00000000_0123456789ABCDEF.bin";

    private const string IssueStatus = "Hex editor changes not applied. Package is read-only. The edited data was kept: ~/kept/edit.bin";

    private const string LongPath =
        "/mnt/games/The Sims 4/Mods/Creators/Some Creator Name/Hair Collection Of The Year/Hair Collection Of The Year.package";

    private static Task WithWindowAsync(double width, string status, string path, Action<MainWindow, TextBlock, TextBlock> test) =>
        PreviewLayoutTests.InSessionAsync(() =>
        {
            var settings = new AppSettings
            {
                AutoCheckForUpdates = false,
                LayoutVersion = MainWindow.CurrentLayoutVersion,
                WindowState = WindowPlacement.Normal,
                WindowWidth = (int)width,
                WindowHeight = 800
            };
            var dialogs = new FakeDialogService();
            dialogs.SaveAnswers.Enqueue(SavePromptResult.DontSave); // a new package is dirty: closing the window asks
            var viewModel = new MainWindowViewModel(new MockFileSystemService(), dialogs, _ => null)
            {
                ShellSettings = settings,
                ResourceOpsDialogs = new FakeResourceOpsDialogService()
            };
            var window = new MainWindow(viewModel);
            try
            {
                window.Show();
                viewModel.NewPackageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
                viewModel.PackagePath = path;
                viewModel.StatusMessage = status;
                window.UpdateLayout();
                test(window, window.FindControl<TextBlock>("StatusTextBlock")!, window.FindControl<TextBlock>("PackagePathTextBlock")!);
            }
            finally
            {
                window.Close();
            }
        });

    /// <summary>The width that <paramref name="block"/> needs for its whole text, on one line.</summary>
    private static double NeededWidth(TextBlock block)
    {
        var probe = new TextBlock
        {
            Text = block.Text,
            FontSize = block.FontSize,
            FontFamily = block.FontFamily,
            FontWeight = block.FontWeight,
            FontStyle = block.FontStyle
        };
        probe.Measure(Size.Infinity);
        return probe.DesiredSize.Width;
    }

    [Fact]
    public Task LongStatus_WithLongPath_KeepsTheWholeStatus_AndTheSideThatGivesWayIsThePath() =>
        WithWindowAsync(1270, IssueStatus, new string('x', 105), (_, status, path) =>
        {
            status.Bounds.Width.Should().BeGreaterThanOrEqualTo(NeededWidth(status) - 0.5, "the status is not trimmed");
            path.Bounds.Width.Should().BeLessThan(NeededWidth(path), "the path gave way");
            path.Bounds.Width.Should().BeGreaterThan(0);
        });

    [Fact]
    public Task ShortStatus_WithLongPath_GivesThePathTheWidthItNeeds() =>
        WithWindowAsync(1270, "Ready", LongPath, (_, status, path) =>
        {
            path.Bounds.Width.Should().BeApproximately(NeededWidth(path), 1);
            status.Bounds.Width.Should().BeGreaterThanOrEqualTo(NeededWidth(status) - 0.5);
        });

    [Fact]
    public Task PathIsAtTheRightEdge_WhenEverythingFits() =>
        WithWindowAsync(1270, "Ready", "/a/b.package", (window, _, path) =>
        {
            var right = path.TranslatePoint(new Point(path.Bounds.Width, 0), window)!.Value.X;
            right.Should().BeApproximately(window.Bounds.Width - 8, 2);
            path.Bounds.Width.Should().BeApproximately(NeededWidth(path), 1);
        });

    /// <summary>
    /// As in the layout before issue #251: the count is next to the path, not next to the status. The side that holds
    /// the status gets all the width that the path does not need.
    /// </summary>
    [Fact]
    public Task CountIsNextToThePath_WhenEverythingFits() =>
        WithWindowAsync(1270, "Ready", "/a/b.package", (window, status, path) =>
        {
            var count = window.FindControl<TextBlock>("ResourceCountTextBlock")!;
            var countRight = count.TranslatePoint(new Point(count.Bounds.Width, 0), window)!.Value.X;
            var pathLeft = path.TranslatePoint(new Point(0, 0), window)!.Value.X;
            (pathLeft - countRight).Should().BeApproximately(16, 1, "only the margin of the count is between the two");
            status.TranslatePoint(new Point(0, 0), window)!.Value.X.Should().BeApproximately(8, 1, "the status starts at the left edge");
        });

    [Fact]
    public Task StatusThatCannotFit_IsTrimmedWithAnEllipsis_AndTheTooltipHoldsTheFullText() =>
        WithWindowAsync(500, LongStatus, LongPath, (_, status, path) =>
        {
            NeededWidth(status).Should().BeGreaterThan(status.Bounds.Width, "the status really does not fit");
            status.TextTrimming.Should().NotBe(TextTrimming.None);
            ToolTip.GetTip(status).Should().Be(LongStatus);
            ToolTip.GetTip(path).Should().Be(LongPath);
            path.TextTrimming.Should().NotBe(TextTrimming.None);
            path.Bounds.Width.Should().BeGreaterThan(0);
        });

    [Fact]
    public Task TrimmedPath_ShowsItsEnd_WithTheEllipsisAtTheStart() =>
        WithWindowAsync(1270, IssueStatus, new string('x', 100) + "/file.package", (_, _, path) =>
        {
            path.Bounds.Width.Should().BeLessThan(NeededWidth(path));
            var line = path.TextLayout.TextLines[0];
            var shown = string.Concat(line.TextRuns.Select(run => run.Text.ToString()));
            shown.Should().StartWith("…").And.EndWith("/file.package");
        });

    [Fact]
    public Task EmptyStatus_HasNoTooltip() =>
        WithWindowAsync(1270, "", LongPath, (_, status, _) =>
        {
            ToolTip.GetTip(status).Should().BeNull();
        });
}
