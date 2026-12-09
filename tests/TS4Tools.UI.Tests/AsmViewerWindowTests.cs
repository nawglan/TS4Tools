using Avalonia.Controls;
using Avalonia.Headless;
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
    /// Set this environment variable to a file path to save a picture of the window with state <c>Wave</c> selected.
    /// A normal test run writes no file.
    /// </summary>
    private const string PictureVariable = "TS4TOOLS_ASM_VIEWER_PNG";

    private static readonly AsmClipIndex NoClips = new([], new Dictionary<ulong, string>());

    public static TheoryData<string> Forms => new() { "xml", "binary" };

    private static AsmDocument Document(string form) => AsmDocument.Parse(form == "binary"
        ? PackedXmlFixture.Encode(AsmViewerViewModelTests.Machine)
        : Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine));

    private static List<Button> NodeButtons(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is AsmNodeViewModel)];

    private static int ConnectionPaths(Window window) =>
        window.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().Count(p => p.DataContext is AsmConnectionViewModel);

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

    private static void SavePictureIfAsked(Window window)
    {
        if (Environment.GetEnvironmentVariable(PictureVariable) is not { Length: > 0 } path)
            return;
        using var frame = window.CaptureRenderedFrame();
        frame.Should().NotBeNull("the headless session draws with Skia");
        frame!.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}
