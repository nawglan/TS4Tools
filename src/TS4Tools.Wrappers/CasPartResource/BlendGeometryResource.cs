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
/// read and written by the shared <see cref="ContextData"/> type.</para>
/// <para>The BGEO body layout agrees with the reader and the writer of TS4 MorphMaker
/// (legacy_references/TS4MorphMaker/src/BGEO.cs, MakeBGEO.cs), an independent implementation. It was verified by walking
/// every BGEO resource of four packages of the installed game: 2,388 resources in Data/Client/ClientDeltaBuild0,
/// Data/Client/ClientFullBuild0, EP04/ClientFullBuild0 and GP12/ClientFullBuild0, game version 1.130.60.1030. (All
/// packages of that install hold 4,776 BGEO resources. Issue #104 checked those, see <see cref="BlendMapEntry"/>.)
/// All 2,388 have ContexData version 3 with one public key (the resource's own key) and one object entry pointing at the body, BGEO version 0x600 and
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

    private const int BodyHeaderSize = 20;    // magic + version + lodCount + totalVertexCount + totalVectorCount
    private const int LodSize = 12;
    private const int BlendMapEntrySize = 2;
    private const int VectorSize = 6;

    /// <summary>
    /// The ContexData header. Game data: version 3, exactly one public key (the resource's own key), no external or
    /// delay-load keys, and one object entry covering the BGEO body.
    /// </summary>
    /// <remarks>
    /// On write the single object entry (position, length) is recomputed from the content:
    /// <see cref="ContextData.ObjectData"/> is replaced by the entry that was written, so an edit to it does not
    /// survive.
    /// </remarks>
    public ContextData ContextData { get; private set; } = new() { Version = SupportedContextVersion };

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

    /// <summary>
    /// A copy of the blend map entries of one LOD, taken now: later edits to <see cref="BlendMap"/> do not change it.
    /// If the LOD counts run past the list, only the entries that exist are returned.
    /// </summary>
    public IReadOnlyList<BlendMapEntry> GetLodBlendMap(int lodIndex)
    {
        var (start, count) = LodRange(lodIndex, static l => l.VertexCount, BlendMap.Count);
        return BlendMap.GetRange(start, count);
    }

    /// <summary>
    /// A copy of the delta vectors of one LOD, taken now: later edits to <see cref="Vectors"/> do not change it.
    /// If the LOD counts run past the list, only the vectors that exist are returned.
    /// </summary>
    public IReadOnlyList<BlendVector> GetLodVectors(int lodIndex)
    {
        var (start, count) = LodRange(lodIndex, static l => l.VectorCount, Vectors.Count);
        return Vectors.GetRange(start, count);
    }

    /// <summary>
    /// For each entry of <see cref="BlendMap"/>, the index in <see cref="Vectors"/> of its first delta vector, or -1 when
    /// the entry has no flag. Every other value is a valid index: the vectors that the flags of the entry use lie inside
    /// <see cref="Vectors"/>. A position delta is at the returned index. A normal delta is at the index + 1 when the
    /// entry also has a position delta, else at the index. The rule is in the remarks of <see cref="BlendMapEntry"/>.
    /// </summary>
    /// <remarks>
    /// <para>Source: legacy_references/TS4MorphMaker/src/BGEO.cs lines 126-140 (the running index of the reader).
    /// Legacy s4pi has no BGEO parser.</para>
    /// <para>The method checks each index against the whole <see cref="Vectors"/> list, not against the vector range
    /// of the LOD. In game data every index also lies inside its own LOD (issue #104).</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The vertex counts of <see cref="Lods"/> do not add up to the
    /// number of <see cref="BlendMap"/> entries, or the vector counts do not add up to the number of
    /// <see cref="Vectors"/> (after an edit; a parsed resource always adds up). <see cref="Serialize"/> refuses the
    /// same state.</exception>
    /// <exception cref="ResourceFormatException">A flagged entry gives an index whose vectors do not lie inside
    /// <see cref="Vectors"/> (damaged data). The message names the entry.</exception>
    public int[] ResolveVectorIndexes()
    {
        long vertexSum = 0, vectorSum = 0;
        foreach (var lod in Lods)
        {
            vertexSum += lod.VertexCount;
            vectorSum += lod.VectorCount;
        }
        if (vertexSum != BlendMap.Count)
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"BGEO LOD vertex counts ({vertexSum}) must add up to the blend map count ({BlendMap.Count})"));
        // The index steps over the vectors of each LOD before. With vector counts that do not add up to the list, an
        // index can lie inside the list and still point at a vector of another LOD, so no result is given.
        if (vectorSum != Vectors.Count)
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"BGEO LOD vector counts ({vectorSum}) must add up to the vector count ({Vectors.Count})"));

        var result = new int[BlendMap.Count];
        long running = 0;
        int entry = 0;
        // Planned difference from legacy (TS4 MorphMaker, the second reference; BGEO.cs lines 129-137): MorphMaker
        // tests for a LOD boundary once per vertex, and it caps its LOD counter at 3. After a LOD with 0 vertices that
        // is not the first LOD, its test is never true again, so it takes no later LOD step. After the fourth LOD, it
        // takes the vertex count and the vector count of the fourth LOD at each boundary. So it can give other indexes
        // in two cases: a LOD with 0 vertices that has vectors or that a LOD with vertices follows, and a LOD after the
        // fourth whose counts differ from the fourth (five LODs of one size give the same indexes both ways). This loop
        // steps over the vectors of each LOD before, also of a LOD with 0 vertices, because the vectors of each LOD
        // follow the vectors of the LOD before it in the file. No game resource reaches either case: all 4,776 have 4
        // LODs, and in the 50 resources that have LODs with 0 vertices, those LODs have 0 vectors and come after the
        // last LOD with vertices. So both ways give the same indexes.
        for (int l = 0; l < Lods.Count; l++)
        {
            // MorphMaker BGEO.cs lines 131-137: at each LOD boundary the index steps over the vectors of the LOD before.
            if (l > 0)
                running += Lods[l - 1].VectorCount;
            for (uint k = 0; k < Lods[l].VertexCount; k++, entry++)
            {
                var b = BlendMap[entry];
                running += b.IndexOffset;
                // Planned difference from legacy (TS4 MorphMaker, the second reference; BGEO.cs line 330): MorphMaker
                // gives an index to an entry with no flag too. That index points at no vector, so this method returns
                // -1, and a caller can tell such an entry from a valid index. In game data such an entry is always 0
                // (offset 0).
                int used = (b.HasPositionDelta ? 1 : 0) + (b.HasNormalDelta ? 1 : 0);
                if (used == 0)
                {
                    result[entry] = -1;
                    continue;
                }
                if (running < 0 || running + used > Vectors.Count)
                    // The invariant culture: the index can be negative, and some cultures write another minus sign.
                    throw new ResourceFormatException(string.Create(CultureInfo.InvariantCulture,
                        $"BGEO blend map entry {entry} (0x{b.Value:X4}, LOD {l}) gives vector index {running}, " +
                        $"but its {used} vector(s) must lie inside the {Vectors.Count} vectors"));
                result[entry] = (int)running;
            }
        }
        return result;
    }

    private (int Start, int Count) LodRange(int lodIndex, Func<BlendGeometryLod, uint> count, int available)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lodIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lodIndex, Lods.Count);
        long start = 0;
        for (int i = 0; i < lodIndex; i++)
            start += count(Lods[i]);
        // The LOD counts are editable independently of the lists: clamp to what the list holds.
        int clampedStart = (int)Math.Min(start, available);
        return (clampedStart, (int)Math.Min(count(Lods[lodIndex]), available - clampedStart));
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        // Every game resource names itself as its single public key.
        ContextData.PublicKeys.Add(Key);
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Source: SimModifierResource.cs lines 106-124 (ContexData.Parse): version, four counts, ITG key lists, object list.
        // The shared reader refuses any other version before it reads the rest: it may not share this layout.
        int offset = 0;
        ContextData = ContextData.Read(
            data, ref offset, "BGEO", out uint objectCount, supportedVersion: SupportedContextVersion);

        // Game data always has exactly one object: the BGEO body, right after the header, up to the end.
        if (objectCount != 1)
            throw new ResourceFormatException($"BGEO ContexData object count {objectCount} is not supported (expected 1)");
        var (position, length) = ContextData.ObjectData[0];
        if (position != offset || (long)position + length != data.Length)
            throw new ResourceFormatException(
                $"BGEO body at 0x{position:X} (+{length}) does not follow the {offset}-byte header to the end of the {data.Length}-byte resource");

        ParseBody(data[offset..]);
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
    /// <exception cref="InvalidOperationException">The LOD counts do not add up to the blend map / vector counts, or
    /// a version was set to one this wrapper cannot read back.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Only one layout is known. Writing it under another version number would produce data that Parse refuses
        // and that the game would read as a layout it is not.
        if (ContextData.Version != SupportedContextVersion || Version != SupportedVersion)
            throw new InvalidOperationException(
                $"BGEO can only be written as ContexData version 0x{SupportedContextVersion:X} and BGEO version " +
                $"0x{SupportedVersion:X} (got 0x{ContextData.Version:X} and 0x{Version:X})");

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

        int headerSize = ContextData.HeaderAndKeysSize + ContextData.ObjectEntrySize;
        int bodySize = BodyHeaderSize + Lods.Count * LodSize + BlendMap.Count * BlendMapEntrySize + Vectors.Count * VectorSize;
        var buffer = new byte[headerSize + bodySize];
        var span = buffer.AsSpan();

        // Source: SimModifierResource.cs lines 127-143 (ContexData.UnParse). One object entry: the body, which
        // starts right after the header and runs to the end. It is derived from the content, so the exposed list
        // is made equal to the entry that is written.
        var objectEntry = new ContextObjectEntry((uint)headerSize, (uint)bodySize);
        ContextData.PublishObjectEntry(objectEntry);
        int offset = 0;
        ContextData.WriteHeaderAndKeys(span, ref offset, objectCount: 1);
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], objectEntry.Position);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 4)..], objectEntry.Length);
        offset += ContextData.ObjectEntrySize;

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
/// <param name="FirstVertexId">The lowest vertex ID of the GEOM group that the LOD belongs to (game data: 0 for LOD 0
/// in almost every resource, increasing per LOD). MorphMaker writes it as the lowest vertex ID of the group and writes
/// <c>VertexCount = highest ID - lowest ID + 1</c> (MakeBGEO.cs lines 230-231 and 298). Entry <c>k</c> of the
/// blend map of the LOD belongs to the vertex with ID <c>FirstVertexId + k</c> (MakeBGEO.cs line 295, PreviewControl.cs
/// lines 293-305). MakeBGEO always writes 4 LODs (MakeBGEO.cs line 208) and writes a missing LOD as (0, 0, 0)
/// (BGEO.cs line 184). That matches the 50 game resources with LODs at the end that have no vertices.</param>
/// <param name="VertexCount">Number of <see cref="BlendGeometryResource.BlendMap"/> entries in this LOD.</param>
/// <param name="VectorCount">Number of <see cref="BlendGeometryResource.Vectors"/> entries in this LOD.</param>
public readonly record struct BlendGeometryLod(uint FirstVertexId, uint VertexCount, uint VectorCount);

/// <summary>
/// One packed blend map entry (raw <c>uint16</c>, written back unchanged).
/// Source: legacy s4pi has no BGEO parser. The meaning of the bits follows
/// legacy_references/TS4MorphMaker/src/BGEO.cs lines 196-206 (<c>BlendMapFlags</c>, <c>packIndexShift</c>) and
/// lines 326-330 (<c>Blend(BinaryReader, int)</c>).
/// </summary>
/// <remarks>
/// <para>Bit 0 flags a position delta and bit 1 a normal delta. The value as a signed 16-bit number, shifted right by 2,
/// is an offset that changes a running vector index. MorphMaker reads the entry the same way (BGEO.cs lines 326-330)
/// and writes it as <c>(offset &lt;&lt; 2) + flags</c> (lines 332-337). The writer of MakeBGEO adds the position vector,
/// then the normal vector (MakeBGEO.cs lines 283-293), and the preview reads them in that order (PreviewControl.cs
/// lines 305-316). So this reading is confirmed by an independent implementation, besides the game data below. <see cref="BlendGeometryResource.ResolveVectorIndexes"/> applies
/// the rule:</para>
/// <list type="bullet">
/// <item>The running index starts at 0. Each entry adds its offset, also an entry with no flag. In game data, an entry
/// with no flag is always 0.</item>
/// <item>At the start of each LOD after the first, the running index also gets the
/// <see cref="BlendGeometryLod.VectorCount"/> of the LOD before it (MorphMaker BGEO.cs lines 126-140, and the writer
/// in MakeBGEO.cs lines 299-305).</item>
/// <item>A flagged entry has its position delta at <c>Vectors[index]</c>. Its normal delta is at
/// <c>Vectors[index + 1]</c> when both flags are set, else at <c>Vectors[index]</c> (MorphMaker PreviewControl.cs
/// lines 305-316).</item>
/// </list>
/// <para>Game data proves the rule (issue #104, game version 1.130.60.1030, 4,776 BGEO resources in all packages of
/// the install). With the rule, every vector of every flagged entry lies inside the vector range of its own LOD, in all
/// 4,776 resources. With one running index and no step at a LOD boundary, 4,704 resources have an index outside the
/// range of its LOD. The 15,277,632 flags (one vector each) point at 15,277,632 different vectors, so no vector is
/// shared. The game files differ from what MorphMaker writes in two ways. The vectors of a LOD are not in vertex order,
/// so offsets are often negative. And 2,321,564 of the 17,599,196 vectors are not referenced by any entry, so the flags
/// of a LOD do not always use all of its <see cref="BlendGeometryLod.VectorCount"/> vectors.</para>
/// </remarks>
/// <param name="Value">The raw packed value.</param>
public readonly record struct BlendMapEntry(ushort Value)
{
    /// <summary>Bit 0: the vertex has a position delta.</summary>
    public bool HasPositionDelta => (Value & 1) != 0;

    /// <summary>Bit 1: the vertex has a normal delta.</summary>
    public bool HasNormalDelta => (Value & 2) != 0;

    /// <summary>
    /// The value as a signed 16-bit number, shifted right by 2 (bits 2-15, signed): the change of the running vector
    /// index (see the remarks of <see cref="BlendMapEntry"/>). The offset has 14 bits, so the range is -8192 to 8191.
    /// The MorphMaker writer truncates a larger offset without a check (MakeBGEO.cs line 304, BGEO.cs line 334).
    /// </summary>
    public int IndexOffset => (short)Value >> 2;

    /// <summary>The raw value in hex, then the flags and the offset, for example <c>0x0E49 (position, offset +914)</c>.</summary>
    public override string ToString()
    {
        string flags = (HasPositionDelta, HasNormalDelta) switch
        {
            (true, true) => "position, normal",
            (true, false) => "position",
            (false, true) => "normal",
            _ => "no delta",
        };
        return string.Create(CultureInfo.InvariantCulture, $"0x{Value:X4} ({flags}, offset {IndexOffset:+0;-0;0})");
    }
}

/// <summary>
/// One packed delta vector (three raw <c>uint16</c> components, written back unchanged).
/// Source: no legacy parser; layout verified against game data (see <see cref="BlendGeometryResource"/> remarks).
/// </summary>
/// <remarks>
/// In game data the components cluster tightly around 0x8000 (about 90% in 0x8000-0x8FFF, about 10% in
/// 0x7000-0x7FFF). TS4 MorphMaker decodes each component as <c>((value ^ 0x8000) &lt;&lt; 16 &gt;&gt; 16) / 8000</c>, that
/// is the value with the sign bit flipped, taken as a signed 16-bit number and divided by 8000
/// (legacy_references/TS4MorphMaker/src/BGEO.cs lines 351-365). <see cref="ToDelta"/> gives that value and
/// <see cref="TryFromDelta"/> is its inverse. The factor 8000 is the one of MorphMaker; it is not checked against
/// game meshes.
/// </remarks>
/// <param name="X">Raw X component.</param>
/// <param name="Y">Raw Y component.</param>
/// <param name="Z">Raw Z component.</param>
public readonly record struct BlendVector(ushort X, ushort Y, ushort Z)
{
    /// <summary>The three raw components in hex, for example <c>(0x8000, 0x8001, 0x7FFF)</c>.</summary>
    public override string ToString() => $"(0x{X:X4}, 0x{Y:X4}, 0x{Z:X4})";

    /// <summary>The number of raw steps for one unit of length: a component is the delta times 8000.</summary>
    public static float DeltaScale => 8000f;

    /// <summary>
    /// The three components as a delta: each raw component with the sign bit flipped, taken as a signed 16-bit number
    /// and divided by <see cref="DeltaScale"/>.
    /// </summary>
    /// <remarks>Source: legacy_references/TS4MorphMaker/src/BGEO.cs lines 351-365 (<c>TranslatedVector</c>).</remarks>
    public (float X, float Y, float Z) ToDelta() => (Decode(X), Decode(Y), Decode(Z));

    /// <summary>
    /// Makes the vector of a delta: each component is multiplied by <see cref="DeltaScale"/> (in 32-bit float),
    /// rounded to the nearest integer (a half goes to the even one), and stored as a signed 16-bit number with the
    /// sign bit flipped.
    /// </summary>
    /// <param name="x">The X component of the delta.</param>
    /// <param name="y">The Y component of the delta.</param>
    /// <param name="z">The Z component of the delta.</param>
    /// <param name="vector">The vector, or the default value when the method returns false.</param>
    /// <returns>True when every component fits: the scaled value rounds to a number from -32768 to 32767, which is a
    /// delta from -4.096 to 4.0959. False for a larger delta, NaN or infinity.</returns>
    /// <remarks>
    /// Source: legacy_references/TS4MorphMaker/src/BGEO.cs lines 394-402 (<c>Vector(float[])</c>).
    /// Planned difference from legacy: MorphMaker takes the low 16 bits of <c>Convert.ToInt32(v * 8000f) ^ 0x8000</c>
    /// with no check, so a larger delta wraps to a wrong value without a message, and NaN or a value beyond the range
    /// of <c>int</c> throws an <see cref="OverflowException"/>. This method gives false for all of them, so that a
    /// caller can refuse the data. For a delta that fits, the result is the one of MorphMaker.
    /// </remarks>
    public static bool TryFromDelta(float x, float y, float z, out BlendVector vector)
    {
        if (TryEncode(x, out ushort ex) && TryEncode(y, out ushort ey) && TryEncode(z, out ushort ez))
        {
            vector = new BlendVector(ex, ey, ez);
            return true;
        }

        vector = default;
        return false;
    }

    private static float Decode(ushort raw) => (short)(raw ^ 0x8000) / DeltaScale;

    private static bool TryEncode(float value, out ushort raw)
    {
        // float * float is a float, as in MorphMaker; Math.Round with ToEven is what Convert.ToInt32(double) does.
        double scaled = Math.Round((double)(value * DeltaScale), MidpointRounding.ToEven);
        if (!(scaled >= short.MinValue && scaled <= short.MaxValue))
        {
            raw = 0;
            return false;
        }

        raw = (ushort)((ushort)(short)scaled ^ 0x8000);
        return true;
    }
}
