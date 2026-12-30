using MtnfModel = TS4Tools.Wrappers.MeshChunks.MtnfData;

namespace TS4Tools.Wrappers.MeshChunks;

/// <summary>
/// GEOM (Geometry) block - contains full vertex and face data for a mesh.
/// Supports versions 0x05, 0x0C, 0x0D, 0x0E and 0x0F.
/// Resource Type: 0x015A1849
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs
/// </summary>
/// <remarks>
/// Legacy (GEOM.cs lines 122-236) covers 0x05 and 0x0C only. Versions 0x0D-0x0F extend the 0x0C layout; the
/// deltas are derived from Sims 4 Studio field names plus byte analysis verified against the installed game
/// (game data of December 2026: every resource of each version parses to the TGI list exactly and re-serialises
/// identically: 6,919 at 0x0D, 58,832 at 0x0E, 111,658 at 0x0F; there are also 14,597 at 0x0C). TS4 MorphMaker
/// reads the same layouts (legacy_references/TS4MorphMaker/src/GEOM.cs lines 1343-1381), and s4pi has no
/// reference for 0x0D-0x0F, so MorphMaker is the only reference for these versions:
/// <list type="bullet">
/// <item>0x0D: a vertex stitch list (<see cref="VertexStitches"/>) after <see cref="UnknownThings"/>.</item>
/// <item>0x0E: the trailing field of each <see cref="UnknownThings2"/> entry widens from 1 to 4 bytes.</item>
/// <item>0x0F: a geometry state list (<see cref="GeometryStates"/>) after <see cref="BoneHashes"/>.</item>
/// </list>
/// </remarks>
public sealed class GeomBlock : RcolBlock
{
    /// <summary>Resource type identifier for GEOM.</summary>
    public const uint TypeId = 0x015A1849;

    /// <summary>GEOM version 5 (older format with float weights).</summary>
    public const uint Version5 = 0x00000005;

    /// <summary>GEOM version 12 (newer format with byte weights).</summary>
    public const uint Version12 = 0x0000000C;

    /// <summary>GEOM version 13 (adds the vertex stitch list).</summary>
    public const uint Version13 = 0x0000000D;

    /// <summary>GEOM version 14 (widens the trailing field of slot ray intersection entries).</summary>
    public const uint Version14 = 0x0000000E;

    /// <summary>GEOM version 15 (adds the geometry state list).</summary>
    public const uint Version15 = 0x0000000F;

    /// <summary>Highest GEOM version this block reads and writes.</summary>
    public const uint MaxSupportedVersion = Version15;

    /// <inheritdoc/>
    public override string Tag => "GEOM";

    /// <inheritdoc/>
    public override uint ResourceType => TypeId;

    /// <inheritdoc/>
    public override bool IsKnownType => true;

    /// <summary>Format version (0x00000005 or 0x0000000C-0x0000000F).</summary>
    public uint Version { get; private set; } = Version12;

    /// <summary>Shader type. 0 means no shader/MTNF data.</summary>
    public uint Shader { get; private set; }

    /// <summary>Raw MTNF (material) data when Shader != 0, exactly as read.</summary>
    public byte[]? MtnfData { get; private set; }

    private MtnfModel? _mtnf;
    private bool _mtnfStructuredIsFaithful;

    // The chunk was stored with TGI size 0 and no TGI list at all (not even the count). Legacy (DependentList.cs
    // line 692 and lines 714-727) reads such a list as empty and always writes the count back. The absent list is
    // preserved so that the resource round-trips byte-identically (102 of the 177,409 0x0D-0x0F GEOMs in the game data
    // of December 2026: 19 at 0x0D, 16 at 0x0E, 67 at 0x0F; no 0x05 or 0x0C GEOM of the game has it).
    // Planned difference from legacy for versions 0x05 and 0x0C: this was kept for 0x0D+ only, and an 0x05 or 0x0C
    // chunk got the count on save, as s4pi writes it. TS4 MorphMaker reads a chunk of every version that ends after the
    // bone hashes (legacy_references/TS4MorphMaker/src/GEOM.cs line 1371), and only a reading that keeps the absent
    // list gives the bytes back, so it is kept for every version.
    private bool _tgiListOmitted;

    // Version 0x0F only: the chunk ends right after the bone hashes, with no geometry state count and no TGI list (TGI
    // size 0). TS4 MorphMaker reads such a chunk (legacy_references/TS4MorphMaker/src/GEOM.cs line 1371 returns before
    // the state list when the stream ends). No game or sample mod GEOM has this form (December 2026), and the writer of
    // MorphMaker always writes the state count (lines 1520-1527). The absent list is kept so that a save gives the
    // bytes back.
    private bool _geometryStatesOmitted;

    /// <summary>
    /// Structured MTNF (material) data when Shader != 0.
    /// Source: GEOM.cs lines 135-145, 1295-1310 (legacy parses MTNF with RCOLTag "GEOM").
    /// </summary>
    /// <remarks>
    /// The structured model is used when serializing only if it reproduces the original bytes when
    /// unmodified, or after the caller assigns a new instance; otherwise the raw bytes are written so
    /// that unrecognised shader layouts survive a round trip untouched. Texture references stay
    /// addressable through <see cref="TgiBlocks"/>.
    /// </remarks>
    public MtnfModel? Mtnf
    {
        get => _mtnf;
        set
        {
            _mtnf = value;
            _mtnfStructuredIsFaithful = value is not null;
        }
    }

    /// <summary>Merge group identifier.</summary>
    public uint MergeGroup { get; private set; }

    /// <summary>Sort order value.</summary>
    public uint SortOrder { get; private set; }

    /// <summary>List of vertex formats defining the structure of each vertex.</summary>
    public GeomVertexFormatList? VertexFormats { get; private set; }

    /// <summary>List of vertices with their element data.</summary>
    public GeomVertexList? Vertices { get; private set; }

    /// <summary>List of triangle faces.</summary>
    public GeomFaceList? Faces { get; private set; }

    /// <summary>
    /// Number of bytes of each face index: 2, or the size that the block was loaded with (1, 2 or 4). Every game and
    /// sample mod GEOM uses 2 (December 2026), the value of a new block.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1330 and 1484 (bytesperfacepnt, read and written
    /// back as read) and line 1122 (a new GEOM gets 2). Planned difference from legacy: s4pi (MeshChunks/GEOM.cs lines
    /// 158-160) refuses every size but 2. The reader takes 1-, 2- and 4-byte indices, as TS4 MorphMaker reads them, so
    /// that such a file still opens, and the loaded size is kept, so the bytes come back on save.
    /// </para>
    /// <para>
    /// The setter accepts only 2 and the size that the block was loaded with (DECISIONS.md D-0026): all 192,010 GEOM
    /// resources of the game have 2, and TS4 MorphMaker sets 2 for a GEOM that it makes (it writes 1 or 4 only when it
    /// copies a loaded mesh). In tests in the game (version 1.130.87.1220, 2026-12-29) the game tore a mesh with
    /// 4-byte indices, because it read them as 2 bytes, and it stopped responding when it had to show a mesh with
    /// 1-byte indices. So 1 and 4 are kept only: a block loaded with such a size keeps it, can change to 2, and can
    /// change back. A new block accepts only 2. The writer refuses a face with an index that the size does not store.
    /// </para>
    /// <para>
    /// The setter is an early refusal. A block does not know its resource, and <see cref="RcolResource.ReplaceChunk"/>,
    /// <see cref="RcolResource.AddChunk"/> and <see cref="RcolResource.InsertChunk"/> can move a loaded block into
    /// another resource. So the writer of the GEOM resource also refuses (<see cref="InvalidOperationException"/>,
    /// when <see cref="TS4Tools.Resources.TypedResource.Data"/> is read) a block with 1 or 4 in a GEOM that was not loaded with that size.
    /// Both must hold: the block was loaded with the size, and so was the GEOM that writes it.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The value is not 1, 2 or 4, or it is 1 or 4 and the block was not loaded with that size.
    /// </exception>
    public byte FaceIndexSize
    {
        get;
        set
        {
            GeomFaceIndexSize.Check(value);
            // Planned difference from legacy: s4pi has no setter for the size (it takes only 2, MeshChunks/GEOM.cs
            // lines 158-160), and TS4 MorphMaker sets 2 for a new GEOM (legacy_references/TS4MorphMaker/src/GEOM.cs
            // line 1122) and copies the size of a loaded mesh (lines 879 and 958). This setter refuses a size that
            // neither the game nor MorphMaker gives to a new GEOM, unless the block was loaded with it (D-0026).
            if (value != GeomFaceIndexSize.Allowed && value != _loadedFaceIndexSize)
                throw new ArgumentOutOfRangeException(nameof(value), value, GeomFaceIndexSize.KeptOnlyMessage(value, block: true));
            field = value;
        }
    } = GeomFaceIndexSize.Allowed;

    // The face index size that the reader gave at load. A new block has 2, the one size that it accepts. Assigned in
    // Parse, which the base constructor runs after this initializer.
    private byte _loadedFaceIndexSize = GeomFaceIndexSize.Allowed;

    /// <summary>Skin index (version 0x05 only).</summary>
    public int SkinIndex { get; private set; }

    /// <summary>Unknown data list 1 (version 0x0C and later; "UvStitches" in Sims 4 Studio).</summary>
    public GeomUnknownThingList? UnknownThings { get; private set; }

    /// <summary>Vertex stitch list (version 0x0D and later; "VertexStitches" in Sims 4 Studio).</summary>
    public GeomVertexStitchList? VertexStitches { get; private set; }

    /// <summary>Unknown data list 2 (version 0x0C and later; "SlotRayIntersections" in Sims 4 Studio).</summary>
    public GeomUnknownThing2List? UnknownThings2 { get; private set; }

    /// <summary>List of bone hashes.</summary>
    public GeomBoneHashList? BoneHashes { get; private set; }

    /// <summary>Geometry state list (version 0x0F and later; "GeometryStates" in Sims 4 Studio).</summary>
    public GeomGeometryStateList? GeometryStates { get; private set; }

    /// <summary>TGI block list for external resource references.</summary>
    public List<RcolTgiBlock> TgiBlocks { get; } = [];

    /// <summary>
    /// Whether the chunk stored the wrong TGI offset that TS4 MorphMaker writes, and not the real offset of the TGI
    /// list.
    /// </summary>
    /// <remarks>
    /// TS4 MorphMaker counts 63 bytes for each slot ray in every version, but a slot ray has 66 bytes from version
    /// 0x0E, and it leaves out the geometry state list of version 0x0F
    /// (legacy_references/TS4MorphMaker/src/GEOM.cs lines 194-197 and 1405-1414). So the offset of a version 0x0E
    /// GEOM with slot rays, and of every version 0x0F GEOM, that it saves is too small. The reader accepts exactly
    /// that value and reads the TGI list where the fields before it end. Any other wrong offset is refused.
    /// <see cref="Serialize"/> always writes the real offset, so a save of such a chunk differs from the file in
    /// the TGI offset only. The value describes the bytes that were read, and a save does not change it.
    /// </remarks>
    public bool StoredTgiOffsetIsMorphMakerValue { get; private set; }

    /// <summary>Number of vertices in this geometry.</summary>
    public int VertexCount => Vertices?.Count ?? 0;

    /// <summary>Number of faces in this geometry.</summary>
    public int FaceCount => Faces?.Count ?? 0;

    /// <summary>
    /// The number of vertex formats of a morph mesh (position, normal and vertex ID). A GEOM with more is a base mesh.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 246-249 (isBase: Fcount > 3)
    private const int MorphMeshFormatCount = 3;

    /// <summary>
    /// Creates an empty GEOM block.
    /// </summary>
    public GeomBlock() : base()
    {
    }

    /// <summary>
    /// Creates a GEOM block from raw data.
    /// </summary>
    public GeomBlock(ReadOnlySpan<byte> data) : base(data)
    {
    }

    /// <summary>
    /// Gives what the vertex-ID tool of TS4 MorphMaker can do with this GEOM: refuse it (and why), give new IDs in
    /// its <see cref="GeomUsageType.VertexID"/> entry, or add the entry with <see cref="AddVertexIds"/>.
    /// </summary>
    /// <returns>
    /// The state. <see cref="GeomVertexIdStates.CanNumber"/> says whether the tool takes it,
    /// <see cref="GeomVertexIdStates.Code"/> gives its stable code, and <see cref="DescribeVertexIdState"/> a
    /// sentence. <see cref="AddVertexIds"/> succeeds exactly for <see cref="GeomVertexIdState.CanAddVertexIdEntry"/>.
    /// A tool that numbers the vertices takes exactly the two states for which
    /// <see cref="GeomVertexIdStates.CanNumber"/> is true, and only then looks at the vertices.
    /// </returns>
    /// <remarks>
    /// <para>
    /// This is the one rule of TS4Tools for the format lists that get vertex IDs. A list is taken only when the list
    /// that results is one that AddIDNumbers of MorphMaker makes for the same list without failing
    /// (legacy_references/TS4MorphMaker/src/GEOM.cs lines 1960-2014), so that no new form comes up (DECISIONS.md
    /// D-0026). For a GEOM with no VertexID entry, each list that it takes gives one of the two forms of D-0027: the
    /// entry right after the only weights entry, which is the place of the entry in each game GEOM with the entry that
    /// a scan found (D-0027 gives the count), or the entry at the end of a list with no weights entry. The cases, in
    /// the order of the checks:
    /// </para>
    /// <list type="number">
    /// <item><description>No format list or no vertex list (a new block): <see cref="GeomVertexIdState.NoVertexFormats"/>,
    /// refused. MorphMaker reads a GEOM from a file and has no empty mesh to number.</description></item>
    /// <item><description>3 formats or fewer: <see cref="GeomVertexIdState.NotBaseMesh"/>, refused, also when the GEOM
    /// has a VertexID entry. That GEOM is not a base mesh (isBase is <c>Fcount &gt; 3</c>, lines 246-249), and AddIDNumbers throws for it before anything else
    /// (line 1962).</description></item>
    /// <item><description>A VertexID entry: <see cref="GeomVertexIdState.HasVertexIdEntry"/>, taken by the vertex-ID tool,
    /// and the list stays as it is. AddIDNumbers numbers the IDs (lines
    /// 1964-1985). hasVertexIDs (lines 265-271) is false for a GEOM with the entry and no vertex, because its ID
    /// array is empty, but insertVertexIDinFormatList then returns at once, because the list has the entry (line
    /// 1991), so the list stays as it is in that case too. Two or more VertexID entries are kept too: legacy reads
    /// each into the one ID array (line 1322) and writes that array at each of them (line 1475).</description></item>
    /// <item><description>Two or more weights entries and no VertexID entry:
    /// <see cref="GeomVertexIdState.SeveralWeightsEntries"/>, refused. insertVertexIDinFormatList
    /// makes room for one more entry (line 1992) and inserts one after each weights entry (lines 1993-2006), so a
    /// second weights entry makes it write past the array (line 1998 or 2002). It throws an
    /// IndexOutOfRangeException there, before the new list is assigned (line 2012). A read-only count of the game
    /// data of December 2026 (game version 1.130.87.1020) found none among the 26,874 GEOM blocks of the packages of
    /// the Data folder (ClientFullBuild0-8 and ClientDeltaBuild0-8) and none among 2,000 GEOM blocks of EP01; an
    /// earlier scan of the client packages of Data, EP14, EP01, GP01 and SP02 found 382 GEOMs with a VertexID entry,
    /// each with exactly one weights entry. A later game version can differ.</description></item>
    /// <item><description>One weights entry: <see cref="GeomVertexIdState.CanAddVertexIdEntry"/>, taken; the entry goes
    /// right after it (lines 1993-2006). When the weights
    /// entry is the last one, that is the end of the list, the last place of the new array.</description></item>
    /// <item><description>No weights entry: <see cref="GeomVertexIdState.CanAddVertexIdEntry"/>, taken; the entry goes
    /// at the end (lines 2007-2011).</description></item>
    /// </list>
    /// <para>
    /// Entries of other usages are copied as they are, also when one comes twice (two UV entries are common; two
    /// position entries are not, but the rule does not look at them, and neither does legacy). The rule looks at the
    /// format list only: whether the vertices have a position and a normal is a question of the numbering, which
    /// the tool that numbers the vertices checks.
    /// </para>
    /// <para>
    /// Planned difference from legacy: a list with two or more weights entries is refused with its own state, where
    /// legacy fails with an IndexOutOfRangeException, and a new block is refused, where legacy has no such case.
    /// </para>
    /// </remarks>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 246-249 (isBase), 265-271 (hasVertexIDs) and
    // 1960-2014 (AddIDNumbers and insertVertexIDinFormatList)
    public GeomVertexIdState GetVertexIdState()
    {
        if (VertexFormats is null || Vertices is null)
            return GeomVertexIdState.NoVertexFormats;

        var formats = VertexFormats.Formats;
        if (formats.Count <= MorphMeshFormatCount)
            return GeomVertexIdState.NotBaseMesh;

        if (formats.Any(f => f.Usage == GeomUsageType.VertexID))
            return GeomVertexIdState.HasVertexIdEntry;

        if (formats.Count(f => f.Usage == GeomUsageType.Weights) > 1)
            return GeomVertexIdState.SeveralWeightsEntries;

        return GeomVertexIdState.CanAddVertexIdEntry;
    }

    /// <summary>
    /// A sentence that says what <see cref="GetVertexIdState"/> gives for this GEOM and why, with the counts of
    /// this GEOM. For a state that the vertex-ID tool refuses, it also says what to do instead. The message of each
    /// state that <see cref="AddVertexIds"/> refuses is built from this sentence, and a tool that numbers the vertices
    /// can give it for each state for which <see cref="GeomVertexIdStates.CanNumber"/> is false.
    /// </summary>
    /// <returns>The sentence, in English. A program branches on <see cref="GetVertexIdState"/>, not on this text,
    /// which can change.</returns>
    /// <remarks>
    /// The numbers in the vertex-ID messages of this class (this sentence and the refusals of
    /// <see cref="AddVertexIds"/>): the index of an entry in the vertex format list counts from 0, as the list does,
    /// and the text calls it an index; a count is a count. Every number is written in the invariant culture, so the
    /// text is the same on every system.
    /// </remarks>
    public string DescribeVertexIdState()
    {
        var state = GetVertexIdState();
        var formats = VertexFormats?.Formats ?? [];
        var inv = CultureInfo.InvariantCulture;
        return state switch
        {
            GeomVertexIdState.NoVertexFormats => string.Create(inv,
                $"The GEOM has no vertex formats (a new GeomBlock has none). A format list with the VertexID entry " +
                $"alone is a form that neither the game nor TS4 MorphMaker makes: MorphMaker numbers only a base mesh " +
                $"read from a file, with more than {MorphMeshFormatCount} vertex formats. Load a base mesh GEOM."),
            GeomVertexIdState.NotBaseMesh => string.Create(inv,
                $"The GEOM is not a base mesh: it has {formats.Count} {(formats.Count == 1 ? "vertex format" : "vertex formats")}, " +
                $"and a base mesh has more than {MorphMeshFormatCount}. The vertex-ID tool of TS4 MorphMaker numbers only a " +
                $"base mesh, and a morph mesh (position, normal and vertex ID) gets no new IDs. Give the base mesh GEOM instead."),
            // The count is 2 or more in this state.
            GeomVertexIdState.SeveralWeightsEntries => string.Create(inv,
                $"The GEOM has {formats.Count(f => f.Usage == GeomUsageType.Weights)} weights entries in its vertex " +
                $"formats. The VertexID entry goes right after the weights entry, and the vertex-ID tool of TS4 " +
                $"MorphMaker fails for a GEOM with more than one. Give a base mesh GEOM with one weights entry or none."),
            GeomVertexIdState.HasVertexIdEntry => string.Create(inv,
                $"The GEOM is a base mesh with a VertexID entry (at index {VertexIdEntryIndex(formats)} of its vertex " +
                $"formats). The vertex-ID tool gives every vertex a new ID in that entry, and AddVertexIds adds no " +
                $"second entry."),
            _ => formats.Any(f => f.Usage == GeomUsageType.Weights)
                ? "The GEOM is a base mesh with no VertexID entry. AddVertexIds and the vertex-ID tool add the entry " +
                  "right after the weights entry."
                : "The GEOM is a base mesh with no VertexID entry and no weights entry. AddVertexIds and the " +
                  "vertex-ID tool add the entry at the end of the vertex formats.",
        };
    }

    /// <summary>The index of the first VertexID entry in the format list, or -1.</summary>
    private static int VertexIdEntryIndex(IReadOnlyList<GeomVertexFormat> formats)
    {
        for (int i = 0; i < formats.Count; i++)
        {
            if (formats[i].Usage == GeomUsageType.VertexID)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Adds a <see cref="GeomUsageType.VertexID"/> entry to <see cref="VertexFormats"/> of a base mesh and a
    /// <see cref="VertexIDElement"/> with ID 0 to every vertex, so that IDs can then be set with
    /// <see cref="VertexIDElement.Id"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1989-2014 (insertVertexIDinFormatList), called by
    /// AddIDNumbers (lines 1960-1987), the vertex-ID tool of TS4 MorphMaker. The entry goes right after the
    /// <see cref="GeomUsageType.Weights"/> entry, or at the end of the list when there is none. Each vertex stores
    /// its elements in the order of the formats (lines 1445-1481 write the ID at the place of its entry), so the
    /// element goes to the same index in every vertex. s4pi has no counterpart: its format list is edited only
    /// as a whole.
    /// </para>
    /// <para>
    /// The entry has data type 4 and 4 bytes in every GEOM version (MorphMaker writes <c>new vertexForm(10, 4, 4)</c>,
    /// and the reader expects that for versions 0x05 and 0x0C-0x0F).
    /// </para>
    /// <para>
    /// The method takes exactly the GEOMs for which <see cref="GetVertexIdState"/> gives
    /// <see cref="GeomVertexIdState.CanAddVertexIdEntry"/>, and refuses the others. The message of a refusal is
    /// "AddVertexIds adds no VertexID entry." followed by the sentence of <see cref="DescribeVertexIdState"/>, and
    /// for <see cref="GeomVertexIdState.HasVertexIdEntry"/> then by "Set the IDs with VertexIDElement.Id.". So it makes only the two
    /// forms of DECISIONS.md D-0027, which D-0026
    /// allows: the entry right after the only weights entry, and the entry at the end of a base mesh with no weights
    /// entry. <see cref="GetVertexIdState"/> lists each case with its legacy lines.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="GetVertexIdState"/> gives another state than
    /// <see cref="GeomVertexIdState.CanAddVertexIdEntry"/>: the block is new, it has 3 vertex formats or fewer, it has
    /// more than one weights entry, or it already has a VertexID entry. The message gives the sentence of
    /// <see cref="DescribeVertexIdState"/>, which says which state and what to do instead. The block is not
    /// changed.</exception>
    public void AddVertexIds()
    {
        var formats = VertexFormats?.Formats ?? [];
        switch (GetVertexIdState())
        {
            case GeomVertexIdState.CanAddVertexIdEntry:
                break;
            case GeomVertexIdState.HasVertexIdEntry:
                throw new InvalidOperationException(
                    "AddVertexIds adds no VertexID entry. " + DescribeVertexIdState() + " Set the IDs with VertexIDElement.Id.");
            default:
                throw new InvalidOperationException("AddVertexIds adds no VertexID entry. " + DescribeVertexIdState());
        }

        int index = formats.Count;
        for (int i = 0; i < formats.Count; i++)
        {
            if (formats[i].Usage == GeomUsageType.Weights)
            {
                index = i + 1;
                break;
            }
        }

        VertexFormats!.Insert(index, new GeomVertexFormat(VertexFormats.Version, GeomUsageType.VertexID));
        foreach (var vertex in Vertices!.Vertices)
            vertex.InsertElement(index, new VertexIDElement(0));
    }

    /// <summary>
    /// Parses the full GEOM block including vertices and faces.
    /// Source: GEOM.cs Parse method lines 122-177
    /// </summary>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        int pos = 0;

        // Validate tag
        string tag = ExtractTag(data);
        if (tag != Tag)
            throw new InvalidDataException($"Invalid GEOM tag: expected '{Tag}', got '{tag}'");
        pos += 4;

        GeomReadGuard.Require(data, pos, 4, "the GEOM version");

        // Read version
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        // Source: GEOM.cs lines 128-130 - legacy accepts only 0x05 and 0x0C and throws otherwise. Game files
        // also use 0x0D-0x0F (layouts described on the class); anything newer is refused as unsupported.
        if (Version > MaxSupportedVersion)
            throw new UnsupportedResourceVersionException("GEOM", Version, MaxSupportedVersion);
        if (Version != Version5 && Version < Version12)
            throw new InvalidDataException(
                $"Invalid GEOM version: expected 0x{Version5:X8} or 0x{Version12:X8}-0x{MaxSupportedVersion:X8}, got 0x{Version:X8}");

        // Read TGI offset and size, then the shader type that is read without a further check below
        // Source: GEOM.cs line 132: long tgiPosn = r.ReadUInt32() + s.Position;
        GeomReadGuard.Require(data, pos, 12, "the GEOM header");
        uint tgiOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        int tgiPositionBase = pos; // Position after reading offset
        uint tgiSize = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        long tgiAbsolutePos = tgiPositionBase + (long)tgiOffset;

        // Read shader type
        // Source: GEOM.cs lines 135-145
        Shader = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        if (Shader != 0)
        {
            GeomReadGuard.Require(data, pos, 4, "the MTNF size");
            uint mtnfSize = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            pos += 4;
            if (mtnfSize > (uint)(data.Length - pos))
                throw new InvalidDataException(
                    $"GEOM MTNF chunk size invalid: 0x{mtnfSize:X8} bytes declared, {data.Length - pos} available");
            MtnfData = data.Slice(pos, (int)mtnfSize).ToArray();
            pos += (int)mtnfSize;

            // Source: GEOM.cs lines 138-144 - MTNF parsed from the chunk
            _mtnf = MtnfModel.TryParse(MtnfData, out var parsed, geomIndexedTextures: true) ? parsed : null;
            _mtnfStructuredIsFaithful = _mtnf is not null && _mtnf.Serialize().AsSpan().SequenceEqual(MtnfData);
        }
        else
        {
            MtnfData = null;
            _mtnf = null;
            _mtnfStructuredIsFaithful = false;
        }

        // Read merge group, sort order and vertex count
        // Source: GEOM.cs lines 147-148
        GeomReadGuard.Require(data, pos, 12, "the merge group, sort order and vertex count");
        MergeGroup = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;
        SortOrder = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        // Read vertex count
        // Source: GEOM.cs line 150
        int numVertices = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
        pos += 4;

        // Read vertex formats
        // Source: GEOM.cs line 151
        VertexFormats = GeomVertexFormatList.Read(data, ref pos, Version);

        // Read vertex data
        // Source: GEOM.cs line 152
        // The count comes from the data: a vertex takes the sum of its element sizes, so a count larger than the
        // remaining data allows is invalid. With no formats a vertex reads nothing; bound the count by the data
        // length anyway so a huge count cannot spin allocating empty vertices. The check throws InvalidDataException,
        // as every other count check of the GEOM block does.
        GeomReadGuard.CheckCount(numVertices, data.Length - pos, Math.Max(1, VertexFormats.CalculateVertexSize()), "vertex");
        Vertices = GeomVertexList.Read(data, ref pos, numVertices, VertexFormats);

        // Read the face point size count and the face index size
        // Source: GEOM.cs lines 154-160; legacy_references/TS4MorphMaker/src/GEOM.cs lines 1329-1330
        GeomReadGuard.Require(data, pos, 5, "the face point size");
        int numFacePointSizes = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
        pos += 4;

        // s4pi refuses a count other than 1. TS4 MorphMaker reads the field as a sub-mesh count (numSubMeshes), but
        // it does not use it: it reads one index size and one face list for any value and writes the value back
        // (GEOM.cs lines 1329-1336 and 1483-1489). A count of 2 or more would describe data that MorphMaker does not
        // read, so its reading of such a chunk is no reading of that data, and this reader keeps the refusal of s4pi.
        // Every game and sample mod GEOM stores 1 (December 2026), and MorphMaker writes 1 for a new GEOM (line 1121).
        if (numFacePointSizes != 1)
            throw new InvalidDataException(
                $"Invalid GEOM numFacePointSizes: expected 1, got {numFacePointSizes}");

        // Planned difference from legacy: s4pi (GEOM.cs lines 158-160) refuses every face index size but 2. TS4
        // MorphMaker reads 1-, 2- and 4-byte indices (GEOM.cs lines 2736-2756) and writes the size back, so the reader
        // takes them too and a file of MorphMaker still opens. Every game and sample mod GEOM uses 2 (December 2026),
        // and in tests the game tore a mesh with 4-byte indices and stopped responding on a mesh with 1-byte indices,
        // so 1 and 4 are kept only (see FaceIndexSize).
        // Another size is refused: MorphMaker reads no index byte for it, so the count would describe faces that the
        // data does not hold.
        byte facePointSize = data[pos++];
        if (!GeomFaceIndexSize.IsValid(facePointSize))
            throw new InvalidDataException(
                $"Invalid GEOM facePointSize: expected 1, 2 or 4, got {facePointSize}");
        _loadedFaceIndexSize = facePointSize; // first, so that the setter takes a kept-only size (see FaceIndexSize)
        FaceIndexSize = facePointSize;

        // Read faces: the index count is checked against the bytes that remain, at this index size
        // Source: GEOM.cs line 162; legacy_references/TS4MorphMaker/src/GEOM.cs lines 1331-1336
        Faces = GeomFaceList.Read(data, ref pos, FaceIndexSize);

        // Read version-specific data
        // Source: GEOM.cs lines 163-171
        if (Version == Version5)
        {
            GeomReadGuard.Require(data, pos, 4, "the skin index");
            SkinIndex = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
            pos += 4;
            UnknownThings = null;
            VertexStitches = null;
            UnknownThings2 = null;
        }
        else // Version12 and later
        {
            SkinIndex = 0;
            UnknownThings = GeomUnknownThingList.Read(data, ref pos);

            // 0x0D+: vertex stitch list (no legacy equivalent; see the class remarks)
            VertexStitches = Version >= Version13 ? GeomVertexStitchList.Read(data, ref pos) : null;

            // 0x0E+ widens the entries' trailing field (see GeomUnknownThing2)
            UnknownThings2 = GeomUnknownThing2List.Read(data, ref pos, Version);
        }

        // Read bone hashes
        // Source: GEOM.cs line 172
        BoneHashes = GeomBoneHashList.Read(data, ref pos);

        // 0x0F+: geometry state list before the TGI list (no legacy equivalent; see the class remarks).
        // TS4 MorphMaker also reads a stream that ends right after the bone hashes, with no state list and no TGI list
        // (legacy_references/TS4MorphMaker/src/GEOM.cs line 1371). This reader takes that form too when the TGI size
        // is 0, the size of an absent list. The TGI offset must then point at the end of the fields: the check
        // below does not accept the too small offset of the MorphMaker writer for a chunk of any version with no
        // TGI list, because that writer always writes the list. See _geometryStatesOmitted.
        _geometryStatesOmitted = Version >= Version15 && pos == data.Length && tgiSize == 0;
        if (Version < Version15)
            GeometryStates = null;
        else if (_geometryStatesOmitted)
            GeometryStates = new GeomGeometryStateList();
        else
            GeometryStates = GeomGeometryStateList.Read(data, ref pos);

        // Read TGI blocks
        // Source: GEOM.cs line 174; DependentList.cs lines 677-685 - the list must start where the
        // body ends.
        // Planned difference from legacy: s4pi refuses every chunk whose TGI offset does not point at the end of the
        // fields before the list. This reader also accepts the offset that TS4 MorphMaker writes for the chunk (see
        // MorphMakerTgiOffset) and then reads the list where the fields end. MorphMaker saves version 0x0E and 0x0F
        // GEOMs with a too small offset, and its own reader ignores the offset
        // (legacy_references/TS4MorphMaker/src/GEOM.cs lines 1382-1387 read the list right after the fields).
        // Without this, a GEOM that MorphMaker saved does not open. Only that exact value is accepted, so a damaged
        // chunk is still refused. It is accepted only for a chunk that has a TGI list (a TGI size other than 0):
        // the MorphMaker writer always writes the count of the list (GEOM.cs line 1528) and a TGI size of at least
        // 4, so no file of MorphMaker has its offset and no list, and a save of such a chunk would not give back
        // the bytes. The writer writes the real offset, as s4pi does, so a save changes the offset
        // field and nothing else in the chunk. MorphMaker computes the chunk length of the RCOL index from the same
        // offset (GEOM.cs lines 1415 and 1425), so that length is too small by the same amount, and the RCOL writer
        // stores the real length. ts4tools scan counts such a resource as legacy-normalized, with both fields (see
        // LegacyNormalization). Whether the game reads the offset is not verified. All 192,006 non-empty GEOMs of
        // the game data and all 1,007 of the sample mods (December 2026) store the real offset.
        long expectedOffset = pos - tgiPositionBase;
        StoredTgiOffsetIsMorphMakerValue = false;
        if (tgiAbsolutePos != pos)
        {
            long morphMakerOffset = MorphMakerTgiOffset(numVertices);
            if (morphMakerOffset != expectedOffset && tgiOffset == morphMakerOffset && tgiSize != 0)
            {
                StoredTgiOffsetIsMorphMakerValue = true;
            }
            else
            {
                string accepted = morphMakerOffset == expectedOffset
                    ? "TS4 MorphMaker writes the same offset for this chunk."
                    : tgiSize == 0
                    ? "A chunk with no TGI list (TGI size 0) must store that offset."
                    : $"The offset 0x{morphMakerOffset:X8}, which TS4 MorphMaker writes for this chunk, is accepted too.";
                throw new InvalidDataException(
                    $"GEOM TGI offset 0x{tgiOffset:X8} puts the TGI list at 0x{tgiAbsolutePos:X8}, but the fields before " +
                    $"the list end at 0x{pos:X8}. The reader expects the offset 0x{expectedOffset:X8}. {accepted} " +
                    "The chunk is damaged or was written by another tool: save the GEOM again with the tool that made it.");
            }
        }
        int end = ParseTgiBlocks(data, pos, tgiSize);
        _tgiListOmitted = tgiSize == 0;

        // Planned difference from legacy: s4pi (GEOM.cs line 174, DependentList.cs lines 677-700) reads the TGI list
        // and stops. It does not check that the chunk ends there, so bytes after the list are read past, and the
        // writer (GEOM.cs lines 179-236) rebuilds the chunk without them. This reader refuses such bytes, as the
        // SMOD, RIG, NameMap, sculpt and DMAP readers refuse bytes after their last field, so that a save drops no
        // byte without notice. The RCOL container gives the block its exact chunk bytes: the padding that the RCOL
        // writer adds goes before a chunk (RcolResource, GenericRCOLResource.cs line 129), and a single chunk takes
        // the rest of the resource. No GEOM of the game data (192,006) or of the sample mods has such bytes (a scan
        // of December 2026 reads all of them with this check).
        GeomReadGuard.ExpectEnd(data, end, "the TGI list");
    }

    /// <summary>
    /// The TGI offset that TS4 MorphMaker writes for the chunk that was read, a port of its formula.
    /// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1404-1414 (TGIoff), lines 142-151 (UVStitches_size:
    /// 8 + 8 x count bytes for each UV stitch), lines 194-197 (slotrayAdjustments_size: 63 bytes for each slot ray),
    /// lines 360-371 (vertexDataLength: the sum of the element sizes of the formats) and line 1413 (6 bytes for each
    /// seam stitch).
    /// </summary>
    /// <remarks>
    /// The constant 37 counts the fields after the offset that every version has: the TGI size, the shader, the
    /// merge group, the sort order, the vertex count, the format count, the face point size count (4 bytes each),
    /// the face point size (1 byte), the face index count and the bone hash count (4 bytes each). 9 bytes is one
    /// vertex format. A face index has <see cref="FaceIndexSize"/> bytes (line 1405 multiplies the index count by
    /// bytesperfacepnt). The size of the MTNF data and its
    /// size field come from the chunk: MorphMaker writes the size that it counts into that field (lines 1398 and
    /// 1433). For versions 0x05, 0x0C and 0x0D the formula gives the real offset. For version 0x0E it is 3 bytes too
    /// small for each slot ray (a slot ray has 66 bytes from that version, see <see cref="GeomUnknownThing2.SizeV14"/>),
    /// and for version 0x0F it is also 4 + 20 x count bytes too small (the geometry state list, which line 1405 does
    /// not count, is written at lines 1520-1527).
    /// </remarks>
    private long MorphMakerTgiOffset(int numVertices)
    {
        long offset = 37
            + (9L * (VertexFormats?.Count ?? 0))
            + (Shader != 0 ? (MtnfData?.Length ?? 0) + 4L : 0)
            + ((long)numVertices * (VertexFormats?.CalculateVertexSize() ?? 0))
            + (3L * FaceCount * FaceIndexSize)
            + (4L * (BoneHashes?.Count ?? 0));
        if (Version == Version5)
        {
            offset += 4;
        }
        else
        {
            long uvStitches = 0;
            if (UnknownThings is not null)
            {
                foreach (var stitch in UnknownThings.Things)
                    uvStitches += 8 + (8L * stitch.Unknown2.Count);
            }

            offset += 8 + uvStitches + (63L * (UnknownThings2?.Count ?? 0));
            if (Version >= Version13)
                offset += 4 + (6L * (VertexStitches?.Count ?? 0));
        }

        return offset;
    }

    /// <summary>
    /// Parses the TGI block list from the specified position.
    /// Source: GEOM.cs line 174 - <c>new TGIBlockList(OnRCOLChanged, s, tgiPosn, tgiSize)</c>, i.e.
    /// s4pi/Interfaces/DependentList.cs lines 673-700 (TGIBlockList.Parse): when the size is non-zero the
    /// list is read as an int32 count followed by that many 16-byte TGIBlocks in the default "TGI" order
    /// (s4pi/Interfaces/TGIBlock.cs line 37); the size covers the count field too.
    /// </summary>
    /// <returns>The position after the list: <paramref name="tgiPos"/> when the size is 0.</returns>
    private int ParseTgiBlocks(ReadOnlySpan<byte> data, int tgiPos, uint tgiSize)
    {
        TgiBlocks.Clear();

        if (tgiSize == 0)
            return tgiPos;

        if (tgiPos < 0 || tgiPos > data.Length - 4)
            throw new InvalidDataException($"GEOM TGI list position 0x{tgiPos:X} outside the block ({data.Length} bytes)");

        int count = BinaryPrimitives.ReadInt32LittleEndian(data[tgiPos..]);
        tgiPos += 4;
        GeomReadGuard.CheckCount(count, data.Length - tgiPos, RcolTgiBlock.Size, "TGI");

        for (int i = 0; i < count; i++)
        {
            TgiBlocks.Add(RcolTgiBlock.ReadTgiOrder(data[tgiPos..]));
            tgiPos += RcolTgiBlock.Size;
        }

        // Source: DependentList.cs lines 690-698 - the stored size must match what was read
        if (tgiSize != 4 + (uint)count * RcolTgiBlock.Size)
            throw new InvalidDataException($"GEOM TGI list size 0x{tgiSize:X8} does not match {count} entries");
        return tgiPos;
    }

    /// <summary>
    /// Serializes the GEOM block back to bytes.
    /// Source: GEOM.cs UnParse method lines 179-236
    /// </summary>
    public override ReadOnlyMemory<byte> Serialize()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Write tag
        writer.Write((byte)'G');
        writer.Write((byte)'E');
        writer.Write((byte)'O');
        writer.Write((byte)'M');

        // Write version
        writer.Write(Version);

        // Reserve space for TGI offset and size
        long tgiOffsetPos = ms.Position;
        writer.Write(0u); // TGI offset placeholder
        writer.Write(0u); // TGI size placeholder

        // Write shader type and MTNF data
        // Source: GEOM.cs lines 191-198
        writer.Write(Shader);
        if (Shader != 0)
        {
            byte[] mtnfBytes = _mtnf is not null && _mtnfStructuredIsFaithful
                ? _mtnf.Serialize()
                : MtnfData ?? [];
            writer.Write(mtnfBytes.Length);
            writer.Write(mtnfBytes);
        }

        // Write merge group and sort order
        writer.Write(MergeGroup);
        writer.Write(SortOrder);

        // Write vertex count
        int vertexCount = Vertices?.Count ?? 0;
        writer.Write(vertexCount);

        // Write vertex formats
        // Source: GEOM.cs lines 205-206
        if (VertexFormats == null)
        {
            writer.Write(0); // count = 0
        }
        else
        {
            VertexFormats.Write(writer);
        }

        // Write vertex data
        // Source: GEOM.cs lines 207-208
        Vertices?.Write(writer);

        // Write the face point size count and the face index size as read
        // Source: GEOM.cs lines 209-210; legacy_references/TS4MorphMaker/src/GEOM.cs lines 1483-1484
        writer.Write(1); // numFacePointSizes (the reader takes no other value)
        writer.Write(FaceIndexSize);

        // Write faces; an index that does not fit FaceIndexSize is refused
        // Source: GEOM.cs lines 211-212; legacy_references/TS4MorphMaker/src/GEOM.cs lines 1485-1489
        if (Faces == null)
        {
            writer.Write(0); // count = 0
        }
        else
        {
            Faces.Write(writer, FaceIndexSize);
        }

        // Write version-specific data
        // Source: GEOM.cs lines 213-223
        if (Version == Version5)
        {
            writer.Write(SkinIndex);
        }
        else // Version12 and later
        {
            if (UnknownThings == null)
            {
                writer.Write(0); // count = 0
            }
            else
            {
                UnknownThings.Write(writer);
            }

            // 0x0D+: vertex stitch list (see the class remarks)
            if (Version >= Version13)
            {
                if (VertexStitches == null)
                    writer.Write(0); // count = 0
                else
                    VertexStitches.Write(writer);
            }

            if (UnknownThings2 == null)
            {
                writer.Write(0); // count = 0
            }
            else
            {
                UnknownThings2.Write(writer, Version);
            }
        }

        // Write bone hashes
        // Source: GEOM.cs lines 224-225
        if (BoneHashes == null)
        {
            writer.Write(0); // count = 0
        }
        else
        {
            BoneHashes.Write(writer);
        }

        // A chunk read with no TGI list (see _tgiListOmitted) is written without one while the list stays empty
        bool omitTgiList = _tgiListOmitted && TgiBlocks.Count == 0;

        // 0x0F+: geometry state list (see the class remarks). A chunk read with no state list and no TGI list (see
        // _geometryStatesOmitted) is written without either while both stay empty: with a TGI list after it, the
        // reader would read the TGI count as the state count, so the state count is written then.
        if (Version >= Version15 && !(_geometryStatesOmitted && omitTgiList && (GeometryStates?.Count ?? 0) == 0))
        {
            if (GeometryStates == null)
                writer.Write(0); // count = 0
            else
                GeometryStates.Write(writer);
        }

        // Record TGI position
        long tgiStartPos = ms.Position;

        // Write TGI blocks: count + entries in TGI order
        // Source: GEOM.cs line 233; DependentList.cs lines 710-723 (TGIBlockList.UnParse(s, ptgiO))
        if (!omitTgiList)
        {
            writer.Write(TgiBlocks.Count);
            var tgiBuffer = new byte[RcolTgiBlock.Size];
            foreach (var tgi in TgiBlocks)
            {
                tgi.WriteTgiOrder(tgiBuffer);
                writer.Write(tgiBuffer);
            }
        }

        // Patch TGI offset and size
        // Offset is relative to position after reading the offset value; size includes the count
        uint tgiOffset = (uint)(tgiStartPos - (tgiOffsetPos + 4));
        uint tgiSize = (uint)(ms.Position - tgiStartPos);

        ms.Position = tgiOffsetPos;
        writer.Write(tgiOffset);
        writer.Write(tgiSize);

        return ms.ToArray();
    }
}
