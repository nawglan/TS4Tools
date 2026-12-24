using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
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

    private static Task WithWindowAsync(double width, string status, string path, Action<MainWindow, TextBlock, TextBlock> test,
        bool filterHint = false) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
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
                ResourceOpsDialogs = new FakeResourceOpsDialogService(),
                Clipboard = new FakeClipboardService()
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
                if (filterHint)
                {
                    // The hint shows while the filter strip is hidden and the filter is on.
                    viewModel.ShowBottomPanel = false;
                    viewModel.Filter.IsEnabled = true;
                }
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
    public Task UpdateSimDataMenuItem_HasAToolTipThatNamesTheScopeRule() =>
        WithWindowAsync(1270, "Ready", "/a/b.package", (window, status, path) =>
        {
            var item = window.FindControl<MenuItem>("UpdateSimDataMenuItem")!;
            ToolTip.GetTip(item).Should().BeOfType<string>().Which.Should()
                .Contain("review before it writes anything").And.Contain("some rows selected")
                .And.Contain("no row or every row selected");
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

    /// <summary>
    /// Issue #253: in a narrow window the count, the filter hint and the minimum of the path used the whole width, and
    /// the status got none. A text with no width has no tooltip either. Now the items of fixed width keep their width,
    /// the status gets its minimum (or what is left), and the path gets what is left after that, up to its minimum.
    /// </summary>
    [Theory]
    [InlineData(300)]
    [InlineData(350)]
    [InlineData(400)]
    public Task NarrowWindow_WithTheFilterHint_GivesTheStatusAWidth(double width) =>
        WithWindowAsync(width, LongStatus, LongPath, (window, status, path) =>
        {
            var hint = window.FindControl<TextBlock>("HiddenFilterHint")!;
            var count = window.FindControl<TextBlock>("ResourceCountTextBlock")!;
            var items = window.FindControl<StackPanel>("StatusFixedItems")!;
            var panel = window.FindControl<StatusBarPanel>("StatusBar")!;
            hint.IsVisible.Should().BeTrue("the test needs the filter hint");

            hint.Bounds.Width.Should().BeApproximately(NeededWidth(hint), 1, "the hint keeps its width");
            count.Bounds.Width.Should().BeApproximately(NeededWidth(count), 1, "the count keeps its width");
            var fixedWidth = items.Bounds.Width;
            fixedWidth.Should().BeApproximately(hint.Bounds.Width + 16 + count.Bounds.Width + 32, 1);

            var room = panel.Bounds.Width - fixedWidth;
            room.Should().BeGreaterThan(0, "the items of fixed width fit in these windows");
            status.Bounds.Width.Should().BeGreaterThan(0);
            status.Bounds.Width.Should().BeApproximately(Math.Min(panel.MinStatusWidth, room), 1,
                "the status gets its minimum before the path gets its minimum");
            path.Bounds.Width.Should().BeApproximately(Math.Min(panel.MinTrailingWidth, room - status.Bounds.Width), 1,
                "the path gets what is left, up to its minimum");
            ToolTip.GetTip(status).Should().Be(LongStatus, "a cut status has its full text as a tooltip");

            foreach (var child in new Control[] { status, items, path })
            {
                child.Bounds.X.Should().BeGreaterThanOrEqualTo(0, "{0} is inside the panel", child.Name);
                child.Bounds.Right.Should().BeLessThanOrEqualTo(panel.Bounds.Width + 0.5, "{0} is inside the panel", child.Name);
            }
            // The visual order: status, hint, count, path.
            items.Bounds.X.Should().BeApproximately(status.Bounds.Right, 0.5);
            path.Bounds.X.Should().BeGreaterThanOrEqualTo(items.Bounds.Right - 0.5);
        }, filterHint: true);

    /// <summary>
    /// While busy the progress (a bar of 160 pixels, its count and Stop) is in the items of fixed width, and the path is
    /// hidden. In a window too narrow for the items, they get the whole width and clip their end; the status and the
    /// path get none, and every child stays inside the panel.
    /// </summary>
    /// <param name="width">The width of the window.</param>
    /// <param name="fits">Whether the items fit in that width: each row tests its half of the assertions.</param>
    [Theory]
    [InlineData(1270, true)]
    [InlineData(250, false)]
    public Task Busy_ProgressKeepsItsWidth_AndThePathIsHidden(double width, bool fits) =>
        WithWindowAsync(width, "Ready", LongPath, (window, status, path) =>
        {
            var viewModel = (MainWindowViewModel)window.DataContext!;
            using var busy = viewModel.TryBeginBusy("Duplicating", "resources");
            busy.Should().NotBeNull();
            busy!.Report(12, 40);
            window.UpdateLayout();

            var items = window.FindControl<StackPanel>("StatusFixedItems")!;
            var progress = window.FindControl<StackPanel>("BusyProgressPanel")!;
            var panel = window.FindControl<StatusBarPanel>("StatusBar")!;
            path.IsVisible.Should().BeFalse("the path is hidden while busy");
            progress.IsVisible.Should().BeTrue();
            items.ClipToBounds.Should().BeTrue("what does not fit is cut, not drawn over the window edge");

            var itemsNeed = progress.Bounds.Width + 16 + window.FindControl<TextBlock>("ResourceCountTextBlock")!.Bounds.Width + 32;
            (panel.Bounds.Width >= itemsNeed).Should().Be(fits, "the row tests the half of the assertions that it names");
            if (fits)
            {
                items.Bounds.Width.Should().BeApproximately(itemsNeed, 1, "the progress and the count keep their width");
                status.Bounds.Width.Should().BeApproximately(panel.Bounds.Width - itemsNeed, 1, "the status has the rest");
                ShownText(status).Should().StartWith("Duplicating");
            }
            else
            {
                items.Bounds.Width.Should().BeApproximately(panel.Bounds.Width, 0.5, "the items get the whole width");
                status.Bounds.Width.Should().Be(0);
                items.Bounds.X.Should().Be(0);
            }

            foreach (var child in new Control[] { status, items })
            {
                child.Bounds.X.Should().BeGreaterThanOrEqualTo(0);
                child.Bounds.Right.Should().BeLessThanOrEqualTo(panel.Bounds.Width + 0.5);
            }
        });

    /// <summary>
    /// Issue #319: while the holder of the busy state waits for an answer in its dialog, the status bar shows no Stop,
    /// and no bar while the bar has no count (it would move). A count stays, with no Stop. After the answer, the bar
    /// and Stop come back.
    /// </summary>
    [Fact]
    public Task Busy_WhileADialogOfTheHolderIsOpen_TheBarWithNoCountAndStopAreHidden_AndComeBackAfterTheAnswer() =>
        WithWindowAsync(1270, "Ready", LongPath, (window, _, _) =>
        {
            var viewModel = (MainWindowViewModel)window.DataContext!;
            var ops = new FakeResourceOpsDialogService();
            var answer = new TaskCompletionSource();
            ops.WhileMessageIsShown = () => answer.Task;
            viewModel.ResourceOpsDialogs = ops;
            var progress = window.FindControl<StackPanel>("BusyProgressPanel")!;
            var bar = window.FindControl<ProgressBar>("BusyProgressBar")!;
            var stop = window.FindControl<Button>("StopBusyButton")!;
            using var busy = viewModel.TryBeginBusy("Pasting", "resources");
            busy.Should().NotBeNull();
            window.UpdateLayout();
            progress.IsVisible.Should().BeTrue();
            bar.IsIndeterminate.Should().BeTrue();
            stop.IsVisible.Should().BeTrue();

            var shown = viewModel.ResourceOpsDialogs.ShowMessageAsync("Question", "Paste");
            window.UpdateLayout();
            shown.IsCompleted.Should().BeFalse("the dialog waits for its answer");
            progress.IsVisible.Should().BeFalse("a bar with no count moves: it is hidden while the dialog is open");
            stop.IsVisible.Should().BeFalse();

            busy!.Report(3, 10);
            window.UpdateLayout();
            progress.IsVisible.Should().BeTrue("a count does not move, so it stays");
            bar.IsIndeterminate.Should().BeFalse();
            stop.IsVisible.Should().BeFalse();

            answer.SetResult();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            shown.IsCompleted.Should().BeTrue();
            window.UpdateLayout();
            progress.IsVisible.Should().BeTrue();
            stop.IsVisible.Should().BeTrue("Stop comes back after the answer");
            stop.IsEffectivelyEnabled.Should().BeTrue();
        });

    /// <summary>The split follows a status that grows and then shrinks again, in a narrow window.</summary>
    [Fact]
    public Task NarrowWindow_StatusThatGrowsAndShrinks_MovesTheSplitBothWays() =>
        WithWindowAsync(560, "Ready", LongPath, (window, status, path) =>
        {
            var viewModel = (MainWindowViewModel)window.DataContext!;
            var readyPath = path.Bounds.Width;
            status.Bounds.Width.Should().BeGreaterThanOrEqualTo(NeededWidth(status) - 0.5, "a short status is not cut");
            readyPath.Should().BeGreaterThan(200, "the path has more than its minimum next to a short status");

            viewModel.StatusMessage = LongStatus;
            window.UpdateLayout();
            path.Bounds.Width.Should().BeApproximately(160, 1, "the path gave way down to its minimum");
            path.Bounds.Width.Should().BeLessThan(readyPath);

            viewModel.StatusMessage = "Ready";
            window.UpdateLayout();
            path.Bounds.Width.Should().BeApproximately(readyPath, 0.5, "the path gets its width back");
        });

    [Fact]
    public Task EmptyStatus_HasNoTooltip() =>
        WithWindowAsync(1270, "", LongPath, (_, status, _) =>
        {
            ToolTip.GetTip(status).Should().BeNull();
        });

    /// <summary>
    /// Issue #253: Edit > Copy Status Line and the context menu of the status run the copy command, the tooltip stays,
    /// and Ctrl+Shift+L is the gesture of no other menu item.
    /// </summary>
    [Fact]
    public Task CopyStatus_IsOnTheEditMenu_AndOnTheContextMenuOfTheStatus_WithAGestureOfItsOwn() =>
        WithWindowAsync(500, LongStatus, LongPath, (window, status, _) =>
        {
            var viewModel = (MainWindowViewModel)window.DataContext!;
            ToolTip.GetTip(status).Should().Be(LongStatus, "the tooltip stays");

            var menuItem = window.FindControl<MenuItem>("CopyStatusMenuItem")!;
            menuItem.Command.Should().BeSameAs(viewModel.CopyStatusCommand);
            menuItem.InputGesture.Should().Be(new KeyGesture(Key.L, KeyModifiers.Control | KeyModifiers.Shift));
            menuItem.FindLogicalAncestorOfType<MenuItem>()!.Header.Should().Be("_Edit");

            // The binding of a context menu resolves when it opens, as after a right-click.
            status.ContextMenu!.Open(status);
            var contextItem = status.ContextMenu.Items.OfType<MenuItem>().Should().ContainSingle().Subject;
            contextItem.Header.Should().Be("_Copy");
            contextItem.Command.Should().BeSameAs(viewModel.CopyStatusCommand);
            contextItem.IsEffectivelyEnabled.Should().BeTrue("the status is not empty");
            status.ContextMenu.Close();
            contextItem.InputGesture.Should().Be(menuItem.InputGesture);

            // Each gesture of the main menu belongs to one command. The browser context menu repeats some of them for
            // the same commands, so it does not count.
            var gestures = AllMenuItems(window.FindControl<Menu>("MainMenu")!.Items)
                .Concat([contextItem])
                .Where(item => item.InputGesture != null)
                .GroupBy(item => item.InputGesture!.ToString());
            foreach (var gesture in gestures)
                gesture.Select(item => item.Command).Distinct().Should().ContainSingle("{0} runs one command", gesture.Key);
        });

    /// <summary>
    /// Issue #253, the comment on the issue, point 4: a status with line breaks (an error text, for example) showed
    /// each line and made the bar taller, which took height from the main content. The status shows one line. The
    /// tooltip and Copy Status Line give all lines.
    /// </summary>
    [Fact]
    public Task StatusWithLineBreaks_KeepsTheBarAtTheHeightOfOneLine_AndTheTooltipAndTheCopyHaveAllLines() =>
        WithWindowAsync(1270, "Ready", LongPath, (window, status, _) =>
        {
            var viewModel = (MainWindowViewModel)window.DataContext!;
            var panel = window.FindControl<StatusBarPanel>("StatusBar")!;
            var oneLineHeight = panel.Bounds.Height;
            var oneLineStatusHeight = status.Bounds.Height;
            const string lines = "Commit error: the data cannot be written.\nThe second line.\nThe third line.";

            viewModel.StatusMessage = lines;
            window.UpdateLayout();

            panel.Bounds.Height.Should().Be(oneLineHeight, "the bar keeps the height of one line");
            status.Bounds.Height.Should().Be(oneLineStatusHeight);
            status.TextLayout.TextLines.Should().ContainSingle("the status shows one line");
            // The first line fits, and Avalonia marks no cut there: the text shows no ellipsis for the lines after it.
            ShownText(status).Should().StartWith("Commit error: the data cannot be written.");
            ToolTip.GetTip(status).Should().Be(lines, "the tooltip has all lines");

            var clipboard = (FakeClipboardService)viewModel.Clipboard;
            var copy = viewModel.CopyStatusCommand.ExecuteAsync(null);
            copy.IsCompleted.Should().BeTrue("the fake clipboard does not wait");
            copy.GetAwaiter().GetResult();
            clipboard.Text.Should().Be(lines, "the copy has all lines");
        });

    /// <summary>
    /// The whole width that the panel gives the status takes the pointer, also to the right of a short status: a
    /// right-click there opens the context menu of the status (seen in the real window, where it did not).
    /// </summary>
    [Fact]
    public Task RightClickToTheRightOfAShortStatus_HitsTheStatus_AndOpensItsContextMenu() =>
        WithWindowAsync(1270, "Ready", "/a/b.package", (window, status, _) =>
        {
            NeededWidth(status).Should().BeLessThan(status.Bounds.Width - 100, "the status has empty width to its right");
            var empty = status.TranslatePoint(new Point(status.Bounds.Width - 20, status.Bounds.Height / 2), window)!.Value;
            // The hit test reads the scene that the renderer built: render the laid-out window first.
            window.CaptureRenderedFrame()?.Dispose();

            window.InputHitTest(empty).Should().BeSameAs(status, "the empty part of the status takes the pointer");

            window.MouseDown(empty, MouseButton.Right);
            window.MouseUp(empty, MouseButton.Right);
            try
            {
                status.ContextMenu!.IsOpen.Should().BeTrue("a right-click there opens the context menu of the status");
            }
            finally
            {
                status.ContextMenu!.Close();
            }
        });

    /// <summary>
    /// TextBlock.TextTrimming and TextBlock.MaxLines are inherited properties, and a tooltip is in the logical tree of
    /// its control. The tooltip of the cut status took the one-line limit and the ellipsis of the status, so the real
    /// window showed the tooltip cut to one line too. The tooltip of the status and the tooltip of the path show the
    /// whole text, wrapped over several lines, and keep the line breaks of a status that has them.
    /// </summary>
    [Fact]
    public Task TooltipsOfTheStatusAndThePath_ShowTheWholeText_OverSeveralLines() =>
        WithWindowAsync(800, LongStatus, LongPath, (window, status, path) =>
        {
            NeededWidth(status).Should().BeGreaterThan(status.Bounds.Width, "the status is cut");
            AssertWholeTextInTooltip(window, status, LongStatus, minLines: 2);
            AssertWholeTextInTooltip(window, path, LongPath, minLines: 2);

            const string lines = "Commit error: the data cannot be written.\nThe second line.\nThe third line.";
            ((MainWindowViewModel)window.DataContext!).StatusMessage = lines;
            window.UpdateLayout();
            AssertWholeTextInTooltip(window, status, lines, minLines: 3);
        });

    private static void AssertWholeTextInTooltip(MainWindow window, TextBlock owner, string text, int minLines)
    {
        ToolTip.SetIsOpen(owner, true);
        try
        {
            window.UpdateLayout();
            ToolTip.GetIsOpen(owner).Should().BeTrue("the tooltip of {0} opens", owner.Name);
            var tip = OpenToolTip(owner);
            tip.UpdateLayout();
            var block = tip.GetVisualDescendants().OfType<TextBlock>().Should().ContainSingle().Subject;
            block.Text.Should().Be(text);
            block.TextTrimming.Should().Be(TextTrimming.None, "the tooltip of {0} is not cut", owner.Name);
            block.MaxLines.Should().Be(0, "the tooltip of {0} has no line limit", owner.Name);
            var shown = block.TextLayout.TextLines;
            shown.Count.Should().BeGreaterThanOrEqualTo(minLines, "the tooltip of {0} wraps", owner.Name);
            string.Concat(shown.SelectMany(line => line.TextRuns).Select(run => run.Text.ToString()))
                .Should().NotContain("…", "the tooltip of {0} shows the whole text", owner.Name);
            block.Bounds.Width.Should().BeLessThan(window.Bounds.Width / 2, "the tooltip of {0} has a maximum width", owner.Name);
        }
        finally
        {
            ToolTip.SetIsOpen(owner, false);
        }
    }

    /// <summary>
    /// The tooltip control of a control. Avalonia keeps it in the internal attached property ToolTip.ToolTipProperty,
    /// and gives no public way to it. A test that cannot find the property fails with its name.
    /// </summary>
    private static ToolTip OpenToolTip(Control owner)
    {
        var field = typeof(ToolTip).GetField("ToolTipProperty", BindingFlags.NonPublic | BindingFlags.Static);
        field.Should().NotBeNull("Avalonia keeps the tooltip control in ToolTip.ToolTipProperty");
        var tip = owner.GetValue((AvaloniaProperty)field!.GetValue(null)!) as ToolTip;
        tip.Should().NotBeNull("an open tooltip has its control");
        return tip!;
    }

    private static IEnumerable<MenuItem> AllMenuItems(IEnumerable<object?> items)
    {
        foreach (var item in items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in AllMenuItems(item.Items)) yield return child;
        }
    }

    // The panel alone, with elements that ask for a known width and accept a narrower arrange, as a text with trimming
    // does. The theories below prove the arithmetic of the split. They do not prove that the panel measures its
    // children in the right way: Panel_AChildThatNeedsMore_... and the window test StatusThatGrows_... do that.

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

    private static Elastic Trailing(double wanted)
    {
        var element = new Elastic(wanted);
        StatusBarPanel.SetRole(element, StatusBarRole.Trailing);
        return element;
    }

    private static Elastic Fixed(double wanted)
    {
        var element = new Elastic(wanted);
        StatusBarPanel.SetRole(element, StatusBarRole.Fixed);
        return element;
    }

    /// <summary>
    /// The need of a child grows while the child fills its width already. In the width that it has, the child asks
    /// for the same size before and after, so a panel that measured its children in those widths would not be
    /// measured again, and the split would stay as it was. The need then shrinks again, and the split follows.
    /// </summary>
    [Fact]
    public Task Panel_AChildThatNeedsMore_WhileItFillsItsWidth_GetsTheWidthFromTheTrailingChild() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var leading = new Elastic(400);
            var trailing = Trailing(400);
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

                leading.Wanted = 100;
                window.UpdateLayout();

                trailing.Bounds.Width.Should().Be(400, "the trailing child gets its need back");
                leading.Bounds.Width.Should().Be(width - 400, "and the status side has the spare width");
            }
            finally
            {
                window.Close();
            }
        });

    private static (Rect Leading, Rect Trailing) Arrange(double width, double minTrailingWidth = 160)
    {
        var leading = new Elastic(300);
        var trailing = Trailing(400);
        // No minimum for the status: these rows are the rules of issue #251, from when the panel had two children.
        var panel = new StatusBarPanel { MinTrailingWidth = minTrailingWidth, MinStatusWidth = 0, Children = { leading, trailing } };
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
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var (leading, trailing) = Arrange(width);

            leading.X.Should().Be(leadingX);
            leading.Width.Should().Be(leadingWidth);
            trailing.X.Should().Be(trailingX);
            trailing.Width.Should().Be(trailingWidth);
        });

    private static (Rect Status, Rect Fixed, Rect Trailing) ArrangeThree(double width, double statusNeed)
    {
        var status = new Elastic(statusNeed);
        var items = Fixed(100);
        var trailing = Trailing(400);
        // The order in the markup does not matter: the role does.
        var panel = new StatusBarPanel { Children = { trailing, items, status } };
        panel.MinStatusWidth.Should().Be(120);
        panel.MinTrailingWidth.Should().Be(160);
        panel.Measure(new Size(width, 20));
        panel.Arrange(new Rect(0, 0, width, 20));
        return (status.Bounds, items.Bounds, trailing.Bounds);
    }

    /// <summary>
    /// Issue #253, the order with three roles (a status that needs 300, items of fixed width that need 100, a path
    /// that needs 400; the minimums are 120 for the status and 160 for the path): the items of fixed width, the
    /// minimum of the status, the minimum of the path, the rest of the status, the rest of the path. Each group of
    /// rows is one step of giving way. The status is at 0, the items of fixed width follow it, and the path is at the
    /// right edge.
    /// </summary>
    [Theory]
    // Everything fits: the status has the spare width, so the items are next to the path.
    [InlineData(1000, 500, 100, 400)]
    [InlineData(800, 300, 100, 400)]
    // The path gives way first, down to its minimum.
    [InlineData(700, 300, 100, 300)]
    [InlineData(560, 300, 100, 160)]
    // Then the status gives way, down to its minimum.
    [InlineData(500, 240, 100, 160)]
    [InlineData(380, 120, 100, 160)]
    // Then the path gives way below its minimum.
    [InlineData(300, 120, 100, 80)]
    [InlineData(220, 120, 100, 0)]
    // Then the status gives way below its minimum.
    [InlineData(150, 50, 100, 0)]
    [InlineData(100, 0, 100, 0)]
    // Less room than the items of fixed width need: they get the whole width (and clip in the window).
    [InlineData(60, 0, 60, 0)]
    [InlineData(0, 0, 0, 0)]
    public Task Panel_WithThreeRoles_GivesTheWidthInTheOrderOfTheRules(
        double width, double statusWidth, double fixedWidth, double trailingWidth) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var (status, items, trailing) = ArrangeThree(width, 300);

            status.Should().Be(new Rect(0, 0, statusWidth, 20));
            items.Should().Be(new Rect(statusWidth, 0, fixedWidth, 20));
            trailing.Should().Be(new Rect(width - trailingWidth, 0, trailingWidth, 20));
            (statusWidth + fixedWidth + trailingWidth).Should().Be(width, "the three fill the panel");
        });

    [Theory]
    // A status shorter than its minimum keeps only its own width, and the path gets the rest.
    [InlineData(50, 300, 50, 150)]
    [InlineData(50, 200, 50, 50)]
    // An empty status needs no minimum.
    [InlineData(0, 300, 0, 200)]
    [InlineData(0, 150, 0, 50)]
    public Task Panel_AStatusThatNeedsLessThanItsMinimum_KeepsOnlyItsNeed(
        double statusNeed, double width, double statusWidth, double trailingWidth) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var (status, items, trailing) = ArrangeThree(width, statusNeed);

            items.Width.Should().Be(100, "the items of fixed width keep their width");
            trailing.Width.Should().Be(trailingWidth);
            trailing.Right.Should().Be(width);
            // The status has its need, and nothing is spare: the items follow the status.
            status.Width.Should().Be(statusWidth);
            items.X.Should().Be(statusWidth);
        });

    [Fact]
    public Task Panel_WithTwoChildrenOfOneRole_Throws() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            // The first and the last child have no role set, so both have the role Status.
            var panel = new StatusBarPanel { Children = { new Border(), Trailing(10), new Border() } };

            var measure = () => panel.Measure(new Size(100, 20));

            measure.Should().Throw<InvalidOperationException>("only one of the two status children would be shown")
                .WithMessage("*Status*");
        });

    [Fact]
    public Task Panel_WithAMissingRole_GivesTheOthersTheirWidth() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var items = Fixed(100);
            var trailing = Trailing(400);
            var panel = new StatusBarPanel { Children = { items, trailing } };
            panel.Measure(new Size(1000, 20));
            panel.Arrange(new Rect(0, 0, 1000, 20));

            items.Bounds.Should().Be(new Rect(500, 0, 100, 20), "the items are next to the path, as with a status");
            trailing.Bounds.Should().Be(new Rect(600, 0, 400, 20));
        });

    [Fact]
    public Task Panel_AChangedMinimumOrRole_LaysThePanelOutAgain() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var status = new Elastic(300);
            var trailing = Trailing(400);
            var panel = new StatusBarPanel { Children = { status, trailing } };
            var window = new Window { Width = 400, Height = 100, Content = panel };
            try
            {
                window.Show();
                window.UpdateLayout();
                var width = panel.Bounds.Width;
                trailing.Bounds.Width.Should().Be(160);

                panel.MinStatusWidth = width - 100;
                window.UpdateLayout();
                status.Bounds.Width.Should().Be(width - 100, "the status minimum comes before the path minimum");
                trailing.Bounds.Width.Should().Be(100);

                panel.MinStatusWidth = 0;
                panel.MinTrailingWidth = 300;
                window.UpdateLayout();
                trailing.Bounds.Width.Should().Be(300);

                StatusBarPanel.SetRole(trailing, StatusBarRole.Fixed);
                window.UpdateLayout();
                trailing.Bounds.Width.Should().Be(width, "items of fixed width get all that they need, up to the whole width");
                trailing.Bounds.X.Should().Be(0, "with no room left for the status");
            }
            finally
            {
                window.Close();
            }
        });

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public Task Panel_RefusesAMinimumThatIsNotAWidth(double width) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var setTrailing = () => new StatusBarPanel { MinTrailingWidth = width };
            var setStatus = () => new StatusBarPanel { MinStatusWidth = width };

            setTrailing.Should().Throw<ArgumentException>();
            setStatus.Should().Throw<ArgumentException>();
        });

    [Fact]
    public Task Panel_RefusesARoleThatIsNotDefined() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var set = () => StatusBarPanel.SetRole(new Border(), (StatusBarRole)7);

            set.Should().Throw<ArgumentException>();
        });
}
