// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// The read-only viewer window of a state machine is a TS4Tools addition.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;

namespace TS4Tools.UI.Views.Viewers;

/// <summary>
/// The read-only viewer of a state machine: the diagram, the inspector of the selected state, and the problems.
/// </summary>
/// <remarks>
/// The bindings do most of the work. The code here handles what needs the visual tree: the zoom that fits the diagram
/// when the window opens, a click on the empty diagram, Ctrl with the mouse wheel, a double click or Enter on a
/// reference (and bringing its target into view), and the pick of a problem.
/// </remarks>
public partial class AsmViewerWindow : Window
{
    public AsmViewerWindow()
    {
        InitializeComponent();
        LayoutUpdated += OnFirstLayoutUpdated;
        DiagramScroller.PointerPressed += OnDiagramPointerPressed;
        // Tunnel, so that the zoom comes before the scroll viewer scrolls.
        DiagramScroller.AddHandler(PointerWheelChangedEvent, OnDiagramPointerWheelChanged, RoutingStrategies.Tunnel);
        ContentTree.DoubleTapped += OnContentTreeDoubleTapped;
        // Also when a tree item has handled the key.
        ContentTree.AddHandler(KeyDownEvent, OnContentTreeKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
        ProblemList.SelectionChanged += OnProblemListSelectionChanged;
        // Also when the list item has handled the event.
        ProblemList.AddHandler(PointerReleasedEvent, OnProblemListPointerReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        ProblemList.AddHandler(KeyDownEvent, OnProblemListKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    public AsmViewerWindow(AsmViewerViewModel viewModel)
        : this()
    {
        DataContext = viewModel;
    }

    private AsmViewerViewModel? ViewModel => DataContext as AsmViewerViewModel;

    protected override void OnClosed(EventArgs e)
    {
        LayoutUpdated -= OnFirstLayoutUpdated;
        DiagramScroller.PointerPressed -= OnDiagramPointerPressed;
        DiagramScroller.RemoveHandler(PointerWheelChangedEvent, OnDiagramPointerWheelChanged);
        ContentTree.DoubleTapped -= OnContentTreeDoubleTapped;
        ContentTree.RemoveHandler(KeyDownEvent, OnContentTreeKeyDown);
        ProblemList.SelectionChanged -= OnProblemListSelectionChanged;
        ProblemList.RemoveHandler(PointerReleasedEvent, OnProblemListPointerReleased);
        ProblemList.RemoveHandler(KeyDownEvent, OnProblemListKeyDown);
        base.OnClosed(e);
    }

    /// <summary>
    /// After the first layout, fits the zoom to the visible diagram area one time. A later resize keeps the zoom.
    /// </summary>
    private void OnFirstLayoutUpdated(object? sender, EventArgs e)
    {
        var viewport = DiagramScroller.Viewport;
        if (ViewModel is not { } viewModel || viewport.Width <= 0 || viewport.Height <= 0)
            return;
        LayoutUpdated -= OnFirstLayoutUpdated;
        viewModel.FitZoom(viewport.Width, viewport.Height);
    }

    /// <summary>A click in the diagram area outside the boxes and the scroll bars clears the selection.</summary>
    private void OnDiagramPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual source
            && (source.FindAncestorOfType<Button>(includeSelf: true) is not null || source.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null))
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
        if (e.Key == Key.Enter
            && e.Source is Visual source
            && source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is AsmTreeItemViewModel item
            && GoToReference(item))
        {
            e.Handled = true;
        }
    }

    /// <summary>Goes to the target of a reference item. Returns false for another item.</summary>
    private bool GoToReference(AsmTreeItemViewModel item)
    {
        if (item.Kind != AsmTreeItemKind.Reference || ViewModel is not { } viewModel)
            return false;
        viewModel.GoToReferenceCommand.Execute(item);
        BringSelectedTreeItemIntoView();
        return true;
    }

    /// <summary>Scrolls the content tree so that the selected item shows. The command may have opened its branch.</summary>
    private void BringSelectedTreeItemIntoView()
    {
        ContentTree.UpdateLayout();
        ContentTree.GetVisualDescendants().OfType<TreeViewItem>()
            .FirstOrDefault(t => t.DataContext is AsmTreeItemViewModel { IsSelected: true })
            ?.BringIntoView();
    }

    // The list keeps its selection, so that the arrow keys work. A new selection picks its problem; a click or Enter
    // on the selected problem picks it again (after a click on another box, it selects its state again).
    private void OnProblemListSelectionChanged(object? sender, SelectionChangedEventArgs e) => PickSelectedProblem();

    private void OnProblemListPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left
            && e.Source is Visual source
            && source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { IsSelected: true })
        {
            PickSelectedProblem();
        }
    }

    private void OnProblemListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ProblemList.SelectedItem is AsmProblemViewModel)
        {
            PickSelectedProblem();
            e.Handled = true;
        }
    }

    private void PickSelectedProblem()
    {
        if (ProblemList.SelectedItem is AsmProblemViewModel problem)
            ViewModel?.SelectProblemCommand.Execute(problem);
    }
}
