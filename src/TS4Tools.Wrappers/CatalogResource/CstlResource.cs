using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Style (legacy tag CSTL, which the legacy wrapper calls "Catalog Stair Landing"): a room style, a set of wall,
/// floor and terrain paint references (the S4S field names Wall1 ... Floor9 and TerrainPaintKey).
/// Resource Type: 0x9F5CFF10
/// The game calls this type STYLE (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>),
/// and its tuning field is <c>style</c> (<c>TunableStyle</c> in <c>sims4/tuning/tunable.pyc</c>). The name "Stair
/// Landing" is the legacy label and does not describe the content; the class name and the CSTL tag stay as ported.
/// Source: CSTLResource.cs lines 28-258 (versions 0x0D and 0x0E).
/// Versions 0x12 (30 references) and 0x14 (32 references) only lengthen <see cref="CstlRefs"/>; derived from the S4S
/// StyleResource field names (32 keys, Wall1 ... Floor9, TerrainPaintKey, UnknownKey2, in serialisation order) plus
/// byte analysis verified against the installed game (all 2 version 0x12 and 126 version 0x14 resources walk to their
/// exact end). Versions 0x0F-0x11, 0x13 and above 0x14 do not occur in the game and are refused.
/// </summary>
/// <remarks>
/// S4S names for the trailing fields: <see cref="UnkList1"/> = UList, <see cref="Unk01"/>-<see cref="Unk04"/> =
/// X1-X4, <see cref="Unk05"/> = B1, <see cref="UnkIID01"/> = Icon.
/// </remarks>
public sealed class CstlResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for CSTL resources.
    /// </summary>
    public const uint TypeId = 0x9F5CFF10;

    /// <summary>
    /// Default version for CSTL resources.
    /// </summary>
    public new const uint DefaultVersion = 0x0E;

    /// <summary>
    /// Number of TGI references for version 0x0D.
    /// </summary>
    private const int RefCountV0D = 21;

    /// <summary>
    /// Number of TGI references for version 0x0E and later.
    /// </summary>
    private const int RefCountV0E = 25;

    /// <summary>
    /// Number of TGI references for version 0x12 (S4S keys Wall1 ... Floor9). Verified against the installed game.
    /// </summary>
    private const int RefCountV12 = 30;

    /// <summary>
    /// Number of TGI references for version 0x14 (adds S4S TerrainPaintKey and UnknownKey2). Verified against the
    /// installed game.
    /// </summary>
    private const int RefCountV14 = 32;

    /// <inheritdoc/>
    /// <remarks>
    /// Legacy knows versions 0x0D and 0x0E (CSTLResource.cs lines 142-167). 0x12 and 0x14 are verified against the
    /// installed game.
    /// </remarks>
    protected override uint? MaxSupportedVersion => 0x14;

    #region Properties

    /// <summary>
    /// The TGI references for stair landing resources.
    /// Size depends on version: 21 for v0x0D, 25 for v0x0E, 30 for v0x12, 32 for v0x14.
    /// </summary>
    public List<TgiReference> CstlRefs { get; set; } = [];

    /// <summary>
    /// Unknown uint list.
    /// </summary>
    public CstlUintList UnkList1 { get; set; } = new();

    /// <summary>
    /// Unknown field 1.
    /// </summary>
    public uint Unk01 { get; set; }

    /// <summary>
    /// Unknown field 2.
    /// </summary>
    public uint Unk02 { get; set; }

    /// <summary>
    /// Unknown field 3.
    /// </summary>
    public uint Unk03 { get; set; }

    /// <summary>
    /// Unknown field 4.
    /// </summary>
    public uint Unk04 { get; set; }

    /// <summary>
    /// Unknown field 5.
    /// </summary>
    public byte Unk05 { get; set; }

    /// <summary>
    /// Unknown instance ID.
    /// </summary>
    public ulong UnkIID01 { get; set; }

    #endregion

    /// <summary>
    /// Creates a new CSTL resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CstlResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <summary>
    /// Gets the expected reference count based on version.
    /// </summary>
    /// <remarks>
    /// Source: CSTLResource.cs lines 142-167 (0x0D: 21, otherwise 25). 0x12 and 0x14 are derived from S4S field names
    /// plus byte analysis verified against the installed game; the versions in between are refused.
    /// </remarks>
    private bool HasVerifiedLayout => Version is <= 0x0E or 0x12 or 0x14;

    private int GetRefCount() => Version switch
    {
        0x0D => RefCountV0D,
        <= 0x0E => RefCountV0E,
        0x12 => RefCountV12,
        0x14 => RefCountV14,
        _ => throw new UnsupportedResourceVersionException(GetType().Name, Version, 0x14,
            $"{GetType().Name} version 0x{Version:X} has no verified layout (0x0D, 0x0E, 0x12 and 0x14 are supported)"),
    };

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CSTLResource.cs lines 136-156
    /// </remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // CSTLRefs (version-dependent size)
        int refCount = GetRefCount();
        CstlRefs = new List<TgiReference>(refCount);
        for (int i = 0; i < refCount; i++)
        {
            CstlRefs.Add(TgiReference.Parse(data[offset..]));
            offset += TgiReference.SerializedSize;
        }

        // UnkList1 (byte count + uint values)
        UnkList1 = CstlUintList.Parse(data[offset..], out int listBytes);
        offset += listBytes;

        // Unk01 (uint)
        Unk01 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Unk02 (uint)
        Unk02 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Unk03 (uint)
        Unk03 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Unk04 (uint)
        Unk04 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Unk05 (byte)
        Unk05 = data[offset++];

        // UnkIID01 (ulong)
        UnkIID01 = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CSTLResource.cs lines 158-199
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // CSTLRefs (version-dependent size)
        int refCount = GetRefCount();

        // Ensure we have enough refs, filling with empty if needed
        while (CstlRefs.Count < refCount)
        {
            CstlRefs.Add(TgiReference.Empty);
        }

        // Write only the required number of refs
        for (int i = 0; i < refCount; i++)
        {
            CstlRefs[i].WriteTo(buffer[offset..]);
            offset += TgiReference.SerializedSize;
        }

        // UnkList1
        offset += UnkList1.WriteTo(buffer[offset..]);

        // Unk01
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unk01);
        offset += 4;

        // Unk02
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unk02);
        offset += 4;

        // Unk03
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unk03);
        offset += 4;

        // Unk04
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unk04);
        offset += 4;

        // Unk05
        buffer[offset++] = Unk05;

        // UnkIID01
        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], UnkIID01);
        offset += 8;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        // Write path (the size is computed before anything is written): refuse an unverified version with the
        // same exception type as every other writer, rather than the parser's UnsupportedResourceVersionException.
        if (!HasVerifiedLayout)
            throw new InvalidOperationException($"{GetType().Name} version 0x{Version:X} has no verified layout and cannot be written.");

        int size = 0;

        // CSTLRefs (version-dependent: 21 or 25 refs * 16 bytes)
        size += GetRefCount() * TgiReference.SerializedSize;

        // UnkList1 (1 + 4*count)
        size += UnkList1.GetSerializedSize();

        // Unk01-04 (16)
        size += 16;

        // Unk05 (1)
        size += 1;

        // UnkIID01 (8)
        size += 8;

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        Version = DefaultVersion;

        // Initialize refs for version 0x0E (default)
        CstlRefs = new List<TgiReference>(RefCountV0E);
        for (int i = 0; i < RefCountV0E; i++)
        {
            CstlRefs.Add(TgiReference.Empty);
        }

        UnkList1 = new CstlUintList();
        Unk01 = 0;
        Unk02 = 0;
        Unk03 = 0;
        Unk04 = 0;
        Unk05 = 0;
        UnkIID01 = 0;
    }
}
