using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// One record of a <see cref="WaterManifestResource"/> list (Sims4Studio "Node" and "Key"): a small integer followed by a
/// resource key.
/// </summary>
/// <param name="Node">
/// Sims4Studio "Node": the uint32 before the key. In game data the values are small, unique and ascending within a list, and both lists
/// of a resource carry the same values; what they index is not established.
/// </param>
/// <param name="Key">Sims4Studio "Key": the resource key, stored in "ITG" order (instance, type, group).</param>
/// <remarks>Source: legacy s4pi has no wrapper for type 0x1709627D; see <see cref="WaterManifestResource"/>.</remarks>
public readonly record struct WaterManifestEntry(uint Node, ResourceKey Key);

/// <summary>
/// Water manifest resource (Sims4Studio "WaterManifestResource", tag <c>H2OM</c>): a list of model entries and a list of
/// terrain KD-tree entries, each a (node, resource key) record.
/// Type ID: 0x1709627D
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it. Keys use the "ITG" order
/// legacy uses for key lists (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
/// lines 106-124), and counts are checked the way <see cref="CountGuard"/> describes.</para>
/// <para>Layout, worked out from game data:</para>
/// <code>
/// char[4] "H2OM", uint32 version (2 or 3)
/// version 3 only: uint32 Unknown1, uint32 Unknown2, uint32 Unknown3, float Unknown4, float Unknown5   // S4S U1, U2, U3, F1, F2
/// uint32 count1, (uint32 node, uint64 instance, uint32 type, uint32 group)[count1]   // Models
/// uint32 count2, (uint32 node, uint64 instance, uint32 type, uint32 group)[count2]   // TerrainKDTrees
/// </code>
/// <para>Verified against all 221 dumped game resources (118 distinct): 207 are version 3 and 14 are version 2, and
/// every one parses to exactly two lists that consume every byte and re-serialises byte-identically. In all of them
/// the first list holds MODL (0x01661233) keys and the second holds keys of type 0x033B2B66 (which Sims4Studio labels a terrain KD-tree,
/// "TerrainKDTree"), with the same indices, instances and groups in both lists. This wrapper does not enforce that
/// pairing. The header values are not understood and keep neutral names (Sims4Studio labels them only U1, U2, U3, F1, F2, in that
/// order; <see cref="Unknown1"/> to <see cref="Unknown5"/> are those five in file order): Unknown1 is 128, 130 or 192;
/// Unknown2 always equals Unknown3 (2, 3 or 6); Unknown4 always equals Unknown5 (-0.0, about -0.06, -6.0 or
/// -192.0). Names follow Sims4Studio; byte order and field order were taken from game data. Sims4Studio's JSON lists
/// <c>TerrainKDTrees</c> before <c>Models</c>, but in the file the <c>Models</c> (MODL) list comes first, and file order
/// is kept here.</para>
/// <para>Other versions are refused on read and on write. Truncated data and trailing bytes are refused.</para>
/// </remarks>
public sealed class WaterManifestResource : TypedResource
{
    /// <summary>Type ID for H2OM resources.</summary>
    public const uint TypeId = 0x1709627D;

    /// <summary>The magic <c>H2OM</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x4D4F3248;

    /// <summary>The older version found in game data (no header values after the version).</summary>
    public const uint Version2 = 2;

    /// <summary>The newest version found in game data, and the default for new resources.</summary>
    public const uint Version3 = 3;

    private const int Version2HeaderSize = 8;   // magic + version
    private const int Version3HeaderSize = 28;  // magic + version + 5 header values
    private const int EntrySize = 20;           // index + instance + type + group

    /// <summary>Format version: 2 or 3.</summary>
    public uint Version { get; set; } = Version3;

    /// <summary>Sims4Studio "U1": header uint32 at offset 8 (version 3 only). Meaning unknown; 128, 130 or 192 in game data.</summary>
    public uint Unknown1 { get; set; }

    /// <summary>Sims4Studio "U2": header uint32 at offset 12 (version 3 only). Meaning unknown; always equals Unknown3 in game data.</summary>
    public uint Unknown2 { get; set; }

    /// <summary>Sims4Studio "U3": header uint32 at offset 16 (version 3 only). Meaning unknown; 2, 3 or 6 in game data.</summary>
    public uint Unknown3 { get; set; }

    /// <summary>Sims4Studio "F1": header float at offset 20 (version 3 only). Meaning unknown; always equals Unknown5 in game data.</summary>
    public float Unknown4 { get; set; }

    /// <summary>Sims4Studio "F2": header float at offset 24 (version 3 only). Meaning unknown.</summary>
    public float Unknown5 { get; set; }

    /// <summary>Sims4Studio "Models": the first list in the file. In all game data its keys are MODL (0x01661233) keys.</summary>
    public List<WaterManifestEntry> Models { get; } = [];

    /// <summary>
    /// Sims4Studio "TerrainKDTrees": the second list in the file. In all game data its keys have type 0x033B2B66 and otherwise mirror
    /// <see cref="Models"/>.
    /// </summary>
    public List<WaterManifestEntry> TerrainKDTrees { get; } = [];

    /// <inheritdoc/>
    public WaterManifestResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < Version2HeaderSize)
            throw new ResourceFormatException($"H2OM data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"H2OM magic 0x{magic:X8} is not 'H2OM'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != Version2 && Version != Version3)
            throw new UnsupportedResourceVersionException("H2OM", Version, Version3,
                $"H2OM version 0x{Version:X} has no verified layout (only 2 and 3 are supported)");

        int offset = Version2HeaderSize;
        if (Version == Version3)
        {
            if (data.Length < Version3HeaderSize)
                throw new ResourceFormatException($"H2OM version 3 data too short: {data.Length} bytes");
            Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
            Unknown2 = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
            Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
            Unknown4 = BinaryPrimitives.ReadSingleLittleEndian(data[20..]);
            Unknown5 = BinaryPrimitives.ReadSingleLittleEndian(data[24..]);
            offset = Version3HeaderSize;
        }
        else
        {
            Unknown1 = Unknown2 = Unknown3 = 0;
            Unknown4 = Unknown5 = 0;
        }

        ReadList(data, ref offset, Models, "H2OM first list");
        ReadList(data, ref offset, TerrainKDTrees, "H2OM second list");

        if (offset != data.Length)
            throw new ResourceFormatException(
                $"H2OM has {data.Length - offset} bytes after its two lists ({data.Length} bytes in all)");
    }

    private static void ReadList(ReadOnlySpan<byte> data, ref int offset, List<WaterManifestEntry> list, string what)
    {
        if (data.Length - offset < 4)
            throw new ResourceFormatException($"{what} count is missing at offset {offset}");

        // The count comes from the file: check it against the bytes that remain before sizing the list.
        uint storedCount = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        int count = CountGuard.Check(storedCount, data.Length - offset, EntrySize, what);

        list.Clear();
        list.Capacity = count;
        for (int i = 0; i < count; i++)
        {
            uint node = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            // Source: SimModifierResource.cs lines 114-122 (TGIBlock "ITG" order).
            ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[(offset + 4)..]);
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 12)..]);
            uint group = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 16)..]);
            list.Add(new WaterManifestEntry(node, new ResourceKey(type, group, instance)));
            offset += EntrySize;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    /// The version was set to one this wrapper cannot read back, or version 2 holds header values it cannot store.
    /// </exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != Version2 && Version != Version3)
            throw new InvalidOperationException(
                $"H2OM can only be written as version 2 or 3 (got 0x{Version:X})");

        // Version 2 has no header values; dropping set ones silently would lose data.
        if (Version == Version2 && (Unknown1 != 0 || Unknown2 != 0 || Unknown3 != 0
            || BitConverter.SingleToUInt32Bits(Unknown4) != 0 || BitConverter.SingleToUInt32Bits(Unknown5) != 0))
            throw new InvalidOperationException(
                "H2OM version 2 has no header values; clear Unknown1 to Unknown5 or write version 3");

        int headerSize = Version == Version3 ? Version3HeaderSize : Version2HeaderSize;
        var buffer = new byte[headerSize + 8 + (Models.Count + TerrainKDTrees.Count) * EntrySize];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        if (Version == Version3)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[8..], Unknown1);
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], Unknown2);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], Unknown3);
            BinaryPrimitives.WriteSingleLittleEndian(span[20..], Unknown4);
            BinaryPrimitives.WriteSingleLittleEndian(span[24..], Unknown5);
        }

        int offset = headerSize;
        WriteList(span, ref offset, Models);
        WriteList(span, ref offset, TerrainKDTrees);
        return buffer;
    }

    private static void WriteList(Span<byte> span, ref int offset, List<WaterManifestEntry> list)
    {
        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], list.Count);
        offset += 4;
        foreach (var entry in list)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], entry.Node);
            BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + 4)..], entry.Key.Instance);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 12)..], entry.Key.ResourceType);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 16)..], entry.Key.ResourceGroup);
            offset += EntrySize;
        }
    }
}
