// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// The viewer and editor window of a state machine is a TS4Tools addition.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Path = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;

namespace TS4Tools.UI.Views.Viewers;

/// <summary>
/// The viewer and editor of a state machine: the edit commands, the diagram, the inspector of the selected state, the
/// actors and parameters, and the problems.
/// </summary>
/// <remarks>
/// The bindings do most of the work. The code here handles what needs the visual tree: the zoom that fits the diagram
/// when the window opens, a click on the empty diagram or on a line, the drag from the handle of a box that adds a
/// connection, the context menus that have nothing to offer, Ctrl with the mouse wheel, a double click or Enter on a
/// reference (and bringing its target into view), the pick of a problem, and the question on close.
/// </remarks>
public partial class AsmViewerWindow : Window
{
    // The state that a drag from a handle started at, or null while no drag runs.
    private string? _dragFrom;

    // True after the view model allowed the close: the next Closing closes.
    private bool _closeConfirmed;

    // True while the question on close is open: a second close waits for its answer.
    private bool _closeAsking;

    public AsmViewerWindow()
    {
        InitializeComponent();
        LayoutUpdated += OnFirstLayoutUpdated;
        DiagramScroller.PointerPressed += OnDiagramPointerPressed;
        DiagramCanvas.AddHandler(PointerPressedEvent, OnCanvasPointerPressed, RoutingStrategies.Bubble);
        DiagramCanvas.PointerMoved += OnCanvasPointerMoved;
        DiagramCanvas.PointerReleased += OnCanvasPointerReleased;
        DiagramCanvas.PointerCaptureLost += OnCanvasPointerCaptureLost;
        // Tunnel, so that a menu with nothing to offer is stopped before it opens.
        AddHandler(ContextRequestedEvent, OnContextRequested, RoutingStrategies.Tunnel);
        Closing += OnWindowClosing;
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

    /// <summary>
    /// Opens the window on <paramref name="viewModel"/>. An editable view model without dialogs gets the dialogs of
    /// this window (<see cref="AsmEditorDialogs"/>).
    /// </summary>
    public AsmViewerWindow(AsmViewerViewModel viewModel)
        : this()
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        if (viewModel.IsEditable && !viewModel.HasDialogs)
            viewModel.Dialogs = new AsmEditorDialogs(this, viewModel);
        DataContext = viewModel;
    }

    private AsmViewerViewModel? ViewModel => DataContext as AsmViewerViewModel;

    protected override void OnClosed(EventArgs e)
    {
        LayoutUpdated -= OnFirstLayoutUpdated;
        DiagramScroller.PointerPressed -= OnDiagramPointerPressed;
        DiagramCanvas.RemoveHandler(PointerPressedEvent, OnCanvasPointerPressed);
        DiagramCanvas.PointerMoved -= OnCanvasPointerMoved;
        DiagramCanvas.PointerReleased -= OnCanvasPointerReleased;
        DiagramCanvas.PointerCaptureLost -= OnCanvasPointerCaptureLost;
        RemoveHandler(ContextRequestedEvent, OnContextRequested);
        Closing -= OnWindowClosing;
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

    /// <summary>
    /// A click on a line of an editable diagram selects the line. A click in the diagram area outside the boxes, the
    /// lines and the scroll bars clears the selection.
    /// </summary>
    private void OnDiagramPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ViewModel is not { } viewModel)
            return;
        if (e.Source is Path { DataContext: AsmConnectionViewModel connection } path && path.Classes.Contains("hit"))
        {
            if (viewModel.IsEditable)
                viewModel.SelectedConnection = connection;
            return;
        }
        if (e.Source is Visual source
            && (source.FindAncestorOfType<Button>(includeSelf: true) is not null || source.FindAncestorOfType<ScrollBar>(includeSelf: true) is not null))
            return;
        viewModel.SelectStateCommand.Execute(null);
        viewModel.SelectedConnection = null;
    }

    /// <summary>A press with the left button on the handle of a box starts a drag: a line follows the pointer.</summary>
    private void OnCanvasPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is not Ellipse { DataContext: AsmNodeViewModel node } handle
            || !handle.Classes.Contains("handle")
            || ViewModel is not { IsEditable: true }
            || !e.GetCurrentPoint(DiagramCanvas).Properties.IsLeftButtonPressed)
            return;
        _dragFrom = node.Name;
        var start = new Point(node.X + node.Width, node.Y + (node.Height / 2));
        DragLine.StartPoint = start;
        DragLine.EndPoint = start;
        DragLine.IsVisible = true;
        e.Pointer.Capture(DiagramCanvas);
        // Not a click on the empty diagram.
        e.Handled = true;
    }

    private void OnCanvasPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragFrom is not null)
            DragLine.EndPoint = e.GetPosition(DiagramCanvas);
    }

    /// <summary>A drop on another state (or on <c>exit</c>) adds a connection to it. A drop elsewhere does nothing.</summary>
    private void OnCanvasPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragFrom is not { } from)
            return;
        var at = e.GetPosition(DiagramCanvas);
        EndDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
        if (ViewModel is not { } viewModel)
            return;
        var target = viewModel.Nodes.FirstOrDefault(n => n.Kind is AsmNodeKind.State or AsmNodeKind.Exit
            && n.X <= at.X && at.X <= n.X + n.Width && n.Y <= at.Y && at.Y <= n.Y + n.Height);
        if (target is not null && target.Name != from)
            viewModel.ConnectCommand.Execute((from, target.Name));
    }

    private void OnCanvasPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndDrag();

    private void EndDrag()
    {
        _dragFrom = null;
        DragLine.IsVisible = false;
    }

    /// <summary>
    /// Stops a context menu that has nothing to offer: every menu of a window for viewing only, the menu of
    /// <c>exit</c> and of a state that is not declared, and the menu of a tree item without a command.
    /// </summary>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Visual source
            || source.GetSelfAndVisualAncestors().OfType<Control>().FirstOrDefault(c => c.ContextMenu is not null) is not { } owner)
            return;
        bool editable = ViewModel is { IsEditable: true };
        bool offers = owner.DataContext switch
        {
            AsmNodeViewModel node => editable && node.Kind is AsmNodeKind.State or AsmNodeKind.Entry,
            AsmConnectionViewModel => editable,
            AsmTreeItemViewModel item => item.CanSetClip || item.CanRemove || item.CanUnshare || item.CanAddChoice,
            _ => true,
        };
        if (!offers)
            e.Handled = true;
    }

    /// <summary>
    /// Asks before a window with edits that are not saved closes. The question is asynchronous: this close is
    /// cancelled, and the window closes again when the answer allows it. When the application or the owner window
    /// closes, the main window asked already.
    /// </summary>
    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        // A save that runs counts too, also with no unsaved mark (a Save after a save as override): the close waits
        // for it, so that the save never goes on for a window that is closed.
        if (_closeConfirmed
            || ViewModel is not { } viewModel
            || !(viewModel.IsModified || viewModel.IsSaving)
            || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown or WindowCloseReason.OwnerWindowClosing)
            return;
        e.Cancel = true;
        if (_closeAsking)
            return;
        _closeAsking = true;
        try
        {
            if (await viewModel.ConfirmCloseAsync())
            {
                _closeConfirmed = true;
                Close();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The handler of the application records the exception in the crash log and reports it in the main
            // window (App.OnUnhandledException). This window is the one that the user acted in, so it says it too.
            viewModel.StatusText = $"The window was not closed: {ErrorText.Of(ex)}";
            throw;
        }
        finally
        {
            _closeAsking = false;
        }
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
