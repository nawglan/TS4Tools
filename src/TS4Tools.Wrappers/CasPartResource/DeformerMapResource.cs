// Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 57-60 (ranges before version 7), 78-123 (reader of the
// version 6 and 7 fields), 256-291 (writer)

using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Deformer Map Resource containing positional or normal deltas for sim deformation.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 67-121
/// (single layout, no version branches; real game data at version 5 matches it).
/// Type ID: 0xDB43E069
/// </summary>
/// <remarks>
/// Versions 6 to 9 have no s4pi code. Each version adds to the previous one:
/// <list type="bullet">
/// <item>6: <see cref="Species"/> (uint32) after <see cref="AgeGender"/>.</item>
/// <item>7: <see cref="SkintightMinVal"/> and <see cref="SkintightDelta"/> (float32) after the robe-channel byte,
/// followed by <see cref="RobeMinVal"/> and <see cref="RobeDelta"/> (float32) only when <see cref="HasRobeChannel"/> is
/// <see cref="RobeChannel.Present"/>; scan lines may be empty (<see cref="ScanLine.IsEmpty"/>: 3 bytes, no
/// robe-channel byte, no pixel data), and the flag of a line is 0, 1 or 2. Before version 7 a line with flag 2 is
/// empty only when its stored size is 3 (see the remarks of <see cref="ScanLine"/>).</item>
/// <item>8: the layout of version 7, and a line with a flag of 3 or more (<see cref="ScanLine.OtherFlag"/>), which
/// versions 7 and 9 refuse.</item>
/// <item>9: <see cref="B1"/>, <see cref="B2"/>, <see cref="B3"/> (bytes) after <see cref="IsShapeOrNormals"/>.
/// <see cref="B1"/> is the byte count of one pixel layer of a scan line, uncompressed or compressed (3 or 4 in the game).</item>
/// </list>
/// The layouts of versions 7 and 9 are derived from the Sims 4 Studio DeformerMapResource field names plus byte
/// analysis, verified by walking every resource of that version in the installed game to its exact end, every scan
/// line included (version 7: 1,292 resources, 50 of them without scan lines; version 9: 18 resources). TS4 MorphMaker
/// reads and writes the same version 7 layout (DMAP.cs lines 78-123 and 256-291).
/// <para>
/// Versions 6 and 8: the layout of these versions comes from the version checks of the TS4 MorphMaker reader and
/// writer alone (DMAP.cs lines 85, 93, 262 and 270: the species when the version is above 5, the ranges when it is
/// above 6). No game resource of these versions was found, so no resource confirmed it. They are read and written so
/// that a map that MorphMaker or another tool wrote with such a version opens, and the check for the exact end refuses
/// data that does not have this layout. The writer writes them only for a map that was loaded with that version (see
/// <see cref="Version"/>): the game crashed on maps of version 8 in a test. Anything above 9 is refused with an
/// <see cref="UnsupportedResourceVersionException"/>, so <c>ts4tools scan</c> reports such a resource as
/// <c>unsupported-version</c>.
/// </para>
/// <para>
/// Second reference: TS4 MorphMaker (legacy_references/TS4MorphMaker/src/DMAP.cs). For the formats that it reads and
/// writes, MorphMaker comes first where it and s4pi disagree and no game data decides. The empty scan line (flag 2) is
/// its <c>CompressionType.NoData</c> (lines 341-376 and 454-459). Before version 7 the file holds no ranges, and
/// <see cref="EffectiveSkintightMinVal"/>, <see cref="EffectiveSkintightDelta"/>, <see cref="EffectiveRobeMinVal"/>
/// and <see cref="EffectiveRobeDelta"/> give the ranges that MorphMaker assumes then (lines 57-60). The field before
/// the scan lines (s4pi "totalBytes") is used only as zero or non-zero on read, and the writer stores the byte count
/// of the scan lines, as MorphMaker does (lines 108-109 and 281-286) and as the game stores it; the s4pi writer stores
/// the number of scan lines (DeformerMapResource.cs line 115). Planned difference from legacy (TS4 MorphMaker, the
/// second reference), in four points that remain:
/// </para>
/// <list type="bullet">
/// <item>MorphMaker reads version 9 as version 7, which misreads the three extra bytes. The game has 18 version 9
/// resources, and their bytes decide: this class reads <see cref="B1"/>, <see cref="B2"/> and <see cref="B3"/>.</item>
/// <item>A flag of 2 or more before version 7 with the stored size of a compressed line: MorphMaker ignores the
/// stored size of the line. It reads 2 as NoData in every version, so it reads only the first 3 bytes of such a line,
/// and it reads only 4 bytes (the robe byte, no data) of a line with a flag of 3 or more (lines 341-376). It then
/// reads the rest as the next line. Its reading does not read such a file, and the s4pi reading does: the line is a
/// compressed line, as s4pi reads it (<c>ReadBoolean</c>), and is written back with the flag 1. A line with flag 2 and
/// the stored size 3 is empty, and a line with a flag of 3 or more and the stored size 4 is a
/// <see cref="ScanLine.OtherFlag"/> line, both as MorphMaker reads them. The 250 version 5 resources of the game hold
/// only the flags 0 and 1.</item>
/// <item>The names of the ranges. MorphMaker's public <c>SkinTightMinVal</c>, <c>SkinTightDelta</c>,
/// <c>RobeMinVal</c> and <c>RobeDelta</c> give the assumed ranges before version 7, and its private fields hold the
/// values of the file. Here <see cref="SkintightMinVal"/>, <see cref="SkintightDelta"/>, <see cref="RobeMinVal"/> and
/// <see cref="RobeDelta"/> are the values of the file (0 before version 7), as they were in TS4Tools 0.7.0
/// (DECISIONS.md D-0025), and the Effective properties port the MorphMaker getters. The data is the same: a change of
/// <see cref="Version"/> from 6 to 7 writes the ranges that the stored properties hold (0 for a map that was read from
/// version 6 or lower), as the MorphMaker writer writes its stored fields, not the assumed ranges. Set the ranges when
/// you raise the version. Where the MorphMaker writer drops a species or a range that a lower version does not store,
/// this writer refuses it (see <see cref="Version"/>): a change from 7 to 6 refuses to save until the ranges are 0
/// again, and a change to 5 or lower also until <see cref="Species"/> is <see cref="Species.Invalid"/>.</item>
/// <item>A flag of 3 or more in version 7 and 9. The scan line reader of MorphMaker is the same for every version
/// (lines 341-376), so it reads such a line as 4 bytes in these versions too. This reader refuses the flag in version
/// 7 and 9 (<see cref="InvalidDataException"/>), as it did in TS4Tools 0.7.0: a reading keeps every check of the
/// TS4Tools reader (DECISIONS.md D-0025). The 1,292 version 7 and 18 version 9 resources of the game hold only the
/// flags 0, 1 and 2. TS4Tools 0.7.0 read no map of version 6 or 8 and had no such check before version 7 (s4pi
/// reads the flag as a Boolean), so in version 8 and before version 7 the line is read as MorphMaker reads it
/// (<see cref="ScanLine.OtherFlag"/>).</item>
/// </list>
/// </remarks>
public sealed partial class DeformerMapResource : TypedResource
{
    /// <summary>Type ID for Deformer Map resources.</summary>
    public const uint TypeId = 0xDB43E069;

    /// <summary>Highest version this wrapper parses.</summary>
    public const uint MaxSupportedVersion = 9;

    /// <summary>Highest version that has the legacy s4pi layout (DeformerMapResource.cs lines 67-97).</summary>
    public const uint LegacyMaxVersion = 5;

    // First version that has each field (see the class remarks for where each layout comes from). The species gate is
    // the "version > 5" of the MorphMaker reader and writer (DMAP.cs lines 85 and 262), the ranges gate its
    // "version > 6" (lines 93 and 270). From the ranges gate the flag 2 of a scan line is always an empty
    // line, as in version 7. Versions 7 and 9 also limit the flag to 0, 1 or 2 (RefusesOtherFlag).
    internal const uint VersionSpecies = 6;
    internal const uint VersionRanges = 7;
    internal const uint VersionLayerBytes = 9;

    private const int MaxScanLines = 8192;
    private const int MaxWidth = 8192;
    private const int LegacyHeaderSize = 39;

    /// <summary>
    /// Whether a version has a known layout: 0 to <see cref="MaxSupportedVersion"/>. Versions 6 and 8 come from the TS4
    /// MorphMaker reader alone (see the class remarks).
    /// </summary>
    public static bool IsSupportedVersion(uint version) => version <= MaxSupportedVersion;

    /// <summary>Resource version.</summary>
    /// <remarks>
    /// The setter takes any value, and the other properties do not check the version either. So the order in which a
    /// caller sets the version and the fields that only some versions hold does not matter. When
    /// <see cref="TypedResource.Data"/> is read (for example by <c>package.ReplaceResource</c>), the writer refuses,
    /// with <see cref="InvalidOperationException"/>, a version with no known layout and a value that the version does
    /// not store: <see cref="Species"/> below version 6, the skin-tight range below version 7, and <see cref="B1"/>,
    /// <see cref="B2"/> and <see cref="B3"/> below version 9. The message names the property and both ways out: set
    /// Version, or set the property to the value that the reader gives for that version. DECISIONS.md D-0025 gives the
    /// reason.
    /// <para>
    /// Versions 5, 7 and 9 are written for every map: the game has maps of these versions (250, 1,292 and 18 in game
    /// version 1.130.87.1020), and TS4 MorphMaker makes version 7. Versions 0 to 4, 6 and 8 are kept only: a map that
    /// was loaded with exactly that version opens, gives back its bytes, and saves with that version after an edit of
    /// its content, and it can be changed to 5, 7 or 9 and back. The writer refuses such a version for every other map,
    /// a new map included (<see cref="InvalidOperationException"/>). The game crashed on maps of version 8 in a test.
    /// DECISIONS.md D-0026 gives the rule.
    /// </para>
    /// <para>
    /// A new map (made from empty data) has version 7, the version that TS4 MorphMaker gives every map that it makes
    /// (legacy_references/TS4MorphMaker/src/DMAP.cs line 141), and the skin-tight range -0.75 and 1.5 that it gives a
    /// map whose MinCol is not below MaxCol (lines 187-191). Planned difference from legacy: s4pi leaves the version of a new map
    /// at 0 (DeformerMapResource.cs lines 40 and 64, no initial value), and TS4Tools 0.7.0 gave it 1; no game map has
    /// either, and version 7 is the most common version of the game (1,292 maps, against 250 of version 5 and 18 of version 9). <see cref="Species"/> stays
    /// <see cref="Species.Invalid"/>, because MorphMaker takes the species from its caller and gives no default.
    /// </para>
    /// </remarks>
    public uint Version { get; set; } = NewMapVersion;

    // The version and the skin-tight range of a new map (see Version).
    private const uint NewMapVersion = 7;
    private const float NewMapSkintightMinVal = -0.75f;
    private const float NewMapSkintightDelta = 1.5f;

    /// <summary>Doubled width of the deformer map.</summary>
    public uint DoubledWidth { get; set; }

    /// <summary>Height of the deformer map.</summary>
    public uint Height { get; set; }

    /// <summary>Age and gender flags for this deformer.</summary>
    public AgeGenderFlags AgeGender { get; set; }

    /// <summary>
    /// Species (S4S "Species", game data holds 1-6). Serialized from version 6. Below version 6 the reader gives
    /// <see cref="Species.Invalid"/>. The setter takes any value, and the writer refuses another value when
    /// <see cref="TypedResource.Data"/> is read (<see cref="InvalidOperationException"/>, see <see cref="Version"/>).
    /// </summary>
    public Species Species { get; set; }

    /// <summary>Physique type this deformer applies to.</summary>
    public Physiques Physique { get; set; }

    /// <summary>Whether this contains shape or normal deformations.</summary>
    public ShapeOrNormals IsShapeOrNormals { get; set; }

    /// <summary>
    /// S4S "B1". Serialized from version 9. Byte count of one pixel layer, in an uncompressed scan line and in
    /// the runs of a compressed one (verified on the game's version 9 maps, which hold 3 or 4: each uncompressed line
    /// has that length, and each compressed line fits pixels of that size only). Earlier versions always use 3: the reader gives 3.
    /// The setter takes any value, and the writer refuses another value when <see cref="TypedResource.Data"/> is read
    /// (<see cref="InvalidOperationException"/>, see <see cref="Version"/>).
    /// </summary>
    public byte B1 { get; set; } = 3;

    /// <summary>
    /// S4S "B2" (meaning unknown, 0 in all game data). Serialized from version 9. Below version 9 the reader gives 0.
    /// The setter takes any value, and the writer refuses another value when <see cref="TypedResource.Data"/> is read
    /// (see <see cref="Version"/>).
    /// </summary>
    public byte B2 { get; set; }

    /// <summary>
    /// S4S "B3" (meaning unknown, 2 in all game data). Serialized from version 9. Below version 9 the reader gives 0.
    /// The setter takes any value, and the writer refuses another value when <see cref="TypedResource.Data"/> is read
    /// (see <see cref="Version"/>).
    /// </summary>
    public byte B3 { get; set; }

    /// <summary>Minimum column index.</summary>
    public uint MinCol { get; set; }

    /// <summary>Maximum column index.</summary>
    public uint MaxCol { get; set; }

    /// <summary>Minimum row index.</summary>
    public uint MinRow { get; set; }

    /// <summary>Maximum row index.</summary>
    public uint MaxRow { get; set; }

    /// <summary>Robe channel presence flag.</summary>
    /// <remarks>
    /// The game and TS4 MorphMaker have the values 0 (<see cref="RobeChannel.Present"/>), 1
    /// (<see cref="RobeChannel.Dropped"/>) and 2 (<see cref="RobeChannel.IsCopy"/>) only. The setter takes any value. A
    /// value of 3 or more is kept only: the writer refuses it (<see cref="InvalidOperationException"/>) unless the map
    /// was loaded with exactly that value (DECISIONS.md D-0026).
    /// </remarks>
    public RobeChannel HasRobeChannel { get; set; }

    /// <summary>
    /// S4S "SkintightMinVal", the value that the file stores. Serialized from version 7. Below version 7 the reader
    /// gives 0. A new map has -0.75 (see <see cref="Version"/>). The setter takes any value, and the writer refuses another value (also -0) when
    /// <see cref="TypedResource.Data"/> is read (see <see cref="Version"/>). To turn a pixel into a delta, use
    /// <see cref="EffectiveSkintightMinVal"/>, which also covers a map before version 7.
    /// </summary>
    public float SkintightMinVal { get; set; } = NewMapSkintightMinVal;

    /// <summary>
    /// S4S "SkintightDelta", the value that the file stores. Serialized from version 7. Below version 7 the reader
    /// gives 0. A new map has 1.5 (see <see cref="Version"/>). The setter takes any value, and the writer refuses another value (also -0) when
    /// <see cref="TypedResource.Data"/> is read (see <see cref="Version"/>). To turn a pixel into a delta, use
    /// <see cref="EffectiveSkintightDelta"/>, which also covers a map before version 7.
    /// </summary>
    public float SkintightDelta { get; set; } = NewMapSkintightDelta;

    private float? _robeMinVal;
    private float? _robeDelta;

    /// <summary>
    /// S4S "RobeMinVal". Serialized from version 7 when <see cref="HasRobeChannel"/> is <see cref="RobeChannel.Present"/>.
    /// </summary>
    /// <remarks>
    /// Until a value is stored or set, this is <see cref="SkintightMinVal"/>. A file of version 7 or later holds the
    /// robe range only when the robe channel is present. For any other file the robe range is the skin-tight range, as
    /// in MorphMaker (legacy_references/TS4MorphMaker/src/DMAP.cs lines 102-106 and 197-201). Because the value
    /// follows the skin-tight range until it is set, a robe channel that is switched on later (for example by
    /// <see cref="DeformerMapImageConverter.ImportFromImage"/>) gets a valid range and not 0. The writer drops a robe
    /// range that the file does not hold (version below 7, or a robe channel that is not present) without notice,
    /// so that an import that switches the robe channel off can save. DECISIONS.md D-0025 lists this case.
    /// </remarks>
    public float RobeMinVal
    {
        get => _robeMinVal ?? SkintightMinVal;
        set => _robeMinVal = value;
    }

    /// <summary>
    /// S4S "RobeDelta". Serialized from version 7 when <see cref="HasRobeChannel"/> is <see cref="RobeChannel.Present"/>.
    /// Until a value is stored or set, this is <see cref="SkintightDelta"/>. See <see cref="RobeMinVal"/>.
    /// </summary>
    public float RobeDelta
    {
        get => _robeDelta ?? SkintightDelta;
        set => _robeDelta = value;
    }

    // The ranges that TS4 MorphMaker uses to turn a pixel into a delta (legacy_references/TS4MorphMaker/src/DMAP.cs
    // lines 57-60, used by ToMorphMap at lines 925-930: delta = pixel * delta / 255 + min, with 0x80 for no delta).
    // From version 7 they are the ranges of the file. Before version 7 the file holds no ranges, and MorphMaker
    // assumes -0.2 and 0.4 for a shape map (ShapeOrNormals 0, its SHAPE_DEFORMER) and -0.75 and 1.5 for any other
    // value (its NORMALS_DEFORMER is 1). s4pi has no counterpart: it neither reads the ranges nor decodes deltas.
    private const float AssumedShapeMinVal = -0.2f;
    private const float AssumedShapeDelta = 0.4f;
    private const float AssumedNormalsMinVal = -0.75f;
    private const float AssumedNormalsDelta = 1.5f;

    /// <summary>
    /// The skin-tight minimum that a pixel decodes with, as TS4 MorphMaker gives it (DMAP.cs line 57):
    /// <see cref="SkintightMinVal"/> from version 7, else -0.2 for a shape map and -0.75 for a normals map.
    /// </summary>
    /// <remarks>
    /// Read-only: it is computed from <see cref="Version"/>, <see cref="IsShapeOrNormals"/> and the stored range, and
    /// the file does not store it before version 7. A pixel value p (other than 0x80, which is no delta) gives the
    /// delta <c>p * EffectiveSkintightDelta / 255 + EffectiveSkintightMinVal</c> (DMAP.cs lines 925-927).
    /// </remarks>
    public float EffectiveSkintightMinVal => Version >= VersionRanges
        ? SkintightMinVal
        : IsShapeOrNormals == ShapeOrNormals.Shape ? AssumedShapeMinVal : AssumedNormalsMinVal;

    /// <summary>
    /// The skin-tight delta range that a pixel decodes with, as TS4 MorphMaker gives it (DMAP.cs line 58):
    /// <see cref="SkintightDelta"/> from version 7, else 0.4 for a shape map and 1.5 for a normals map. Read-only, see
    /// <see cref="EffectiveSkintightMinVal"/>.
    /// </summary>
    public float EffectiveSkintightDelta => Version >= VersionRanges
        ? SkintightDelta
        : IsShapeOrNormals == ShapeOrNormals.Shape ? AssumedShapeDelta : AssumedNormalsDelta;

    /// <summary>
    /// The robe minimum that a pixel of the robe layer decodes with, as TS4 MorphMaker gives it (DMAP.cs line 59):
    /// from version 7 <see cref="RobeMinVal"/> when the file stores a robe range (<see cref="HasRobeChannel"/> is
    /// <see cref="RobeChannel.Present"/>) and <see cref="SkintightMinVal"/> when it does not, else -0.2 for a shape map
    /// and -0.75 for a normals map. Read-only, see <see cref="EffectiveSkintightMinVal"/>.
    /// </summary>
    /// <remarks>
    /// Without a stored robe range MorphMaker's reader sets its robe range to the skin-tight range (DMAP.cs lines
    /// 102-106), so this gives the value that MorphMaker reads from the data that this map writes. A
    /// <see cref="RobeMinVal"/> that was set while the robe channel is not present is not written, so it does not
    /// count here.
    /// </remarks>
    public float EffectiveRobeMinVal => Version >= VersionRanges
        ? HasRobeRange ? RobeMinVal : SkintightMinVal
        : IsShapeOrNormals == ShapeOrNormals.Shape ? AssumedShapeMinVal : AssumedNormalsMinVal;

    /// <summary>
    /// The robe delta range that a pixel of the robe layer decodes with, as TS4 MorphMaker gives it (DMAP.cs line
    /// 60): from version 7 <see cref="RobeDelta"/> when the file stores a robe range and <see cref="SkintightDelta"/>
    /// when it does not, else 0.4 for a shape map and 1.5 for a normals map. Read-only, see
    /// <see cref="EffectiveRobeMinVal"/>.
    /// </summary>
    public float EffectiveRobeDelta => Version >= VersionRanges
        ? HasRobeRange ? RobeDelta : SkintightDelta
        : IsShapeOrNormals == ShapeOrNormals.Shape ? AssumedShapeDelta : AssumedNormalsDelta;

    /// <summary>Byte count of one pixel layer of a scan line, uncompressed or compressed: <see cref="B1"/> from version 9, otherwise 3.</summary>
    public int BytesPerLayer => Version >= VersionLayerBytes ? B1 : 3;

    /// <summary>Array of scan lines containing pixel data.</summary>
    public List<ScanLine> ScanLines { get; set; } = [];

    // The values of the form selectors that the reader gave at load, for the kept-only checks of the writer
    // (CheckKeptOnlyForms and the line checks in Serialize). A new map (empty data) has none: no version, no robe
    // channel, no line values.
    private uint? _loadedVersion;
    private RobeChannel? _loadedHasRobeChannel;
    // True when the map was loaded with a version below 7 and at least one empty line.
    private bool _loadedEmptyLineBelowRanges;
    // The OtherFlag values (3 to 255) and the line RobeChannel values of 3 or more of the loaded lines.
    private readonly HashSet<byte> _loadedOtherFlags = [];
    private readonly HashSet<byte> _loadedLineRobeChannels = [];

    /// <inheritdoc/>
    public DeformerMapResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    private bool HasRobeRange => Version >= VersionRanges && HasRobeChannel == RobeChannel.Present;

    // Legacy header (39 bytes) plus Species (v6), the skin-tight range (v7), the robe range (v7, robe present)
    // and B1-B3 (v9).
    private int HeaderSize =>
        LegacyHeaderSize
        + (Version >= VersionSpecies ? 4 : 0)
        + (Version >= VersionRanges ? 8 : 0)
        + (HasRobeRange ? 8 : 0)
        + (Version >= VersionLayerBytes ? 3 : 0);

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        _loadedVersion = null;
        _loadedHasRobeChannel = null;
        _loadedEmptyLineBelowRanges = false;
        _loadedOtherFlags.Clear();
        _loadedLineRobeChannels.Clear();
        if (data.IsEmpty)
        {
            return;
        }

        if (data.Length < LegacyHeaderSize) // Minimum header size
            throw new InvalidDataException($"DeformerMapResource data too short: {data.Length} bytes");

        // Source: DeformerMapResource.cs lines 71-82 (legacy fields); version 6 to 9 additions per the class remarks
        // (MorphMaker DMAP.cs lines 81-108 for versions 6 to 8).
        int offset = 0;
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        if (!IsSupportedVersion(Version))
            throw new UnsupportedResourceVersionException("DMAP", Version, MaxSupportedVersion);
        _loadedVersion = Version;

        // Shortest header for this version (the robe range is checked once the robe byte is known).
        int minHeader = LegacyHeaderSize
            + (Version >= VersionSpecies ? 4 : 0)
            + (Version >= VersionRanges ? 8 : 0)
            + (Version >= VersionLayerBytes ? 3 : 0);
        if (data.Length < minHeader)
            throw new InvalidDataException($"DeformerMapResource version {Version} data too short: {data.Length} bytes");

        DoubledWidth = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        Height = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        AgeGender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        if (Version >= VersionSpecies)
        {
            Species = (Species)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        Physique = (Physiques)data[offset++];
        IsShapeOrNormals = (ShapeOrNormals)data[offset++];
        if (Version >= VersionLayerBytes)
        {
            B1 = data[offset++];
            B2 = data[offset++];
            B3 = data[offset++];
            if (B1 == 0)
                throw new InvalidDataException("DeformerMapResource bytes per layer (B1) is zero");
        }

        MinCol = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        MaxCol = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        MinRow = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        MaxRow = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        HasRobeChannel = (RobeChannel)data[offset++];
        _loadedHasRobeChannel = HasRobeChannel;

        if (Version >= VersionRanges)
        {
            SkintightMinVal = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;
            SkintightDelta = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;
            if (HasRobeRange)
            {
                if (offset + 8 + 4 > data.Length)
                    throw new InvalidDataException("Unexpected end of data while parsing the deformer map robe range");
                RobeMinVal = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
                RobeDelta = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
            }
        }
        else
        {
            // The file holds no range: the stored properties are 0, not the range of a new map.
            SkintightMinVal = 0;
            SkintightDelta = 0;
        }

        int totalBytes = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        ScanLines.Clear();

        // Planned difference from legacy: neither s4pi (DeformerMapResource.cs lines 82-96) nor TS4 MorphMaker (DMAP.cs
        // lines 108-122) checks the end of the data, so bytes after the last scan line are read past and lost on save.
        // This reader refuses them in both paths, as the SMOD, RIG, NameMap and sculpt readers refuse bytes after their
        // last field, so that no byte is lost without notice. A map with no scan lines holds nothing after this field:
        // the s4pi writer stores 0 here only for an empty scan-line array and then writes nothing (lines 114-119), and
        // the game maps with no scan lines (50 of version 7) end here. No game map has bytes after its last scan line,
        // and none of the sample mod maps that this reader accepts has them (a scan of December 2026 reads them all
        // with this check and gives back all their bytes).
        if (totalBytes == 0)
        {
            ExpectEnd(data, offset, "the header (the map has no scan lines)");
            return;
        }

        // Planned difference from legacy: s4pi (DeformerMapResource.cs lines 89-90) and TS4 MorphMaker (DMAP.cs lines
        // 115-116) compute the width and the row count in 32 bits, so a range whose maximum is below its minimum wraps
        // around (MinRow 0xFFFFFFFF and MaxRow 0 gives 2 rows). This reader computes in 64 bits and refuses a reversed
        // range, with the same rules as the writer (CheckRanges), so that every map that it reads can be written
        // again. No game or sample mod map has a reversed range: a scan of December 2026 reads every game map, and the
        // one sample mod map that this reader refuses has a normal range (it is refused for a damaged scan line).
        var fault = CheckRanges(MinCol, MaxCol, MinRow, MaxRow, out long width, out long numScanLines);
        switch (fault)
        {
            case RangeFault.ReversedRows:
                throw new InvalidDataException($"DeformerMapResource MaxRow {MaxRow} is below MinRow {MinRow}");
            case RangeFault.TooManyRows:
                throw new InvalidDataException($"Too many scan lines: {numScanLines}");
            case RangeFault.ReversedColumns:
                throw new InvalidDataException($"DeformerMapResource MaxCol {MaxCol} is below MinCol {MinCol}");
            case RangeFault.TooWide:
                throw new InvalidDataException($"Invalid width: {width}");
        }

        // From version 7 the flag 2 is always the empty line of 3 bytes. In version 7 and 9 a scan line has the flag
        // 0, 1 or 2: the game data of these versions shows only these flags, and the reader refuses another flag, as
        // in TS4Tools 0.7.0 (the class remarks state this planned difference from MorphMaker). Version 8 has the
        // header of version 7, as MorphMaker gives it, and the empty line of version 7. MorphMaker does not take
        // the stored size of an empty line, which the writer computes again, so a version 8 line with flag 2 and a
        // size other than 3 is refused: a save would change it. No map of version 8 is known and
        // TS4Tools 0.7.0 did not read the version, so no game data and no earlier check decides a flag of 3 or
        // more there: it is read as MorphMaker reads it in every version (ScanLine.OtherFlag). Version 6 keeps the
        // rules before version 7, where the stored size tells an empty line from a compressed line with flag 2 (see
        // ScanLine.Parse): MorphMaker reads flag 2 as NoData in version 6 too (DMAP.cs lines 344-349), which is the
        // empty line of 3 bytes, and its code holds no other rule for version 6.
        bool allowEmpty = Version >= VersionRanges;
        bool refuseOtherFlag = RefusesOtherFlag(Version);
        int bytesPerLayer = BytesPerLayer;
        for (int i = 0; i < numScanLines; i++)
        {
            ScanLine scanLine;
            try
            {
                scanLine = ScanLine.Parse(data, ref offset, (int)width, bytesPerLayer, allowEmpty, refuseOtherFlag);
            }
            catch (InvalidDataException ex)
            {
                // The map has up to 8,192 lines, so the message names the 0-based line, as the writer does.
                throw new InvalidDataException($"DMAP scan line {i}: {ex.Message}", ex);
            }
            ScanLines.Add(scanLine);
            if (scanLine.IsEmpty)
            {
                _loadedEmptyLineBelowRanges |= Version < VersionRanges;
            }
            else
            {
                if (scanLine.OtherFlag != 0)
                    _loadedOtherFlags.Add(scanLine.OtherFlag);
                if ((byte)scanLine.RobeChannel > (byte)RobeChannel.IsCopy)
                    _loadedLineRobeChannels.Add((byte)scanLine.RobeChannel);
            }
        }
        ExpectEnd(data, offset, "the last scan line");
    }

    private enum RangeFault
    {
        None,
        ReversedRows,
        TooManyRows,
        ReversedColumns,
        TooWide,
    }

    // The range rules that the reader and the writer share. The row count and the width are computed in 64 bits, so
    // no range wraps around. The reader and the writer each turn a fault into their own exception and message.
    private static RangeFault CheckRanges(uint minCol, uint maxCol, uint minRow, uint maxRow, out long width, out long rows)
    {
        width = (long)maxCol - minCol + 1;
        rows = (long)maxRow - minRow + 1;
        if (maxRow < minRow)
            return RangeFault.ReversedRows;
        if (rows > MaxScanLines)
            return RangeFault.TooManyRows;
        if (maxCol < minCol)
            return RangeFault.ReversedColumns;
        if (width > MaxWidth)
            return RangeFault.TooWide;
        return RangeFault.None;
    }

    private static void ExpectEnd(ReadOnlySpan<byte> data, int offset, string after)
    {
        if (offset != data.Length)
            throw new InvalidDataException(
                $"DeformerMapResource has {data.Length - offset} bytes after {after}, at offset {offset}");
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (!IsSupportedVersion(Version))
            throw new InvalidOperationException(
                $"DMAP version 0x{Version:X} has no known layout and cannot be written. Set Version to {WritableVersions(_ => true)}.");

        CheckKeptOnlyForms();
        CheckFieldsThatTheVersionDoesNotStore();

        // Planned difference from legacy: the s4pi writer (DeformerMapResource.cs line 114) replaces a null scan-line
        // array with an empty one and writes a map with no scan lines, so a property that was cleared by mistake drops
        // every line without notice. This writer refuses a null list or a null line and names the property to set.
        if (ScanLines is null)
            throw new InvalidOperationException("DMAP ScanLines is null. Set it to a list of scan lines.");
        // Every version stores an empty line (3 bytes, flag 2). Before version 7 the reader takes it from its stored
        // size (see the remarks of ScanLine). A line with OtherFlag (a flag of 3 or more, 4 bytes) is stored in every
        // version but 7 and 9, where the reader refuses such a flag.
        //
        // Planned difference from legacy: three forms of a line are kept only (DECISIONS.md D-0026), because no game
        // map has them and TS4 MorphMaker makes none of them by itself. MorphMaker copies a line with a flag of 3 or
        // more from a loaded map and never makes one (legacy_references/TS4MorphMaker/src/DMAP.cs lines 341-376 and
        // 428-445). It makes an empty line only in Compress (lines 727-732), for a map of version 7 (line 141). It
        // gives a line only the robe channels 0, 1 and 2 (lines 224-237). s4pi reads no empty line and no OtherFlag
        // line, and writes the robe byte as it is (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/
        // DeformerMapResource.cs lines 249-267). The game has empty lines only in maps of version 7 (89,199) and 9
        // (503), and lines with the robe channels 0, 1 and 2 only. So this writer refuses, unless the map was loaded
        // with that form: an OtherFlag value that no loaded line had, an empty line below version 7 when the map was
        // not loaded below version 7 with an empty line, and a robe channel of 3 or more that no loaded line had. An
        // unedited map gives back its bytes, and an edit cannot put a map into such a form.
        for (int i = 0; i < ScanLines.Count; i++)
        {
            var line = ScanLines[i]
                ?? throw new InvalidOperationException($"DMAP scan line {i} is null. Remove it or set a scan line.");
            // OtherFlag 1 and 2 are refused in every version by ValidateForWrite below, with their own way out.
            if (line.OtherFlag >= 3 && !_loadedOtherFlags.Contains(line.OtherFlag))
                throw new InvalidOperationException(
                    $"DMAP scan line {i}: OtherFlag is {line.OtherFlag}. The game has no map with such a line, and TS4 MorphMaker makes lines with the flags 0, 1 and 2 only. OtherFlag {line.OtherFlag} is written only for a map that was loaded with a line of that value. Set OtherFlag to 0, and give the line the fields of its kind.");
            if (line.OtherFlag >= 3 && RefusesOtherFlag(Version))
            {
                string versions = WritableVersions(v => !RefusesOtherFlag(v));
                throw new InvalidOperationException(
                    $"DMAP scan line {i}: OtherFlag is {line.OtherFlag}, but in version 7 and 9 the flag of a line is 0, 1 or 2, and version {Version} cannot store it. Set OtherFlag to 0 (and give the line the fields of its kind), or set Version to {versions}.");
            }
            if (line.IsEmpty && Version < VersionRanges && !_loadedEmptyLineBelowRanges)
                throw new InvalidOperationException(
                    $"DMAP scan line {i}: IsEmpty is true in a map of version {Version}. The game has empty lines only in maps of version 7 and 9, and TS4 MorphMaker makes them only in maps of version 7. An empty line below version 7 is written only for a map that was loaded below version 7 with an empty line. Set Version to {WritableVersions(v => v >= VersionRanges)}, or set IsEmpty to false and give the line the fields of its kind.");
            // An empty line stores no robe byte, so its RobeChannel is not checked.
            if (!line.IsEmpty && (byte)line.RobeChannel > (byte)RobeChannel.IsCopy
                && !_loadedLineRobeChannels.Contains((byte)line.RobeChannel))
                throw new InvalidOperationException(
                    $"DMAP scan line {i}: RobeChannel is {(byte)line.RobeChannel}. The game has lines with the robe channels 0 (Present), 1 (Dropped) and 2 (IsCopy), and TS4 MorphMaker makes the same three. RobeChannel {(byte)line.RobeChannel} is written only for a map that was loaded with a line of that value. Set RobeChannel to Present, Dropped or IsCopy.");
            string? nullArray = line.UncompressedPixels is null ? nameof(ScanLine.UncompressedPixels)
                : line.PixelPosIndexes is null ? nameof(ScanLine.PixelPosIndexes)
                : line.DataPosIndexes is null ? nameof(ScanLine.DataPosIndexes)
                : line.RleArrayOfPixels is null ? nameof(ScanLine.RleArrayOfPixels)
                : null;
            if (nullArray is not null)
                throw new InvalidOperationException(
                    $"DMAP scan line {i}: {nullArray} is null. Set it to an empty array.");
        }

        // The checks below refuse every input that the reader refuses, so what is written can be read back. The range
        // rules are the ones of the reader (CheckRanges). B1 is the bytes per pixel layer from version 9, and every
        // uncompressed line must hold exactly width * layers * BytesPerLayer bytes (a line encoded for another B1 or
        // version would shift every line after it).
        //
        // Planned difference from legacy: the s4pi writer (DeformerMapResource.cs lines 99-121) writes the state as
        // it is: a row range that does not give the number of scan lines, a reversed range or a width that its own
        // reader cannot read, and lines that do not fit the width. A reader then refuses such a file, or reads other
        // content from it: s4pi drops the scan lines after the row range, and it reads a reversed range that wraps
        // around. This writer refuses each such state with a message that names the property to change.
        if (Version >= VersionLayerBytes && B1 == 0)
            throw new InvalidOperationException(
                "DMAP bytes per layer (B1) is zero and cannot be written. Set B1 to the bytes per layer of the scan lines (3 or 4 in the game data).");
        // With no scan lines the writer stores 0 in the size field, and the reader then ignores the ranges.
        if (ScanLines.Count > 0)
        {
            // The line count comes first, because no row range can make more lines than this readable.
            if (ScanLines.Count > MaxScanLines)
                throw new InvalidOperationException(
                    $"DMAP has {ScanLines.Count} scan lines but the file can hold at most {MaxScanLines}. Remove scan lines.");
            var fault = CheckRanges(MinCol, MaxCol, MinRow, MaxRow, out long width, out long rows);
            // A reversed row range gives 0 or fewer rows, so this also catches it.
            if (rows != ScanLines.Count)
            {
                string problem = fault is RangeFault.ReversedRows
                    ? $"MaxRow {MaxRow} is below MinRow {MinRow}"
                    : $"MinRow {MinRow} to MaxRow {MaxRow} gives {rows} {(rows == 1 ? "row" : "rows")}";
                throw new InvalidOperationException(
                    $"DMAP has {ScanLines.Count} scan lines but {problem}. {RowRemedy(ScanLines.Count, fault, rows)}");
            }
            if (fault is RangeFault.ReversedColumns)
                throw new InvalidOperationException(
                    $"DMAP MaxCol {MaxCol} is below MinCol {MinCol}. Set MaxCol to MinCol or higher.");
            if (fault is RangeFault.TooWide)
                throw new InvalidOperationException(
                    $"DMAP MinCol {MinCol} to MaxCol {MaxCol} gives a width of {width} but the file can hold at most {MaxWidth}. Lower MaxCol.");

            int bytesPerLayer = BytesPerLayer;
            // Two passes over the lines. The first refuses a line whose needed length is above the 65,535 bytes of the
            // size field, wherever it is in the map: apart from the RobeChannel of that line, its ways out change the
            // width or B1, which changes the length that every line needs. The second refuses a line of the wrong
            // length, and it names an array length. In one pass, the user would give arrays to the lines before a
            // line that cannot fit, and then learn that B1 must change and that each of those arrays is wrong again.
            // For the same reason the first pass takes a line with 2 layers before a line with 1 layer: a width or a
            // B1 that fits the line that needs the most bytes fits every line.
            bool twoLayerLineCannotFit = (width * 2 * bytesPerLayer) + 4 > ushort.MaxValue
                && ScanLines.Exists(l => !l.IsEmpty && !l.IsCompressed && l.OtherFlag == 0 && l.RobeChannel == RobeChannel.Present);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < ScanLines.Count; i++)
                {
                    var line = ScanLines[i];
                    if (line.IsEmpty || line.IsCompressed || line.OtherFlag != 0)
                        continue;
                    bool robe = line.RobeChannel == RobeChannel.Present;
                    long expected = width * (robe ? 2 : 1) * bytesPerLayer;
                    bool tooLarge = expected + 4 > ushort.MaxValue;
                    if (pass == 0 ? !tooLarge || (!robe && twoLayerLineCannotFit) : line.UncompressedPixels.Length == expected)
                        continue;

                    // DeformerMapImageConverter converts only 3-byte layers, and 0x80 means no delta in that layout.
                    string layers = robe ? "2 layers (RobeChannel Present)" : "1 layer";
                    // The message has one of two heads and one list of ways out, in this order. Each way that it names
                    // leads to a write, and the ways that keep the pixel data come first.
                    // - B1, from version 9 only (below it B1 is not stored), and only when every uncompressed line of
                    //   the map holds that many bytes per layer. B1 applies to all lines, so a value taken from one
                    //   line alone can make the next line fail and send the user back and forth between two values.
                    //   B1 is also the pixel size in the runs of a compressed line (in the game data every compressed
                    //   line of a B1 = 3 map fits 3-byte pixels only, and of a B1 = 4 map 4-byte pixels only). The
                    //   writer does not decode the runs, so with a compressed line in the map the message states that
                    //   condition and does not say that no byte changes meaning.
                    // - RobeChannel, when the line holds the bytes of the other layer count at the current B1 (the
                    //   usual cause is an edit of RobeChannel alone) and fits the size field. Dropped and IsCopy both
                    //   store 1 layer, and the bytes do not show which of them the line had, so the message names both.
                    //   When B1 and RobeChannel both fit, the message names both, because the lengths do not show
                    //   which of the two values the user changed.
                    // - An array of the length that the line needs. That length must fit the 65,535 bytes of the size
                    //   field (4 bytes of header and the pixels). When it does not, no array can be right: the head
                    //   says so, and the last way names the values that give the length in place of an array.
                    int heldByAllLines = Version >= VersionLayerBytes ? LayerBytesThatAllLinesHold(width) : 0;
                    long otherLayerCountLength = width * (robe ? 1 : 2) * bytesPerLayer;
                    string lastWay = tooLarge
                        ? $"lower the width (MaxCol - MinCol + 1){(Version >= VersionLayerBytes ? " or B1" : "")}, and give UncompressedPixels the length that the line then needs"
                        : bytesPerLayer == 3
                            ? $"set UncompressedPixels to an array of {expected} bytes (0x80 in each byte is no delta), or build the scan lines again from an image with DeformerMapImageConverter.ImportFromImage"
                            : $"set UncompressedPixels to an array of {expected} bytes";
                    string robeWay = line.UncompressedPixels.Length == otherLayerCountLength
                        && otherLayerCountLength + 4 <= ushort.MaxValue
                        ? $"set RobeChannel of the line to {(robe ? "Dropped or IsCopy (the line holds 1 layer, and IsCopy gives the robe the skin-tight layer)" : "Present (the line holds 2 layers)")}, which changes no byte, or "
                        : "";
                    string otherWays = robeWay + lastWay;
                    string ways = heldByAllLines == 0
                        ? $"{char.ToUpperInvariant(otherWays[0])}{otherWays[1..]}."
                        : !ScanLines.Exists(l => l.IsCompressed && !l.IsEmpty)
                            ? $"Set B1 to {heldByAllLines}, the bytes per layer that every uncompressed line of the map holds (no byte changes), or {otherWays}."
                            : $"If the compressed lines of the map hold pixels of {heldByAllLines} bytes per layer too (ScanLine.RleArrayOfPixels gives the layout of a run), set B1 to {heldByAllLines}, the bytes per layer that every uncompressed line of the map holds (B1 is the pixel size of every line, and the writer does not check the compressed lines). Otherwise, {otherWays}.";
                    string head = tooLarge
                        ? $"{width} pixels x {layers} x {bytesPerLayer} bytes per layer give a line of {expected + 4} bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds {line.UncompressedPixels.Length} bytes)"
                        : $"UncompressedPixels holds {line.UncompressedPixels.Length} bytes but the line needs {expected}: {width} pixels x {layers} x {bytesPerLayer} bytes per layer (version 0x{Version:X})";
                    throw new InvalidOperationException($"DMAP scan line {i}: {head}. {ways}");
                }
            }
        }

        for (int i = 0; i < ScanLines.Count; i++)
            ScanLines[i].ValidateForWrite(i);

        int headerSize = HeaderSize;
        int size = GetSerializedSize(headerSize);
        var buffer = new byte[size];
        var span = buffer.AsSpan();

        int offset = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Version);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], DoubledWidth);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Height);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)AgeGender);
        offset += 4;
        if (Version >= VersionSpecies)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)Species);
            offset += 4;
        }

        span[offset++] = (byte)Physique;
        span[offset++] = (byte)IsShapeOrNormals;
        if (Version >= VersionLayerBytes)
        {
            span[offset++] = B1;
            span[offset++] = B2;
            span[offset++] = B3;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], MinCol);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], MaxCol);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], MinRow);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], MaxRow);
        offset += 4;
        span[offset++] = (byte)HasRobeChannel;
        if (Version >= VersionRanges)
        {
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], SkintightMinVal);
            offset += 4;
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], SkintightDelta);
            offset += 4;
            if (HasRobeRange)
            {
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], RobeMinVal);
                offset += 4;
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], RobeDelta);
                offset += 4;
            }
        }

        // The field read as "totalBytes" (DeformerMapResource.cs line 82) is the byte size of the scan-line
        // data that follows: every real game deformer map (versions 5, 7 and 9) stores the remaining byte count
        // here. Legacy reads it only as a zero/non-zero flag (lines 83-96) but writes scanLines.Length (line 115),
        // so legacy does not round-trip game files. Writing the byte size is equally valid for the legacy reader
        // (zero iff there are no scan lines) and reproduces the game data byte for byte. TS4 MorphMaker writes the
        // byte size too (DMAP.cs lines 281-286).
        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], size - headerSize);
        offset += 4;

        foreach (var scanLine in ScanLines)
        {
            scanLine.Serialize(span, ref offset);
        }

        return buffer;
    }

    /// <summary>
    /// Gives the bytes per layer that every uncompressed line holds for the given width, or 0 when the lines hold no
    /// common whole value from 1 to 255. The caller offers the result as a value for <see cref="B1"/>, so 0 also
    /// stands for a map with a line that the file cannot store (more than 65,535 bytes with its 4-byte header).
    /// Legacy has no counterpart: the s4pi writer makes no length check (DeformerMapResource.cs lines 99-121).
    /// </summary>
    private int LayerBytesThatAllLinesHold(long width)
    {
        long common = 0;
        foreach (var line in ScanLines)
        {
            if (line.IsEmpty || line.IsCompressed || line.OtherFlag != 0)
                continue;
            long perLayer = width * (line.RobeChannel == RobeChannel.Present ? 2 : 1);
            long length = line.UncompressedPixels.Length;
            long held = length / perLayer;
            if (length % perLayer != 0 || held is < 1 or > 255 || (common != 0 && held != common)
                || length + 4 > ushort.MaxValue)
                return 0;
            common = held;
        }

        return (int)common;
    }

    // Versions 7 and 9 refuse a scan line with a flag of 3 or more (see the class remarks). Every other version
    // stores it as a line with OtherFlag.
    private static bool RefusesOtherFlag(uint version) => version is VersionRanges or VersionLayerBytes;

    // The versions that the game has (5, 7 and 9, in game version 1.130.87.1020). TS4 MorphMaker makes version 7
    // (legacy_references/TS4MorphMaker/src/DMAP.cs line 141). Every other version with a layout is kept only.
    private static bool IsKeptOnlyVersion(uint version) =>
        version <= MaxSupportedVersion && version is not (LegacyMaxVersion or VersionRanges or VersionLayerBytes);

    // The versions that this map can be written with and that pass the filter, in ascending order and joined as in
    // "5, 7 or 9": 5, 7 and 9, and the version that the map was loaded with when it is kept only. The messages of
    // the writer name these versions as a way out, so that no way out leads to a kept-only refusal.
    private string WritableVersions(Func<uint, bool> filter)
    {
        var versions = new List<uint>();
        for (uint v = 0; v <= MaxSupportedVersion; v++)
        {
            if ((!IsKeptOnlyVersion(v) || v == _loadedVersion) && filter(v))
                versions.Add(v);
        }

        return versions.Count == 1
            ? versions[0].ToString(CultureInfo.InvariantCulture)
            : $"{string.Join(", ", versions.Take(versions.Count - 1))} or {versions[^1]}";
    }

    // Planned difference from legacy: s4pi writes any version and any robe-channel byte that the properties hold
    // (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 99-121), and TS4
    // MorphMaker writes back the version and the robe channel that it read (legacy_references/TS4MorphMaker/src/DMAP.cs
    // lines 80-92 and 256-268) but makes only version 7 maps (line 141) with the robe channels 0, 1 and 2 (MakeDMAP.cs
    // lines 534-540). The game has maps of version 5, 7 and 9 and the robe channels 0, 1 and 2 only, and it crashed on
    // maps of version 8 in a test (game version 1.130.87.1220, the files differed from the version 7 files of the game
    // in the version number only). This writer refuses a version of 0 to 4, 6 or 8 and a robe channel of 3 or more
    // unless the map was loaded with exactly that value, so that an unedited map still gives back its bytes and no
    // edit puts a map into a form that neither the game nor MorphMaker writes (DECISIONS.md D-0026). The setters stay
    // open and the refusal comes here, as for the other checks of this writer (DECISIONS.md D-0025).
    private void CheckKeptOnlyForms()
    {
        if (IsKeptOnlyVersion(Version) && Version != _loadedVersion)
            throw new InvalidOperationException(
                $"DMAP: Version is {Version}. The game has maps of version 5, 7 and 9, and TS4 MorphMaker makes version 7. Version {Version} is written only for a map that was loaded with it{(Version == 8 ? " (the game crashed on such maps in a test)" : "")}. Set Version to 5, 7 or 9.");

        if ((byte)HasRobeChannel > (byte)RobeChannel.IsCopy && HasRobeChannel != _loadedHasRobeChannel)
            throw new InvalidOperationException(
                $"DMAP: HasRobeChannel is {(byte)HasRobeChannel}. The game has maps with the robe channels 0 (Present), 1 (Dropped) and 2 (IsCopy), and TS4 MorphMaker makes the same three. HasRobeChannel {(byte)HasRobeChannel} is written only for a map that was loaded with it. Set HasRobeChannel to Present, Dropped or IsCopy.");
    }

    // Planned difference from legacy: s4pi has a single layout (DeformerMapResource.cs lines 67-121) with none of these
    // fields. TS4 MorphMaker writes the species from version 6 and the ranges from version 7 (DMAP.cs lines 262 and
    // 270-279) and drops them without notice for a lower version. This writer refuses a value that the version does not store and that
    // is not the value that the reader gives for that version: Species below version 6 (the reader gives
    // Species.Invalid), the skin-tight range below version 7 (the reader gives 0), and B1, B2 and B3 below version 9
    // (the reader gives 3, 0 and 0). The ranges that MorphMaker assumes before version 7 are not stored, so the check
    // compares the stored properties with 0 and not with those ranges (see EffectiveSkintightMinVal). So a
    // change of Version to a lower one cannot lose these values on save. A float is compared by its bits, because the
    // reader gives +0 and a -0 would also be lost. A map that was read from the file holds these values, so it saves
    // with no edit. The refusal comes here and not in a setter, because these were plain properties in 0.7.0
    // (DECISIONS.md D-0025 gives the reason).
    //
    // The robe range is not checked. The file holds it only from version 7 and only when HasRobeChannel is Present,
    // and the reader then gives the skin-tight range. DeformerMapImageConverter.ImportFromImage switches the robe
    // channel off when the image has no robe data, and a user can switch it off in the property grid. A refusal
    // would stop each such save of a map that held a robe range. The robe range is dropped then, as in TS4Tools 0.7.0
    // and in MorphMaker (DMAP.cs lines 274-278). DECISIONS.md D-0025 lists the case.
    private void CheckFieldsThatTheVersionDoesNotStore()
    {
        if (Version < VersionSpecies && Species != Species.Invalid)
            throw new InvalidOperationException(
                $"DMAP version {Version} does not store Species, so the value {Species} ({(uint)Species}) would be lost. Set Version to {WritableVersions(v => v >= VersionSpecies)}, or set Species to Invalid (0).");

        if (Version < VersionRanges)
        {
            string versions = WritableVersions(v => v >= VersionRanges);
            CheckZero(SkintightMinVal, nameof(SkintightMinVal), versions);
            CheckZero(SkintightDelta, nameof(SkintightDelta), versions);
        }

        if (Version < VersionLayerBytes)
        {
            if (B1 != 3)
                throw new InvalidOperationException(
                    $"DMAP version {Version} does not store B1 and uses 3 bytes per layer, so the value {B1} would be lost. Set Version to 9, or set B1 to 3 (each uncompressed line then needs 3 bytes per layer in UncompressedPixels).");
            if (B2 != 0)
                throw new InvalidOperationException(
                    $"DMAP version {Version} does not store B2, so the value {B2} would be lost. Set Version to 9, or set B2 to 0.");
            if (B3 != 0)
                throw new InvalidOperationException(
                    $"DMAP version {Version} does not store B3, so the value {B3} would be lost. Set Version to 9, or set B3 to 0.");
        }
    }

    private void CheckZero(float value, string name, string versions)
    {
        if (BitConverter.SingleToInt32Bits(value) != 0)
            throw new InvalidOperationException(
                $"DMAP version {Version} does not store {name}, so the value {value.ToString("R", CultureInfo.InvariantCulture)} would be lost. Set Version to {versions}, or set {name} to 0.");
    }

    // A step that makes the row range give lineCount rows: raise or lower MaxRow when the new value fits in 32 bits,
    // else lower MinRow below MaxRow, else start the range at row 0. When the range gives a row count that the file
    // can hold, the other way is a list of that many scan lines.
    private string RowRemedy(int lineCount, RangeFault fault, long rows)
    {
        string lines = fault is RangeFault.ReversedRows or RangeFault.TooManyRows
            ? "."
            : $", or add or remove scan lines so that ScanLines holds {rows}.";
        long maxRow = (long)MinRow + lineCount - 1;
        if (maxRow <= uint.MaxValue)
            return $"Set MaxRow to {maxRow}{lines}";
        long minRow = (long)MaxRow - lineCount + 1;
        if (minRow >= 0)
            return $"Set MinRow to {minRow}{lines}";
        return $"Set MinRow to 0 and MaxRow to {lineCount - 1}{lines}";
    }

    private int GetSerializedSize(int headerSize)
    {
        // Legacy header: version(4) + doubledWidth(4) + height(4) + ageGender(4) + physique(1) + shapeOrNormals(1)
        //         + minCol(4) + maxCol(4) + minRow(4) + maxRow(4) + robeChannel(1) + totalBytes(4) = 39,
        // plus the version 7/9 fields (see HeaderSize).
        int size = headerSize;

        foreach (var scanLine in ScanLines)
        {
            size += scanLine.GetSerializedSize();
        }

        return size;
    }
}

/// <summary>
/// Physique types for body blend deformation.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 125-138
/// </summary>
public enum Physiques : byte
{
    /// <summary>Heavy body type.</summary>
    Heavy = 0,
    /// <summary>Fit body type.</summary>
    Fit = 1,
    /// <summary>Lean body type.</summary>
    Lean = 2,
    /// <summary>Bony body type.</summary>
    Bony = 3,
    /// <summary>Pregnant body type.</summary>
    Pregnant = 4,
    /// <summary>Wide hips body type.</summary>
    HipsWide = 5,
    /// <summary>Narrow hips body type.</summary>
    HipsNarrow = 6,
    /// <summary>Wide waist body type.</summary>
    WaistWide = 7,
    /// <summary>Narrow waist body type.</summary>
    WaistNarrow = 8,
    /// <summary>Used for sculpts/modifiers, not a physique.</summary>
    Ignore = 9,
    /// <summary>Average deformation map applied for a given age.</summary>
    Average = 100
}

/// <summary>
/// Whether the deformer contains shape or normal deltas.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 140-144
/// </summary>
public enum ShapeOrNormals : byte
{
    /// <summary>Contains positional deltas.</summary>
    Shape = 0,
    /// <summary>Contains normal deltas.</summary>
    Normals = 1
}

/// <summary>
/// Robe channel presence in deformer map.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 149-154
/// </summary>
public enum RobeChannel : byte
{
    /// <summary>Robe channel is present.</summary>
    Present = 0,
    /// <summary>Robe channel is dropped.</summary>
    Dropped = 1,
    /// <summary>Robe data not present but is same as skin tight data.</summary>
    IsCopy = 2
}

/// <summary>
/// A single scan line in a deformer map, containing either compressed or uncompressed pixel data.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 156-286
/// </summary>
/// <remarks>
/// From version 7 the byte legacy reads as the "is compressed" boolean (line 222) can also be 2 (S4S reports
/// IsCompressed = 2): the line is then only the size (always 3) and that byte, with no robe-channel byte and no
/// pixel data (<see cref="IsEmpty"/>). Derived from S4S plus byte analysis, verified on every version 7 and 9 map
/// in the installed game. Uncompressed lines hold <c>bytesPerLayer</c> bytes per pixel, doubled when the robe
/// channel is present (legacy: 3 or 6, lines 225-235; version 9 maps take it from <see cref="DeformerMapResource.B1"/>).
/// <para>
/// Before version 7 (versions 0 to 6) the reading of TS4 MorphMaker comes first, and the s4pi reading is the fallback
/// for a line that the MorphMaker reading does not read to its stored size. MorphMaker casts the flag to its
/// <c>CompressionType</c> (legacy_references/TS4MorphMaker/src/DMAP.cs lines 341-376): 0 is uncompressed, 1 compressed,
/// 2 a line with no data (the size and the flag, 3 bytes), and any other value a line of the size, the flag and the
/// robe-channel byte (4 bytes) with no data. s4pi reads every flag other than 0 as a compressed line
/// (<c>ReadBoolean</c>), and a compressed line has at least 5 bytes. So the stored size decides:
/// <list type="bullet">
/// <item>Flag 2 with the stored size 3 is an empty line (<see cref="IsEmpty"/>), as MorphMaker reads it.</item>
/// <item>A flag of 3 or more with the stored size 4 is a line with no data that keeps its flag
/// (<see cref="OtherFlag"/>) and its robe-channel byte, as MorphMaker reads and writes it (lines 428-445).</item>
/// <item>Flag 2 or a flag of 3 or more with the size of a compressed line (5 bytes or more) is a compressed line, as
/// s4pi reads it, and the writer stores its flag as 1. MorphMaker would read only 3 or 4 bytes of such a line and then
/// read the rest as the next line, so its reading does not read a file with such a line.</item>
/// </list>
/// The writer stores an empty line in every version and a line with <see cref="OtherFlag"/> in every version but 7
/// and 9, so an unedited map gives back its bytes. Both forms, and a <see cref="RobeChannel"/> of 3 or more, are kept
/// only: <see cref="DeformerMapResource"/> writes an empty line below version 7, an <see cref="OtherFlag"/> line and
/// a robe channel of 3 or more only for a map that was loaded with that form (see each property). Version 8 has the rules of version 7 for the flags 0, 1 and 2, and
/// a flag of 3 or more with the stored size 4 is the same line with no data (<see cref="OtherFlag"/>). With another
/// stored size a line with flag 2 or with a flag of 3 or more is refused in version 8: MorphMaker does not take the
/// stored size of such a line, and the writer computes it again, so a save would change it. s4pi reads no map of
/// version 8, so there is no compressed line to fall back on. Versions 7 and 9 refuse a flag of 3 or more (see the
/// remarks of <see cref="DeformerMapResource"/>).
/// </para>
/// <para>
/// Each kind of line stores only its own fields. An empty line stores no <see cref="IsCompressed"/>, no
/// <see cref="RobeChannel"/> and no pixel data, a compressed line no <see cref="UncompressedPixels"/>, and an
/// uncompressed line no index arrays and no <see cref="RleArrayOfPixels"/>. The writer ignores the fields that the
/// kind of the line does not store, as s4pi does (DeformerMapResource.cs lines 249-267), and the reader gives their
/// defaults (an empty line reads with <see cref="RobeChannel.Dropped"/>). The writer does not refuse such a value: a
/// line made in code as <c>new ScanLine { IsEmpty = true }</c> has the robe channel <see cref="RobeChannel.Present"/>
/// (the value 0), and a refusal would stop that save. DECISIONS.md D-0025 lists this case.
/// </para>
/// </remarks>
public sealed class ScanLine
{
    /// <summary>Stored "is compressed" value of an empty scan line.</summary>
    private const byte EmptyFlag = 2;

    /// <summary>Stored data size of an empty scan line: its 3 header bytes.</summary>
    private const ushort EmptyLineDataSize = 3;

    /// <summary>Stored data size of a line with <see cref="OtherFlag"/>: the size, the flag and the robe byte.</summary>
    private const int OtherFlagLineDataSize = 4;

    /// <summary>Smallest stored data size of a compressed scan line: 4 header bytes and numIndexes.</summary>
    private const int MinCompressedLineDataSize = 5;

    /// <summary>Largest size of a scan line in bytes: the stored size is a 16-bit value.</summary>
    private const int MaxScanLineDataSize = ushort.MaxValue;

    /// <summary>
    /// Size of the scan line in bytes, as the file stores it: the header, the index table and the data. It is computed
    /// from the content, so it cannot be stale after an edit of <see cref="UncompressedPixels"/>, <see cref="NumIndexes"/>
    /// or <see cref="RleArrayOfPixels"/>.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: s4pi keeps the size as a field that is read and written as stored
    /// (DeformerMapResource.cs lines 158, 177, 221 and 252). A changed line then writes a size that does not match its
    /// data, and the file reads back wrong. MorphMaker computes the size from the content (legacy_references/TS4MorphMaker/src/DMAP.cs
    /// lines 406 and 797). In the game data the stored size equals the real size of every line. A value above 65,535
    /// cannot be stored: the writer refuses such a line.
    /// </remarks>
    public int ScanLineDataSize => GetSerializedSize();

    /// <summary>Whether the scan line data is RLE compressed.</summary>
    public bool IsCompressed { get; set; }

    /// <summary>
    /// Whether this is an empty scan line (stored "is compressed" value 2 and stored size 3): no robe-channel byte and
    /// no pixel data follow. When true, <see cref="IsCompressed"/> is false and <see cref="RobeChannel"/> is not
    /// stored (S4S reports it as Dropped). Every version stores it: before version 7 the reader takes the line from
    /// its stored size (see the remarks of <see cref="ScanLine"/>).
    /// </summary>
    /// <remarks>
    /// The game has empty lines only in maps of version 7 and 9, and TS4 MorphMaker makes them only in maps of version
    /// 7. Below version 7 an empty line is kept only: the writer of <see cref="DeformerMapResource"/> refuses an empty
    /// line in a map of version 0 to 6 (<see cref="InvalidOperationException"/>) unless the map was loaded with a version
    /// below 7 and at least one empty line. Such a map can then hold empty lines in any place (DECISIONS.md D-0026).
    /// The reader still reads such a line in every version.
    /// </remarks>
    public bool IsEmpty { get; set; }

    /// <summary>
    /// The stored "is compressed" value of a line whose value names no kind of line (3 to 255), or 0 for every other
    /// line. Such a line is 4 bytes: the stored size 4, this value and the <see cref="RobeChannel"/> byte, with no
    /// pixel data. Version 8 and the versions before 7 store it, as TS4 MorphMaker reads and writes it (see the remarks
    /// of <see cref="ScanLine"/>). The image of such a line is 0x80 (no delta), as for an empty line.
    /// </summary>
    /// <remarks>
    /// The writer refuses a value of 1 or 2 (set <see cref="IsCompressed"/> or <see cref="IsEmpty"/> instead), a value
    /// other than 0 together with <see cref="IsEmpty"/> or <see cref="IsCompressed"/>, and a value other than 0 in
    /// version 7 and 9, where the flag of a line is 0, 1 or 2 (<see cref="InvalidOperationException"/>).
    /// <para>
    /// No game map has such a line, and TS4 MorphMaker only copies one from a map that it read and never makes one. So
    /// a value from 3 to 255 is kept only, with this rule: the writer of <see cref="DeformerMapResource"/> refuses a line
    /// whose OtherFlag is not in the set of OtherFlag values of the lines of the loaded map. A map that was loaded with
    /// lines of the values 3 and 200 can hold lines of 3 and 200 in any place and number, and no line of another value
    /// from 3 to 255. A new map has an empty set (DECISIONS.md D-0026).
    /// </para>
    /// </remarks>
    public byte OtherFlag { get; set; }

    /// <summary>Robe channel status for this scan line.</summary>
    /// <remarks>
    /// The game and TS4 MorphMaker have the values 0 (<see cref="RobeChannel.Present"/>), 1
    /// (<see cref="RobeChannel.Dropped"/>) and 2 (<see cref="RobeChannel.IsCopy"/>) only. A value of 3 or more is kept
    /// only: the writer of <see cref="DeformerMapResource"/> refuses a line that is not empty whose value is not in the
    /// set of values of 3 or more of the lines of the loaded map (<see cref="InvalidOperationException"/>,
    /// DECISIONS.md D-0026). An empty line stores no robe byte, so its value is not checked.
    /// </remarks>
    public RobeChannel RobeChannel { get; set; }

    /// <summary>Uncompressed pixel data (only valid if not compressed).</summary>
    public byte[] UncompressedPixels { get; set; } = [];

    /// <summary>
    /// Number of index entries for RLE decoding. It must equal the length of <see cref="PixelPosIndexes"/> and of
    /// <see cref="DataPosIndexes"/> when the line is written.
    /// </summary>
    public byte NumIndexes { get; set; }

    /// <summary>Pixel position indexes for RLE decoding.</summary>
    public ushort[] PixelPosIndexes { get; set; } = [];

    /// <summary>Data position indexes for RLE decoding.</summary>
    public ushort[] DataPosIndexes { get; set; } = [];

    /// <summary>RLE compressed pixel array: the runs of the line, one after the other.</summary>
    /// <remarks>
    /// A run is 1 byte with the number of pixels that it covers, followed by the bytes of one pixel: the bytes per
    /// layer of the map (<see cref="DeformerMapResource.BytesPerLayer"/>) for each layer of the line (2 layers when
    /// <see cref="RobeChannel"/> is Present, else 1). The run lengths add up to the width of the map, and the last run
    /// ends at the end of the array. Verified on every compressed line of the version 9 maps of the game (1,347
    /// lines): each fits the bytes per layer of its map and no other size. The s4pi reader keeps the array as it is
    /// (DeformerMapResource.cs lines 236-246). Its image export decodes the runs with this layout for 3-byte layers
    /// (ToBitMap, lines 353-416), and <see cref="DeformerMapImageConverter"/> is a port of that decoder. The writer
    /// does not check the layout.
    /// </remarks>
    public byte[] RleArrayOfPixels { get; set; } = [];

    /// <summary>Width of the scan line in pixels (used for parsing).</summary>
    internal int Width { get; set; }

    /// <summary>
    /// Parses a legacy-layout scan line (3 bytes per pixel layer, the rules before version 7) from binary data.
    /// </summary>
    public static ScanLine Parse(ReadOnlySpan<byte> data, ref int offset, int width) =>
        Parse(data, ref offset, width, 3, allowEmpty: false);

    /// <summary>
    /// Parses a scan line from binary data.
    /// </summary>
    /// <param name="data">Resource data.</param>
    /// <param name="offset">Read position, advanced past the scan line.</param>
    /// <param name="width">Width of the map in pixels.</param>
    /// <param name="bytesPerLayer">Bytes per pixel layer in uncompressed lines (3 before version 9).</param>
    /// <param name="allowEmpty">
    /// True for the rules of version 7 and later: the stored "is compressed" value is 0, 1 or 2, and 2 is always an
    /// empty line. False for the rules before version 7: a value of 2 with the stored size 3 is an empty line, a value
    /// of 3 or more with the stored size 4 is a line with no data (<see cref="OtherFlag"/>), as TS4 MorphMaker reads
    /// them, and any other value than 0 is a compressed line, as s4pi reads it.
    /// </param>
    /// <remarks>
    /// With <paramref name="allowEmpty"/> true this overload refuses a value of 3 or more, the rule of version 7 and
    /// 9. <see cref="DeformerMapResource"/> reads such a line of version 8 as a line with <see cref="OtherFlag"/>.
    /// </remarks>
    public static ScanLine Parse(ReadOnlySpan<byte> data, ref int offset, int width, int bytesPerLayer, bool allowEmpty) =>
        Parse(data, ref offset, width, bytesPerLayer, allowEmpty, refuseOtherFlag: allowEmpty);

    // refuseOtherFlag: a value of 3 or more is refused (version 7 and 9). With allowEmpty true and refuseOtherFlag
    // false (version 8) such a value with the stored size 4 is a line with OtherFlag, and with another size it is
    // refused, because the writer computes the size again and a save would change it.
    internal static ScanLine Parse(
        ReadOnlySpan<byte> data, ref int offset, int width, int bytesPerLayer, bool allowEmpty, bool refuseOtherFlag)
    {
        var scanLine = new ScanLine { Width = width };

        if (offset + 3 > data.Length)
            throw new InvalidDataException("Unexpected end of data while parsing scan line header");

        int storedSize = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
        byte flag = data[offset + 2];

        if (refuseOtherFlag && flag > EmptyFlag)
            throw new InvalidDataException($"Invalid scan line compression value: {flag}");

        // Before version 7 the reading of TS4 MorphMaker comes first, and the stored size decides which reading reads
        // a line with a flag other than 0 and 1. MorphMaker casts the flag to CompressionType
        // (legacy_references/TS4MorphMaker/src/DMAP.cs lines 341-376, written back at lines 428-445): for 2 (NoData)
        // it reads no byte after the flag, and writes back the stored size that it read (lines 344 and 430; only
        // Compress makes a new NoData line, with the size 3, lines 727-732); for 3 or
        // more (neither None, RLE nor NoData) it reads the robe byte and no data, and writes back the size, the flag
        // and the robe byte. It ignores the stored size. s4pi reads the flag with ReadBoolean, so it reads every
        // such line as compressed: the robe byte, numIndexes, the index table, and then
        // scanLineDataSize - (5 + 4 * numIndexes) bytes of runs, computed in 32 bits without a sign
        // (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 220-245). A
        // compressed line therefore has at least 5 bytes, and with a smaller stored size the s4pi subtraction wraps
        // and the allocation of the runs throws.
        // - Flag 2 with the stored size 3 and a flag of 3 or more with the stored size 4: the MorphMaker reading takes
        //   exactly the stored size, and s4pi cannot read the line. This reader takes the MorphMaker reading.
        // - Flag 2 or 3 or more with the stored size of a compressed line (5 or more): the MorphMaker reading takes 3
        //   or 4 bytes and reads the rest of the line as the next line, so it does not read the file. The s4pi
        //   reading does, and this reader takes it (a compressed line, written back with the flag 1).
        // - Other sizes (0 to 2 and 4 for flag 2, 0 to 3 for a flag of 3 or more): the MorphMaker reading does not
        //   take the stored size, which the writer computes again (ScanLineDataSize), so a save would change it, and
        //   s4pi fails on them. They are refused, as the version 7 reader refuses an empty line of another size.
        // Planned difference from legacy: s4pi cannot read these two lines with no data before version 7 (its reader
        // throws), and this reader takes them, as MorphMaker does, so that such a map opens and gives back its bytes.
        // Version 8 (allowEmpty with a flag of 3 or more that is not refused): the same line of 4 bytes. A line of
        // another size is refused for the reason above: MorphMaker does not take the stored size, the writer computes
        // it again, and a save would change it. s4pi reads no map of version 8, so here no compressed line is the
        // fallback for a size of 5 or more.
        if (flag > EmptyFlag && (allowEmpty || storedSize < MinCompressedLineDataSize))
        {
            if (storedSize != OtherFlagLineDataSize)
                throw new InvalidDataException(allowEmpty
                    ? $"Scan line with compression value {flag} has data size {storedSize}: a line with no data has {OtherFlagLineDataSize}"
                    : $"Scan line with compression value {flag} has data size {storedSize}: a line with no data has {OtherFlagLineDataSize} and a compressed line at least {MinCompressedLineDataSize}");
            if (offset + OtherFlagLineDataSize > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing scan line header");
            scanLine.OtherFlag = flag;
            scanLine.RobeChannel = (RobeChannel)data[offset + 3];
            offset += OtherFlagLineDataSize;
            return scanLine;
        }

        if (flag == EmptyFlag)
        {
            if (storedSize == EmptyLineDataSize)
            {
                scanLine.IsEmpty = true;
                scanLine.RobeChannel = RobeChannel.Dropped;
                offset += 3;
                return scanLine;
            }

            if (allowEmpty)
                throw new InvalidDataException($"Empty scan line has data size {storedSize}, expected 3");
            if (storedSize < MinCompressedLineDataSize)
                throw new InvalidDataException(
                    $"Scan line with compression value 2 has data size {storedSize}: an empty line has 3 and a compressed line at least {MinCompressedLineDataSize}");
        }

        if (offset + 4 > data.Length)
            throw new InvalidDataException("Unexpected end of data while parsing scan line header");

        offset += 3;
        scanLine.IsCompressed = flag != 0;
        scanLine.RobeChannel = (RobeChannel)data[offset++];

        if (!scanLine.IsCompressed)
        {
            // Uncompressed: two layers (skin-tight and robe) when the robe is present, one otherwise
            int pixelSize = scanLine.RobeChannel == RobeChannel.Present ? 2 * bytesPerLayer : bytesPerLayer;
            int dataSize = width * pixelSize;

            // Planned difference from legacy: legacy reads the stored size (DeformerMapResource.cs line 221), does not
            // use it for an uncompressed line, and writes it back as read (line 252). The stored size counts the 4
            // header bytes and the pixels. This writer computes it from the pixels (ScanLineDataSize), so a stored size
            // that is not the real size would change on save without notice. A wrong size means that the layout is not
            // understood, so it is refused, as for an empty line. No game map has such a line (scan of December 2026).
            // One damaged map of the sample mods has one: its size field of the scan lines is 4 bytes larger than the
            // data that follows, and the header of its first line is zero. TS4Tools 0.7.0 refused that map too, at its
            // second line ("Invalid scan line compression value"). The refusal stops only the typed view: the package
            // keeps the bytes of the resource, and extract, unpack, pack and a save keep them too.
            if (storedSize != 4 + dataSize)
                throw new InvalidDataException(
                    $"Uncompressed scan line has data size {storedSize}, expected {4 + dataSize} (4 header bytes and {dataSize} pixel bytes)");

            if (offset + dataSize > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing uncompressed pixels");

            scanLine.UncompressedPixels = data.Slice(offset, dataSize).ToArray();
            offset += dataSize;
        }
        else
        {
            // Compressed RLE data
            if (offset + 1 > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing compressed scan line");

            scanLine.NumIndexes = data[offset++];

            if (offset + (scanLine.NumIndexes * 4) > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing scan line indexes");

            scanLine.PixelPosIndexes = new ushort[scanLine.NumIndexes];
            scanLine.DataPosIndexes = new ushort[scanLine.NumIndexes];

            for (int i = 0; i < scanLine.NumIndexes; i++)
            {
                scanLine.PixelPosIndexes[i] = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
                offset += 2;
            }

            for (int i = 0; i < scanLine.NumIndexes; i++)
            {
                scanLine.DataPosIndexes[i] = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
                offset += 2;
            }

            // Calculate RLE data size: total - header (4) - numIndexes (1) - indexes (4 * numIndexes)
            uint headerDataSize = 4U + 1U + (4U * scanLine.NumIndexes);
            int rleDataSize = storedSize - (int)headerDataSize;

            if (rleDataSize < 0)
                throw new InvalidDataException("Invalid scan line data size");

            if (offset + rleDataSize > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing RLE pixels");

            scanLine.RleArrayOfPixels = data.Slice(offset, rleDataSize).ToArray();
            offset += rleDataSize;
        }

        return scanLine;
    }

    /// <summary>
    /// Serializes this scan line to binary data.
    /// </summary>
    /// <exception cref="InvalidOperationException">The line cannot be stored: see <see cref="ValidateForWrite()"/>.</exception>
    public void Serialize(Span<byte> buffer, ref int offset)
    {
        ValidateForWrite();

        if (IsEmpty)
        {
            // An empty line is always its 3 header bytes; the parser refuses any other stored size.
            BinaryPrimitives.WriteUInt16LittleEndian(buffer[offset..], EmptyLineDataSize);
            offset += 2;
            buffer[offset++] = EmptyFlag;
            return;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(buffer[offset..], (ushort)ScanLineDataSize);
        offset += 2;

        // A line with OtherFlag keeps its flag and its robe byte, as TS4 MorphMaker writes it (DMAP.cs lines 428-445).
        buffer[offset++] = OtherFlag != 0 ? OtherFlag : IsCompressed ? (byte)1 : (byte)0;
        buffer[offset++] = (byte)RobeChannel;

        if (OtherFlag != 0)
            return;

        if (!IsCompressed)
        {
            UncompressedPixels.CopyTo(buffer[offset..]);
            offset += UncompressedPixels.Length;
        }
        else
        {
            buffer[offset++] = NumIndexes;

            for (int i = 0; i < NumIndexes; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(buffer[offset..], PixelPosIndexes[i]);
                offset += 2;
            }

            for (int i = 0; i < NumIndexes; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(buffer[offset..], DataPosIndexes[i]);
                offset += 2;
            }

            RleArrayOfPixels.CopyTo(buffer[offset..]);
            offset += RleArrayOfPixels.Length;
        }
    }

    /// <summary>
    /// Checks that the line can be stored and read back: <see cref="OtherFlag"/> is not 1 or 2 (the flags of a
    /// compressed and of an empty line) and is not set on an empty or compressed line, for a compressed line
    /// <see cref="NumIndexes"/> equals the length of both index arrays, and the size of the line is at most 65,535
    /// bytes. A line does not know its map, so the checks that depend on the map (the version, and the kept-only forms
    /// of <see cref="IsEmpty"/>, <see cref="OtherFlag"/> and <see cref="RobeChannel"/>) are made only by the writer of
    /// <see cref="DeformerMapResource"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The line cannot be stored.</exception>
    /// <remarks>
    /// Planned difference from legacy: the s4pi writer (DeformerMapResource.cs lines 249-267) writes
    /// <c>numIndexes</c> and then that many entries of each index array, and stores the size as a 16-bit value. With
    /// arrays of another length it throws or writes a line that its reader misreads, and a size above 65,535 wraps.
    /// This check refuses both states before any byte is written, so that a save never gives a line that cannot be
    /// read again.
    /// </remarks>
    public void ValidateForWrite() => ValidateForWrite("DMAP scan line");

    /// <summary>
    /// Makes the checks of <see cref="ValidateForWrite()"/> and names the 0-based index of the line in the message,
    /// as the writer of the map does.
    /// </summary>
    internal void ValidateForWrite(int index) => ValidateForWrite($"DMAP scan line {index}");

    private void ValidateForWrite(string line)
    {
        // A line with OtherFlag is the line of a flag of 3 or more that only the TS4 MorphMaker reading reads (see the
        // remarks of ScanLine). The flags 1 and 2 have their own kinds of line, so they cannot be stored here, and a
        // line cannot be of two kinds.
        if (OtherFlag is 1 or EmptyFlag)
            throw new InvalidOperationException(
                $"{line}: OtherFlag is {OtherFlag}, which names a compressed line (1) or an empty line (2). Set OtherFlag to 0 and set {(OtherFlag == 1 ? "IsCompressed" : "IsEmpty")} to true, or set OtherFlag to a value from 3 to 255 that a line of the loaded map had (a new map takes none).");
        if (OtherFlag != 0 && (IsEmpty || IsCompressed))
            throw new InvalidOperationException(
                $"{line}: OtherFlag is {OtherFlag} and {(IsEmpty ? "IsEmpty" : "IsCompressed")} is true, but a line is of one kind only. Set OtherFlag to 0, or set {(IsEmpty ? "IsEmpty" : "IsCompressed")} to false.");

        if (IsEmpty || OtherFlag != 0)
            return;

        if (IsCompressed && (PixelPosIndexes.Length != NumIndexes || DataPosIndexes.Length != NumIndexes))
            throw new InvalidOperationException(
                $"{line}: the compressed line has NumIndexes {NumIndexes} but {PixelPosIndexes.Length} pixel positions and {DataPosIndexes.Length} data positions. Give PixelPosIndexes and DataPosIndexes the same length, and set NumIndexes to it.");

        int size = ScanLineDataSize;
        if (size > MaxScanLineDataSize)
            throw new InvalidOperationException(IsCompressed
                ? $"{line}: the line of {size} bytes is larger than the 65535 bytes that the file can store. Make RleArrayOfPixels shorter, or store the line uncompressed in UncompressedPixels."
                : $"{line}: the line of {size} bytes is larger than the 65535 bytes that the file can store. Lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");
    }

    /// <summary>
    /// Gets the serialized size of this scan line.
    /// </summary>
    public int GetSerializedSize()
    {
        // Empty line: size(2) + flag(1)
        if (IsEmpty)
            return 3;

        // Line with OtherFlag: size(2) + flag(1) + robeChannel(1), no data
        if (OtherFlag != 0)
            return OtherFlagLineDataSize;

        // Header: size(2) + isCompressed(1) + robeChannel(1) = 4
        int size = 4;

        if (!IsCompressed)
        {
            size += UncompressedPixels.Length;
        }
        else
        {
            // numIndexes(1) + pixelPosIndexes(2*n) + dataPosIndexes(2*n) + rleData
            size += 1 + (NumIndexes * 4) + RleArrayOfPixels.Length;
        }

        return size;
    }
}
