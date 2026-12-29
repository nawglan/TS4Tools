// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 32-37 (the limits of the format), lines 236-341
// (the read constructor, which checks nothing) and lines 343-423 (Write, which checks nothing).
// Legacy has no counterpart for these rules: it reads any value and writes any state. The reader and the writer
// share them here, so that the writer refuses exactly what the reader refuses (DECISIONS.md D-0025). Each rule
// is a planned difference from legacy; Ms3dReader gives the reasons.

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
