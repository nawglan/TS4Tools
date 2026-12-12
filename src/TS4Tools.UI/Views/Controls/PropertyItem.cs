// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 56-370 (AApiVersionedFieldsCTD,
//         TypedValuePropertyDescriptor: per-field editor selection, expandable nested fields)
// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 504-586 (AsHexCTD / AsHexConverter)
// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 588-891 (EnumChooserCTD, EnumFlagsCTD)
// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 893-952 (IResourceKeyCTD)
// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 954-1121 (collections and arrays)
// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/NewGridForm.cs lines 86-255 (list add/insert/copy/delete)

using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers.Attributes;
using TS4Tools.Wrappers.CatalogResource;

namespace TS4Tools.UI.Views.Controls;

/// <summary>How a property's value is edited in the grid.</summary>
public enum PropertyEditorKind
{
    /// <summary>Free text (hex for integers).</summary>
    Text,
    /// <summary>Not editable.</summary>
    ReadOnly,
    /// <summary>Check box.</summary>
    Boolean,
    /// <summary>Drop-down of enum names.</summary>
    Enum,
    /// <summary>TGI block index chooser.</summary>
    TgiBlockIndex,
    /// <summary>Binary data import/export.</summary>
    Binary,
}

/// <summary>
/// One row of the property grid: a property of an object, an element of a list or one bit of a flags enum.
/// Rows for nested objects, lists and flags have <see cref="Children"/>, built when first requested.
/// </summary>
/// <remarks>
/// <para>Legacy s4pe's grid gives every field a type descriptor (S4PIPropertyGrid.cs lines 296-339): enums get a
/// chooser (flags enums expand to one bool per flag), integers are shown and parsed as hex, IResourceKey fields expand
/// to their T/G/I parts, nested AApiVersionedFields expand, and lists/arrays expand to their elements and open a list
/// editor (NewGridForm) with Add/Insert/Copy/Delete. This class provides the same behaviour over plain reflection.</para>
/// <para>Value-type values (structs, record structs) are edited on a boxed copy that is written back to the owner after
/// every change, so editing a field of a struct element of a list updates the list.</para>
/// <para>Every successful change raises <see cref="PropertyChanged"/> for <see cref="Value"/> on this row and on each
/// ancestor, so listening to the top-level rows is enough to learn about edits anywhere in the tree.</para>
/// </remarks>
public class PropertyItem : INotifyPropertyChanged, IDisposable
{
    /// <summary>Maximum number of child rows built for one collection.</summary>
    public const int MaxChildRows = 2000;

    private static readonly HashSet<string> CollectionMetaProperties = new(StringComparer.Ordinal)
    {
        "Count", "Capacity", "IsReadOnly", "IsFixedSize", "IsSynchronized", "SyncRoot", "Keys", "Values",
    };

    private readonly Accessor _accessor;
    private readonly PropertyItem? _parent;
    private readonly int _elementIndex = -1;
    private readonly bool _isCatalogTagContext;
    private readonly TgiBlockIndexAttribute? _tgiBlockIndexAttr;
    private readonly IList? _tgiBlockList;
    private readonly List<(PropertyItem Child, PropertyChangedEventHandler Handler)> _childSubscriptions = [];
    private readonly TreeState _tree;
    private ObservableCollection<PropertyItem>? _children;
    private object? _childOwner;
    private object? _reportedValue;
    private bool _hasReportedValue;
    private bool _isExpanded;
    private bool _disposed;

    /// <summary>
    /// Creates a row for property <paramref name="property"/> of <paramref name="target"/>.
    /// </summary>
    public PropertyItem(object target, PropertyInfo property)
        : this(target, property, isReadOnly: false)
    {
    }

    /// <summary>
    /// Creates a row for property <paramref name="property"/> of <paramref name="target"/>. If
    /// <paramref name="isReadOnly"/> is true, this row and every descendant row are read-only: no row writes a value and
    /// no row offers a list command (see <see cref="IsTreeReadOnly"/>).
    /// </summary>
    public PropertyItem(object target, PropertyInfo property, bool isReadOnly)
        : this(new PropertyAccessor(() => target, property, null), parent: null, elementIndex: -1, target, new TreeState(isReadOnly))
    {
    }

    private PropertyItem(Accessor accessor, PropertyItem? parent, int elementIndex, object? owner, TreeState? tree = null)
    {
        _accessor = accessor;
        _parent = parent;
        _elementIndex = elementIndex;
        // A top-level row starts the tree state; each descendant row shares the state of its parent.
        _tree = parent?._tree ?? tree ?? new TreeState(isReadOnly: false);

        _isCatalogTagContext = IsCatalogTagName(accessor.Name)
            || (parent != null && elementIndex >= 0 && (IsCatalogTagName(parent.Name) || parent.RawValue is CatalogTagList));

        if (accessor is PropertyAccessor pa && owner != null)
        {
            _tgiBlockIndexAttr = pa.Property.GetCustomAttribute<TgiBlockIndexAttribute>();
            if (_tgiBlockIndexAttr != null)
            {
                var listProp = owner.GetType().GetProperty(_tgiBlockIndexAttr.ListPropertyName);
                _tgiBlockList = listProp?.GetValue(owner) as IList;
            }
        }

        AddItemCommand = new RelayCommand(AddItem, () => CanAddItem);
        InsertItemCommand = new RelayCommand(InsertBefore, () => CanInsertBefore);
        DuplicateItemCommand = new RelayCommand(DuplicateItem, () => CanDuplicate);
        RemoveItemCommand = new RelayCommand(RemoveItem, () => CanRemove);
        RememberReportedValue();
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gets whether a write through this row or another row of its tree (the top-level row and all its descendant
    /// rows) runs now: a set of a value, a flag or a list edit. A wrapper that raises its change signal inside such a
    /// write reports an edit of the grid, not a change from outside the grid.
    /// </summary>
    public bool IsEditing => _tree.Depth > 0;

    /// <summary>
    /// Gets whether the whole tree of this row is read-only: the grid was loaded with a resource that it cannot change
    /// (<see cref="ViewModels.Editors.PropertyGridViewModel.IsReadOnly"/>). Then no row of the tree writes, at any depth.
    /// </summary>
    public bool IsTreeReadOnly => _tree.IsReadOnly;

    /// <summary>
    /// Gets whether the tree of this row allows writes at all. Every decision of this class about a write starts here:
    /// <see cref="CanWrite"/> (the editors of a value), the list commands, and the write entry points
    /// <see cref="SetRawValue"/> and <see cref="TryListEdit"/>, which refuse as a second line of defense.
    /// </summary>
    private bool TreeCanWrite => !_tree.IsReadOnly;

    /// <summary>
    /// Gets whether this row can write its value: the tree allows writes and the property, element or flag has a
    /// public setter. A list command does not need it: a list without a setter can still grow in place.
    /// </summary>
    private bool CanWrite => TreeCanWrite && _accessor.CanWrite;

    /// <summary>Gets the property name (or <c>[i]</c> for list elements).</summary>
    public string Name => _accessor.Name;

    /// <summary>Gets a simplified type name for display.</summary>
    public string TypeName => GetSimpleTypeName(ValueType);

    /// <summary>Gets or sets the value as a string (hex for integers).</summary>
    public string Value
    {
        get => GetValueString();
        set => SetValueFromString(value);
    }

    /// <summary>Gets whether the value itself cannot be changed.</summary>
    public bool IsReadOnly => !CanWrite || (!IsTextEditable && !IsBool && !IsEnum && !IsBinaryData && !HasTgiBlockSelector);

    /// <summary>The editor template to use.</summary>
    public PropertyEditorKind EditorKind
    {
        get
        {
            if (HasTgiBlockSelector) return PropertyEditorKind.TgiBlockIndex;
            if (IsBinaryData) return PropertyEditorKind.Binary;
            if (!CanWrite) return PropertyEditorKind.ReadOnly;
            if (IsBool) return PropertyEditorKind.Boolean;
            if (IsEnum && !IsFlags) return PropertyEditorKind.Enum;
            return IsTextEditable ? PropertyEditorKind.Text : PropertyEditorKind.ReadOnly;
        }
    }

    /// <summary>Gets whether this property has a TGI block selector.</summary>
    public bool HasTgiBlockSelector => _tgiBlockIndexAttr != null && _tgiBlockList != null;

    /// <summary>Gets the TGI block list for selector UI.</summary>
    public IList? TgiBlockList => _tgiBlockList;

    /// <summary>Gets or sets the selected TGI block index.</summary>
    public int TgiBlockIndex
    {
        get
        {
            if (!HasTgiBlockSelector) return -1;
            var value = RawValue;
            return value != null ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : -1;
        }
        set
        {
            if (!CanWrite) return;
            try
            {
                SetRawValue(Convert.ChangeType(value, ValueType, CultureInfo.InvariantCulture));
                Raise(nameof(TgiBlockIndex));
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentException or TargetInvocationException or NotSupportedException)
            {
                // Ignore conversion errors - the grid keeps the original value
            }
        }
    }

    /// <summary>Gets whether this property contains binary data.</summary>
    public bool IsBinaryData =>
        ValueType == typeof(byte[]) || ValueType == typeof(ReadOnlyMemory<byte>) || ValueType == typeof(Memory<byte>);

    /// <summary>Gets or sets the binary data for this property (if applicable).</summary>
    public byte[]? BinaryData
    {
        get
        {
            if (!IsBinaryData) return null;
            return RawValue switch
            {
                byte[] arr => arr,
                ReadOnlyMemory<byte> rom => rom.ToArray(),
                Memory<byte> mem => mem.ToArray(),
                _ => null
            };
        }
        set
        {
            if (!CanWrite || value == null) return;
            try
            {
                object convertedValue = ValueType == typeof(byte[])
                    ? value
                    : ValueType == typeof(ReadOnlyMemory<byte>)
                        ? new ReadOnlyMemory<byte>(value)
                        : new Memory<byte>(value);
                SetRawValue(convertedValue);
                Raise(nameof(BinaryData));
            }
            catch (Exception ex) when (ex is ArgumentException or TargetInvocationException or NotSupportedException or InvalidCastException)
            {
                // Ignore errors
            }
        }
    }

    /// <summary>Gets the object that owns this value (the list for elements).</summary>
    public object Target => _accessor.Owner ?? this;

    /// <summary>Gets the reflected property, or null for list elements and flag bits.</summary>
    public PropertyInfo? PropertyInfo => (_accessor as PropertyAccessor)?.Property;

    /// <summary>Gets the category for the property.</summary>
    /// <remarks>Source: S4PIPropertyGrid.cs lines 181-193.</remarks>
    public string Category
    {
        get
        {
            var type = ValueType;
            if (type.IsEnum) return IsFlags ? "Fields" : "Values";
            if (IsNumericType(type) || type == typeof(string) || type == typeof(bool)) return "Values";
            if (PropertyListAdapter.IsListType(type)) return "Lists";
            if (type.IsClass) return "Fields";
            return "Values";
        }
    }

    #region Value kinds

    /// <summary>The declared value type.</summary>
    public Type ValueType => Nullable.GetUnderlyingType(_accessor.ValueType) ?? _accessor.ValueType;

    /// <summary>Whether the value is a bool.</summary>
    public bool IsBool => ValueType == typeof(bool);

    /// <summary>Whether the value is an enum.</summary>
    public bool IsEnum => ValueType.IsEnum;

    /// <summary>Whether the value is a [Flags] enum (edited through one bool child per flag).</summary>
    public bool IsFlags => IsEnum && ValueType.GetCustomAttribute<FlagsAttribute>() != null;

    /// <summary>Whether the value is a collection shown as elements.</summary>
    public bool IsCollection => !IsBinaryData && PropertyListAdapter.IsListType(ValueType)
        || (RawValue is { } v && !IsBinaryData && PropertyListAdapter.IsListType(v.GetType()));

    /// <summary>Whether this row is an element of a list.</summary>
    public bool IsListElement => _elementIndex >= 0 && _parent?.IsCollection == true;

    /// <summary>Whether the value is shown as a catalog tag (named through <see cref="CatalogTagRegistry"/>).</summary>
    public bool IsCatalogTag => _isCatalogTagContext
        && (ValueType == typeof(uint) || ValueType == typeof(ushort) || ValueType == typeof(byte));

    /// <summary>Gets or sets the bool value.</summary>
    public bool BoolValue
    {
        get => RawValue is true;
        set
        {
            if (!IsBool || !CanWrite || BoolValue == value) return;
            TrySetRawValue(value);
        }
    }

    /// <summary>Gets the enum names for the chooser.</summary>
    /// <remarks>Source: S4PIPropertyGrid.cs lines 669-727 (EnumChooserEditor lists Enum.GetNames).</remarks>
    public IReadOnlyList<string> EnumNames => IsEnum ? Enum.GetNames(ValueType) : [];

    /// <summary>Gets or sets the enum value by name.</summary>
    public string? EnumName
    {
        get => IsEnum && RawValue is { } v ? Enum.GetName(ValueType, v) ?? v.ToString() : null;
        set
        {
            if (!IsEnum || value == null || !CanWrite) return;
            if (Enum.TryParse(ValueType, value, out var parsed) && !Equals(parsed, RawValue))
                TrySetRawValue(parsed);
        }
    }

    private bool IsTextEditable
    {
        get
        {
            var type = ValueType;
            if (type.IsEnum || type == typeof(string) || IsNumericType(type) || type == typeof(char)) return true;
            if (type == typeof(DateTime) || type == typeof(Guid) || type == typeof(TimeSpan)) return true;
            return TgiParts.TryGet(type, out _);
        }
    }

    #endregion

    #region Children

    /// <summary>Whether the row can be expanded.</summary>
    public bool HasChildren => IsFlags || IsCollection || IsComplex(ValueType, RawValue);

    /// <summary>Gets or sets whether the row is expanded.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            Raise(nameof(IsExpanded));
        }
    }

    /// <summary>Child rows: nested properties, list elements or flag bits.</summary>
    public ObservableCollection<PropertyItem> Children
    {
        get
        {
            if (_children == null)
            {
                _children = [];
                BuildChildren();
            }
            return _children;
        }
    }

    /// <summary>
    /// Shows the target's current value again after another row changed it, for example a typed view such as
    /// <c>Placement</c> and the raw word it reads and writes (<c>PlacementFlagsLow</c>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The row does nothing when its value is the one it last reported: the value when the row was built, or when it
    /// last raised a change (its own edit, a child's edit or a refresh). Value types and strings compare by value,
    /// other objects by identity. So an unchanged row keeps its child rows and their expanded state, and a large value
    /// is not formatted again. A list or object changed in place by another row keeps its identity, so its row is not
    /// refreshed; no wrapper has such a pair. A change from outside the grid can change a list or object in place:
    /// <see cref="RefreshAfterOutsideChange"/> is for that case.
    /// </para>
    /// <para>
    /// When the value changed, the child rows are rebuilt, because struct rows edit a copy of the old value, list and
    /// object rows read the old object, and flag rows must read the new bits. If the value cannot be read, the row
    /// raises a change so that it shows its error. If the value cannot be read or the child rows cannot be built, the
    /// row removes its child rows and forgets the reported value, so the next refresh tries again. Only this row is
    /// refreshed, not the rows of other properties of a nested object.
    /// </para>
    /// </remarks>
    public void RefreshValue() => Refresh(sameObjectMayHaveChanged: false);

    /// <summary>
    /// Shows the target's current value again after a change from outside the grid: another editor wrote into the
    /// wrapper (issue #262 point 1).
    /// </summary>
    /// <remarks>
    /// Another editor can change a list or an object in place, for example the STBL editor adds an entry to the list
    /// of entries. The object keeps its identity, so the test of <see cref="RefreshValue"/> sees no change. So a row
    /// whose value is a reference object (not null and not a string) always builds its child rows again (if they were
    /// built) and raises its change, so that its summary (for example "N items") and its child rows show the new
    /// content. The new child rows read the current values, also of the objects below them. Value types, strings and
    /// null keep the test of <see cref="RefreshValue"/>: a row whose value did not change keeps its child rows.
    /// </remarks>
    public void RefreshAfterOutsideChange() => Refresh(sameObjectMayHaveChanged: true);

    private void Refresh(bool sameObjectMayHaveChanged)
    {
        bool failed = false;
        try
        {
            var current = _accessor.GetValue();
            if (_hasReportedValue && IsSameValue(current, _reportedValue)
                && !(sameObjectMayHaveChanged && IsReferenceObject(current)))
            {
                return;
            }
            if (_children != null)
                BuildChildren();
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // No child rows that read an old or a partly built value stay behind.
            failed = true;
            if (_children != null)
                ClearChildren();
        }
        RaiseValueChanged();
        if (failed)
            _hasReportedValue = false;
    }

    /// <summary>Records the current value as the one this row reported, or forgets it if it cannot be read.</summary>
    private void RememberReportedValue()
    {
        try
        {
            _reportedValue = _accessor.GetValue();
            _hasReportedValue = true;
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            _reportedValue = null;
            _hasReportedValue = false;
        }
    }

    /// <summary>
    /// Gets whether <paramref name="ex"/> is a failure to read a property or to build rows from its value: a getter that
    /// throws, a row that cannot be read without arguments (an indexer of a legacy wrapper), or a value that cannot be
    /// converted. Every read and display catch of this class uses it, so they cannot drift apart.
    /// </summary>
    internal static bool IsReadFailure(Exception ex) =>
        ex is TargetInvocationException or TargetParameterCountException or InvalidOperationException
            or NotSupportedException or ArgumentException or IndexOutOfRangeException or FormatException
            or InvalidCastException or OverflowException;

    private static bool IsSameValue(object? a, object? b) =>
        IsReferenceObject(a) ? ReferenceEquals(a, b) : Equals(a, b);

    /// <summary>Whether <paramref name="value"/> is an object that compares by identity: not null, not a value type
    /// and not a string.</summary>
    private static bool IsReferenceObject(object? value) => value is not (null or System.ValueType or string);

    /// <summary>Rebuilds the child rows from the current value.</summary>
    public void RefreshChildren()
    {
        if (_children == null) return;
        BuildChildren();
    }

    private void BuildChildren()
    {
        ClearChildren();
        if (_children == null) return;

        object? value;
        try
        {
            value = _accessor.GetValue();
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            return;
        }

        if (value == null) return;

        if (IsFlags)
        {
            // Source: S4PIPropertyGrid.cs lines 729-891 (EnumFlagsCTD: one bool per flag value)
            foreach (var name in Enum.GetNames(ValueType))
            {
                var flag = ValueBuilder.EnumBits(Enum.Parse(ValueType, name));
                if (flag == 0 || (flag & (flag - 1)) != 0) continue; // single bits only
                AddChild(new PropertyItem(new FlagAccessor(this, name, flag), this, -1, null));
            }
            return;
        }

        var list = PropertyListAdapter.TryCreate(value, _accessor.ValueType, CanWrite ? SetRawValue : null);
        if (list != null)
        {
            _childOwner = list;
            int count = Math.Min(list.Count, MaxChildRows);
            for (int i = 0; i < count; i++)
            {
                AddChild(new PropertyItem(new ElementAccessor(list, i), this, i, list.List));
            }
            return;
        }

        if (!IsComplex(ValueType, value)) return;

        // Nested object: one row per readable public property. Value types are edited on this box and written back.
        _childOwner = value;
        var owner = value;
        Action<object>? writeBack = value.GetType().IsValueType ? box => SetRawValue(box) : null;
        foreach (var prop in GetDisplayProperties(value.GetType()))
        {
            AddChild(new PropertyItem(new PropertyAccessor(() => owner, prop, writeBack), this, -1, owner));
        }
    }

    private void AddChild(PropertyItem child)
    {
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(Value))
                OnChildEdited();
        };
        child.PropertyChanged += handler;
        _childSubscriptions.Add((child, handler));
        _children!.Add(child);
    }

    private void ClearChildren()
    {
        foreach (var (child, handler) in _childSubscriptions)
        {
            child.PropertyChanged -= handler;
            child.Dispose();
        }
        _childSubscriptions.Clear();
        _children?.Clear();
        _childOwner = null;
    }

    private void OnChildEdited()
    {
        // A child changed this value in place (or wrote a new box back); show the new summary and bubble up.
        RaiseValueChanged();
    }

    /// <summary>Gets the readable public instance properties shown for a nested object.</summary>
    internal static IEnumerable<PropertyInfo> GetDisplayProperties(Type type)
    {
        bool isList = PropertyListAdapter.IsListType(type);
        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Where(p => !typeof(Stream).IsAssignableFrom(p.PropertyType))
            .Where(p => !(isList && CollectionMetaProperties.Contains(p.Name)))
            .OrderBy(p => p.MetadataToken);
    }

    /// <summary>Whether a value of <paramref name="type"/> is shown as an expandable object.</summary>
    internal static bool IsComplex(Type type, object? value)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal)) return false;
        if (type == typeof(DateTime) || type == typeof(Guid) || type == typeof(TimeSpan)) return false;
        if (type == typeof(byte[]) || type == typeof(ReadOnlyMemory<byte>) || type == typeof(Memory<byte>)) return false;
        if (typeof(Type).IsAssignableFrom(type) || typeof(Delegate).IsAssignableFrom(type)) return false;
        var runtime = value?.GetType() ?? type;
        return runtime.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(p => p.CanRead && p.GetIndexParameters().Length == 0);
    }

    #endregion

    #region List element commands

    /// <summary>Adds a default element (collection rows).</summary>
    public IRelayCommand AddItemCommand { get; }

    /// <summary>Inserts a default element before this one (element rows).</summary>
    public IRelayCommand InsertItemCommand { get; }

    /// <summary>Appends a copy of this element (element rows). Source: NewGridForm.cs lines 154-169 (btnCopy_Click).</summary>
    public IRelayCommand DuplicateItemCommand { get; }

    /// <summary>Removes this element (element rows).</summary>
    public IRelayCommand RemoveItemCommand { get; }

    /// <summary>Whether a default element can be appended.</summary>
    public bool CanAddItem => TreeCanWrite && IsCollection && GetListAdapter() is { CanAdd: true };

    /// <summary>Whether this element can be removed.</summary>
    public bool CanRemove => TreeCanWrite && IsListElement && _parent!.GetListAdapter() is { CanRemove: true };

    /// <summary>Whether a default element can be inserted before this one.</summary>
    public bool CanInsertBefore => TreeCanWrite && IsListElement && _parent!.GetListAdapter() is { CanRemove: true, CanAdd: true };

    /// <summary>Whether this element can be copied (value types and strings only; reference elements have no clone).</summary>
    public bool CanDuplicate => TreeCanWrite && IsListElement && _parent!.GetListAdapter() is { CanAdd: true }
        && (ValueType.IsValueType || ValueType == typeof(string) || RawValue is ICloneable);

    /// <summary>Whether the row shows any list buttons.</summary>
    public bool HasListCommands => CanAddItem || CanRemove;

    private PropertyListAdapter? GetListAdapter()
    {
        if (_childOwner is PropertyListAdapter cached) return cached;
        try
        {
            return PropertyListAdapter.TryCreate(_accessor.GetValue(), _accessor.ValueType, CanWrite ? SetRawValue : null);
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            return null;
        }
    }

    /// <summary>Appends a default element.</summary>
    public void AddItem()
    {
        var list = GetListAdapter();
        if (list is not { CanAdd: true }) return;
        if (TryListEdit(() => list.AddDefault()))
            AfterListEdit();
    }

    /// <summary>Removes this element from its list.</summary>
    public void RemoveItem()
    {
        if (!CanRemove) return;
        var parent = _parent!;
        var list = parent.GetListAdapter()!;
        if (TryListEdit(() => list.RemoveAt(_elementIndex)))
            parent.AfterListEdit();
    }

    /// <summary>Inserts a default element before this one.</summary>
    public void InsertBefore()
    {
        if (!CanInsertBefore) return;
        var parent = _parent!;
        var list = parent.GetListAdapter()!;
        if (TryListEdit(() => list.Insert(_elementIndex, PropertyListAdapter.CreateDefault(list.ElementType))))
            parent.AfterListEdit();
    }

    /// <summary>Appends a copy of this element.</summary>
    public void DuplicateItem()
    {
        if (!CanDuplicate) return;
        var parent = _parent!;
        var list = parent.GetListAdapter()!;
        var value = RawValue is ICloneable c && !ValueType.IsValueType ? c.Clone() : RawValue;
        if (TryListEdit(() => list.Insert(list.Count, value)))
            parent.AfterListEdit();
    }

    private bool TryListEdit(Action edit)
    {
        // Second line of defense: the list commands are not offered in a read-only tree.
        if (!TreeCanWrite) return false;
        _tree.Depth++;
        try
        {
            edit();
            return true;
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidCastException or TargetInvocationException or InvalidOperationException)
        {
            return false;
        }
        finally
        {
            _tree.Depth--;
        }
    }

    private void AfterListEdit()
    {
        _childOwner = null;
        if (_children != null) BuildChildren();
        IsExpanded = true;
        RaiseValueChanged();
    }

    #endregion

    #region Get / set

    /// <summary>The current raw value.</summary>
    public object? RawValue
    {
        get
        {
            try
            {
                return _accessor.GetValue();
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                return null;
            }
        }
    }

    private bool TrySetRawValue(object? value)
    {
        try
        {
            SetRawValue(value);
            return true;
        }
        catch (Exception ex) when (ex is TargetInvocationException or ArgumentException or InvalidCastException or NotSupportedException or InvalidOperationException or FormatException or OverflowException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes <paramref name="value"/> into the target and reports the edit. Every write of the grid goes through
    /// this method or <see cref="TryListEdit"/> (the text, check box, enum, flag, binary and TGI block editors, the
    /// write back of a struct and the resize of an array), and both hold the edit scope while they run
    /// (<see cref="IsEditing"/>). Writes nest: a child row of a struct writes its box back through this method of
    /// its parent, so the scope counts the depth.
    /// </summary>
    private void SetRawValue(object? value)
    {
        // Second line of defense: no editor of a read-only tree calls this, and a write of an element of a list (which
        // can be writable even when the list is declared read-only) also comes here or through TryListEdit.
        if (!TreeCanWrite) return;
        _tree.Depth++;
        try
        {
            _accessor.SetValue(value);
            if (_children != null && value is not null && !ReferenceEquals(value, _childOwner))
            {
                BuildChildren();
            }
            RaiseValueChanged();
        }
        finally
        {
            _tree.Depth--;
        }
    }

    private void RaiseValueChanged()
    {
        RememberReportedValue();
        Raise(nameof(BoolValue));
        Raise(nameof(EnumName));
        Raise(nameof(Value));
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private string GetValueString()
    {
        try
        {
            var value = _accessor.GetValue();
            if (value == null) return "(null)";

            var type = ValueType;

            // Numeric types displayed as hex (common in Sims resources)
            // Source: S4PIPropertyGrid.cs lines 539-586 (AsHexConverter)
            string? hex = FormatHex(value);
            if (hex != null)
            {
                if (IsCatalogTag && CatalogTagRegistry.GetTagName(Convert.ToUInt32(value, CultureInfo.InvariantCulture)) is { } tagName)
                    return $"{hex} ({tagName})";
                return hex;
            }

            if (type.IsEnum)
                return $"{value} (0x{ValueBuilder.EnumBits(value):X})";

            if (type == typeof(float) || type == typeof(double))
                return ((IFormattable)value).ToString("R", CultureInfo.InvariantCulture);

            if (TgiParts.TryGet(value.GetType(), out var parts))
                return parts.Format(value);

            if (IsBinaryData)
                return $"({BinaryData?.Length ?? 0} bytes)";

            if (PropertyListAdapter.IsListType(value.GetType()))
            {
                var list = PropertyListAdapter.TryCreate(value, _accessor.ValueType, null);
                return $"({GetSimpleTypeName(value.GetType())}: {list?.Count ?? 0} items)";
            }

            var text = value.ToString() ?? "(null)";
            if (text == value.GetType().FullName) text = $"({GetSimpleTypeName(value.GetType())})";
            return text.Length > 200 ? text[..200] + "..." : text;
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            return $"(error: {ErrorText.Of(ex.InnerException ?? ex)})";
        }
    }

    private void SetValueFromString(string value)
    {
        if (!CanWrite || value == null) return;
        if (TryParse(value, ValueType, out var converted))
            TrySetRawValue(converted);
    }

    /// <summary>
    /// Parses grid text into a value of <paramref name="type"/>: hex (<c>0x</c>) or decimal integers, enum names,
    /// floats (invariant culture), bools, strings and TGI triples.
    /// </summary>
    /// <remarks>Source: S4PIPropertyGrid.cs lines 539-586 (AsHexConverter.ConvertFrom) and 893-952 (IResourceKeyConverter).</remarks>
    internal static bool TryParse(string text, Type type, out object? result)
    {
        result = null;
        type = Nullable.GetUnderlyingType(type) ?? type;
        try
        {
            if (type == typeof(string))
            {
                result = text;
                return true;
            }

            var trimmed = text.Trim();

            if (TgiParts.TryGet(type, out var parts))
                return parts.TryParse(trimmed, out result);

            if (type.IsEnum)
            {
                // Display is "Name (0xHEX)" or "A, B (0xHEX)" for flags.
                var token = trimmed;
                var suffix = token.LastIndexOf(" (0x", StringComparison.OrdinalIgnoreCase);
                if (suffix > 0) token = token[..suffix];
                if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    result = Enum.ToObject(type, Convert.ToUInt64(token[2..], 16));
                    return true;
                }
                if (Enum.TryParse(type, token.Replace("|", ",", StringComparison.Ordinal), ignoreCase: true, out var e))
                {
                    result = e;
                    return true;
                }
                return false;
            }

            if (type == typeof(bool))
            {
                if (bool.TryParse(trimmed, out var b)) { result = b; return true; }
                return false;
            }

            if (IsIntegral(type))
            {
                // Display may append a name: "0x00000123 (Name)".
                var token = trimmed.Split(' ', 2)[0];
                if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                {
                    var raw = Convert.ToUInt64(token[2..], 16);
                    result = type.Name switch
                    {
                        nameof(UInt32) => (uint)raw,
                        nameof(UInt64) => raw,
                        nameof(UInt16) => (ushort)raw,
                        nameof(Byte) => (byte)raw,
                        nameof(Int32) => unchecked((int)raw),
                        nameof(Int64) => unchecked((long)raw),
                        nameof(Int16) => unchecked((short)raw),
                        nameof(SByte) => unchecked((sbyte)raw),
                        _ => null
                    };
                    return result != null;
                }
                result = Convert.ChangeType(token, type, CultureInfo.InvariantCulture);
                return true;
            }

            if (type == typeof(float) || type == typeof(double) || type == typeof(decimal) || type == typeof(char)
                || type == typeof(DateTime) || type == typeof(TimeSpan) || type == typeof(Guid))
            {
                result = type == typeof(Guid) ? Guid.Parse(trimmed)
                    : type == typeof(TimeSpan) ? TimeSpan.Parse(trimmed, CultureInfo.InvariantCulture)
                    : Convert.ChangeType(trimmed, type, CultureInfo.InvariantCulture);
                return true;
            }
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException or ArgumentException)
        {
            result = null;
        }
        return false;
    }

    #endregion

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ClearChildren();
        _reportedValue = null;
        _hasReportedValue = false;
        GC.SuppressFinalize(this);
    }

    /// <inheritdoc/>
    public override string ToString() => $"{Name} = {Value}";

    #region Helpers

    private static bool IsCatalogTagName(string name) =>
        name.Contains("Tag", StringComparison.Ordinal)
        && !name.Contains("Tgi", StringComparison.OrdinalIgnoreCase)
        && !name.EndsWith("Count", StringComparison.Ordinal)
        && !name.EndsWith("Version", StringComparison.Ordinal);

    private static string? FormatHex(object value) => value switch
    {
        uint v => $"0x{v:X8}",
        ulong v => $"0x{v:X16}",
        ushort v => $"0x{v:X4}",
        byte v => $"0x{v:X2}",
        int v => $"0x{v:X8}",
        long v => $"0x{v:X16}",
        short v => $"0x{v:X4}",
        sbyte v => $"0x{v:X2}",
        _ => null
    };

    private static bool IsIntegral(Type type) =>
        type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort) ||
        type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);

    private static bool IsNumericType(Type type) =>
        IsIntegral(type) || type == typeof(float) || type == typeof(double) || type == typeof(decimal);

    internal static string GetSimpleTypeName(Type type)
    {
        if (type.IsArray) return GetSimpleTypeName(type.GetElementType()!) + "[]";
        if (type.IsGenericType)
        {
            var genericDef = type.GetGenericTypeDefinition().Name;
            var genericArgs = string.Join(", ", type.GetGenericArguments().Select(GetSimpleTypeName));
            var tick = genericDef.IndexOf('`', StringComparison.Ordinal);
            var baseName = tick >= 0 ? genericDef[..tick] : genericDef;
            return $"{baseName}<{genericArgs}>";
        }

        return type.Name switch
        {
            "UInt32" => "uint",
            "UInt64" => "ulong",
            "UInt16" => "ushort",
            "Int32" => "int",
            "Int64" => "long",
            "Int16" => "short",
            "Byte" => "byte",
            "SByte" => "sbyte",
            "Single" => "float",
            "Double" => "double",
            "Boolean" => "bool",
            "String" => "string",
            _ => type.Name
        };
    }

    #endregion

    #region Accessors

    /// <summary>
    /// The state that all rows of one tree share. The top-level row creates it, and each descendant row shares it.
    /// <see cref="Depth"/> counts the writes that run through the tree (<see cref="IsEditing"/>), and
    /// <see cref="IsReadOnly"/> says that no row of the tree writes (<see cref="IsTreeReadOnly"/>).
    /// </summary>
    private sealed class TreeState(bool isReadOnly)
    {
        public int Depth;
        public bool IsReadOnly { get; } = isReadOnly;
    }

    private abstract class Accessor
    {
        public abstract string Name { get; }
        public abstract Type ValueType { get; }
        public abstract bool CanWrite { get; }
        public virtual object? Owner => null;
        public abstract object? GetValue();
        public abstract void SetValue(object? value);
    }

    private sealed class PropertyAccessor(Func<object> owner, PropertyInfo property, Action<object>? writeBackOwner) : Accessor
    {
        public PropertyInfo Property => property;
        public override string Name => property.Name;
        public override Type ValueType => property.PropertyType;
        public override bool CanWrite => property.CanWrite && property.SetMethod is { IsPublic: true };
        public override object? Owner => owner();
        public override object? GetValue() => property.GetValue(owner());

        public override void SetValue(object? value)
        {
            var target = owner();
            property.SetValue(target, value);
            // Boxed struct owners must be written back to their own owner.
            writeBackOwner?.Invoke(target);
        }
    }

    private sealed class ElementAccessor(PropertyListAdapter list, int index) : Accessor
    {
        public override string Name => $"[{index:X}]";
        public override Type ValueType => list[index]?.GetType() is { } t && list.ElementType == typeof(object) ? t : list.ElementType;
        public override bool CanWrite => list.CanSetItem;
        public override object? Owner => list.List;
        public override object? GetValue() => list[index];

        public override void SetValue(object? value) => list.SetItem(index, value);
    }

    private sealed class FlagAccessor(PropertyItem parent, string name, ulong flag) : Accessor
    {
        public override string Name => name;
        public override Type ValueType => typeof(bool);
        public override bool CanWrite => parent.CanWrite;

        public override object? GetValue() =>
            parent.RawValue is { } v && (ValueBuilder.EnumBits(v) & flag) != 0;

        public override void SetValue(object? value)
        {
            var current = parent.RawValue is { } v ? ValueBuilder.EnumBits(v) : 0UL;
            var updated = value is true ? current | flag : current & ~flag;
            parent._accessor.SetValue(Enum.ToObject(parent.ValueType, updated));
        }
    }

    #endregion
}

/// <summary>
/// Reads, formats and parses TGI-style values (any type with type, group and instance members), mirroring legacy
/// IResourceKeyCTD which shows and accepts "0xTTTTTTTT-0xGGGGGGGG-0xIIIIIIIIIIIIIIII".
/// </summary>
/// <remarks>Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 893-952.</remarks>
internal sealed class TgiParts
{
    private static readonly Dictionary<Type, TgiParts?> Cache = [];
    private static readonly Lock CacheLock = new();

    private readonly PropertyInfo _type;
    private readonly PropertyInfo _group;
    private readonly PropertyInfo _instance;
    private readonly ConstructorInfo? _ctor;
    private readonly string[] _ctorOrder = [];

    private TgiParts(PropertyInfo type, PropertyInfo group, PropertyInfo instance, ConstructorInfo? ctor, string[] ctorOrder)
    {
        _type = type;
        _group = group;
        _instance = instance;
        _ctor = ctor;
        _ctorOrder = ctorOrder;
    }

    public static bool TryGet(Type type, [NotNullWhen(true)] out TgiParts? parts)
    {
        lock (CacheLock)
        {
            if (!Cache.TryGetValue(type, out parts))
            {
                parts = Create(type);
                Cache[type] = parts;
            }
        }
        return parts != null;
    }

    private static TgiParts? Create(Type type)
    {
        if (type.IsPrimitive || type == typeof(string) || type.IsEnum) return null;
        var props = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        PropertyInfo? Find(params string[] names) =>
            props.FirstOrDefault(p => names.Contains(p.Name, StringComparer.OrdinalIgnoreCase) && p.GetIndexParameters().Length == 0
                && (p.PropertyType == typeof(uint) || p.PropertyType == typeof(ulong)));

        var t = Find("ResourceType", "Type");
        var g = Find("ResourceGroup", "Group");
        var i = Find("Instance");
        if (t == null || g == null || i == null || t.PropertyType != typeof(uint) || g.PropertyType != typeof(uint) || i.PropertyType != typeof(ulong))
            return null;

        foreach (var ctor in type.GetConstructors())
        {
            var ps = ctor.GetParameters();
            if (ps.Length != 3) continue;
            var order = new string[3];
            bool ok = true;
            for (int k = 0; k < 3; k++)
            {
                var n = ps[k].Name ?? string.Empty;
                order[k] = n.Contains("instance", StringComparison.OrdinalIgnoreCase) ? "I"
                    : n.Contains("group", StringComparison.OrdinalIgnoreCase) ? "G"
                    : n.Contains("type", StringComparison.OrdinalIgnoreCase) ? "T" : "?";
                if (order[k] == "?") ok = false;
            }
            if (ok && order.Distinct().Count() == 3) return new TgiParts(t, g, i, ctor, order);
        }

        return new TgiParts(t, g, i, null, []);
    }

    public string Format(object value) =>
        $"0x{(uint)_type.GetValue(value)!:X8}-0x{(uint)_group.GetValue(value)!:X8}-0x{(ulong)_instance.GetValue(value)!:X16}";

    public bool TryParse(string text, out object? result)
    {
        result = null;
        var pieces = text.Split(['-', ':', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (pieces.Length != 3) return false;

        static string Hex(string s) => s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? s[2..] : s;
        if (!uint.TryParse(Hex(pieces[0]), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var t)) return false;
        if (!uint.TryParse(Hex(pieces[1]), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)) return false;
        if (!ulong.TryParse(Hex(pieces[2]), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var i)) return false;

        if (_ctor != null)
        {
            var args = _ctorOrder.Select(o => o switch { "T" => (object)t, "G" => g, _ => i }).ToArray();
            result = _ctor.Invoke(args);
            return true;
        }

        var declaring = _type.DeclaringType!;
        if (declaring.GetConstructor(Type.EmptyTypes) == null && !declaring.IsValueType) return false;
        if (!_type.CanWrite || !_group.CanWrite || !_instance.CanWrite) return false;
        var obj = Activator.CreateInstance(declaring)!;
        _type.SetValue(obj, t);
        _group.SetValue(obj, g);
        _instance.SetValue(obj, i);
        result = obj;
        return true;
    }
}
