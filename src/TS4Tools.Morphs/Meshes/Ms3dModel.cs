// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 28-75 (the fields of the model) and lines 77-234
// (the accessors). Legacy keeps arrays with separate counts; this model keeps lists and the writer writes the
// counts from them. The legacy accessors that only repeat a list (NumberVertices, VertexArray, getVertex,
// getFace, getGroupName, GroupFaceIndices, GetGroupComment, ...) are the lists themselves here, and JointsList
// (a text for a dialog) is not ported. GetBones, GetBoneWeights, MaxVertexId, GroupVertexRange and
// GroupVertexCount are ported, for the GEOM import.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// A MilkShape 3D (MS3D) model as TS4 MorphMaker reads and writes it: vertices, triangles, groups, materials,
/// joints with key frames, and the optional sections after the joints (comments, vertex extras, joint colours
/// and the model extra).
/// </summary>
/// <remarks>
/// <para><see cref="Ms3dReader"/> makes one from a file and <see cref="Ms3dWriter"/> writes one. A model that was
/// read and not changed writes the same bytes.</para>
/// <para>The optional sections follow the joints in a fixed order. A file can end before any of them, and then
/// that section and the later ones are absent: their subversion is null. A subversion of 0 means that the
/// section is present and stores no data.</para>
/// </remarks>
public sealed class Ms3dModel
{
    /// <summary>The file version: 4, or 3 (an older MilkShape version with the same layout).</summary>
    public int Version { get; set; } = 4;

    /// <summary>The vertices.</summary>
    public List<Ms3dVertex> Vertices { get; } = [];

    /// <summary>The triangles.</summary>
    public List<Ms3dTriangle> Triangles { get; } = [];

    /// <summary>The groups (at most 256, because a triangle names its group in one byte).</summary>
    public List<Ms3dGroup> Groups { get; } = [];

    /// <summary>The materials.</summary>
    public List<Ms3dMaterial> Materials { get; } = [];

    /// <summary>The frames per second of the animation. A new model has 24, as a model of MorphMaker.</summary>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 598-600
    public float AnimationFps { get; set; } = 24f;

    /// <summary>The current time of the animation.</summary>
    public float CurrentTime { get; set; }

    /// <summary>The number of frames of the animation.</summary>
    public int TotalFrames { get; set; }

    /// <summary>The joints.</summary>
    public List<Ms3dJoint> Joints { get; } = [];

    /// <summary>
    /// The comment subversion: null when the file has no comment section, 0 when the section stores no comment,
    /// 1 when it stores the comment lists. The comment lists and <see cref="ModelComment"/> must be empty unless
    /// it is 1.
    /// </summary>
    public int? CommentSubversion { get; set; }

    /// <summary>The comments of groups; the index of each names a group.</summary>
    public List<Ms3dComment> GroupComments { get; } = [];

    /// <summary>The comments of materials; the index of each names a material.</summary>
    public List<Ms3dComment> MaterialComments { get; } = [];

    /// <summary>The comments of joints; the index of each names a joint.</summary>
    public List<Ms3dComment> JointComments { get; } = [];

    /// <summary>The comment of the model, or null for none.</summary>
    public Ms3dComment? ModelComment { get; set; }

    /// <summary>
    /// The vertex extra subversion: null when the file has no such section, 0 when it stores no extra, 1 (joints
    /// and weights), 2 (and a vertex ID) or 3 (and a tag value). For 1 to 3 <see cref="VertexExtras"/> has one
    /// extra for each vertex, otherwise it is empty.
    /// </summary>
    public int? VertexExtraSubversion { get; set; }

    /// <summary>The vertex extras, one for each vertex in vertex order, or none.</summary>
    public List<Ms3dVertexExtra> VertexExtras { get; } = [];

    /// <summary>
    /// The joint extra subversion: null when the file has no such section, 0 when it stores no colour, 1 when it
    /// stores <see cref="JointColors"/>, one for each joint.
    /// </summary>
    public int? JointExtraSubversion { get; set; }

    /// <summary>The colour (RGB) of each joint in joint order, or none.</summary>
    public List<Vector3> JointColors { get; } = [];

    /// <summary>
    /// The model extra subversion: null when the file has no such section, 0 when it stores no data, 1 when it
    /// stores <see cref="ModelExtra"/>, which must then be set (and otherwise null).
    /// </summary>
    public int? ModelExtraSubversion { get; set; }

    /// <summary>The model extra, or null.</summary>
    public Ms3dModelExtra? ModelExtra { get; set; }

    /// <summary>
    /// The four joints of a vertex: <see cref="Ms3dVertex.BoneId"/>, then the three joints of its extra, each as the
    /// index of a joint or -1. A joint that the model does not give, and the byte <see cref="Ms3dVertex.NoJoint"/>,
    /// are -1.
    /// </summary>
    /// <param name="vertexIndex">The index of the vertex.</param>
    /// <returns>Four joint indices, each -1 for none.</returns>
    /// <remarks>
    /// <para>Legacy gives 0 for the three joints of a vertex with no extra (MS3D.cs lines 192-203), which names joint 0
    /// with weight 0, and throws when the file has a vertex extra section of subversion 0 (the extras are null).
    /// Planned difference from legacy: such a joint is -1, the "no joint" of the format; the weight is 0 in both
    /// cases, so a skin built from it is the same.</para>
    /// <para>Legacy returns the signed bytes, so joints 128 to 254 of a rig with more than 128 joints are negative.
    /// Planned difference from legacy: each byte other than <see cref="Ms3dVertex.NoJoint"/> is the unsigned index of
    /// its joint (see <see cref="Ms3dVertex.BoneId"/>).</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The index names no vertex.</exception>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 192-203
    public int[] GetBones(int vertexIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(vertexIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(vertexIndex, Vertices.Count);
        int[] bones = [JointOf(Vertices[vertexIndex].BoneId), -1, -1, -1];
        if (vertexIndex < VertexExtras.Count)
        {
            var extra = VertexExtras[vertexIndex];
            bones[1] = JointOf(extra.Bone1);
            bones[2] = JointOf(extra.Bone2);
            bones[3] = JointOf(extra.Bone3);
        }

        return bones;
    }

    /// <summary>
    /// The four weights of a vertex in percent, in the order of <see cref="GetBones"/>: {100, 0, 0, 0} for a vertex
    /// with no extra, else the three stored weights and the rest.
    /// </summary>
    /// <param name="vertexIndex">The index of the vertex.</param>
    /// <returns>Four weights in percent.</returns>
    /// <remarks>
    /// <para>Legacy computes the fourth weight as <c>(byte)(100 - sum)</c>, which wraps to a large value when the
    /// three stored weights add up to more than 100 (MS3D.cs line 1226). Planned difference from legacy: the
    /// fourth weight is 0 then.</para>
    /// <para>Legacy reads the weights of every subversion as percent. MilkShape stores weights of 0 to 255 in
    /// subversion 1 and percent from subversion 2 on, and the MS3D loader of Irrlicht
    /// (source/Irrlicht/CMS3DMeshFileLoader.cpp: a factor of 1/255 for subversion 1, 1/100 for the others)
    /// reads them so. MorphMaker writes subversion 2 and 3 only (MS3D.cs lines 511-522). Planned difference from
    /// legacy: for subversion 1 each weight, the fourth one 255 minus the sum (at least 0), is converted to percent,
    /// rounded to the nearest whole number; the four may then add up to 99 or 101.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The index names no vertex.</exception>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 205-220 and 1223-1226
    public byte[] GetBoneWeights(int vertexIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(vertexIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(vertexIndex, Vertices.Count);
        if (vertexIndex >= VertexExtras.Count)
            return [100, 0, 0, 0];

        var extra = VertexExtras[vertexIndex];
        int sum = extra.Weight0 + extra.Weight1 + extra.Weight2;
        if (VertexExtraSubversion == 1)
        {
            return
            [
                ToPercent(extra.Weight0), ToPercent(extra.Weight1), ToPercent(extra.Weight2),
                ToPercent(Math.Max(0, byte.MaxValue - sum)),
            ];
        }

        return [extra.Weight0, extra.Weight1, extra.Weight2, (byte)Math.Max(0, 100 - sum)];
    }

    /// <summary>The largest vertex ID of the vertex extras, or 0 when no extra has one.</summary>
    /// <remarks>
    /// Legacy throws when the extras or their vertex IDs are null (subversion 0 or 1; MS3D.cs lines 164-175).
    /// Planned difference from legacy: an extra with no vertex ID counts as none.
    /// </remarks>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 164-175
    public uint MaxVertexId
    {
        get
        {
            uint max = 0;
            foreach (var extra in VertexExtras)
            {
                if (extra.VertexId is { } id && id > max)
                    max = id;
            }

            return max;
        }
    }

    /// <summary>
    /// The lowest and highest vertex index of the triangles whose <see cref="Ms3dTriangle.GroupIndex"/> is the
    /// group, or null when no triangle names the group.
    /// </summary>
    /// <param name="groupIndex">The index of the group.</param>
    /// <returns>The range, or null.</returns>
    /// <remarks>
    /// Legacy returns {int.MaxValue, -1} for a group with no triangle (MS3D.cs lines 100-113). Planned difference
    /// from legacy: null, so that no caller computes a count from those values.
    /// </remarks>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 100-113
    public (int Min, int Max)? GroupVertexRange(int groupIndex)
    {
        int min = int.MaxValue, max = -1;
        foreach (var triangle in Triangles)
        {
            if (triangle.GroupIndex != groupIndex)
                continue;
            foreach (ushort index in triangle.VertexIndices)
            {
                min = Math.Min(min, index);
                max = Math.Max(max, index);
            }
        }

        return max < 0 ? null : (min, max);
    }

    /// <summary>
    /// The number of vertices in the range of <see cref="GroupVertexRange"/>, or 0 when no triangle names the group.
    /// </summary>
    /// <param name="groupIndex">The index of the group.</param>
    /// <returns>The number of vertex indices from the lowest to the highest one.</returns>
    /// <remarks>
    /// Legacy gives -1 - int.MaxValue + 1 for a group with no triangle (MS3D.cs lines 119-123). Planned difference
    /// from legacy: 0.
    /// </remarks>
    // Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 119-123
    public int GroupVertexCount(int groupIndex) =>
        GroupVertexRange(groupIndex) is { } range ? range.Max - range.Min + 1 : 0;

    private static int JointOf(byte index) => index == Ms3dVertex.NoJoint ? -1 : index;

    private static byte ToPercent(int weight255) =>
        (byte)Math.Round(weight255 * 100.0 / byte.MaxValue, MidpointRounding.AwayFromZero);
}
