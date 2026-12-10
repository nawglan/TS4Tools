using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.UI.Views.Viewers;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="AsmViewerWindow"/>: the window shows the boxes and the lines of the view model, and a click on
/// a box fills the inspector.
/// </summary>
/// <remarks>No legacy counterpart: s4pe shows a state machine as text and draws no graph.</remarks>
public sealed class AsmViewerWindowTests
{
    /// <summary>
    /// Set this environment variable to a file path to save a picture of the editor window with state <c>Wave</c>
    /// selected. A normal test run writes no file.
    /// </summary>
    private const string PictureVariable = "TS4TOOLS_ASM_VIEWER_PNG";

    private static readonly AsmClipIndex NoClips = new([], new Dictionary<ulong, string>());

    public static TheoryData<string> Forms => new() { "xml", "binary" };

    private static AsmDocument Document(string form) => AsmDocument.Parse(form == "binary"
        ? PackedXmlFixture.Encode(AsmViewerViewModelTests.Machine)
        : Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));

    private static List<Button> NodeButtons(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is AsmNodeViewModel)];

    /// <summary>The lines that show. Each line also has a wide line that nobody sees, for a click (class <c>hit</c>).</summary>
    private static int ConnectionPaths(Window window) =>
        window.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Count(p => p.DataContext is AsmConnectionViewModel && !p.Classes.Contains("hit"));

    [Theory]
    [MemberData(nameof(Forms))]
    public Task Window_ShowsTheBoxesAndTheLines_AndAClickOnABoxFillsTheInspector(string form) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var document = Document(form);
            document.SourceForm.Should().Be(form == "binary" ? AsmForm.BinaryData : AsmForm.Xml);
            var viewModel = new AsmViewerViewModel(document, "key", NoClips, clipboard: null);
            var window = new AsmViewerWindow(viewModel);
            try
            {
                window.Show();
                window.UpdateLayout();

                window.Title.Should().Be(viewModel.Title);
                var buttons = NodeButtons(window);
                buttons.Should().HaveCount(4); // entry, Wave, Bow, exit
                ConnectionPaths(window).Should().Be(3);
                window.GetVisualDescendants().OfType<TextBlock>()
                    .Should().Contain(t => t.Text == "Select a state to see its content." && t.IsEffectivelyVisible);

                buttons.Single(b => ((AsmNodeViewModel)b.DataContext!).Name == "Wave").Command!.Execute("Wave");
                window.UpdateLayout();

                window.GetVisualDescendants().OfType<TreeViewItem>().Should().NotBeEmpty();
                viewModel.SelectedNode!.Name.Should().Be("Wave");
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task EditorWindow_ShowsTheEditControls_WithWaveSelected() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), AsmEditorViewModelTests.Instance, []);
            var viewModel = new AsmViewerViewModel(session, "key", AsmEditorViewModelTests.AllClips, new AsmEditorViewModelTests.FakeDialogs(),
                new AsmEditorViewModelTests.FakeSaveTarget(AsmPackageKind.Mod), editable: true);
            var window = new AsmViewerWindow(viewModel);
            try
            {
                window.Show();
                window.UpdateLayout();
                viewModel.SelectStateCommand.Execute("Wave");
                window.UpdateLayout();

                window.GetVisualDescendants().OfType<Button>().Should().Contain(b => b.Content as string == "+ Choice" && b.IsEffectivelyVisible);
                SavePictureIfAsked(window);
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task Window_ShowsAnEmptyStateMachine_WithEntryAndExitOnly() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var document = AsmDocument.Parse("""<ASM name="Empty"></ASM>"""u8.ToArray());
            var viewModel = new AsmViewerViewModel(document, "key", NoClips, clipboard: null);
            var window = new AsmViewerWindow(viewModel);
            try
            {
                window.Show();
                window.UpdateLayout();

                NodeButtons(window).Select(b => ((AsmNodeViewModel)b.DataContext!).Name).Should().Equal("entry", "exit");
                ConnectionPaths(window).Should().Be(0);
                viewModel.HasNoProblems.Should().BeTrue();
                window.GetVisualDescendants().OfType<TextBlock>()
                    .Should().Contain(t => t.Text == "No problems found" && t.IsEffectivelyVisible);

                viewModel.SelectStateCommand.Execute("entry");
                window.UpdateLayout();
                viewModel.SelectedNode!.Name.Should().Be("entry");
                viewModel.SelectStateCommand.Execute(null);
                window.UpdateLayout();
                viewModel.SelectedNode.Should().BeNull();
            }
            finally
            {
                window.Close();
            }
        });

    /// <summary>Opens the window of the fixture at its start size, and runs <paramref name="test"/> after the first layout.</summary>
    private static Task WithMachineWindowAsync(Action<AsmViewerWindow, AsmViewerViewModel> test) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var viewModel = new AsmViewerViewModel(Document("xml"), "key", NoClips, clipboard: null);
            var window = new AsmViewerWindow(viewModel);
            try
            {
                window.Show();
                window.UpdateLayout();
                test(window, viewModel);
            }
            finally
            {
                window.Close();
            }
        });

    private static IEnumerable<AsmTreeItemViewModel> Flatten(IEnumerable<AsmTreeItemViewModel> items) =>
        items.SelectMany(i => new[] { i }.Concat(Flatten(i.Children)));

    private static TreeViewItem TreeItemOf(Window window, AsmTreeItemViewModel item) =>
        window.GetVisualDescendants().OfType<TreeViewItem>().Single(t => ReferenceEquals(t.DataContext, item));

    /// <summary>The middle of <paramref name="control"/> in the coordinates of the window.</summary>
    private static Point MiddleOf(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, Math.Min(control.Bounds.Height / 2, 12)), window)!.Value;

    /// <summary>Selects state Wave and gives the reference item of its tree and the controller that it points at.</summary>
    private static (AsmTreeItemViewModel Reference, AsmTreeItemViewModel Target) SelectWave(Window window, AsmViewerViewModel viewModel)
    {
        viewModel.SelectStateCommand.Execute("Wave");
        window.UpdateLayout();
        var items = Flatten(viewModel.Tree).ToList();
        return (items.Single(i => i.Kind == AsmTreeItemKind.Reference), items.Single(i => i.Text == "x: clip c_wave_x"));
    }

    [Fact]
    public Task Window_FitsTheDiagram_WhenItOpens() =>
        WithMachineWindowAsync((window, viewModel) =>
        {
            window.UpdateLayout();
            viewModel.Zoom.Should().BeLessThan(1).And.BeGreaterThanOrEqualTo(0.5);
            var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "DiagramScroller");
            var exit = NodeButtons(window).Single(b => ((AsmNodeViewModel)b.DataContext!).Name == "exit");
            var topLeft = exit.TranslatePoint(new Point(0, 0), scroller)!.Value;
            var bottomRight = exit.TranslatePoint(new Point(exit.Bounds.Width, exit.Bounds.Height), scroller)!.Value;
            topLeft.X.Should().BeGreaterThanOrEqualTo(0);
            topLeft.Y.Should().BeGreaterThanOrEqualTo(0);
            bottomRight.X.Should().BeLessThanOrEqualTo(scroller.Viewport.Width, "the exit box is visible at the start");
            bottomRight.Y.Should().BeLessThanOrEqualTo(scroller.Viewport.Height);

            viewModel.ZoomResetCommand.Execute(null);
            viewModel.Zoom.Should().Be(1, "the reset button keeps its meaning");
        });

    [Fact]
    public Task EnterOnAReference_SelectsItsTarget() =>
        WithMachineWindowAsync((window, viewModel) =>
        {
            var (reference, target) = SelectWave(window, viewModel);
            reference.IsSelected = true;
            window.UpdateLayout();
            TreeItemOf(window, reference).Focus().Should().BeTrue();

            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.UpdateLayout();

            target.IsSelected.Should().BeTrue();
            TreeItemOf(window, target).IsSelected.Should().BeTrue();
        });

    [Fact]
    public Task DoubleClickOnAReference_SelectsItsTarget() =>
        WithMachineWindowAsync((window, viewModel) =>
        {
            var (reference, target) = SelectWave(window, viewModel);
            // The hit test reads the scene that the renderer built: render the laid-out window first.
            window.CaptureRenderedFrame()?.Dispose();
            var point = MiddleOf(TreeItemOf(window, reference), window);

            for (int i = 0; i < 2; i++)
            {
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }
            window.UpdateLayout();

            target.IsSelected.Should().BeTrue();
            TreeItemOf(window, target).IsSelected.Should().BeTrue();
        });

    private static ListBox ProblemList(Window window) =>
        window.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "ProblemList");

    private static void Press(Window window, Key key, PhysicalKey physicalKey)
    {
        window.KeyPress(key, RawInputModifiers.None, physicalKey, null);
        window.KeyRelease(key, RawInputModifiers.None, physicalKey, null);
        window.UpdateLayout();
    }

    [Fact]
    public Task PickingTheSameProblemAgain_SelectsItsStateAgain() =>
        WithMachineWindowAsync((window, viewModel) =>
        {
            var list = ProblemList(window);
            var problem = viewModel.Problems.First(p => p.States is ["Wave"]);

            list.SelectedItem = problem;
            viewModel.SelectedNode!.Name.Should().Be("Wave");
            viewModel.SelectStateCommand.Execute("Bow");
            window.UpdateLayout();
            // The list keeps its selection. A click on the selected problem picks it again.
            list.SelectedItem.Should().BeSameAs(problem);
            window.CaptureRenderedFrame()?.Dispose();
            var point = MiddleOf((Control)list.ContainerFromItem(problem)!, window);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);

            viewModel.SelectedNode!.Name.Should().Be("Wave", "the same problem selects its state again");

            viewModel.SelectStateCommand.Execute("Bow");
            list.ContainerFromItem(problem)!.Focus().Should().BeTrue();
            Press(window, Key.Enter, PhysicalKey.Enter);

            viewModel.SelectedNode!.Name.Should().Be("Wave", "Enter on the selected problem selects its state again");
        });

    [Fact]
    public Task ArrowKeys_MoveTheSelectionOfTheProblemList_AndSelectTheStateOfTheProblem() =>
        WithMachineWindowAsync((window, viewModel) =>
        {
            var list = ProblemList(window);
            viewModel.Problems.Should().HaveCountGreaterThan(1);
            list.SelectedIndex = 0;
            window.UpdateLayout();
            list.ContainerFromIndex(0)!.Focus().Should().BeTrue();

            Press(window, Key.Down, PhysicalKey.ArrowDown);

            list.SelectedIndex.Should().Be(1);
            if (viewModel.Problems[1].States is [var state, ..])
                viewModel.SelectedNode!.Name.Should().Be(state);

            Press(window, Key.Up, PhysicalKey.ArrowUp);

            list.SelectedIndex.Should().Be(0);
        });

    [Fact]
    public Task GoToReference_BringsTheTargetIntoView() =>
        WithMachineWindowAsync((window, viewModel) =>
        {
            var (reference, target) = SelectWave(window, viewModel);
            var tree = window.GetVisualDescendants().OfType<TreeView>().Single(t => t.Name == "ContentTree");
            // A short tree, so that the target and the reference do not fit in it together, and the branch of the
            // target closed: the target has no tree item until the command opens the branch.
            tree.Height = 80;
            var branch = Flatten(viewModel.Tree).Single(i => i.Children.Contains(target));
            branch.IsExpanded = false;
            window.UpdateLayout();
            var scroller = tree.GetVisualDescendants().OfType<ScrollViewer>().First();
            scroller.Offset = new Vector(0, scroller.Extent.Height - scroller.Viewport.Height);
            window.UpdateLayout();
            bool InView(AsmTreeItemViewModel item)
            {
                if (!window.GetVisualDescendants().OfType<TreeViewItem>().Any(t => ReferenceEquals(t.DataContext, item) && t.IsEffectivelyVisible))
                    return false;
                var header = TreeItemOf(window, item).GetVisualDescendants().OfType<TextBlock>().First();
                var top = header.TranslatePoint(new Point(0, 0), scroller)!.Value.Y;
                return top >= 0 && top + header.Bounds.Height <= scroller.Viewport.Height;
            }
            InView(target).Should().BeFalse("the test starts with the target above the visible part of the tree");

            reference.IsSelected = true;
            window.UpdateLayout();
            TreeItemOf(window, reference).Focus().Should().BeTrue();
            Press(window, Key.Enter, PhysicalKey.Enter);

            target.IsSelected.Should().BeTrue();
            InView(target).Should().BeTrue();
        });

    [Fact]
    public Task AClickBesideASmallCanvas_ClearsTheSelection() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var viewModel = new AsmViewerViewModel(AsmDocument.Parse("""<ASM name="Empty"></ASM>"""u8.ToArray()), "key", NoClips);
            var window = new AsmViewerWindow(viewModel);
            try
            {
                window.Show();
                window.UpdateLayout();
                viewModel.SelectStateCommand.Execute("entry");
                window.CaptureRenderedFrame()?.Dispose();
                var scroller = window.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "DiagramScroller");
                var canvas = window.GetVisualDescendants().OfType<Canvas>().Single(c => c.Name == "DiagramCanvas");
                var point = scroller.TranslatePoint(new Point(scroller.Bounds.Width - 20, scroller.Bounds.Height - 20), window)!.Value;
                canvas.TranslatePoint(new Point(canvas.Bounds.Width, canvas.Bounds.Height), window)!.Value.X
                    .Should().BeLessThan(point.X, "the point is outside the canvas");

                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);

                viewModel.SelectedNode.Should().BeNull();
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public void ArrowHead_OfASameColumnEdge_PointsIntoTheSideOfTheBox()
    {
        // A curve on the right of a column ends on the right side of the box at (200, 150), coming from the right.
        var (left, tip, right) = AsmViewerConverters.ArrowHead([new(200, 50), new(240, 50), new(240, 150), new(200, 150)]);
        tip.Should().Be(new Point(200, 150));
        left.X.Should().BeGreaterThan(tip.X, "the head opens to the right, so it points left into the box");
        right.X.Should().BeGreaterThan(tip.X);
        left.Y.Should().NotBe(right.Y);
        ((left.Y + right.Y) / 2).Should().BeApproximately(150, 1e-9, "the head is horizontal");
    }

    private static void SavePictureIfAsked(Window window)
    {
        if (Environment.GetEnvironmentVariable(PictureVariable) is not { Length: > 0 } path)
            return;
        using var frame = window.CaptureRenderedFrame();
        frame.Should().NotBeNull("the headless session draws with Skia");
        frame!.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
