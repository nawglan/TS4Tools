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
/// scan lines may be empty (<see cref="ScanLine.IsEmpty"/>: 3 bytes, no robe-channel byte, no pixel data).</item>
/// <item>9: <see cref="B1"/>, <see cref="B2"/>, <see cref="B3"/> (bytes) after <see cref="IsShapeOrNormals"/>.
/// <see cref="B1"/> is the byte count of one pixel layer in uncompressed scan lines (3 or 4 in the game).</item>
/// </list>
/// Versions 6 and 8 (not present in the game) and anything above 9 are refused.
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
    private const int LegacyHeaderSize = 39;

    /// <summary>Whether a version has a verified layout: up to <see cref="LegacyMaxVersion"/>, 7 and 9.</summary>
    public static bool IsSupportedVersion(uint version) => version <= LegacyMaxVersion || version is 7 or 9;

    /// <summary>Resource version.</summary>
    public uint Version { get; set; } = 1;

    /// <summary>Doubled width of the deformer map.</summary>
    public uint DoubledWidth { get; set; }

    /// <summary>Height of the deformer map.</summary>
    public uint Height { get; set; }

    /// <summary>Age and gender flags for this deformer.</summary>
    public AgeGenderFlags AgeGender { get; set; }

    /// <summary>Species (S4S "Species"; game data holds 1-6). Serialized from version 7.</summary>
    public Species Species { get; set; }

    /// <summary>Physique type this deformer applies to.</summary>
    public Physiques Physique { get; set; }

    /// <summary>Whether this contains shape or normal deformations.</summary>
    public ShapeOrNormals IsShapeOrNormals { get; set; }

    /// <summary>
    /// S4S "B1". Serialized from version 9. Byte count of one pixel layer in uncompressed scan lines
    /// (verified on the game's version 9 maps, which hold 3 or 4). Earlier versions always use 3.
    /// </summary>
    public byte B1 { get; set; } = 3;

    /// <summary>S4S "B2" (meaning unknown; 0 in all game data). Serialized from version 9.</summary>
    public byte B2 { get; set; }

    /// <summary>S4S "B3" (meaning unknown; 2 in all game data). Serialized from version 9.</summary>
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

    /// <summary>S4S "SkintightMinVal". Serialized from version 7.</summary>
    public float SkintightMinVal { get; set; }

    /// <summary>S4S "SkintightDelta". Serialized from version 7.</summary>
    public float SkintightDelta { get; set; }

    /// <summary>S4S "RobeMinVal". Serialized from version 7 when <see cref="HasRobeChannel"/> is <see cref="RobeChannel.Present"/>.</summary>
    public float RobeMinVal { get; set; }

    /// <summary>S4S "RobeDelta". Serialized from version 7 when <see cref="HasRobeChannel"/> is <see cref="RobeChannel.Present"/>.</summary>
    public float RobeDelta { get; set; }

    /// <summary>Byte count of one pixel layer in uncompressed scan lines: <see cref="B1"/> from version 9, otherwise 3.</summary>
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

        if (totalBytes == 0)
        {
            return;
        }

        int width = (int)(MaxCol - MinCol + 1);
        if (width <= 0 || width > 8192)
            throw new InvalidDataException($"Invalid width: {width}");

        uint numScanLines = MaxRow - MinRow + 1;
        if (numScanLines > MaxScanLines)
            throw new InvalidDataException($"Too many scan lines: {numScanLines}");

        bool allowEmpty = Version >= VersionSpecies;
        int bytesPerLayer = BytesPerLayer;
        for (int i = 0; i < numScanLines; i++)
        {
            var scanLine = ScanLine.Parse(data, ref offset, width, bytesPerLayer, allowEmpty);
            ScanLines.Add(scanLine);
        }
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (!IsSupportedVersion(Version))
            throw new InvalidOperationException($"DMAP version 0x{Version:X} has no known layout and cannot be written.");

        bool allowEmpty = Version >= VersionSpecies;
        if (!allowEmpty && ScanLines.Any(l => l.IsEmpty))
            throw new InvalidOperationException($"DMAP version {Version} cannot store empty scan lines (version 7 or later required).");

        // Same checks as the parser, so what is written can be read back: B1 is the bytes per pixel layer from
        // version 9, and every uncompressed line must hold exactly width * layers * BytesPerLayer bytes (a line
        // encoded for another B1 or version would shift every line after it).
        if (Version >= VersionLayerBytes && B1 == 0)
            throw new InvalidOperationException("DMAP bytes per layer (B1) is zero and cannot be written.");
        if (ScanLines.Count > 0)
        {
            long width = (long)MaxCol - MinCol + 1;
            int bytesPerLayer = BytesPerLayer;
            foreach (var line in ScanLines)
            {
                if (line.IsEmpty || line.IsCompressed)
                    continue;
                long expected = width * (line.RobeChannel == RobeChannel.Present ? 2 : 1) * bytesPerLayer;
                if (line.UncompressedPixels.Length != expected)
                    throw new InvalidOperationException(
                        $"DMAP uncompressed scan line holds {line.UncompressedPixels.Length} bytes but version 0x{Version:X} with {bytesPerLayer} bytes per layer needs {expected}; re-encode the line before writing.");
            }
        }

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
/// </remarks>
public sealed class ScanLine
{
    /// <summary>Stored "is compressed" value of an empty scan line (version 7 and later).</summary>
    private const byte EmptyFlag = 2;

    /// <summary>Stored data size of an empty scan line: its 3 header bytes.</summary>
    private const ushort EmptyLineDataSize = 3;

    /// <summary>Size of the scan line data in bytes.</summary>
    public ushort ScanLineDataSize { get; set; }

    /// <summary>Whether the scan line data is RLE compressed.</summary>
    public bool IsCompressed { get; set; }

    /// <summary>
    /// Whether this is an empty scan line (stored "is compressed" value 2, version 7 and later): no robe-channel
    /// byte and no pixel data follow. When true, <see cref="IsCompressed"/> is false and <see cref="RobeChannel"/>
    /// is not stored (S4S reports it as Dropped).
    /// </summary>
    public bool IsEmpty { get; set; }

    /// <summary>Robe channel status for this scan line.</summary>
    public RobeChannel RobeChannel { get; set; }

    /// <summary>Uncompressed pixel data (only valid if not compressed).</summary>
    public byte[] UncompressedPixels { get; set; } = [];

    /// <summary>Number of index entries for RLE decoding.</summary>
    public byte NumIndexes { get; set; }

    /// <summary>Pixel position indexes for RLE decoding.</summary>
    public ushort[] PixelPosIndexes { get; set; } = [];

    /// <summary>Data position indexes for RLE decoding.</summary>
    public ushort[] DataPosIndexes { get; set; } = [];

    /// <summary>RLE compressed pixel array.</summary>
    public byte[] RleArrayOfPixels { get; set; } = [];

    /// <summary>Width of the scan line in pixels (used for parsing).</summary>
    internal int Width { get; set; }

    /// <summary>
    /// Parses a legacy-layout scan line (3 bytes per pixel layer, no empty lines) from binary data.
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
    /// <param name="allowEmpty">Whether the stored "is compressed" value 2 (empty line, version 7+) is accepted.</param>
    public static ScanLine Parse(ReadOnlySpan<byte> data, ref int offset, int width, int bytesPerLayer, bool allowEmpty)
    {
        var scanLine = new ScanLine { Width = width };

        if (offset + 3 > data.Length)
            throw new InvalidDataException("Unexpected end of data while parsing scan line header");

        scanLine.ScanLineDataSize = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
        byte flag = data[offset + 2];

        if (allowEmpty)
        {
            if (flag > EmptyFlag)
                throw new InvalidDataException($"Invalid scan line compression value: {flag}");
            if (flag == EmptyFlag)
            {
                if (scanLine.ScanLineDataSize != EmptyLineDataSize)
                    throw new InvalidDataException($"Empty scan line has data size {scanLine.ScanLineDataSize}, expected 3");
                scanLine.IsEmpty = true;
                scanLine.RobeChannel = RobeChannel.Dropped;
                offset += 3;
                return scanLine;
            }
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
            int rleDataSize = scanLine.ScanLineDataSize - (int)headerDataSize;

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
    public void Serialize(Span<byte> buffer, ref int offset)
    {
        if (IsEmpty)
        {
            // An empty line is always its 3 header bytes; the parser refuses any other stored size.
            BinaryPrimitives.WriteUInt16LittleEndian(buffer[offset..], EmptyLineDataSize);
            offset += 2;
            buffer[offset++] = EmptyFlag;
            return;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(buffer[offset..], ScanLineDataSize);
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
    /// Gets the serialized size of this scan line.
    /// </summary>
    public int GetSerializedSize()
    {
        // Empty line (version 7+): size(2) + flag(1)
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
