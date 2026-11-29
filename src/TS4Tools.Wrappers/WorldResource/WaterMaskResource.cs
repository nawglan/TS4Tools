using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Water mask resource (Sims4Studio "WaterMaskResource", magic <c>WMSK</c>): a reference to a DDS image, some scalar
/// values, a second (leaf overlay) image reference and, from version 2, two counted lists.
/// Type ID: 0x47FDDFBC
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it. Keys are stored in the "ITG"
/// order legacy uses (e.g. legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
/// lines 106-124).</para>
/// <para>Verified against game data: 950 resources (417 distinct instances). 116 are version 1 (exactly 64 bytes) and
/// 834 are version 2 (64 bytes plus the two lists, 68 to 124 bytes). Every byte is consumed. In all 950 resources the
/// first key has the DDS image type id 0x00B2D882 and group 0; the second key is either all zero (524) or a key of that
/// same image type (426). The scalars have no evident meaning and keep neutral names.</para>
/// <para>Names follow Sims4Studio, which lists the properties as <c>WaterMaskImage</c>, <c>F1</c>, <c>F2</c>, <c>U1</c>,
/// <c>U2</c>, <c>LeafOverlayImage</c>, <c>F3</c>, <c>F4</c>, <c>L1</c>, <c>L2</c>; that is also the file order, which
/// was taken from game data (file order wins wherever the two could differ). Sims4Studio labels the scalars and lists
/// only like that, so they keep neutral names here: <see cref="Unknown1"/> = "F1", <see cref="Unknown2"/> = "F2",
/// <see cref="Unknown3"/> = "U1", <see cref="Unknown4"/> = "U2", <see cref="Unknown5"/> = "F3",
/// <see cref="Unknown6"/> = "F4", <see cref="List1"/> = "L1", <see cref="List2"/> = "L2". Sims4Studio shows "U1" and
/// "U2" (the third and fourth scalars) as uint32 (0x80000000 in the dumped resource); this wrapper reads and keeps
/// them as floats (the bit pattern 0x80000000 is -0.0f) and round-trips the bytes either way.</para>
/// <code>
/// char[4] "WMSK", uint32 version (1 or 2),
/// key waterMaskImage     (uint64 instance, uint32 type, uint32 group),
/// float unknown1, unknown2, unknown3, unknown4,   // S4S F1, F2, U1, U2
/// key leafOverlayImage   (all zero when unused),
/// float unknown5, unknown6,                        // S4S F3, F4
/// -- version 2 only --
/// uint16 count1, uint32[count1] list1,   // S4S L1
/// uint16 count2, uint32[count2] list2    // S4S L2
/// </code>
/// <para>Relationships: the lists are laid out exactly like those of <see cref="QueryableWorldMaskManifestResource"/> (type 0x4E71B4E6), whose
/// bytes after its header equal the WMSK tail wherever both exist under the same name. <see cref="Unknown1"/> to
/// <see cref="Unknown4"/> equal the trailer floats of the <see cref="QueryableWorldMaskResource"/> (type 0x0119B36D) with the same
/// name (860 of 860 pairs). Every WMSK instance id also exists as a QWMK instance id.</para>
/// <para>Other versions have no verified layout and are refused, on read and on write. In version 1 the lists do not
/// exist, so writing a version 1 resource with non-empty lists is refused. Truncated or over-long data is refused.</para>
/// </remarks>
public sealed class WaterMaskResource : TypedResource
{
    /// <summary>Type ID for WMSK resources.</summary>
    public const uint TypeId = 0x47FDDFBC;

    /// <summary>The first version found in game data (fixed part only).</summary>
    public const uint Version1 = 1;

    /// <summary>The second version found in game data (fixed part plus two lists).</summary>
    public const uint Version2 = 2;

    /// <summary>The magic <c>WMSK</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x4B534D57;

    private const int FixedSize = 64;
    private const int KeySize = 16;

    /// <summary>Format version (1 or 2).</summary>
    public uint Version { get; set; } = Version2;

    /// <summary>Sims4Studio "WaterMaskImage": key of the DDS image (type 0x00B2D882 in all game data).</summary>
    public ResourceKey WaterMaskImage { get; set; }

    /// <summary>Sims4Studio "F1": first float (equals the first trailer float of the matching <see cref="QueryableWorldMaskResource"/>).</summary>
    public float Unknown1 { get; set; }

    /// <summary>Sims4Studio "F2": second float.</summary>
    public float Unknown2 { get; set; }

    /// <summary>Sims4Studio "U1": third scalar (shown as uint32 by Sims4Studio; held as a float here).</summary>
    public float Unknown3 { get; set; }

    /// <summary>Sims4Studio "U2": fourth scalar (shown as uint32 by Sims4Studio; held as a float here).</summary>
    public float Unknown4 { get; set; }

    /// <summary>Sims4Studio "LeafOverlayImage": a second image key; the all-zero key when unused.</summary>
    public ResourceKey LeafOverlayImage { get; set; }

    /// <summary>Sims4Studio "F3": fifth float.</summary>
    public float Unknown5 { get; set; }

    /// <summary>Sims4Studio "F4": sixth float.</summary>
    public float Unknown6 { get; set; }

    /// <summary>Sims4Studio "L1": first list of 32-bit values (version 2 only; meaning not established).</summary>
    public List<uint> List1 { get; } = [];

    /// <summary>Sims4Studio "L2": second list of 32-bit values (version 2 only; meaning not established).</summary>
    public List<uint> List2 { get; } = [];

    /// <inheritdoc/>
    public WaterMaskResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < FixedSize)
            throw new ResourceFormatException($"WMSK data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"WMSK magic 0x{magic:X8} is not 'WMSK'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != Version1 && Version != Version2)
            throw new UnsupportedResourceVersionException("WMSK", Version, Version2,
                $"WMSK version 0x{Version:X} has no verified layout (only 0x1 and 0x2 are supported)");

        WaterMaskImage = ReadKey(data[8..]);
        Unknown1 = BinaryPrimitives.ReadSingleLittleEndian(data[24..]);
        Unknown2 = BinaryPrimitives.ReadSingleLittleEndian(data[28..]);
        Unknown3 = BinaryPrimitives.ReadSingleLittleEndian(data[32..]);
        Unknown4 = BinaryPrimitives.ReadSingleLittleEndian(data[36..]);
        LeafOverlayImage = ReadKey(data[40..]);
        Unknown5 = BinaryPrimitives.ReadSingleLittleEndian(data[56..]);
        Unknown6 = BinaryPrimitives.ReadSingleLittleEndian(data[60..]);

        List1.Clear();
        List2.Clear();
        int end = FixedSize;
        if (Version == Version2)
            end = QueryableWorldMaskManifestResource.ReadLists(data, FixedSize, "WMSK", List1, List2);
        if (end != data.Length)
            throw new ResourceFormatException($"WMSK has {data.Length - end} unexpected trailing bytes");
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version is unsupported or version 1 holds lists.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != Version1 && Version != Version2)
            throw new InvalidOperationException(
                $"WMSK can only be written as version 1 or 2 (got 0x{Version:X})");
        if (Version == Version1 && (List1.Count != 0 || List2.Count != 0))
            throw new InvalidOperationException("WMSK version 1 has no lists to hold the values");

        int size = FixedSize + (Version == Version2 ? QueryableWorldMaskManifestResource.ListsSize(List1, List2) : 0);
        var buffer = new byte[size];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        WriteKey(span[8..], WaterMaskImage);
        BinaryPrimitives.WriteSingleLittleEndian(span[24..], Unknown1);
        BinaryPrimitives.WriteSingleLittleEndian(span[28..], Unknown2);
        BinaryPrimitives.WriteSingleLittleEndian(span[32..], Unknown3);
        BinaryPrimitives.WriteSingleLittleEndian(span[36..], Unknown4);
        WriteKey(span[40..], LeafOverlayImage);
        BinaryPrimitives.WriteSingleLittleEndian(span[56..], Unknown5);
        BinaryPrimitives.WriteSingleLittleEndian(span[60..], Unknown6);
        if (Version == Version2)
            QueryableWorldMaskManifestResource.WriteLists(span[FixedSize..], List1, List2);
        return buffer;
    }

    // Source: SimModifierResource.cs lines 114-122 (TGIBlock "ITG" order).
    private static ResourceKey ReadKey(ReadOnlySpan<byte> data) => new(
        BinaryPrimitives.ReadUInt32LittleEndian(data[8..]),
        BinaryPrimitives.ReadUInt32LittleEndian(data[12..]),
        BinaryPrimitives.ReadUInt64LittleEndian(data));

    private static void WriteKey(Span<byte> span, ResourceKey key)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(span, key.Instance);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], key.ResourceType);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], key.ResourceGroup);
    }
}
