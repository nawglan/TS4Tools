// Source: no legacy counterpart (test helper; s4pe has no Blender support). The comparison code that the tests of
// BlenderClipExchange.ReadAsync and BlenderClipExchange.BuildAsync share.

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Tests.RealData;
using Xunit;

namespace TS4Tools.Blender.Tests;

/// <summary>The fixed data of the Blender tests and the comparison of bone values.</summary>
internal static class BlendComparison
{
    public const string GamePackage = "Data/Client/ClientFullBuild0.package";
    public const uint ClipType = 0x6B20C4F3;
    public const ulong AdultRig = 0xD057FCC534C1BCBB;
    public const ulong ChildRig = 0x2183C4B327C38FC9;
    public const ulong DanceClip = 0x2200D68D84C323C0;
    public const ulong WalkClip = 0x09FD43436D5E0B95;
    public const string DanceSample = "a_motive_bladder_idle_dance.blend";
    public const string WalkSample = "a_loco_walk_avoidance_male_x.blend";

    /// <summary>Skips the test without Blender; returns the path of the game package, or skips without it.</summary>
    public static string RequireBlenderAndGame()
    {
        Assert.SkipWhen(BlenderTestEnv.BlenderPath is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        var gamePath = BlenderTestEnv.GamePackage(GamePackage);
        Assert.SkipWhen(gamePath is null, $"{GamePackage} is not found (TS4TOOLS_GAME_DIR)");
        return gamePath!;
    }

    /// <summary>Skips the test without Blender, the sample or the game package.</summary>
    public static (string Blend, string GamePath) RequireSample(string sample)
    {
        var gamePath = RequireBlenderAndGame();
        var blend = BlenderTestEnv.Sample(sample);
        Assert.SkipWhen(blend is null, $"the sample {sample} is not found");
        return (blend!, gamePath);
    }

    public static async Task<BlendContent> ReadAsync(string blend)
    {
        var runner = await BlenderTestEnv.RunnerAsync();
        return await BlenderClipExchange.ReadAsync(runner, blend, null, null, BlenderRunner.DefaultTimeout,
            CancellationToken.None);
    }

    /// <summary>The copy of the rig that the game uses (<see cref="GameCopies"/>); <paramref name="gamePath"/> is the
    /// path of <see cref="GamePackage"/>.</summary>
    public static async Task<RigResource> LoadRig(string gamePath, ulong instance)
    {
        var key = new ResourceKey(RigResource.TypeId, 0, instance);
        var data = await GameCopies.ReadAsync(GameDirOf(gamePath), key);
        data.Should().NotBeNull($"rig {instance:X16} is in the game");
        return new RigResource(key, data!);
    }

    public static async Task<RigResource> LoadRig(DbpfPackage game, ulong instance)
    {
        var entry = game.Find(new ResourceKey(RigResource.TypeId, 0, instance));
        entry.Should().NotBeNull($"rig {instance:X16} is in the game package");
        return new RigResource(entry!.Key, (await game.GetResourceDataAsync(entry)).ToArray());
    }

    /// <summary>The decoded game clip on the adult rig: the copies that the game uses (<see cref="GameCopies"/>), which
    /// are the ones that Sims 4 Studio exports. <paramref name="gamePath"/> is the path of <see cref="GamePackage"/>.</summary>
    public static async Task<ClipAnimation> LoadGameClip(string gamePath, ulong clipInstance)
    {
        var rig = await LoadRig(gamePath, AdultRig);
        var key = new ResourceKey(ClipType, 0, clipInstance);
        var data = await GameCopies.ReadAsync(GameDirOf(gamePath), key);
        data.Should().NotBeNull($"clip {clipInstance:X16} is in the game");
        return ClipAnimation.FromClip(new ClipResource(key, data!), rig);
    }

    /// <summary>The game folder of the path of <see cref="GamePackage"/> (Data/Client/ClientFullBuild0.package).</summary>
    public static string GameDirOf(string gamePath) =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(gamePath)!, "..", ".."));

    /// <summary>True when the bone or a bone above it has a scale component of zero at the tick.</summary>
    public static bool UnderZeroScale(ClipAnimation animation, int bone, int tick)
    {
        for (int b = bone; b >= 0; b = animation.Bones[b].Parent)
        {
            var (x, y, z) = animation.ScaleAt(b, tick);
            if (Math.Abs(x) < 1e-6f || Math.Abs(y) < 1e-6f || Math.Abs(z) < 1e-6f)
                return true;
        }
        return false;
    }

    /// <summary>The index of each bone by name.</summary>
    public static Dictionary<string, int> BoneIndex(ClipAnimation animation) =>
        animation.Bones.Select((b, i) => (b.Name, i)).ToDictionary(p => p.Name, p => p.i, StringComparer.Ordinal);

    public static void AssertClose(string bone, string what, float tolerance, float[] expected, float[] actual)
    {
        for (int i = 0; i < expected.Length; i++)
            actual[i].Should().BeApproximately(expected[i], tolerance, $"{bone} {what} component {i}");
    }

    public static void AssertRotationClose(string bone, string what, float tolerance,
        (float X, float Y, float Z, float W) expected, (float X, float Y, float Z, float W) actual)
    {
        // q and -q are the same rotation.
        float sign = expected.X * actual.X + expected.Y * actual.Y + expected.Z * actual.Z + expected.W * actual.W < 0
            ? -1f : 1f;
        AssertClose(bone, what, tolerance, [expected.X, expected.Y, expected.Z, expected.W],
            [sign * actual.X, sign * actual.Y, sign * actual.Z, sign * actual.W]);
    }

    /// <summary>Asserts that the rest bone of <paramref name="actual"/> with the name of <paramref name="bone"/> has its
    /// parent, translation and rotation.</summary>
    public static void AssertRestBone(ClipAnimation expected, ClipRestBone bone, ClipAnimation actual,
        Dictionary<string, int> actualIndex, float tolerance)
    {
        actualIndex.Should().ContainKey(bone.Name);
        var other = actual.Bones[actualIndex[bone.Name]];
        string parent = bone.Parent < 0 ? "" : expected.Bones[bone.Parent].Name;
        string otherParent = other.Parent < 0 ? "" : actual.Bones[other.Parent].Name;
        otherParent.Should().Be(parent, $"{bone.Name} has the same parent");
        AssertClose(bone.Name, "rest translation", tolerance, [bone.Tx, bone.Ty, bone.Tz], [other.Tx, other.Ty, other.Tz]);
        AssertRotationClose(bone.Name, "rest rotation", tolerance,
            (bone.Rx, bone.Ry, bone.Rz, bone.Rw), (other.Rx, other.Ry, other.Rz, other.Rw));
    }

    /// <summary>
    /// Compares the translation, rotation and scale of each bone of two animations on the same rig at each tick, for
    /// example the decoded game clip and the decoded result of an import. Skips the bones in <paramref name="skip"/>
    /// and, at a tick, a bone below a zero scale in <paramref name="expected"/> (as <see cref="AssertPosesEqual"/>).
    /// Without <paramref name="withScale"/> the scale is not compared (a Sims 4 Studio file has no scale curves).
    /// Returns the number of bone-ticks compared, and asserts that it is more than 90 % of all.
    /// </summary>
    public static int AssertClipValuesEqual(ClipAnimation expected, ClipAnimation actual, float tolerance,
        IReadOnlyCollection<string> skip, bool withScale = true)
    {
        actual.TickCount.Should().Be(expected.TickCount);
        actual.Bones.Select(b => b.Name).Should().Equal(expected.Bones.Select(b => b.Name), "both use the same rig");
        int compared = 0;
        int considered = 0;
        for (int bone = 0; bone < expected.Bones.Count; bone++)
        {
            string name = expected.Bones[bone].Name;
            if (skip.Contains(name))
                continue;
            considered++;
            for (int tick = 0; tick < expected.TickCount; tick++)
            {
                if (UnderZeroScale(expected, bone, tick))
                    continue;
                var (tx, ty, tz) = expected.TranslationAt(bone, tick);
                var (ax, ay, az) = actual.TranslationAt(bone, tick);
                AssertClose(name, $"translation at tick {tick}", tolerance, [tx, ty, tz], [ax, ay, az]);
                AssertRotationClose(name, $"rotation at tick {tick}", tolerance, expected.RotationAt(bone, tick),
                    actual.RotationAt(bone, tick));
                if (withScale)
                {
                    var (sx, sy, sz) = expected.ScaleAt(bone, tick);
                    var (bx, by, bz) = actual.ScaleAt(bone, tick);
                    AssertClose(name, $"scale at tick {tick}", tolerance, [sx, sy, sz], [bx, by, bz]);
                }
                compared++;
            }
        }

        compared.Should().BeGreaterThan(considered * expected.TickCount * 9 / 10);
        return compared;
    }

    /// <summary>
    /// Compares the pose of each bone of <paramref name="expected"/> at each tick with the per-tick keys that
    /// <see cref="BlenderClipExchange.ReadAsync"/> gives for the bone of the same name in <paramref name="file"/>.
    /// Skips the bones in <paramref name="skip"/> and, at a tick, a bone below a zero scale in <paramref name="expected"/>
    /// (a singular matrix: ruling of the plan's controller). Returns the number of bone-ticks compared, and asserts that
    /// it is more than 90 % of all.
    /// </summary>
    public static int AssertPosesEqual(ClipAnimation expected, ClipAnimation file, float tolerance,
        IReadOnlyCollection<string> skip, bool withScale)
    {
        file.TickCount.Should().Be(expected.TickCount);
        var byName = BoneIndex(file);
        var tracks = file.Tracks.ToDictionary(t => t.Bone);
        int compared = 0;
        int considered = 0;
        for (int bone = 0; bone < expected.Bones.Count; bone++)
        {
            string name = expected.Bones[bone].Name;
            if (skip.Contains(name))
                continue;
            considered++;
            byName.Should().ContainKey(name);
            var track = tracks[byName[name]];
            track.Translation.Should().HaveCount(file.TickCount, $"{name} has one translation key for each tick");
            track.Rotation.Should().HaveCount(file.TickCount, $"{name} has one rotation key for each tick");
            track.Scale.Should().HaveCount(file.TickCount, $"{name} has one scale key for each tick");
            for (int tick = 0; tick < expected.TickCount; tick++)
            {
                if (UnderZeroScale(expected, bone, tick))
                    continue;
                var t = track.Translation![tick];
                var r = track.Rotation![tick];
                var s = track.Scale![tick];
                t.Tick.Should().Be((ushort)tick);
                r.Tick.Should().Be((ushort)tick);
                var (tx, ty, tz) = expected.TranslationAt(bone, tick);
                AssertClose(name, $"translation at tick {tick}", tolerance, [tx, ty, tz], [t.X, t.Y, t.Z]);
                AssertRotationClose(name, $"rotation at tick {tick}", tolerance, expected.RotationAt(bone, tick),
                    (r.X, r.Y, r.Z, r.W));
                if (withScale)
                {
                    var (sx, sy, sz) = expected.ScaleAt(bone, tick);
                    AssertClose(name, $"scale at tick {tick}", tolerance, [sx, sy, sz], [s.X, s.Y, s.Z]);
                }
                compared++;
            }
        }

        compared.Should().BeGreaterThan(considered * expected.TickCount * 9 / 10);
        return compared;
    }
}
