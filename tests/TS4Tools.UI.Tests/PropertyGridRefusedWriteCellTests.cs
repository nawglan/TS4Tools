using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Controls;
using TS4Tools.UI.Views.Editors;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// A cell of the property grid shows the value of the property after the setter refused a write (issue #282).
/// </summary>
/// <remarks>
/// A view model test cannot see this: the row keeps its value, and the defect is that the control does not. The
/// binding of Avalonia keeps the last value that it gave to the control, and it does not give the control a value
/// again that is equal to it. So these tests show the real view in a headless window and read the controls. No legacy
/// counterpart: the legacy grid (legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs) is the
/// WinForms PropertyGrid, which reads the value again after each edit.
/// </remarks>
public sealed class PropertyGridRefusedWriteCellTests
{
    private static (Window Window, PropertyGridEditorView View, PropertyGridViewModel Grid) Show(object target)
    {
        var grid = new PropertyGridViewModel();
        grid.LoadResource(target);
        var view = new PropertyGridEditorView { DataContext = grid };
        var window = new Window { Width = 800, Height = 600, Content = view };
        try
        {
            window.Show();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            return (window, view, grid);
        }
        catch
        {
            window.Close();
            grid.Dispose();
            throw;
        }
    }

    private static T Cell<T>(Control view, string row) where T : Control =>
        view.GetVisualDescendants().OfType<T>().Single(c => c.DataContext is PropertyItem item && item.Name == row);

    [Fact]
    public Task CheckBox_ARefusedWrite_ShowsTheValueOfTheProperty() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var box = Cell<CheckBox>(view, nameof(RefusingCells.Flag));
            box.IsChecked.Should().BeFalse();

            box.IsChecked = true;
            Dispatcher.UIThread.RunJobs();

            target.Flag.Should().BeFalse("the setter refused the value");
            grid.StatusMessage.Should().Be("Not changed: Flag: The value cannot change.");
            box.IsChecked.Should().BeFalse("the cell shows the value of the property, not the refused value");

            // The next click tries the write again, and it is refused again.
            box.IsChecked = true;
            Dispatcher.UIThread.RunJobs();

            target.Flag.Should().BeFalse();
            box.IsChecked.Should().BeFalse();
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    [Fact]
    public Task TextBox_ARefusedWrite_ShowsTheValueOfTheProperty() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var text = Cell<TextBox>(view, nameof(RefusingCells.Number));
            var other = Cell<TextBox>(view, nameof(RefusingCells.Free));
            text.Text.Should().Be("0x00000001");

            Commit(text, other, "0x00000002");

            target.Number.Should().Be(1u, "the setter refused the value");
            grid.StatusMessage.Should().Be("Not changed: Number: The value cannot change.");
            text.Text.Should().Be("0x00000001", "the cell shows the value of the property, not the refused text");
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    [Fact]
    public Task TextBox_ATextThatDoesNotParse_IsReported_AndTheCellShowsTheValueOfTheProperty() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var text = Cell<TextBox>(view, nameof(RefusingCells.Free));
            var other = Cell<TextBox>(view, nameof(RefusingCells.Number));

            Commit(text, other, "not a number");

            target.Free.Should().Be(1u);
            grid.StatusMessage.Should().Be("Not changed: Free: \"not a number\" is not a value of type uint.");
            text.Text.Should().Be("0x00000001");

            // A write that is written still shows the value as the grid formats it, and ends the error.
            Commit(text, other, "5");

            target.Free.Should().Be(5u);
            text.Text.Should().Be("0x00000005");
            grid.StatusMessage.Should().NotStartWith("Not changed");
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    [Fact]
    public Task EnumBox_ARefusedWrite_ShowsTheValueOfTheProperty() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var box = Cell<ComboBox>(view, nameof(RefusingCells.Kind));
            box.SelectedItem.Should().Be(nameof(CellKind.First));

            box.SelectedItem = nameof(CellKind.Second);
            Dispatcher.UIThread.RunJobs();

            target.Kind.Should().Be(CellKind.First, "the setter refused the value");
            grid.StatusMessage.Should().Be("Not changed: Kind: The value cannot change.");
            box.SelectedItem.Should().Be(nameof(CellKind.First), "the cell shows the value of the property");
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    /// <summary>
    /// The handler of a cell is on its row only while the cell is in the visual tree, so a cell that left the tree
    /// does not keep its row alive and is not reset. When it is attached again, it listens again.
    /// </summary>
    /// <remarks>
    /// The tree view of the grid builds new cells when it is attached again, so this test moves a cell of its own, set
    /// up as the template of the grid sets up the check box.
    /// </remarks>
    [Fact]
    public Task Cell_ThatLeavesTheVisualTree_StopsListening_AndListensAgainWhenItIsBack() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        using var grid = new PropertyGridViewModel();
        grid.LoadResource(new RefusingCells());
        var row = grid.Properties.Single(p => p.Name == nameof(RefusingCells.Flag));
        var box = new CheckBox { DataContext = row };
        box.Bind(CheckBox.IsCheckedProperty, new ReflectionBinding(nameof(PropertyItem.BoolValue)) { Mode = BindingMode.TwoWay });
        RefusedWriteReset.SetIsEnabled(box, true);
        var panel = new StackPanel();
        var window = new Window { Width = 400, Height = 300, Content = panel };
        window.Show();
        try
        {
            RefusedWriteReset.ListenedRow(box).Should().BeNull("the cell is not in the tree yet");

            panel.Children.Add(box);
            Dispatcher.UIThread.RunJobs();
            RefusedWriteReset.ListenedRow(box).Should().BeSameAs(row);

            panel.Children.Remove(box);
            Dispatcher.UIThread.RunJobs();
            RefusedWriteReset.ListenedRow(box).Should().BeNull();

            panel.Children.Add(box);
            Dispatcher.UIThread.RunJobs();
            RefusedWriteReset.ListenedRow(box).Should().BeSameAs(row);

            box.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            row.WriteError.Should().NotBeNull();
            box.IsChecked.Should().BeFalse("the cell is reset again after it came back");

            RefusedWriteReset.SetIsEnabled(box, false);
            RefusedWriteReset.ListenedRow(box).Should().BeNull("a cell that turns it off stops listening");
        }
        finally
        {
            window.Close();
        }
    });

    /// <summary>A cell whose row changes listens to the new row only, and shows the value of the new row.</summary>
    [Fact]
    public Task Cell_WhoseRowChanges_ListensToTheNewRow_AndShowsItsValue() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var box = Cell<CheckBox>(view, nameof(RefusingCells.Flag));
            var oldRow = (PropertyItem)box.DataContext!;
            var newRow = grid.Properties.Single(p => p.Name == nameof(RefusingCells.FreeFlag));

            oldRow.BoolValue = true;          // refused: posts a reset for the old row
            box.DataContext = newRow;
            Dispatcher.UIThread.RunJobs();

            RefusedWriteReset.ListenedRow(box).Should().BeSameAs(newRow);
            box.IsChecked.Should().BeTrue("the cell shows the value of its new row");
            oldRow.WriteError.Should().NotBeNull();
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    /// <summary>
    /// A flag of a [Flags] row is a child row with a check box. When the setter of the row refuses the flag, the check
    /// box of the flag shows the value again, and the error climbs to the row. The text box of that row keeps text that
    /// the user typed and did not commit yet.
    /// </summary>
    [Fact]
    public Task ChildRow_ThatRefuses_ResetsItsCell_AndKeepsUncommittedTextOfTheParentCell() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var parent = grid.Properties.Single(p => p.Name == nameof(RefusingCells.Options));
            parent.IsExpanded = true;
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var flagBox = Cell<CheckBox>(view, nameof(CellOptions.B));
            var parentText = Cell<TextBox>(view, nameof(RefusingCells.Options));
            var shownText = parentText.Text;

            flagBox.IsChecked = true;
            Dispatcher.UIThread.RunJobs();

            target.Options.Should().Be(CellOptions.A);
            grid.StatusMessage.Should().Be("Not changed: B: The value cannot change.");
            flagBox.IsChecked.Should().BeFalse("the flag cell shows the value of the flag");
            parentText.Text.Should().Be(shownText);

            // The user types in the cell of the row and has not left it. A refusal of the flag must keep that text.
            parentText.Focus();
            parentText.Text = "typed";
            ((PropertyItem)flagBox.DataContext!).BoolValue = true;
            Dispatcher.UIThread.RunJobs();

            parentText.IsKeyboardFocusWithin.Should().BeTrue();
            parentText.Text.Should().Be("typed", "a reset must not replace text that the user did not commit");
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    /// <summary>
    /// A text that the row takes but shows in another form: the value does not change, so no change signal gives the
    /// text back. The box shows the form of the grid when it loses the focus.
    /// </summary>
    [Fact]
    public Task TextBox_ATextOfTheSameValue_ShowsTheFormOfTheGrid() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var text = Cell<TextBox>(view, nameof(RefusingCells.Free));
            var other = Cell<TextBox>(view, nameof(RefusingCells.Number));

            Commit(text, other, "1");

            target.Free.Should().Be(1u);
            text.Text.Should().Be("0x00000001");
            grid.StatusMessage.Should().NotStartWith("Not changed");
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    /// <summary>
    /// The context menu of a text box (Cut, Copy, Paste) takes the focus, so the box loses it and its binding writes
    /// the half-typed text. The box keeps that text while the menu is open, so that a paste lands in it. The next real
    /// loss of the focus resets the box.
    /// </summary>
    [Fact]
    public Task TextBox_WithItsContextMenuOpen_KeepsTheTypedText_AndIsResetAtTheNextLossOfFocus() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var text = Cell<TextBox>(view, nameof(RefusingCells.Free));
            var other = Cell<TextBox>(view, nameof(RefusingCells.Number));
            var menu = text.ContextFlyout;
            menu.Should().NotBeNull("the theme gives a text box its Cut, Copy and Paste menu");

            text.Focus();
            text.Text = "0x";
            window.CaptureRenderedFrame()?.Dispose();
            var point = text.TranslatePoint(new Point(text.Bounds.Width / 2, text.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Right);
            window.MouseUp(point, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();

            menu!.IsOpen.Should().BeTrue("a right click opens the menu of the text box");
            text.IsKeyboardFocusWithin.Should().BeFalse("the menu has the focus, as in the application");
            text.Text.Should().Be("0x", "the user still edits the text");
            grid.StatusMessage.Should().Be("Not changed: Free: \"0x\" is not a value of type uint.",
                "the binding writes the text when the menu takes the focus; this class cannot stop that write");

            menu.Hide();
            Dispatcher.UIThread.RunJobs();
            text.IsKeyboardFocusWithin.Should().BeTrue("closing the menu gives the focus back to the box");
            text.Text.Should().Be("0x");

            // The text still does not parse, and the row keeps its value, so no change signal gives the box the value
            // of the row. The binding compares the text with the value that it read last, not with the text that it
            // wrote, so it writes "0x" again. Both the reset of that refusal and the reset of the loss of the focus give
            // the box the value of the row; each one alone is enough.
            other.Focus();
            Dispatcher.UIThread.RunJobs();

            target.Free.Should().Be(1u);
            text.Text.Should().Be("0x00000001", "the next real loss of the focus resets the box");
        }
        finally
        {
            window.Close();
            grid.Dispose();
        }
    });

    /// <summary>Types <paramref name="value"/> into <paramref name="box"/> and moves the focus away, as a user does.</summary>
    private static void Commit(TextBox box, Control other, string value)
    {
        box.Focus();
        box.Text = value;
        other.Focus();
        Dispatcher.UIThread.RunJobs();
    }

    [Flags]
    public enum CellOptions
    {
        None = 0,
        A = 1,
        B = 2,
    }

    public enum CellKind
    {
        First,
        Second,
    }

    private sealed class RefusingCells
    {
        private bool _flag;
        private uint _number = 1;
        private CellKind _kind;
        private CellOptions _options = CellOptions.A;

        public bool Flag
        {
            get => _flag;
            set => _flag = value == _flag ? value : throw new InvalidOperationException("The value cannot change.");
        }

        public uint Number
        {
            get => _number;
            set => _number = value == _number ? value : throw new InvalidOperationException("The value cannot change.");
        }

        public CellKind Kind
        {
            get => _kind;
            set => _kind = value == _kind ? value : throw new InvalidOperationException("The value cannot change.");
        }

        public uint Free { get; set; } = 1;

        public bool FreeFlag { get; set; } = true;

        public CellOptions Options
        {
            get => _options;
            set => _options = value == _options ? value : throw new InvalidOperationException("The value cannot change.");
        }
    }
}
