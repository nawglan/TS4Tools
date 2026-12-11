// Source: no legacy counterpart (see ClipValueCodec.cs).

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// A game clip and the copy that Sims 4 Studio wrote store different numbers for the same movement. Both must decode to the
/// same values, so a decoder with a wrong offset, scale or bit layout fails here. The game clip is the copy that the game
/// uses (<see cref="GameCopies"/>: the delta build before the full build), which is the one that Sims 4 Studio read.
/// Skipped when the game or the sample file is absent.
/// </summary>
[Trait("Category", "RealData")]
public class ClipAnimationRealDataTests
{
    private const uint ClipType = 0x6B20C4F3;
    private const ulong AdultRigInstance = 0xD057FCC534C1BCBB;

    public static TheoryData<ulong, ulong> Pairs => new()
    {
        { 0x2200D68D84C323C0, 0x6CE1BB6113D60924 },   // dance
        { 0x09FD43436D5E0B95, 0x6CE1BB6113D60927 },   // walk
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task GameClipAndStudioCopy_DecodeToTheSameValues(ulong gameInstance, ulong studioInstance)
    {
        var gamePath = RealDataCorpus.GamePath("Data/Client/ClientFullBuild0.package");
        var studioPath = S4sSamples.Path("tmp3.package");
        Assert.SkipUnless(File.Exists(gamePath), "ClientFullBuild0.package not found");
        Assert.SkipUnless(studioPath is not null, "tmp3.package not found");

        await using var studio = await DbpfPackage.OpenAsync(studioPath!);

        var rig = await LoadGameRigAsync();
        var gameClip = await LoadGameClipAsync(gameInstance);
        var studioClip = await LoadClip(studio, studioInstance);

        var a = ClipAnimation.FromClip(gameClip, rig);
        var b = ClipAnimation.FromClip(studioClip, rig);

        int compared = 0;
        int ticks = Math.Min(a.TickCount, b.TickCount);
        foreach (var ta in a.Tracks)
        {
            var tb = b.Tracks.FirstOrDefault(t => t.Bone == ta.Bone);
            if (tb is null)
                continue;
            string name = a.Bones[ta.Bone].Name;
            if (ta.Translation is not null && tb.Translation is not null)
            {
                compared++;
                for (int tick = 0; tick < ticks; tick++)
                {
                    var (x1, y1, z1) = a.TranslationAt(ta.Bone, tick);
                    var (x2, y2, z2) = b.TranslationAt(ta.Bone, tick);
                    x1.Should().BeApproximately(x2, 0.002f, $"{name} translation X at tick {tick}");
                    y1.Should().BeApproximately(y2, 0.002f, $"{name} translation Y at tick {tick}");
                    z1.Should().BeApproximately(z2, 0.002f, $"{name} translation Z at tick {tick}");
                }
            }

            if (ta.Rotation is not null && tb.Rotation is not null)
            {
                compared++;
                for (int tick = 0; tick < ticks; tick++)
                {
                    var (x1, y1, z1, w1) = a.RotationAt(ta.Bone, tick);
                    var (x2, y2, z2, w2) = b.RotationAt(ta.Bone, tick);
                    float sign = x1 * x2 + y1 * y2 + z1 * z2 + w1 * w2 < 0 ? -1f : 1f;
                    x1.Should().BeApproximately(sign * x2, 0.002f, $"{name} rotation X at tick {tick}");
                    y1.Should().BeApproximately(sign * y2, 0.002f, $"{name} rotation Y at tick {tick}");
                    z1.Should().BeApproximately(sign * z2, 0.002f, $"{name} rotation Z at tick {tick}");
                    w1.Should().BeApproximately(sign * w2, 0.002f, $"{name} rotation W at tick {tick}");
                }
            }
        }

        compared.Should().BeGreaterThanOrEqualTo(120);
    }

    public static TheoryData<ulong> GameClips => new()
    {
        0x2200D68D84C323C0,   // dance
        0x09FD43436D5E0B95,   // walk
    };

    /// <summary>
    /// Encoding a game clip's own values back into it keeps every value within 1e-3, keeps the same bone channels and leaves
    /// the IK channels alone. A wrong encoder, a wrong channel choice or a wrong replacement fails here.
    /// </summary>
    [Theory]
    [MemberData(nameof(GameClips))]
    public async Task GameClip_AppliedToItself_KeepsItsValues(ulong instance)
    {
        var gamePath = RealDataCorpus.GamePath("Data/Client/ClientFullBuild0.package");
        Assert.SkipUnless(File.Exists(gamePath), "ClientFullBuild0.package not found");

        var rig = await LoadGameRigAsync();
        var original = await LoadGameClipAsync(instance);
        var target = await LoadGameClipAsync(instance);

        var before = ClipAnimation.FromClip(original, rig);
        // A key at each tick for each bone, as an import from Blender gives.
        var tracks = new List<ClipBoneTrack>();
        for (int bone = 0; bone < before.Bones.Count; bone++)
        {
            var t = new ClipKey[before.TickCount];
            var r = new ClipKey[before.TickCount];
            var s = new ClipKey[before.TickCount];
            for (int tick = 0; tick < before.TickCount; tick++)
            {
                var (tx, ty, tz) = before.TranslationAt(bone, tick);
                var (rx, ry, rz, rw) = before.RotationAt(bone, tick);
                var (sx, sy, sz) = before.ScaleAt(bone, tick);
                t[tick] = new ClipKey((ushort)tick, tx, ty, tz, 0);
                r[tick] = new ClipKey((ushort)tick, rx, ry, rz, rw);
                s[tick] = new ClipKey((ushort)tick, sx, sy, sz, 0);
            }
            tracks.Add(new ClipBoneTrack(bone, t, r, s));
        }
        var imported = new ClipAnimation
        {
            TickCount = before.TickCount,
            TickLength = before.TickLength,
            Bones = before.Bones,
            Tracks = tracks,
        };

        var result = imported.ApplyTo(target, new ClipApplyOptions { KeepIk = true });
        var reparsed = new ClipResource(target.Key, target.Data);
        reparsed.CodecData.HasStructuredData.Should().BeTrue();
        var after = ClipAnimation.FromClip(reparsed, rig);

        var boneHashes = before.Bones.Select(b => b.Hash).ToHashSet();
        bool IsBoneChannel(ClipChannel c) => boneHashes.Contains(c.Target)
            && c.SubTarget is ClipSubTargetType.Translation or ClipSubTargetType.Orientation or ClipSubTargetType.Scale;
        reparsed.CodecData.Channels.Where(IsBoneChannel).Select(c => (c.Target, c.SubTarget)).Should().BeEquivalentTo(
            original.CodecData.Channels.Where(IsBoneChannel).Select(c => (c.Target, c.SubTarget)));
        result.BoneChannelsWritten.Should().Be(original.CodecData.Channels.Count(IsBoneChannel));
        result.IkChannelsRemoved.Should().Be(0);
        var ikBefore = original.CodecData.Channels.Where(c => c.SubTarget >= ClipSubTargetType.IKTargetWeightWorld).Select(Snapshot).ToArray();
        ikBefore.Should().NotBeEmpty();
        result.IkChannelsKept.Should().Be(ikBefore.Length);
        reparsed.CodecData.Channels.Where(c => c.SubTarget >= ClipSubTargetType.IKTargetWeightWorld).Select(Snapshot)
            .Should().Equal(ikBefore);
        reparsed.CodecData.NumTicks.Should().Be(original.CodecData.NumTicks);
        reparsed.Duration.Should().BeApproximately(original.Duration, 1e-6f);

        for (int bone = 0; bone < before.Bones.Count; bone++)
        {
            string name = before.Bones[bone].Name;
            for (int tick = 0; tick < before.TickCount; tick++)
            {
                Same(name, "translation", tick, Vector(before.TranslationAt(bone, tick)), Vector(after.TranslationAt(bone, tick)));
                Same(name, "rotation", tick, Quaternion(before.RotationAt(bone, tick)), Quaternion(after.RotationAt(bone, tick)));
                Same(name, "scale", tick, Vector(before.ScaleAt(bone, tick)), Vector(after.ScaleAt(bone, tick)));
            }
        }
    }

    private static float[] Vector((float X, float Y, float Z) v) => [v.X, v.Y, v.Z];

    private static float[] Quaternion((float X, float Y, float Z, float W) q) => [q.X, q.Y, q.Z, q.W];

    private static void Same(string bone, string what, int tick, float[] expected, float[] actual)
    {
        for (int i = 0; i < expected.Length; i++)
        {
            if (Math.Abs(expected[i] - actual[i]) > 1e-3f)
                Assert.Fail($"{bone} {what} component {i} at tick {tick}: expected {expected[i]}, got {actual[i]}");
        }
    }

    private static string Snapshot(ClipChannel c) =>
        $"{c.Target:X8} {c.SubTarget} {c.ChannelType} {c.Offset} {c.Scale} " +
        string.Join(";", c.Frames.Select(f => $"{f.StartTick},{f.Flags},{string.Join(",", f.Indices)}"));

    private static async Task<RigResource> LoadGameRigAsync()
    {
        var key = new ResourceKey(RigResource.TypeId, 0, AdultRigInstance);
        var data = await GameCopies.ReadAsync(RealDataCorpus.GameDir, key);
        data.Should().NotBeNull();
        return new RigResource(key, data!);
    }

    private static async Task<ClipResource> LoadGameClipAsync(ulong instance)
    {
        var key = new ResourceKey(ClipType, 0, instance);
        var data = await GameCopies.ReadAsync(RealDataCorpus.GameDir, key);
        data.Should().NotBeNull($"clip {instance:X16} is in the game");
        return new ClipResource(key, data!);
    }

    private static async Task<ClipResource> LoadClip(DbpfPackage package, ulong instance)
    {
        var entry = package.FindAll(e => e.Key.ResourceType == ClipType && e.Key.Instance == instance).SingleOrDefault();
        entry.Should().NotBeNull($"clip {instance:X16} is in the package");
        return new ClipResource(entry!.Key, (await package.GetResourceDataAsync(entry)).ToArray());
    }
}
