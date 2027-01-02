// Source: legacy_references/TS4MorphMaker/src/MakeBoneDelta.cs: SaveBone at lines 215-264 (the values of the user to
// an adjustment), ShowBoneInfo at lines 294-351 (an adjustment to the values of the user), Setup_Bone at lines 194-213
// (the rotation of the bone: RIG.Bone.MorphRotation, the identity for a bone that is not in the rig), BOND_Save_button_
// Click at lines 266-292 (the key of the BOND) and BOND_New_button_Click / BOND_NewBone_button_Click at lines 73-90 and
// 169-192 (a new BOND and a new adjustment, legacy_references/TS4MorphMaker/src/BOND.cs lines 90-94 and 174). The bone
// names come from the rigs (Form1.cs lines 200-210: boneNameDict maps each name to RIG.Bone.BoneHash).
//
// Planned differences from legacy:
// - The quaternion of an adjustment has the form of the game: (x, y, z, w - 1) of the unit quaternion (x, y, z, w) with
//   w at or above 0. So no rotation is (0, 0, 0, 0), and a small turn has a small W below 0. Game data decides this:
//   62 of the 63 adjustments of the base game (the BOND of Data/Client, 1.130.87.1020) that hold a rotation beside
//   a delta scale fit w = sqrt(1 - x*x - y*y - z*z) - 1 within 2e-7 (the other one has W 0), with turns of up to 83
//   degrees, and none holds a unit quaternion. The packs of that install add 275 such adjustments (the newest copy
//   of each key): 160 fit, and 115 (in EP04, EP11 and EP14) fit neither form, 73 of them with a W above 0. None is
//   of unit length. A test in the game agrees (2027-01-01, game 1.130.87.1220, pull request #417):
//   with (0, 0, 0, 1) on bones whose offset and scale are 0, the game turned those bones, and with (0, 0, 0, 0) it
//   did not. MorphMaker differs on both sides. SaveBone keeps the unit quaternion (lines 239-258), and its writer
//   stores that W, or 0 when none of X, Y and Z is above 0 (BOND.cs lines 203-210). ShowBoneInfo drops the stored
//   W: it calls Quaternion.Balance (line 316), which makes a W from X, Y and Z (as x*x - y*y - z*z, which is
//   right only for a turn about X). DECISIONS.md D-0024.
// - ToAdjustment writes that form. Its X, Y and Z are the values of MorphMaker, with the other sign when the W of
//   the unit quaternion is below 0 (the same rotation).
// - ToEdit reads that form: it adds 1 to W and divides by the length. A quaternion of unit length (within 1e-4) is
//   read as it is: the game has 10 such adjustments, all with the scale (1, 1, 1), and MorphMaker and TS4Tools
//   before this change wrote a unit quaternion. The writer of MorphMaker stores such a quaternion with W 0 when none
//   of X, Y and Z is above 0 (BOND.cs lines 203-210: for example each turn by an angle from -180 to 0 degrees about one axis). ToEdit reads
//   that form too: for a stored W of exactly 0 with no X, Y or Z above 0 and x*x + y*y + z*z at most 1, it takes
//   W = sqrt(1 - x*x - y*y - z*z), the W that MorphMaker dropped when it was not below 0. This test comes before
//   the test of the unit length. A file whose dropped W
//   was below 0 (for example a turn by -200 degrees about X, stored as (-0.985, 0, 0, 0)) comes back as the opposite
//   turn, here -160 degrees where the turn is 160. Balance of MorphMaker also makes a W that is not below 0. That form cannot be the
//   form of the game with a real turn (W 0 there means no turn), and no game adjustment has it with a part larger
//   than 1e-5. For such small parts both readings give the same turn. The 115 adjustments of the packs that fit neither form are read
//   by the same rule (1 is added to W), and no test in the game shows how the game reads them. The form of the
//   game has unit length for a turn by 120 degrees (W -0.5), so a stored W within 2e-4 of -0.5 is read as the form
//   of the game: ToAdjustment writes that for each turn by 120 degrees, for example a quarter turn about X and one
//   about Z. A unit quaternion with such a W (a file of MorphMaker for a turn by 240 degrees) is so read as the
//   opposite turn. So ToEdit gives other angles than MorphMaker shows for most adjustments with a rotation.
// - ToEdit follows ShowBoneInfo, which turns the offset back with currentRotation.Inverse() (line 319). The handlers of
//   the radio buttons (lines 377-428) use Conjugate() there, which differs in the last bits for a rotation of a rig that
//   is not exactly of unit length. ShowBoneInfo runs each time a bone is shown, so it is the reference.
// - A value of an edit that is not finite gives an ArgumentOutOfRangeException, and a result that a float cannot hold
//   gives a MorphBuildException. MorphMaker parses "NaN" and "Infinity" in some cultures and writes what results.
// - The instance of a name is the FNV-64 hash of the name in lower case with the invariant culture
//   (FnvHash.Fnv64). MorphMaker lowers the name with the culture of the system (FNV.cs line 80), which gives another
//   hash for a name with an I in Turkish. Build refuses a name that is empty or only white space, as MorphMaker does
//   (line 273), and a name with a char outside printable ASCII (MorphNames gives the reasons: the hash of MorphMaker
//   does not keep a char above U+007F, so that two names give one instance, and a control char does not show).
// - Build stores each adjustment as it is given, also its quaternion.

using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Geometry;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Morphs.BoneDeltas;

/// <summary>
/// Makes the adjustments of a bone delta (BOND) from the values of a user, gives the values of an adjustment back,
/// and makes a BOND resource, as the bone delta tab of TS4 MorphMaker does.
/// </summary>
/// <remarks>
/// <para>The rig comes from the caller (DECISIONS.md D-0027): <see cref="MorphRigs"/> finds the rig of a species and
/// an age in the game. The rig matters only for <see cref="BoneSpace.Global"/>: the values are then turned by the
/// global rotation of the parent bone. A bone that is not in the rig, and every bone when the rig is null, takes the
/// identity rotation, as in MorphMaker.</para>
/// <para>The arithmetic is the one of MorphMaker, in double precision, with its order of operations and its casts to
/// float, so that the offset and the scale of <see cref="ToAdjustment"/> have the bits of MorphMaker. The quaternion
/// is the rotation of MorphMaker in the form of the game (see <see cref="ToAdjustment"/>). A global scale is MorphMaker's estimate:
/// the length of each row of R^-1 * S, where R is the rotation of the parent and S the scale. It does not go back
/// exactly through <see cref="ToEdit"/> when R is not a turn by a multiple of 90 degrees, in MorphMaker as here.</para>
/// </remarks>
public static class BoneDeltaBuilder
{
    /// <summary>The flag that MorphMaker sets in the instance of a BOND that it names from a text.</summary>
    // Source: MakeBoneDelta.cs line 279
    public const ulong NameInstanceFlag = 0x8000000000000000UL;

    // The most adjustments that the BOND reader and writer take (BondBlock.MaxAdjustmentCount, internal to
    // TS4Tools.Wrappers). A test builds a BOND with this many and reads its data back.
    private const int MaxAdjustments = 10000;

    /// <summary>
    /// The hash of a bone name: the FNV-32 hash of the name in lower case. The game rigs store this hash for each bone
    /// (all 2,784 bones of the 13 rigs of <see cref="MorphRigs"/> in the game of December 2026).
    /// </summary>
    /// <param name="boneName">The bone name, for example <c>b__Head__</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="boneName"/> is null.</exception>
    // Source: Form1.cs lines 200-210 (MorphMaker takes the hash from the rig; FnvHash.Fnv32 gives the same value)
    public static uint BoneHash(string boneName) => FnvHash.Fnv32(boneName);

    /// <summary>
    /// The instance of a BOND that is named by a text: the FNV-64 hash of the text in lower case, with the flag
    /// <see cref="NameInstanceFlag"/>.
    /// </summary>
    /// <param name="name">The name (MorphMaker calls it the identifier), for example <c>mymod_longneck</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, only white space, or has a char outside
    /// printable ASCII.</exception>
    // Source: MakeBoneDelta.cs lines 271-281
    public static ulong InstanceOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        MorphNames.Check(name, "a BOND", nameof(name));
        return FnvHash.Fnv64(name) | NameInstanceFlag;
    }

    /// <summary>
    /// The adjustment of a BOND for the values of a user: the offset and the scale as MorphMaker saves a bone, and
    /// the rotation in the form of the game.
    /// </summary>
    /// <param name="edit">The values.</param>
    /// <param name="unit">The unit of the rotation angles.</param>
    /// <param name="space">The space of the values.</param>
    /// <param name="rig">The rig whose bone rotations <see cref="BoneSpace.Global"/> uses, or null.</param>
    /// <returns>A new adjustment with the hash of the edit.</returns>
    /// <remarks>
    /// <para>The angles become a quaternion q, scaled to unit length. With <see cref="BoneSpace.Local"/> the offset
    /// and the scale are stored as they are (rounded to float). With <see cref="BoneSpace.Global"/>, R is
    /// the global rotation of the parent of the bone in the rig: the quaternion becomes R* q R (unless it is the
    /// identity), the offset R* v R, and the scale the length of each row of R^-1 * (scale + 1), less 1.</para>
    /// <para>The stored quaternion is not q. It has the form of the game: (x, y, z, w - 1) of q with w at or above 0
    /// (q with the other sign when its w is below 0), and (0, 0, 0, 0) when X, Y and Z round to 0. So a turn by 5
    /// degrees about X is stored with W about -0.00095, not 0.99905. MorphMaker stores q, with W 0
    /// when none of X, Y and Z is above 0.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="edit"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> or <paramref name="space"/> is not a
    /// value of its enum, or a value of the edit is not finite.</exception>
    /// <exception cref="ArgumentException">With <see cref="BoneSpace.Global"/>: the rig has a null bone, or the parent
    /// chain of the bone is not valid (see <see cref="ToEdit"/>).</exception>
    /// <exception cref="MorphBuildException">A value of the result is too large for a float.</exception>
    // Source: MakeBoneDelta.cs lines 235-258
    public static SlotAdjustment ToAdjustment(BoneEdit edit, BoneAngleUnit unit, BoneSpace space, RigResource? rig)
    {
        ArgumentNullException.ThrowIfNull(edit);
        CheckOptions(unit, space);
        CheckFinite(edit);
        return ToAdjustmentWith(
            edit, unit, space, space == BoneSpace.Global ? MorphRotationOf(edit.BoneHash, rig) : MorphQuaternion.Identity);
    }

    /// <summary>
    /// <see cref="ToAdjustment"/> with the rotation of the bone
    /// given: <c>currentRotation</c> of MorphMaker. <see cref="BoneSpace.Local"/> does not read it. The golden tests
    /// call this, because the values of MorphMaker that they compare with were made from a rotation, not from a rig.
    /// </summary>
    internal static SlotAdjustment ToAdjustmentWith(BoneEdit edit, BoneAngleUnit unit, BoneSpace space, MorphQuaternion r)
    {

        double rx = edit.RotationX, ry = edit.RotationY, rz = edit.RotationZ;
        if (unit == BoneAngleUnit.Degrees)
        {
            // Source: line 238: rot * (Math.PI / 180f), the product of each angle with one double factor.
            double toRadians = Math.PI / 180f;
            (rx, ry, rz) = (rx * toRadians, ry * toRadians, rz * toRadians);
        }

        // Source: lines 239-240: the constructor scales the quaternion to unit length, and Normalize does it again.
        var q = MorphQuaternion.FromEuler(rx, ry, rz).Normalize();

        float offsetX, offsetY, offsetZ, scaleX, scaleY, scaleZ;
        if (space == BoneSpace.Global)
        {
            // Source: line 244
            if (!(q.IsIdentity || q.IsEmpty))
                q = r.Conjugate() * q * r;
            // Source: line 245: the offset is a Vector3 of doubles; its X getter casts to float (Geometry.cs line 36).
            var v = r.Conjugate().TimesVector(edit.OffsetX, edit.OffsetY, edit.OffsetZ) * r;
            (offsetX, offsetY, offsetZ) = ((float)v.X, (float)v.Y, (float)v.Z);
            // Source: line 246. Vector3 + and - add the float values of the getters (Geometry.cs lines 118-142).
            float sx = (float)edit.ScaleX + 1f;
            float sy = (float)edit.ScaleY + 1f;
            float sz = (float)edit.ScaleZ + 1f;
            var (lx, ly, lz) = (r.ToMatrix().Inverse() * MorphMatrix3.FromScale(sx, sy, sz)).Scale;
            scaleX = (float)lx - 1f;
            scaleY = (float)ly - 1f;
            scaleZ = (float)lz - 1f;
        }
        else
        {
            (offsetX, offsetY, offsetZ) = ((float)edit.OffsetX, (float)edit.OffsetY, (float)edit.OffsetZ);
            (scaleX, scaleY, scaleZ) = ((float)edit.ScaleX, (float)edit.ScaleY, (float)edit.ScaleZ);
        }

        // The form of the game: (x, y, z, w - 1) with w at or above 0 (see the planned differences above). No rotation
        // is (0, 0, 0, 0), with no sign on a zero.
        if (q.W < 0d)
            q = new MorphQuaternion(-q.X, -q.Y, -q.Z, -q.W);
        var (qx, qy, qz) = ((float)q.X, (float)q.Y, (float)q.Z);
        var quaternion = qx == 0f && qy == 0f && qz == 0f
            ? new MeshVector4(0f, 0f, 0f, 0f)
            : new MeshVector4(qx, qy, qz, (float)(q.W - 1d));

        // Source: lines 249-258
        var adjustment = new SlotAdjustment
        {
            SlotNameHash = edit.BoneHash,
            Offset = new MeshVector3(offsetX, offsetY, offsetZ),
            Scale = new MeshVector3(scaleX, scaleY, scaleZ),
            Quaternion = quaternion,
        };
        CheckResult(adjustment);
        return adjustment;
    }

    /// <summary>
    /// The values of a user for an adjustment of a BOND: the inverse of <see cref="ToAdjustment"/>. The offset and
    /// the scale are the values that MorphMaker shows for a bone. The angles are not, for most rotations.
    /// </summary>
    /// <param name="adjustment">The adjustment.</param>
    /// <param name="unit">The unit of the rotation angles.</param>
    /// <param name="space">The space of the values.</param>
    /// <param name="rig">The rig whose bone rotations <see cref="BoneSpace.Global"/> uses, or null.</param>
    /// <returns>The values, with the hash of the adjustment.</returns>
    /// <remarks>
    /// <para>An empty quaternion ((0, 0, 0, 0) or (0, 0, 0, 1)) is no rotation. So a BOND that holds (0, 0, 0, 1)
    /// beside a delta scale (TS4Tools 0.7.0 gave a new adjustment that quaternion, and the game turns such a bone)
    /// shows no rotation, and <see cref="ToAdjustment"/> of the result stores (0, 0, 0, 0). A quaternion of unit
    /// length (within 1e-4) is read
    /// as it is. A W of exactly 0 with no X, Y or Z above 0 and x*x + y*y + z*z at most 1 is the form in which the writer of MorphMaker stores such
    /// a unit quaternion: its W is taken as sqrt(1 - x*x - y*y - z*z), which is not below 0. This test comes before
    /// the test of the unit length. So such a file whose
    /// dropped W was below 0 (for example a turn by -200 degrees about X) comes back as the opposite turn. Any other one is read as the form of the game, (x, y, z, w - 1): 1 is added to W and the result is
    /// scaled to unit length. A W within 2e-4 of -0.5 is always read as the form of the game (a turn by 120 degrees,
    /// which has unit length in that form), so a unit quaternion with that W comes back as the opposite turn. The rotation is given as Euler angles, each rounded to float before the change of unit. With <see cref="BoneSpace.Global"/>
    /// the quaternion becomes R q R* (unless it is no rotation), the offset R v R^-1, and the scale the length of each
    /// row of R * (scale + 1), less 1. A value that is not finite stays so.</para>
    /// <para>A rotation of more than 90 degrees about Y, or of more than 180 degrees about an axis, comes back as
    /// other angles for the same rotation. For a global scale see the remarks of <see cref="BoneDeltaBuilder"/>.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="adjustment"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> or <paramref name="space"/> is not a
    /// value of its enum.</exception>
    /// <exception cref="ArgumentException">With <see cref="BoneSpace.Global"/>: the rig has a null bone, the parent
    /// index of the bone is past the last bone, a chain of parents comes back to a bone, or an orientation of the
    /// chain is not finite.</exception>
    // Source: MakeBoneDelta.cs lines 314-348
    public static BoneEdit ToEdit(SlotAdjustment adjustment, BoneAngleUnit unit, BoneSpace space, RigResource? rig)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        CheckOptions(unit, space);
        return ToEditWith(
            adjustment,
            unit,
            space,
            space == BoneSpace.Global ? MorphRotationOf(adjustment.SlotNameHash, rig) : MorphQuaternion.Identity);
    }

    /// <summary>How far the length of a stored quaternion can be from 1 for <see cref="ToEdit"/> to read it as a
    /// unit quaternion and not as the form of the game.</summary>
    private const double UnitLengthTolerance = 1e-4;

    /// <summary>How far a stored W can be from -0.5 for <see cref="ToEdit"/> to read the quaternion as the form of
    /// the game also when it has unit length. The form of the game has the length sqrt(-2 W), so it has unit length
    /// within <see cref="UnitLengthTolerance"/> only for a W in this range.</summary>
    private const double ThirdTurnWTolerance = 2e-4;

    /// <summary>
    /// <see cref="ToEdit"/> with the rotation of the bone
    /// given: <c>currentRotation</c> of MorphMaker. <see cref="BoneSpace.Local"/> does not read it.
    /// </summary>
    internal static BoneEdit ToEditWith(SlotAdjustment adjustment, BoneAngleUnit unit, BoneSpace space, MorphQuaternion r)
    {

        var stored = adjustment.Quaternion;
        var q = new MorphQuaternion(stored.X, stored.Y, stored.Z, stored.W);
        if (q.IsEmpty)
            q = MorphQuaternion.Identity;
        // Source: line 316 calls Balance. This reads the form of the game, (x, y, z, w - 1), and a quaternion of unit
        // length as it is, unless its W is the one of a turn by 120 degrees in the form of the game (see the planned
        // differences above). A unit quaternion whose W the writer of MorphMaker stored as 0 (BOND.cs lines 203-210)
        // gets its W back first.
        else if (stored.W == 0f && stored.X <= 0f && stored.Y <= 0f && stored.Z <= 0f &&
            (q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) <= 1d)
        {
            q = q with { W = Math.Sqrt(1d - ((q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z))) };
        }
        else if (Math.Abs(Math.Sqrt((q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W)) - 1d) > UnitLengthTolerance ||
            Math.Abs(q.W + 0.5d) <= ThirdTurnWTolerance)
        {
            q = q with { W = q.W + 1d };
        }
        q = q.Normalize();

        var offset = adjustment.Offset;
        var scale = adjustment.Scale;
        double offsetX, offsetY, offsetZ, scaleX, scaleY, scaleZ;
        if (space == BoneSpace.Global)
        {
            // Source: line 319: the offset is a Vector3 of floats, the result a Vector3 whose getters cast to float.
            var v = r.TimesVector(offset.X, offset.Y, offset.Z) * r.Inverse();
            (offsetX, offsetY, offsetZ) = ((float)v.X, (float)v.Y, (float)v.Z);
            // Source: line 320: adjust.scaleX + 1d is a double, which FromScale reads through the float getter.
            var s = MorphMatrix3.FromScale((float)(scale.X + 1d), (float)(scale.Y + 1d), (float)(scale.Z + 1d));
            var (lx, ly, lz) = (r.ToMatrix() * s).Scale;
            scaleX = (float)lx - 1f;
            scaleY = (float)ly - 1f;
            scaleZ = (float)lz - 1f;
            // Source: line 331
            if (!q.IsEmpty && !q.IsIdentity)
                q = r * q * r.Conjugate();
        }
        else
        {
            // Source: lines 336-341
            (offsetX, offsetY, offsetZ) = (offset.X, offset.Y, offset.Z);
            (scaleX, scaleY, scaleZ) = (scale.X, scale.Y, scale.Z);
        }

        // Source: lines 344-345: the angles are floats (toEuler), and rot * (180f / Math.PI) multiplies each with one
        // double factor.
        var (ex, ey, ez) = q.ToEuler();
        double rx = ex, ry = ey, rz = ez;
        if (unit == BoneAngleUnit.Degrees)
        {
            double toDegrees = 180f / Math.PI;
            (rx, ry, rz) = (rx * toDegrees, ry * toDegrees, rz * toDegrees);
        }

        return new BoneEdit
        {
            BoneHash = adjustment.SlotNameHash,
            OffsetX = offsetX,
            OffsetY = offsetY,
            OffsetZ = offsetZ,
            ScaleX = scaleX,
            ScaleY = scaleY,
            ScaleZ = scaleZ,
            RotationX = rx,
            RotationY = ry,
            RotationZ = rz,
        };
    }

    /// <summary>
    /// A new BOND resource named by a text, with the adjustments, as MorphMaker saves a BOND with an identifier.
    /// </summary>
    /// <param name="name">The name; the instance is <see cref="InstanceOf"/> of it.</param>
    /// <param name="adjustments">The adjustments, in their order. The BOND holds copies of them.</param>
    /// <returns>The BOND (type 0x0355E0A6, group 0), in the form that MorphMaker makes for a new BOND.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="adjustments"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException">The name is not valid (see <see cref="InstanceOf"/>), an adjustment is
    /// null, or there are more than 10,000 adjustments, which the BOND reader refuses.</exception>
    // Source: MakeBoneDelta.cs lines 271-281 and 290
    public static RcolResource Build(string name, IEnumerable<SlotAdjustment> adjustments) =>
        Build(InstanceOf(name), adjustments);

    /// <summary>
    /// A new BOND resource with an instance, with the adjustments, as MorphMaker saves a BOND with a hex instance.
    /// </summary>
    /// <param name="instance">The instance of the key.</param>
    /// <param name="adjustments">The adjustments, in their order. The BOND holds copies of them.</param>
    /// <returns>The BOND (type 0x0355E0A6, group 0), in the form that MorphMaker makes for a new BOND: RCOL version 3,
    /// one public key (the key of the resource), no external key, one block of body version 1.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="adjustments"/> is null.</exception>
    /// <exception cref="ArgumentException">An adjustment is null, or there are more than 10,000 adjustments, which the
    /// BOND reader refuses.</exception>
    // Source: MakeBoneDelta.cs lines 282-290 and BOND.cs lines 90-94 (a new BOND: one public key, no adjustment)
    public static RcolResource Build(ulong instance, IEnumerable<SlotAdjustment> adjustments) =>
        Build(new ResourceKey(BondBlock.TypeId, 0, instance), adjustments);

    /// <summary>
    /// A new BOND resource with a key of any group and instance, with the adjustments. Planned difference from legacy:
    /// MorphMaker gives a new BOND group 0 (MakeBoneDelta.cs lines 282-290). A key of another group lets a new BOND take
    /// the place of a BOND of the game (or of a mod) with the key that it has, for a test in the game.
    /// </summary>
    /// <param name="key">The key. Its type must be 0x0355E0A6 (<see cref="BondBlock.TypeId"/>). The BOND stores the key
    /// as its one public key and as the key of its block, so the data has this key too.</param>
    /// <param name="adjustments">The adjustments, in their order. The BOND holds copies of them.</param>
    /// <returns>The BOND with the key, in the form of <see cref="Build(ulong, IEnumerable{SlotAdjustment})"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="adjustments"/> is null.</exception>
    /// <exception cref="ArgumentException">The key is not of the BOND type, an adjustment is null, or there are more
    /// than 10,000 adjustments, which the BOND reader refuses.</exception>
    // Source: MakeBoneDelta.cs lines 282-290 and BOND.cs lines 90-94 (a new BOND: one public key, no adjustment)
    public static RcolResource Build(ResourceKey key, IEnumerable<SlotAdjustment> adjustments)
    {
        if (key.ResourceType != BondBlock.TypeId)
            throw MessageText.ArgumentError(
                $"The key has the type 0x{key.ResourceType:X8}, and a BOND has the type 0x{BondBlock.TypeId:X8}.", nameof(key));
        ArgumentNullException.ThrowIfNull(adjustments);
        var copies = new List<SlotAdjustment>();
        foreach (var adjustment in adjustments)
        {
            if (adjustment is null)
                throw MessageText.ArgumentError($"Adjustment {copies.Count + 1} is null.", nameof(adjustments));
            if (copies.Count == MaxAdjustments)
            {
                throw MessageText.ArgumentError(
                    $"There are more than {MaxAdjustments} adjustments, and the BOND reader takes at most {MaxAdjustments}.",
                    nameof(adjustments));
            }
            copies.Add(new SlotAdjustment
            {
                SlotNameHash = adjustment.SlotNameHash,
                Offset = adjustment.Offset,
                Scale = adjustment.Scale,
                Quaternion = adjustment.Quaternion,
            });
        }

        // A new BOND resource is already complete: the ContexData layout of MorphMaker, version 3, one public key that
        // is the key of the resource, and one empty BondBlock of body version 1 (RcolResource.InitializeDefaults).
        var resource = new RcolResource(key, ReadOnlyMemory<byte>.Empty);
        var block = (BondBlock)resource.Chunks[0].Block;
        block.Adjustments.AddRange(copies);
        resource.MarkChanged();
        return resource;
    }

    /// <summary>The rotation of the bone with the hash: RIG.Bone.MorphRotation, or the identity for a bone that is not
    /// in the rig and for a null rig.</summary>
    // Source: MakeBoneDelta.cs lines 199-208 with RIG.cs lines 68-78 (GetBone: the first bone with the hash)
    private static MorphQuaternion MorphRotationOf(uint boneHash, RigResource? rig)
    {
        if (rig is null)
            return MorphQuaternion.Identity;
        var bones = rig.Bones;
        for (int i = 0; i < bones.Count; i++)
        {
            if (bones[i] is null)
                throw MessageText.ArgumentError($"Rig bone {i + 1} is null.", nameof(rig));
        }
        for (int i = 0; i < bones.Count; i++)
        {
            if (bones[i].Hash == boneHash)
                return RigRotations.MorphRotation(rig, i);
        }
        return MorphQuaternion.Identity;
    }

    private static void CheckOptions(BoneAngleUnit unit, BoneSpace space)
    {
        if (!Enum.IsDefined(unit))
            throw new ArgumentOutOfRangeException(nameof(unit), MessageText.Format($"The unit {(int)unit} is not a value of BoneAngleUnit (Degrees or Radians)."));
        if (!Enum.IsDefined(space))
            throw new ArgumentOutOfRangeException(nameof(space), MessageText.Format($"The space {(int)space} is not a value of BoneSpace (Local or Global)."));
    }

    private static void CheckFinite(BoneEdit edit)
    {
        Check(edit.OffsetX, nameof(BoneEdit.OffsetX));
        Check(edit.OffsetY, nameof(BoneEdit.OffsetY));
        Check(edit.OffsetZ, nameof(BoneEdit.OffsetZ));
        Check(edit.ScaleX, nameof(BoneEdit.ScaleX));
        Check(edit.ScaleY, nameof(BoneEdit.ScaleY));
        Check(edit.ScaleZ, nameof(BoneEdit.ScaleZ));
        Check(edit.RotationX, nameof(BoneEdit.RotationX));
        Check(edit.RotationY, nameof(BoneEdit.RotationY));
        Check(edit.RotationZ, nameof(BoneEdit.RotationZ));

        static void Check(double value, string property)
        {
            if (!double.IsFinite(value))
            {
                throw new ArgumentOutOfRangeException(nameof(edit),
                    MessageText.Format($"BoneEdit.{property} is {value}, and the values of a bone delta must be finite."));
            }
        }
    }

    private static void CheckResult(SlotAdjustment adjustment)
    {
        var o = adjustment.Offset;
        var s = adjustment.Scale;
        var q = adjustment.Quaternion;
        if (float.IsFinite(o.X) && float.IsFinite(o.Y) && float.IsFinite(o.Z) &&
            float.IsFinite(s.X) && float.IsFinite(s.Y) && float.IsFinite(s.Z) &&
            float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W))
        {
            return;
        }
        uint hash = adjustment.SlotNameHash;
        throw new MorphBuildException(MessageText.Format(
            $"The adjustment of bone 0x{hash:X8} has a value that a float cannot hold (offset {o.X}, {o.Y}, {o.Z}; scale {s.X}, {s.Y}, {s.Z}). Give smaller values."));
    }
}
