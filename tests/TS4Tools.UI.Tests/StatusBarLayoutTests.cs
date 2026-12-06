using Avalonia;
using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views;
using TS4Tools.UI.Views.Controls;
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
                // The command has nothing to wait for here (no package is open). If that changes one day, fail with
                // a message: a wait on this thread, which runs the dispatcher, would never end.
                var created = viewModel.NewPackageCommand.ExecuteAsync(null);
                created.IsCompleted.Should().BeTrue("New Package with no open package ends without a wait");
                created.GetAwaiter().GetResult();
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

    /// <summary>The text that <paramref name="block"/> draws on its first line, with the ellipsis of a trim.</summary>
    private static string ShownText(TextBlock block) =>
        string.Concat(block.TextLayout.TextLines[0].TextRuns.Select(run => run.Text.ToString()));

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
    /// A status that grows while the path is already cut: the path must give way again. The side with the status
    /// asks for the same width as before in the width that it has (it fills it both times), so only its need tells
    /// the panel that the split is out of date.
    /// </summary>
    [Fact]
    public Task StatusThatGrows_WhileThePathIsCut_MakesThePathGiveWayAgain() =>
        WithWindowAsync(1270, IssueStatus, new string('x', 105), (window, status, path) =>
        {
            var before = path.Bounds.Width;
            before.Should().BeLessThan(NeededWidth(path), "the path is cut already");
            before.Should().BeGreaterThan(200, "and it is above its minimum, so it can give more");

            ((MainWindowViewModel)window.DataContext!).StatusMessage = IssueStatus + " and some more";
            window.UpdateLayout();

            status.Bounds.Width.Should().BeGreaterThanOrEqualTo(NeededWidth(status) - 0.5, "the status is not trimmed");
            path.Bounds.Width.Should().BeLessThan(before, "the path gave way again");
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
        WithWindowAsync(500, LongStatus, LongPath, (window, status, path) =>
        {
            NeededWidth(status).Should().BeGreaterThan(status.Bounds.Width, "the status really does not fit");
            ToolTip.GetTip(status).Should().Be(LongStatus);
            ToolTip.GetTip(path).Should().Be(LongPath);

            // The path stops at its minimum, and the status gets the rest: the bar (500 less 8 of padding at each
            // side), less the path, less the count with its margin of 16 at each side.
            path.Bounds.Width.Should().BeApproximately(160, 1);
            var count = window.FindControl<TextBlock>("ResourceCountTextBlock")!;
            status.Bounds.Width.Should().BeApproximately(500 - 16 - 160 - (count.Bounds.Width + 32), 2);
            status.Bounds.Width.Should().BeGreaterThan(100);

            ShownText(status).Should().EndWith("…", "the cut is marked").And.StartWith("Hex editor changes");
            ShownText(path).Should().StartWith("…");
        });

    [Fact]
    public Task TrimmedPath_ShowsItsEnd_WithTheEllipsisAtTheStart() =>
        WithWindowAsync(1270, IssueStatus, new string('x', 100) + "/file.package", (_, _, path) =>
        {
            path.Bounds.Width.Should().BeLessThan(NeededWidth(path));
            ShownText(path).Should().StartWith("…").And.EndWith("/file.package");

            // The cut text is narrower than the width of the path by less than one character. It is at the right
            // side of that width, so the file name ends at the edge of the window.
            var line = path.TextLayout.TextLines[0];
            (line.Start + line.Width).Should().BeApproximately(path.Bounds.Width, 1);
        });

    [Fact]
    public Task EmptyStatus_HasNoTooltip() =>
        WithWindowAsync(1270, "", LongPath, (_, status, _) =>
        {
            ToolTip.GetTip(status).Should().BeNull();
        });

    // The panel alone, with two elements that ask for a known width (300 and 400) and accept a narrower arrange, as a
    // text with trimming does. The theory below proves the arithmetic of the split. It does not prove that the panel
    // measures its children in the right way: Panel_AChildThatNeedsMore_... and the window test
    // StatusThatGrows_... do that.

    private sealed class Elastic(double wanted) : Control
    {
        public double Wanted
        {
            get;
            set
            {
                field = value;
                InvalidateMeasure();
            }
        } = wanted;

        protected override Size MeasureOverride(Size availableSize) => new(Math.Min(Wanted, availableSize.Width), 20);
    }

    /// <summary>
    /// The need of a child grows while the child fills its width already. In the width that it has, the child asks
    /// for the same size before and after, so a panel that measured its children in those widths would not be
    /// measured again, and the split would stay as it was.
    /// </summary>
    [Fact]
    public Task Panel_AChildThatNeedsMore_WhileItFillsItsWidth_GetsTheWidthFromTheTrailingChild() =>
        PreviewLayoutTests.InSessionAsync(() =>
        {
            var leading = new Elastic(400);
            var trailing = new Elastic(400);
            var panel = new StatusBarPanel { Children = { leading, trailing } };
            var window = new Window { Width = 600, Height = 100, Content = panel };
            try
            {
                window.Show();
                window.UpdateLayout();
                var width = panel.Bounds.Width;
                width.Should().BeInRange(590, 800, "both children do not fit, and the trailing one is above its minimum");
                leading.Bounds.Width.Should().Be(400);
                trailing.Bounds.Width.Should().Be(width - 400);

                leading.Wanted = 430;
                window.UpdateLayout();

                leading.Bounds.Width.Should().Be(430);
                trailing.Bounds.Width.Should().Be(width - 430);
            }
            finally
            {
                window.Close();
            }
        });

    private static (Rect Leading, Rect Trailing) Arrange(double width, double minTrailingWidth = 160)
    {
        var leading = new Elastic(300);
        var trailing = new Elastic(400);
        var panel = new StatusBarPanel { MinTrailingWidth = minTrailingWidth, Children = { leading, trailing } };
        panel.Measure(new Size(width, 20));
        panel.Arrange(new Rect(0, 0, width, 20));
        return (leading.Bounds, trailing.Bounds);
    }

    [Theory]
    // Both fit: the trailing element has its width at the right edge, and the leading one has all the rest.
    [InlineData(1000, 0, 600, 600, 400)]
    [InlineData(700, 0, 300, 300, 400)]
    // The trailing element gives way first, and the leading one keeps the 300 that it needs.
    [InlineData(600, 0, 300, 300, 300)]
    [InlineData(460, 0, 300, 300, 160)]
    // At its minimum the trailing element stops, and the leading one gives way.
    [InlineData(400, 0, 240, 240, 160)]
    [InlineData(200, 0, 40, 40, 160)]
    // Less room than the minimum: the trailing element gets what there is and stays inside the panel.
    [InlineData(100, 0, 0, 0, 100)]
    public Task Panel_GivesTheWidthInTheOrderOfTheRules(
        double width, double leadingX, double leadingWidth, double trailingX, double trailingWidth) =>
        PreviewLayoutTests.InSessionAsync(() =>
        {
            var (leading, trailing) = Arrange(width);

            leading.X.Should().Be(leadingX);
            leading.Width.Should().Be(leadingWidth);
            trailing.X.Should().Be(trailingX);
            trailing.Width.Should().Be(trailingWidth);
        });

    [Fact]
    public Task Panel_WithAThirdChild_Throws() =>
        PreviewLayoutTests.InSessionAsync(() =>
        {
            var panel = new StatusBarPanel { Children = { new Border(), new Border(), new Border() } };

            var measure = () => panel.Measure(new Size(100, 20));

            measure.Should().Throw<InvalidOperationException>("a third child would never be shown");
        });

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public Task Panel_RefusesAMinimumThatIsNotAWidth(double width) =>
        PreviewLayoutTests.InSessionAsync(() =>
        {
            var set = () => new StatusBarPanel { MinTrailingWidth = width };

            set.Should().Throw<ArgumentException>();
        });
}
