using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>An edge of a <see cref="CutoutPolyResource"/>: two points of three floats each (Sims4Studio "CutoutEdge" with PointA and PointB).</summary>
/// <param name="PointA">The first point.</param>
/// <param name="PointB">The second point.</param>
/// <remarks>Source: legacy s4pi has no wrapper for type 0x07576A17; see <see cref="CutoutPolyResource"/>.</remarks>
public readonly record struct CutoutEdge(MeshVector3 PointA, MeshVector3 PointB);

/// <summary>
/// Cutout polygon resource (Sims4Studio "CutoutPolyResource"): a list of 3D edges.
/// Type ID: 0x07576A17
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it. Points are read like the
/// legacy Vector3 (three little-endian floats; legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/Common/Vector3.cs,
/// ported as <see cref="MeshVector3"/>), and the count is checked the way <see cref="CountGuard"/> describes.</para>
/// <para>Names follow Sims4Studio (its dump shows <c>Edges</c> with <c>PointA</c>/<c>PointB</c> per edge, plus a
/// derived <c>PointListText</c> display string that is not stored); the byte order was taken from game data. Layout:</para>
/// <code>
/// uint32 tag (always the type id 0x07576A17), uint32 version (1), uint32 count,
/// (float x, float y, float z, float x, float y, float z)[count]
/// </code>
/// <para>Verified against all 1,089 dumped game resources (996 distinct): every one starts with the type id, has
/// version 1 and is exactly <c>12 + 24 * count</c> bytes (count 8 to 36), and re-serialises byte-identically. In
/// every resource each end point is shared by an even number of edges,
/// so the edges form closed outlines; 797 resources are the four edges of one rectangle with each edge listed
/// twice, and 1,028 have z = 0 throughout. What the outlines are used for is not established.</para>
/// <para>Other versions are refused on read and on write. Data that is shorter or longer than its count describes
/// is refused.</para>
/// </remarks>
public sealed class CutoutPolyResource : TypedResource
{
    /// <summary>Type ID for cutout polygon resources.</summary>
    public const uint TypeId = 0x07576A17;

    /// <summary>The leading tag: the type id itself.</summary>
    public const uint Tag = TypeId;

    /// <summary>The only version found in game data.</summary>
    public const uint SupportedVersion = 1;

    private const int HeaderSize = 12;      // tag + version + count
    private const int EdgeSize = 24;     // two points of three floats

    /// <summary>Format version (1 in all game data).</summary>
    public uint Version { get; set; } = SupportedVersion;

    /// <summary>The edges, in file order (Sims4Studio "Edges").</summary>
    public List<CutoutEdge> Edges { get; } = [];

    /// <inheritdoc/>
    public CutoutPolyResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"0x07576A17 data too short: {data.Length} bytes");

        uint tag = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (tag != Tag)
            throw new ResourceFormatException($"0x07576A17 tag 0x{tag:X8} is not the type id");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != SupportedVersion)
            throw new UnsupportedResourceVersionException("0x07576A17", Version, SupportedVersion,
                $"0x07576A17 version 0x{Version:X} has no verified layout (only 0x{SupportedVersion:X} is supported)");

        // The count comes from the file: check it against the bytes that remain before sizing the list.
        uint storedCount = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        int count = CountGuard.Check(storedCount, data.Length - HeaderSize, EdgeSize, "0x07576A17 edge");

        int expected = HeaderSize + count * EdgeSize;
        if (expected != data.Length)
            throw new ResourceFormatException(
                $"0x07576A17 is {data.Length} bytes but its {count} edges describe {expected}");

        Edges.Clear();
        Edges.Capacity = count;
        int offset = HeaderSize;
        for (int i = 0; i < count; i++)
        {
            var start = MeshVector3.Read(data, ref offset);
            var end = MeshVector3.Read(data, ref offset);
            Edges.Add(new CutoutEdge(start, end));
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version was set to one this wrapper cannot read back.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (Version != SupportedVersion)
            throw new InvalidOperationException(
                $"0x07576A17 can only be written as version 0x{SupportedVersion:X} (got 0x{Version:X})");

        var buffer = WorldBinary.Allocate(HeaderSize + (long)Edges.Count * EdgeSize, "0x07576A17");
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Tag);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], Edges.Count);

        int offset = HeaderSize;
        foreach (var edge in Edges)
        {
            edge.PointA.Write(span, ref offset);
            edge.PointB.Write(span, ref offset);
        }

        return buffer;
    }
}
