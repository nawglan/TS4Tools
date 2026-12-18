using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.UI.Views.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Layout of the SimData editor in a short and narrow preview pane (issue #283).
/// </summary>
/// <remarks>
/// No legacy counterpart: s4pe has no SimData editor.
/// </remarks>
public sealed class SimDataViewerLayoutTests
{
    /// <summary>
    /// The pane of a main window of 1270x740 is about 470 pixels wide and 230 high. Until issue #283 the raw data
    /// preview took the height of its text, so the row list had no height, and the box of a cell was cut off.
    /// </summary>
    [Theory]
    [InlineData(470, 230)]
    [InlineData(470, 400)]
    [InlineData(900, 600)]
    public Task TheRowsShow_AndTheBoxOfACellIsInsideTheList(double width, double height) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var vm = new SimDataViewerViewModel();
            vm.LoadResource(new SimDataResource(new ResourceKey(0x545AC67A, 0, 1), GetDataContractTests.OneRowSimData()));
            var view = new SimDataViewerView { DataContext = vm };
            var window = new Window { Width = width, Height = height, Content = view };
            try
            {
                window.Show();
                window.UpdateLayout();

                var box = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.DataContext is SimDataCellViewModel);
                var rows = box.FindAncestorOfType<ListBox>()!;
                var context = $"rows {rows.Bounds}, box {box.Bounds}, view {view.Bounds}";

                // The grid row of the list has at least 120 pixels. The list fills it but for its margin.
                (rows.Bounds.Height + rows.Margin.Top + rows.Margin.Bottom).Should().BeGreaterThanOrEqualTo(120, context);
                var topLeft = box.TranslatePoint(default, rows)!.Value;
                topLeft.X.Should().BeGreaterThanOrEqualTo(0, context);
                (topLeft.X + box.Bounds.Width).Should().BeLessThanOrEqualTo(rows.Bounds.Width, context);
                topLeft.Y.Should().BeGreaterThanOrEqualTo(0, context);
                (topLeft.Y + box.Bounds.Height).Should().BeLessThanOrEqualTo(rows.Bounds.Height, context);

                // The box is also inside the view: a list that starts below the pane has its height and shows nothing.
                var inView = box.TranslatePoint(default, view)!.Value;
                (inView.Y + box.Bounds.Height).Should().BeLessThanOrEqualTo(view.Bounds.Height, context);
            }
            finally
            {
                window.Close();
                vm.Dispose();
            }
        });
}
