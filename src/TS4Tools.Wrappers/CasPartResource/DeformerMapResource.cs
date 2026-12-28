// Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 78-123 (reader of the version 7 fields), 256-291 (writer)

using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Deformer Map Resource containing positional or normal deltas for sim deformation.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 67-121
/// (single layout, no version branches; real game data at version 5 matches it).
/// Type ID: 0xDB43E069
/// </summary>
/// <remarks>
/// Versions 7 and 9 have no legacy code. Their layouts are derived from the Sims 4 Studio DeformerMapResource
/// field names plus byte analysis, verified by walking every resource of that version in the installed game to
/// its exact end, every scan line included (version 7: 1,292 resources, 50 of them without scan lines;
/// version 9: 18 resources). Each version adds to the previous one:
/// <list type="bullet">
/// <item>7: <see cref="Species"/> (uint32) after <see cref="AgeGender"/>; <see cref="SkintightMinVal"/> and
/// <see cref="SkintightDelta"/> (float32) after the robe-channel byte, followed by <see cref="RobeMinVal"/> and
/// <see cref="RobeDelta"/> (float32) only when <see cref="HasRobeChannel"/> is <see cref="RobeChannel.Present"/>;
/// scan lines may be empty (<see cref="ScanLine.IsEmpty"/>: 3 bytes, no robe-channel byte, no pixel data). Before
/// version 7 a line with flag 2 is empty only when its stored size is 3 (see the remarks of <see cref="ScanLine"/>).</item>
/// <item>9: <see cref="B1"/>, <see cref="B2"/>, <see cref="B3"/> (bytes) after <see cref="IsShapeOrNormals"/>.
/// <see cref="B1"/> is the byte count of one pixel layer of a scan line, uncompressed or compressed (3 or 4 in the game).</item>
/// </list>
/// Versions 6 and 8 (not present in the game) and anything above 9 are refused. The refusal is an
/// <see cref="UnsupportedResourceVersionException"/>, so <c>ts4tools scan</c> reports such a resource as
/// <c>unsupported-version</c>.
/// <para>
/// Second reference: TS4 MorphMaker (legacy_references/TS4MorphMaker/src/DMAP.cs). Its version 7 reader and writer
/// (lines 78-123 and 256-291) read the same layout that this class derived from Sims 4 Studio: the species, the
/// skin-tight range, and the robe range only when the robe channel is present. The empty scan line (flag 2) is its
/// <c>CompressionType.NoData</c> (lines 341-376 and 454-459). Planned difference from legacy (TS4 MorphMaker, the
/// second reference), in five points:
/// </para>
/// <list type="bullet">
/// <item>MorphMaker reads version 6 (species but no ranges) and version 8 (as version 7). No game resource has
/// either, so this class refuses both.</item>
/// <item>MorphMaker reads version 9 as version 7, which misreads the three extra bytes. The game has 18 version 9
/// resources, and this class reads them.</item>
/// <item>Flag 2 before version 7: MorphMaker reads 2 as NoData in every version and ignores the stored size of the
/// line. This class lets the stored size decide. A line with flag 2 and the stored size 3 is empty, as MorphMaker reads
/// it (s4pi cannot read it, because a compressed line has at least 5 bytes). A line with flag 2 and the size of a
/// compressed line is a compressed line, as s4pi reads it (<c>ReadBoolean</c>), and is written back with the flag 1.
/// MorphMaker would read only its first 3 bytes and then read the rest as the next line. The 250 version 5 resources
/// of the game hold only the flags 0 and 1.</item>
/// <item>The first field before the scan lines (s4pi "totalBytes") is not checked on read. MorphMaker and s4pi use it
/// only as zero or non-zero, and the s4pi writer stores the number of scan lines (DeformerMapResource.cs line 115).
/// The game stores the byte count, and this class writes that.</item>
/// <item>Before version 7 the file holds no ranges. MorphMaker then assumes -0.2 and 0.4 for shape maps and -0.75 and
/// 1.5 for normal maps (DMAP.cs lines 57-60). This class keeps <see cref="SkintightMinVal"/> and
/// <see cref="SkintightDelta"/> at 0 for such a map, does not write them, and refuses another value on write. A
/// change of <see cref="Version"/> from 5 to 7 therefore writes the ranges that the properties hold (0 for a map that
/// was read from version 5), not the MorphMaker defaults. Set the ranges when you raise the version. A change from 7
/// to 5 refuses to save until <see cref="Species"/> and the ranges are 0 again.</item>
/// </list>
/// </remarks>
public sealed class DeformerMapResource : TypedResource
{
    /// <summary>Type ID for Deformer Map resources.</summary>
    public const uint TypeId = 0xDB43E069;

    /// <summary>Highest version this wrapper parses.</summary>
    public const uint MaxSupportedVersion = 9;

    /// <summary>Highest version that has the legacy s4pi layout (DeformerMapResource.cs lines 67-97).</summary>
    public const uint LegacyMaxVersion = 5;

    // First version that has each field (see the class remarks for how they were verified).
    internal const uint VersionSpecies = 7;
    internal const uint VersionLayerBytes = 9;

    private const int MaxScanLines = 8192;
    private const int MaxWidth = 8192;
    private const int LegacyHeaderSize = 39;

    /// <summary>Whether a version has a verified layout: up to <see cref="LegacyMaxVersion"/>, 7 and 9.</summary>
    public static bool IsSupportedVersion(uint version) => version <= LegacyMaxVersion || version is 7 or 9;

    /// <summary>Resource version.</summary>
    /// <remarks>
    /// The setter takes any value, and the other properties do not check the version either. So the order in which a
    /// caller sets the version and the fields that only some versions hold does not matter. When
    /// <see cref="TypedResource.Data"/> is read (for example by <c>package.ReplaceResource</c>), the writer refuses,
    /// with <see cref="InvalidOperationException"/>, a version with no known layout and a value that the version does
    /// not store: <see cref="Species"/> and the skin-tight range below version 7, and <see cref="B1"/>,
    /// <see cref="B2"/> and <see cref="B3"/> below version 9. The message names the property and both ways out: set
    /// Version, or set the property to the value that the reader gives for that version. DECISIONS.md D-0025 gives the
    /// reason.
    /// </remarks>
    public uint Version { get; set; } = 1;

    /// <summary>Doubled width of the deformer map.</summary>
    public uint DoubledWidth { get; set; }

    /// <summary>Height of the deformer map.</summary>
    public uint Height { get; set; }

    /// <summary>Age and gender flags for this deformer.</summary>
    public AgeGenderFlags AgeGender { get; set; }

    /// <summary>
    /// Species (S4S "Species", game data holds 1-6). Serialized from version 7. Below version 7 the reader gives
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
    public RobeChannel HasRobeChannel { get; set; }

    /// <summary>
    /// S4S "SkintightMinVal". Serialized from version 7. Below version 7 the reader gives 0. The setter takes any
    /// value, and the writer refuses another value (also -0) when <see cref="TypedResource.Data"/> is read (see
    /// <see cref="Version"/>).
    /// </summary>
    public float SkintightMinVal { get; set; }

    /// <summary>
    /// S4S "SkintightDelta". Serialized from version 7. Below version 7 the reader gives 0. The setter takes any
    /// value, and the writer refuses another value (also -0) when <see cref="TypedResource.Data"/> is read (see
    /// <see cref="Version"/>).
    /// </summary>
    public float SkintightDelta { get; set; }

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

    /// <summary>Byte count of one pixel layer of a scan line, uncompressed or compressed: <see cref="B1"/> from version 9, otherwise 3.</summary>
    public int BytesPerLayer => Version >= VersionLayerBytes ? B1 : 3;

    /// <summary>Array of scan lines containing pixel data.</summary>
    public List<ScanLine> ScanLines { get; set; } = [];

    /// <inheritdoc/>
    public DeformerMapResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    private bool HasRobeRange => Version >= VersionSpecies && HasRobeChannel == RobeChannel.Present;

    // Legacy header (39 bytes) plus Species and the skin-tight range (v7), the robe range (v7, robe present)
    // and B1-B3 (v9).
    private int HeaderSize =>
        LegacyHeaderSize
        + (Version >= VersionSpecies ? 12 : 0)
        + (HasRobeRange ? 8 : 0)
        + (Version >= VersionLayerBytes ? 3 : 0);

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (data.Length < LegacyHeaderSize) // Minimum header size
            throw new InvalidDataException($"DeformerMapResource data too short: {data.Length} bytes");

        // Source: DeformerMapResource.cs lines 71-82 (legacy fields); version 7/9 additions per the class remarks.
        int offset = 0;
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        if (!IsSupportedVersion(Version))
            throw new UnsupportedResourceVersionException("DMAP", Version, MaxSupportedVersion);

        // Shortest header for this version (the robe range is checked once the robe byte is known).
        int minHeader = LegacyHeaderSize + (Version >= VersionSpecies ? 12 : 0) + (Version >= VersionLayerBytes ? 3 : 0);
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

        if (Version >= VersionSpecies)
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

        bool allowEmpty = Version >= VersionSpecies;
        int bytesPerLayer = BytesPerLayer;
        for (int i = 0; i < numScanLines; i++)
        {
            ScanLine scanLine;
            try
            {
                scanLine = ScanLine.Parse(data, ref offset, (int)width, bytesPerLayer, allowEmpty);
            }
            catch (InvalidDataException ex)
            {
                // The map has up to 8,192 lines, so the message names the 0-based line, as the writer does.
                throw new InvalidDataException($"DMAP scan line {i}: {ex.Message}", ex);
            }
            ScanLines.Add(scanLine);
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
                $"DMAP version 0x{Version:X} has no known layout and cannot be written. Set Version to 5 or lower, or to 7 or 9.");

        CheckFieldsThatTheVersionDoesNotStore();

        // Planned difference from legacy: the s4pi writer (DeformerMapResource.cs line 114) replaces a null scan-line
        // array with an empty one and writes a map with no scan lines, so a property that was cleared by mistake drops
        // every line without notice. This writer refuses a null list or a null line and names the property to set.
        if (ScanLines is null)
            throw new InvalidOperationException("DMAP ScanLines is null. Set it to a list of scan lines.");
        // Every version stores an empty line (3 bytes, flag 2). Before version 7 the reader takes it from its stored
        // size, so the writer refuses it in no version (see the remarks of ScanLine).
        for (int i = 0; i < ScanLines.Count; i++)
        {
            var line = ScanLines[i]
                ?? throw new InvalidOperationException($"DMAP scan line {i} is null. Remove it or set a scan line.");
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
                && ScanLines.Exists(l => !l.IsEmpty && !l.IsCompressed && l.RobeChannel == RobeChannel.Present);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < ScanLines.Count; i++)
                {
                    var line = ScanLines[i];
                    if (line.IsEmpty || line.IsCompressed)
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
        if (Version >= VersionSpecies)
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
        // (zero iff there are no scan lines) and reproduces the game data byte for byte.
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
            if (line.IsEmpty || line.IsCompressed)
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

    // Planned difference from legacy: s4pi has a single layout (DeformerMapResource.cs lines 67-121) with none of these
    // fields. TS4 MorphMaker writes the species from version 6 and the ranges from version 7 (DMAP.cs lines 262 and
    // 270-279) and drops them without notice for a lower version. This writer refuses a value that the version does not store and that
    // is not the value that the reader gives for that version: Species and the skin-tight range below version 7 (the
    // reader gives Species.Invalid and 0), and B1, B2 and B3 below version 9 (the reader gives 3, 0 and 0). So a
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
        if (Version < VersionSpecies)
        {
            if (Species != Species.Invalid)
                throw new InvalidOperationException(
                    $"DMAP version {Version} does not store Species, so the value {Species} ({(uint)Species}) would be lost. Set Version to 7 or 9, or set Species to Invalid (0).");
            CheckZero(SkintightMinVal, nameof(SkintightMinVal), "7 or 9");
            CheckZero(SkintightDelta, nameof(SkintightDelta), "7 or 9");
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
/// Before version 7 the stored size decides what a flag of 2 is. With the stored size 3 the line is empty, as TS4
/// MorphMaker reads it (legacy_references/TS4MorphMaker/src/DMAP.cs lines 344-349): s4pi cannot read such a line,
/// because a compressed line has at least 5 bytes. With the size of a compressed line it is a compressed line, as
/// s4pi reads it (<c>ReadBoolean</c>), and the writer stores its flag as 1. The writer stores an empty line in every
/// version, so an unedited map gives back its bytes.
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
    public bool IsEmpty { get; set; }

    /// <summary>Robe channel status for this scan line.</summary>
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
    /// empty line. False for the rules before version 7: any value other than 0 is a compressed line, as s4pi reads it,
    /// except a value of 2 with the stored size 3, which can only be an empty line.
    /// </param>
    public static ScanLine Parse(ReadOnlySpan<byte> data, ref int offset, int width, int bytesPerLayer, bool allowEmpty)
    {
        var scanLine = new ScanLine { Width = width };

        if (offset + 3 > data.Length)
            throw new InvalidDataException("Unexpected end of data while parsing scan line header");

        int storedSize = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
        byte flag = data[offset + 2];

        if (allowEmpty && flag > EmptyFlag)
            throw new InvalidDataException($"Invalid scan line compression value: {flag}");

        // Before version 7 the stored size decides what a flag of 2 is. s4pi reads the flag with ReadBoolean, so it
        // reads such a line as compressed: the robe byte, numIndexes, the index table, and then
        // scanLineDataSize - (5 + 4 * numIndexes) bytes of runs, computed in 32 bits without a sign
        // (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 220-245). A
        // compressed line therefore has at least 5 bytes, and with a smaller stored size the s4pi subtraction wraps
        // and the allocation of the runs throws. TS4 MorphMaker reads a flag of 2 as a line with no data in every
        // version: it reads no byte after the flag and writes the stored size 3 for such a line
        // (legacy_references/TS4MorphMaker/src/DMAP.cs lines 344-349 and 727-732). So a line with flag 2 and the
        // stored size 3 can only be an empty line, and a line with flag 2 and the size of a compressed line is a
        // compressed line, as s4pi reads it. The sizes 0 to 2 and 4 fit neither kind (s4pi fails on them, and the
        // version 7 reader refuses an empty line of another size), so they are refused.
        // Planned difference from legacy: s4pi cannot read the empty line before version 7 (its reader throws), and
        // this reader takes it, as MorphMaker does, so that a map that MorphMaker wrote opens and gives back its bytes.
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

        buffer[offset++] = IsCompressed ? (byte)1 : (byte)0;
        buffer[offset++] = (byte)RobeChannel;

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
    /// Checks that the line can be stored and read back: for a compressed line <see cref="NumIndexes"/> equals the
    /// length of both index arrays, and the size of the line is at most 65,535 bytes.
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
        if (IsEmpty)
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
