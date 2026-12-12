// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/ReaderEditorPanel.cs and TGIBlockSelection.cs (the
// legacy editors of a binary field and of a TGI block index). Legacy has no counterpart of this class: its grid is a
// modal form that builds its editors again for each value, so they never listen to a row.

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// The subscription of a cell control of the property grid to the <see cref="PropertyItem.PropertyChanged"/> event
/// of the row that it shows.
/// </summary>
/// <remarks>
/// The row object of a cell stays when its value changes (a change from outside the grid, or a refresh after an edit of
/// another row), so the cell must learn of a change from the row. The invariant of this class: the handler is on the
/// row only while the control is in the visual tree, and on no other row. The control calls <see cref="SetRow"/> when
/// its row changes and <see cref="SetAttached"/> when it is attached to or detached from the visual tree; a detach
/// ends the subscription.
/// </remarks>
internal sealed class RowChangeSubscription(PropertyChangedEventHandler handler)
{
    private PropertyItem? _row;
    private bool _isAttached;

    /// <summary>Gets the row that has the handler now, or null.</summary>
    public PropertyItem? SubscribedRow { get; private set; }

    /// <summary>Sets the row that the control shows.</summary>
    public void SetRow(PropertyItem? row)
    {
        _row = row;
        Update();
    }

    /// <summary>Sets whether the control is in the visual tree.</summary>
    public void SetAttached(bool isAttached)
    {
        _isAttached = isAttached;
        Update();
    }

    private void Update()
    {
        var row = _isAttached ? _row : null;
        if (ReferenceEquals(row, SubscribedRow)) return;
        if (SubscribedRow != null) SubscribedRow.PropertyChanged -= handler;
        SubscribedRow = row;
        if (row != null) row.PropertyChanged += handler;
    }
}
