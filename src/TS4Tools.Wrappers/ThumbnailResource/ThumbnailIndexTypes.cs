// Source: legacy s4pi has no wrapper for type 0xB93A9915. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 203 ("0xB93A9915  UNKN   .bnry"). The layout,
// the kinds and the parameter table come from a survey of every resource of the type in the game install (118
// resources, 414,357 records, 0 exceptions). The kind names come from the type of the resource that has the record's
// instance outside the thumbnail packages (a sample of 40 instances per kind), named as in Extensions.txt.

namespace TS4Tools.Wrappers;

/// <summary>
/// The kind of source item of a <see cref="ThumbnailIndexRecord"/>. Every member is a value found in game data; the
/// wrapper refuses any other value.
/// </summary>
/// <remarks>
/// The meanings are inferred: a name says which resource type has the record's <see cref="ThumbnailIndexRecord.Instance"/>
/// (checked on a sample of 40 instances per kind) and which thumbnail type the record points to. Kinds 31, 37 and 38
/// have the same source type as kinds 20, 36 and 5 but another thumbnail type, so what tells them apart is not known
/// and they keep a number.
/// </remarks>
public enum ThumbnailIndexKind : uint
{
    /// <summary>Catalog object (COBJ 0x319E4F1D and OBJD 0xC0DB5AE7); thumbnail type 0x3C2A8647.</summary>
    CatalogObject = 0,

    /// <summary>CAS preset (0xEAA32ADD); thumbnail type 0x5B282D45.</summary>
    CasPreset = 3,

    /// <summary>CAS part (CASP 0x034AEECB); thumbnail type 0x3C1AF1F2.</summary>
    CasPart = 4,

    /// <summary>Sim preset (0x105205BA); thumbnail type 0x9C925813.</summary>
    SimPreset = 5,

    /// <summary>Style look (STLK 0x71BDB8A2); thumbnail type 0xCD9DE247.</summary>
    StyleLook = 6,

    /// <summary>Household (HHBN 0xB3C438F0); thumbnail type 0x3BD45407 (_HHI).</summary>
    Household = 9,

    /// <summary>Catalog floor (CFLR 0xB4F762C9); thumbnail type 0x3C2A8647.</summary>
    CatalogFloor = 10,

    /// <summary>Catalog wall (CWAL 0xD5F0F921); thumbnail type 0x3C2A8647.</summary>
    CatalogWall = 11,

    /// <summary>Household description (0x729F6C4F); thumbnail type 0x0D338A3A.</summary>
    HouseholdDescription = 20,

    /// <summary>Roof pattern (CRPT 0xF1EDBD86); thumbnail type 0x3C2A8647.</summary>
    RoofPattern = 28,

    /// <summary>Terrain paint (CTPT 0xEBCBB16C); thumbnail type 0x3C2A8647.</summary>
    TerrainPaint = 30,

    /// <summary>Source household description (0x729F6C4F), as kind 20; thumbnail type 0xA1FF2FC4. Meaning not known.</summary>
    Kind31 = 31,

    /// <summary>Lot description (0x01942E2C); thumbnail type 0xBD491726.</summary>
    LotDescription = 36,

    /// <summary>Source lot description (0x01942E2C), as kind 36; thumbnail type 0xAB19BCBA. Meaning not known.</summary>
    Kind37 = 37,

    /// <summary>Source sim preset (0x105205BA), as kind 5; thumbnail type 0xB67673A2. Meaning not known.</summary>
    Kind38 = 38,

    /// <summary>Pelt preset (0xC4DFAE6D); thumbnail type 0x8E71065D.</summary>
    PeltPreset = 39,
}

/// <summary>
/// One record of a <see cref="ThumbnailIndexResource"/>: a source item and the key of its thumbnail resource, which
/// is in the same package.
/// </summary>
/// <param name="Offset">Byte offset of the record from the start of the resource.</param>
/// <param name="Kind">The kind of source item (meanings inferred).</param>
/// <param name="Size">Thumbnail size index (0 to 5 in game data); the low byte (kind 0: low nibble) of the thumbnail group.</param>
/// <param name="Extra">0, except for <see cref="ThumbnailIndexKind.Household"/>, where it is a 32-bit value per household (meaning unknown).</param>
/// <param name="Instance">Instance of the source resource (for example the COBJ/OBJD or CASP instance).</param>
/// <param name="Variant">0, or 1 or 2 for kinds 31, 36 and 37; the thumbnail group holds it as <c>Variant &lt;&lt; 8</c>.</param>
/// <param name="HasParameters">
/// The parameter flag. Kinds 20, 31, 36 and 37 set it but have no parameter block; for the other kinds it means that a
/// <see cref="ParameterMask"/> and <see cref="Parameters"/> follow.
/// </param>
/// <param name="ParameterMask">
/// The 32-bit parameter mask (it seems to mark which parameter fields are present; inferred); null when the record has
/// no parameter block.
/// </param>
/// <param name="Parameters">
/// The parameter bytes (0 to 8), a slice of the resource's original bytes (no copy); empty without a parameter block.
/// Their encoding is inferred per kind (see <see cref="ThumbnailIndexResource"/>).
/// </param>
/// <param name="ThumbnailKey">The key of the thumbnail resource, stored in the record.</param>
public readonly record struct ThumbnailIndexRecord(
    int Offset,
    ThumbnailIndexKind Kind,
    uint Size,
    uint Extra,
    ulong Instance,
    uint Variant,
    bool HasParameters,
    uint? ParameterMask,
    ReadOnlyMemory<byte> Parameters,
    ResourceKey ThumbnailKey)
{
    /// <summary>The size of a record without a parameter block in bytes.</summary>
    public const int MinSerializedSize = 42;

    /// <summary>The size of the record in bytes: 42, or 46 plus the parameter length with a parameter block.</summary>
    public int SerializedSize => ParameterMask is null ? MinSerializedSize : MinSerializedSize + 4 + Parameters.Length;

    /// <inheritdoc/>
    public override string ToString()
    {
        var text = $"{Kind} size {Size} instance 0x{Instance:X16}";
        if (Extra != 0)
            text += $" extra 0x{Extra:X8}";
        if (Variant != 0)
            text += $" variant {Variant}";
        if (ParameterMask is { } mask)
            text += $" mask 0x{mask:X8} params {Convert.ToHexString(Parameters.Span)}";
        else if (HasParameters)
            text += " params (none)";
        return text + $" -> {ThumbnailKey}";
    }
}
