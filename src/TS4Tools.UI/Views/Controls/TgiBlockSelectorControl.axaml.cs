using Avalonia;
using Avalonia.Controls;
using TS4Tools.Extensions;

namespace TS4Tools.UI.Views.Controls;

/// <summary>
/// Inline dropdown selector for TGI block indices.
/// Shows a ComboBox with formatted TGI block entries.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/TGIBlockSelection.cs
/// In legacy s4pe, this was a modal dialog with a ListBox showing TGI blocks.
/// The Avalonia version uses an inline ComboBox for better UX.
/// </remarks>
public partial class TgiBlockSelectorControl : UserControl
{
    private readonly RowChangeSubscription _rowSubscription;

    /// <summary>True while the code fills the combo box: a selection change then is not a choice of the user.</summary>
    private bool _updating;

    public TgiBlockSelectorControl()
    {
        InitializeComponent();
        _rowSubscription = new RowChangeSubscription(OnRowChanged);
        // The combo box is a part of this control and lives as long as it, so this handler is never removed.
        TgiComboBox.SelectionChanged += OnSelectionChanged;
    }

    private PropertyItem? Row => DataContext as PropertyItem;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _rowSubscription.SetRow(Row);
        UpdateComboBoxItems();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _rowSubscription.SetAttached(true);
        // The row can have changed while the control was not attached.
        UpdateComboBoxItems();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _rowSubscription.SetAttached(false);
    }

    /// <summary>
    /// The row raises <see cref="PropertyItem.TgiBlockIndex"/> on each change and each refresh, also when only its
    /// block list may have changed, so the items are built again each time.
    /// </summary>
    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PropertyItem.TgiBlockIndex)) UpdateComboBoxItems();
    }

    /// <summary>
    /// Writes a choice of the user into the row.
    /// </summary>
    /// <remarks>
    /// Only an enabled box takes a choice of the user. A disabled box shows a reason text or a read-only row, and a
    /// selection change in it must never be written. The test of <c>_updating</c> alone does not see every selection
    /// that this control sets itself: when the DataContext of the control changes, the combo box holds a selection
    /// that was set meanwhile and raises its change only after <see cref="OnDataContextChanged"/> returned
    /// (SelectingItemsControl.OnDataContextEndUpdate), when <c>_updating</c> is false again. For a list of blocks that
    /// late change selects the index of the row, so nothing is written. For a reason text it selects item 0, and
    /// without this test a row with a stored index other than 0 would get 0 written when its cell is shown.
    /// </remarks>
    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updating || !TgiComboBox.IsEnabled || Row is not { } item || TgiComboBox.SelectedIndex < 0) return;
        if (TgiComboBox.SelectedIndex == item.TgiBlockIndex) return;
        item.TgiBlockIndex = TgiComboBox.SelectedIndex;

        // A row that refused the write (a setter that throws, a disposed row) raises nothing, so the combo box
        // would keep the choice that was not written. Show the index of the row again.
        if (TgiComboBox.SelectedIndex != item.TgiBlockIndex) UpdateComboBoxItems();
    }

    private void UpdateComboBoxItems()
    {
        _updating = true;
        try
        {
            FillComboBox(Row);
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>
    /// Shows <paramref name="reason"/> in the disabled combo box, for a row with no block to choose. The item must
    /// be selected: a new list of items has no selection, and the closed box shows only the selected item, so the
    /// reason would not be on screen. The box is disabled first, so that the selection of the reason is never taken
    /// as a choice of the user, also when the combo box raises it late (see <see cref="OnSelectionChanged"/>).
    /// </summary>
    private void ShowReason(string reason)
    {
        TgiComboBox.IsEnabled = false;
        TgiComboBox.ItemsSource = new[] { reason };
        TgiComboBox.SelectedIndex = 0;
    }

    private void FillComboBox(PropertyItem? item)
    {
        var blocks = item?.TgiBlockList;
        if (item == null || blocks == null)
        {
            ShowReason("(no TGI list)");
            return;
        }

        if (blocks.Count == 0)
        {
            ShowReason("(empty TGI list)");
            return;
        }

        // A read-only row (no setter, or a grid that cannot change the resource) refuses the write, so the choice is
        // not offered there. The list is read once (above) and passed on: each read is a call by reflection.
        TgiComboBox.IsEnabled = !item.IsReadOnly;
        var items = new List<string>();
        int index = 0;

        foreach (var tgiBlock in blocks)
        {
            var formatted = FormatTgiBlock(index, tgiBlock);
            items.Add(formatted);
            index++;
        }

        // A list with the same entries is not set again, so the open drop-down of the user stays as it is.
        if (TgiComboBox.ItemsSource is not List<string> shown || !shown.SequenceEqual(items))
            TgiComboBox.ItemsSource = items;
        TgiComboBox.SelectedIndex = item.TgiBlockIndex;
    }

    /// <summary>
    /// Formats a TGI block for display in the ComboBox.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/s4piControls/TGIBlockCombo/TGIBlockCombo.cs lines 69-75
    /// (MakeItem: the text of the block, then the tag of its resource type in parentheses, and no tag for a type
    /// that ExtList does not know). The tag comes from the extension list of the application (<see cref="ExtList"/>),
    /// as in legacy; a type that the list does not know gets no tag here either.
    /// Planned difference from legacy: the item is "[index] tag (0xType:0xGroup:0xInstance)". The index is the value
    /// that the row stores, so the user sees which number a choice writes, and the tag comes first because the type
    /// is what a user looks for in a long list. A block of a type that is not a TGI value shows as its own text, as
    /// the legacy item starts with it.
    /// </remarks>
    private static string FormatTgiBlock(int index, object tgiBlock)
    {
        // TgiParts finds the type, group and instance of a block type once and keeps them, and the grid formats a
        // TGI value with it too, so the two texts cannot differ. It takes every block type of the wrappers and of the
        // legacy API (uint type, uint group, ulong instance). A block of another type shows as its own text.
        if (!TgiParts.TryGet(tgiBlock.GetType(), out var parts))
            return $"[{index}] {tgiBlock}";

        var (type, group, instance) = parts.Read(tgiBlock);
        string tag = ExtList.IsKnown(type) ? ExtList.GetTag(type) + " " : string.Empty;
        return $"[{index}] {tag}(0x{type:X8}:0x{group:X8}:0x{instance:X16})";
    }
}
