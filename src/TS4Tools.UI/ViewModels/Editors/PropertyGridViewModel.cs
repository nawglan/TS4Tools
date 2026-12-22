using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Views.Controls;

namespace TS4Tools.UI.ViewModels.Editors;

/// <summary>
/// ViewModel for the property grid editor.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs
/// This provides a reflection-based property editor for any resource wrapper. Rows expand to nested objects,
/// list elements (with add/insert/copy/delete, legacy NewGridForm) and flag bits; edits anywhere in the tree
/// bubble up as a Value change of the top-level row (see <see cref="PropertyItem"/>).
/// Edits are made directly on the wrapper; <see cref="PropertyValueChanged"/> lets the main
/// window mark the resource as having uncommitted edits, mirroring how legacy s4pe's grid
/// edits raise ResourceChanged and are written back by Commit
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3008-3029 controlPanel1_GridClick,
/// lines 3060-3073 controlPanel1_CommitClick).
/// <para>
/// The grid also follows a change of the wrapper that another editor makes (issue #262 point 1): it subscribes to
/// <see cref="IResource.Changed"/> and shows the new values (<see cref="OnChangeSourceChanged"/>). Planned difference
/// from legacy: the s4pe grid has no such subscription. It is a modal form (MainForm.cs lines 3008-3029: the main form
/// is disabled while NewGridForm.ShowDialog runs, and the resource is selected again after it, so that the preview is
/// built again), and the legacy text control is read-only (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs
/// lines 474-534, TextControl). So no other editor can write into the wrapper while the legacy grid shows it. The
/// port shows the grid beside an editor that can write (the text, STBL and name map editors). Without the
/// subscription the grid shows old values, and an edit in a row with an old value writes over the edit of the other
/// editor.
/// </para>
/// <para>
/// Planned difference from legacy: a resource type can make the whole grid read-only (<see cref="IsReadOnly"/>). Legacy
/// decides that a field is read-only only by "the property has no setter"
/// (legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 194-199, canWrite, and lines 286-295,
/// TypedValuePropertyDescriptor.IsReadOnly), and the setters of legacy SimData mark the resource changed
/// (legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 301-313, 481-491 and 669-685), so a
/// legacy grid edit is written. Some wrappers of this port write the bytes that they read, not their model objects
/// (SimData while no cell was edited, and the wrappers whose writer returns the stored bytes). For them a grid edit
/// would be shown and never saved, and a viewer beside the grid would show the old value (issue #262 point 2). Such a
/// wrapper class carries <see cref="ReadOnlyAttribute"/> with <c>true</c>, and the grid then offers no edit at all.
/// </para>
/// </remarks>
public partial class PropertyGridViewModel : ViewModelBase, IDisposable
{
    private bool _disposed;
    private bool _refreshingRows;
    private object? _target;
    private IResource? _changeSource;
    private readonly EventHandler _changeSourceHandler;
    private readonly List<(PropertyItem Item, PropertyChangedEventHandler Handler)> _subscriptions = [];

    /// <summary>
    /// Raised after a property value on the target has been changed through the grid.
    /// </summary>
    public event EventHandler? PropertyValueChanged;

    [ObservableProperty]
    private string _typeName = string.Empty;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>
    /// Gets whether the grid cannot change the loaded object: its type (or a base type) carries
    /// <see cref="ReadOnlyAttribute"/> with <c>true</c> (<see cref="PropertyItem.IsReadOnlyType"/>). Then every row of
    /// every tree is read-only and no row offers a list command (see the remarks of the class). It is computed from
    /// the loaded object, as the rows compute it, so that it cannot differ from what the rows do.
    /// </summary>
    public bool IsReadOnly => _target is { } target && PropertyItem.IsReadOnlyType(target.GetType());

    public ObservableCollection<PropertyItem> Properties { get; } = [];

    /// <summary>
    /// Receives a text for the user from a row of the grid (<see cref="PropertyItem.Notify"/>), or null. The rows keep
    /// it after the grid is disposed: a command of a row that waited for a file picker or an external editor reports
    /// then that its edit was not applied (issue #280). It is a delegate and not an event, because the owner of the
    /// grid unsubscribes from the events of a grid that it disposes.
    /// </summary>
    public Action<PropertyNotice>? Notice { get; init; }

    /// <summary>
    /// Records an external program that a row of the grid starts (<see cref="PropertyItem.BeginExternalProgram"/>),
    /// or null. The rows keep it after the grid is disposed, as they keep <see cref="Notice"/>: the program runs on.
    /// </summary>
    public Func<ExternalProgramStart, IExternalProgramRecord>? ExternalProgram { get; init; }

    public PropertyGridViewModel()
    {
        _changeSourceHandler = OnChangeSourceChanged;
    }

    /// <summary>
    /// Loads a resource wrapper for editing.
    /// </summary>
    /// <param name="resource">The object whose properties the grid shows and edits.</param>
    /// <param name="changeSource">The wrapper whose <see cref="IResource.Changed"/> reports a change of
    /// <paramref name="resource"/>, or null when <paramref name="resource"/> is that wrapper itself. A bridged legacy
    /// wrapper shows its legacy object, and its adapter raises the change signal.</param>
    public void LoadResource(object resource, IResource? changeSource = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        UnsubscribeChangeSource();
        _target = resource;
        OnPropertyChanged(nameof(IsReadOnly));
        TypeName = resource.GetType().Name;
        RefreshProperties();
        _changeSource = changeSource ?? resource as IResource;
        if (_changeSource != null)
            _changeSource.Changed += _changeSourceHandler;
    }

    /// <summary>
    /// Shows the new values after a change of the wrapper (see the remarks of the class).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A write of the grid itself also makes the wrapper raise its change signal, inside the setter. That write is
    /// reported through the value change of its row (<see cref="PropertyValueChanged"/>, then
    /// <see cref="RefreshOtherRows"/>), so this handler does nothing while a row writes
    /// (<see cref="PropertyItem.IsEditing"/>). A refresh here would also be wrong: it would build the child rows of a
    /// struct again while one of its child rows writes, and the row that the user edits would be replaced.
    /// </para>
    /// <para>
    /// A change from outside is not an edit of the grid, so the refresh runs under <c>_refreshingRows</c> and raises
    /// no <see cref="PropertyValueChanged"/>. The main window learns of it from the wrapper itself.
    /// </para>
    /// <para>
    /// Each row refreshes in place (<see cref="PropertyItem.RefreshAfterOutsideChange"/>): it keeps its child rows and
    /// refreshes them, and adds or removes rows only where the shape of a list changed. So an edit in the other
    /// editor does not collapse the expanded rows, move the selection or the focus, or build a long list again.
    /// </para>
    /// </remarks>
    private void OnChangeSourceChanged(object? sender, EventArgs e)
    {
        if (_disposed || _refreshingRows) return;
        foreach (var row in Properties)
        {
            if (row.IsEditing) return;
        }

        _refreshingRows = true;
        try
        {
            // The refresh handles a row that cannot be read: the row shows its error and the others go on.
            foreach (var row in Properties)
                row.RefreshAfterOutsideChange();
        }
        finally
        {
            _refreshingRows = false;
        }

        // The rows show the new values now, so the text of a write that was refused before is out of date.
        StatusMessage = RowsStatus();
    }

    private void UnsubscribeChangeSource()
    {
        if (_changeSource == null) return;
        _changeSource.Changed -= _changeSourceHandler;
        _changeSource = null;
    }

    /// <summary>
    /// Refreshes the property list from the target object.
    /// </summary>
    [RelayCommand]
    private void RefreshProperties()
    {
        ClearSubscriptions();
        Properties.Clear();

        if (_target == null)
        {
            TypeName = string.Empty;
            return;
        }

        // Get all public instance properties
        var type = _target.GetType();
        var properties = PropertyItem.ForDisplay(type,
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                // An indexer has no value without arguments, as in PropertyItem.GetDisplayProperties.
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && !IsFilteredProperty(p)),
            // ForDisplay decides the order of the rows, and the rows that a legacy object leaves out, for every
            // level. The filter before it is the one of the top level (IsFilteredProperty); a nested object has its
            // own (PropertyItem.GetDisplayProperties).
            topLevel: true);

        foreach (var prop in properties)
        {
            try
            {
                var item = new PropertyItem(_target, prop, Notice, ExternalProgram);
                PropertyChangedEventHandler handler = (_, e) =>
                {
                    // PropertyItem raises Value only after a successful set on the target. A refresh of the other
                    // rows also raises Value, but it is not an edit. The edit is reported first, so that nothing the
                    // refresh does can hide it.
                    // A write that a handler starts during a refresh holds the edit scope of its tree, so it is
                    // reported also then.
                    if (e.PropertyName == nameof(PropertyItem.Value) && (!_refreshingRows || item.IsEditing))
                    {
                        PropertyValueChanged?.Invoke(this, EventArgs.Empty);
                        RefreshOtherRows(item);
                        // An edit that was written ends the message of a refused one.
                        StatusMessage = RowsStatus();
                    }
                    else if (e.PropertyName == nameof(PropertyItem.WriteError) && item.WriteError is { } error)
                    {
                        // A setter refused the value (issue #264: the Text of a resource whose data is not text).
                        // Nothing was written and no edit is reported, so the status line says why.
                        StatusMessage = $"Not changed: {error}";
                    }
                };
                item.PropertyChanged += handler;
                _subscriptions.Add((item, handler));
                Properties.Add(item);
            }
            catch
            {
                // Skip properties that throw on access
            }
        }

        StatusMessage = RowsStatus();
    }

    /// <summary>The status line of the grid when no write was refused: the number of rows.</summary>
    private string RowsStatus() => IsReadOnly
        ? $"{Properties.Count} properties (read-only: the grid cannot save changes to this resource type)"
        : $"{Properties.Count} properties";

    /// <summary>
    /// Shows the current values in every top-level row except the edited one. Two properties can read and write the
    /// same word (for example <c>Placement</c> and <c>PlacementFlagsLow</c> of a catalog resource); without the refresh
    /// the other row keeps the old value, and an edit from that stale row silently undoes the first edit. A row whose
    /// value did not change does nothing (<see cref="PropertyItem.RefreshValue"/>).
    /// </summary>
    private void RefreshOtherRows(PropertyItem edited)
    {
        // An edit can be reported during an outside refresh (see the handler of the rows): the flag of that refresh
        // must stay set when this refresh ends.
        bool wasRefreshing = _refreshingRows;
        _refreshingRows = true;
        try
        {
            foreach (var row in Properties)
            {
                // RefreshValue handles a row that cannot be read: the row shows its error and the others go on.
                if (!ReferenceEquals(row, edited))
                    row.RefreshValue();
            }
        }
        finally
        {
            _refreshingRows = wasRefreshing;
        }
    }

    private void ClearSubscriptions()
    {
        foreach (var (item, handler) in _subscriptions)
        {
            item.PropertyChanged -= handler;
            // Releases the nested rows' subscriptions to their own children.
            item.Dispose();
        }
        _subscriptions.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        UnsubscribeChangeSource();
        ClearSubscriptions();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Determines whether a property should be filtered from display.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs line 164 (the legacy filter
    /// "Stream", "Value"). This is the filter of the top-level rows for every kind of object: the raw data and the
    /// key of the resource, which the window shows elsewhere. The "Value" field of a legacy object is left out by
    /// <see cref="PropertyItem.ForDisplay"/>, at every level; a wrapper of TS4Tools can have a real property of that
    /// name.
    /// </remarks>
    private static bool IsFilteredProperty(PropertyInfo prop) =>
        FilteredNames.Contains(prop.Name) ||
        typeof(Stream).IsAssignableFrom(prop.PropertyType) ||
        typeof(ReadOnlyMemory<byte>).IsAssignableFrom(prop.PropertyType);

    /// <summary>The names that <see cref="IsFilteredProperty"/> leaves out, in any letter case.</summary>
    private static readonly FrozenSet<string> FilteredNames = new[]
    {
        "Stream",
        "AsBytes",
        "ContentFields",
        "RecommendedApiVersion",
        "Key",  // Already shown in header
        "Data", // Raw byte data
        "ResourceKey"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
}
