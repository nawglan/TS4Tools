// Source: no legacy counterpart (s4pe has no Blender support). These tests are the export test of the design
// (docs/superpowers/specs/2026-12-09-blender-clip-exchange-design.md, "Build order and tests", step 2): a file that
// TS4Tools builds has the rest matrices and the poses of the Sims 4 Studio export of the same clip.

using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;
using static TS4Tools.Blender.Tests.BlendComparison;

namespace TS4Tools.Blender.Tests;

/// <summary>
/// <see cref="BlenderClipExchange.BuildAsync"/>. Each test needs Blender (<c>TS4TOOLS_BLENDER</c>) and the game
/// package (<c>TS4TOOLS_GAME_DIR</c>), and skips without them. The files are written to a temporary folder.
/// </summary>
[Trait("Category", "RealData")]
public sealed class BlendBuildTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ts4tools-blend-build-test-");

    public static TheoryData<ulong> Clips => new() { DanceClip, WalkClip };

    public void Dispose() => _folder.Delete(recursive: true);

    [Theory]
    [MemberData(nameof(Clips))]
    public async Task Build_ThenRead_GivesTheSamePoses(ulong clipInstance)
    {
        var gamePath = RequireBlenderAndGame();
        var animation = await LoadGameClip(gamePath, clipInstance);

        var content = await BuildAndReadAsync(animation);

        var byName = BoneIndex(content.Animation);
        foreach (var bone in animation.Bones)
            AssertRestBone(animation, bone, content.Animation, byName, 1e-4f);
        AssertPosesEqual(animation, content.Animation, 1e-4f, [], withScale: true);
    }

    [Fact]
    public async Task Build_HasTheStudioLayout()
    {
        var gamePath = RequireBlenderAndGame();
        var animation = await LoadGameClip(gamePath, DanceClip);

        var content = await BuildAndReadAsync(animation);

        content.Armature.Should().Be("rig");
        content.Action.Should().Be("a_motive_bladder_idle_dance_x");
        content.Animation.TickCount.Should().Be(166);
        // The dance clip has keys at its last tick, so the build adds no key (see
        // Build_ChannelsThatEndEarly_GetOneKeyAtTheLastTick).
        var expected = animation.Tracks.ToDictionary(t => animation.Bones[t.Bone].Name,
            t => (t.Translation?.Count ?? 0, t.Rotation?.Count ?? 0, t.Scale?.Count ?? 0), StringComparer.Ordinal);
        content.CurveKeyCounts.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task Build_EqualsTheStudioExport()
    {
        var (studioBlend, gamePath) = RequireSample(DanceSample);
        var animation = await LoadGameClip(gamePath, DanceClip);

        var built = await BuildAndReadAsync(animation);
        var studio = await ReadAsync(studioBlend);

        var copies = studio.Animation.Bones.Select(b => b.Name).Where(n => n.EndsWith(".001", StringComparison.Ordinal));
        string[] skip = [.. copies];
        var byName = BoneIndex(built.Animation);
        foreach (var bone in studio.Animation.Bones.Where(b => !skip.Contains(b.Name)))
            AssertRestBone(studio.Animation, bone, built.Animation, byName, 1e-3f);
        AssertPosesEqual(studio.Animation, built.Animation, 1e-3f, skip, withScale: false);
    }

    [Fact]
    public async Task Build_TickThatIsNot30PerSecond_IsRefusedBeforeBlenderStarts()
    {
        // Blender plays one frame for each tick at 30 frames per second. The library has the rule, not only the
        // command: the runner names no Blender, so a start of Blender fails the test with another exception.
        var runner = new BlenderRunner(new BlenderInstall("/no/such/blender", new Version(5, 3, 1)));
        var animation = new ClipAnimation
        {
            ClipName = "a_test_tick",
            TickCount = 4,
            TickLength = 0.05f,
            Bones = [new ClipRestBone("b__ROOT__", -1, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1)],
        };
        var blend = Path.Combine(_folder.FullName, "tick.blend");

        var act = () => BlenderClipExchange.BuildAsync(runner, animation, blend, BlenderRunner.DefaultTimeout,
            CancellationToken.None);

        (await act.Should().ThrowAsync<ArgumentException>()).WithMessage("*0.05*1/30 second*");
        _folder.GetFiles().Should().BeEmpty();
        BlenderClipExchange.HasExchangeTicks(1f / 30f).Should().BeTrue();
        BlenderClipExchange.HasExchangeTicks(float.NaN).Should().BeFalse();
    }

    [Fact]
    public async Task Build_ChannelsThatStartLate_GetOneKeyAtTheFirstTick()
    {
        // The first key is tick 0 on the way back. A clip whose channels all start after tick 0 gets one key at frame
        // 0 (ts4tools_blender.py keys_give_the_length), so it comes back with its length and with its movement in place.
        Assert.SkipWhen(BlenderTestEnv.BlenderPath is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        var animation = new ClipAnimation
        {
            ClipName = "a_test_late_keys",
            TickCount = 10,
            Bones =
            [
                new ClipRestBone("b__ROOT__", -1, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1),
                new ClipRestBone("b__Child__", 0, 0, 0.5f, 0, 0, 0, 0, 1, 1, 1, 1),
            ],
            Tracks = [new ClipBoneTrack(1, [new ClipKey(2, 0.1f, 0.5f, 0, 0), new ClipKey(9, 0.2f, 0.5f, 0, 0)], null, null)],
        };

        var content = await BuildAndReadAsync(animation);

        content.Animation.TickCount.Should().Be(10, "without the key at frame 0 the clip has 8 ticks");
        content.CurveKeyCounts["b__Child__"].Should().Be((3, 0, 0));
        var child = BoneIndex(content.Animation)["b__Child__"];
        content.Animation.TranslationAt(child, 0).X.Should().BeApproximately(0.1f, 1e-5f, "the first key holds before it");
        content.Animation.TranslationAt(child, 2).X.Should().BeApproximately(0.1f, 1e-5f);
        content.Animation.TranslationAt(child, 8).X.Should().BeApproximately(0.1f, 1e-5f);
        content.Animation.TranslationAt(child, 9).X.Should().BeApproximately(0.2f, 1e-5f);
    }

    [Fact]
    public async Task Build_ChannelsThatEndEarly_GetOneKeyAtTheLastTick()
    {
        // The keys give the length of the clip, so a clip whose keys all end before its last tick gets one key more
        // (planned difference from the clip's own frames, in ts4tools_blender.py keys_give_the_length).
        Assert.SkipWhen(BlenderTestEnv.BlenderPath is null, $"{BlenderLocator.EnvironmentVariable} is not set");
        var animation = new ClipAnimation
        {
            ClipName = "a_test_short_keys",
            TickCount = 10,
            Bones =
            [
                new ClipRestBone("b__ROOT__", -1, 0, 1, 0, 0, 0, 0, 1, 1, 1, 1),
                new ClipRestBone("b__Child__", 0, 0, 0.5f, 0, 0, 0, 0, 1, 1, 1, 1),
            ],
            Tracks = [new ClipBoneTrack(1, [new ClipKey(0, 0.1f, 0.5f, 0, 0), new ClipKey(3, 0.2f, 0.5f, 0, 0)], null, null)],
        };

        var content = await BuildAndReadAsync(animation);

        content.Animation.TickCount.Should().Be(10);
        content.CurveKeyCounts["b__Child__"].Should().Be((3, 0, 0));
        content.Animation.TranslationAt(1, 9).X.Should().BeApproximately(0.2f, 1e-5f);
    }

    [Fact]
    public async Task Build_RigAlone_HasNoAction()
    {
        var gamePath = RequireBlenderAndGame();
        var rig = ClipAnimation.FromRig(await LoadRig(gamePath, ChildRig));

        var content = await BuildAndReadAsync(rig);

        content.Armature.Should().Be("rig");
        content.Action.Should().BeNull();
        content.Animation.TickCount.Should().Be(0);
        content.Animation.Tracks.Should().BeEmpty();
        content.CurveKeyCounts.Should().BeEmpty();
        var byName = BoneIndex(content.Animation);
        content.Animation.Bones.Should().HaveCount(rig.Bones.Count);
        foreach (var bone in rig.Bones)
            AssertRestBone(rig, bone, content.Animation, byName, 1e-4f);
    }

    private async Task<BlendContent> BuildAndReadAsync(ClipAnimation animation)
    {
        var blend = Path.Combine(_folder.FullName, "built é.blend");
        // BuildAsync replaces an existing file.
        await File.WriteAllTextAsync(blend, "not a blend file");
        var runner = await BlenderTestEnv.RunnerAsync();

        await BlenderClipExchange.BuildAsync(runner, animation, blend, BlenderRunner.DefaultTimeout, CancellationToken.None);

        _folder.GetFiles().Select(f => f.Name).Should().Equal(["built é.blend"], "Blender leaves no backup file");
        return await ReadAsync(blend);
    }
}
