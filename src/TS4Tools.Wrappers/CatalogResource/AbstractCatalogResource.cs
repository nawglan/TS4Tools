using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Abstract base class for catalog resources like COBJ and CCOL.
/// Contains common fields for aural properties, placement, and object behavior.
/// Source: AbstractCatalogResource.cs lines 31-593 (resource versions up to 0x19, aural properties up to 4).
/// Resource version 0x1A and aural properties version 5 are derived from S4S field names plus byte analysis
/// verified against the installed game (see the version-gated members).
/// </summary>
public abstract class AbstractCatalogResource : TypedResource
{
    /// <summary>
    /// Current recommended version for new resources.
    /// </summary>
    public const uint DefaultVersion = 0x19;

    /// <summary>
    /// Highest resource version this wrapper parses. Legacy stops at 0x19 (AbstractCatalogResource.cs line 33,
    /// lines 529-532); 0x1A (adds <see cref="ProxyObjectKey"/>) is derived from S4S field names plus byte analysis
    /// verified against the installed game.
    /// </summary>
    public const uint MaxSupportedVersion = 0x1A;

    /// <summary>
    /// Highest aural properties version this wrapper parses. Legacy stops at 4 (AbstractCatalogResource.cs
    /// lines 503-514); 5 (adds <see cref="AuralPropertiesU2"/>) is derived from S4S field names plus byte analysis
    /// verified against the installed game.
    /// </summary>
    public const uint MaxSupportedAuralPropertiesVersion = 5;

    /// <summary>
    /// FNV-32 offset basis used as default for empty hashes.
    /// </summary>
    public const uint FnvOffsetBasis = 0x811C9DC5;

    #region Properties

    /// <summary>
    /// Resource format version.
    /// </summary>
    public uint Version { get; set; } = DefaultVersion;

    /// <summary>
    /// Common catalog block shared by all catalog types.
    /// </summary>
    public CatalogCommon CommonBlock { get; set; } = new();

    /// <summary>
    /// Aural materials version.
    /// </summary>
    public uint AuralMaterialsVersion { get; set; } = 0x1;

    /// <summary>
    /// Aural material hash 1.
    /// </summary>
    public uint AuralMaterials1 { get; set; } = FnvOffsetBasis;

    /// <summary>
    /// Aural material hash 2.
    /// </summary>
    public uint AuralMaterials2 { get; set; } = FnvOffsetBasis;

    /// <summary>
    /// Aural material hash 3.
    /// </summary>
    public uint AuralMaterials3 { get; set; } = FnvOffsetBasis;

    /// <summary>
    /// Aural properties version (controls which fields are present).
    /// </summary>
    public uint AuralPropertiesVersion { get; set; } = 0x2;

    /// <summary>
    /// Aural quality hash.
    /// </summary>
    public uint AuralQuality { get; set; } = FnvOffsetBasis;

    /// <summary>
    /// Aural ambient object hash (version 2+).
    /// </summary>
    public uint AuralAmbientObject { get; set; } = FnvOffsetBasis;

    /// <summary>
    /// Ambience file instance ID (version 3 only).
    /// </summary>
    public ulong AmbienceFileInstanceId { get; set; }

    /// <summary>
    /// Override ambience flag (version 3 only).
    /// </summary>
    public byte IsOverrideAmbience { get; set; }

    /// <summary>
    /// Unknown hash list (aural properties version 4+): a byte count followed by that many uint32 values.
    /// Named after S4S <c>AuralProperties.U1</c>; meaning unknown.
    /// </summary>
    /// <remarks>
    /// Source: AbstractCatalogResource.cs lines 512-515 read this as a single byte <c>unknown01</c>. That byte is
    /// really the count: in 10 EP03 COBJ resources (version 0x19, aural version 4) it is 2 and is followed by two
    /// uint32 values, which legacy misreads. Count + uint32 list verified against all aural version 4 and 5
    /// COBJ/CCOL resources in the installed game (10,774 with version 4, 407,740 with version 5).
    /// </remarks>
    public List<uint> AuralPropertiesU1 { get; set; } = [];

    /// <summary>
    /// Unknown byte after <see cref="AuralPropertiesU1"/> (aural properties version 5+). Named after S4S
    /// <c>AuralProperties.U2</c>; meaning unknown (values 0 and 1 observed).
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the
    /// installed game (407,740 COBJ/CCOL resources with aural properties version 5).
    /// </remarks>
    public byte AuralPropertiesU2 { get; set; }

    /// <summary>
    /// Unused field 0.
    /// </summary>
    public uint Unused0 { get; set; }

    /// <summary>
    /// Unused field 1. Holds the game's buy mode categories; <see cref="BuyCategory"/> gives typed access.
    /// </summary>
    /// <remarks>
    /// Legacy calls this word <c>unused1</c> (AbstractCatalogResource.cs line 517). Its bits are the game's
    /// <c>BuyCategory</c> (<c>simulation/build_buy.pyc</c> in <c>Data/Simulation/Gameplay/simulation.zip</c>), verified
    /// against the installed game; see <see cref="CatalogResource.BuyCategory"/>.
    /// </remarks>
    public uint Unused1 { get; set; }

    /// <summary>
    /// Typed view of <see cref="Unused1"/>: the buy mode function categories of the object (game <c>BuyCategory</c> in
    /// <c>simulation/build_buy.pyc</c>). Reading and writing it reads and writes <see cref="Unused1"/>; bits that the
    /// enum does not name (for example 0x4000 on rugs) are kept.
    /// </summary>
    public BuyCategory BuyCategory
    {
        get => (BuyCategory)Unused1;
        set => Unused1 = (uint)value;
    }

    /// <summary>
    /// Unused field 2.
    /// </summary>
    public uint Unused2 { get; set; }

    /// <summary>
    /// Placement flags (high bits).
    /// </summary>
    /// <remarks>
    /// The game's Python <c>PlacementFlags</c> (<c>simulation/build_buy.pyc</c>) defines 32 bits only, and they match
    /// <see cref="PlacementFlagsLow"/>. The bits of this word (0x1800 on windows, 0x10 on ocean ladders, 0x1 on fountain
    /// emitters, and others) have no game name, so this word stays a plain number.
    /// </remarks>
    public uint PlacementFlagsHigh { get; set; }

    /// <summary>
    /// Placement flags (low bits). <see cref="Placement"/> gives typed access.
    /// </summary>
    /// <remarks>
    /// The bits are the game's <c>PlacementFlags</c> (<c>simulation/build_buy.pyc</c> in
    /// <c>Data/Simulation/Gameplay/simulation.zip</c>), verified against the installed game; see
    /// <see cref="PlacementFlags"/>.
    /// </remarks>
    public uint PlacementFlagsLow { get; set; }

    /// <summary>
    /// Typed view of <see cref="PlacementFlagsLow"/>: how the object is placed in build/buy mode (game
    /// <c>PlacementFlags</c> in <c>simulation/build_buy.pyc</c>). Reading and writing it reads and writes
    /// <see cref="PlacementFlagsLow"/>. <see cref="PlacementFlagsHigh"/> is not part of it.
    /// </summary>
    public PlacementFlags Placement
    {
        get => (PlacementFlags)PlacementFlagsLow;
        set => PlacementFlagsLow = (uint)value;
    }

    /// <summary>
    /// Slot type set.
    /// </summary>
    public ulong SlotTypeSet { get; set; }

    /// <summary>
    /// Slot decoration size.
    /// </summary>
    public byte SlotDecoSize { get; set; }

    /// <summary>
    /// Catalog group identifier.
    /// </summary>
    public ulong CatalogGroup { get; set; }

    /// <summary>
    /// State usage flags.
    /// </summary>
    public byte StateUsage { get; set; }

    /// <summary>
    /// Color list (ARGB values).
    /// </summary>
    public ColorList Colors { get; set; } = new();

    /// <summary>
    /// Fence height (used for fence-like objects).
    /// </summary>
    public uint FenceHeight { get; set; }

    /// <summary>
    /// Whether the item is stackable.
    /// </summary>
    public byte IsStackable { get; set; }

    /// <summary>
    /// Whether the item can depreciate.
    /// </summary>
    public byte CanItemDepreciate { get; set; }

    /// <summary>
    /// Fallback object key (version 0x19+).
    /// </summary>
    public TgiReference FallbackObjectKey { get; set; }

    /// <summary>
    /// Proxy object key (version 0x1A+), ITG order, written after <see cref="FallbackObjectKey"/>.
    /// Named after S4S <c>ProxyObjectKey</c>.
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent (legacy stops at 0x19, AbstractCatalogResource.cs lines 530-533). Derived from
    /// S4S field names plus byte analysis verified against the installed game (389,954 COBJ and 2,980 CCOL
    /// resources at version 0x1A).
    /// </remarks>
    public TgiReference ProxyObjectKey { get; set; }

    #endregion

    /// <summary>
    /// Creates a new AbstractCatalogResource.
    /// </summary>
    protected AbstractCatalogResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: AbstractCatalogResource.cs lines 491-534
    /// </remarks>
    protected sealed override void Parse(ReadOnlySpan<byte> data)
    {
        int offset = 0;

        // Version
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Source: AbstractCatalogResource.cs line 33 (default 0x19) and lines 529-532 (newest branch >= 0x19).
        // 0x1A adds ProxyObjectKey (see below); anything newer is unverified and refused.
        if (Version > MaxSupportedVersion)
            throw new UnsupportedResourceVersionException(GetType().Name, Version, MaxSupportedVersion);

        // Common block
        CommonBlock = CatalogCommon.Parse(data[offset..], out int commonBytes);
        offset += commonBytes;

        // Aural materials
        AuralMaterialsVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralMaterials1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralMaterials2 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralMaterials3 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Aural properties (version-dependent)
        AuralPropertiesVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralQuality = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Source: AbstractCatalogResource.cs lines 503-514 - legacy knows aural properties versions up to 4.
        // Version 5 is derived from S4S field names plus byte analysis verified against the installed game;
        // anything newer is unverified and refused.
        if (AuralPropertiesVersion > MaxSupportedAuralPropertiesVersion)
            throw new UnsupportedResourceVersionException(GetType().Name + " aural properties", AuralPropertiesVersion, MaxSupportedAuralPropertiesVersion);

        if (AuralPropertiesVersion > 1)
        {
            AuralAmbientObject = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        if (AuralPropertiesVersion == 3)
        {
            AmbienceFileInstanceId = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            IsOverrideAmbience = data[offset++];
        }

        // Source: AbstractCatalogResource.cs lines 512-515 (version 4 reads one byte "unknown01"). That byte is the
        // count of a uint32 list (verified: 10 EP03 COBJ resources have count 2 plus two uint32 values). Version 5
        // keeps the list and adds one byte after it (S4S AuralProperties.U1 / U2). Verified against every aural
        // version 4 (10,774) and 5 (407,740) COBJ/CCOL resource in the installed game.
        AuralPropertiesU1 = [];
        AuralPropertiesU2 = 0;
        if (AuralPropertiesVersion >= AuralPropertiesTail.ListVersion)
        {
            AuralPropertiesTail.Read(data, ref offset, AuralPropertiesVersion, GetType().Name, out var u1, out byte u2);
            AuralPropertiesU1 = u1;
            AuralPropertiesU2 = u2;
        }

        // Unused fields
        Unused0 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unused1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unused2 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Placement
        PlacementFlagsHigh = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        PlacementFlagsLow = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        SlotTypeSet = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        SlotDecoSize = data[offset++];

        CatalogGroup = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        StateUsage = data[offset++];

        // Colors
        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;

        // Remaining fields
        FenceHeight = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        IsStackable = data[offset++];
        CanItemDepreciate = data[offset++];

        // Fallback object key (version 0x19+)
        if (Version >= 0x19)
        {
            FallbackObjectKey = TgiReference.Parse(data[offset..]);
            offset += TgiReference.SerializedSize;
        }

        // Proxy object key (version 0x1A+). No legacy equivalent: derived from S4S field names plus byte analysis
        // verified against the installed game (389,954 COBJ and 2,980 CCOL resources at version 0x1A).
        ProxyObjectKey = TgiReference.Empty;
        if (Version >= 0x1A)
        {
            ProxyObjectKey = TgiReference.Parse(data[offset..]);
            offset += TgiReference.SerializedSize;
        }

        // Type-specific fields
        ParseTypeSpecific(data, ref offset);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: AbstractCatalogResource.cs lines 536-592
    /// </remarks>
    protected sealed override ReadOnlyMemory<byte> Serialize()
    {
        // Same gates as Parse: a version the parser refuses would be written with the newest known layout and
        // then refused on the next load.
        if (Version > MaxSupportedVersion)
            throw new InvalidOperationException($"{GetType().Name} version 0x{Version:X} has no known layout and cannot be written.");
        if (AuralPropertiesVersion > MaxSupportedAuralPropertiesVersion)
            throw new InvalidOperationException($"{GetType().Name} aural properties version {AuralPropertiesVersion} has no known layout and cannot be written.");

        int size = CalculateSerializedSize();
        var buffer = new byte[size];
        int offset = 0;

        // Version
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), Version);
        offset += 4;

        // Common block
        offset += CommonBlock.WriteTo(buffer.AsSpan(offset));

        // Aural materials
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), AuralMaterialsVersion);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), AuralMaterials1);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), AuralMaterials2);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), AuralMaterials3);
        offset += 4;

        // Aural properties
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), AuralPropertiesVersion);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), AuralQuality);
        offset += 4;

        if (AuralPropertiesVersion > 1)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), AuralAmbientObject);
            offset += 4;
        }

        if (AuralPropertiesVersion == 3)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), AmbienceFileInstanceId);
            offset += 8;

            buffer[offset++] = IsOverrideAmbience;
        }

        if (AuralPropertiesVersion >= AuralPropertiesTail.ListVersion)
            AuralPropertiesTail.Write(buffer, ref offset, AuralPropertiesVersion, AuralPropertiesU1, AuralPropertiesU2);

        // Unused fields
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), Unused0);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), Unused1);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), Unused2);
        offset += 4;

        // Placement
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), PlacementFlagsHigh);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), PlacementFlagsLow);
        offset += 4;

        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), SlotTypeSet);
        offset += 8;

        buffer[offset++] = SlotDecoSize;

        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), CatalogGroup);
        offset += 8;

        buffer[offset++] = StateUsage;

        // Colors
        offset += Colors.WriteTo(buffer.AsSpan(offset));

        // Remaining fields
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), FenceHeight);
        offset += 4;

        buffer[offset++] = IsStackable;
        buffer[offset++] = CanItemDepreciate;

        // Fallback object key (version 0x19+)
        if (Version >= 0x19)
        {
            FallbackObjectKey.WriteTo(buffer.AsSpan(offset));
            offset += TgiReference.SerializedSize;
        }

        // Proxy object key (version 0x1A+)
        if (Version >= 0x1A)
        {
            ProxyObjectKey.WriteTo(buffer.AsSpan(offset));
            offset += TgiReference.SerializedSize;
        }

        // Type-specific fields
        SerializeTypeSpecific(buffer.AsSpan(), ref offset);

        return buffer;
    }

    /// <summary>
    /// Parses type-specific fields after the base AbstractCatalogResource fields.
    /// Override this in derived classes to parse additional fields.
    /// </summary>
    /// <param name="data">The full data span.</param>
    /// <param name="offset">The current offset after base fields. Update this as you read.</param>
    protected virtual void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Default implementation does nothing
    }

    /// <summary>
    /// Serializes type-specific fields after the base AbstractCatalogResource fields.
    /// Override this in derived classes to serialize additional fields.
    /// </summary>
    /// <param name="buffer">The full buffer span.</param>
    /// <param name="offset">The current offset after base fields. Update this as you write.</param>
    protected virtual void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Default implementation does nothing
    }

    /// <summary>
    /// Gets the size in bytes of the type-specific fields when serialized.
    /// Override this in derived classes.
    /// </summary>
    protected virtual int GetTypeSpecificSerializedSize() => 0;

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        Version = DefaultVersion;
        CommonBlock = new CatalogCommon();
        AuralMaterialsVersion = 0x1;
        AuralMaterials1 = FnvOffsetBasis;
        AuralMaterials2 = FnvOffsetBasis;
        AuralMaterials3 = FnvOffsetBasis;
        AuralPropertiesVersion = 0x2;
        AuralQuality = FnvOffsetBasis;
        AuralAmbientObject = FnvOffsetBasis;
        Colors = new ColorList();
        FallbackObjectKey = TgiReference.Empty;
        AuralPropertiesU1 = [];
        AuralPropertiesU2 = 0;
        ProxyObjectKey = TgiReference.Empty;
    }

    private int CalculateSerializedSize()
    {
        int size = 0;

        // Version
        size += 4;

        // Common block
        size += CommonBlock.GetSerializedSize();

        // Aural materials: version(4) + 3 hashes(12) = 16
        size += 16;

        // Aural properties: version(4) + quality(4) = 8
        size += 8;

        if (AuralPropertiesVersion > 1)
            size += 4; // ambientObject

        if (AuralPropertiesVersion == 3)
            size += 9; // instanceId(8) + override(1)

        if (AuralPropertiesVersion >= AuralPropertiesTail.ListVersion)
            size += AuralPropertiesTail.GetSerializedSize(AuralPropertiesVersion, AuralPropertiesU1); // count + list (+ U2)

        // Unused: 3 * 4 = 12
        size += 12;

        // Placement: high(4) + low(4) + slotTypeSet(8) + decoSize(1) + catalogGroup(8) + stateUsage(1) = 26
        size += 26;

        // Colors
        size += Colors.GetSerializedSize();

        // Remaining: fenceHeight(4) + stackable(1) + depreciate(1) = 6
        size += 6;

        // Fallback key (version 0x19+)
        if (Version >= 0x19)
            size += TgiReference.SerializedSize;

        // Proxy key (version 0x1A+)
        if (Version >= 0x1A)
            size += TgiReference.SerializedSize;

        // Type-specific fields
        size += GetTypeSpecificSerializedSize();

        return size;
    }
}
