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
/// back unchanged. A resource of length 0 is valid and stays empty. Other sfnt versions (<c>true</c>,
/// <c>ttcf</c>) have no verified sample and are refused.</para>
/// </remarks>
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

    private const int HeaderSize = 12;
    private const int TableRecordSize = 16;

    private byte[] _raw = [];
    private FontTable[] _tables = [];

    /// <summary>True when the resource holds no data (the game ships empty resources of some types).</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The sfnt version: <see cref="TrueTypeVersion"/> or <see cref="OpenTypeCffVersion"/>; 0 when empty.</summary>
    public uint SfntVersion { get; private set; }

    /// <summary>True for CFF outlines (<c>OTTO</c>), false for TrueType outlines.</summary>
    public bool IsCff => SfntVersion == OpenTypeCffVersion;

    /// <summary>The table directory in file order.</summary>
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
        if (version != TrueTypeVersion && version != OpenTypeCffVersion)
            throw new ResourceFormatException($"Font sfnt version 0x{version:X8} is not 0x00010000 or 'OTTO'");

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

            // 64-bit arithmetic: offset + length must not wrap.
            if (offset < directoryEnd || (long)offset + length > data.Length)
                throw new ResourceFormatException(
                    $"Font table '{tag}' (offset {offset}, length {length}) lies outside the {data.Length}-byte data");
            tables[i] = new FontTable(tag, checksum, offset, length);
        }

        _raw = data.ToArray();
        _tables = tables;
        SfntVersion = version;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
