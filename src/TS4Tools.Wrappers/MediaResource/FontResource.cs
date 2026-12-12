using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// One entry of a font's table directory.
/// </summary>
/// <param name="Tag">Four-character table tag (for example <c>cmap</c>, <c>glyf</c>, <c>CFF </c>).</param>
/// <param name="Checksum">Table checksum as stored.</param>
/// <param name="Offset">Offset of the table from the start of the font.</param>
/// <param name="Length">Length of the table in bytes (without padding).</param>
public readonly record struct FontTable(string Tag, uint Checksum, uint Offset, uint Length);

/// <summary>
/// Font file (sfnt container) stored whole in a package: <c>_TTF</c> and <c>_OTF</c>.
/// Type IDs: 0x276CA4B9 (_TTF), 0x25796DCA (_OTF)
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for these types. They are only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt lines 71 (0x25796DCA _OTF .otf) and 77
/// (0x276CA4B9 _TTF .ttf).</para>
/// <para>The layout was verified against game data (Data/Client ClientDeltaBuild0 and ClientFullBuild0): all 9
/// <c>_TTF</c> resources are TrueType-outline sfnt files (version 0x00010000), and the 9 <c>_OTF</c> resources are
/// 3 TrueType-outline files (0x00010000) and 6 CFF-outline OpenType files (<c>OTTO</c>); no collections
/// (<c>ttcf</c>). So the type tag does not tell the outline format. Every table lies inside the data after the
/// directory, and the search-range fields are consistent with the table count.</para>
/// <code>
/// uint32 sfntVersion (big-endian: 0x00010000 or 'OTTO'), uint16 numTables, uint16 searchRange,
/// uint16 entrySelector, uint16 rangeShift,
/// (char[4] tag, uint32 checksum, uint32 offset, uint32 length)[numTables]   // big-endian
/// </code>
/// <para>The wrapper validates the header and the table directory and keeps the original bytes: they are written
/// back unchanged. A resource of length 0 is valid and stays empty.</para>
/// <para>Two further standard variants are accepted from the sfnt/OpenType specification only; no game sample has
/// either. The Apple TrueType version tag <c>true</c> (0x74727565) has the same table directory as 0x00010000. A
/// TrueType collection (<c>ttcf</c>) is read as its collection header only (tag, version, font count, the offset of each
/// font, which must lie after that header and leave room for an sfnt header): <see cref="IsCollection"/> is true,
/// <see cref="FontOffsets"/> lists the offsets and <see cref="Tables"/> is empty, because each member font has its own
/// directory. Other sfnt versions are refused. A table with length 0 may carry any offset (the specification does not
/// constrain it), so only tables with data are checked against the directory end and the data length.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class FontResource : TypedResource
{
    /// <summary>Type ID for <c>_TTF</c> resources.</summary>
    public const uint TtfTypeId = 0x276CA4B9;

    /// <summary>Type ID for <c>_OTF</c> resources.</summary>
    public const uint OtfTypeId = 0x25796DCA;

    /// <summary>sfnt version of TrueType outlines.</summary>
    public const uint TrueTypeVersion = 0x00010000;

    /// <summary>sfnt version of CFF outlines (<c>OTTO</c>).</summary>
    public const uint OpenTypeCffVersion = 0x4F54544F;

    /// <summary>sfnt version <c>true</c> of Apple TrueType (0x74727565); same layout as <see cref="TrueTypeVersion"/>.</summary>
    public const uint AppleTrueTypeVersion = 0x74727565;

    /// <summary>The <c>ttcf</c> tag (0x74746366) that starts a TrueType collection.</summary>
    public const uint CollectionTag = 0x74746366;

    private const int HeaderSize = 12;
    private const int CollectionHeaderSize = 12;   // tag + major + minor + numFonts
    private const int SfntHeaderSize = 12;
    private const int TableRecordSize = 16;

    private byte[] _raw = [];
    private FontTable[] _tables = [];
    private uint[] _fontOffsets = [];

    /// <summary>True when the resource holds no data (the game ships empty resources of some types).</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>
    /// The sfnt version: <see cref="TrueTypeVersion"/>, <see cref="OpenTypeCffVersion"/>,
    /// <see cref="AppleTrueTypeVersion"/> or, for a collection, <see cref="CollectionTag"/>; 0 when empty.
    /// </summary>
    public uint SfntVersion { get; private set; }

    /// <summary>True for CFF outlines (<c>OTTO</c>), false for TrueType outlines.</summary>
    public bool IsCff => SfntVersion == OpenTypeCffVersion;

    /// <summary>True for a TrueType collection (<c>ttcf</c>); false otherwise. No game sample is a collection.</summary>
    public bool IsCollection => SfntVersion == CollectionTag;

    /// <summary>Collection header major version (1 or 2); 0 unless <see cref="IsCollection"/>.</summary>
    public ushort CollectionMajorVersion { get; private set; }

    /// <summary>Collection header minor version; 0 unless <see cref="IsCollection"/>.</summary>
    public ushort CollectionMinorVersion { get; private set; }

    /// <summary>Offsets of the member fonts from the start of the data; empty unless <see cref="IsCollection"/>.</summary>
    public IReadOnlyList<uint> FontOffsets => _fontOffsets;

    /// <summary>The table directory in file order; empty for a collection (each member font has its own).</summary>
    public IReadOnlyList<FontTable> Tables => _tables;

    /// <summary>Length of the font data in bytes.</summary>
    public int Length => _raw.Length;

    /// <inheritdoc/>
    public FontResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>Finds a table by its four-character tag, or null.</summary>
    public FontTable? FindTable(string tag)
    {
        foreach (var table in _tables)
            if (table.Tag == tag) return table;
        return null;
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"Font data too short: {data.Length} bytes");

        uint version = BinaryPrimitives.ReadUInt32BigEndian(data);
        if (version == CollectionTag)
        {
            ParseCollection(data);
            return;
        }
        if (version != TrueTypeVersion && version != OpenTypeCffVersion && version != AppleTrueTypeVersion)
            throw new ResourceFormatException(
                $"Font sfnt version 0x{version:X8} is not 0x00010000, 'OTTO', 'true' or 'ttcf'");

        int numTables = CountGuard.Check(BinaryPrimitives.ReadUInt16BigEndian(data[4..]),
            data.Length - HeaderSize, TableRecordSize, "font table");
        if (numTables == 0)
            throw new ResourceFormatException("Font has no tables");

        int directoryEnd = HeaderSize + numTables * TableRecordSize;
        var tables = new FontTable[numTables];
        for (int i = 0; i < numTables; i++)
        {
            var record = data[(HeaderSize + i * TableRecordSize)..];
            string tag = Encoding.Latin1.GetString(record[..4]);
            uint checksum = BinaryPrimitives.ReadUInt32BigEndian(record[4..]);
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);

            // 64-bit arithmetic: offset + length must not wrap. A zero-length table may carry any offset.
            if (length != 0 && (offset < directoryEnd || (long)offset + length > data.Length))
                throw new ResourceFormatException(
                    $"Font table '{tag}' (offset {offset}, length {length}) lies outside the {data.Length}-byte data");
            tables[i] = new FontTable(tag, checksum, offset, length);
        }

        _raw = data.ToArray();
        _tables = tables;
        _fontOffsets = [];
        CollectionMajorVersion = 0;
        CollectionMinorVersion = 0;
        SfntVersion = version;
    }

    // TrueType collection header (OpenType spec, "TTC Header"): char[4] 'ttcf', uint16 major, uint16 minor,
    // uint32 numFonts, uint32 tableDirectoryOffsets[numFonts]; version 2 adds DSIG fields after the offsets.
    private void ParseCollection(ReadOnlySpan<byte> data)
    {
        ushort major = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
        ushort minor = BinaryPrimitives.ReadUInt16BigEndian(data[6..]);
        if (major is not (1 or 2))
            throw new ResourceFormatException($"Font collection version {major}.{minor} is not 1.x or 2.x");

        int numFonts = CountGuard.Check(BinaryPrimitives.ReadUInt32BigEndian(data[8..]),
            data.Length - CollectionHeaderSize, 4, "font collection offset");
        if (numFonts == 0)
            throw new ResourceFormatException("Font collection has no fonts");

        int headerEnd = CollectionHeaderSize + numFonts * 4;
        var offsets = new uint[numFonts];
        for (int i = 0; i < numFonts; i++)
        {
            uint offset = BinaryPrimitives.ReadUInt32BigEndian(data[(CollectionHeaderSize + i * 4)..]);
            if (offset < headerEnd || (long)offset + SfntHeaderSize > data.Length)
                throw new ResourceFormatException(
                    $"Font collection member {i} at offset {offset} lies outside the {data.Length}-byte data");
            offsets[i] = offset;
        }

        _raw = data.ToArray();
        _tables = [];
        _fontOffsets = offsets;
        CollectionMajorVersion = major;
        CollectionMinorVersion = minor;
        SfntVersion = CollectionTag;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
