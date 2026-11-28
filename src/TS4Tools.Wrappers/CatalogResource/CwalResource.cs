using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Wall Pattern resource (0xD5F0F921).
/// Contains wall pattern data with material references and texture groups.
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CWALResource.cs lines 28-445
/// (legacy always reads three image references per corner texture group). Groups whose flag byte lacks bit 0x80
/// carry only the diffuse map; derived from S4S field names (WallCorners Flags: BothSides, BumpSpec, ...) plus byte
/// analysis verified against the installed game (all 22,946 CWAL resources, versions 0x07 and 0x08, walk to their
/// exact end; 87 of them contain such groups). Versions above 0x08 do not occur in the game and are refused.
/// </summary>
public sealed class CwalResource : SimpleCatalogResource
{
    /// <summary>
    /// Type ID for CWAL resources.
    /// </summary>
    public const uint TypeId = 0xD5F0F921;

    /// <inheritdoc/>
    /// <remarks>
    /// Legacy reads every version with one layout (CWALResource.cs lines 110-120). Versions up to 0x08 are verified
    /// against the installed game; newer ones are refused.
    /// </remarks>
    protected override uint? MaxSupportedVersion => 0x08;

    #region Properties

    /// <summary>
    /// Material list (wall height + MATD TGI reference per entry).
    /// Source: CWALResource.cs line 36
    /// </summary>
    public WallMatdEntryList MaterialList { get; set; } = new();

    /// <summary>
    /// Corner texture groups (wall height + 3 TGI references per entry).
    /// Source: CWALResource.cs line 37
    /// </summary>
    public WallImgGroupList CornerTextures { get; set; } = new();

    /// <summary>
    /// Cornering factor.
    /// Source: CWALResource.cs line 38
    /// </summary>
    public uint CorneringFactor { get; set; }

    /// <summary>
    /// Color list.
    /// Source: CWALResource.cs line 39
    /// </summary>
    public ColorList Colors { get; set; } = new();

    /// <summary>
    /// Swatch grouping identifier.
    /// Source: CWALResource.cs line 40
    /// </summary>
    public ulong SwatchGrouping { get; set; }

    #endregion

    /// <summary>
    /// Creates a new CWAL resource.
    /// </summary>
    public CwalResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Source: CWALResource.cs lines 115-119
        MaterialList = WallMatdEntryList.Parse(data[offset..], out int matdBytes);
        offset += matdBytes;

        CornerTextures = WallImgGroupList.Parse(data[offset..], out int imgBytes);
        offset += imgBytes;

        CorneringFactor = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;

        SwatchGrouping = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;
    }

    /// <inheritdoc/>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Source: CWALResource.cs lines 129-136
        offset += MaterialList.WriteTo(buffer[offset..]);
        offset += CornerTextures.WriteTo(buffer[offset..]);

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], CorneringFactor);
        offset += 4;

        offset += Colors.WriteTo(buffer[offset..]);

        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], SwatchGrouping);
        offset += 8;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        int size = 0;

        size += MaterialList.GetSerializedSize();
        size += CornerTextures.GetSerializedSize();
        size += 4; // CorneringFactor
        size += Colors.GetSerializedSize();
        size += 8; // SwatchGrouping

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        MaterialList = new WallMatdEntryList();
        CornerTextures = new WallImgGroupList();
        CorneringFactor = 0;
        Colors = new ColorList();
        SwatchGrouping = 0;
    }
}

/// <summary>
/// Wall height enum for main wall materials.
/// Source: CWALResource.cs lines 270-275
/// </summary>
public enum MainWallHeight : byte
{
    /// <summary>
    /// Short wall height.
    /// </summary>
    ShortWall = 0x03,

    /// <summary>
    /// Medium wall height.
    /// </summary>
    MediumWall = 0x04,

    /// <summary>
    /// Tall wall height.
    /// </summary>
    TallWall = 0x05,
}

/// <summary>
/// Wall height enum for corner textures.
/// Source: CWALResource.cs lines 424-429
/// </summary>
public enum CornerWallHeight : byte
{
    /// <summary>
    /// Short corner wall height.
    /// </summary>
    ShortWall = 0xC3,

    /// <summary>
    /// Medium corner wall height.
    /// </summary>
    MediumWall = 0xC4,

    /// <summary>
    /// Tall corner wall height.
    /// </summary>
    TallWall = 0xC5,
}

/// <summary>
/// A wall MATD entry containing height label and TGI reference.
/// Source: CWALResource.cs lines 185-279
/// </summary>
public readonly record struct WallMatdEntry(MainWallHeight Height, TgiReference MatdRef)
{
    /// <summary>
    /// Serialized size: 1 (height) + 16 (TGI) = 17 bytes.
    /// </summary>
    public const int SerializedSize = 1 + TgiReference.SerializedSize;

    /// <summary>
    /// Parses a wall MATD entry from binary data.
    /// </summary>
    public static WallMatdEntry Parse(ReadOnlySpan<byte> data)
    {
        var height = (MainWallHeight)data[0];
        var matdRef = TgiReference.Parse(data[1..]);
        return new WallMatdEntry(height, matdRef);
    }

    /// <summary>
    /// Writes the entry to a buffer.
    /// </summary>
    public void WriteTo(Span<byte> buffer)
    {
        buffer[0] = (byte)Height;
        MatdRef.WriteTo(buffer[1..]);
    }
}

/// <summary>
/// A list of wall MATD entries.
/// Source: CWALResource.cs lines 157-183
/// </summary>
public sealed class WallMatdEntryList
{
    private readonly List<WallMatdEntry> _entries = [];

    /// <summary>
    /// The entries.
    /// </summary>
    public IReadOnlyList<WallMatdEntry> Entries => _entries;

    /// <summary>
    /// Number of entries.
    /// </summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Creates an empty entry list.
    /// </summary>
    public WallMatdEntryList()
    {
    }

    /// <summary>
    /// Parses a WallMatdEntryList from binary data.
    /// </summary>
    public static WallMatdEntryList Parse(ReadOnlySpan<byte> data, out int bytesRead)
    {
        // WallMatdEntryList derives from DependentList without overriding ReadCount, so the count is an Int32
        // (legacy_references/Sims4Tools/s4pi/Interfaces/DependentList.cs lines 124-127).
        int count = BinaryPrimitives.ReadInt32LittleEndian(data);
        int offset = 4;
        if (count < 0 || (long)count * WallMatdEntry.SerializedSize > data.Length - offset)
            throw new InvalidDataException($"Invalid WallMatdEntryList count: {count}");

        var list = new WallMatdEntryList();
        list._entries.Capacity = count;

        for (int i = 0; i < count; i++)
        {
            var entry = WallMatdEntry.Parse(data[offset..]);
            offset += WallMatdEntry.SerializedSize;
            list._entries.Add(entry);
        }

        bytesRead = offset;
        return list;
    }

    /// <summary>
    /// Gets the size in bytes when serialized.
    /// </summary>
    public int GetSerializedSize() => 4 + (_entries.Count * WallMatdEntry.SerializedSize);

    /// <summary>
    /// Writes the entry list to a buffer.
    /// </summary>
    public int WriteTo(Span<byte> buffer)
    {
        // Source: DependentList.cs lines 167-170 (Int32 count)
        BinaryPrimitives.WriteInt32LittleEndian(buffer, _entries.Count);
        int offset = 4;

        foreach (var entry in _entries)
        {
            entry.WriteTo(buffer[offset..]);
            offset += WallMatdEntry.SerializedSize;
        }

        return offset;
    }

    /// <summary>
    /// Adds an entry.
    /// </summary>
    public void Add(WallMatdEntry entry) => _entries.Add(entry);

    /// <summary>
    /// Adds an entry with specified height and reference.
    /// </summary>
    public void Add(MainWallHeight height, TgiReference matdRef) =>
        _entries.Add(new WallMatdEntry(height, matdRef));

    /// <summary>
    /// Clears all entries.
    /// </summary>
    public void Clear() => _entries.Clear();

    /// <summary>
    /// Gets or sets an entry by index.
    /// </summary>
    public WallMatdEntry this[int index]
    {
        get => _entries[index];
        set => _entries[index] = value;
    }
}

/// <summary>
/// A wall image group entry containing a flag/height byte and the diffuse map, plus bump and specular maps when
/// the byte has bit 0x80 set (<see cref="HasBumpSpecularMaps"/>).
/// Source: CWALResource.cs lines 309-432 (legacy always reads 3 references; its enum only knows 0xC3-0xC5).
/// </summary>
/// <remarks>
/// The byte holds the wall height in its low bits and flags in its high bits; S4S names the flags RightSide,
/// LeftSide, BothSides (0x40, value 64 in the S4S dump) and BumpSpec. Game data has 0xC3-0xC5, 0x93-0x95,
/// 0xA3-0xA5 (3 references) and 0x43-0x45 (diffuse only), so bit 0x80 (BumpSpec) gates the bump/specular references.
/// Legacy writes three references whatever the byte holds, so an entry authored with legacy tools whose byte lacks
/// bit 0x80 (legacy's default for a new entry is 0x00) is 49 bytes on disk but read as 17 here; such a resource
/// fails to parse (or misreads the entries after it). No such entry exists in the installed game.
/// Verified against all 22,946 CWAL resources in the installed game. S4S reports 0x93 as RightSide + BumpSpec and
/// 0xA3 as LeftSide + BumpSpec (wall height 3), so 0x10 is RightSide and 0x20 is LeftSide.
/// </remarks>
public readonly record struct WallImgGroupEntry(
    CornerWallHeight Height,
    TgiReference DiffuseMap,
    TgiReference BumpMap,
    TgiReference SpecularMap)
{
    /// <summary>
    /// Serialized size with bump and specular maps: 1 (height) + 3 * 16 (TGIs) = 49 bytes.
    /// </summary>
    public const int SerializedSize = 1 + (TgiReference.SerializedSize * 3);

    /// <summary>
    /// Serialized size of a diffuse-only entry: 1 (height) + 16 (TGI) = 17 bytes.
    /// </summary>
    public const int DiffuseOnlySerializedSize = 1 + TgiReference.SerializedSize;

    /// <summary>
    /// Flag bit (S4S <c>BumpSpec</c>) that marks the presence of <see cref="BumpMap"/> and <see cref="SpecularMap"/>.
    /// </summary>
    public const byte BumpSpecularFlag = 0x80;

    /// <summary>
    /// Whether the bump and specular references are stored (bit 0x80 of <see cref="Height"/>).
    /// </summary>
    public bool HasBumpSpecularMaps => ((byte)Height & BumpSpecularFlag) != 0;

    /// <summary>Flag bit S4S names <c>RightSide</c>.</summary>
    public const byte RightSideFlag = 0x10;

    /// <summary>Flag bit S4S names <c>LeftSide</c>.</summary>
    public const byte LeftSideFlag = 0x20;

    /// <summary>Flag bit S4S names <c>BothSides</c>.</summary>
    public const byte BothSidesFlag = 0x40;

    /// <summary>Whether the S4S <c>RightSide</c> flag (0x10) is set.</summary>
    public bool IsRightSide => ((byte)Height & RightSideFlag) != 0;

    /// <summary>Whether the S4S <c>LeftSide</c> flag (0x20) is set.</summary>
    public bool IsLeftSide => ((byte)Height & LeftSideFlag) != 0;

    /// <summary>Whether the S4S <c>BothSides</c> flag (0x40) is set.</summary>
    public bool IsBothSides => ((byte)Height & BothSidesFlag) != 0;

    /// <summary>The wall height held in the low four bits of the flag byte (3, 4 or 5 in game data).</summary>
    public int WallHeight => (byte)Height & 0x0F;

    /// <summary>
    /// Serialized size of this entry (49 bytes with bump/specular maps, 17 without).
    /// </summary>
    public int SerializedLength => HasBumpSpecularMaps ? SerializedSize : DiffuseOnlySerializedSize;

    /// <summary>
    /// Parses a wall image group entry from binary data (17 or 49 bytes, depending on the flag byte).
    /// </summary>
    /// <param name="data">The data positioned at the entry.</param>
    public static WallImgGroupEntry Parse(ReadOnlySpan<byte> data) => Parse(data, out _);

    /// <summary>
    /// Parses a wall image group entry from binary data.
    /// </summary>
    /// <param name="data">The data positioned at the entry.</param>
    /// <param name="bytesRead">17 or 49, depending on the flag byte.</param>
    public static WallImgGroupEntry Parse(ReadOnlySpan<byte> data, out int bytesRead)
    {
        if (data.Length < DiffuseOnlySerializedSize)
            throw new InvalidDataException("WallImgGroupEntry truncated");

        int offset = 0;
        var height = (CornerWallHeight)data[offset++];
        var diffuse = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;
        var bump = TgiReference.Empty;
        var specular = TgiReference.Empty;
        if (((byte)height & BumpSpecularFlag) != 0)
        {
            if (data.Length - offset < TgiReference.SerializedSize * 2)
                throw new InvalidDataException("WallImgGroupEntry truncated in bump/specular references");
            bump = TgiReference.Parse(data[offset..]);
            offset += TgiReference.SerializedSize;
            specular = TgiReference.Parse(data[offset..]);
            offset += TgiReference.SerializedSize;
        }

        bytesRead = offset;
        return new WallImgGroupEntry(height, diffuse, bump, specular);
    }

    /// <summary>
    /// Writes the entry to a buffer.
    /// </summary>
    /// <returns>The number of bytes written (see <see cref="SerializedLength"/>).</returns>
    /// <exception cref="InvalidOperationException">
    /// The flag byte has no bump/specular bit but <see cref="BumpMap"/> or <see cref="SpecularMap"/> is set (they
    /// would be lost).
    /// </exception>
    public int WriteTo(Span<byte> buffer)
    {
        int offset = 0;
        buffer[offset++] = (byte)Height;
        DiffuseMap.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
        if (HasBumpSpecularMaps)
        {
            BumpMap.WriteTo(buffer[offset..]);
            offset += TgiReference.SerializedSize;
            SpecularMap.WriteTo(buffer[offset..]);
            offset += TgiReference.SerializedSize;
        }
        else if (BumpMap != TgiReference.Empty || SpecularMap != TgiReference.Empty)
        {
            throw new InvalidOperationException(
                $"WallImgGroupEntry flag byte 0x{(byte)Height:X2} has no bump/specular bit (0x80) but BumpMap or SpecularMap is set");
        }

        return offset;
    }
}

/// <summary>
/// A list of wall image group entries.
/// Source: CWALResource.cs lines 281-307
/// </summary>
public sealed class WallImgGroupList
{
    private readonly List<WallImgGroupEntry> _entries = [];

    /// <summary>
    /// The entries.
    /// </summary>
    public IReadOnlyList<WallImgGroupEntry> Entries => _entries;

    /// <summary>
    /// Number of entries.
    /// </summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Creates an empty entry list.
    /// </summary>
    public WallImgGroupList()
    {
    }

    /// <summary>
    /// Parses a WallImgGroupList from binary data.
    /// </summary>
    public static WallImgGroupList Parse(ReadOnlySpan<byte> data, out int bytesRead)
    {
        // WallImgGroupList derives from DependentList without overriding ReadCount, so the count is an Int32
        // (legacy_references/Sims4Tools/s4pi/Interfaces/DependentList.cs lines 124-127).
        int count = BinaryPrimitives.ReadInt32LittleEndian(data);
        int offset = 4;
        // Entries are 17 or 49 bytes (see WallImgGroupEntry), so bound the count by the smaller size.
        if (count < 0 || (long)count * WallImgGroupEntry.DiffuseOnlySerializedSize > data.Length - offset)
            throw new InvalidDataException($"Invalid WallImgGroupList count: {count}");

        var list = new WallImgGroupList();
        list._entries.Capacity = count;

        for (int i = 0; i < count; i++)
        {
            var entry = WallImgGroupEntry.Parse(data[offset..], out int entryBytes);
            offset += entryBytes;
            list._entries.Add(entry);
        }

        bytesRead = offset;
        return list;
    }

    /// <summary>
    /// Gets the size in bytes when serialized.
    /// </summary>
    public int GetSerializedSize()
    {
        int size = 4;
        foreach (var entry in _entries)
            size += entry.SerializedLength;
        return size;
    }

    /// <summary>
    /// Writes the entry list to a buffer.
    /// </summary>
    public int WriteTo(Span<byte> buffer)
    {
        // Source: DependentList.cs lines 167-170 (Int32 count)
        BinaryPrimitives.WriteInt32LittleEndian(buffer, _entries.Count);
        int offset = 4;

        foreach (var entry in _entries)
            offset += entry.WriteTo(buffer[offset..]);

        return offset;
    }

    /// <summary>
    /// Adds an entry.
    /// </summary>
    public void Add(WallImgGroupEntry entry) => _entries.Add(entry);

    /// <summary>
    /// Adds an entry with specified values.
    /// </summary>
    public void Add(CornerWallHeight height, TgiReference diffuse, TgiReference bump, TgiReference specular) =>
        _entries.Add(new WallImgGroupEntry(height, diffuse, bump, specular));

    /// <summary>
    /// Clears all entries.
    /// </summary>
    public void Clear() => _entries.Clear();

    /// <summary>
    /// Gets or sets an entry by index.
    /// </summary>
    public WallImgGroupEntry this[int index]
    {
        get => _entries[index];
        set => _entries[index] = value;
    }
}
