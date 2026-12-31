// Source: legacy_references/TS4MorphMaker/src/MakeBoneDelta.cs lines 221-237 (SaveBone reads the nine values of the
// bone delta tab from the Tag of each text box, a double) and lines 353-375 (ClearBoneInfo: a new bone has all nine
// values 0), with the radio buttons of the angle unit and of the space at lines 238 and 241.

namespace TS4Tools.Morphs.BoneDeltas;

/// <summary>The unit of the rotation angles of a <see cref="BoneEdit"/>.</summary>
public enum BoneAngleUnit
{
    /// <summary>Degrees (the "Degrees" button of TS4 MorphMaker).</summary>
    Degrees = 0,

    /// <summary>Radians.</summary>
    Radians = 1,
}

/// <summary>The space of the offset, the scale and the rotation of a <see cref="BoneEdit"/>.</summary>
public enum BoneSpace
{
    /// <summary>The values are the ones that the bone delta stores.</summary>
    Local = 0,

    /// <summary>
    /// The values are turned by the global rotation of the parent bone of the rig (the "Global" button of TS4
    /// MorphMaker). See <see cref="BoneDeltaBuilder.ToAdjustment"/>.
    /// </summary>
    Global = 1,
}

/// <summary>
/// The values that a user gives for one bone of a bone delta (BOND), as the bone delta tab of TS4 MorphMaker holds
/// them: an offset, a scale and a rotation as Euler angles. A new edit has every value 0, which changes nothing.
/// </summary>
/// <remarks>
/// <para>The scale is a change: 0 keeps the size of the bone and 0.5 makes it 1.5 times as large, as MorphMaker reads
/// it. The rotation turns about X, then Y, then Z (the order of <c>Quaternion(Euler)</c> of MorphMaker), in the
/// <see cref="BoneAngleUnit"/> that the caller gives to <see cref="BoneDeltaBuilder"/>.</para>
/// <para>The values are double, as MorphMaker keeps them. The bone delta stores float values, so
/// <see cref="BoneDeltaBuilder.ToAdjustment"/> rounds them.</para>
/// </remarks>
public sealed record BoneEdit
{
    /// <summary>The FNV-32 hash of the bone name (<see cref="BoneDeltaBuilder.BoneHash"/>).</summary>
    public uint BoneHash { get; init; }

    /// <summary>The offset along X.</summary>
    public double OffsetX { get; init; }

    /// <summary>The offset along Y.</summary>
    public double OffsetY { get; init; }

    /// <summary>The offset along Z.</summary>
    public double OffsetZ { get; init; }

    /// <summary>The change of the scale along X (0 keeps the size).</summary>
    public double ScaleX { get; init; }

    /// <summary>The change of the scale along Y (0 keeps the size).</summary>
    public double ScaleY { get; init; }

    /// <summary>The change of the scale along Z (0 keeps the size).</summary>
    public double ScaleZ { get; init; }

    /// <summary>The rotation about X.</summary>
    public double RotationX { get; init; }

    /// <summary>The rotation about Y.</summary>
    public double RotationY { get; init; }

    /// <summary>The rotation about Z.</summary>
    public double RotationZ { get; init; }
}
