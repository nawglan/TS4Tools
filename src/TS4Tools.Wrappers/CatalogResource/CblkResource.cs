using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Catalog Block (CBLK) resource.
/// Used for block/brick building elements.
/// Resource Type: 0x07936CE0
/// The game calls this type BLOCK (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// Source: CBLKResource.cs lines 27-285 (version 0x05).
/// Version 0x07 adds a third byte (<see cref="Unk03"/>) before the optional entry list; derived from S4S field names
/// (B1, B2, B3) plus byte analysis verified against the installed game (all 180 version 0x07 resources walk to their
/// exact end). Version 0x06 does not occur in the game and is refused, as are versions above 0x07.
/// </summary>
public sealed class CblkResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for CBLK resources.
    /// </summary>
    public const uint TypeId = 0x07936CE0;

    /// <summary>
    /// Default version for CBLK resources.
    /// </summary>
    public new const uint DefaultVersion = 0x05;

    /// <summary>
    /// First version with <see cref="Unk03"/>.
    /// </summary>
    private const uint ThreeByteVersion = 0x07;

    /// <summary>
    /// Version between the legacy layout and 0x07 that does not occur in the game; its layout is unknown.
    /// </summary>
    private const uint UnverifiedVersion = 0x06;

    /// <inheritdoc/>
    /// <remarks>
    /// Legacy knows only version 0x05 (CBLKResource.cs line 34). 0x07 is verified against the installed game.
    /// </remarks>
    protected override uint? MaxSupportedVersion => ThreeByteVersion;

    #region Properties

    /// <summary>
    /// Unknown field 1 (byte).
    /// </summary>
    public byte Unk01 { get; set; }

    /// <summary>
    /// Unknown field 2 (byte).
    /// </summary>
    public byte Unk02 { get; set; }

    /// <summary>
    /// Unknown field 3 (byte, version 0x07+), written after <see cref="Unk02"/>. Named after S4S <c>B3</c>;
    /// meaning unknown.
    /// </summary>
    /// <remarks>
    /// Source: no legacy equivalent. Derived from S4S field names plus byte analysis verified against the installed
    /// game (180 version 0x07 resources).
    /// </remarks>
    public byte Unk03 { get; set; }

    /// <summary>
    /// Optional entry list. May be null if not present in data.
    /// </summary>
    public CblkEntryList? Entries { get; set; }

    #endregion

    /// <summary>
    /// Creates a new CBLK resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public CblkResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CBLKResource.cs lines 97-113
    /// </remarks>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        if (Version == UnverifiedVersion)
            throw new UnsupportedResourceVersionException(GetType().Name, Version, ThreeByteVersion,
                $"{GetType().Name} version 0x{Version:X} has no verified layout (0x05 and 0x07 are supported)");

        // Unk01 (byte)
        Unk01 = data[offset++];

        // Unk02 (byte)
        Unk02 = data[offset++];

        // Unk03 (byte, version 0x07+). No legacy equivalent; verified against the installed game (180 resources).
        Unk03 = 0;
        if (Version >= ThreeByteVersion)
            Unk03 = data[offset++];

        // CBLKEntryList (optional - only present if more data remains)
        if (offset < data.Length)
        {
            Entries = CblkEntryList.Parse(data[offset..], out int entryBytes);
            offset += entryBytes;
        }
        else
        {
            Entries = null;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: CBLKResource.cs lines 115-133
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Same gate as ParseTypeSpecific: the unverified version would be written with a neighbouring layout.
        if (Version == UnverifiedVersion)
            throw new InvalidOperationException($"{GetType().Name} version 0x{Version:X} has no verified layout and cannot be written.");

        // Unk01
        buffer[offset++] = Unk01;

        // Unk02
        buffer[offset++] = Unk02;

        // Unk03 (version 0x07+)
        if (Version >= ThreeByteVersion)
            buffer[offset++] = Unk03;

        // Entries (optional)
        if (Entries != null)
        {
            offset += Entries.WriteTo(buffer[offset..]);
        }
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        int size = 0;

        // Unk01 (1) + Unk02 (1) = 2
        size += 2;

        // Unk03 (version 0x07+)
        if (Version >= ThreeByteVersion)
            size += 1;

        // Entries (optional)
        if (Entries != null)
        {
            size += Entries.GetSerializedSize();
        }

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        Version = DefaultVersion;
        Unk01 = 0;
        Unk02 = 0;
        Unk03 = 0;
        Entries = new CblkEntryList();
    }
}
