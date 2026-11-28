using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Blend geometry (BGEO, extension <c>.blendgeom</c>): per-vertex position/normal deltas that morph a sim mesh,
/// referenced by CAS parts (<see cref="CasPartResource.BlendGeometryKey"/>).
/// Type ID: 0x067CAA11
/// </summary>
/// <remarks>
/// <para>Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 40 (names the type
/// <c>BGEO</c> / <c>.blendgeom</c>). Legacy s4pi has no wrapper for it: the only other trace is the stale
/// "ResourceHandler for BlendGeometryResource wrapper" comment on the BONE handler
/// (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/BoneResource.cs lines 324-333).
/// The outer header is the same "ContexData" block legacy reads in front of SMOD resources
/// (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 89-143),
/// ported here with the same field order.</para>
/// <para>The BGEO body layout follows the community-documented blend geometry format and was verified by walking
/// every BGEO resource in the installed game (2,388 resources in Data/Client/ClientDeltaBuild0,
/// Data/Client/ClientFullBuild0, EP04/ClientFullBuild0 and GP12/ClientFullBuild0): all have ContexData version 3
/// with one public key (the resource's own key) and one object entry pointing at the body, BGEO version 0x600 and
/// 4 LODs, and every body size equals exactly <c>20 + 12 * LodCount + 2 * TotalVertexCount + 6 * TotalVectorCount</c>
/// with the per-LOD counts summing to the header totals.</para>
/// <code>
/// ContexData: uint32 version (3), uint32 publicKeyCount, uint32 externalKeyCount, uint32 delayLoadKeyCount,
///             uint32 objectCount (1), ITG keys[public + external + delayLoad], (uint32 position, uint32 length)[objectCount]
/// Body:       char[4] "BGEO", uint32 version (0x600), uint32 lodCount, uint32 totalVertexCount, uint32 totalVectorCount,
///             (uint32 firstVertexId, uint32 vertexCount, uint32 vectorCount)[lodCount],
///             uint16 blendMap[totalVertexCount], (uint16 x, uint16 y, uint16 z)[totalVectorCount]
/// </code>
/// <para>Other ContexData or BGEO versions, and more than one object entry, have no verified layout and are refused.
/// On write the object position/length and the header totals are recomputed from the content (they always matched
/// the content in game data).</para>
/// </remarks>
public sealed class BlendGeometryResource : TypedResource
{
    /// <summary>Type ID for blend geometry resources.</summary>
    public const uint TypeId = 0x067CAA11;

    /// <summary>The only ContexData version found in game data.</summary>
    public const uint SupportedContextVersion = 3;

    /// <summary>The only BGEO body version found in game data.</summary>
    public const uint SupportedVersion = 0x600;

    /// <summary>The body magic <c>BGEO</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x4F454742;

    private const int ContextHeaderSize = 20; // version + 4 counts
    private const int KeySize = 16;           // ITG: instance (8) + type (4) + group (4)
    private const int ObjectEntrySize = 8;    // position (4) + length (4)
    private const int BodyHeaderSize = 20;    // magic + version + lodCount + totalVertexCount + totalVectorCount
    private const int LodSize = 12;
    private const int BlendMapEntrySize = 2;
    private const int VectorSize = 6;

    /// <summary>ContexData version (3 in all game data).</summary>
    public uint ContextVersion { get; set; } = SupportedContextVersion;

    /// <summary>ContexData public keys (game data: exactly one, the resource's own key).</summary>
    public List<ResourceKey> PublicKeys { get; } = [];

    /// <summary>ContexData external keys (empty in all game data).</summary>
    public List<ResourceKey> ExternalKeys { get; } = [];

    /// <summary>ContexData delay-load keys (empty in all game data).</summary>
    public List<ResourceKey> DelayLoadKeys { get; } = [];

    /// <summary>BGEO body version (0x600 in all game data).</summary>
    public uint Version { get; set; } = SupportedVersion;

    /// <summary>
    /// Per-LOD ranges. LOD <c>n</c> owns the next <see cref="BlendGeometryLod.VertexCount"/> entries of
    /// <see cref="BlendMap"/> and the next <see cref="BlendGeometryLod.VectorCount"/> entries of <see cref="Vectors"/>,
    /// in LOD order.
    /// </summary>
    public List<BlendGeometryLod> Lods { get; } = [];

    /// <summary>One entry per vertex, all LODs concatenated (header "total vertex count" = <c>BlendMap.Count</c>).</summary>
    public List<BlendMapEntry> BlendMap { get; } = [];

    /// <summary>Delta vectors, all LODs concatenated (header "total vector count" = <c>Vectors.Count</c>).</summary>
    public List<BlendVector> Vectors { get; } = [];

    /// <inheritdoc/>
    public BlendGeometryResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>The blend map entries of one LOD.</summary>
    public IEnumerable<BlendMapEntry> GetLodBlendMap(int lodIndex)
    {
        var (start, count) = LodRange(lodIndex, static l => l.VertexCount);
        return BlendMap.Skip(start).Take(count);
    }

    /// <summary>The delta vectors of one LOD.</summary>
    public IEnumerable<BlendVector> GetLodVectors(int lodIndex)
    {
        var (start, count) = LodRange(lodIndex, static l => l.VectorCount);
        return Vectors.Skip(start).Take(count);
    }

    private (int Start, int Count) LodRange(int lodIndex, Func<BlendGeometryLod, uint> count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lodIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lodIndex, Lods.Count);
        long start = 0;
        for (int i = 0; i < lodIndex; i++)
            start += count(Lods[i]);
        return ((int)Math.Min(start, int.MaxValue), (int)Math.Min(count(Lods[lodIndex]), int.MaxValue));
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        // Every game resource names itself as its single public key.
        PublicKeys.Add(Key);
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Source: SimModifierResource.cs lines 106-124 (ContexData.Parse): version, four counts, ITG key lists, object list.
        if (data.Length < ContextHeaderSize)
            throw new ResourceFormatException($"BGEO data too short for the ContexData header: {data.Length} bytes");

        ContextVersion = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (ContextVersion != SupportedContextVersion)
            throw new UnsupportedResourceVersionException("BGEO ContexData", ContextVersion, SupportedContextVersion,
                $"BGEO ContexData version 0x{ContextVersion:X} has no verified layout (only 0x{SupportedContextVersion:X} is supported)");

        uint publicCount = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        uint externalCount = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        uint delayLoadCount = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        uint objectCount = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        int offset = ContextHeaderSize;

        long keyCount = (long)publicCount + externalCount + delayLoadCount;
        CountGuard.Check(keyCount, data.Length - offset, KeySize, "BGEO ContexData key");
        ReadKeys(data, ref offset, publicCount, PublicKeys);
        ReadKeys(data, ref offset, externalCount, ExternalKeys);
        ReadKeys(data, ref offset, delayLoadCount, DelayLoadKeys);

        // Game data always has exactly one object: the BGEO body, right after the header, up to the end.
        if (objectCount != 1)
            throw new ResourceFormatException($"BGEO ContexData object count {objectCount} is not supported (expected 1)");
        if (data.Length - offset < ObjectEntrySize)
            throw new ResourceFormatException("BGEO data too short for the ContexData object entry");
        uint position = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]);
        offset += ObjectEntrySize;
        if (position != offset || (long)position + length != data.Length)
            throw new ResourceFormatException(
                $"BGEO body at 0x{position:X} (+{length}) does not follow the {offset}-byte header to the end of the {data.Length}-byte resource");

        ParseBody(data[offset..]);
    }

    private static void ReadKeys(ReadOnlySpan<byte> data, ref int offset, uint count, List<ResourceKey> keys)
    {
        // Source: SimModifierResource.cs lines 114-122 (TGIBlock "ITG" order).
        keys.Clear();
        for (uint i = 0; i < count; i++)
        {
            ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 8)..]);
            uint group = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 12)..]);
            keys.Add(new ResourceKey(type, group, instance));
            offset += KeySize;
        }
    }

    private void ParseBody(ReadOnlySpan<byte> body)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (body.Length < BodyHeaderSize)
            throw new ResourceFormatException($"BGEO body too short: {body.Length} bytes");
        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(body);
        if (magic != Magic)
            throw new ResourceFormatException($"BGEO body magic 0x{magic:X8} is not 'BGEO'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(body[4..]);
        if (Version != SupportedVersion)
            throw new UnsupportedResourceVersionException("BGEO", Version, SupportedVersion,
                $"BGEO version 0x{Version:X} has no verified layout (only 0x{SupportedVersion:X} is supported)");

        uint lodCount = BinaryPrimitives.ReadUInt32LittleEndian(body[8..]);
        uint totalVertexCount = BinaryPrimitives.ReadUInt32LittleEndian(body[12..]);
        uint totalVectorCount = BinaryPrimitives.ReadUInt32LittleEndian(body[16..]);

        long expected = BodyHeaderSize + (long)LodSize * lodCount
            + (long)BlendMapEntrySize * totalVertexCount + (long)VectorSize * totalVectorCount;
        if (expected != body.Length)
            throw new ResourceFormatException(
                $"BGEO body is {body.Length} bytes but its header ({lodCount} LODs, {totalVertexCount} vertices, " +
                $"{totalVectorCount} vectors) describes {expected}");

        int offset = BodyHeaderSize;
        long vertexSum = 0, vectorSum = 0;
        Lods.Clear();
        for (uint i = 0; i < lodCount; i++)
        {
            var lod = new BlendGeometryLod(
                BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(body[(offset + 4)..]),
                BinaryPrimitives.ReadUInt32LittleEndian(body[(offset + 8)..]));
            offset += LodSize;
            vertexSum += lod.VertexCount;
            vectorSum += lod.VectorCount;
            Lods.Add(lod);
        }

        if (vertexSum != totalVertexCount || vectorSum != totalVectorCount)
            throw new ResourceFormatException(
                $"BGEO LOD counts ({vertexSum} vertices, {vectorSum} vectors) do not match the header totals " +
                $"({totalVertexCount}, {totalVectorCount})");

        // Counts are bounded by the exact size check above, so they fit in the data.
        BlendMap.Clear();
        BlendMap.Capacity = (int)totalVertexCount;
        for (uint i = 0; i < totalVertexCount; i++)
        {
            BlendMap.Add(new BlendMapEntry(BinaryPrimitives.ReadUInt16LittleEndian(body[offset..])));
            offset += BlendMapEntrySize;
        }

        Vectors.Clear();
        Vectors.Capacity = (int)totalVectorCount;
        for (uint i = 0; i < totalVectorCount; i++)
        {
            Vectors.Add(new BlendVector(
                BinaryPrimitives.ReadUInt16LittleEndian(body[offset..]),
                BinaryPrimitives.ReadUInt16LittleEndian(body[(offset + 2)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(body[(offset + 4)..])));
            offset += VectorSize;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The LOD counts do not add up to the blend map / vector counts.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        long vertexSum = 0, vectorSum = 0;
        foreach (var lod in Lods)
        {
            vertexSum += lod.VertexCount;
            vectorSum += lod.VectorCount;
        }
        if (vertexSum != BlendMap.Count || vectorSum != Vectors.Count)
            throw new InvalidOperationException(
                $"BGEO LOD counts ({vertexSum} vertices, {vectorSum} vectors) must add up to the blend map " +
                $"({BlendMap.Count}) and vector ({Vectors.Count}) counts");

        int keyCount = PublicKeys.Count + ExternalKeys.Count + DelayLoadKeys.Count;
        int headerSize = ContextHeaderSize + keyCount * KeySize + ObjectEntrySize;
        int bodySize = BodyHeaderSize + Lods.Count * LodSize + BlendMap.Count * BlendMapEntrySize + Vectors.Count * VectorSize;
        var buffer = new byte[headerSize + bodySize];
        var span = buffer.AsSpan();

        // Source: SimModifierResource.cs lines 127-143 (ContexData.UnParse).
        BinaryPrimitives.WriteUInt32LittleEndian(span, ContextVersion);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], PublicKeys.Count);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], ExternalKeys.Count);
        BinaryPrimitives.WriteInt32LittleEndian(span[12..], DelayLoadKeys.Count);
        BinaryPrimitives.WriteInt32LittleEndian(span[16..], 1);
        int offset = ContextHeaderSize;
        foreach (var keys in (ReadOnlySpan<List<ResourceKey>>)[PublicKeys, ExternalKeys, DelayLoadKeys])
        {
            foreach (var key in keys)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], key.Instance);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 8)..], key.ResourceType);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 12)..], key.ResourceGroup);
                offset += KeySize;
            }
        }
        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], headerSize);
        BinaryPrimitives.WriteInt32LittleEndian(span[(offset + 4)..], bodySize);
        offset += ObjectEntrySize;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 4)..], Version);
        BinaryPrimitives.WriteInt32LittleEndian(span[(offset + 8)..], Lods.Count);
        BinaryPrimitives.WriteInt32LittleEndian(span[(offset + 12)..], BlendMap.Count);
        BinaryPrimitives.WriteInt32LittleEndian(span[(offset + 16)..], Vectors.Count);
        offset += BodyHeaderSize;
        foreach (var lod in Lods)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], lod.FirstVertexId);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 4)..], lod.VertexCount);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 8)..], lod.VectorCount);
            offset += LodSize;
        }
        foreach (var entry in BlendMap)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], entry.Value);
            offset += BlendMapEntrySize;
        }
        foreach (var v in Vectors)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], v.X);
            BinaryPrimitives.WriteUInt16LittleEndian(span[(offset + 2)..], v.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(span[(offset + 4)..], v.Z);
            offset += VectorSize;
        }

        return buffer;
    }
}

/// <summary>
/// One LOD of a <see cref="BlendGeometryResource"/>.
/// Source: no legacy parser; layout verified against game data (see <see cref="BlendGeometryResource"/> remarks).
/// </summary>
/// <param name="FirstVertexId">First mesh vertex the LOD's blend map applies to (game data: 0 for LOD 0 in almost
/// every resource, increasing per LOD).</param>
/// <param name="VertexCount">Number of <see cref="BlendGeometryResource.BlendMap"/> entries in this LOD.</param>
/// <param name="VectorCount">Number of <see cref="BlendGeometryResource.Vectors"/> entries in this LOD.</param>
public readonly record struct BlendGeometryLod(uint FirstVertexId, uint VertexCount, uint VectorCount);

/// <summary>
/// One packed blend map entry (raw <c>uint16</c>, written back unchanged).
/// Source: no legacy parser; layout verified against game data (see <see cref="BlendGeometryResource"/> remarks).
/// </summary>
/// <remarks>
/// The accessors follow the community description of the format and are not verified field by field: bit 0 flags a
/// position delta, bit 1 a normal delta, and bits 2-15 are a signed offset added to a running vector index. Read that
/// way (one running index across all LODs, offset added before use), every flagged entry of every game resource
/// points inside <see cref="BlendGeometryResource.Vectors"/>; how many vectors each flag consumes is not confirmed.
/// </remarks>
/// <param name="Value">The raw packed value.</param>
public readonly record struct BlendMapEntry(ushort Value)
{
    /// <summary>Bit 0: the vertex has a position delta (community description, unverified).</summary>
    public bool HasPositionDelta => (Value & 1) != 0;

    /// <summary>Bit 1: the vertex has a normal delta (community description, unverified).</summary>
    public bool HasNormalDelta => (Value & 2) != 0;

    /// <summary>Bits 2-15 as a signed 14-bit vector index offset (community description, unverified).</summary>
    public int IndexOffset => (short)Value >> 2;
}

/// <summary>
/// One packed delta vector (three raw <c>uint16</c> components, written back unchanged).
/// Source: no legacy parser; layout verified against game data (see <see cref="BlendGeometryResource"/> remarks).
/// </summary>
/// <remarks>
/// In game data the components cluster tightly around 0x8000 (about 90% in 0x8000-0x8FFF, about 10% in
/// 0x7000-0x7FFF), which suggests an offset-binary encoding of small signed deltas; the scale is not known, so no
/// decoded value is offered.
/// </remarks>
/// <param name="X">Raw X component.</param>
/// <param name="Y">Raw Y component.</param>
/// <param name="Z">Raw Z component.</param>
public readonly record struct BlendVector(ushort X, ushort Y, ushort Z);
