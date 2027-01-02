// Source: legacy_references/TS4MorphMaker/src/MakeBoneDelta.cs lines 215-264 (SaveBone), 266-292 (the key of the
// BOND), 294-351 (ShowBoneInfo) and 194-213 (Setup_Bone), with Geometry.cs lines 893-1360 and RIG.cs lines 297-353.
// The expected values are worked out by hand from those lines; each test says how.

using AwesomeAssertions;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Tests.Meshes;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Morphs.Tests.BoneDeltas;

public class BoneDeltaBuilderTests
{
    // sqrt(1/2) as a float, the value of a 90-degree turn in a quaternion that a game file stores.
    private static readonly float S = MathF.Sqrt(0.5f);

    private static readonly uint Root = TestRig.Hash("b__ROOT__");
    private static readonly uint Spine = TestRig.Hash("b__Spine__");
    private static readonly uint Head = TestRig.Hash("b__Head__");
    private static readonly uint Jaw = TestRig.Hash("b__Jaw__");

    /// <summary>
    /// ROOT (no turn); Spine below ROOT, turned 90 degrees about Z; Head below Spine, turned 90 degrees about X; Jaw
    /// below Head, no turn. So the parent rotation of Head is Z90, and the one of Jaw is Z90 * X90 = (1/2, 1/2, 1/2,
    /// 1/2) (the Hamilton product of Geometry.cs lines 1054-1060), the turn of 120 degrees about (1, 1, 1) that takes
    /// X to Y, Y to Z and Z to X.
    /// </summary>
    private static RigResource Rig()
    {
        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(TestRig.Bone("b__ROOT__", -1));
        rig.AddBone(TestRig.Bone("b__Spine__", 0, default, new Vector4(0f, 0f, S, S)));
        rig.AddBone(TestRig.Bone("b__Head__", 1, default, new Vector4(S, 0f, 0f, S)));
        rig.AddBone(TestRig.Bone("b__Jaw__", 2));
        return rig;
    }

    private static void ShouldBe(MeshVector3 v, double x, double y, double z, double precision = 1e-6)
    {
        ((double)v.X).Should().BeApproximately(x, precision);
        ((double)v.Y).Should().BeApproximately(y, precision);
        ((double)v.Z).Should().BeApproximately(z, precision);
    }

    /// <summary>The W that an adjustment stores for the W of a unit quaternion: the form of the game, w - 1.</summary>
    private static float GameW(double w) => (float)(w - 1d);

    private static void ShouldBe(MeshVector4 q, double x, double y, double z, double w, double precision = 1e-6)
    {
        ((double)q.X).Should().BeApproximately(x, precision);
        ((double)q.Y).Should().BeApproximately(y, precision);
        ((double)q.Z).Should().BeApproximately(z, precision);
        ((double)q.W).Should().BeApproximately(w, precision);
    }

    [Fact]
    public void Local_NoRotation_StoresTheValuesAsFloats_AndTheEmptyQuaternion()
    {
        // Lines 235-258 with the Local button: the offset and scale are Vector3s of doubles whose getters cast to
        // float; Euler (0, 0, 0) gives c = 1 and s = 0 in Geometry.cs lines 925-939, so (0, 0, 0, 1) exactly in
        // memory. The MorphMaker writer stores that as (0, 0, 0, 0) (BOND.cs lines 203-210), and the game turns a
        // bone that has (0, 0, 0, 1) (test in the game of 2027-01-01, D-0024), so the adjustment holds (0, 0, 0, 0).
        var edit = new BoneEdit
        {
            BoneHash = Head,
            OffsetX = 0.1,
            OffsetY = -2.5,
            OffsetZ = 3,
            ScaleX = 0.25,
            ScaleY = 0,
            ScaleZ = -0.5,
        };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Local, Rig());

        adjustment.SlotNameHash.Should().Be(Head);
        adjustment.Offset.Should().Be(new MeshVector3(0.1f, -2.5f, 3f));
        adjustment.Scale.Should().Be(new MeshVector3(0.25f, 0f, -0.5f));
        adjustment.Quaternion.Should().Be(new MeshVector4(0f, 0f, 0f, 0f));
    }

    /// <summary>
    /// No rotation is (0, 0, 0, 0) in both spaces, in both units and for a zero with a sign: the form of the game,
    /// which a test in the game confirmed (D-0024).
    /// </summary>
    [Theory]
    [InlineData(BoneSpace.Local, BoneAngleUnit.Radians, 0d, 0d, 0d)]
    [InlineData(BoneSpace.Local, BoneAngleUnit.Degrees, 0d, -0d, 0d)]
    [InlineData(BoneSpace.Global, BoneAngleUnit.Radians, 0d, 0d, 0d)]
    [InlineData(BoneSpace.Global, BoneAngleUnit.Degrees, -0d, 0d, -0d)]
    public void NoRotation_IsTheEmptyQuaternion_InEachSpaceAndUnit(BoneSpace space, BoneAngleUnit unit, double x, double y, double z)
    {
        var edit = new BoneEdit { BoneHash = Head, ScaleX = 0.5, RotationX = x, RotationY = y, RotationZ = z };

        var q = BoneDeltaBuilder.ToAdjustment(edit, unit, space, Rig()).Quaternion;

        q.Should().Be(new MeshVector4(0f, 0f, 0f, 0f));
        BitConverter.SingleToInt32Bits(q.X).Should().Be(0, "a zero has no sign");
        BitConverter.SingleToInt32Bits(q.Y).Should().Be(0);
        BitConverter.SingleToInt32Bits(q.Z).Should().Be(0);
    }

    /// <summary>
    /// A rotation has the form of the game, (x, y, z, w - 1) with w at or above 0. The rows are adjustments of the
    /// base game (1.130.87.1020) with a turn about one axis: the angle comes from the stored X, Y or Z alone, and the
    /// test compares the stored W, which the builder must give back within the step of a float. The first row has
    /// 0 for the X and Z of the file, which are below 1e-15.
    /// </summary>
    [Theory]
    [InlineData(0f, -0.11063076f, 0f, -0.006138444f)]    // yfheadEyes_RotateUp, b__CAS_R_EyeScale__
    [InlineData(0f, 0.15832305f, 0f, -0.012612641f)]     // yfheadEyes_RotateDown, b__CAS_R_EyeScale__
    [InlineData(0f, 0f, -0.20500855f, -0.021239817f)]    // iuheadNose_RotateIn, b__CAS_NoseArea__
    [InlineData(0.14858426f, 0f, 0f, -0.011100292f)]     // b__L_Mouth__ of a game BOND
    public void ARotation_HasTheFormOfTheGame_AndGoesBackThroughToEdit(float x, float y, float z, float w)
    {
        double angle = 2 * Math.Asin((double)x + y + z);
        var edit = new BoneEdit
        {
            BoneHash = Head,
            RotationX = x != 0 ? angle : 0,
            RotationY = y != 0 ? angle : 0,
            RotationZ = z != 0 ? angle : 0,
        };

        var made = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Radians, BoneSpace.Local, null);
        var back = BoneDeltaBuilder.ToEdit(
            new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(x, y, z, w) }, BoneAngleUnit.Radians, BoneSpace.Local, null);

        ShouldBe(made.Quaternion, x, y, z, w, 2e-7);
        back.RotationX.Should().BeApproximately(edit.RotationX, 1e-6);
        back.RotationY.Should().BeApproximately(edit.RotationY, 1e-6);
        back.RotationZ.Should().BeApproximately(edit.RotationZ, 1e-6);
    }

    /// <summary>A turn of more than 180 degrees has a unit quaternion with W below 0. The stored form has the other
    /// sign of X, Y and Z, which is the same rotation, so that W - 1 is the form of the game.</summary>
    [Fact]
    public void ARotation_WithWBelowZero_IsStoredWithTheOtherSign()
    {
        var edit = new BoneEdit { BoneHash = Head, RotationX = 1.5 * Math.PI };

        var q = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Radians, BoneSpace.Local, null).Quaternion;

        ShouldBe(q, -Math.Sqrt(0.5), 0, 0, Math.Sqrt(0.5) - 1);
    }

    /// <summary>ToEdit reads a quaternion of unit length as it is (the game has such adjustments with the scale 1, and
    /// MorphMaker writes them), and the form of the game by its rule. Both give the quarter turn about X.</summary>
    [Theory]
    [InlineData(0.70710677f, 0.70710677f)]
    [InlineData(0.70710677f, 0.70710677f - 1f)]
    public void ToEdit_ReadsAUnitQuaternionAndTheFormOfTheGame_AsTheSameRotation(float x, float w)
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(x, 0f, 0f, w) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        edit.RotationX.Should().BeApproximately(90, 1e-4);
        edit.RotationY.Should().BeApproximately(0, 1e-4);
        edit.RotationZ.Should().BeApproximately(0, 1e-4);
    }

    /// <summary>
    /// A turn by 120 degrees has unit length in the form of the game: (x, y, z, -0.5). ToEdit reads what ToAdjustment
    /// wrote for such a turn, and for a turn beside it, as the form of the game. The expected values are the
    /// quaternions of the turns, worked out by hand: sin 60 degrees is 0.8660254, and a quarter turn about X with one
    /// about Z has four parts of 0.5. No row has 90 degrees about Y, where the Euler angles of ToEdit are not unique.
    /// </summary>
    [Theory]
    [InlineData(120, 0, 0, 0.8660254, 0, 0)]
    [InlineData(0, 0, 120, 0, 0, 0.8660254)]
    [InlineData(-120, 0, 0, -0.8660254, 0, 0)]
    [InlineData(90, 0, 90, 0.5, 0.5, 0.5)]
    [InlineData(119.99, 0, 0, 0.8659818, 0, 0)]
    [InlineData(120.01, 0, 0, 0.8660690, 0, 0)]
    public void ATurnBy120Degrees_GoesBackThroughToEdit(double rx, double ry, double rz, double x, double y, double z)
    {
        var edit = new BoneEdit { BoneHash = Head, RotationX = rx, RotationY = ry, RotationZ = rz };

        var made = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Local, null);
        var shown = BoneDeltaBuilder.ToEdit(made, BoneAngleUnit.Degrees, BoneSpace.Local, null);
        var again = BoneDeltaBuilder.ToAdjustment(shown, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        ShouldBe(made.Quaternion, x, y, z, Math.Sqrt(1 - (x * x) - (y * y) - (z * z)) - 1, 1e-6);
        ShouldBe(again.Quaternion, x, y, z, made.Quaternion.W, 1e-5);
    }

    /// <summary>
    /// Over a table of turns (each 15 degrees about X and Z, five angles about Y away from 90 degrees, and each
    /// ten-thousandth of a degree from 119.97 to 120.03), what ToAdjustment writes comes back through ToEdit as the same stored
    /// rotation. The test has no formula of the form: it compares two results of the builder.
    /// </summary>
    [Fact]
    public void EachTurnOfATable_GoesBackThroughToEdit()
    {
        var turns = new List<(double X, double Y, double Z)>();
        for (int x = -345; x <= 345; x += 15)
        {
            for (int z = -345; z <= 345; z += 15)
            {
                foreach (int y in new[] { -60, -30, 0, 30, 60 })
                    turns.Add((x, y, z));
            }
        }
        for (int i = -300; i <= 300; i++)
        {
            turns.Add((120 + (i / 10000d), 0, 0));
            turns.Add((0, 0, -120 + (i / 10000d)));
        }

        var failures = new List<string>();
        foreach (var (x, y, z) in turns)
        {
            var edit = new BoneEdit { BoneHash = Head, RotationX = x, RotationY = y, RotationZ = z };
            var made = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Local, null).Quaternion;
            var shown = BoneDeltaBuilder.ToEdit(
                new SlotAdjustment { SlotNameHash = Head, Quaternion = made }, BoneAngleUnit.Degrees, BoneSpace.Local, null);
            var again = BoneDeltaBuilder.ToAdjustment(shown, BoneAngleUnit.Degrees, BoneSpace.Local, null).Quaternion;
            // A half turn has W -1 with either sign of X, Y and Z, so the comparison takes both signs there.
            double same = Math.Max(
                Math.Max(Math.Abs(made.X - again.X), Math.Abs(made.Y - again.Y)),
                Math.Max(Math.Abs(made.Z - again.Z), Math.Abs(made.W - again.W)));
            double otherSign = Math.Max(
                Math.Max(Math.Abs(made.X + again.X), Math.Abs(made.Y + again.Y)),
                Math.Max(Math.Abs(made.Z + again.Z), Math.Abs(made.W - again.W)));
            double difference = made.W < -0.9999f ? Math.Min(same, otherSign) : same;
            if (difference > 1e-4)
                failures.Add($"({x}, {y}, {z}): {made} came back as {again}");
        }

        turns.Should().HaveCount(12247);
        failures.Should().BeEmpty();
    }

    /// <summary>
    /// The writer of MorphMaker stores W as 0 when none of X, Y and Z is above 0 (BOND.cs lines 203-210). ToEdit reads
    /// such a file with W = sqrt(1 - x*x - y*y - z*z), so a turn by -45 degrees shows as -45 degrees, as a turn by
    /// 45 degrees (whose W the writer keeps) shows as 45. The stored values are sin(22.5 degrees) = 0.38268343 and cos(22.5 degrees) = 0.9238795.
    /// </summary>
    [Theory]
    [InlineData(0.38268343f, 0f, 0f, 0.9238795f, 45, 0, 0)]
    [InlineData(-0.38268343f, 0f, 0f, 0f, -45, 0, 0)]
    [InlineData(0f, 0.38268343f, 0f, 0.9238795f, 0, 45, 0)]
    [InlineData(0f, -0.38268343f, 0f, 0f, 0, -45, 0)]
    [InlineData(0f, 0f, 0.38268343f, 0.9238795f, 0, 0, 45)]
    [InlineData(0f, 0f, -0.38268343f, 0f, 0, 0, -45)]
    public void ToEdit_ReadsAFileOfMorphMaker_AlsoWithTheWThatItsWriterStoresAsZero(
        float x, float y, float z, float w, double rx, double ry, double rz)
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(x, y, z, w) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        edit.RotationX.Should().BeApproximately(rx, 1e-4);
        edit.RotationY.Should().BeApproximately(ry, 1e-4);
        edit.RotationZ.Should().BeApproximately(rz, 1e-4);
    }

    /// <summary>
    /// ToEdit tests for the zeroed W of MorphMaker before it tests for unit length. A file of MorphMaker for a turn by
    /// -179 degrees about an axis holds (-sin 89.5 degrees, 0, 0, 0) = (-0.9999619, 0, 0, 0), which also has unit
    /// length within 1e-4. Read as the form of MorphMaker it shows -179 degrees. Read as a unit quaternion it would
    /// show 180 degrees.
    /// </summary>
    [Theory]
    [InlineData(-0.9999619f, 0f, -179, 0)]
    [InlineData(0f, -0.9999619f, 0, -179)]
    public void ToEdit_ZeroedWOfMorphMakerWithUnitLength_IsReadAsTheFormOfMorphMaker(float x, float z, double rx, double rz)
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(x, 0f, z, 0f) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        edit.RotationX.Should().BeApproximately(rx, 1e-2);
        edit.RotationY.Should().BeApproximately(0, 1e-2);
        edit.RotationZ.Should().BeApproximately(rz, 1e-2);
    }

    /// <summary>The documented limit of that reading: the W that ToEdit takes is not below 0. A file of MorphMaker
    /// for a turn by -200 degrees about X had the unit quaternion (-sin 100, 0, 0, cos 100) = (-0.9848077, 0, 0,
    /// -0.17364818), which is a turn by 160 degrees. With the W stored as 0, it comes back as -160 degrees.</summary>
    [Fact]
    public void ToEdit_FileOfMorphMakerWhoseDroppedWWasBelowZero_ComesBackAsTheOppositeTurn()
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(-0.9848077f, 0f, 0f, 0f) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        edit.RotationX.Should().BeApproximately(-160, 1e-2);
        edit.RotationY.Should().BeApproximately(0, 1e-2);
        edit.RotationZ.Should().BeApproximately(0, 1e-2);
    }

    /// <summary>A stored W of 0 beside an X, Y or Z above 0 is not the form of the writer of MorphMaker, which keeps
    /// the W there. It is the form of the game: (0.6, 0, 0, 0) is (0.6, 0, 0, 1) before the scale to unit length, a
    /// turn by 2 * atan(0.6) = 61.927513 degrees.</summary>
    [Theory]
    [InlineData(0.6f, 0f, 0f)]
    [InlineData(0f, 0.6f, 0f)]
    [InlineData(0f, 0f, 0.6f)]
    public void ToEdit_WZeroBesideAPartAboveZero_IsTheFormOfTheGame(float x, float y, float z)
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(x, y, z, 0f) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        // Read as the form of MorphMaker (W = 0.8), the turn would be 73.739795 degrees.
        edit.RotationX.Should().BeApproximately(x > 0f ? 61.927513 : 0, 1e-4);
        edit.RotationY.Should().BeApproximately(y > 0f ? 61.927513 : 0, 1e-4);
        edit.RotationZ.Should().BeApproximately(z > 0f ? 61.927513 : 0, 1e-4);
    }

    /// <summary>
    /// The exception of the unit reading holds only for a W within 2e-4 of -0.5. A unit quaternion of a file of
    /// MorphMaker with a W just outside it (2.3e-4 from -0.5) is read as it is: a turn by 240.03 degrees about X,
    /// (sin 120.015 degrees, 0, 0, cos 120.015 degrees) with W -0.50022674, shows -119.97 degrees, and a turn by
    /// 239.97 degrees, with W -0.49977326, shows -120.03 degrees. Read as the form of the game, each would show a
    /// turn by about 120 degrees. The rows fail for a window of 2.3e-4 or more.
    /// </summary>
    [Theory]
    [InlineData(0.8658945f, -0.50022674f, -119.97)]
    [InlineData(0.8661563f, -0.49977326f, -120.03)]
    public void ToEdit_UnitQuaternionWithAWJustOutsideTheWindowOfAThirdTurn_IsReadAsItIs(float x, float w, double expected)
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(x, 0f, 0f, w) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        edit.RotationX.Should().BeApproximately(expected, 1e-2);
        edit.RotationY.Should().BeApproximately(0, 1e-2);
        edit.RotationZ.Should().BeApproximately(0, 1e-2);
    }

    /// <summary>
    /// A stored W of 0 with no X, Y or Z above 0 and x*x + y*y + z*z above 1 is not the form of the writer of
    /// MorphMaker (the square root of its W has no value). ToEdit reads it by its length and gives finite angles.
    /// (-0.8, -0.7, 0, 0) has the length 1.063, so it is the form of the game: (-0.8, -0.7, 0, 1) scaled to unit
    /// length by 1 / sqrt(2.13) is (-0.548151, -0.479632, 0, 0.685189). (-0.70710677, -0.7071068, 0, 0) has a sum
    /// of squares just above 1 (1.00000005) and unit length: a half turn, stored by ToAdjustment with W -1 and either
    /// sign of X and Y.
    /// </summary>
    [Theory]
    [InlineData(-0.8f, -0.7f, 0.548151, 0.479632, 0.685189 - 1)]
    [InlineData(-0.70710677f, -0.7071068f, 0.70710677, 0.70710677, -1)]
    public void ToEdit_WZeroWithASumOfSquaresAboveOne_IsReadByItsLength_AndGivesFiniteAngles(
        float x, float y, double absX, double absY, double w)
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(x, y, 0f, 0f) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        double.IsFinite(edit.RotationX).Should().BeTrue();
        double.IsFinite(edit.RotationY).Should().BeTrue();
        double.IsFinite(edit.RotationZ).Should().BeTrue();
        var again = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Local, null).Quaternion;
        Math.Abs((double)again.X).Should().BeApproximately(absX, 1e-3);
        Math.Abs((double)again.Y).Should().BeApproximately(absY, 1e-3);
        ((double)again.Z).Should().BeApproximately(0, 1e-3);
        ((double)again.W).Should().BeApproximately(w, 1e-3);
        if (w > -0.999)
        {
            again.X.Should().BeNegative();
            again.Y.Should().BeNegative();
        }
    }

    /// <summary>A unit quaternion with W 0.5 (a turn by 120 degrees) is read as it is. One with W -0.5 (a turn by
    /// 240 degrees in a file of MorphMaker) has the values of a turn by 120 degrees in the form of the game, and
    /// ToEdit reads it as that: the documented limit of the two forms.</summary>
    [Theory]
    [InlineData(0.5f, 120)]
    [InlineData(-0.5f, 120)]
    public void ToEdit_UnitQuaternionOfATurnBy120Degrees_WPlusIsReadAsItIs_WMinusAsTheFormOfTheGame(float w, double degrees)
    {
        var adjustment = new SlotAdjustment { SlotNameHash = Head, Quaternion = new MeshVector4(0.8660254f, 0f, 0f, w) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        edit.RotationX.Should().BeApproximately(degrees, 1e-3);
        edit.RotationY.Should().BeApproximately(0, 1e-3);
        edit.RotationZ.Should().BeApproximately(0, 1e-3);
    }

    [Fact]
    public void Degrees_90AboutX_GivesHalfTheAngleInXAndW()
    {
        // 90 degrees * (pi / 180) = pi / 2 = bank; heading = attitude = 0, so w = cos(pi / 4), x = sin(pi / 4), and
        // both round to the float 0.70710677.
        var edit = new BoneEdit { BoneHash = Head, RotationX = 90 };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        adjustment.Quaternion.Should().Be(new MeshVector4(0.70710677f, 0f, 0f, GameW(Math.Sqrt(0.5))));
    }

    [Fact]
    public void Radians_HalfPiAboutZ_UsesTheAngleAsItIs()
    {
        // attitude = pi / 2 (Euler.Z): z = c1 * s2 * c3 = sin(pi / 4), w = cos(pi / 4).
        var edit = new BoneEdit { BoneHash = Head, RotationZ = Math.PI / 2 };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Radians, BoneSpace.Local, null);

        adjustment.Quaternion.Should().Be(new MeshVector4(0f, 0f, 0.70710677f, GameW(Math.Sqrt(0.5))));
    }

    [Fact]
    public void Degrees_90AboutXAnd90AboutY_GivesTheProductOfGeometryLines936To939()
    {
        // bank = heading = pi / 2, attitude = 0: c1 = s1 = c3 = s3 = sqrt(1/2), c2 = 1, s2 = 0, so w = c1 c3 = 1/2,
        // x = c1 s3 = 1/2, y = s1 c3 = 1/2, z = -s1 s3 = -1/2.
        var edit = new BoneEdit { BoneHash = Head, RotationX = 90, RotationY = 90 };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        ShouldBe(adjustment.Quaternion, 0.5, 0.5, -0.5, 0.5 - 1, 1e-7);
    }

    [Fact]
    public void Global_TurnsTheValuesByTheInverseOfTheParentRotation()
    {
        // The parent rotation of Head is R = Z90. R* v R turns by R^-1, -90 degrees about Z: (1, 0, 0) -> (0, -1, 0).
        // R^-1 * diag(1.5, 1, 1) has the rows (0, 1, 0), (-1.5, 0, 0), (0, 0, 1), of length 1, 1.5 and 1, so the
        // scale (0.5, 0, 0) becomes (0, 0.5, 0). X90 becomes 90 degrees about R^-1 X = -Y: (0, -sqrt(1/2), 0,
        // sqrt(1/2)).
        var edit = new BoneEdit { BoneHash = Head, OffsetX = 1, ScaleX = 0.5, RotationX = 90 };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, Rig());

        ShouldBe(adjustment.Offset, 0, -1, 0);
        ShouldBe(adjustment.Scale, 0, 0.5, 0);
        ShouldBe(adjustment.Quaternion, 0, -Math.Sqrt(0.5), 0, Math.Sqrt(0.5) - 1);
    }

    [Fact]
    public void Global_UsesTheGlobalRotationOfTheParent_NotItsLocalRotation()
    {
        // The parent rotation of Jaw is the global rotation of Head, R = Z90 * X90 = (1/2, 1/2, 1/2, 1/2), which takes
        // X to Y, Y to Z and Z to X. R^-1 takes X to Z, Y to X and Z to Y: the offset (1, 2, 3) becomes (2, 3, 1).
        // The matrix of R is the permutation [[0, 0, 1], [1, 0, 0], [0, 1, 0]]; the rows of R^-1 * diag(1.1, 1.2,
        // 1.3) have the lengths (1.2, 1.3, 1.1), so the scale (0.1, 0.2, 0.3) becomes (0.2, 0.3, 0.1). X90 becomes 90
        // degrees about R^-1 X = Z.
        var edit = new BoneEdit
        {
            BoneHash = Jaw,
            OffsetX = 1,
            OffsetY = 2,
            OffsetZ = 3,
            ScaleX = 0.1,
            ScaleY = 0.2,
            ScaleZ = 0.3,
            RotationX = 90,
        };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, Rig());

        ShouldBe(adjustment.Offset, 2, 3, 1);
        ShouldBe(adjustment.Scale, 0.2, 0.3, 0.1);
        ShouldBe(adjustment.Quaternion, 0, 0, Math.Sqrt(0.5), Math.Sqrt(0.5) - 1);
    }

    [Fact]
    public void Global_RootBone_AndBoneNotInRig_AndNoRig_UseTheIdentity()
    {
        // MorphRotation of a bone with no parent is the identity (RIG.cs line 301), and Setup_Bone takes the identity
        // for a bone that is not in the rig (MakeBoneDelta.cs lines 201-208). With the identity, the global branch
        // gives the offset and the rotation unchanged, and the scale (float)s + 1f - 1f: 0.1 + 1 - 1 in float is
        // 0.100000024, not the float 0.1 of the local branch.
        var edit = new BoneEdit { OffsetX = 1, OffsetY = 2, OffsetZ = 3, ScaleX = 0.1, RotationZ = 30 };
        var rig = Rig();

        var root = BoneDeltaBuilder.ToAdjustment(edit with { BoneHash = Root }, BoneAngleUnit.Degrees, BoneSpace.Global, rig);
        var unknown = BoneDeltaBuilder.ToAdjustment(edit with { BoneHash = 0x12345678 }, BoneAngleUnit.Degrees, BoneSpace.Global, rig);
        var noRig = BoneDeltaBuilder.ToAdjustment(edit with { BoneHash = Head }, BoneAngleUnit.Degrees, BoneSpace.Global, null);
        var local = BoneDeltaBuilder.ToAdjustment(edit with { BoneHash = Head }, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        // In float arithmetic at run time, not as a constant that the compiler folds.
        float tenth = 0.1f;
        float plusOne = tenth + 1f;
        float scaleX = plusOne - 1f;
        foreach (var adjustment in new[] { root, unknown, noRig })
        {
            adjustment.Offset.Should().Be(local.Offset);
            adjustment.Quaternion.Should().Be(local.Quaternion);
            adjustment.Scale.Should().Be(new MeshVector3(scaleX, 0f, 0f));
        }
        local.Scale.X.Should().Be(0.1f);
        scaleX.Should().Be(0.100000024f);
    }

    [Fact]
    public void Global_Spine_TakesTheRotationOfRoot_TheIdentity()
    {
        var edit = new BoneEdit { BoneHash = Spine, OffsetX = 1, RotationY = 45 };

        var global = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, Rig());
        var local = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Local, Rig());

        global.Offset.Should().Be(local.Offset);
        global.Quaternion.Should().Be(local.Quaternion);
    }

    [Theory]
    [InlineData(BoneSpace.Local)]
    [InlineData(BoneSpace.Global)]
    public void ToEdit_GivesBackTheEdit(BoneSpace space)
    {
        // The rotations of the rig are turns by multiples of 90 degrees, for which the global scale goes back
        // exactly (see the remarks of BoneDeltaBuilder).
        var rig = Rig();
        foreach (var hash in new[] { Root, Spine, Head, Jaw, 0xDEADBEEFu })
        {
            var edit = new BoneEdit
            {
                BoneHash = hash,
                OffsetX = 0.01,
                OffsetY = -0.02,
                OffsetZ = 0.035,
                ScaleX = 0.1,
                ScaleY = -0.2,
                ScaleZ = 0.3,
                RotationX = 10,
                RotationY = -20,
                RotationZ = 30,
            };

            var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, space, rig);
            var back = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, space, rig);

            back.BoneHash.Should().Be(hash);
            back.OffsetX.Should().BeApproximately(0.01, 1e-6);
            back.OffsetY.Should().BeApproximately(-0.02, 1e-6);
            back.OffsetZ.Should().BeApproximately(0.035, 1e-6);
            back.ScaleX.Should().BeApproximately(0.1, 1e-6);
            back.ScaleY.Should().BeApproximately(-0.2, 1e-6);
            back.ScaleZ.Should().BeApproximately(0.3, 1e-6);
            back.RotationX.Should().BeApproximately(10, 1e-4);
            back.RotationY.Should().BeApproximately(-20, 1e-4);
            back.RotationZ.Should().BeApproximately(30, 1e-4);
        }
    }

    [Fact]
    public void ToEdit_Local_GivesTheStoredFloats_AndRadiansAsFloats()
    {
        // Lines 336-341: PrettyNumber gets the float of the adjustment. toEuler casts each angle to float (Geometry.cs
        // lines 1099-1106): atan2(2 w x, w^2 - x^2) = atan2(1, 0) = pi / 2 -> 1.5707964f.
        var adjustment = new SlotAdjustment
        {
            SlotNameHash = Head,
            Offset = new MeshVector3(0.1f, 0.2f, 0.3f),
            Scale = new MeshVector3(-0.4f, 0.5f, 0.6f),
            Quaternion = new MeshVector4(S, 0f, 0f, S),
        };

        var radians = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Radians, BoneSpace.Local, null);
        var degrees = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Local, null);

        radians.OffsetX.Should().Be(0.1f);
        radians.OffsetZ.Should().Be(0.3f);
        radians.ScaleX.Should().Be(-0.4f);
        radians.RotationX.Should().Be(1.5707964f);
        radians.RotationY.Should().Be(0);
        radians.RotationZ.Should().Be(0);
        // Line 345: rot * (180f / Math.PI), the float angle times one double factor.
        degrees.RotationX.Should().Be(1.5707964f * (180.0 / Math.PI));
    }

    [Theory]
    [InlineData(0f, 0f, 0f, 0f)]
    [InlineData(0f, 0f, 0f, 1f)]
    public void ToEdit_EmptyQuaternion_IsNoRotation_InBothSpaces(float x, float y, float z, float w)
    {
        // Line 315: an empty quaternion is the identity; line 331 leaves it as it is in the global space.
        var adjustment = new SlotAdjustment { SlotNameHash = Jaw, Quaternion = new MeshVector4(x, y, z, w) };

        foreach (var space in new[] { BoneSpace.Local, BoneSpace.Global })
        {
            var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, space, Rig());

            edit.RotationX.Should().Be(0);
            edit.RotationY.Should().Be(0);
            edit.RotationZ.Should().Be(0);
        }
    }

    [Fact]
    public void ToEdit_NewAdjustment_IsAllZeros()
    {
        // A new adjustment of MorphMaker is all zeros (BOND.cs line 174), and it shows as all zeros.
        var edit = BoneDeltaBuilder.ToEdit(new SlotAdjustment(), BoneAngleUnit.Degrees, BoneSpace.Local, null);

        edit.Should().Be(new BoneEdit());
    }

    [Fact]
    public void ToEdit_TurnAboutY_ScalesTheQuaternion_WhereMorphMakerBalanceGivesAnotherAngle()
    {
        // (0, 0.6, 0, 0.8) is a turn of 2 asin(0.6) = 1.2870022 radians about Y: asin(-2 (x z - w y)) = asin(0.96).
        // Planned difference from legacy: Balance (Geometry.cs lines 1041-1052) would set w = sqrt(1 + 0.36) = 1.166,
        // so that -2 (x z - w y) = 1.4 is clamped to 1 and MorphMaker shows pi / 2.
        var adjustment = new SlotAdjustment { Quaternion = new MeshVector4(0f, 0.6f, 0f, 0.8f) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Radians, BoneSpace.Local, null);

        edit.RotationY.Should().BeApproximately(2 * Math.Asin(0.6), 1e-6);
        edit.RotationX.Should().Be(0);
        edit.RotationZ.Should().Be(0);
    }

    [Fact]
    public void ToEdit_NegativeW_KeepsTheTurn_WhereMorphMakerBalanceDropsTheSign()
    {
        // (0.6, 0, 0, -0.8) is the same turn as (-0.6, 0, 0, 0.8): atan2(2 w x, w^2 - x^2) = atan2(-0.96, 0.28), a
        // turn of -1.2870022 radians about X. Balance would make w = +0.8, the turn +1.2870022.
        var adjustment = new SlotAdjustment { Quaternion = new MeshVector4(0.6f, 0f, 0f, -0.8f) };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Radians, BoneSpace.Local, null);

        edit.RotationX.Should().BeApproximately(-2 * Math.Asin(0.6), 1e-6);
    }

    [Fact]
    public void ToEdit_Global_TurnsBackWithTheParentRotation()
    {
        // The inverse of Global_UsesTheGlobalRotationOfTheParent_NotItsLocalRotation: R v R^-1 takes (2, 3, 1) back to
        // (1, 2, 3); the rows of R * diag(1.2, 1.3, 1.1) have the lengths (1.1, 1.2, 1.3).
        var adjustment = new SlotAdjustment
        {
            SlotNameHash = Jaw,
            Offset = new MeshVector3(2f, 3f, 1f),
            Scale = new MeshVector3(0.2f, 0.3f, 0.1f),
            Quaternion = new MeshVector4(0f, 0f, S, S),
        };

        var edit = BoneDeltaBuilder.ToEdit(adjustment, BoneAngleUnit.Degrees, BoneSpace.Global, Rig());

        edit.OffsetX.Should().BeApproximately(1, 1e-6);
        edit.OffsetY.Should().BeApproximately(2, 1e-6);
        edit.OffsetZ.Should().BeApproximately(3, 1e-6);
        edit.ScaleX.Should().BeApproximately(0.1, 1e-6);
        edit.ScaleY.Should().BeApproximately(0.2, 1e-6);
        edit.ScaleZ.Should().BeApproximately(0.3, 1e-6);
        edit.RotationX.Should().BeApproximately(90, 1e-4);
        edit.RotationY.Should().BeApproximately(0, 1e-4);
        edit.RotationZ.Should().BeApproximately(0, 1e-4);
    }

    [Fact]
    public void BoneHash_IsTheFnv32OfTheNameInLowerCase()
    {
        BoneDeltaBuilder.BoneHash("b__Head__").Should().Be(Fnv1_32("b__head__"));
        BoneDeltaBuilder.BoneHash("B__HEAD__").Should().Be(BoneDeltaBuilder.BoneHash("b__head__"));
    }

    [Fact]
    public void InstanceOf_IsTheFnv64OfTheNameInLowerCase_WithTheHighBit()
    {
        // Line 279: FNVhash.FNV64(text) | 0x8000000000000000. FNV-1: hash = hash * prime, then hash ^= byte.
        ulong expected = Fnv1_64("mymod_longneck") | 0x8000000000000000UL;

        BoneDeltaBuilder.InstanceOf("MyMod_LongNeck").Should().Be(expected);
        BoneDeltaBuilder.InstanceOf("mymod_longneck").Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("caf\u00e9")]
    [InlineData("tab\there")]
    public void InstanceOf_RefusesANameThatGivesNoUniqueHash(string name)
    {
        var act = () => BoneDeltaBuilder.InstanceOf(name);

        act.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("name");
    }

    [Fact]
    public void InstanceOf_NamesTheCharThatIsNotAscii()
    {
        var act = () => BoneDeltaBuilder.InstanceOf("caf\u00e9");

        act.Should().Throw<ArgumentException>().WithMessage(
            "The name of a BOND has the char U+00E9 at char index 3. The hash does not keep a char above U+007F (it reads it as '?', and U+212A as 'k'), so two names would give one instance. Give a name of printable ASCII chars.*");
    }

    [Fact]
    public void InstanceOf_NamesAControlChar_WithItsOwnReason()
    {
        // The hash keeps the byte of a control char, so the reason of a char above U+007F does not hold for it.
        var act = () => BoneDeltaBuilder.InstanceOf("a\tb");

        act.Should().Throw<ArgumentException>().WithMessage(
            "The name of a BOND has the control char U+0009 at char index 1, which does not show in a name. Give a name of printable ASCII chars.*");
    }

    [Fact]
    public void Build_WritesTheBondOfMorphMaker_AndItReadsBack()
    {
        // BOND.cs lines 96-119: version 3, one public key, no external or delay-load key, one object at 20 + 16 + 8 =
        // 44 of length 8 + 44, then body version 1, the count and each adjustment (hash, offset, scale, quaternion).
        var adjustment = new SlotAdjustment
        {
            SlotNameHash = Head,
            Offset = new MeshVector3(0.1f, 0.2f, 0.3f),
            Scale = new MeshVector3(0.4f, 0.5f, 0.6f),
            Quaternion = new MeshVector4(0f, 0f, S, S),
        };

        var resource = BoneDeltaBuilder.Build(0x0123456789ABCDEFUL, [adjustment]);

        resource.Key.Should().Be(new ResourceKey(0x0355E0A6, 0, 0x0123456789ABCDEFUL));
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            w.Write(3u); w.Write(1u); w.Write(0u); w.Write(0u); w.Write(1u);
            w.Write(0x0123456789ABCDEFUL); w.Write(0x0355E0A6u); w.Write(0u); // the public key, ITG
            w.Write(44u); w.Write(52u);
            w.Write(1u); w.Write(1);
            w.Write(Head);
            w.Write(0.1f); w.Write(0.2f); w.Write(0.3f);
            w.Write(0.4f); w.Write(0.5f); w.Write(0.6f);
            w.Write(0f); w.Write(0f); w.Write(S); w.Write(S);
        }
        var data = resource.Data.ToArray();
        data.Should().Equal(ms.ToArray());

        var back = new RcolResource(resource.Key, data);
        back.HeaderLayout.Should().Be(RcolHeaderLayout.ContextData);
        back.Data.ToArray().Should().Equal(data);
        ((BondBlock)back.Chunks[0].Block).Adjustments.Should().Equal(adjustment);
    }

    [Fact]
    public void Build_ByKey_StoresTheKeyWithItsGroup_InTheKeyAndInThePublicKeyOfTheData()
    {
        var adjustment = BoneDeltaBuilder.ToAdjustment(new BoneEdit { BoneHash = Head, OffsetY = 0.01 },
            BoneAngleUnit.Degrees, BoneSpace.Local, null);
        var key = new ResourceKey(BondBlock.TypeId, 0x00ABCDEF, 0x0123456789ABCDEFUL);

        var resource = BoneDeltaBuilder.Build(key, [adjustment]);

        resource.Key.Should().Be(key);
        var data = resource.Data.ToArray();
        // The public key (ITG) at offset 20: instance, type, group.
        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(20)).Should().Be(key.Instance);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(28)).Should().Be(BondBlock.TypeId);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(32)).Should().Be(0x00ABCDEFu);
        var back = new RcolResource(key, data);
        back.Chunks[0].TgiBlock.ResourceGroup.Should().Be(0x00ABCDEFu);
        // With group 0, the key gives the bytes of the build by instance.
        BoneDeltaBuilder.Build(key with { ResourceGroup = 0 }, [adjustment]).Data.ToArray()
            .Should().Equal(BoneDeltaBuilder.Build(key.Instance, [adjustment]).Data.ToArray());
    }

    [Fact]
    public void Build_ByKeyOfAnotherType_IsRefused()
    {
        var act = () => BoneDeltaBuilder.Build(new ResourceKey(0x067CAA11, 0, 1), []);
        act.Should().Throw<ArgumentException>().WithMessage("The key has the type 0x067CAA11, and a BOND has the type 0x0355E0A6.*")
            .Which.ParamName.Should().Be("key");
    }

    [Fact]
    public void Build_ByName_UsesTheInstanceOfTheName_AndCopiesTheAdjustments()
    {
        var adjustment = BoneDeltaBuilder.ToAdjustment(new BoneEdit { BoneHash = Head, OffsetY = 0.01 },
            BoneAngleUnit.Degrees, BoneSpace.Local, null);

        var resource = BoneDeltaBuilder.Build("mymod_longneck", [adjustment]);
        adjustment.SlotNameHash = 1;

        resource.Key.Instance.Should().Be(BoneDeltaBuilder.InstanceOf("mymod_longneck"));
        resource.Key.ResourceType.Should().Be(BondBlock.TypeId);
        resource.Key.ResourceGroup.Should().Be(0u);
        var block = (BondBlock)resource.Chunks[0].Block;
        block.Adjustments.Should().ContainSingle().Which.SlotNameHash.Should().Be(Head);
        block.Version.Should().Be(1u);
    }

    [Fact]
    public void Build_NoAdjustment_IsTheNewBondOfMorphMaker()
    {
        var resource = BoneDeltaBuilder.Build(5UL, []);

        new RcolResource(resource.Key, resource.Data).Chunks.Should().ContainSingle();
        resource.Data.Length.Should().Be(20 + 16 + 8 + 8);
    }

    [Fact]
    public void Build_TakesTheMostAdjustmentsThatTheReaderTakes_AndRefusesMore()
    {
        var many = Enumerable.Range(0, 10000).Select(i => new SlotAdjustment { SlotNameHash = (uint)i }).ToList();

        var resource = BoneDeltaBuilder.Build(7UL, many);
        ((BondBlock)new RcolResource(resource.Key, resource.Data).Chunks[0].Block).Adjustments.Should().HaveCount(10000);

        many.Add(new SlotAdjustment());
        var act = () => BoneDeltaBuilder.Build(7UL, many);
        act.Should().Throw<ArgumentException>().WithMessage("There are more than 10000 adjustments*");
    }

    [Fact]
    public void Build_RefusesANullAdjustment()
    {
        var act = () => BoneDeltaBuilder.Build(7UL, [new SlotAdjustment(), null!]);

        act.Should().Throw<ArgumentException>().WithMessage("Adjustment 2 is null.*");
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ToAdjustment_RefusesAValueThatIsNotFinite(double value)
    {
        var act = () => BoneDeltaBuilder.ToAdjustment(new BoneEdit { ScaleY = value }, BoneAngleUnit.Degrees,
            BoneSpace.Local, null);

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("BoneEdit.ScaleY is *");
    }

    [Fact]
    public void ToAdjustment_RefusesAResultThatAFloatCannotHold()
    {
        var act = () => BoneDeltaBuilder.ToAdjustment(new BoneEdit { OffsetX = 1e300 }, BoneAngleUnit.Degrees,
            BoneSpace.Local, null);

        act.Should().Throw<MorphBuildException>().WithMessage("*a value that a float cannot hold*");
    }

    [Fact]
    public void RefusesAnOptionThatIsNoValueOfItsEnum()
    {
        var edit = new BoneEdit();
        var adjustment = new SlotAdjustment();

        ((Action)(() => BoneDeltaBuilder.ToAdjustment(edit, (BoneAngleUnit)2, BoneSpace.Local, null)))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("unit")
            .WithMessage("The unit 2 is not a value of BoneAngleUnit (Degrees or Radians).*");
        ((Action)(() => BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, (BoneSpace)2, null)))
            .Should().Throw<ArgumentOutOfRangeException>().WithParameterName("space")
            .WithMessage("The space 2 is not a value of BoneSpace (Local or Global).*");
        ((Action)(() => BoneDeltaBuilder.ToEdit(adjustment, (BoneAngleUnit)(-1), BoneSpace.Local, null)))
            .Should().Throw<ArgumentOutOfRangeException>().Which.ParamName.Should().Be("unit");
        ((Action)(() => BoneDeltaBuilder.ToAdjustment(null!, BoneAngleUnit.Degrees, BoneSpace.Local, null)))
            .Should().Throw<ArgumentNullException>();
        ((Action)(() => BoneDeltaBuilder.ToEdit(null!, BoneAngleUnit.Degrees, BoneSpace.Local, null)))
            .Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Global_RefusesAParentIndexPastTheLastBone()
    {
        // RIG.cs line 301 reads rig.bones[parentBoneIndex] and throws IndexOutOfRangeException.
        var rig = Rig();
        rig.Bones[3].ParentBoneIndex = 4;

        var act = () => BoneDeltaBuilder.ToAdjustment(new BoneEdit { BoneHash = Jaw }, BoneAngleUnit.Degrees,
            BoneSpace.Global, rig);

        act.Should().Throw<ArgumentException>().WithMessage(
            "The rig bone 4 ('b__Jaw__') has the parent bone index 4, and the rig has 4 bones.*");
    }

    [Fact]
    public void Global_RefusesAChainOfParentsThatComesBack()
    {
        var rig = Rig();
        rig.Bones[1].ParentBoneIndex = 2;

        var act = () => BoneDeltaBuilder.ToAdjustment(new BoneEdit { BoneHash = Jaw }, BoneAngleUnit.Degrees,
            BoneSpace.Global, rig);

        act.Should().Throw<ArgumentException>().WithMessage(
            "The chain of parents of rig bone 3 ('b__Head__') comes back to rig bone 3 ('b__Head__').*");
    }

    [Fact]
    public void Global_ParentOfAParentPastTheLastBone_IsARoot()
    {
        // RIG.cs line 344: a parent index outside the bones ends the chain, so Spine is a root here and the parent
        // rotation of Head is the local rotation of Spine, Z90.
        var rig = Rig();
        rig.Bones[1].ParentBoneIndex = 99;
        var edit = new BoneEdit { BoneHash = Head, OffsetX = 1 };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, rig);

        ShouldBe(adjustment.Offset, 0, -1, 0);
    }

    [Fact]
    public void Global_ParentAfterTheBone_TakesTheRotationOfTheParent()
    {
        // Planned difference from legacy: MorphMaker computes the global rotations in the order of the bones, so a
        // parent after its child has the rotation (0, 0, 0, 0) at that time. Here the bones are in another order with
        // the same tree, and give the same result as Global_UsesTheGlobalRotationOfTheParent_NotItsLocalRotation.
        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(TestRig.Bone("b__Jaw__", 1));
        rig.AddBone(TestRig.Bone("b__Head__", 2, default, new Vector4(S, 0f, 0f, S)));
        rig.AddBone(TestRig.Bone("b__Spine__", 3, default, new Vector4(0f, 0f, S, S)));
        rig.AddBone(TestRig.Bone("b__ROOT__", -1));
        var edit = new BoneEdit { BoneHash = Jaw, OffsetX = 1, OffsetY = 2, OffsetZ = 3 };

        var adjustment = BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, rig);

        ShouldBe(adjustment.Offset, 2, 3, 1);
    }

    [Fact]
    public void Global_RefusesANullBone_AndAnOrientationThatIsNotFinite()
    {
        var withNull = Rig();
        withNull.Bones.Add(null!);
        var notFinite = Rig();
        notFinite.Bones[1].Orientation = new MeshVector4(float.NaN, 0f, 0f, 1f);
        var edit = new BoneEdit { BoneHash = Head };

        ((Action)(() => BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, BoneSpace.Global, withNull)))
            .Should().Throw<ArgumentException>().WithMessage("Rig bone 5 is null.*");
        ((Action)(() => BoneDeltaBuilder.ToEdit(new SlotAdjustment { SlotNameHash = Head }, BoneAngleUnit.Degrees,
                BoneSpace.Global, notFinite)))
            .Should().Throw<ArgumentException>().WithMessage("The rig bone 2 ('b__Spine__') has an orientation that is not finite.*");
    }

    [Fact]
    public void Local_DoesNotReadTheRig()
    {
        var rig = Rig();
        rig.Bones.Add(null!);

        var act = () => BoneDeltaBuilder.ToAdjustment(new BoneEdit { BoneHash = Head }, BoneAngleUnit.Degrees,
            BoneSpace.Local, rig);

        act.Should().NotThrow();
    }

    private static uint Fnv1_32(string text)
    {
        uint hash = 0x811C9DC5;
        foreach (byte b in Encoding.ASCII.GetBytes(text))
        {
            hash *= 0x01000193;
            hash ^= b;
        }
        return hash;
    }

    private static ulong Fnv1_64(string text)
    {
        ulong hash = 0xCBF29CE484222325;
        foreach (byte b in Encoding.ASCII.GetBytes(text))
        {
            hash *= 0x00000100000001B3;
            hash ^= b;
        }
        return hash;
    }
}
