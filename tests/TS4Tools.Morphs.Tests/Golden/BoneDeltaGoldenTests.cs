// Source: legacy_references/TS4MorphMaker/src/MakeBoneDelta.cs lines 215-351 (SaveBone, ShowBoneInfo), Geometry.cs
// lines 893-1360 and BOND.cs lines 90-94 and 174-210. The expected values are the output of that original code,
// compiled and run on .NET 10 on Linux (commit a229c8a01bcd5fea2dae54a9b8cfca2b41a948d3): the oracle commands
// bond-to-adjust, bond-to-edit and bond-write, on inputs of our own. Data/README.md says how. The two TSV files hold
// the inputs and the expected bits of each case; the .bond files are the expected bytes of the bond-write runs.

using AwesomeAssertions;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Geometry;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Morphs.Tests.Golden;

public class BoneDeltaGoldenTests
{
    private static BoneAngleUnit Unit(string text) => Enum.Parse<BoneAngleUnit>(text);

    private static BoneSpace Space(string text) => Enum.Parse<BoneSpace>(text);

    private static MorphQuaternion Rot(string[] row) =>
        new(GoldenData.Double(row[3]), GoldenData.Double(row[4]), GoldenData.Double(row[5]), GoldenData.Double(row[6]));

    private static TheoryData<string> Names(string file)
    {
        var data = new TheoryData<string>();
        foreach (var row in GoldenData.ReadTsv(file))
            data.Add(row[0]);
        return data;
    }

    private static string[] Row(string file, string name) =>
        GoldenData.ReadTsv(file).Single(row => row[0] == name);

    // ---- ToAdjustment: every case of the oracle command bond-to-adjust (rad/deg x local/global x 6 value sets). ----

    public static TheoryData<string> AdjustmentCases => Names("to-adjustment.tsv");

    [Theory]
    [MemberData(nameof(AdjustmentCases))]
    public void ToAdjustment_GivesTheFloatBitsOfTheOriginalMorphMakerCode(string name)
    {
        var row = Row("to-adjustment.tsv", name);
        var edit = new BoneEdit
        {
            OffsetX = GoldenData.Double(row[7]),
            OffsetY = GoldenData.Double(row[8]),
            OffsetZ = GoldenData.Double(row[9]),
            ScaleX = GoldenData.Double(row[10]),
            ScaleY = GoldenData.Double(row[11]),
            ScaleZ = GoldenData.Double(row[12]),
            RotationX = GoldenData.Double(row[13]),
            RotationY = GoldenData.Double(row[14]),
            RotationZ = GoldenData.Double(row[15]),
        };

        var a = BoneDeltaBuilder.ToAdjustmentWith(edit, Unit(row[1]), Space(row[2]), Rot(row));

        float[] actual = [a.Offset.X, a.Offset.Y, a.Offset.Z, a.Scale.X, a.Scale.Y, a.Scale.Z,
            a.Quaternion.X, a.Quaternion.Y, a.Quaternion.Z, a.Quaternion.W];
        // The oracle has the adjustment of MorphMaker in memory, with a unit quaternion. ToAdjustment gives the form
        // of the game (a planned difference, see BoneDeltaBuilder): (x, y, z, w - 1) of the same rotation with w at
        // or above 0, and (0, 0, 0, 0) for no rotation. So the offset and the scale have the bits of the oracle, X,
        // Y and Z have them too (with the other sign for an oracle W below 0), and W is the oracle W less 1.
        float ox = BitConverter.UInt32BitsToSingle(GoldenData.Bits(row[22]));
        float oy = BitConverter.UInt32BitsToSingle(GoldenData.Bits(row[23]));
        float oz = BitConverter.UInt32BitsToSingle(GoldenData.Bits(row[24]));
        float ow = BitConverter.UInt32BitsToSingle(GoldenData.Bits(row[25]));
        for (var i = 0; i < 6; i++)
        {
            var expected = GoldenData.Bits(row[16 + i]);
            if (IsRoundingNoise(BitConverter.UInt32BitsToSingle(expected)) && IsRoundingNoise(actual[i]))
                continue;
            BitConverter.SingleToUInt32Bits(actual[i]).Should().Be(expected, $"value {i} is {actual[i]:R} and the oracle has 0x{expected:X8}");
        }

        if (ox == 0f && oy == 0f && oz == 0f)
        {
            a.Quaternion.Should().Be(new MeshVector4(0f, 0f, 0f, 0f), "no rotation is the empty quaternion");
            return;
        }

        float sign = ow < 0f ? -1f : 1f;
        float[] xyz = [sign * ox, sign * oy, sign * oz];
        for (var i = 0; i < 3; i++)
        {
            if (IsRoundingNoise(xyz[i]) && IsRoundingNoise(actual[6 + i]))
                continue;
            actual[6 + i].Should().Be(xyz[i], $"part {i} of the quaternion has the bits of the oracle");
        }
        // W comes from the double W less 1, and the oracle has only the float W: they agree within a step of a float.
        ((double)actual[9]).Should().BeApproximately((double)(sign * ow) - 1d, 1e-7);
    }

    // A value that is exactly 0 in theory (for example the W of a half turn) comes out of the conversion as what the
    // rounding of Math.Sin and Math.Cos leaves, and .NET takes those two from the C runtime of the platform. For the
    // turn by 45, 90 and -135 degrees the oracle run on Linux has 0 and 8.3e-17, and Windows gives 5.6e-17 for both.
    // Such a value has no bits that the code decides, so the test accepts each value below the limit where the
    // oracle is below it too. The limit is 1e-15, about four steps of a double near 1, and a part of a unit
    // quaternion or a product of the inputs of the cases is never that small unless it is 0 in theory.
    private const float RoundingNoise = 1e-15f;

    private static bool IsRoundingNoise(float value) => Math.Abs(value) <= RoundingNoise;

    // ---- ToEdit. MorphMaker calls Quaternion.Balance (Geometry.cs lines 1041-1052, which has a sign error); the port
    // normalizes instead (planned difference from legacy, see the header of BoneDeltaBuilder.cs). The two agree where
    // Balance and Normalize agree: the empty quaternions (0, 0, 0, 0) and (0, 0, 0, 1), and (1, 0, 0, 0). The file
    // to-edit.tsv holds these three, each with the identity and two other rotations, in radians and degrees, local
    // and global.
    // Left out on purpose: a pure X turn whose length is not exactly 1 in float, for example (0.6, 0, 0, 0.8),
    // (-0.6, 0, 0, 0.8) and (0.70710677, 0, 0, 0.70710677). The original code works in float and the port normalizes
    // in double, so the angle about X differs by one float step (about 1.2e-7 rad, 6.9e-6 degrees: for (0.6, 0, 0,
    // 0.8) local radians the oracle gives 1.2870022058486938, the port 1.2870020866394043). That is no defect in the
    // formula, and a test with a tolerance would show nothing that the tests of BoneDeltaBuilder do not. ----

    public static TheoryData<string> EditCases => Names("to-edit.tsv");

    [Theory]
    [MemberData(nameof(EditCases))]
    public void ToEdit_GivesTheDoubleBitsOfTheOriginalMorphMakerCode_WhereBalanceAndNormalizeAgree(string name)
    {
        var row = Row("to-edit.tsv", name);
        var adjustment = new SlotAdjustment
        {
            Offset = new MeshVector3(GoldenData.Float(row[7]), GoldenData.Float(row[8]), GoldenData.Float(row[9])),
            Scale = new MeshVector3(GoldenData.Float(row[10]), GoldenData.Float(row[11]), GoldenData.Float(row[12])),
            Quaternion = new MeshVector4(GoldenData.Float(row[13]), GoldenData.Float(row[14]), GoldenData.Float(row[15]), GoldenData.Float(row[16])),
        };

        var e = BoneDeltaBuilder.ToEditWith(adjustment, Unit(row[1]), Space(row[2]), Rot(row));

        double[] actual = [e.OffsetX, e.OffsetY, e.OffsetZ, e.ScaleX, e.ScaleY, e.ScaleZ, e.RotationX, e.RotationY, e.RotationZ];
        for (var i = 0; i < 9; i++)
        {
            var expected = GoldenData.Bits64(row[17 + i]);
            BitConverter.DoubleToUInt64Bits(actual[i]).Should().Be(expected, $"value {i} is {actual[i]:R} and the oracle has 0x{expected:X16}");
        }
    }

    [Fact]
    public void ToEdit_PlannedDifference_BalanceOfMorphMakerDoesNotGiveAUnitQuaternionWhenYIsNotZero()
    {
        // Oracle: bond-to-edit --adjust 0.01 -0.02 0.03 0.1 -0.05 0.2 0 0.6 0 0.8, radians, local. MorphMaker gives
        // rotX 0, rotY 0x3FF921FB60000000 = 1.5707963705062866 (a quarter turn: Balance (Geometry.cs lines
        // 1041-1052) computes m = x*x - y*y - z*z = -0.36 and takes the square root of 1 - m, which is not the length
        // of the quaternion), rotZ 0. The port normalizes, and the quaternion of a turn about Y by 2 * atan2(0.6,
        // 0.8) gives 1.2870 rad. Planned difference from legacy (BoneDeltaBuilder.cs header).
        var adjustment = new SlotAdjustment { Quaternion = new MeshVector4(0f, 0.6f, 0f, 0.8f) };

        var e = BoneDeltaBuilder.ToEditWith(adjustment, BoneAngleUnit.Radians, BoneSpace.Local, MorphQuaternion.Identity);

        BitConverter.DoubleToUInt64Bits(Math.Atan2(0.6, 0.8) * 2).Should().NotBe(0x3FF921FB60000000UL);
        e.RotationX.Should().Be(0d);
        e.RotationY.Should().BeApproximately(2 * Math.Atan2(0.6f, 0.8f), 1e-6);
        e.RotationY.Should().BeApproximately(1.2870, 1e-4);
        e.RotationZ.Should().Be(0d);
    }

    // ---- Build: the oracle command bond-write. MorphMaker writes the W of a quaternion as 0 when none of X, Y and Z is
    // above 0 (BOND.cs lines 203-210); the port keeps W (planned difference from legacy, see the header of
    // BoneDeltaBuilder.cs). Everything else must be equal. ----

    private static SlotAdjustment Adjustment(uint hash, float[] v) => new()
    {
        SlotNameHash = hash,
        Offset = new MeshVector3(v[0], v[1], v[2]),
        Scale = new MeshVector3(v[3], v[4], v[5]),
        Quaternion = new MeshVector4(v[6], v[7], v[8], v[9]),
    };

    // case name, BOND name, the adjustments of the oracle command line, the instance that the oracle printed.
    public static TheoryData<string, string, ulong> BuildCases => new()
    {
        { "none", "empty", 0xA5FE1DA6509E2EB4UL },
        { "one", "one", 0xD8ADC6186B88367FUL },
        { "two", "my_test_morph", 0x9DB1CF07F532AF8DUL },
        { "negq", "NegQuat", 0xAED27656C5FA6180UL },
    };

    private static SlotAdjustment[] BuildInput(string name) => name switch
    {
        "none" => [],
        "one" => [Adjustment(0xABCD, [1, 2, 3, 0.1f, 0.2f, 0.3f, 0, 0, 0, 1])],
        "two" =>
        [
            Adjustment(0x1A2B3C4D, [0.01f, -0.02f, 0.03f, 0.1f, -0.05f, 0.2f, 0.1f, -0.2f, 0.3f, 0.9f]),
            Adjustment(0xDEADBEEF, [0, 0, 0, 0, 0, 0, 0, 0, 0, 1]),
        ],
        "negq" => [Adjustment(1, [0.5f, 0.25f, -0.125f, 0, 0.5f, -0.25f, -0.1f, -0.2f, -0.3f, 0.9f])],
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    // The block of a BOND: 44 bytes for each adjustment from offset 0x34 (header, then the count at 0x30), W at +40.
    private const int FirstAdjustment = 0x34;
    private const int AdjustmentSize = 44;
    private const int WOffset = 40;

    [Theory]
    [MemberData(nameof(BuildCases))]
    public void Build_GivesTheBytesOfTheOriginalMorphMakerCode_ExceptTheWOfAQuaternionWithNoPositiveXyz(string name, string bondName, ulong instance)
    {
        var oracle = GoldenData.ReadBytes($"bondwrite_{name}.bond");
        var input = BuildInput(name);

        var resource = BoneDeltaBuilder.Build(bondName, input);

        resource.Key.Instance.Should().Be(instance);
        resource.Key.ResourceType.Should().Be(0x0355E0A6u);
        resource.Key.ResourceGroup.Should().Be(0u);
        var actual = resource.Data.ToArray();

        // The expected bytes of the port: the oracle bytes, with the W that MorphMaker zeroed given back.
        var expected = (byte[])oracle.Clone();
        var zeroed = 0;
        for (var i = 0; i < input.Length; i++)
        {
            var q = input[i].Quaternion;
            if (q.X > 0 || q.Y > 0 || q.Z > 0)
                continue;
            var at = FirstAdjustment + (i * AdjustmentSize) + WOffset;
            BitConverter.ToUInt32(oracle, at).Should().Be(0u, $"MorphMaker writes W of adjustment {i} as 0");
            BitConverter.GetBytes(q.W).CopyTo(expected, at);
            zeroed++;
        }

        actual.Length.Should().Be(oracle.Length);
        var first = GoldenData.FirstDifference(expected, actual);
        first.Should().Be(-1, $"the first byte that differs is at offset {first}");
        if (zeroed == 0)
            GoldenData.FirstDifference(oracle, actual).Should().Be(-1, "the rule does not touch this case, so the bytes of the oracle are the bytes of the port");
        else
            actual.Should().NotEqual(oracle);
    }
}
