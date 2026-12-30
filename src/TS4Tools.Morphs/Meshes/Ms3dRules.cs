// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 32-37 (the limits that legacy declares), lines 236-341
// (the read constructor, which checks nothing) and lines 343-423 (Write, which checks nothing).
// Legacy has no counterpart for these rules: it reads any value and writes any state. The reader and the writer
// share them here, so that the writer refuses exactly what the reader refuses (DECISIONS.md D-0025). Each rule
// is a planned difference from legacy; Ms3dReader gives the reasons.
//
// The limits. Legacy declares MAX_VERTICES = 65535, MAX_TRIANGLES = 65535, MAX_GROUPS = 128, MAX_MATERIALS = 128,
// MAX_JOINTS = 128 and MAX_KEYFRAMES = 216 (lines 32-37), and uses only the first two, in the MS3D export (lines
// 446-457). It reads and writes any count. The limits here are those of the fields of the file, so that the reader
// opens every file that MorphMaker writes:
// - Vertices and triangles: 65,535 (MaxCount), the same as MAX_VERTICES and MAX_TRIANGLES; the count is 16 bits.
// - Groups: 256 (MaxGroups). Planned difference from legacy: MAX_GROUPS is 128, but legacy never checks it, and the
//   export of MorphMaker writes one group for each GEOM it is given. A triangle names its group in one byte, so 256
//   is the most groups that triangles can name.
// - Materials: 65,535 (MaxCount), the 16-bit count. Planned difference from legacy: MAX_MATERIALS is 128 and not
//   used. A group names its material in a signed byte, so only the first 128 can be named, but a file can list more.
// - Joints: 65,535 in a file (MaxCount), the 16-bit count, and 255 that a vertex can name (MaxIndexedJoints, the
//   limit of the export). Planned difference from legacy: MAX_JOINTS is 128 and not used, and MorphMaker writes 130
//   joints for the horse rigs (see IsJointIndex). The joint index of a vertex is one byte, and 255 means none.
// - Key frames: 65,535 of each kind for a joint (MaxCount), the 16-bit count. Planned difference from legacy:
//   MAX_KEYFRAMES is 216 and not used, and the export of MorphMaker writes no key frame (lines 962-965).

namespace TS4Tools.Morphs.Meshes;

/// <summary>The sizes and rules of the MS3D format that the reader and the writer share.</summary>
internal static class Ms3dRules
{
    /// <summary>The 10 bytes at the start of every MS3D file.</summary>
    public static ReadOnlySpan<byte> Id => "MS3D000000"u8;

    /// <summary>The size of the header: the id and the version.</summary>
    public const int HeaderSize = 14;

    /// <summary>The size of a vertex.</summary>
    public const int VertexSize = 15;

    /// <summary>The size of a triangle.</summary>
    public const int TriangleSize = 70;

    /// <summary>The smallest size of a group: flags, name, triangle count and material index.</summary>
    public const int MinGroupSize = 1 + Ms3dText.NameSize + 2 + 1;

    /// <summary>The size of a material.</summary>
    public const int MaterialSize = Ms3dText.NameSize + (16 * 4) + 4 + 4 + 1 + (2 * Ms3dText.PathSize);

    /// <summary>The size of the animation fields: fps, current time and total frames.</summary>
    public const int AnimationSize = 12;

    /// <summary>The smallest size of a joint: flags, two names, rotation, position and the two key frame counts.</summary>
    public const int MinJointSize = 1 + (2 * Ms3dText.NameSize) + 12 + 12 + 2 + 2;

    /// <summary>The size of a key frame.</summary>
    public const int KeyframeSize = 16;

    /// <summary>The smallest size of a comment: the index and the length.</summary>
    public const int MinCommentSize = 8;

    /// <summary>The size of a joint colour.</summary>
    public const int JointColorSize = 12;

    /// <summary>The size of the model extra of subversion 1.</summary>
    public const int ModelExtraSize = 12;

    /// <summary>The largest count of a 16-bit count field.</summary>
    public const int MaxCount = ushort.MaxValue;

    /// <summary>The largest number of groups: a triangle names its group in one byte.</summary>
    /// <remarks>
    /// Planned difference from legacy: legacy_references/TS4MorphMaker/src/MS3D.cs line 34 declares
    /// <c>MAX_GROUPS = 128</c> and never uses it (only MAX_VERTICES and MAX_TRIANGLES are used, lines 446-457). The
    /// limit here is that of the group byte of a triangle, so that the reader opens every file that MorphMaker
    /// writes; the top of the file lists the other limits.
    /// </remarks>
    public const int MaxGroups = 256;

    /// <summary>True for a version that the reader takes.</summary>
    public static bool IsVersion(int version) => version is 3 or 4;

    /// <summary>
    /// True for a joint index byte of a vertex or a vertex extra: <see cref="Ms3dVertex.NoJoint"/> (the byte of -1)
    /// or the index of a joint, read as an unsigned byte.
    /// </summary>
    /// <remarks>
    /// TS4 MorphMaker writes the joint index as <c>(sbyte)i</c> (legacy_references/TS4MorphMaker/src/MS3D.cs lines
    /// 1339-1346), so joints 128 to 254 of a rig with more than 128 joints are the bytes 0x80 to 0xFE. The game rigs
    /// of horses (ahRig and chRig) have 130 joints after the filter of MS3D.cs lines 427-437, and MorphMaker exports
    /// horse meshes with them (PreviewControl.cs line 1222), so such files exist. Planned difference from legacy:
    /// legacy reads the byte as signed and maps a negative value to joint 0 (GEOM.cs line 1026), which moves the
    /// weight of joints 128 to 254 to joint 0. This rule reads the byte that MorphMaker wrote as the index of that
    /// joint.
    /// </remarks>
    public static bool IsJointIndex(byte index, int jointCount) => index == Ms3dVertex.NoJoint || index < jointCount;

    /// <summary>The largest number of joints whose every index a joint index byte can give: 255 (0xFF is none).</summary>
    public const int MaxIndexedJoints = Ms3dVertex.NoJoint;

    /// <summary>True for the material index of a group: -1 (none) or the index of a material.</summary>
    public static bool IsMaterialIndex(sbyte index, int materialCount) =>
        index == -1 || (index >= 0 && index < materialCount);

    // The rules of the indices as the end of a message, after "X has the ... index N, ". The reader, the writer and
    // the import give the same text for the same rule, and each text is true for every value that breaks the rule.

    /// <summary>
    /// The rule of <see cref="IsJointIndex"/> for a message: "but it must be 255 (none) or an index below the 3
    /// joints of the file".
    /// </summary>
    /// <param name="jointCount">The number of joints.</param>
    /// <param name="holder">"file" or "model".</param>
    public static string JointIndexRule(int jointCount, string holder) => jointCount == 0
        ? MessageText.Format($"but it must be 255 (none), because the {holder} has no joints")
        : MessageText.Format($"but it must be 255 (none) or an index below the {MessageText.Count(jointCount, "joint", "joints")} of the {holder}");

    /// <summary>
    /// The rule of <see cref="IsMaterialIndex"/> for a message: "but it must be -1 (none) or an index below the 2
    /// materials of the file".
    /// </summary>
    /// <param name="materialCount">The number of materials.</param>
    /// <param name="holder">"file" or "model".</param>
    public static string MaterialIndexRule(int materialCount, string holder) => materialCount == 0
        ? MessageText.Format($"but it must be -1 (none), because the {holder} has no materials")
        : MessageText.Format($"but it must be -1 (none) or an index below the {MessageText.Count(materialCount, "material", "materials")} of the {holder}");

    /// <summary>
    /// The rule of the index of a group, material or joint comment for a message: "but it must be an index below the
    /// 3 groups of the file", or "but the file has no groups".
    /// </summary>
    /// <param name="count">The number of elements of the kind.</param>
    /// <param name="one">The kind, for one element: "group", "material" or "joint".</param>
    /// <param name="many">The kind, for more elements.</param>
    /// <param name="holder">"file" or "model".</param>
    public static string CommentIndexRule(int count, string one, string many, string holder) => count == 0
        ? MessageText.Format($"but the {holder} has no {many}")
        : MessageText.Format($"but it must be an index below the {MessageText.Count(count, one, many)} of the {holder}");

    /// <summary>True for a comment subversion that the reader takes (0: no data, 1: the comment lists).</summary>
    public static bool IsCommentSubversion(int subversion) => subversion is 0 or 1;

    /// <summary>True for a vertex extra subversion that the reader takes (0 to 3).</summary>
    public static bool IsVertexExtraSubversion(int subversion) => subversion is >= 0 and <= 3;

    /// <summary>True for a joint extra subversion that the reader takes (0: no data, 1: a colour for each joint).</summary>
    public static bool IsJointExtraSubversion(int subversion) => subversion is 0 or 1;

    /// <summary>True for a model extra subversion that the reader takes (0: no data, 1: the model extra).</summary>
    public static bool IsModelExtraSubversion(int subversion) => subversion is 0 or 1;

    /// <summary>The size of one vertex extra of a subversion (0 to 3).</summary>
    public static int VertexExtraSize(int subversion) => subversion switch
    {
        0 => 0,
        1 => 6,
        2 => 10,
        _ => 14,
    };

    /// <summary>True for a float that the reader takes: not NaN and not infinite.</summary>
    public static bool IsFinite(float value) => float.IsFinite(value);

    /// <summary>True when every value of the vector is finite.</summary>
    public static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);

    /// <summary>True when every value of the vector is finite.</summary>
    public static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    /// <summary>True when every value of the vector is finite.</summary>
    public static bool IsFinite(Vector4 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
}
