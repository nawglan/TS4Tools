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
/// A message of a property grid row for the user, about a command that ended after a wait (issue #280).
/// </summary>
/// <param name="Text">The message. It names the kept file too (with the profile folder hidden).</param>
/// <param name="KeptFile">
/// The full path of the file that holds the only copy of data that was not applied, or null. A receiver must keep
/// such a notice in view until the user saw it: a status line alone can be replaced by the next status.
/// </param>
public readonly record struct PropertyNotice(string Text, string? KeptFile = null);

/// <summary>
/// An external program that a command of a property grid row starts on a file: the hex editor of a binary row
/// (issue #324).
/// </summary>
/// <param name="Program">The name of the program, with a capital letter, such as "Hex editor".</param>
/// <param name="Property">The name of the row.</param>
/// <param name="File">The full path of the file that the program works on.</param>
public readonly record struct ExternalProgramStart(string Program, string Property, string File);

/// <summary>
/// The record of an external program of a property grid row (<see cref="ExternalProgramStart"/>) in its host, from
/// before the file of the program is written until the data that it returned is applied or kept, or its file is
/// found to hold no change. The program is being started until <see cref="ProgramStarted"/>, then open until
/// <see cref="ProgramExited"/>. Dispose the record at the end. The delete of a file that holds nothing to keep comes
/// after the dispose (<see cref="DeleteFileAsync"/>): it can wait for a network share, and the host must not say that
/// an edit is pending then.
/// </summary>
public interface IExternalProgramRecord : IDisposable
{
    /// <summary>
    /// Deletes a file of the program that holds nothing to keep: the file of a program that did not start, a file
    /// with no change, a file whose data the row has, or the part of the file that a failed write left. The host
    /// can delete the file again when its window closes, if the delete failed or has not ended then (issue #377).
    /// It can be called before and after <see cref="IDisposable.Dispose"/>, which ends only the record of the
    /// program. By default it deletes the file with <paramref name="fileSystem"/> and no more.
    /// </summary>
    /// <param name="fileSystem">The file system of the row, which does every call on the file off the calling thread.</param>
    /// <param name="path">The file. Never a file that can hold an edit that was not applied.</param>
    Task DeleteFileAsync(IFileSystemService fileSystem, string path) => fileSystem.DeleteFileAsync(path);

    /// <summary>
    /// The file of the program is written, and the program starts right after this call: it is open from here.
    /// Until this call the program is being started, and the host does not close (issue #358).
    /// </summary>
    void ProgramStarted();

    /// <summary>
    /// The program exited. It is no longer open, and its data is applied or kept until <see cref="IDisposable.Dispose"/>.
    /// </summary>
    void ProgramExited();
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
    private readonly PropertyInfo? _tgiBlockListProperty;
    private readonly object? _tgiBlockListOwner;
    private readonly bool _hasTgiBlockSelector;
    private readonly List<(PropertyItem Child, PropertyChangedEventHandler Handler)> _childSubscriptions = [];
    private readonly TreeState _tree;
    private ObservableCollection<PropertyItem>? _children;
    private object? _childOwner;
    private object? _reportedValue;
    private bool _hasReportedValue;
    private bool _isExpanded;
    private bool _disposed;

    /// <summary>
    /// Creates a top-level row for property <paramref name="property"/> of <paramref name="target"/>. If the type of
    /// <paramref name="target"/> is read-only for a property grid (<see cref="IsReadOnlyType"/>), this row and every
    /// descendant row are read-only: no row writes a value and no row offers a list command
    /// (see <see cref="IsTreeReadOnly"/>).
    /// </summary>
    /// <remarks>
    /// This is the only public constructor, and it reads the attribute itself, so that no caller can make a writable
    /// tree for a type that the grid cannot save.
    /// </remarks>
    public PropertyItem(object target, PropertyInfo property)
        : this(target, property, notice: null)
    {
    }

    /// <summary>
    /// Creates a top-level row as <see cref="PropertyItem(object, PropertyInfo)"/> does, with a receiver for the
    /// notices of the tree.
    /// </summary>
    /// <param name="target">The object that has the property.</param>
    /// <param name="property">The property that the row shows.</param>
    /// <param name="notice">Receives a text for the user from this row or a descendant row (<see cref="Notify"/>),
    /// also after the row is disposed. Null drops the notices.</param>
    public PropertyItem(object target, PropertyInfo property, Action<PropertyNotice>? notice)
        : this(target, property, notice, externalProgram: null)
    {
    }

    /// <summary>
    /// Creates a top-level row as <see cref="PropertyItem(object, PropertyInfo, Action{PropertyNotice})"/> does, with
    /// a host that records the external programs that the rows of the tree start
    /// (<see cref="BeginExternalProgram"/>).
    /// </summary>
    /// <param name="target">The object that has the property.</param>
    /// <param name="property">The property that the row shows.</param>
    /// <param name="notice">See <see cref="PropertyItem(object, PropertyInfo, Action{PropertyNotice})"/>.</param>
    /// <param name="externalProgram">Records an external program of a row of the tree, also after the row is
    /// disposed. Null records nothing.</param>
    public PropertyItem(object target, PropertyInfo property, Action<PropertyNotice>? notice,
        Func<ExternalProgramStart, IExternalProgramRecord>? externalProgram)
        : this(new PropertyAccessor(() => target, property, null), parent: null, elementIndex: -1, target,
            CreateTree(target, notice, externalProgram))
    {
    }

    private PropertyItem(Accessor accessor, PropertyItem? parent, int elementIndex, object? owner, TreeState tree)
    {
        _accessor = accessor;
        _parent = parent;
        _elementIndex = elementIndex;
        // A top-level row creates the tree state; each descendant row gets the state of its parent.
        _tree = tree;

        _isCatalogTagContext = IsCatalogTagName(accessor.Name)
            || (parent != null && elementIndex >= 0 && (IsCatalogTagName(parent.Name) || parent.RawValue is CatalogTagList));

        if (accessor is PropertyAccessor pa && owner != null)
        {
            _tgiBlockIndexAttr = pa.Property.GetCustomAttribute<TgiBlockIndexAttribute>();
            if (_tgiBlockIndexAttr != null)
            {
                // The list is read each time (TgiBlockList): another editor can replace it. It is also read here, so
                // that a list that cannot be read fails the build of the row, as before (the parent then drops its
                // partly built child rows and tries again on the next refresh).
                _tgiBlockListProperty = owner.GetType().GetProperty(_tgiBlockIndexAttr.ListPropertyName);
                _tgiBlockListOwner = owner;
                _hasTgiBlockSelector = _tgiBlockListProperty?.GetValue(owner) is IList;
            }
        }

        AddItemCommand = new RelayCommand(AddItem, () => CanAddItem);
        InsertItemCommand = new RelayCommand(InsertBefore, () => CanInsertBefore);
        DuplicateItemCommand = new RelayCommand(DuplicateItem, () => CanDuplicate);
        RemoveItemCommand = new RelayCommand(RemoveItem, () => CanRemove);
        RememberReportedValue();
    }

    /// <summary>
    /// Gets whether a property grid cannot change an object of <paramref name="type"/>: the type or a base type carries
    /// <see cref="ReadOnlyAttribute"/> with <c>true</c> (see the remarks of
    /// <see cref="ViewModels.Editors.PropertyGridViewModel"/>). This is the only place that makes this decision.
    /// </summary>
    public static bool IsReadOnlyType(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.GetCustomAttribute<ReadOnlyAttribute>(inherit: true)?.IsReadOnly == true;
    }

    private static TreeState CreateTree(object target, Action<PropertyNotice>? notice,
        Func<ExternalProgramStart, IExternalProgramRecord>? externalProgram)
    {
        ArgumentNullException.ThrowIfNull(target);
        return new TreeState(IsReadOnlyType(target.GetType()), notice, externalProgram);
    }

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Gets whether this row was disposed: its grid was closed or loaded again, or its parent built its child rows
    /// again. A disposed row writes nothing (see <see cref="WriteRawValue"/>), so a control that awaited (a file picker,
    /// an external editor) must test this before it writes, and tell that the edit was not applied.
    /// </summary>
    public bool IsDisposed => _disposed;

    /// <summary>
    /// Gets whether a write through this row or another row of its tree (the top-level row and all its descendant
    /// rows) runs now: a set of a value, a flag or a list edit. A wrapper that raises its change signal inside such a
    /// write reports an edit of the grid, not a change from outside the grid.
    /// </summary>
    public bool IsEditing => _tree.Depth > 0;

    /// <summary>
    /// Gets whether the whole tree of this row is read-only: the grid was loaded with a resource that it cannot change
    /// (<see cref="ViewModels.Editors.PropertyGridViewModel.IsReadOnly"/>). Then no row of the tree writes, at any depth.
    /// Internal: the views read <see cref="IsReadOnly"/> of a row, and only the tests ask about the tree.
    /// </summary>
    internal bool IsTreeReadOnly => _tree.IsReadOnly;

    /// <summary>
    /// Gets whether the tree of this row allows writes at all. Every decision of this class about a write starts here:
    /// <see cref="CanWrite"/> (the editors of a value), the list commands, and the write entry points
    /// <see cref="WriteRawValue"/> and <see cref="TryListEdit"/>, which refuse as a second line of defense.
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

    /// <summary>
    /// Gets whether this property has a TGI block selector: it carries <see cref="TgiBlockIndexAttribute"/> and its
    /// block list was a list when the row was built.
    /// </summary>
    /// <remarks>
    /// It is decided once, so it does not change when another editor later sets the list to null or its getter starts
    /// to throw. The row then still raises <see cref="TgiBlockIndex"/> on each change and refresh, and its selector
    /// shows that there is no list and offers no choice. <see cref="EditorKind"/> and <see cref="IsReadOnly"/>, which
    /// depend on it, do not change either, so they need no change signal.
    /// </remarks>
    public bool HasTgiBlockSelector => _hasTgiBlockSelector;

    /// <summary>
    /// Gets the TGI block list for selector UI: the current value of the list property of the owner, or null if it
    /// cannot be read. It is read each time, so that the selector shows a list that another editor replaced.
    /// </summary>
    public IList? TgiBlockList
    {
        get
        {
            if (_tgiBlockListProperty == null || _tgiBlockListOwner == null) return null;
            try
            {
                return _tgiBlockListProperty.GetValue(_tgiBlockListOwner) as IList;
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                return null;
            }
        }
    }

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
            object converted;
            try
            {
                converted = Convert.ChangeType(value, ValueType, CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException or ArgumentException)
            {
                // Ignore conversion errors - the grid keeps the original value
                return;
            }
            // The write raises TgiBlockIndex (RaiseValueChanged); a refused write raises nothing.
            TrySetRawValue(converted);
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
            // A caller that must know whether the data was written (the binary editor, which keeps the file of the
            // hex editor when it was not) calls TrySetBinaryData.
            if (value != null) TrySetBinaryData(value);
        }
    }

    /// <summary>
    /// Writes <paramref name="data"/> as the value of this binary row. The write raises <see cref="BinaryData"/>
    /// (see <see cref="RaiseValueChanged"/>).
    /// </summary>
    /// <returns>True if the data was written; false if the row refused it (not a binary row, no setter, a read-only
    /// tree, a disposed row) or the setter of the property refused it (for example a setter that tests the
    /// length). Then nothing is raised and the value is as before.</returns>
    internal bool TrySetBinaryData(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!CanWrite || !IsBinaryData) return false;
        // Each branch is boxed as its own type. A conditional expression (a ? data : b ? rom : mem) has the type
        // ReadOnlyMemory<byte>, because byte[] and Memory<byte> both convert to it, so a byte[] property got a
        // ReadOnlyMemory<byte> and its setter refused it: no binary write of a byte[] property was ever written.
        object converted;
        if (ValueType == typeof(byte[]))
            converted = data;
        else if (ValueType == typeof(ReadOnlyMemory<byte>))
            converted = new ReadOnlyMemory<byte>(data);
        else
            converted = new Memory<byte>(data);
        return TrySetRawValue(converted);
    }

    /// <summary>
    /// Gives a text for the user to the receiver of the tree (the status line of the main window). A control of a row
    /// has no status line of its own. The receiver stays after the row is disposed, because a command that waited (a
    /// file picker, an external editor) reports its result then.
    /// </summary>
    /// <param name="text">The text. A path in it must be in the form that the application shows
    /// (<see cref="ErrorText.Redact"/>).</param>
    /// <remarks>
    /// A notice never fails the command that gives it: the callers are event handlers of a control
    /// (<c>async void</c>), often inside a <c>catch</c>, and an exception of the receiver would end the application
    /// while it reports a failure that the handler caught.
    /// </remarks>
    /// <param name="keptFile">
    /// The file that keeps data that was not applied, or null. The text of the notice gets a sentence that names
    /// it and the command that leads back to it, so the text and <see cref="PropertyNotice.KeptFile"/> cannot differ.
    /// </param>
    internal void Notify(string text, string? keptFile = null)
    {
        if (keptFile != null) text = $"{text} The edited data was kept: {ErrorText.Redact(keptFile)}. {ExternalEditFolder.KeptFileHint}";
        if (_tree.Notice is not { } receiver)
        {
            // A grid with no receiver (a design-time grid, a test row). A developer still sees the line.
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] {text}");
            return;
        }

        try
        {
            receiver(new PropertyNotice(text, keptFile));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] A notice was not shown ({ErrorText.Of(ex)}): {text}");
        }
    }

    /// <summary>
    /// Records an external program that a command of this row starts on <paramref name="file"/> in the host of the
    /// tree, such as the main window, which asks before it closes while the program is open (issue #324). Call it
    /// before the file is written (the host does not close while the program is being started, issue #358), and
    /// call <see cref="IExternalProgramRecord.ProgramStarted"/> right before the program starts.
    /// </summary>
    /// <param name="program">The name of the program, with a capital letter, such as "Hex editor".</param>
    /// <param name="file">The file that the program works on.</param>
    /// <returns>The record, or null when the tree has no host (a test row, a design-time grid).</returns>
    /// <remarks>No legacy counterpart: the s4pe grid is a modal form, so its window cannot close during the wait.</remarks>
    internal IExternalProgramRecord? BeginExternalProgram(string program, string file) =>
        _tree.ExternalProgram?.Invoke(new ExternalProgramStart(program, Name, file));

    /// <summary>
    /// Writes the data that a command of the binary editor got after a wait (the file picker of Import, the external
    /// hex editor of Edit), as <see cref="TrySetBinaryData"/> does. When the data is not written, the user gets a
    /// notice (<see cref="Notify"/>) with the reason and with the file that keeps the data (issue #280).
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/ReaderEditorPanel.cs lines 68-117 (Import) and
    /// 181-236 (Edit). Legacy has no such notice: its grid is a modal form, so its row cannot go away during the wait.
    /// Here the main window is not blocked, and the row is gone when the user selected another resource, hid the grid
    /// or closed the package.
    /// </remarks>
    /// <param name="data">The data to write.</param>
    /// <param name="command">The start of the notice, for example "Import" or "Hex edit".</param>
    /// <param name="keptFile">The file that keeps the data when it is not written, or null.</param>
    /// <returns>True if the data was written.</returns>
    internal bool ApplyBinaryDataAfterWait(byte[] data, string command, string? keptFile)
    {
        if (TrySetBinaryData(data)) return true;
        // Short, because the status bar cuts a long text and the file name comes last: the row is gone when another
        // resource was selected, or the grid was closed or loaded again.
        // A live row has the reason of the setter (WriteError), which the user can act on.
        var reason = IsDisposed ? "its property grid row is gone" : RefusalReason();
        Notify($"{command} of {Name} not applied: {reason}.", keptFile);
        return false;
    }

    /// <summary>The reason of the setter for a refused write (<see cref="WriteError"/> without the name of the row).</summary>
    private string RefusalReason()
    {
        if (WriteError is not { } error) return "the property refused the data";
        var prefix = $"{Name}: ";
        return (error.StartsWith(prefix, StringComparison.Ordinal) ? error[prefix.Length..] : error).TrimEnd('.');
    }

    /// <summary>
    /// Gets the length of the binary data of this row with no copy, or null if this is not a binary row or the value
    /// cannot be read. <see cref="BinaryData"/> copies the payload of a <see cref="ReadOnlyMemory{T}"/> or
    /// <see cref="Memory{T}"/> property, so the size label and the buttons of the binary cell read this. The text of
    /// the row takes the length of the value that it already read (<see cref="BinaryLengthOf"/>).
    /// </summary>
    internal int? BinaryLength
    {
        get
        {
            return IsBinaryData ? BinaryLengthOf(RawValue) : null;
        }
    }

    /// <summary>The length of a binary value with no copy, or null if <paramref name="value"/> is none.</summary>
    private static int? BinaryLengthOf(object? value) => value switch
    {
        byte[] arr => arr.Length,
        ReadOnlyMemory<byte> rom => rom.Length,
        Memory<byte> mem => mem.Length,
        _ => null
    };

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
    /// <para>
    /// Another editor can change a list or an object in place, for example the STBL editor adds an entry to the list
    /// of entries. The object keeps its identity, so the test of <see cref="RefreshValue"/> sees no change. So a row
    /// whose value is the same reference object (not null and not a string) raises its change, so that its summary
    /// (for example "N items") is read again, and it refreshes its built child rows in place, with this method:
    /// </para>
    /// <list type="bullet">
    /// <item>A list row keeps its element rows, and adds or removes rows only at the tail when the count changed. It
    /// takes a new adapter of the list, which its element rows read: the adapter of a collection with no indexer
    /// holds a copy of the elements.</item>
    /// <item>A nested object row keeps the rows of its properties.</item>
    /// <item>A row whose child rows no longer fit (the value became a list, or the rows read another object) builds
    /// them again, as before.</item>
    /// </list>
    /// <para>
    /// A child row whose value changed (another element at its index, another struct value, string or number) raises
    /// its change and builds its own child rows again, as <see cref="RefreshValue"/> does. A child with the same value
    /// type or string does nothing. So an outside change that does not change the shape of the tree creates no row:
    /// the expanded rows stay expanded, the selection and the focus stay on their rows, and a long list is not built
    /// again on each edit of the other editor.
    /// </para>
    /// <para>
    /// Value types, strings and null at this row keep the test of <see cref="RefreshValue"/>. A struct that did not
    /// change keeps its child rows, also when a field of it refers to a list that changed in place.
    /// </para>
    /// </remarks>
    public void RefreshAfterOutsideChange() => Refresh(sameObjectMayHaveChanged: true);

    private void Refresh(bool sameObjectMayHaveChanged)
    {
        if (_disposed) return;
        bool failed = false;
        // While a refresh of the tree runs, a child does not make its parent raise (see AddChild).
        _tree.Refreshing++;
        try
        {
            var current = _accessor.GetValue();
            bool same = _hasReportedValue && IsSameValue(current, _reportedValue);
            // A TGI block index row shows an entry of another property (the block list), which can change while the
            // index stays. So it raises on each refresh, and its selector reads the list again.
            if (same && !HasTgiBlockSelector && !(sameObjectMayHaveChanged && IsReferenceObject(current)))
            {
                return;
            }
            if (_children != null)
            {
                if (same)
                    RefreshChildrenInPlace(current!);
                else
                    BuildChildren();
            }
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // No child rows that read an old or a partly built value stay behind.
            failed = true;
            if (_children != null)
                ClearChildren();
        }
        finally
        {
            _tree.Refreshing--;
        }
        RaiseValueChanged();
        if (failed)
            _hasReportedValue = false;
    }

    /// <summary>
    /// Refreshes the built child rows of <paramref name="current"/>, the same reference object as before, in place
    /// (see <see cref="RefreshAfterOutsideChange"/>).
    /// </summary>
    private void RefreshChildrenInPlace(object current)
    {
        var list = PropertyListAdapter.TryCreate(current, _accessor.ValueType, ReplaceCallback);
        if (list != null)
        {
            if (_childOwner is not PropertyListAdapter old || !ReferenceEquals(old.List, current))
            {
                BuildChildren();
                return;
            }

            // The element rows read the adapter in _childOwner (ElementAccessor), so they read the new one.
            _childOwner = list;
            int count = Math.Min(list.Count, MaxChildRows);
            while (_children!.Count > count)
                RemoveLastChild();
            foreach (var child in _children.ToList())
                child.Refresh(sameObjectMayHaveChanged: true);
            for (int i = _children.Count; i < count; i++)
                AddChild(CreateElementRow(list, i));
            return;
        }

        if (!IsFlags && IsComplex(ValueType, current) && ReferenceEquals(_childOwner, current))
        {
            foreach (var child in _children!.ToList())
                child.Refresh(sameObjectMayHaveChanged: true);
            return;
        }

        BuildChildren();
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
                AddChild(new PropertyItem(new FlagAccessor(this, name, flag), this, -1, null, _tree));
            }
            return;
        }

        var list = PropertyListAdapter.TryCreate(value, _accessor.ValueType, ReplaceCallback);
        if (list != null)
        {
            _childOwner = list;
            int count = Math.Min(list.Count, MaxChildRows);
            for (int i = 0; i < count; i++)
            {
                AddChild(CreateElementRow(list, i));
            }
            return;
        }

        if (!IsComplex(ValueType, value)) return;

        // Nested object: one row per readable public property. Value types are edited on this box and written back.
        _childOwner = value;
        var owner = value;
        // The child row that writes a field reports the write: this write back of the box runs inside it. The
        // write back is refused only when this row is disposed or the tree is read-only, and then the child row
        // refused its own write before (the rows of a tree share its state, and a parent disposes its children).
        Action<object>? writeBack = value.GetType().IsValueType ? box => WriteRawValue(box) : null;
        foreach (var prop in GetDisplayProperties(value.GetType()))
        {
            AddChild(new PropertyItem(new PropertyAccessor(() => owner, prop, writeBack), this, -1, owner, _tree));
        }
    }

    private PropertyItem CreateElementRow(PropertyListAdapter list, int index) =>
        new(new ElementAccessor(this, list, index), this, index, list.List, _tree);

    private void AddChild(PropertyItem child)
    {
        PropertyChangedEventHandler handler = (_, e) =>
        {
            // While a refresh of the tree runs (Refreshing > 0), each row that the refresh visits raises its own
            // change, and a row raises after the refresh of its child rows. So the raise of a child is not passed up
            // then: it would make each ancestor raise again for each child, up to the top. This is safe because a
            // refresh only reads. A write that a handler starts during a refresh holds the edit scope (Depth > 0), and
            // its raise is passed up as before, so the edit is still reported.
            if (e.PropertyName == nameof(Value) && (_tree.Refreshing == 0 || _tree.Depth > 0))
                OnChildEdited();
            else if (e.PropertyName == nameof(WriteError) && child.WriteError is { } error)
                SetWriteError(error);
        };
        child.PropertyChanged += handler;
        _childSubscriptions.Add((child, handler));
        _children!.Add(child);
    }

    private void RemoveLastChild()
    {
        int last = _childSubscriptions.Count - 1;
        var (child, handler) = _childSubscriptions[last];
        child.PropertyChanged -= handler;
        child.Dispose();
        _childSubscriptions.RemoveAt(last);
        _children!.RemoveAt(last);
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

    /// <summary>Gets the readable public instance properties shown for a nested object, in display order.</summary>
    internal static IEnumerable<PropertyInfo> GetDisplayProperties(Type type)
    {
        bool isList = PropertyListAdapter.IsListType(type);
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Where(p => !typeof(Stream).IsAssignableFrom(p.PropertyType))
            .Where(p => !(isList && CollectionMetaProperties.Contains(p.Name)));
        return ForDisplay(type, properties, topLevel: false);
    }

    /// <summary>
    /// Selects and orders the rows of the properties of an object of <paramref name="type"/>. The top-level rows of the
    /// grid and the rows of a nested object both come here.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An object of the legacy API (<see cref="s4pi.Interfaces.AApiVersionedFields"/>, the base class of every object
    /// of an s4pi plugin) is ordered as s4pe orders it, at every level: by
    /// <see cref="s4pi.Interfaces.ElementPriorityAttribute"/> (a property with none comes last), then by ordinal name.
    /// Source: legacy_references/Sims4Tools/s4pi/Interfaces/AApiVersionedFields.cs line 206 (GetContentFields sorts
    /// with PriorityComparer) and lines 243-262 (PriorityComparer); legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/
    /// S4PIPropertyGrid.cs lines 158-178 (AApiVersionedFieldsCTD.GetProperties takes that list for each nested
    /// object); legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/NewGridForm.Designer.cs line 126
    /// (PropertySort.NoSort: the grid keeps the order).
    /// </para>
    /// <para>
    /// Every other type keeps the order that it had: the top-level rows put the key properties first and then sort
    /// by name, and the rows of a nested object keep the order of the declaration. The wrappers of TS4Tools carry no
    /// priority, so the legacy order would sort them by name only, and their nested rows would lose the order of the
    /// file format that the declaration follows. Only a type that derives from the legacy base class counts as
    /// legacy, also when another type carries the legacy attribute: s4pe shows no other kind of object, and the
    /// rule then depends on one test of the type and not on the attributes of single properties.
    /// </para>
    /// <para>
    /// A legacy object does not show the properties of the legacy API itself (<see cref="LegacyApiProperties"/>):
    /// s4pe lists only the content fields of an object, and the content fields never include them. Source:
    /// legacy_references/Sims4Tools/s4pi/Interfaces/AApiVersionedFields.cs lines 119-129 (banlist: the public
    /// properties of AApiVersionedFields) and lines 186-209 (GetContentFields leaves them out);
    /// legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs lines 158-178 (the grid lists
    /// value.ContentFields). It does not show the content field "Value" either (<see cref="LegacyValueField"/>).
    /// Planned difference from legacy: s4pe also leaves out a field that cannot be written
    /// (canWrite), and this grid shows it as a read-only row, for a legacy object as for every other object, because
    /// a user can read and copy a value that cannot be edited.
    /// </para>
    /// </remarks>
    internal static IEnumerable<PropertyInfo> ForDisplay(Type type, IEnumerable<PropertyInfo> properties, bool topLevel)
    {
        if (typeof(s4pi.Interfaces.AApiVersionedFields).IsAssignableFrom(type))
        {
            return properties
                .Where(p => !LegacyApiProperties.Contains(p.Name) && p.Name != LegacyValueField)
                .OrderBy(p => s4pi.Interfaces.ElementPriorityAttribute.GetPriority(type, p.Name))
                .ThenBy(p => p.Name, StringComparer.Ordinal);
        }

        return topLevel
            ? properties.OrderBy(p => p.Name is "Version" or "ResourceType" or "ResourceGroup" or "Instance" ? -1 : 0)
                .ThenBy(p => p.Name)
            : properties.OrderBy(p => p.MetadataToken);
    }

    /// <summary>
    /// The names of the public properties of the legacy base class (RequestedApiVersion, RecommendedApiVersion,
    /// ContentFields and its indexer), computed as the Compatibility layer computes its ban list.
    /// </summary>
    private static readonly FrozenSet<string> LegacyApiProperties =
        typeof(s4pi.Interfaces.AApiVersionedFields).GetProperties().Select(p => p.Name).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// The content field of a legacy object that s4pe leaves out of its grid by name. It is the text of the whole
    /// object (the ValueBuilder of the legacy API, which the Value view shows), so as a row it would repeat every
    /// other row in one string, and each refresh of the rows would build that string again. Source:
    /// legacy_references/Sims4Tools/s4pe/s4pePropertyGrid/S4PIPropertyGrid.cs line 164 (the filter "Stream", "Value";
    /// a Stream property is left out by its type, see <see cref="GetDisplayProperties"/>).
    /// </summary>
    private const string LegacyValueField = "Value";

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
            return PropertyListAdapter.TryCreate(_accessor.GetValue(), _accessor.ValueType, ReplaceCallback);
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
        TryListEdit(() => list.AddDefault(), this);
    }

    /// <summary>Removes this element from its list.</summary>
    public void RemoveItem()
    {
        if (!CanRemove) return;
        var parent = _parent!;
        var list = parent.GetListAdapter()!;
        TryListEdit(() => list.RemoveAt(_elementIndex), parent);
    }

    /// <summary>Inserts a default element before this one.</summary>
    public void InsertBefore()
    {
        if (!CanInsertBefore) return;
        var parent = _parent!;
        var list = parent.GetListAdapter()!;
        TryListEdit(() => list.Insert(_elementIndex, PropertyListAdapter.CreateDefault(list.ElementType)), parent);
    }

    /// <summary>Appends a copy of this element.</summary>
    public void DuplicateItem()
    {
        if (!CanDuplicate) return;
        var parent = _parent!;
        var list = parent.GetListAdapter()!;
        var value = RawValue is ICloneable c && !ValueType.IsValueType ? c.Clone() : RawValue;
        TryListEdit(() => list.Insert(list.Count, value), parent);
    }

    /// <summary>
    /// Runs a list command: <paramref name="edit"/>, then the update of <paramref name="listRow"/> if the edit
    /// succeeded. Both run in the edit scope, so that the report of the edit (the value change of the list row) counts
    /// as an edit also when it runs during a refresh of the tree.
    /// </summary>
    private void TryListEdit(Action edit, PropertyItem listRow)
    {
        // Second line of defense: the list commands are not offered in a read-only tree. A disposed row belongs to a
        // grid that no longer shows its wrapper (or to rows that were built again), so a write through it is lost.
        if (!TreeCanWrite || _disposed || listRow._disposed) return;
        _tree.Depth++;
        try
        {
            try
            {
                edit();
            }
            catch (Exception ex) when (IsWriteRefusal(ex))
            {
                ReportWriteError(ex);
                return;
            }
            ClearWriteError();
            listRow.AfterListEdit();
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

    /// <summary>
    /// Writes <paramref name="value"/> (<see cref="WriteRawValue"/>) and treats a setter that refuses the value as a
    /// write that did not happen. Every editor of a value writes through this method.
    /// </summary>
    /// <returns>True only if the value was written. A write raises the change of the row itself, so a caller that
    /// only writes (a text, check box, enum or TGI block editor) needs no result. A caller that does more after a
    /// write (<see cref="TrySetBinaryData"/>, whose caller keeps a file when the write failed) must test it.</returns>
    private bool TrySetRawValue(object? value)
    {
        try
        {
            return WriteRawValue(value);
        }
        catch (Exception ex) when (IsWriteRefusal(ex))
        {
            ReportWriteError(ex);
            return false;
        }
    }

    /// <summary>
    /// Whether <paramref name="ex"/> is a setter or a list that refuses a value: the write did not happen, and the
    /// row reports it (<see cref="WriteError"/>). One filter for a value write and a list command, so that they
    /// cannot drift apart.
    /// </summary>
    private static bool IsWriteRefusal(Exception ex) =>
        ex is TargetInvocationException or ArgumentException or InvalidCastException or NotSupportedException
            or InvalidOperationException or FormatException or OverflowException;

    /// <summary>
    /// Why the last write of this row, or of a row below it, was refused, with the name of that row: for example
    /// <c>Text: The data of this resource is not text, ...</c> (issue #264). Null when that write was written, and
    /// before the first write.
    /// </summary>
    /// <remarks>
    /// A refused write raises no change of the value (see <see cref="TrySetRawValue"/>), so the grid would show
    /// nothing. The row raises a change of this property in its place, and each ancestor row takes the value and
    /// raises it too, so that the grid, which listens to the top-level rows, can show it in its status line. A value
    /// write and a list command (<see cref="TryListEdit"/>) both set it. A write that was written ends it on the row
    /// and on each row above it. A text that does not parse as the type of the row sets it too. The cell of the row
    /// learns of it from this property and shows the value of the row again (<see cref="RefusedWriteReset"/>, issue
    /// #282).
    /// </remarks>
    public string? WriteError { get; private set; }

    private void ReportWriteError(Exception exception)
    {
        // A setter that reflection called throws inside a TargetInvocationException.
        var cause = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
        SetWriteError($"{Name}: {ErrorText.Of(cause)}");
    }

    /// <summary>
    /// Ends the error of this row and of each row above it, after a write that was written. The rows above hold the
    /// error of another row below them, which this row does not know, so each one is cleared here.
    /// </summary>
    private void ClearWriteError()
    {
        for (var row = this; row != null; row = row._parent)
            row.SetWriteError(null);
    }

    private void SetWriteError(string? error)
    {
        // The same refusal two times in a row is raised two times: the grid shows it again after another status.
        if (error is null && WriteError is null) return;
        WriteError = error;
        Raise(nameof(WriteError));
    }

    /// <summary>
    /// Writes <paramref name="value"/> into the target and reports the edit. Every write of the grid goes through
    /// this method or <see cref="TryListEdit"/> (the text, check box, enum, flag, binary and TGI block editors, the
    /// write back of a struct and the resize of an array), and both hold the edit scope while they run
    /// (<see cref="IsEditing"/>). Writes nest: a child row of a struct writes its box back through this method of
    /// its parent, so the scope counts the depth.
    /// </summary>
    /// <returns>True if the value was written; false if the row refused the write (a read-only tree or a disposed
    /// row). A caller that reports the write (a change signal, a message) must not report a refused one.</returns>
    private bool WriteRawValue(object? value)
    {
        // Second line of defense: no editor of a read-only tree calls this, and a write of an element of a list (which
        // can be writable even when the list is declared read-only) also comes here or through TryListEdit. A disposed
        // row refuses too: a control that awaited (a file picker, an external hex editor) can call this after the grid
        // was closed, and the write would go into a wrapper that nothing reads.
        if (!TreeCanWrite || _disposed) return false;
        _tree.Depth++;
        try
        {
            _accessor.SetValue(value);
            ClearWriteError();
            if (_children != null && value is not null && !ReferenceEquals(value, _childOwner))
            {
                BuildChildren();
            }
            RaiseValueChanged();
            return true;
        }
        finally
        {
            _tree.Depth--;
        }
    }

    /// <summary>
    /// The callback that a list adapter calls to replace the collection (to resize an array), or null when this row
    /// cannot write. The list command that resizes reports the edit (<see cref="TryListEdit"/>), and the write raises
    /// the change of this row itself, so the callback has no result.
    /// </summary>
    private Action<object>? ReplaceCallback => CanWrite ? value => WriteRawValue(value) : null;

    private void RaiseValueChanged()
    {
        RememberReportedValue();
        Raise(nameof(BoolValue));
        Raise(nameof(EnumName));
        // The cells of a TGI block row and of a binary row read these, not Value. The row object of a cell does not
        // change, so the cell is not built again: it must learn of the change from the row.
        if (HasTgiBlockSelector) Raise(nameof(TgiBlockIndex));
        if (IsBinaryData) Raise(nameof(BinaryData));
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

            // The value that was read above: BinaryLength would call the getter of the property a second time.
            if (IsBinaryData)
                return $"({BinaryLengthOf(value) ?? 0} bytes)";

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
        if (!CanWrite || value == null || _disposed) return;
        if (TryParse(value, ValueType, out var converted))
        {
            TrySetRawValue(converted);
            return;
        }
        // A text that does not parse is a refused write too: the grid says why, and the cell shows the value of the
        // property again (RefusedWriteReset, issue #282). Before, the grid said nothing and the cell kept the text.
        // ValueType is the underlying type of a nullable type, so the message says "uint", not "Nullable<uint>".
        SetWriteError($"{Name}: \"{ShortText(value)}\" is not a value of type {GetSimpleTypeName(ValueType)}.");
    }

    /// <summary>The longest typed text that a message of a row quotes, before it is cut.</summary>
    internal const int MaxQuotedTextLength = 60;

    /// <summary>
    /// How much text past <see cref="MaxQuotedTextLength"/> the redactor sees: more than the length of any folder that
    /// it hides, so that a folder that starts in the quoted part is hidden as a whole.
    /// </summary>
    internal const int QuotedTextRedactMargin = 1024;

    /// <summary>
    /// The typed text as a message quotes it: on one line, with the profile folder hidden (a pasted path can hold it),
    /// and cut after <see cref="MaxQuotedTextLength"/> characters with "...".
    /// </summary>
    /// <remarks>
    /// A control character, a line or paragraph separator (U+2028, U+2029) and a format character (for example the
    /// direction controls U+202A-U+202E and U+2066-U+2069) become a space: they break the status line or reorder the
    /// rest of the message. Only the first <see cref="MaxQuotedTextLength"/> plus
    /// <see cref="QuotedTextRedactMargin"/> characters are read, so a long pasted text costs no more than a short one.
    /// The folder is hidden before the cut to <see cref="MaxQuotedTextLength"/>, so that the cut cannot leave a part of
    /// it that no rule matches.
    /// </remarks>
    private static string ShortText(string text)
    {
        var head = text.Length > MaxQuotedTextLength + QuotedTextRedactMargin
            ? text[..(MaxQuotedTextLength + QuotedTextRedactMargin)]
            : text;
        var builder = new StringBuilder(head.Length);
        foreach (var c in head)
            builder.Append(BreaksTheLine(c) ? ' ' : c);
        var line = ErrorText.Redact(builder.ToString());
        if (line.Length <= MaxQuotedTextLength && head.Length == text.Length) return line;
        var length = Math.Min(line.Length, MaxQuotedTextLength);
        if (length == MaxQuotedTextLength && char.IsHighSurrogate(line[length - 1])) length--;
        return line[..length] + "...";
    }

    /// <summary>Whether <paramref name="c"/> must not appear in a one-line message (see <see cref="ShortText"/>).</summary>
    private static bool BreaksTheLine(char c) => char.GetUnicodeCategory(c) is UnicodeCategory.Control
        or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Format;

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
    private sealed class TreeState(bool isReadOnly, Action<PropertyNotice>? notice,
        Func<ExternalProgramStart, IExternalProgramRecord>? externalProgram)
    {
        /// <summary>The receiver of the notices of the tree (<see cref="PropertyItem.Notify"/>), or null.</summary>
        public Action<PropertyNotice>? Notice { get; } = notice;

        /// <summary>The host that records the external programs of the tree (<see cref="BeginExternalProgram"/>), or null.</summary>
        public Func<ExternalProgramStart, IExternalProgramRecord>? ExternalProgram { get; } = externalProgram;

        public int Depth;

        /// <summary>The depth of the refreshes that run through the tree (see <see cref="AddChild"/>).</summary>
        public int Refreshing;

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

    /// <summary>
    /// An element of the list of <paramref name="parent"/>. It reads the adapter that the parent holds now, so that an
    /// outside refresh can give it a new adapter (<see cref="RefreshAfterOutsideChange"/>). It reads
    /// <paramref name="initial"/> when the parent holds none.
    /// </summary>
    private sealed class ElementAccessor(PropertyItem parent, PropertyListAdapter initial, int index) : Accessor
    {
        private PropertyListAdapter List => parent._childOwner as PropertyListAdapter ?? initial;

        public override string Name => $"[{index:X}]";
        public override Type ValueType => List[index]?.GetType() is { } t && List.ElementType == typeof(object) ? t : List.ElementType;
        public override bool CanWrite => List.CanSetItem;
        public override object? Owner => List.List;
        public override object? GetValue() => List[index];

        public override void SetValue(object? value) => List.SetItem(index, value);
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

    public string Format(object value)
    {
        var (type, group, instance) = Read(value);
        return $"0x{type:X8}-0x{group:X8}-0x{instance:X16}";
    }

    /// <summary>Reads the type, group and instance of <paramref name="value"/>.</summary>
    public (uint Type, uint Group, ulong Instance) Read(object value) =>
        ((uint)_type.GetValue(value)!, (uint)_group.GetValue(value)!, (ulong)_instance.GetValue(value)!);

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
