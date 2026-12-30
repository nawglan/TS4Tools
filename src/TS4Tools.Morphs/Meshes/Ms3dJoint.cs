// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 910-1027 (Joint with its nested Keyframe at
// lines 922-940). The constructor from a rig bone (lines 944-966) is the GEOM export and is not here. Legacy
// keeps the key frames as arrays with separate counts; this model keeps them as lists, and the writer writes
// the counts from them.

namespace TS4Tools.Morphs.Meshes;

/// <summary>A key frame of a joint: a time and three values (angles in radians, or a local position).</summary>
/// <param name="Time">The time in seconds.</param>
/// <param name="Value">The rotation angles or the position.</param>
// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 922-940
public readonly record struct Ms3dKeyframe(float Time, Vector3 Value);

/// <summary>A joint (bone) of an MS3D model.</summary>
public sealed class Ms3dJoint
{
    private byte[] _rawName = new byte[Ms3dText.NameSize];
    private byte[] _rawParentName = new byte[Ms3dText.NameSize];

    /// <summary>Creates a joint with empty names, no parent and no key frame.</summary>
    public Ms3dJoint()
    {
    }

    /// <summary>Creates a joint with a name and the name of its parent.</summary>
    /// <param name="name">The name; at most 32 UTF-8 bytes.</param>
    /// <param name="parentName">The name of the parent joint, or an empty text for none; at most 32 UTF-8 bytes.</param>
    public Ms3dJoint(string name, string parentName)
    {
        Name = name;
        ParentName = parentName;
    }

    /// <summary>The flags (1 selected, 8 dirty).</summary>
    public byte Flags { get; set; }

    /// <summary>The 32 bytes of the name field as the file has them. The setter takes a copy.</summary>
    /// <exception cref="ArgumentException">The array does not have 32 bytes.</exception>
    public byte[] RawName
    {
        get => _rawName;
        set => _rawName = Ms3dText.CopyField(value, Ms3dText.NameSize, nameof(RawName));
    }

    /// <summary>The 32 bytes of the parent name field as the file has them. The setter takes a copy.</summary>
    /// <exception cref="ArgumentException">The array does not have 32 bytes.</exception>
    public byte[] RawParentName
    {
        get => _rawParentName;
        set => _rawParentName = Ms3dText.CopyField(value, Ms3dText.NameSize, nameof(RawParentName));
    }

    /// <summary>
    /// The name: the bytes of <see cref="RawName"/> up to the first NUL, as UTF-8 (legacy <c>JointName</c>).
    /// </summary>
    /// <remarks>
    /// Legacy <c>JointName</c> trims chars that are not letters, digits, punctuation or separators from both
    /// ends, and gives "(none)" for a name with no such char (MS3D.cs lines 942, 1306-1337). Planned difference
    /// from legacy: this view ends at the first NUL, the end of a C string, and gives an empty text for an empty
    /// name, so that the view of a name that was set is that name.
    /// </remarks>
    /// <exception cref="ArgumentException">The name has a NUL char, a lone surrogate, or more than 32 UTF-8 bytes.</exception>
    public string Name
    {
        get => Ms3dText.DecodeField(_rawName);
        set => _rawName = Ms3dText.EncodeField(value, Ms3dText.NameSize, nameof(Name));
    }

    /// <summary>The name of the parent joint, or an empty text for a root joint. It is not checked.</summary>
    /// <exception cref="ArgumentException">The name has a NUL char, a lone surrogate, or more than 32 UTF-8 bytes.</exception>
    public string ParentName
    {
        get => Ms3dText.DecodeField(_rawParentName);
        set => _rawParentName = Ms3dText.EncodeField(value, Ms3dText.NameSize, nameof(ParentName));
    }

    /// <summary>The rotation of the local reference matrix, as angles in radians.</summary>
    public Vector3 Rotation { get; set; }

    /// <summary>The position of the local reference matrix.</summary>
    public Vector3 Position { get; set; }

    /// <summary>The rotation key frames.</summary>
    public List<Ms3dKeyframe> RotationKeyframes { get; } = [];

    /// <summary>The translation key frames.</summary>
    public List<Ms3dKeyframe> TranslationKeyframes { get; } = [];
}
