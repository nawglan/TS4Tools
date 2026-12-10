// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it tests the edit controls of the state machine viewer window, which legacy
// does not have.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.UI.Views.Viewers;
using TS4Tools.Wrappers;
using Xunit;
using static TS4Tools.UI.Tests.AsmEditorViewModelTests;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Headless tests for the edit controls of <see cref="AsmViewerWindow"/>: the buttons, the keys, the menus, the drag
/// that adds a connection, the question on close, and the input dialog.
/// </summary>
public sealed class AsmEditorWindowTests
{
    /// <summary>An editor window on the fixture of <see cref="AsmViewerViewModelTests.Machine"/>, with fake dialogs.</summary>
    private static Task WithEditorAsync(Func<AsmViewerWindow, AsmViewerViewModel, FakeDialogs, Task> test, bool editable = true) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
        {
            var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), Instance, []);
            var dialogs = new FakeDialogs();
            var viewModel = new AsmViewerViewModel(session, "key", AllClips, dialogs, new FakeSaveTarget(AsmPackageKind.Mod), editable);
            var window = new AsmViewerWindow(viewModel);
            try
            {
                window.Show();
                window.UpdateLayout();
                await test(window, viewModel, dialogs);
            }
            finally
            {
                // A modified window asks on close: the answer lets it close.
                dialogs.Answers.Clear();
                dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);
                window.Close();
            }
        });

    private static (string From, string To)[] Lines(AsmViewerViewModel viewModel) => [.. viewModel.Connections.Select(c => (c.From, c.To))];

    private static Button NodeButton(Window window, string name) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is AsmNodeViewModel node && node.Name == name);

    /// <summary>The visible handle of the box of <paramref name="name"/>, or null.</summary>
    private static Ellipse? Handle(Window window, string name) =>
        window.GetVisualDescendants().OfType<Ellipse>()
            .SingleOrDefault(e => e.Classes.Contains("handle") && e.IsEffectivelyVisible && e.DataContext is AsmNodeViewModel node && node.Name == name);

    private static Canvas DiagramCanvas(Window window) =>
        window.GetVisualDescendants().OfType<Canvas>().Single(c => c.Name == "DiagramCanvas");

    private static Point Middle(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static IEnumerable<Button> VisibleButtons(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible);

    private static void Press(Window window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        window.UpdateLayout();
    }

    private static readonly string[] EditButtons = ["Save", "Undo", "Redo", "+ State", "+ Actor", "+ Parameter", "Replace clip…"];

    [Fact]
    public Task TheEditControls_AreShownForAnEditableDocument_AndNotForAViewOnlyOne() =>
        WithEditorAsync((window, viewModel, _) =>
        {
            var texts = VisibleButtons(window).Select(b => b.Content as string).ToList();
            texts.Should().Contain(EditButtons);
            Handle(window, "Bow").Should().NotBeNull();
            Handle(window, "entry").Should().NotBeNull("entry can start a connection");
            Handle(window, "exit").Should().BeNull("exit starts no connection");

            viewModel.SelectStateCommand.Execute("Wave");
            window.UpdateLayout();
            VisibleButtons(window).Select(b => b.Content as string).Should().Contain(["Rename", "Clone", "Remove", "+ Connection", "+ Choice", "Set clip…"]);
            window.GetVisualDescendants().OfType<TextBlock>().Should().NotContain(t => t.Text == viewModel.ViewOnlyReason && t.IsEffectivelyVisible);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ReplaceClip_InTheTopRow_IsForTheWholeDocument_AndInTheHeader_ForTheSelectedState() =>
        WithEditorAsync(async (window, viewModel, dialogs) =>
        {
            viewModel.SelectStateCommand.Execute("Bow");
            window.UpdateLayout();
            var buttons = VisibleButtons(window).Where(b => b.Content as string == "Replace clip…").ToList();
            buttons.Should().HaveCount(2);
            buttons.Should().OnlyContain(b => ReferenceEquals(b.Command, viewModel.ReplaceClipCommand));
            buttons.Select(b => b.CommandParameter).Should().BeEquivalentTo(new object?[] { null, "Bow" });

            // The button of the header replaces in the selected state only.
            dialogs.Answers.Enqueue("a_bow_x");
            dialogs.Answers.Enqueue("a_nod_x");
            var header = buttons.Single(b => b.CommandParameter is "Bow");
            header.Command!.Execute(header.CommandParameter);
            await Task.Yield();
            dialogs.ClipsOffered.Should().Equal("a_bow_x");
            viewModel.StatusText.Should().Be("clip 'a_bow_x' -> 'a_nod_x' in 1 controller(s)");
        });

    [Fact]
    public Task TheTuningNote_StandsBesideTheProblemsNote_WhileTheTuningIsRead() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), Instance, null);
            var viewModel = new AsmViewerViewModel(session, "key", AllClips, new FakeDialogs(), new FakeSaveTarget(AsmPackageKind.Mod), editable: true);
            var window = new AsmViewerWindow(viewModel);
            try
            {
                window.Show();
                window.UpdateLayout();
                bool Shown() => window.GetVisualDescendants().OfType<TextBlock>()
                    .Any(t => t.Text == "The tuning of the package is being read." && t.IsEffectivelyVisible);
                Shown().Should().BeTrue();

                session.SetTuning([]);
                window.UpdateLayout();
                Shown().Should().BeFalse();
            }
            finally
            {
                window.Close();
            }
            return Task.CompletedTask;
        });

    [Fact]
    public Task AViewOnlyWindow_ShowsTheReason_AndNoEditControl() =>
        WithEditorAsync((window, viewModel, _) =>
        {
            viewModel.ViewOnlyReason.Should().NotBeNull();
            window.GetVisualDescendants().OfType<TextBlock>().Should().Contain(t => t.Text == viewModel.ViewOnlyReason && t.IsEffectivelyVisible);
            viewModel.SelectStateCommand.Execute("Wave");
            window.UpdateLayout();

            var texts = VisibleButtons(window).Select(b => b.Content as string).ToList();
            texts.Should().NotContain([.. EditButtons, "Rename", "Clone", "Remove", "+ Connection", "+ Choice", "Set clip…", "Save as override…"]);
            texts.Should().Contain("Copy as Mermaid", "the viewer keeps what it had");
            window.GetVisualDescendants().OfType<Ellipse>().Where(e => e.Classes.Contains("handle")).Should().NotContain(e => e.IsEffectivelyVisible);
            return Task.CompletedTask;
        }, editable: false);

    [Fact]
    public Task CtrlZ_UndoesAnEdit_AndCtrlY_RedoesIt() =>
        WithEditorAsync(async (window, viewModel, dialogs) =>
        {
            viewModel.SelectStateCommand.Execute("Bow");
            dialogs.Answers.Enqueue("Wave");
            await viewModel.AddConnectionCommand.ExecuteAsync(null);
            Lines(viewModel).Should().Contain(("Bow", "Wave"));
            window.Title.Should().EndWith(" *");

            Press(window, Key.Z, PhysicalKey.Z, RawInputModifiers.Control);
            Lines(viewModel).Should().NotContain(("Bow", "Wave"));
            window.Title.Should().NotEndWith(" *");

            Press(window, Key.Y, PhysicalKey.Y, RawInputModifiers.Control);
            Lines(viewModel).Should().Contain(("Bow", "Wave"));

            Press(window, Key.Z, PhysicalKey.Z, RawInputModifiers.Control);
            Press(window, Key.Z, PhysicalKey.Z, RawInputModifiers.Control | RawInputModifiers.Shift);
            Lines(viewModel).Should().Contain(("Bow", "Wave"), "Ctrl+Shift+Z redoes too");
        });

    [Fact]
    public Task ADragFromTheHandleOfAState_ToAnotherState_AddsAConnection() =>
        WithEditorAsync((window, viewModel, _) =>
        {
            window.CaptureRenderedFrame()?.Dispose();
            var from = Middle(Handle(window, "Bow")!, window);
            var to = Middle(NodeButton(window, "Wave"), window);
            var dragLine = window.GetVisualDescendants().OfType<Line>().Single(l => l.Name == "DragLine");

            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to);
            dragLine.IsVisible.Should().BeTrue("a line follows the pointer while the drag runs");
            window.MouseUp(to, MouseButton.Left);

            dragLine.IsVisible.Should().BeFalse();
            Lines(viewModel).Should().Contain(("Bow", "Wave"));
            viewModel.StatusText.Should().Be("added connection 'Bow' -> 'Wave'");
            return Task.CompletedTask;
        });

    [Fact]
    public Task ADragThatEndsOnEmptySpace_AddsNothing() =>
        WithEditorAsync((window, viewModel, _) =>
        {
            window.CaptureRenderedFrame()?.Dispose();
            var canvas = DiagramCanvas(window);
            // The top right corner of the diagram: no box is there.
            var empty = new Point(viewModel.CanvasWidth - 2, 2);
            viewModel.Nodes.Should().NotContain(n => n.X <= empty.X && empty.X <= n.X + n.Width && n.Y <= empty.Y && empty.Y <= n.Y + n.Height);
            var from = Middle(Handle(window, "Bow")!, window);
            var to = canvas.TranslatePoint(empty, window)!.Value;

            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to);
            window.MouseUp(to, MouseButton.Left);

            Lines(viewModel).Should().HaveCount(3);
            viewModel.IsModified.Should().BeFalse();
            return Task.CompletedTask;
        });

    [Fact]
    public Task TheMenuOfAState_RunsItsCommands() =>
        WithEditorAsync((window, viewModel, _) =>
        {
            var wave = NodeButton(window, "Wave");
            wave.ContextMenu!.Open(wave);
            try
            {
                var items = wave.ContextMenu.Items.OfType<MenuItem>().Where(i => i.IsVisible).ToList();
                items.Select(i => i.Header).Should().Equal("Rename…", "Clone…", "Remove", "Connect to…", "Add selector…", "Replace clip…");
                var replace = items.Single(i => (string?)i.Header == "Replace clip…");
                replace.Command.Should().BeSameAs(viewModel.ReplaceClipCommand);
                replace.CommandParameter.Should().Be("Wave", "the menu of a state replaces a clip in that state");
                var remove = items.Single(i => (string?)i.Header == "Remove");
                remove.Command.Should().BeSameAs(viewModel.RemoveStateCommand);
                remove.CommandParameter.Should().Be("Wave");
                remove.Command!.Execute(remove.CommandParameter);
            }
            finally
            {
                wave.ContextMenu.Close();
            }

            viewModel.Nodes.Select(n => n.Name).Should().Equal("entry", "Bow", "exit");
            viewModel.StatusText.Should().Be("removed state 'Wave' with 2 connection(s)");
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ARightClick_OpensTheMenuOfAState_AndNoMenuOnExitOrInAViewOnlyWindow(bool editable) =>
        WithEditorAsync((window, _, _) =>
        {
            window.CaptureRenderedFrame()?.Dispose();
            bool IsOpenAfterRightClick(string name)
            {
                var box = NodeButton(window, name);
                var point = Middle(box, window);
                window.MouseDown(point, MouseButton.Right);
                window.MouseUp(point, MouseButton.Right);
                bool open = box.ContextMenu!.IsOpen;
                box.ContextMenu.Close();
                return open;
            }

            IsOpenAfterRightClick("Wave").Should().Be(editable);
            IsOpenAfterRightClick("exit").Should().BeFalse("exit has nothing to offer");
            return Task.CompletedTask;
        }, editable);

    [Fact]
    public Task TheMenuOfALine_RemovesIt() =>
        WithEditorAsync((window, viewModel, _) =>
        {
            var line = window.GetVisualDescendants().OfType<Path>()
                .First(p => p.ContextMenu is not null && p.DataContext is AsmConnectionViewModel { From: "Wave", To: "Bow" });
            line.ContextMenu!.Open(line);
            try
            {
                var remove = line.ContextMenu.Items.OfType<MenuItem>().Should().ContainSingle().Subject;
                remove.Header.Should().Be("Remove");
                remove.Command!.Execute(remove.CommandParameter);
            }
            finally
            {
                line.ContextMenu.Close();
            }
            Lines(viewModel).Should().NotContain(("Wave", "Bow"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task Delete_RemovesTheSelectedConnection() =>
        WithEditorAsync((window, viewModel, _) =>
        {
            window.CaptureRenderedFrame()?.Dispose();
            var connection = viewModel.Connections.Single(c => c.From == "Wave" && c.To == "Bow");
            // The middle of the line, which no box covers.
            var (x0, y0) = connection.Points[0];
            var (x1, y1) = connection.Points[^1];
            var point = DiagramCanvas(window).TranslatePoint(new Point((x0 + x1) / 2, (y0 + y1) / 2), window)!.Value;

            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            viewModel.SelectedConnection.Should().BeSameAs(connection, "a click on a line selects it");
            window.UpdateLayout();
            window.GetVisualDescendants().OfType<Path>().Should().Contain(p => p.Name == "SelectedLine" && p.IsEffectivelyVisible);

            Press(window, Key.Delete, PhysicalKey.Delete);

            Lines(viewModel).Should().Equal(("entry", "Wave"), ("Bow", "exit"));
            viewModel.SelectedConnection.Should().BeNull();
            return Task.CompletedTask;
        });

    [Fact]
    public Task ClosingAModifiedWindow_Asks_AndCancelKeepsItOpen() =>
        WithEditorAsync(async (window, viewModel, dialogs) =>
        {
            await viewModel.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            dialogs.Answers.Enqueue(AsmCloseAnswer.Cancel);

            window.Close();

            dialogs.Asked.Should().Equal("close");
            closed.Should().BeFalse();
            window.IsVisible.Should().BeTrue();
            viewModel.IsModified.Should().BeTrue();
        });

    [Fact]
    public Task ClosingAfterDiscard_Closes() =>
        WithEditorAsync(async (window, viewModel, dialogs) =>
        {
            await viewModel.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            dialogs.Answers.Enqueue(AsmCloseAnswer.Discard);

            window.Close();

            dialogs.Asked.Should().Equal("close");
            closed.Should().BeTrue();
        });

    [Fact]
    public Task ClosingAWindowInWhichASaveRuns_WaitsForTheSave_AlsoWithNoUnsavedMark() =>
        WithEditorAsync(async (window, viewModel, dialogs) =>
        {
            var target = (FakeSaveTarget)viewModel.SaveTargetForTesting!;
            await viewModel.ConnectCommand.ExecuteAsync(("Bow", "Wave"));
            dialogs.Answers.Enqueue("/mods/override.package");
            await viewModel.SaveAsOverrideCommand.ExecuteAsync(null);
            viewModel.IsModified.Should().BeFalse();
            bool closed = false;
            window.Closed += (_, _) => closed = true;

            // The Save into the open package runs: the window stays open until it ends.
            target.Gate = new TaskCompletionSource();
            var save = viewModel.SaveCommand.ExecuteAsync(null);
            window.Close();
            closed.Should().BeFalse("the save still runs");

            target.Gate.SetResult();
            await save.WaitAsync(AsmEditorViewModelTests.Timeout); // A save that never ends must not hang the run.
            Dispatcher.UIThread.RunJobs();

            closed.Should().BeTrue();
            dialogs.Asked.Should().NotContain("close");
        });

    [Fact]
    public Task ClosingAnUnmodifiedWindow_AsksNothing() =>
        WithEditorAsync((window, _, dialogs) =>
        {
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            window.Close();
            closed.Should().BeTrue();
            dialogs.Asked.Should().BeEmpty();
            return Task.CompletedTask;
        });

    [Fact]
    public Task TheWindow_GivesItsOwnDialogs_ToAViewModelThatHasNone() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var session = new AsmEditSession(Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine), Instance, []);
            var viewModel = new AsmViewerViewModel(session, "key", AllClips, dialogs: null, new FakeSaveTarget(AsmPackageKind.Game), editable: true);
            viewModel.HasDialogs.Should().BeFalse();
            var window = new AsmViewerWindow(viewModel);
            try
            {
                viewModel.Dialogs.Should().BeOfType<AsmEditorDialogs>();
                window.Show();
                window.UpdateLayout();
                VisibleButtons(window).Select(b => b.Content as string).Should().Contain("Save as override")
                    .And.NotContain("Save", "a game package saves as an override");
            }
            finally
            {
                window.Close();
            }
        });

    private static (AsmInputDialog Dialog, TextBox Box, Button Ok) ShowInput(params AsmInputField[] fields)
    {
        var dialog = new AsmInputDialog("Test", fields);
        dialog.Show();
        dialog.UpdateLayout();
        var ok = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "OkButton");
        return (dialog, dialog.GetVisualDescendants().OfType<TextBox>().First(), ok);
    }

    private static IEnumerable<string?> Problems(Window dialog) =>
        dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("problem") && t.IsEffectivelyVisible).Select(t => t.Text);

    [Fact]
    public Task TheInputDialog_RefusesAnEmptyName_AndANameThatExists() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var (dialog, box, ok) = ShowInput(new AsmInputField("Name", AsmInputKind.Name) { Taken = ["Wave", "Bow"] });
            try
            {
                ok.IsEffectivelyEnabled.Should().BeFalse("the name is empty");
                Problems(dialog).Should().Equal("Enter a name.");

                box.Text = "Wave";
                dialog.UpdateLayout();
                ok.IsEffectivelyEnabled.Should().BeFalse();
                Problems(dialog).Should().Equal("'Wave' exists already.");

                box.Text = "Nod";
                dialog.UpdateLayout();
                ok.IsEffectivelyEnabled.Should().BeTrue();
                Problems(dialog).Should().BeEmpty();
                dialog.Values.Should().Equal("Nod");
            }
            finally
            {
                dialog.Close();
            }
        });

    [Fact]
    public Task TheInputDialog_RefusesALabelTwoTimes() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var (dialog, box, ok) = ShowInput(new AsmInputField("Labels", AsmInputKind.List) { Optional = true });
            try
            {
                ok.IsEffectivelyEnabled.Should().BeTrue("the list is optional");
                box.Text = "child, teen, child";
                dialog.UpdateLayout();
                ok.IsEffectivelyEnabled.Should().BeFalse();
                Problems(dialog).Should().Equal("'child' is in the list two times.");
                box.Text = "child, teen";
                dialog.UpdateLayout();
                ok.IsEffectivelyEnabled.Should().BeTrue();
            }
            finally
            {
                dialog.Close();
            }
        });
}
