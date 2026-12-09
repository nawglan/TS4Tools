// Source: no legacy counterpart (s4pe has no Blender support). These tests are proofs A and B of the design
// (docs/superpowers/specs/2026-12-09-blender-clip-exchange-design.md, "Build order and tests"): the conversion of the
// Blender script gives the game rig and the decoded game clip from files that Sims 4 Studio made.

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Blender.Tests;

/// <summary>
/// <see cref="BlenderClipExchange.ReadAsync"/> on the Sims 4 Studio samples. Each test needs Blender
/// (<c>TS4TOOLS_BLENDER</c>), the sample and the game package (<c>TS4TOOLS_GAME_DIR</c>), and skips without them.
/// </summary>
[Trait("Category", "RealData")]
public class BlendReadTests
{
    private const string GamePackage = "Data/Client/ClientFullBuild0.package";
    private const uint ClipType = 0x6B20C4F3;
    private const ulong AdultRig = 0xD057FCC534C1BCBB;
    private const ulong ChildRig = 0x2183C4B327C38FC9;
    private const string DanceSample = "a_motive_bladder_idle_dance.blend";
    private const string WalkSample = "a_loco_walk_avoidance_male_x.blend";
    private static readonly string[] EyelidBones = ["b__L_LoLid__", "b__R_LoLid__", "b__L_UpLid__", "b__R_UpLid__"];

    public static TheoryData<string, ulong> RigSamples => new()
    {
        { DanceSample, AdultRig },
        { "child_rig.blend", ChildRig },
    };

    public static TheoryData<string, ulong> ClipSamples => new()
    {
        { DanceSample, 0x2200D68D84C323C0 },
        { WalkSample, 0x09FD43436D5E0B95 },
    };

    [Theory]
    [MemberData(nameof(RigSamples))]
    public async Task Read_StudioRig_RestBonesEqualTheGameRig(string sample, ulong rigInstance)
    {
        var (blend, gamePath) = Require(sample);
        var rig = ClipAnimation.FromRig(await LoadRig(gamePath, rigInstance));

        var content = await ReadAsync(blend);

        var file = content.Animation;
        var byName = file.Bones.Select((b, i) => (b.Name, i)).ToDictionary(p => p.Name, p => p.i, StringComparer.Ordinal);
        foreach (var bone in rig.Bones)
        {
            byName.Should().ContainKey(bone.Name);
            var other = file.Bones[byName[bone.Name]];
            string parent = bone.Parent < 0 ? "" : rig.Bones[bone.Parent].Name;
            string otherParent = other.Parent < 0 ? "" : file.Bones[other.Parent].Name;
            otherParent.Should().Be(parent, $"{bone.Name} has the parent of the game rig");
            AssertClose(bone.Name, "rest translation", 1e-4f,
                [bone.Tx, bone.Ty, bone.Tz], [other.Tx, other.Ty, other.Tz]);
            AssertRotationClose(bone.Name, "rest rotation", 1e-4f,
                (bone.Rx, bone.Ry, bone.Rz, bone.Rw), (other.Rx, other.Ry, other.Rz, other.Rw));
        }
    }

    [Theory]
    [MemberData(nameof(ClipSamples))]
    public async Task Read_StudioExport_PosesEqualTheDecodedGameClip(string sample, ulong clipInstance)
    {
        var (blend, gamePath) = Require(sample);
        RigResource rig;
        ClipResource clip;
        await using (var game = await DbpfPackage.OpenAsync(gamePath))
        {
            rig = await LoadRig(game, AdultRig);
            var entry = game.Find(new ResourceKey(ClipType, 0, clipInstance));
            entry.Should().NotBeNull();
            clip = new ClipResource(entry!.Key, (await game.GetResourceDataAsync(entry)).ToArray());
        }
        var expected = ClipAnimation.FromClip(clip, rig);

        var content = await ReadAsync(blend);

        var file = content.Animation;
        file.TickCount.Should().Be(expected.TickCount);
        var byName = file.Bones.Select((b, i) => (b.Name, i)).ToDictionary(p => p.Name, p => p.i, StringComparer.Ordinal);
        var tracks = file.Tracks.ToDictionary(t => t.Bone);
        int compared = 0;
        for (int bone = 0; bone < expected.Bones.Count; bone++)
        {
            string name = expected.Bones[bone].Name;
            if (EyelidBones.Contains(name))
                continue;
            byName.Should().ContainKey(name);
            var track = tracks[byName[name]];
            track.Translation.Should().HaveCount(file.TickCount, $"{name} has one translation key for each tick");
            track.Rotation.Should().HaveCount(file.TickCount, $"{name} has one rotation key for each tick");
            for (int tick = 0; tick < expected.TickCount; tick++)
            {
                // A bone with a zero scale makes the matrices below it singular, so the values of the file below it
                // say nothing about the conversion (ruling of the plan's controller).
                if (UnderZeroScale(expected, bone, tick))
                    continue;
                var t = track.Translation![tick];
                var r = track.Rotation![tick];
                t.Tick.Should().Be((ushort)tick);
                r.Tick.Should().Be((ushort)tick);
                var (tx, ty, tz) = expected.TranslationAt(bone, tick);
                AssertClose(name, $"translation at tick {tick}", 1e-3f, [tx, ty, tz], [t.X, t.Y, t.Z]);
                AssertRotationClose(name, $"rotation at tick {tick}", 1e-3f, expected.RotationAt(bone, tick),
                    (r.X, r.Y, r.Z, r.W));
                compared++;
            }
        }

        compared.Should().BeGreaterThan((expected.Bones.Count - EyelidBones.Length) * expected.TickCount * 9 / 10);
    }

    [Fact]
    public async Task Read_StudioExport_ReportsCurveKeyCounts()
    {
        var (blend, _) = Require(DanceSample);

        var content = await ReadAsync(blend);

        content.Armature.Should().Be("rig");
        content.Action.Should().Be("a_motive_bladder_idle_dance_x");
        content.CurveKeyCounts.Should().HaveCount(97);
        content.CurveKeyCounts["b__ROOT_bind__"].Location.Should().Be(160);
        content.CurveKeyCounts["b__ROOT_bind__"].Rotation.Should().Be(166);
    }

    [Fact]
    public async Task Read_FileWithCopiedBones_KeepsThem()
    {
        var (blend, _) = Require(DanceSample);

        var content = await ReadAsync(blend);

        var bones = content.Animation.Bones;
        bones.Should().HaveCount(330);
        var copies = bones.Where(b => b.Name.EndsWith(".001", StringComparison.Ordinal)).ToList();
        copies.Should().HaveCount(165);
        copies.Should().OnlyContain(b => b.Parent == -1);
    }

    private static (string Blend, string GamePath) Require(string sample)
    {
        Assert.SkipWhen(BlenderTestEnv.BlenderPath is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        var blend = BlenderTestEnv.Sample(sample);
        Assert.SkipWhen(blend is null, $"the sample {sample} is not found");
        var gamePath = BlenderTestEnv.GamePackage(GamePackage);
        Assert.SkipWhen(gamePath is null, $"{GamePackage} is not found (TS4TOOLS_GAME_DIR)");
        return (blend!, gamePath!);
    }

    private static async Task<BlendContent> ReadAsync(string blend)
    {
        var runner = await BlenderTestEnv.RunnerAsync();
        return await BlenderClipExchange.ReadAsync(runner, blend, null, null, BlenderRunner.DefaultTimeout,
            CancellationToken.None);
    }

    private static async Task<RigResource> LoadRig(string gamePath, ulong instance)
    {
        await using var game = await DbpfPackage.OpenAsync(gamePath);
        return await LoadRig(game, instance);
    }

    private static async Task<RigResource> LoadRig(DbpfPackage game, ulong instance)
    {
        var entry = game.Find(new ResourceKey(RigResource.TypeId, 0, instance));
        entry.Should().NotBeNull($"rig {instance:X16} is in the game package");
        return new RigResource(entry!.Key, (await game.GetResourceDataAsync(entry)).ToArray());
    }

    /// <summary>True when the bone or a bone above it has a scale component of zero at the tick.</summary>
    private static bool UnderZeroScale(ClipAnimation animation, int bone, int tick)
    {
        for (int b = bone; b >= 0; b = animation.Bones[b].Parent)
        {
            var (x, y, z) = animation.ScaleAt(b, tick);
            if (Math.Abs(x) < 1e-6f || Math.Abs(y) < 1e-6f || Math.Abs(z) < 1e-6f)
                return true;
        }
        return false;
    }

    private static void AssertClose(string bone, string what, float tolerance, float[] expected, float[] actual)
    {
        for (int i = 0; i < expected.Length; i++)
            actual[i].Should().BeApproximately(expected[i], tolerance, $"{bone} {what} component {i}");
    }

    private static void AssertRotationClose(string bone, string what, float tolerance,
        (float X, float Y, float Z, float W) expected, (float X, float Y, float Z, float W) actual)
    {
        // q and -q are the same rotation.
        float sign = expected.X * actual.X + expected.Y * actual.Y + expected.Z * actual.Z + expected.W * actual.W < 0
            ? -1f : 1f;
        AssertClose(bone, what, tolerance, [expected.X, expected.Y, expected.Z, expected.W],
            [sign * actual.X, sign * actual.Y, sign * actual.Z, sign * actual.W]);
    }
}
