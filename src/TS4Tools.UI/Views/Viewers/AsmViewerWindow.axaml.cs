// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// The read-only viewer window of a state machine is a TS4Tools addition.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;

namespace TS4Tools.UI.Views.Viewers;

/// <summary>
/// The read-only viewer of a state machine: the diagram, the inspector of the selected state, and the problems.
/// </summary>
/// <remarks>
/// The bindings do most of the work. The code here handles the input that needs the visual tree: a click on the empty
/// diagram, Ctrl with the mouse wheel, a double click or Enter on a reference, and the selection of a problem.
/// </remarks>
public partial class AsmViewerWindow : Window
{
    public AsmViewerWindow()
    {
        InitializeComponent();
        DiagramCanvas.PointerPressed += OnDiagramPointerPressed;
        // Tunnel, so that the zoom comes before the scroll viewer scrolls.
        DiagramScroller.AddHandler(PointerWheelChangedEvent, OnDiagramPointerWheelChanged, RoutingStrategies.Tunnel);
        ContentTree.DoubleTapped += OnContentTreeDoubleTapped;
        ContentTree.KeyDown += OnContentTreeKeyDown;
        ProblemList.SelectionChanged += OnProblemListSelectionChanged;
    }

    public AsmViewerWindow(AsmViewerViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    private AsmViewerViewModel? ViewModel => DataContext as AsmViewerViewModel;

    protected override void OnClosed(EventArgs e)
    {
        DiagramCanvas.PointerPressed -= OnDiagramPointerPressed;
        DiagramScroller.RemoveHandler(PointerWheelChangedEvent, OnDiagramPointerWheelChanged);
        ContentTree.DoubleTapped -= OnContentTreeDoubleTapped;
        ContentTree.KeyDown -= OnContentTreeKeyDown;
        ProblemList.SelectionChanged -= OnProblemListSelectionChanged;
        base.OnClosed(e);
    }

    /// <summary>A click on the diagram outside the boxes clears the selection.</summary>
    private void OnDiagramPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;
        ViewModel?.SelectStateCommand.Execute(null);
    }

    private void OnDiagramPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || ViewModel is not { } viewModel || e.Delta.Y == 0)
            return;
        if (e.Delta.Y > 0)
            viewModel.ZoomInCommand.Execute(null);
        else
            viewModel.ZoomOutCommand.Execute(null);
        e.Handled = true;
    }

    private void OnContentTreeDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is AsmTreeItemViewModel item)
            GoToReference(item);
    }

    private void OnContentTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ContentTree.SelectedItem is AsmTreeItemViewModel item && GoToReference(item))
            e.Handled = true;
    }

    /// <summary>Goes to the target of a reference item. Returns false for another item.</summary>
    private bool GoToReference(AsmTreeItemViewModel item)
    {
        if (item.Kind != AsmTreeItemKind.Reference || ViewModel is not { } viewModel)
            return false;
        viewModel.GoToReferenceCommand.Execute(item);
        return true;
    }

    private void OnProblemListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ProblemList.SelectedItem is AsmProblemViewModel problem)
            ViewModel?.SelectProblemCommand.Execute(problem);
    }
}
