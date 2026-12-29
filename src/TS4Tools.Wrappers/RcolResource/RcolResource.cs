// Source: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/GenericRCOLResource.cs
// Source: legacy_references/TS4MorphMaker/src/BOND.cs lines 66-119 (the header of a BOND resource)

using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers;

/// <summary>
/// Generic RCOL (Resource Container Object Layout) resource.
/// RCOL resources contain one or more chunks, each identified by a TGI block.
/// Source: GenericRCOLResource.cs from legacy s4pi Wrappers/GenericRCOLResource/
/// </summary>
/// <remarks>
/// A BOND resource (type 0x0355E0A6) can have the header layout of TS4 MorphMaker, which the reader takes first. See
/// <see cref="HeaderLayout"/>. For a GEOM (type 0x015A1849) and a BOND the writer refuses a form that neither the game
/// nor TS4 MorphMaker gives to a new resource, unless the resource was loaded with it (DECISIONS.md D-0026): see
/// <see cref="Version"/>, <see cref="HeaderLayout"/>, <see cref="GeomBlock.FaceIndexSize"/> and
/// <see cref="BondBlock.Version"/>. The mark "loaded with" of the face index size and of the body version belongs to the
/// resource, so a block that <see cref="ReplaceChunk"/>, <see cref="AddChunk"/> or <see cref="InsertChunk"/> brings
/// from another resource does not carry it: in a GEOM the writer refuses a <see cref="GeomBlock"/> whose face index
/// size is not 2, unless this resource was loaded with the same face index size, and in a BOND it refuses a
/// <see cref="BondBlock"/> whose body version is not 1, unless this resource was loaded with a chunk of that body
/// version. This check takes a GeomBlock with size 2 in every GEOM and a BondBlock with body version 1 in every BOND;
/// the other checks of the writer still apply to it, for example a face with an index above 65535 at size 2. The
/// writer also refuses a GEOM that its reader does not open (DECISIONS.md D-0025): one with another number of chunks
/// than one, one whose chunk is not a GeomBlock unless the resource was loaded so, and one whose chunk key has the type
/// of another registered block, when the reader does not open the chunk under that type. The reader of a GEOM refuses
/// the first, reads the chunk by the type of its key, and then reads it as a GeomBlock (<see cref="AddChunk"/>,
/// <see cref="ReplaceChunk"/>). Every other type is read and written as s4pi does.
/// </remarks>
public sealed class RcolResource : TypedResource, IWriterCheck
{
    /// <summary>
    /// Minimum header size in bytes (5 x uint32 = 20 bytes).
    /// </summary>
    private const int MinHeaderSize = 20;

    /// <summary>
    /// Maximum reasonable chunk count for validation.
    /// </summary>
    private const int MaxChunkCount = 10000;

    /// <summary>
    /// Maximum reasonable external resource count for validation.
    /// </summary>
    private const int MaxExternalCount = 10000;

    private byte[] _rawData = [];
    private readonly List<RcolTgiBlock> _externalResources = [];
    private readonly List<RcolChunkEntry> _chunks = [];
    private uint _version;
    private int _publicChunksCount;
    private uint _unused;
    private RcolHeaderLayout _headerLayout;
    // The version and the header layout that the reader gave at load; null for a new resource and for data that did
    // not parse. The writer of a GEOM or a BOND takes a kept-only value only when it is the loaded one (D-0026).
    private uint? _loadedVersion;
    private RcolHeaderLayout? _loadedHeaderLayout;
    // The face index size of the GeomBlock of a GEOM, and the body versions of the BondBlock chunks of a BOND (a BOND
    // of the Rcol layout can hold more than one), that the reader gave at load; null for a new resource. The mark
    // belongs to the resource and not to the block, because ReplaceChunk, AddChunk and InsertChunk can move a loaded
    // block into another resource (D-0026).
    private byte? _loadedFaceIndexSize;
    private HashSet<uint>? _loadedBondVersions;
    private bool _loadedGeomChunkOfOtherKind;
    // Set by each edit of the header and of the lists (MarkEdited), and by AddChunkSilently, with which a wrapper
    // builds a default resource.
    private bool _edited;

    /// <summary>
    /// The one state in which <see cref="Serialize"/> returns the stored bytes although a writer exists: the
    /// resource has no chunk and nothing was edited. Its data parsed, or it was made with no data
    /// (<see cref="InitializeDefaults"/>); the stored bytes of such a new resource are empty, so it writes nothing
    /// until an edit. The first edit (<see cref="MarkEdited"/>) ends the state, and <see cref="Serialize"/> runs the
    /// writer from then on. Only the writer check runs the writer in this state.
    /// </summary>
    private bool KeepsStoredBytesUntilAnEdit => IsValid && _chunks.Count == 0 && !_edited;

    /// <summary>
    /// The RCOL version.
    /// Source: GenericRCOLResource.cs line 42
    /// </summary>
    /// <remarks>
    /// For a GEOM (type 0x015A1849) or a BOND (type 0x0355E0A6) the writer refuses (<see cref="InvalidOperationException"/>,
    /// when <see cref="TypedResource.Data"/> is read) a version other than 3, unless the resource was loaded with
    /// exactly that version. All 192,010 GEOM and 2,036 BOND resources of the game have 3, and TS4 MorphMaker makes 3
    /// (legacy_references/TS4MorphMaker/src/GEOM.cs line 1079, BOND.cs line 30), so every other version is kept only
    /// (DECISIONS.md D-0026). The setter takes any value, so that the order of assignments does not matter (D-0025).
    /// Every other RCOL type writes any version, as s4pi does.
    /// </remarks>
    public uint Version
    {
        get => _version;
        set
        {
            if (_version == value) return;
            EnsureEditable();
            _version = value;
            MarkEdited();
        }
    }

    /// <summary>
    /// The number of "public" chunks in the resource.
    /// Public chunks are accessible externally, private chunks are internal.
    /// Source: GenericRCOLResource.cs lines 45-46
    /// </summary>
    public int PublicChunksCount
    {
        get => _publicChunksCount;
        set
        {
            if (_publicChunksCount == value) return;
            EnsureEditable();
            _publicChunksCount = value;
            MarkEdited();
        }
    }

    /// <summary>
    /// Unknown/unused field, preserved for round-trip. With <see cref="HeaderLayout"/>
    /// <see cref="RcolHeaderLayout.ContextData"/> (a BOND only) it is the external key count of TS4 MorphMaker: the
    /// number of keys at the start of <see cref="ExternalResources"/> that are external keys. The keys after them are
    /// the delay-load keys. <see cref="InsertExternalResource"/> and <see cref="RemoveExternalResourceAt"/> keep it
    /// right in that layout.
    /// Source: GenericRCOLResource.cs lines 48-50; legacy_references/TS4MorphMaker/src/BOND.cs lines 70 and 75-76
    /// </summary>
    public uint Unused
    {
        get => _unused;
        set
        {
            if (_unused == value) return;
            EnsureEditable();
            _unused = value;
            MarkEdited();
        }
    }

    /// <summary>
    /// External resources referenced by this RCOL. With <see cref="HeaderLayout"/>
    /// <see cref="RcolHeaderLayout.ContextData"/> (a BOND only) the list holds the external keys of TS4 MorphMaker
    /// (the first <see cref="Unused"/> keys), then its delay-load keys.
    /// </summary>
    public IReadOnlyList<RcolTgiBlock> ExternalResources => _externalResources;

    /// <summary>
    /// The layout of the header: <see cref="RcolHeaderLayout.Rcol"/> (s4pi) or <see cref="RcolHeaderLayout.ContextData"/>
    /// (TS4 MorphMaker, a BOND resource only).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Planned difference from legacy: s4pi reads every RCOL with its own header (GenericRCOLResource.cs lines 75-85).
    /// TS4 MorphMaker reads the header of a BOND as a ContexData header (legacy_references/TS4MorphMaker/src/BOND.cs
    /// lines 66-80): version, public, external, delay-load and object counts, then the three key lists and the
    /// object entries. All 2,036 BOND resources of the game and all sample mods hold the counts 3, 1, 0, 0, 1, which
    /// both layouts read with the same bytes. MorphMaker is the first reference for the formats that it reads
    /// (DECISIONS.md D-0024), so the reader of a BOND takes <see cref="RcolHeaderLayout.ContextData"/> when that layout
    /// reads the data to the end, and takes <see cref="RcolHeaderLayout.Rcol"/> only for a BOND that it does not read,
    /// so that a BOND that s4pi or TS4Tools 0.7.0 wrote still opens. The value keeps the layout that was read, so the
    /// writer writes it again. In a test in the game (version 1.130.87.1220, 2026-12-29) the game read a BOND with one
    /// external key in the ContexData layout.
    /// </para>
    /// <para>
    /// <see cref="RcolHeaderLayout.Rcol"/> is kept only for a BOND (DECISIONS.md D-0026): the game and TS4 MorphMaker
    /// have only the ContexData layout. The writer refuses (<see cref="InvalidOperationException"/>) a BOND with
    /// <see cref="RcolHeaderLayout.Rcol"/> unless the resource was loaded with that layout. A new BOND has
    /// <see cref="RcolHeaderLayout.ContextData"/>. A BOND loaded with <see cref="RcolHeaderLayout.Rcol"/> keeps it, can
    /// change to <see cref="RcolHeaderLayout.ContextData"/>, and can change back.
    /// </para>
    /// <para>
    /// The ContexData reading keeps the checks of the s4pi reading. It also needs one public key and one object:
    /// MorphMaker writes one object (BOND.cs line 105) and reads one body after the object entries (lines 81-87), and
    /// this class gives each chunk one key, so the one public key is the key of the one chunk. The chunk is always read
    /// as a <see cref="BondBlock"/>, whatever the type of the public key, as MorphMaker reads it. As the s4pi reading of
    /// one chunk, it ignores the stored position and length of the object (MorphMaker ignores them too), and the writer
    /// writes the real values.
    /// </para>
    /// <para>
    /// The writer refuses (<see cref="InvalidOperationException"/>, when <see cref="TypedResource.Data"/> is read)
    /// <see cref="RcolHeaderLayout.ContextData"/> for a type other than BOND, for another number of chunks than one,
    /// for a <see cref="PublicChunksCount"/> other than 1, for an <see cref="Unused"/> above the number of
    /// <see cref="ExternalResources"/>, and for a chunk that is not a <see cref="BondBlock"/>. For a BOND with
    /// <see cref="RcolHeaderLayout.Rcol"/> it refuses data that the ContexData layout also reads with other values
    /// (an <see cref="Unused"/> other than 0, or a chunk that is not a <see cref="BondBlock"/>), because the reader
    /// takes that layout first. Such data never comes from the reader of an unedited BOND, except a contrived file
    /// whose BOND body in the s4pi reading has bytes after its last adjustment that the writer drops (as s4pi and
    /// TS4Tools 0.7.0 do), and that the ContexData layout reads once they are gone.
    /// </para>
    /// </remarks>
    public RcolHeaderLayout HeaderLayout
    {
        get => _headerLayout;
        set
        {
            if (_headerLayout == value) return;
            EnsureEditable();
            _headerLayout = value;
            MarkEdited();
        }
    }

    /// <summary>
    /// The chunks in this RCOL resource.
    /// </summary>
    public IReadOnlyList<RcolChunkEntry> Chunks => _chunks;

    /// <summary>
    /// Number of chunks in this resource.
    /// </summary>
    public int ChunkCount => _chunks.Count;

    /// <summary>
    /// Number of external resource references.
    /// </summary>
    public int ExternalResourceCount => _externalResources.Count;

    /// <summary>
    /// Whether this resource was parsed successfully.
    /// </summary>
    public bool IsValid { get; private set; }

    /// <summary>
    /// Creates a new RCOL resource by parsing data.
    /// </summary>
    public RcolResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: GenericRCOLResource.cs lines 71-98 (Parse method)
    /// </remarks>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        _rawData = data.ToArray();
        _externalResources.Clear();
        _chunks.Clear();
        IsValid = false;
        _headerLayout = RcolHeaderLayout.Rcol;
        _loadedVersion = null;
        _loadedHeaderLayout = null;
        _loadedFaceIndexSize = null;
        _loadedBondVersions = null;
        _loadedGeomChunkOfOtherKind = false;

        if (data.Length < MinHeaderSize)
        {
            // Too short, keep as raw data only
            return;
        }

        if (!IsBond)
        {
            ParseRcolLayout(data);
            RememberLoadedForm();
            return;
        }

        // A BOND: the ContexData layout of TS4 MorphMaker first, the RCOL layout of s4pi only for data that the
        // ContexData layout does not read (see HeaderLayout).
        string? contextDataFailure = TryReadContextDataLayout(data, out var reading);
        if (contextDataFailure is null)
        {
            _version = reading.Version;
            _publicChunksCount = 1;
            _unused = reading.ExternalKeyCount;
            _externalResources.AddRange(reading.Keys);
            _chunks.Add(new RcolChunkEntry(reading.ChunkKey, reading.Block, reading.BodyPosition, reading.BodyLength));
            _headerLayout = RcolHeaderLayout.ContextData;
            IsValid = true;
            RememberLoadedForm();
            return;
        }

        try
        {
            ParseRcolLayout(data);
            RememberLoadedForm();
        }
        catch (ResourceFormatException rcolError)
        {
            throw new ResourceFormatException(
                $"BOND data fits neither header layout. The ContexData layout of TS4 MorphMaker fails with \"{contextDataFailure}\". " +
                $"The RCOL layout of s4pi fails with \"{rcolError.Message}\".",
                rcolError);
        }
    }

    private bool IsBond => Key.ResourceType == BondBlock.TypeId;

    private bool IsGeom => Key.ResourceType == RcolConstants.Geom;

    // GeomResourceFactory calls this again after it read the chunk of a GEOM as a GeomBlock, so that the marks are
    // those of the resource that it returns.
    internal void RememberLoadedForm()
    {
        _loadedVersion = _version;
        _loadedHeaderLayout = _headerLayout;
        if (IsGeom && _chunks is [{ Block: GeomBlock geom }])
            _loadedFaceIndexSize = geom.FaceIndexSize;
        _loadedGeomChunkOfOtherKind = IsGeom && _chunks is [{ Block: not GeomBlock }];
        if (IsBond)
        {
            foreach (var chunk in _chunks)
            {
                if (chunk.Block is BondBlock bond)
                    (_loadedBondVersions ??= []).Add(bond.Version);
            }
        }
    }

    // What the ContexData reading of a BOND found. Keys holds the external keys, then the delay-load keys.
    private readonly record struct ContextDataReading(
        uint Version, uint ExternalKeyCount, RcolTgiBlock ChunkKey, List<RcolTgiBlock> Keys, BondBlock Block,
        uint BodyPosition, int BodyLength);

    /// <summary>
    /// Whether the ContexData reading of a BOND reads the data to the end, and the number of its external and
    /// delay-load keys. For <see cref="LegacyNormalization"/>, which needs the place of the object entry.
    /// </summary>
    internal static bool TryReadContextDataKeyCount(ReadOnlySpan<byte> data, out int keyCount)
    {
        keyCount = 0;
        if (data.Length < MinHeaderSize || TryReadContextDataLayout(data, out var reading) is not null)
            return false;
        keyCount = reading.Keys.Count;
        return true;
    }

    /// <summary>
    /// Reads a BOND in the ContexData layout of TS4 MorphMaker. Returns null when the layout reads the data to the end,
    /// else the reason why it does not. It changes no field, so a failed reading leaves nothing behind.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/TS4MorphMaker/src/BOND.cs lines 66-88. MorphMaker reads with a BinaryReader and has no
    /// check of a count against the data. This reading checks each count as the s4pi reading does, and needs the body to
    /// end at the end of the data (see <see cref="HeaderLayout"/>).
    /// </remarks>
    private static string? TryReadContextDataLayout(ReadOnlySpan<byte> data, out ContextDataReading reading)
    {
        reading = default;

        // Source: BOND.cs lines 68-72
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        uint publicCount = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        uint externalCount = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        uint delayLoadCount = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        uint objectCount = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);

        if (publicCount != 1 || objectCount != 1)
            return $"it holds {publicCount} public keys and {objectCount} objects, and it reads only 1 of each";
        if (externalCount > MaxExternalCount || delayLoadCount > MaxExternalCount - externalCount)
            return $"Invalid key counts: {externalCount} external and {delayLoadCount} delay-load keys";

        // Source: BOND.cs lines 73-80: the public, external and delay-load keys (ITG order), then the object entry
        int keyCount = (int)(externalCount + delayLoadCount);
        long bodyStart = MinHeaderSize + ((1L + keyCount) * RcolTgiBlock.Size) + 8;
        if (bodyStart > data.Length)
            return $"data too short: need {bodyStart} bytes, got {data.Length}";

        int pos = MinHeaderSize;
        var chunkKey = RcolTgiBlock.Read(data[pos..]);
        pos += RcolTgiBlock.Size;
        var keys = new List<RcolTgiBlock>(keyCount);
        for (int i = 0; i < keyCount; i++)
        {
            keys.Add(RcolTgiBlock.Read(data[pos..]));
            pos += RcolTgiBlock.Size;
        }

        // The object entry (position, length) is not used: MorphMaker reads the body right after it (lines 81-87), and
        // the s4pi reading of one chunk takes the rest of the data (GenericRCOLResource.cs lines 86-89).
        pos += 8;

        // Source: BOND.cs lines 81-87: the body, always a BOND
        var body = data[pos..];
        BondBlock block;
        try
        {
            block = new BondBlock(body);
        }
        catch (InvalidDataException ex)
        {
            return ex.Message;
        }

        long bodyEnd = (long)pos + 8 + ((long)block.Adjustments.Count * SlotAdjustment.Size);
        if (bodyEnd != data.Length)
            return $"the BOND body ends at offset 0x{bodyEnd:X}, before the end of the data at 0x{data.Length:X}";

        reading = new ContextDataReading(version, externalCount, chunkKey, keys, block, (uint)pos, body.Length);
        return null;
    }

    // The RCOL layout of s4pi, the only layout of every type but BOND.
    private void ParseRcolLayout(ReadOnlySpan<byte> data)
    {
        try
        {
            int pos = 0;

            // Read header
            // Source: GenericRCOLResource.cs lines 75-79
            _version = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            pos += 4;

            _publicChunksCount = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
            pos += 4;

            _unused = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            pos += 4;

            int resourceCount = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
            pos += 4;

            int chunkCount = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
            pos += 4;

            // Validate counts
            if (chunkCount < 0 || chunkCount > MaxChunkCount)
                throw new ResourceFormatException($"Invalid RCOL chunk count: {chunkCount}");

            if (resourceCount < 0 || resourceCount > MaxExternalCount)
                throw new ResourceFormatException($"Invalid RCOL resource count: {resourceCount}");

            // Calculate minimum required size
            int minRequired = MinHeaderSize +
                (chunkCount * RcolTgiBlock.Size) +
                (resourceCount * RcolTgiBlock.Size) +
                (chunkCount * 8); // Index entries

            if (data.Length < minRequired)
                throw new ResourceFormatException($"RCOL data too short: need {minRequired} bytes, got {data.Length}");

            // Read chunk TGI blocks
            // Source: GenericRCOLResource.cs lines 80-81
            var chunkTgis = new RcolTgiBlock[chunkCount];
            for (int i = 0; i < chunkCount; i++)
            {
                chunkTgis[i] = RcolTgiBlock.Read(data[pos..]);
                pos += RcolTgiBlock.Size;
            }

            // Read external resource TGI blocks
            // Source: GenericRCOLResource.cs line 82
            for (int i = 0; i < resourceCount; i++)
            {
                _externalResources.Add(RcolTgiBlock.Read(data[pos..]));
                pos += RcolTgiBlock.Size;
            }

            // Read chunk index
            // Source: GenericRCOLResource.cs lines 84-85
            var index = new (uint Position, int Length)[chunkCount];
            for (int i = 0; i < chunkCount; i++)
            {
                index[i].Position = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
                index[i].Length = BinaryPrimitives.ReadInt32LittleEndian(data[(pos + 4)..]);
                pos += 8;
            }

            // Single chunk: legacy ignores the stored index entry and always takes everything after the
            // index as the chunk (GenericRCOLResource.cs lines 86-89: Position = 0x2c + countResources * 16,
            // Length = s.Length - Position). Real mod files exist whose stored length is short of the data.
            if (chunkCount == 1)
            {
                index[0].Position = (uint)pos; // == 0x2C + resourceCount * 16
                index[0].Length = data.Length - pos;
            }

            // Legacy infers the type of a single chunk with a zero type from the tag in its data
            // (GenericRCOLResource.cs lines 90-94), whatever the index said about its position.
            // The inferred type is used in memory only: Serialize writes the stored 0 back while the
            // resource still has exactly one chunk.
            bool storedTypeWasZero = false;
            if (chunkCount == 1 && chunkTgis[0].ResourceType == 0
                && index[0].Length >= 4 && index[0].Position <= (uint)(data.Length - 4))
            {
                string tag = RcolBlock.ExtractTag(data[(int)index[0].Position..]);
                uint inferredType = GetTypeFromTag(tag);
                if (inferredType != 0)
                {
                    chunkTgis[0] = new RcolTgiBlock(
                        chunkTgis[0].Instance,
                        inferredType,
                        chunkTgis[0].ResourceGroup);
                    storedTypeWasZero = true;
                }
            }

            // Parse each chunk
            // Source: GenericRCOLResource.cs lines 97, 301-311
            for (int i = 0; i < chunkCount; i++)
            {
                int chunkPos = (int)index[i].Position;
                int chunkLen = index[i].Length;

                // Validate chunk bounds
                if (chunkPos < 0 || chunkPos > data.Length)
                    throw new ResourceFormatException($"Invalid chunk position: {chunkPos}");

                if (chunkLen < 0 || chunkPos + chunkLen > data.Length)
                    throw new ResourceFormatException($"Invalid chunk length: {chunkLen} at position {chunkPos}");

                var chunkData = data.Slice(chunkPos, chunkLen);
                var block = CreateBlock(chunkTgis[i].ResourceType, chunkData);

                _chunks.Add(new RcolChunkEntry(
                    chunkTgis[i],
                    block,
                    index[i].Position,
                    index[i].Length)
                {
                    StoredTypeWasZero = storedTypeWasZero, // only ever set for a single chunk
                });
            }

            IsValid = true;
        }
        catch (Exception ex) when (ex is not ResourceFormatException)
        {
            // Keep raw data, parsing failed
            throw new ResourceFormatException($"Failed to parse RCOL resource: {ex.Message}", ex);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: GenericRCOLResource.cs lines 104-140 (UnParse method)
    /// </remarks>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Raw data is returned when nothing was parsed, or when a parsed resource with no chunks has not been
        // edited (keeps the original bytes of an empty RCOL intact).
        if (!IsValid || KeepsStoredBytesUntilAnEdit)
            return _rawData;

        return WriteParsedState();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Runs the writer in the state <see cref="KeepsStoredBytesUntilAnEdit"/>. Data that did not parse has no
    /// writer, and <see cref="EnsureEditable"/> refuses each edit of it: the setters of the header and the list
    /// commands. In each other state <see cref="Serialize"/> runs the writer itself.
    /// </remarks>
    bool IWriterCheck.TryWriteFromState(out ReadOnlyMemory<byte> data)
    {
        if (!KeepsStoredBytesUntilAnEdit)
        {
            data = default;
            return false;
        }

        data = WriteParsedState();
        return true;
    }

    private ReadOnlyMemory<byte> WriteParsedState()
    {
        bool contextData = _headerLayout == RcolHeaderLayout.ContextData;
        if (contextData)
            CheckContextDataLayout();
        else if (_headerLayout != RcolHeaderLayout.Rcol)
            throw new InvalidOperationException(
                $"RCOL HeaderLayout {(int)_headerLayout} is not a member of RcolHeaderLayout. Set HeaderLayout to {WritableLayouts()}.");
        if (IsGeom || IsBond)
            CheckMorphMakerForm();

        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Write header
        // Source: GenericRCOLResource.cs lines 111-117. The ContexData layout (BOND.cs lines 98-105) stores the same
        // fields, except that its fourth count holds only the delay-load keys: the external keys (the first Unused
        // entries of the list) have the third count.
        writer.Write(Version);
        writer.Write(PublicChunksCount);
        writer.Write(Unused);
        writer.Write(contextData ? _externalResources.Count - (int)Unused : _externalResources.Count);
        writer.Write(_chunks.Count);

        // Write chunk TGI blocks
        // Source: GenericRCOLResource.cs line 118
        // Deliberate difference from legacy: a chunk whose type was stored as 0 and inferred from its tag
        // (lines 90-94) is written with 0 again. Legacy writes the inferred type, which changes bytes
        // 0x1C-0x1F of every standalone GEOM in the game. The stored 0 is written whenever the resource has
        // exactly one chunk at this point, because the type is only re-inferred on load in that case
        // (line 86); with any other chunk count the inferred type is written, as legacy does.
        bool keepStoredZero = _chunks.Count == 1;
        var tgiBuffer = new byte[RcolTgiBlock.Size];
        foreach (var chunk in _chunks)
        {
            var tgi = keepStoredZero && chunk.StoredTypeWasZero
                ? new RcolTgiBlock(chunk.TgiBlock.Instance, 0, chunk.TgiBlock.ResourceGroup)
                : chunk.TgiBlock;
            tgi.Write(tgiBuffer);
            writer.Write(tgiBuffer);
        }

        // Write external resource TGI blocks
        // Source: GenericRCOLResource.cs line 119
        foreach (var external in _externalResources)
        {
            external.Write(tgiBuffer);
            writer.Write(tgiBuffer);
        }

        // Reserve space for index (patched later)
        // Source: GenericRCOLResource.cs lines 121-123
        long indexPos = ms.Position;
        for (int i = 0; i < _chunks.Count; i++)
        {
            writer.Write(0u);  // Position placeholder
            writer.Write(0);   // Length placeholder
        }

        // Write chunk data with 4-byte alignment
        // Source: GenericRCOLResource.cs lines 125-134
        var chunkIndex = new (uint Position, int Length)[_chunks.Count];
        for (int i = 0; i < _chunks.Count; i++)
        {
            // 4-byte alignment
            // Source: GenericRCOLResource.cs line 129
            while (ms.Position % 4 != 0)
                writer.Write((byte)0);

            chunkIndex[i].Position = (uint)ms.Position;
            var data = _chunks[i].Block.Serialize();
            writer.Write(data.Span);
            chunkIndex[i].Length = data.Length;

            // Keep the entries' recorded location in step with the written layout
            _chunks[i].Position = chunkIndex[i].Position;
            _chunks[i].Length = chunkIndex[i].Length;
        }

        // Patch index with actual positions
        // Source: GenericRCOLResource.cs lines 136-137
        ms.Position = indexPos;
        foreach (var entry in chunkIndex)
        {
            writer.Write(entry.Position);
            writer.Write(entry.Length);
        }

        byte[] result = ms.ToArray();

        // The reader of a BOND takes the ContexData layout first (see HeaderLayout). RCOL layout data that the
        // ContexData layout reads with other values would read back with those values, so the writer refuses it. With
        // Unused 0 and a BondBlock both layouts give the same values from such data.
        if (IsBond && !contextData && !(Unused == 0 && _chunks is [{ Block: BondBlock }])
            && TryReadContextDataLayout(result, out _) is null)
            throw new InvalidOperationException(
                $"BOND with HeaderLayout Rcol gives data that the ContexData layout of TS4 MorphMaker also reads, and the reader takes that layout first, so the resource would read back with other values. Set HeaderLayout to RcolHeaderLayout.ContextData, or change Unused or the chunks.");

        return result;
    }

    // Refuses a form of a GEOM or a BOND that neither the game nor TS4 MorphMaker writes for a new resource, unless the
    // resource was loaded with it, and a GEOM that its reader refuses.
    // Planned difference from legacy: s4pi (GenericRCOLResource.cs lines 104-140) writes any version, layout and chunk
    // count. TS4 MorphMaker writes version 3 for a new GEOM and a new BOND (GEOM.cs line 1079, BOND.cs line 30), one
    // chunk for a GEOM (GEOM.cs line 1083), and the ContexData header for a BOND (BOND.cs lines 96-105); it writes
    // another version only when it copies a loaded GEOM (GEOM.cs line 780) or BOND (BOND.cs line 68). This writer refuses
    // what MorphMaker cannot write, unless the resource was loaded with it (DECISIONS.md D-0026), and a GEOM with
    // another number of chunks than one, with a chunk that is not a GeomBlock (unless the resource was loaded so), or
    // with a chunk key of the type of another registered block under which the reader does not open the chunk:
    // GeomResourceFactory refuses the first and reads the chunk by its key type and then as a GeomBlock (D-0025).
    // The same holds for the face index size of the GeomBlock (MorphMaker sets 2 for a new GEOM, GEOM.cs line 1122,
    // and copies the size of a loaded mesh, lines 879 and 958) and the body version of a BondBlock (1 for a new BOND,
    // BOND.cs line 35, and copied from a loaded file, lines 81 and 112). The check sits here and not in the block,
    // because a block does not know its resource: a mark on the block would follow it into another resource.
    private void CheckMorphMakerForm()
    {
        string type = IsGeom ? "GEOM" : "BOND";
        if (_version != MorphMakerVersion && _version != _loadedVersion)
            throw new InvalidOperationException(
                $"{type}: Version is {_version}. All {type} resources of the game have RCOL version 3, and TS4 MorphMaker makes version 3. " +
                $"Version {_version} is written only for a {type} that was loaded with it. Set Version to 3.");
        if (IsGeom && _chunks.Count != 1)
            throw new InvalidOperationException(
                $"GEOM holds exactly one chunk, and this resource has {_chunks.Count}. The game and TS4 MorphMaker have one chunk in every GEOM, and the reader refuses another number. Add or remove chunks so that one remains.");
        // GeomResourceFactory reads the chunk of a GEOM as a GeomBlock (GeomResource.cs lines 36-45). A resource that
        // this class alone loaded with a chunk of another kind keeps it, so that it gives back its bytes.
        if (IsGeom && _chunks[0].Block is not GeomBlock && !_loadedGeomChunkOfOtherKind)
            throw new InvalidOperationException(
                $"GEOM holds one GeomBlock, and its chunk is a {_chunks[0].Block.GetType().Name}. The reader of a GEOM reads the chunk as a GeomBlock. Replace the chunk with a GeomBlock.");
        // The reader makes the block of a chunk by the type of its key first (RcolBlockRegistry.CreateBlock), and
        // then reads that block again as a GeomBlock. A GeomBlock under the type of another registered block opens
        // only when that block reads the data and gives back bytes that read as a GeomBlock (GeomReaderOpens). A
        // resource that was loaded with such data passes the same test, so no mark is necessary.
        if (IsGeom && _chunks[0].Block is GeomBlock keyed && _chunks[0].TgiBlock.ResourceType is var keyType
            && !GeomReaderOpens(keyType, keyed))
            throw new InvalidOperationException(
                $"GEOM: the key of its chunk has the type 0x{keyType:X8}, which is the type of another block. The reader reads a chunk by the type of its key, so the resource would not open as a GEOM. Replace the chunk with the same block under a key of the type 0x{RcolConstants.Geom:X8}.");
        if (IsBond && _headerLayout == RcolHeaderLayout.Rcol && _loadedHeaderLayout != RcolHeaderLayout.Rcol)
            throw new InvalidOperationException(
                "BOND: HeaderLayout is Rcol. All BOND resources of the game have the ContextData layout, and TS4 MorphMaker makes that layout. " +
                "The Rcol layout of s4pi is written only for a BOND that was loaded with it. Set HeaderLayout to RcolHeaderLayout.ContextData.");
        if (IsGeom && _chunks[0].Block is GeomBlock geom && geom.FaceIndexSize != GeomFaceIndexSize.Allowed
            && geom.FaceIndexSize != _loadedFaceIndexSize)
            throw new InvalidOperationException(GeomFaceIndexSize.KeptOnlyMessage(geom.FaceIndexSize, block: false));
        if (IsBond)
        {
            foreach (var chunk in _chunks)
            {
                if (chunk.Block is BondBlock bond && bond.Version != BondBlock.NewVersion
                    && _loadedBondVersions?.Contains(bond.Version) != true)
                    throw new InvalidOperationException(BondBlock.KeptOnlyVersionMessage(bond.Version));
            }
        }
    }

    // True when GeomResourceFactory reads the bytes of this block, stored under a chunk key of this type, as a
    // GeomBlock. It does what the reader does (RcolBlockRegistry.CreateBlock by the type of the key, then
    // GeomResourceFactory.ReadAsGeomBlock: a block of another kind is written again and read as a GeomBlock). A type that no
    // block has is read by the tag of the data, which is GEOM.
    private static bool GeomReaderOpens(uint keyType, GeomBlock geom)
    {
        if (keyType == RcolConstants.Geom || !RcolBlockRegistry.IsRegistered(keyType))
            return true;

        var bytes = geom.Serialize();
        try
        {
            _ = GeomResourceFactory.ReadAsGeomBlock(RcolBlockRegistry.CreateBlock(keyType, bytes.Span));
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    // The layouts that the writer takes for this resource, for the advice of a message. A BOND takes the Rcol layout
    // only when it was loaded with it (D-0026), and only a BOND takes the ContextData layout.
    private bool BondTakesRcolLayout => _loadedHeaderLayout == RcolHeaderLayout.Rcol;

    private string WritableLayouts() => !IsBond
        ? "RcolHeaderLayout.Rcol"
        : BondTakesRcolLayout
            ? "RcolHeaderLayout.Rcol or RcolHeaderLayout.ContextData"
            : "RcolHeaderLayout.ContextData";

    // The tail of a ContextData message of a BOND that offers the Rcol layout, or nothing when the BOND was not loaded
    // with that layout.
    private string RcolWay => BondTakesRcolLayout ? ", or set HeaderLayout to RcolHeaderLayout.Rcol" : "";

    // The RCOL version of every game GEOM and BOND, and of a new one in TS4 MorphMaker.
    private const uint MorphMakerVersion = 3;

    // Refuses every state that the ContexData layout cannot write or that would read back with other values.
    private void CheckContextDataLayout()
    {
        if (!IsBond)
            throw new InvalidOperationException(
                $"RCOL HeaderLayout ContextData is only for a BOND resource (type 0x{BondBlock.TypeId:X8}), and this resource has type 0x{Key.ResourceType:X8}. Set HeaderLayout to RcolHeaderLayout.Rcol.");
        if (_chunks.Count != 1)
            throw new InvalidOperationException(
                $"BOND with HeaderLayout ContextData holds exactly one chunk, and this resource has {_chunks.Count}. Add or remove chunks so that one remains{RcolWay}.");
        if (PublicChunksCount != 1)
            throw new InvalidOperationException(
                $"BOND with HeaderLayout ContextData stores one public key (the key of its chunk), and PublicChunksCount is {PublicChunksCount}. Set PublicChunksCount to 1{RcolWay}.");
        if (Unused > (uint)_externalResources.Count)
            throw new InvalidOperationException(
                $"BOND with HeaderLayout ContextData: Unused is the number of external keys at the start of ExternalResources, and it is {Unused} with {_externalResources.Count} keys in the list. Set Unused to {_externalResources.Count} or less.");
        if (_chunks[0].Block is not BondBlock)
            throw new InvalidOperationException(
                $"BOND with HeaderLayout ContextData reads its chunk as a BondBlock, and the chunk is a {_chunks[0].Block.GetType().Name}. Replace the chunk with a BondBlock{RcolWay}.");
    }

    #region Mutation API

    /// <summary>
    /// Marks the resource as modified. Call after changing a chunk block in place
    /// (legacy blocks raise OnRCOLChanged for the same purpose).
    /// </summary>
    public void MarkChanged() => OnChanged();

    /// <summary>
    /// Appends a chunk. The chunk is written after the existing ones; offsets and lengths are recomputed
    /// on serialization. Chunk references inside other blocks are not rewritten (legacy does not either).
    /// Source: GenericRCOLResource.cs ChunkEntryList.Add (lines 245-248), Resources/ChunkEntries (lines 676-704)
    /// </summary>
    /// <remarks>
    /// The list commands take any number of chunks, so that a GEOM can pass through another count between two edits.
    /// The writer refuses (<see cref="InvalidOperationException"/>, when <see cref="TypedResource.Data"/> is read) a
    /// GEOM (type 0x015A1849) with another number of chunks than one, with a chunk that is not a
    /// <see cref="GeomBlock"/> unless the resource was loaded with such a chunk, or with a chunk key of the type of
    /// another registered block when the reader does not open the chunk under that type, because the reader of a GEOM
    /// does not open such a resource (DECISIONS.md D-0025). It also refuses a BOND in the ContexData layout with another number of chunks than one (see
    /// <see cref="HeaderLayout"/>).
    /// </remarks>
    /// <returns>The index of the new chunk.</returns>
    public int AddChunk(RcolTgiBlock tgi, RcolBlock block)
    {
        InsertChunk(_chunks.Count, tgi, block);
        return _chunks.Count - 1;
    }

    /// <summary>
    /// Inserts a chunk at the given index.
    /// </summary>
    public void InsertChunk(int index, RcolTgiBlock tgi, RcolBlock block)
    {
        EnsureEditable();
        ArgumentNullException.ThrowIfNull(block);
        if (index < 0 || index > _chunks.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (_chunks.Count >= MaxChunkCount)
            throw new InvalidOperationException($"An RCOL resource can hold at most {MaxChunkCount} chunks");

        _chunks.Insert(index, new RcolChunkEntry(tgi, block));
        MarkEdited();
    }

    /// <summary>
    /// Removes the chunk at the given index.
    /// </summary>
    public void RemoveChunkAt(int index)
    {
        EnsureEditable();
        if (index < 0 || index >= _chunks.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        _chunks.RemoveAt(index);
        MarkEdited();
    }

    /// <summary>
    /// Removes the given chunk entry.
    /// </summary>
    /// <returns>True if the entry was part of this resource.</returns>
    public bool RemoveChunk(RcolChunkEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        int index = _chunks.IndexOf(entry);
        if (index < 0)
            return false;
        RemoveChunkAt(index);
        return true;
    }

    /// <summary>
    /// Replaces the chunk at the given index with a new TGI and block.
    /// Source: GenericRCOLResource.cs ChunkEntry.TGIBlock/RCOLBlock setters (lines 214-215)
    /// </summary>
    /// <remarks>
    /// The given TGI is written exactly as passed. For a chunk whose type was stored as 0 and inferred from
    /// its tag, passing back the reported <see cref="RcolChunkEntry.TgiBlock"/> therefore writes the inferred
    /// type; to keep the stored 0, edit the block in place and call <see cref="MarkChanged"/> instead.
    /// For a GEOM the writer refuses a block that is not a <see cref="GeomBlock"/>, unless the resource was loaded
    /// with such a chunk, and a key of the type of another registered block when the reader does not open the chunk
    /// under that type (see <see cref="AddChunk"/>).
    /// </remarks>
    public void ReplaceChunk(int index, RcolTgiBlock tgi, RcolBlock block)
    {
        EnsureEditable();
        ArgumentNullException.ThrowIfNull(block);
        if (index < 0 || index >= _chunks.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        _chunks[index] = new RcolChunkEntry(tgi, block);
        MarkEdited();
    }

    /// <summary>
    /// Appends an external resource reference.
    /// Source: GenericRCOLResource.cs Resources property (lines 664-680)
    /// </summary>
    /// <remarks>
    /// With <see cref="HeaderLayout"/> <see cref="RcolHeaderLayout.ContextData"/> (a BOND) the appended key is a
    /// delay-load key of TS4 MorphMaker, not an external key, because it comes after the first <see cref="Unused"/>
    /// keys. For an external key, see <see cref="InsertExternalResource"/>.
    /// </remarks>
    /// <returns>The index of the new reference.</returns>
    public int AddExternalResource(RcolTgiBlock tgi)
    {
        InsertExternalResource(_externalResources.Count, tgi);
        return _externalResources.Count - 1;
    }

    /// <summary>
    /// Inserts an external resource reference at the given index. Delayed chunk references that point at
    /// later entries are not rewritten.
    /// </summary>
    /// <remarks>
    /// With <see cref="HeaderLayout"/> <see cref="RcolHeaderLayout.ContextData"/> the first <see cref="Unused"/> keys
    /// are the external keys and the others the delay-load keys. A key inserted before the last external key is an
    /// external key, and <see cref="Unused"/> grows by one. A key inserted at or after index <see cref="Unused"/>
    /// (so also a key from <see cref="AddExternalResource"/>) is a delay-load key. To add an external key after the
    /// last one, insert it at index <see cref="Unused"/> and then add one to <see cref="Unused"/>.
    /// </remarks>
    public void InsertExternalResource(int index, RcolTgiBlock tgi)
    {
        EnsureEditable();
        if (index < 0 || index > _externalResources.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (_externalResources.Count >= MaxExternalCount)
            throw new InvalidOperationException($"An RCOL resource can reference at most {MaxExternalCount} external resources");

        _externalResources.Insert(index, tgi);
        if (_headerLayout == RcolHeaderLayout.ContextData && index < _unused)
            _unused++;
        MarkEdited();
    }

    /// <summary>
    /// Removes the external resource reference at the given index.
    /// </summary>
    /// <remarks>
    /// With <see cref="HeaderLayout"/> <see cref="RcolHeaderLayout.ContextData"/>, the removal of one of the first
    /// <see cref="Unused"/> keys (an external key) makes <see cref="Unused"/> one smaller, so that each other key
    /// stays what it was.
    /// </remarks>
    public void RemoveExternalResourceAt(int index)
    {
        EnsureEditable();
        if (index < 0 || index >= _externalResources.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        _externalResources.RemoveAt(index);
        if (_headerLayout == RcolHeaderLayout.ContextData && index < _unused)
            _unused--;
        MarkEdited();
    }

    /// <summary>
    /// Replaces the external resource reference at the given index.
    /// </summary>
    public void ReplaceExternalResource(int index, RcolTgiBlock tgi)
    {
        EnsureEditable();
        if (index < 0 || index >= _externalResources.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        _externalResources[index] = tgi;
        MarkEdited();
    }

    private void EnsureEditable()
    {
        if (!IsValid)
            throw new InvalidOperationException("The RCOL data could not be parsed and cannot be edited");
    }

    private void MarkEdited()
    {
        _edited = true;
        OnChanged();
    }

    /// <summary>
    /// Sets the block of a chunk without marking the resource dirty. Used by wrappers (GEOM) that
    /// post-process freshly parsed data, as legacy GeometryResource does in its constructor.
    /// </summary>
    internal void SetChunkSilently(int index, RcolTgiBlock tgi, RcolBlock block)
    {
        var old = _chunks[index];
        _chunks[index] = new RcolChunkEntry(tgi, block, old.Position, old.Length)
        {
            StoredTypeWasZero = old.StoredTypeWasZero, // a post-parse fix-up, not an edit of the TGI
        };
    }

    /// <summary>
    /// Adds a chunk without marking the resource dirty, for wrappers that build a default resource.
    /// </summary>
    /// <param name="tgi">The key of the chunk in memory.</param>
    /// <param name="block">The chunk.</param>
    /// <param name="storedTypeWasZero">
    /// Whether the chunk is written with type 0, as a loaded single chunk whose stored type was 0 and whose type was
    /// taken from its tag.
    /// </param>
    internal void AddChunkSilently(RcolTgiBlock tgi, RcolBlock block, bool storedTypeWasZero = false)
    {
        _chunks.Add(new RcolChunkEntry(tgi, block) { StoredTypeWasZero = storedTypeWasZero });
        _edited = true;
    }

    /// <summary>
    /// Sets the header fields without marking the resource dirty.
    /// </summary>
    internal void SetHeaderSilently(uint version, int publicChunks, uint unused)
    {
        _version = version;
        _publicChunksCount = publicChunks;
        _unused = unused;
    }

    #endregion

    /// <inheritdoc/>
    /// <remarks>
    /// A new BOND resource is complete, as TS4 MorphMaker makes it (legacy_references/TS4MorphMaker/src/BOND.cs lines
    /// 30-35 and 90-94): header layout <see cref="RcolHeaderLayout.ContextData"/>, version 3, one public key, no
    /// external or delay-load key, and one <see cref="BondBlock"/> of body version 1 with no adjustment.
    /// Planned difference from legacy: s4pi gives a new BOND, as every new RCOL, no chunk. MorphMaker makes the public
    /// key 0:0:0 (BOND.cs line 92) and sets it to the BOND key of the resource when it saves
    /// (legacy_references/TS4MorphMaker/src/MakeBoneDelta.cs line 290). This class uses the resource's own key at
    /// once, because all 2,036 BOND resources of the game hold that key.
    /// </remarks>
    protected override void InitializeDefaults()
    {
        _version = 3; // Common version
        _publicChunksCount = 0;
        _unused = 0;
        _externalResources.Clear();
        _chunks.Clear();
        _headerLayout = RcolHeaderLayout.Rcol;
        IsValid = true;

        if (IsBond)
        {
            _publicChunksCount = 1;
            _headerLayout = RcolHeaderLayout.ContextData;
            _chunks.Add(new RcolChunkEntry(new RcolTgiBlock(Key.Instance, Key.ResourceType, Key.ResourceGroup), new BondBlock()));
            _edited = true; // a new BOND writes its data, as AddChunkSilently does for a new GEOM
        }
    }

    /// <summary>
    /// Creates an RCOL block from raw data using the block registry.
    /// Source: GenericRCOLResourceHandler.RCOLDealer pattern from legacy s4pi.
    /// </summary>
    private static RcolBlock CreateBlock(uint resourceType, ReadOnlySpan<byte> data)
    {
        return RcolBlockRegistry.CreateBlock(resourceType, data);
    }

    /// <summary>
    /// Tries to get a resource type from a 4-character tag.
    /// Source: GenericRCOLResourceHandler.RCOLTypesForTag (GenericRCOLResource.cs lines 877-885): the legacy
    /// lookup runs over every registered block (including Jazz, BOND/slot adjust and VBSI).
    /// </summary>
    private static uint GetTypeFromTag(string tag)
    {
        uint? registered = RcolBlockRegistry.GetTypeForTag(tag);
        if (registered.HasValue)
            return registered.Value;

        // Types listed in RCOLResources.txt that have no dedicated block class.
        return tag switch
        {
            "TREE" => RcolConstants.Tree,
            "ANIM" => RcolConstants.Anim,
            _ => 0
        };
    }
}
