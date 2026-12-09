// Source: no legacy counterpart (s4pe has no Blender support). These tests are proofs A and B of the design
// (docs/superpowers/specs/2026-12-09-blender-clip-exchange-design.md, "Build order and tests"): the conversion of the
// Blender script gives the game rig and the decoded game clip from files that Sims 4 Studio made.

using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;
using static TS4Tools.Blender.Tests.BlendComparison;

namespace TS4Tools.Blender.Tests;

/// <summary>
/// <see cref="BlenderClipExchange.ReadAsync"/> on the Sims 4 Studio samples. Each test needs Blender
/// (<c>TS4TOOLS_BLENDER</c>), the sample and the game package (<c>TS4TOOLS_GAME_DIR</c>), and skips without them.
/// </summary>
[Trait("Category", "RealData")]
public class BlendReadTests
{
    public static TheoryData<string, ulong> RigSamples => new()
    {
        { DanceSample, AdultRig },
        { "child_rig.blend", ChildRig },
    };

    public static TheoryData<string, ulong> ClipSamples => new()
    {
        { DanceSample, DanceClip },
        { WalkSample, WalkClip },
    };

    [Theory]
    [MemberData(nameof(RigSamples))]
    public async Task Read_StudioRig_RestBonesEqualTheGameRig(string sample, ulong rigInstance)
    {
        var (blend, gamePath) = RequireSample(sample);
        var rig = ClipAnimation.FromRig(await LoadRig(gamePath, rigInstance));

        var content = await ReadAsync(blend);

        var byName = BoneIndex(content.Animation);
        foreach (var bone in rig.Bones)
            AssertRestBone(rig, bone, content.Animation, byName, 1e-4f);
    }

    [Theory]
    [MemberData(nameof(ClipSamples))]
    public async Task Read_StudioExport_PosesEqualTheDecodedGameClip(string sample, ulong clipInstance)
    {
        var (blend, gamePath) = RequireSample(sample);
        var expected = await LoadGameClip(gamePath, clipInstance);

        var content = await ReadAsync(blend);

        AssertPosesEqual(expected, content.Animation, 1e-3f, EyelidBones, withScale: false);
    }

    [Fact]
    public async Task Read_StudioExport_ReportsCurveKeyCounts()
    {
        var (blend, _) = RequireSample(DanceSample);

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
        var (blend, _) = RequireSample(DanceSample);

        var content = await ReadAsync(blend);

        var bones = content.Animation.Bones;
        bones.Should().HaveCount(330);
        var copies = bones.Where(b => b.Name.EndsWith(".001", StringComparison.Ordinal)).ToList();
        copies.Should().HaveCount(165);
        copies.Should().OnlyContain(b => b.Parent == -1);
    }

    [Fact]
    public async Task Read_ActionWithNoSlotAssigned_UsesTheSlotOfTheAction()
    {
        // Since Blender 4.4 an object can use an action with no slot assigned, and then the action does not move it:
        // without the fix the read gave the rest pose in silence.
        var (sample, gamePath) = RequireSample(DanceSample);
        var expected = await LoadGameClip(gamePath, DanceClip);
        var folder = Directory.CreateTempSubdirectory("ts4tools-blend-test-");
        try
        {
            var blend = Path.Combine(folder.FullName, "no_slot.blend");
            await TestBlendMaker.MakeAsync(BlenderTestEnv.BlenderPath!, sample, blend, "unassign-slot");

            var content = await ReadAsync(blend);

            content.Warnings.Should().ContainSingle().Which.Should()
                .Be("the armature 'rig' has no slot of the action 'a_motive_bladder_idle_dance_x' assigned; the slot 'OBa_motive_bladder_idle_dance_x' is used");
            AssertPosesEqual(expected, content.Animation, 1e-3f, EyelidBones, withScale: false);
            content.CurveKeyCounts.Should().HaveCount(97);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
