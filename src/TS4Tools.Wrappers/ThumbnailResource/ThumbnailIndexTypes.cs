// Source: legacy s4pi has no wrapper for type 0xB93A9915. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 203 ("0xB93A9915  UNKN   .bnry"). The layout,
// the types and the parameter table come from a survey of every resource of the type in the game install (118
// resources, 414,357 records, 0 exceptions). The names are the ones that Sims4Studio shows (ThumbnailCacheResource) in
// an export of the 18,587-record index of EP01/thumbnails.package; a value of that export confirms each named member.

namespace TS4Tools.Wrappers;

/// <summary>
/// The type of source item of a <see cref="ThumbnailIndexRecord"/> (Sims4Studio <c>Type</c>). Every member is a value
/// found in game data; the wrapper refuses any other value.
/// </summary>
/// <remarks>
/// The named members are the Sims4Studio names (<see cref="CatalogObject"/> is <c>OBJECT</c>), each confirmed by records of the EP01 export. The types 9, 28, 30, 36,
/// 37, 38 and 39 are not in that export and keep a number; their summaries give the source resource type (which has
/// the record's <see cref="ThumbnailIndexRecord.ResourceId"/>, from a sample of 40 per type) and the thumbnail type.
/// The source type does not give a reliable name: Sims4Studio calls types 20 and 31, whose source is a household
/// description, <c>LOT_PREVIEW</c> and <c>WORLDMAP_LOT</c>.
/// </remarks>
public enum ThumbnailIndexType : uint
{
    /// <summary>
    /// Sims4Studio <c>OBJECT</c>: a catalog object (COBJ 0x319E4F1D, OBJD 0xC0DB5AE7); thumbnail type 0x3C2A8647. Not
    /// named <c>Object</c> because code analysis (CA1720) refuses a type name as an identifier.
    /// </summary>
    CatalogObject = 0,

    /// <summary>Sims4Studio <c>SIM_CAS_PRESET</c>: a CAS preset (0xEAA32ADD); thumbnail type 0x5B282D45.</summary>
    SimCasPreset = 3,

    /// <summary>Sims4Studio <c>SIM_CAS_PART</c>: a CAS part (CASP 0x034AEECB); thumbnail type 0x3C1AF1F2.</summary>
    SimCasPart = 4,

    /// <summary>Sims4Studio <c>SIM_COMPLETE_HEAD</c>: source a sim preset (0x105205BA); thumbnail type 0x9C925813.</summary>
    SimCompleteHead = 5,

    /// <summary>Sims4Studio <c>SIM_FEATURED_OUTFIT</c>: source a style look (STLK 0x71BDB8A2); thumbnail type 0xCD9DE247.</summary>
    SimFeaturedOutfit = 6,

    /// <summary>Not in the export. Source a household (HHBN 0xB3C438F0); thumbnail type 0x3BD45407 (_HHI).</summary>
    Kind9 = 9,

    /// <summary>Sims4Studio <c>FLOOR</c>: a catalog floor (CFLR 0xB4F762C9); thumbnail type 0x3C2A8647.</summary>
    Floor = 10,

    /// <summary>Sims4Studio <c>WALL</c>: a catalog wall (CWAL 0xD5F0F921); thumbnail type 0x3C2A8647.</summary>
    Wall = 11,

    /// <summary>Sims4Studio <c>LOT_PREVIEW</c>: source a household description (0x729F6C4F); thumbnail type 0x0D338A3A.</summary>
    LotPreview = 20,

    /// <summary>Not in the export. Source a roof pattern (CRPT 0xF1EDBD86); thumbnail type 0x3C2A8647.</summary>
    Kind28 = 28,

    /// <summary>Not in the export. Source a terrain paint (CTPT 0xEBCBB16C); thumbnail type 0x3C2A8647.</summary>
    Kind30 = 30,

    /// <summary>Sims4Studio <c>WORLDMAP_LOT</c>: source a household description (0x729F6C4F); thumbnail type 0xA1FF2FC4.</summary>
    WorldmapLot = 31,

    /// <summary>Not in the export. Source a lot description (0x01942E2C); thumbnail type 0xBD491726.</summary>
    Kind36 = 36,

    /// <summary>Not in the export. Source a lot description (0x01942E2C); thumbnail type 0xAB19BCBA.</summary>
    Kind37 = 37,

    /// <summary>Not in the export. Source a sim preset (0x105205BA); thumbnail type 0xB67673A2.</summary>
    Kind38 = 38,

    /// <summary>Not in the export. Source a pelt preset (0xC4DFAE6D); thumbnail type 0x8E71065D.</summary>
    Kind39 = 39,
}

/// <summary>
/// The thumbnail size of a <see cref="ThumbnailIndexRecord"/> (Sims4Studio <c>Size</c>). Values 4 and 5 also occur in
/// game data but are not in the export, so they have no name and read as numbers.
/// </summary>
public enum ThumbnailIndexSize : uint
{
    /// <summary>Sims4Studio <c>SMALL</c>.</summary>
    Small = 0,

    /// <summary>Sims4Studio <c>MEDIUM</c>.</summary>
    Medium = 1,

    /// <summary>Sims4Studio <c>LARGE</c>.</summary>
    Large = 2,

    /// <summary>Sims4Studio <c>EXTRALARGE</c>.</summary>
    ExtraLarge = 3,
}

/// <summary>
/// One record of a <see cref="ThumbnailIndexResource"/>: a source item and the key of its thumbnail resource, which
/// is in the same package. The names are the ones that Sims4Studio shows.
/// </summary>
/// <param name="Offset">Byte offset of the record from the start of the resource.</param>
/// <param name="Type">Sims4Studio <c>Type</c>: the type of source item.</param>
/// <param name="Size">Sims4Studio <c>Size</c>; the low byte (type 0: low nibble) of the thumbnail group.</param>
/// <param name="VersionType">
/// Sims4Studio <c>VersionType</c> (named from its place between <c>Size</c> and <c>ResourceId</c>; 0 in the export). 0
/// in game data except for type 9, where it is a 32-bit value per household (meaning unknown).
/// </param>
/// <param name="ResourceId">Sims4Studio <c>ResourceId</c>: the instance of the source resource.</param>
/// <param name="Index">Sims4Studio <c>Index</c>: 0, or 1 or 2 for types 31, 36 and 37; the thumbnail group holds it as <c>Index &lt;&lt; 8</c>.</param>
/// <param name="IsPresent">
/// Sims4Studio <c>IsPresent</c>. Types 20, 31, 36 and 37 set it but have no parameter block; for the other types it
/// means that a <see cref="ParameterHeader"/> and <see cref="Parameters"/> follow.
/// </param>
/// <param name="ParameterHeader">
/// The 32-bit value that starts the parameter block; null without one. Sims4Studio shows it as <c>Flags</c> for
/// <see cref="ThumbnailIndexType.CatalogObject"/> and as <c>ThumbnailID</c> for <see cref="ThumbnailIndexType.SimCasPart"/>
/// (0x11111111, <c>CAS_PART_THUMBNAIL_SERIALIZATION_ID</c>). With the type, it sets the parameter length.
/// </param>
/// <param name="Parameters">
/// The parameter bytes (0 to 8), a slice of the resource's original bytes (no copy); empty without a parameter block.
/// <see cref="ModelIndex"/>, <see cref="GeoState"/> and <see cref="Gender"/> read the fields that the export confirms.
/// </param>
/// <param name="Key">Sims4Studio <c>Key</c>: the key of the thumbnail resource.</param>
public readonly record struct ThumbnailIndexRecord(
    int Offset,
    ThumbnailIndexType Type,
    ThumbnailIndexSize Size,
    uint VersionType,
    ulong ResourceId,
    uint Index,
    bool IsPresent,
    uint? ParameterHeader,
    ReadOnlyMemory<byte> Parameters,
    ResourceKey Key)
{
    /// <summary>The size of a record without a parameter block in bytes.</summary>
    public const int MinSerializedSize = 42;

    /// <summary>The <see cref="ParameterHeader"/> of a CAS part (Sims4Studio <c>CAS_PART_THUMBNAIL_SERIALIZATION_ID</c>).</summary>
    public const uint CasPartThumbnailSerializationId = 0x1111_1111;

    /// <summary>The <see cref="Flags"/> bit of an object that marks a <see cref="GeoState"/> in the parameters.</summary>
    public const uint GeoStateFlag = 0x4000_0000;

    /// <summary>The size of the record in bytes: 42, or 46 plus the parameter length with a parameter block.</summary>
    public int SerializedSize => ParameterHeader is null ? MinSerializedSize : MinSerializedSize + 4 + Parameters.Length;

    /// <summary>Sims4Studio <c>Flags</c> of an <see cref="ThumbnailIndexType.CatalogObject"/>: its <see cref="ParameterHeader"/>; null for other types or without parameters.</summary>
    public uint? Flags => Type == ThumbnailIndexType.CatalogObject ? ParameterHeader : null;

    /// <summary>Sims4Studio <c>ThumbnailID</c> of a <see cref="ThumbnailIndexType.SimCasPart"/>: its <see cref="ParameterHeader"/>; null otherwise.</summary>
    public uint? ThumbnailId => Type == ThumbnailIndexType.SimCasPart ? ParameterHeader : null;

    /// <summary>
    /// Sims4Studio <c>Gender</c> of a <see cref="ThumbnailIndexType.SimCasPart"/> (1 or 2; 2 sets bit 8 of the thumbnail
    /// group): its one parameter byte. Null otherwise.
    /// </summary>
    public byte? Gender => Type == ThumbnailIndexType.SimCasPart && Parameters.Length == 1 ? Parameters.Span[0] : null;

    /// <summary>
    /// Sims4Studio <c>ModelIndex</c> of an <see cref="ThumbnailIndexType.CatalogObject"/> whose <see cref="Flags"/> are
    /// 0x04000000 to 0x18000000 (the value is <c>Flags &gt;&gt; 26</c>, and the top nibble of the thumbnail instance): its
    /// one parameter byte. Null otherwise.
    /// </summary>
    public byte? ModelIndex => Type == ThumbnailIndexType.CatalogObject && Parameters.Length == 1 ? Parameters.Span[0] : null;

    /// <summary>
    /// Sims4Studio <c>GeoState</c> of an <see cref="ThumbnailIndexType.CatalogObject"/> whose <see cref="Flags"/> have
    /// <see cref="GeoStateFlag"/>: the first 4 parameter bytes. Null otherwise.
    /// </summary>
    public uint? GeoState => Type == ThumbnailIndexType.CatalogObject && ParameterHeader is { } f && (f & GeoStateFlag) != 0
        && Parameters.Length >= 4
            ? BinaryPrimitives.ReadUInt32LittleEndian(Parameters.Span)
            : null;

    /// <inheritdoc/>
    public override string ToString()
    {
        var text = $"{Type} {Size} resource 0x{ResourceId:X16}";
        if (VersionType != 0)
            text += $" versionType 0x{VersionType:X8}";
        if (Index != 0)
            text += $" index {Index}";
        if (ParameterHeader is { } header)
            text += $" header 0x{header:X8} params {Convert.ToHexString(Parameters.Span)}";
        else if (IsPresent)
            text += " present";
        return text + $" -> {Key}";
    }
}
