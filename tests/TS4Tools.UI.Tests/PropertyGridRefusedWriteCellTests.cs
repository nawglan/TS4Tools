using Avalonia.Controls;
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
        window.Show();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return (window, view, grid);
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
    /// The handler of a cell is on its row only while the cell is in the visual tree, so a cell that left the grid
    /// does not keep its row alive and is not reset.
    /// </summary>
    [Fact]
    public Task Cell_ThatLeavesTheVisualTree_NoLongerListensToItsRow() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        var target = new RefusingCells();
        var (window, view, grid) = Show(target);
        try
        {
            var box = Cell<CheckBox>(view, nameof(RefusingCells.Flag));
            RefusedWriteReset.IsListening(box).Should().BeTrue();

            window.Content = null;
            Dispatcher.UIThread.RunJobs();

            RefusedWriteReset.IsListening(box).Should().BeFalse();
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
    }
}
