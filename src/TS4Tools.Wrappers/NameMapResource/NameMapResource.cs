// Source: legacy_references/Sims4Tools/s4pi Wrappers/NameMapResource/NameMapResource.cs
// Source: legacy_references/TS4MorphMaker/src/NameMap.cs lines 11-56

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Name Map resource containing hash-to-name mappings.
/// Resource Type: 0x0166038C
/// </summary>
/// <remarks>
/// Source: s4pi Wrappers/NameMapResource/NameMapResource.cs
/// Format: version (uint32), count (int32), entries (ulong hash, int32 length, char[] name).
/// Names are BinaryReader/BinaryWriter chars, i.e. UTF-8 encoded with the length counted in chars
/// (NameMapResource.cs lines 60-61 ReadChars, lines 75-76 Write(char[])).
/// Handler TypeId: 0x0166038C
/// <para>
/// Planned difference from legacy: s4pi (NameMapResource.cs line 61) holds the entries in a dictionary, so it
/// refuses a name map with a repeated hash. TS4 MorphMaker (NameMap.cs lines 12-13 and 32-44) holds them in two lists
/// in file order and reads such a map. MorphMaker is the first reference for the formats that it reads (AGENTS.md,
/// DECISIONS.md D-0024), and no game data decides: no name map of the game (3 non-empty) or of the sample mods (133)
/// has a repeated hash (survey of December 2026). So this class reads such a map, keeps every entry in file order
/// (<see cref="Entries"/>), and the writer writes them all, so the map gives back its bytes.
/// </para>
/// <para>
/// The <see cref="IDictionary{TKey, TValue}"/> view shows one entry for each hash: the first entry with that hash in
/// file order. A lookup (the indexer, <see cref="TryGetValue"/>, <see cref="ContainsKey"/>) gives its name, as the
/// lookups of MorphMaker do (<c>getName</c>, NameMap.cs lines 58-70, takes the first index). <see cref="Count"/>,
/// <see cref="Keys"/>, <see cref="Values"/> and the enumerator show only these entries, in the order of the first
/// entry of each hash. A later entry with the same hash is kept for the writer but is not in that view. An edit
/// through the dictionary:
/// </para>
/// <list type="bullet">
/// <item>A set through the indexer changes the name of the first entry of the hash and keeps its place, as
/// MorphMaker <c>setName</c> (NameMap.cs lines 72-84) does. The later entries of the hash keep their names. A set of a
/// hash that is not in the map adds an entry at the end.</item>
/// <item><see cref="Add(ulong, string)"/> throws <see cref="ArgumentException"/> for a hash that the map holds, as
/// a dictionary does, and adds an entry at the end otherwise.</item>
/// <item><see cref="Remove(ulong)"/> removes every entry with the hash, so that the hash is no longer in the
/// dictionary view. Planned difference from MorphMaker: its <c>deleteName</c> (NameMap.cs lines 107-120) removes
/// only the first entry, and a later entry would then show as the name of the hash.</item>
/// </list>
/// </remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1710:Identifiers should have correct suffix", Justification = "Domain-specific resource type, not a generic collection")]
public sealed class NameMapResource : TypedResource, IDictionary<ulong, string>
{
    /// <summary>
    /// The version of a new name map. All game and sample mod name maps have this version.
    /// </summary>
    public const uint CurrentVersion = 1;

    // Every entry in file order, repeated hashes included. The writer writes this list.
    private readonly List<KeyValuePair<ulong, string>> _entries = [];

    // The index in _entries of the first entry of each hash: the dictionary view.
    private readonly Dictionary<ulong, int> _first = [];

    private readonly ReadOnlyEntryList _entriesView;
    private readonly KeyView _keys;
    private readonly ValueView _values;

    // Changes when an entry with a new hash is added, so that an enumerator of the dictionary view stops after such an
    // edit, as the enumerator of the Dictionary of 0.7.0 does. A new name for a hash that the map holds, Remove and
    // Clear do not stop it, as they do not stop the enumerator of a Dictionary.
    private int _addCount;

    /// <summary>
    /// Format version. The reader takes any version with the layout of version 1, and the writer writes the version
    /// that was read.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: s4pi (NameMapResource.cs lines 56-58) refuses a version other than 1. TS4
    /// MorphMaker (NameMap.cs lines 34 and 48) reads any version with the same layout and writes it back. All 3
    /// non-empty name maps of the game and all 133 of the sample mods have version 1 (survey of December 2026), so no
    /// game data decides, and MorphMaker wins (DECISIONS.md D-0024).
    /// </remarks>
    public uint Version { get; private set; } = CurrentVersion;

    /// <summary>
    /// The number of hashes in this name map: the number of entries in the dictionary view. A hash that the data holds
    /// more than once counts once. <see cref="Entries"/> has every entry.
    /// </summary>
    public int Count => _first.Count;

    /// <summary>
    /// Every entry of the name map in file order, with a repeated hash as often as the data holds it. The writer writes
    /// these entries. The list is a read-only view that follows the edits of the dictionary.
    /// </summary>
    public IReadOnlyList<KeyValuePair<ulong, string>> Entries => _entriesView;

    /// <summary>
    /// Creates a new NameMapResource by parsing data.
    /// </summary>
    public NameMapResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
        // Parse (called by the base constructor) fills _entries and _first, whose initializers run first. The views
        // only read them later.
        _entriesView = new ReadOnlyEntryList(this);
        _keys = new KeyView(this);
        _values = new ValueView(this);
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 8)
            throw new ResourceFormatException("NameMap data too short for header.");

        int offset = 0;

        // Read header. Any version is read with the layout of version 1 (see Version).
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        int entryCount = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        // Each entry is at least 12 bytes (hash + string length)
        CountGuard.Check(entryCount, data.Length - offset, 12, "NameMap entry");

        _entries.Clear();
        _first.Clear();
        _entries.EnsureCapacity(entryCount);

        // Read entries
        for (int i = 0; i < entryCount; i++)
        {
            if (offset + 12 > data.Length)
                throw new ResourceFormatException($"Unexpected end of NameMap data at entry {i}");

            ulong hash = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            int stringLength = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
            offset += 4;

            // Each char takes at least one UTF-8 byte.
            if (stringLength < 0 || stringLength > data.Length - offset)
                throw new ResourceFormatException($"Invalid string length at entry {i}: {stringLength}");

            string name = LegacyChars.ReadUtf8Chars(data, ref offset, stringLength, $"name of NameMap entry {i}");
            // A repeated hash is kept as a second entry, as MorphMaker keeps it (see the class remarks). The
            // dictionary view gives the first one.
            _first.TryAdd(hash, _entries.Count);
            _entries.Add(new(hash, name));
        }

        // Source: NameMapResource.cs lines 63-64 - legacy refuses data after the last entry. Serialize would drop
        // such bytes without a word.
        if (offset != data.Length)
            throw new ResourceFormatException(
                $"NameMap has {data.Length - offset} unexpected bytes after the last entry");
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Planned difference from legacy: the s4pi writer (NameMapResource.cs lines 67-80) throws a
        // NullReferenceException for a null name. The reader never gives a null name, so this writer refuses one with
        // InvalidOperationException and names the hash, as the other writers of this project refuse a state that they
        // cannot write. It also refuses a name with a lone surrogate, as s4pi does with EncoderFallbackException
        // (LegacyChars.CheckNoLoneSurrogate gives the planned difference from legacy: the exception type and message).
        // The writer writes every entry in order, a repeated hash too, as MorphMaker does (NameMap.cs lines 46-56).
        // Calculate total size
        int totalCharBytes = 0;
        foreach (var (hash, value) in _entries)
        {
            if (value is null)
                throw new InvalidOperationException($"NameMap name of hash 0x{hash:X16} is null. Set a name or remove the entry.");
            LegacyChars.CheckNoLoneSurrogate(value, $"NameMap name of hash 0x{hash:X16}");
            totalCharBytes += Encoding.UTF8.GetByteCount(value);
        }

        // Header (8 bytes) + entries (12 bytes each + char data)
        int totalSize = 8 + (_entries.Count * 12) + totalCharBytes;
        var buffer = new byte[totalSize];
        int offset = 0;

        // Write header
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), Version);
        offset += 4;

        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset), _entries.Count);
        offset += 4;

        // Write entries
        foreach (var (hash, name) in _entries)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), hash);
            offset += 8;

            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset), name.Length);
            offset += 4;

            // Source: NameMapResource.cs line 76 - BinaryWriter.Write(char[]) writes UTF-8
            offset += Encoding.UTF8.GetBytes(name, buffer.AsSpan(offset));
        }

        return buffer;
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        Version = CurrentVersion;
        _entries.Clear();
        _first.Clear();
    }

    private void Edited() => OnChanged();

    // Builds the index of the first entry of each hash again, after a removal moved the entries.
    private void IndexFirstEntries()
    {
        _first.Clear();
        for (int i = 0; i < _entries.Count; i++)
            _first.TryAdd(_entries[i].Key, i);
    }

    // The entries of the dictionary view: the first entry of each hash, in file order.
    //
    // 0.7.0 held a Dictionary, and code written for it changes the map inside a loop over it: a new name for a hash
    // of the map, or a Remove. The enumerator of a Dictionary allows both (and Clear), and stops only after an Add of
    // a new key. This enumerator does the same. It goes through the hashes that the map held at its start, gives the
    // name that a hash has now, and leaves out a hash that was removed.
    private IEnumerable<KeyValuePair<ulong, string>> FirstEntries()
    {
        int addCount = _addCount;
        var hashes = new ulong[_first.Count];
        int count = 0;
        for (int i = 0; i < _entries.Count; i++)
        {
            if (_first[_entries[i].Key] == i)
                hashes[count++] = _entries[i].Key;
        }

        foreach (ulong hash in hashes)
        {
            if (addCount != _addCount)
                throw new InvalidOperationException(AddedWhileEnumerated);
            if (_first.TryGetValue(hash, out int index))
                yield return _entries[index];
        }

        if (addCount != _addCount)
            throw new InvalidOperationException(AddedWhileEnumerated);
    }

    private const string AddedWhileEnumerated =
        "An entry with a new hash was added to the NameMap while it was enumerated. Add the entries after the loop, or loop over a copy (ToList()).";

    #region IDictionary<ulong, string> Implementation

    /// <inheritdoc/>
    /// <remarks>A read-only view that follows the edits: one key for each hash, in the order of its first entry.</remarks>
    public ICollection<ulong> Keys => _keys;

    /// <inheritdoc/>
    /// <remarks>A read-only view that follows the edits: the name of the first entry of each hash.</remarks>
    public ICollection<string> Values => _values;

    /// <inheritdoc/>
    public bool IsReadOnly => false;

    /// <inheritdoc/>
    /// <remarks>
    /// The get gives the name of the first entry with the hash. The set changes the name of that entry, or adds an
    /// entry at the end when the map does not hold the hash. A later entry with the same hash keeps its name.
    /// </remarks>
    public string this[ulong key]
    {
        get => _entries[_first[key]].Value;
        set
        {
            if (_first.TryGetValue(key, out int index))
                _entries[index] = new(key, value);
            else
                Append(key, value);
            Edited();
        }
    }

    private void Append(ulong key, string value)
    {
        _first.Add(key, _entries.Count);
        _entries.Add(new(key, value));
        _addCount++;
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The map holds an entry with the hash.</exception>
    public void Add(ulong key, string value)
    {
        if (_first.ContainsKey(key))
            throw new ArgumentException($"The NameMap holds an entry with the hash 0x{key:X16}.", nameof(key));
        Append(key, value);
        Edited();
    }

    /// <inheritdoc/>
    public bool ContainsKey(ulong key) => _first.ContainsKey(key);

    /// <inheritdoc/>
    /// <remarks>Removes every entry with the hash, also a later entry that repeats it.</remarks>
    public bool Remove(ulong key)
    {
        if (!_first.ContainsKey(key))
            return false;
        _entries.RemoveAll(e => e.Key == key);
        IndexFirstEntries();
        Edited();
        return true;
    }

    /// <inheritdoc/>
    public bool TryGetValue(ulong key, [MaybeNullWhen(false)] out string value)
    {
        if (_first.TryGetValue(key, out int index))
        {
            value = _entries[index].Value;
            return true;
        }
        value = null;
        return false;
    }

    /// <inheritdoc/>
    public void Add(KeyValuePair<ulong, string> item) => Add(item.Key, item.Value);

    /// <inheritdoc/>
    public void Clear()
    {
        _entries.Clear();
        _first.Clear();
        Edited();
    }

    /// <inheritdoc/>
    /// <remarks>Compares the name of the first entry with the hash.</remarks>
    public bool Contains(KeyValuePair<ulong, string> item) =>
        TryGetValue(item.Key, out var value) && EqualityComparer<string>.Default.Equals(value, item.Value);

    /// <inheritdoc/>
    public void CopyTo(KeyValuePair<ulong, string>[] array, int arrayIndex) =>
        CopyView(FirstEntries(), Count, array, arrayIndex);

    /// <inheritdoc/>
    /// <remarks>
    /// Removes every entry with the hash when the first entry with the hash has the name, as <see cref="Remove(ulong)"/>.
    /// </remarks>
    public bool Remove(KeyValuePair<ulong, string> item) => Contains(item) && Remove(item.Key);

    /// <inheritdoc/>
    /// <remarks>Enumerates the dictionary view: the first entry of each hash, in file order.</remarks>
    public IEnumerator<KeyValuePair<ulong, string>> GetEnumerator() => FirstEntries().GetEnumerator();

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    #endregion

    private static void CopyView<T>(IEnumerable<T> items, int count, T[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        ArgumentOutOfRangeException.ThrowIfNegative(arrayIndex);
        if (array.Length - arrayIndex < count)
            throw new ArgumentException("The array is too small for the items.", nameof(array));
        foreach (var item in items)
            array[arrayIndex++] = item;
    }

    // A read-only collection of the dictionary view. Its edits throw NotSupportedException, as those of
    // Dictionary.KeyCollection and Dictionary.ValueCollection do.
    private abstract class ViewCollection<T>(NameMapResource owner) : ICollection<T>
    {
        protected NameMapResource Owner { get; } = owner;

        public int Count => Owner.Count;

        public bool IsReadOnly => true;

        public void Add(T item) => throw new NotSupportedException("The view of a NameMap is read-only.");

        public void Clear() => throw new NotSupportedException("The view of a NameMap is read-only.");

        public bool Remove(T item) => throw new NotSupportedException("The view of a NameMap is read-only.");

        public abstract bool Contains(T item);

        public void CopyTo(T[] array, int arrayIndex) => CopyView(Items(), Count, array, arrayIndex);

        public IEnumerator<T> GetEnumerator() => Items().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        protected abstract IEnumerable<T> Items();
    }

    private sealed class KeyView(NameMapResource owner) : ViewCollection<ulong>(owner)
    {
        public override bool Contains(ulong item) => Owner.ContainsKey(item);

        protected override IEnumerable<ulong> Items() => Owner.FirstEntries().Select(e => e.Key);
    }

    private sealed class ValueView(NameMapResource owner) : ViewCollection<string>(owner)
    {
        public override bool Contains(string item) => Items().Contains(item);

        protected override IEnumerable<string> Items() => Owner.FirstEntries().Select(e => e.Value);
    }

    private sealed class ReadOnlyEntryList(NameMapResource owner) : IReadOnlyList<KeyValuePair<ulong, string>>
    {
        public KeyValuePair<ulong, string> this[int index] => owner._entries[index];

        public int Count => owner._entries.Count;

        public IEnumerator<KeyValuePair<ulong, string>> GetEnumerator() => owner._entries.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
