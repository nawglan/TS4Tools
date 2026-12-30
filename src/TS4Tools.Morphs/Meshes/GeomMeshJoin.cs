// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1791-1958 (AppendMesh), with the accessors that the
// exports read: getVertexID, getPosition, getNormal, getUV, getBones, getBoneWeights and getTagval (lines 625-660),
// getFaceIndices (lines 661-664), hasUVset (lines 542-545), hasVertexIDs and hasTags (lines 265-271 and 318-324),
// and the weight reading of Bones.ReadWeights (lines 2423-2448).
//
// Legacy builds one joined GEOM; this class gives the arrays of that GEOM that the exports read, without a GEOM.
// For two or more meshes the bone list is the list of the first mesh followed by each hash of a later mesh that
// the list does not hold yet, and every bone assignment of every mesh with a weight above 0 and an index into its
// own list becomes the index of its hash in that list; any other assignment becomes 0 (lines 1817-1868). AppendMesh
// of a third mesh repeats this on the joined mesh, which gives the same result as one pass over all meshes: the
// earlier indices already name the first copy of their hash in a list that only grows at its end. A single mesh
// keeps its assignments.
//
// Planned differences from legacy:
// - A mesh that lacks what the export needs (a position, a normal, the UV set, vertex IDs, bone assignments)
//   makes legacy throw a NullReferenceException or IndexOutOfRangeException, or show a dialog. This class throws
//   an ArgumentException that names the group (its number and name), the mesh and the vertex.
// - AppendMesh copies the tag values and the vertex IDs of the second mesh only when the first has them, and
//   throws when only the first has them (lines 1875-1880 for the tag values, 1881-1886 for the vertex IDs). This
//   class refuses a group whose meshes differ in this, so that no value is dropped without a word.
// - A face index that names no vertex makes legacy throw later. This class refuses it.
// - AppendMesh stores the new bone index in a byte. A joined list of more than 256 bones would wrap; this class
//   refuses it.
// - Version 5 weights are floats; legacy stores (byte)Math.Min(w * 255f, 255f) (lines 2427-2431), whose cast is not
//   defined for a negative value or NaN. This class gives 0 for those.

using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Morphs.Meshes;

/// <summary>The data of the meshes of one <see cref="GeomMeshGroup"/>, joined as GEOM.AppendMesh joins them.</summary>
internal sealed class GeomMeshJoin
{
    private GeomMeshJoin(GeomMeshGroup group, int groupNumber)
    {
        Group = group;
        GroupNumber = groupNumber;
    }

    public GeomMeshGroup Group { get; }

    /// <summary>The number of the group in the list of the caller, counted from 1, for the messages.</summary>
    public int GroupNumber { get; }

    /// <summary>The first mesh: its vertex formats, TGI list and shader describe the joined mesh.</summary>
    public GeomBlock First => Group.Blocks[0];

    public List<Vector3> Positions { get; } = [];

    public List<Vector3> Normals { get; } = [];

    /// <summary>The texture coordinates of the UV set, as stored (no change of U or V), or null when not asked.</summary>
    public List<Vector2>? TextureCoordinates { get; private set; }

    /// <summary>The vertex IDs, or null when the meshes have none.</summary>
    public List<uint>? VertexIds { get; private set; }

    /// <summary>The tag values, or null when the meshes have none.</summary>
    public List<uint>? TagValues { get; private set; }

    /// <summary>The four bone assignments of each vertex, or null when not asked.</summary>
    public List<byte[]>? Bones { get; private set; }

    /// <summary>The four weights (0 to 255) of each vertex, or null when not asked.</summary>
    public List<byte[]>? Weights { get; private set; }

    /// <summary>The bone hashes that the assignments index.</summary>
    public List<uint> BoneHashes { get; } = [];

    /// <summary>The faces, as indices into the joined vertices.</summary>
    public List<(int A, int B, int C)> Faces { get; } = [];

    /// <summary>True when the joined mesh has vertex IDs (legacy hasVertexIDs: the entry and a vertex).</summary>
    public bool HasVertexIds => VertexIds is { Count: > 0 };

    /// <summary>True when the joined mesh has tag values (legacy hasTags: the entry and a vertex).</summary>
    public bool HasTagValues => TagValues is { Count: > 0 };

    /// <summary>Joins the meshes of a group.</summary>
    /// <param name="group">The group.</param>
    /// <param name="groupNumber">The number of the group in the list of the caller, counted from 1.</param>
    /// <param name="uvSet">The index of the UV set to read (0 for the first), or -1 for none.</param>
    /// <param name="bones">True to read the bone assignments and weights.</param>
    /// <exception cref="ArgumentException">A mesh lacks what was asked, or the meshes cannot be joined.</exception>
    public static GeomMeshJoin Create(GeomMeshGroup group, int groupNumber, int uvSet, bool bones)
    {
        var join = new GeomMeshJoin(group, groupNumber);
        var blocks = group.Blocks;

        bool ids = HasUsage(blocks[0], GeomUsageType.VertexID);
        bool tags = HasUsage(blocks[0], GeomUsageType.Color);
        for (int b = 1; b < blocks.Count; b++)
        {
            if (HasUsage(blocks[b], GeomUsageType.VertexID) != ids)
                throw join.Error(b, $"and GEOM 1 differ: one has vertex IDs and the other has none; join only GEOMs that agree");
            if (HasUsage(blocks[b], GeomUsageType.Color) != tags)
                throw join.Error(b, $"and GEOM 1 differ: one has tag values and the other has none; join only GEOMs that agree");
        }

        join.VertexIds = ids ? [] : null;
        join.TagValues = tags ? [] : null;
        join.TextureCoordinates = uvSet >= 0 ? [] : null;
        if (bones)
        {
            join.Bones = [];
            join.Weights = [];
        }

        // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1819-1827
        if (bones)
        {
            join.BoneHashes.AddRange(blocks[0].BoneHashes?.Hashes ?? []);
            for (int b = 1; b < blocks.Count; b++)
            {
                foreach (uint hash in blocks[b].BoneHashes?.Hashes ?? [])
                {
                    if (!join.BoneHashes.Contains(hash))
                        join.BoneHashes.Add(hash);
                }
            }
        }

        for (int b = 0; b < blocks.Count; b++)
            join.Append(b, uvSet, bones, remap: blocks.Count > 1);
        return join;
    }

    private void Append(int blockIndex, int uvSet, bool bones, bool remap)
    {
        var block = Group.Blocks[blockIndex];
        int offset = Positions.Count;
        var vertices = block.Vertices?.Vertices ?? [];
        var hashes = block.BoneHashes?.Hashes ?? [];

        if (uvSet >= 0)
        {
            // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 542-545
            int uvCount = block.VertexFormats?.Formats.Count(f => f.Usage == GeomUsageType.UV) ?? 0;
            if (uvSet >= uvCount)
            {
                throw uvCount switch
                {
                    0 => Error(blockIndex, $"has no UV set with the index {uvSet}: it has no UV sets"),
                    1 => Error(blockIndex, $"has no UV set with the index {uvSet}: its one UV set has the index 0"),
                    _ => Error(blockIndex, $"has no UV set with the index {uvSet}: its {uvCount} UV sets have the indices 0 to {uvCount - 1}"),
                };
            }
        }

        for (int i = 0; i < vertices.Count; i++)
        {
            var vertex = vertices[i];
            var p = vertex.Position ?? throw Error(blockIndex, $"has no position at vertex {i + 1}");
            var n = vertex.Normal ?? throw Error(blockIndex, $"has no normal at vertex {i + 1}");
            Positions.Add(new Vector3(p.X, p.Y, p.Z));
            Normals.Add(new Vector3(n.X, n.Y, n.Z));

            if (TextureCoordinates is not null)
            {
                var uv = NthUv(vertex, uvSet) ?? throw Error(blockIndex, $"has no UV set with the index {uvSet} at vertex {i + 1}");
                TextureCoordinates.Add(new Vector2(uv.U, uv.V));
            }

            if (VertexIds is not null)
            {
                var id = vertex.GetElement(GeomUsageType.VertexID) as VertexIDElement
                    ?? throw Error(blockIndex, $"has no vertex ID at vertex {i + 1}");
                VertexIds.Add(id.Id);
            }

            if (TagValues is not null)
            {
                var tag = vertex.GetElement(GeomUsageType.Color) as ColorElement
                    ?? throw Error(blockIndex, $"has no tag value at vertex {i + 1}");
                TagValues.Add(unchecked((uint)tag.Argb));
            }

            if (bones)
            {
                var assignment = vertex.GetElement(GeomUsageType.BoneAssignment) as BoneAssignmentElement
                    ?? throw Error(blockIndex, $"has no bone assignments at vertex {i + 1}; the MS3D export needs them");
                byte[] weights = WeightsOf(vertex) ?? throw Error(blockIndex, $"has no bone weights at vertex {i + 1}; the MS3D export needs them");

                // The four assignment bytes in file order (legacy Bones.ReadAssignments, lines 2416-2422).
                byte[] boneBytes = new byte[4];
                BinaryPrimitives.WriteUInt32LittleEndian(boneBytes, assignment.Id);
                if (remap)
                {
                    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1829-1864
                    for (int k = 0; k < 4; k++)
                    {
                        if (weights[k] > 0 && boneBytes[k] < hashes.Count)
                        {
                            int index = BoneHashes.IndexOf(hashes[boneBytes[k]]);
                            if (index > byte.MaxValue)
                                throw Error(blockIndex,
                                    $"makes a joined bone list of {BoneHashes.Count} bones, but a GEOM bone index is one byte");
                            boneBytes[k] = (byte)index;
                        }
                        else
                        {
                            boneBytes[k] = 0;
                        }
                    }
                }

                Bones!.Add(boneBytes);
                Weights!.Add(weights);
            }
        }

        // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1909-1916
        var faces = block.Faces?.Faces ?? [];
        for (int f = 0; f < faces.Count; f++)
        {
            var face = faces[f];
            if (face.VertexIndex0 >= vertices.Count || face.VertexIndex1 >= vertices.Count ||
                face.VertexIndex2 >= vertices.Count)
                throw Error(blockIndex, $"has face {f + 1} with a vertex index that is not below its {MessageText.Count(vertices.Count, "vertex", "vertices")}");
            Faces.Add((offset + (int)face.VertexIndex0, offset + (int)face.VertexIndex1, offset + (int)face.VertexIndex2));
        }
    }

    /// <summary>The n-th UV element of a vertex: its UV sets are its UV elements in format order.</summary>
    private static UVElement? NthUv(GeomVertex vertex, int n)
    {
        int seen = 0;
        foreach (var element in vertex.Elements)
        {
            if (element is UVElement uv && seen++ == n)
                return uv;
        }

        return null;
    }

    /// <summary>The four weights of a vertex as legacy getBoneWeights gives them (0 to 255), or null.</summary>
    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2423-2448
    private static byte[]? WeightsOf(GeomVertex vertex) => vertex.GetElement(GeomUsageType.Weights) switch
    {
        WeightBytesElement w => [w.W1, w.W2, w.W3, w.W4],
        WeightsElement w => [FloatWeight(w.W1), FloatWeight(w.W2), FloatWeight(w.W3), FloatWeight(w.W4)],
        _ => null,
    };

    // Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2429-2430: (byte)(Math.Min(tmp * 255f, 255f)), a cast
    // that cuts off the fraction. NaN and a negative value give 0 (see the planned differences at the top).
    private static byte FloatWeight(float weight)
    {
        float scaled = Math.Min(weight * 255f, 255f);
        return scaled > 0f ? (byte)scaled : (byte)0;
    }

    private static bool HasUsage(GeomBlock block, GeomUsageType usage) =>
        block.VertexFormats?.Formats.Any(f => f.Usage == usage) ?? false;

    /// <summary>An error of a GEOM of the group; the message counts the GEOMs and the group from 1.</summary>
    private ArgumentException Error(int blockIndex, ref InvariantText text) =>
        MessageText.ArgumentError($"GEOM {blockIndex + 1} of {MessageText.Group(GroupNumber, Group.Name)} {text.ToStringAndClear()}.", null);
}
