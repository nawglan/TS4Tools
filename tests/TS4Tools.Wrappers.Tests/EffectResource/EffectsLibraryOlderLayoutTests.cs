using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.EffectResource;

/// <summary>
/// Tests for the older Swarm layout (<see cref="SwarmLayout.Older"/>) that only the 0xEA5118B0 copy in
/// Data/Client/ClientFullBuild0.package uses.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt line 256 names 0xEA5118B0 (_SWB).
/// - The layout comes from a survey of that one file (EA5118B0:0051185B:6F6664543F71A573, 5,812,112 bytes): particle
///   version 7 (4,696 items), metaparticle 1 (1,098), decal 2 (24), sequence 1 (58), sound 2 (686), shake 1 (1),
///   ribbon 2 (94), no sprite section, visual effect version 3 (3,704). Every byte is read, the parsed values
///   re-serialize byte for byte, all 14,056 block references are in range and all 3,704 ids are FNV-1 64 of their
///   names. The older field order follows Gibbed.Sims4's Swarm reader.
/// - <see cref="OlderLibraryHex"/> is built from real items of that file, unchanged: particle 44, metaparticle 611,
///   decal 0, sequence 16, sound 0, shake 0 and ribbon 26 (the smallest item of each family), and visual effect 383
///   ("build_shake", one block that references the shake), with its id and name. Only the section counts (1) and
///   the table indexes (0) are new. The expected values were read with an independent reader written from the
///   same survey.
/// </summary>
public class EffectsLibraryOlderLayoutTests
{
    private static readonly ResourceKey Key = new(EffectsLibraryResource.TypeId, 0x0051185B, 0x6F6664543F71A573);

    // 1,777 bytes built from real items of the ClientFullBuild0 copy (see the class remarks).
    private const string OlderLibraryHex =
        "00020001000700000001000000000000803f0000803f00000000000080bf000080bf000080bf000080bf00000000000000000000803f0000" +
        "0000000000000000803f0000000000000000000000000000000000000000000000000000000000000000bf800000000000013f8000003f80" +
        "0000000000000000000000013f80000000000000000000013f8000000000000000000000000000000000000100000000000000013f800000" +
        "00000000000000010000803f0000803f0000803f0000000000000000000000006e70ca7ef664b878008000000000000100000000000000ff" +
        "ffffffffffffff00000101010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000ff00ff0000000000000000000000003f80000000000000000000000000000000000000ce6e6b2800" +
        "00000000401cc600401c46ffffffffffffffffffffffffffffffffffffffffffffffff0000a0400000a04000000000000000003e80000000" +
        "000000000000000000000002000000000000000000000000000000003f800000000000000000000000000000000000000000000000000001" +
        "00000000000000000000803f0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000200010000000100000000000000010000f0410000f04100000000000080bf000080bf000000400000a04000000000000080bf00000000" +
        "000000000000803f000000000000404100004041000080bf000080bf0000a0400000803f0000803f00007041bf800000000000013f800000" +
        "40a0000000000000000000013f80000000000000000000010000000000000001000000000000000100000000000000000000000000000000" +
        "000000000000000000000000000000010000803f0000803f0000803f000000000000000000000000000000013f8000000000000062697264" +
        "5f666c7900000300000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000ff00ff0000000000000000000000003f80000000000000000000000000000000000000ce6e6b280000000000" +
        "401cc600401c46ffffffffffffffffffffffffffffffffffffffffffffffff0000a0400000a04000000000000000003e8000000000000000" +
        "00000000000000020000a0400000a04000000000000000003e80000000000000000000000000000002000000000000000000000000000000" +
        "000000000000000000000000000000000000000000000000003f8000000000000000000000000000000003000200000001000000027eb972" +
        "54b9dfaaab0000000000003de147ae0000000100000000000000013f800000000000013f800000000000015c8f023f1f852b3f1f852b3f00" +
        "0000013f8000000000000000000000000000003f8000000000000000000000ffffffffffffffff010004000100000001000000023333333f" +
        "3333333f00000080bf000080bf7334305f6261725f68796769656e655f7265616c0000000000000500020000000100000002d0027948d7b9" +
        "00903e80000000000000000000000000060001000000013f0ccccd3f0ccccd000000033e0000003d23d70a000000000000000141f0000040" +
        "4000000000000000000700010000000000080001000000000009000100000000000b000100000000000c000100000000000d000100000000" +
        "000e0002000000010000208800000040000000400000000100000000000000013ca3d70a000000000000000000000000000000016666663f" +
        "0000803f0000803f000000013f400000000000010000803f0000803f0000803f000000013f800000000000010000803f0000803f0000803f" +
        "000000013f80000000000001000000000000000100000000000000403de666663bd20652de2f1539008400000000010000000000000000ff" +
        "ffffffffffffff00000040c479c0003f99999a3f8000000000000000000000000000000000000000000000ffffffffffffffffffffffffff" +
        "ffffff00000000ffff00000000000000000001000000000000ffff0003000000010000400000000000000000000000000000000000000000" +
        "00000000000840a0000041c800004248000042a0000042f00000432a0000437a000043fa0000000000000000000000000000000000000000" +
        "0001060000000000003f8000000000803f0000000000000000000000000000803f0000000000000000000000000000803f00000000000000" +
        "00000000000106000000003f8000003f8000003f8000003f8000003f8000003f8000000000000000000000000000003f8000000000000001" +
        "ff0000000000000000cb7935107a98aa58ffffffff000000006275696c645f7368616b6500ffffffff";

    // Offsets inside OlderLibraryHex.
    private const int MetaparticleVersionOffset = 506;
    private const int AuxiliaryStartOffset = 1519;
    private const int VisualEffectVersionOffset = 1539;

    private static byte[] Data() => Convert.FromHexString(OlderLibraryHex);

    private static EffectsLibraryResource Parse() => new(Key, Data());

    [Fact]
    public void OlderLibrary_ParsesSectionsAndTables()
    {
        var r = Parse();

        r.Layout.Should().Be(SwarmLayout.Older);
        r.Version.Should().Be(2);
        r.VisualEffectVersion.Should().Be(SwarmContainerResource.OlderVisualEffectVersion);
        r.Sections.Where(s => !s.IsAuxiliary).Select(s => ((int)s.Type, (int)s.Version, s.Count)).Should().Equal(
            (1, 7, 1), (2, 1, 1), (3, 2, 1), (4, 1, 1), (5, 2, 1), (6, 1, 1), (7, 1, 0), (8, 1, 0), (9, 1, 0),
            (11, 1, 0), (12, 1, 0), (13, 1, 0), (14, 2, 1));
        r.Sprites.Should().BeEmpty();
        r.Particles.Version.Should().Be(7);
        r.Metaparticles.Version.Should().Be(1);
        r.Sounds.Version.Should().Be(2);
        r.Ribbons.Version.Should().Be(2);
        r.VisualEffects.Version.Should().Be(3);

        r.Effects.Should().Equal(new SwarmEffectName(0, 0xCB7935107A98AA58, "build_shake"));
        SwarmContainerResource.ComputeEffectIid("build_shake").Should().Be(0xCB7935107A98AA58);
    }

    [Fact]
    public void OlderLibrary_RoundTripIsByteIdentical()
    {
        var data = Data();
        new EffectsLibraryResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void ParticleVersion7_HasNoTs4Fields()
    {
        var p = Parse().Particles.Should().ContainSingle().Subject;

        p.Flags.Should().Be(0);
        p.ParticleLifetime.Should().Be(new SwarmVector2(1, 1));
        p.EmitDelay.Should().Be(new SwarmVector2(-1, -1));
        p.EmitDirection.Should().Be(new SwarmBoundingBox(new(0, 0, 1), new(0, 0, 1)));
        p.EmitTorusWidth.Should().Be(-1);
        p.RateCurve.Should().Equal(1f);
        p.RateCurveTime.Should().Be(1);
        p.RateCurveCycles.Should().Be(0);
        p.RateSpeedScale.Should().Be(0);
        p.SizeCurve.Should().Equal(1f);
        p.DrawInfo.ResourceId.Should().Be(0x6E70CA7EF664B878);
        p.DrawInfo.DrawMode.Should().Be(0x80);
        p.DrawInfo.DrawFlags.Should().Be(1);
        p.ForceMapId.Should().Be(ulong.MaxValue);
        p.Unknown29.Should().BeEmpty();
        p.Unknown30.Should().Be(0);
        p.Unknown31.Should().BeNull();

        // Fields that version 27 added are null.
        p.Unknown1.Should().BeNull();
        p.Unknown3.Should().BeNull();
        p.Unknown4.Should().BeNull();
        p.Unknown12.Should().BeNull();
        p.Unknown13.Should().BeNull();
        p.Unknown17.Should().BeNull();
        p.Unknown18.Should().BeNull();
        p.Unknown32.Should().BeNull();
        p.Unknown40.Should().BeNull();
    }

    [Fact]
    public void MetaparticleVersion1_HasNoTs4Fields()
    {
        var m = Parse().Metaparticles.Should().ContainSingle().Subject;
        m.Flags.Should().Be(1);
        m.ParticleLifetime.Should().Be(new SwarmVector2(30, 30));
        m.ComponentName.Should().Be("bird_fly");
        m.ComponentType.Should().BeEmpty();
        m.ForceMapId.Should().Be(ulong.MaxValue);
        m.Unknown1.Should().BeNull();
        m.Unknown2.Should().BeNull();
        m.Unknown3.Should().BeNull();
    }

    [Fact]
    public void SharedVersions_ReadAsInTheCurrentLayout()
    {
        var r = Parse();
        r.Decals.Should().ContainSingle().Which.TextureId.Should().Be(0x7EB97254B9DFAAAB);
        var sequence = r.Sequences.Should().ContainSingle().Subject;
        sequence.Elements.Select(e => e.EffectName).Should().Equal("", "s40_bar_hygiene_real");
        sequence.Flags.Should().Be(0);
        var shake = r.Shakes.Should().ContainSingle().Subject;
        shake.Lifetime.Should().Be(0.55f);
        shake.StrengthCurve.Should().Equal(0.125f, 0.04f, 0f);
        shake.FrequencyCurve.Should().Equal(30f);
    }

    [Fact]
    public void SoundVersion2_EndsAfterUnknown1()
    {
        var s = Parse().Sounds.Should().ContainSingle().Subject;
        s.Flags.Should().Be(2);
        s.SoundId.Should().Be(0xD0027948D7B90090);
        s.LocationUpdateDelta.Should().Be(0.25f);
        s.Unknown1.Should().Be(0);
        s.Unknown2.Should().BeNull();
        s.Unknown3.Should().BeNull();
        s.Unknown4.Should().BeNull();
        s.Unknown5.Should().BeNull();
        s.Unknown8.Should().BeNull();
    }

    [Fact]
    public void RibbonVersion2_HasNoFinalFloat()
    {
        var b = Parse().Ribbons.Should().ContainSingle().Subject;
        b.Flags.Should().Be(0x2088);
        b.RibbonLifetime.Should().Be(new SwarmVector2(2, 2));
        b.OffsetCurve.Should().Equal(0f);
        b.WidthCurve.Should().Equal(0.02f);
        b.Unknown1.Should().BeNull();
    }

    [Fact]
    public void VisualEffectVersion3_HasTheSixScalesAndNoTs4Fields()
    {
        var r = Parse();
        var ve = r.VisualEffects.Should().ContainSingle().Subject;
        ve.Flags.Should().Be(0x4000);
        ve.LodDistances.Should().Equal(5f, 25f, 50f, 80f, 120f, 170f, 250f, 500f);
        ve.Unknown1.Should().BeNull();

        var block = ve.Blocks.Should().ContainSingle().Subject;
        block.ComponentType.Should().Be(SwarmComponentType.Shake);
        block.ComponentIndex.Should().Be(0);
        block.LocalTransform.Scale.Should().Be(1);
        block.LodBegin.Should().Be(1);
        block.LodEnd.Should().Be(6);
        block.LodScales.Should().BeEmpty();
        new[] { block.EmitScaleBegin, block.EmitScaleEnd, block.SizeScaleBegin, block.SizeScaleEnd, block.AlphaScaleBegin, block.AlphaScaleEnd }
            .Should().Equal(1f, 1f, 1f, 1f, 1f, 1f);
        block.AppFlags.Should().Be(0);
        block.TimeScale.Should().Be(1);
        block.Unknown1.Should().Be(1);
        block.Unknown2.Should().Be(0xFF);
        block.Unknown3.Should().BeEmpty();
        block.Unknown4.Should().BeNull();
        block.Unknown19.Should().BeNull();
        block.Unknown20.Should().BeNull();
        r.GetComponent(block).Should().BeOfType<SwarmShakeEffect>();
    }

    [Fact]
    public void CurrentLayout_HasNoOlderScales()
    {
        var current = new EffectsLibraryResource(Key, ReadOnlyMemory<byte>.Empty);
        current.Layout.Should().Be(SwarmLayout.Current);
        SwarmContainerResource.OlderSectionVersions.Should().NotContainKey(SwarmComponentType.Sprite);
        SwarmContainerResource.OlderSectionVersions[SwarmComponentType.Particle].Should().Be(7);
    }

    [Fact]
    public void OlderLayout_InASplitFile_IsRefused()
    {
        byte[] data = [0x02, .. Data()];
        var act = () => new EffectsResource(new ResourceKey(EffectsResource.TypeId, 0x0051185B, 1), data);
        act.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*Particle section version 7*");
    }

    [Fact]
    public void MixedLayouts_AreRefused()
    {
        // A current-version metaparticle section after an older particle section.
        var meta = Data();
        meta[MetaparticleVersionOffset + 1] = 4;
        var mixedSection = () => new EffectsLibraryResource(Key, meta);
        mixedSection.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*Metaparticle section version 4*");

        // Current visual effects after older sections.
        var ve = Data();
        ve[VisualEffectVersionOffset + 1] = 16;
        var mixedEffects = () => new EffectsLibraryResource(Key, ve);
        mixedEffects.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*visual effect version 16*");

        // The older layout has no sprite section.
        var data = Data();
        byte[] sprite = [.. data.AsSpan(0, AuxiliaryStartOffset), 0x00, 0x0F, 0x00, 0x05, 0, 0, 0, 0, .. data.AsSpan(AuxiliaryStartOffset)];
        var withSprite = () => new EffectsLibraryResource(Key, sprite);
        withSprite.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*Sprite section version 5*");
    }
}
