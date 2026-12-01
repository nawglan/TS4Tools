using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="CasPresetResource"/> (0xEAA32ADD).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt line 257 lists the type only as UNKN .bnry.
/// - Layout verified against all 7,115 game resources (versions 7 and 12, 2,720 distinct contents); see the remarks of
///   <see cref="CasPresetResource"/>. The bytes below are synthetic and follow that layout. Their values come from game
///   data, for example EAA32ADD:00000000:00000000000063B4 (a full-face preset with the four floats) and
///   EAA32ADD:00000000:0000000000027B28 (EP04, a version 12 preset with a CAS part reference).
/// - The names are those of the Sims4Studio exports (CASPreset) of EAA32ADD:00000000:0000000000001FFC, 1FFD, 63B4 and
///   27B28; the real bytes of 1FFC, 63B4 and 27B28 are checked against their exports below.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class CasPresetResourceTests
{
    private static readonly ResourceKey Key = new(CasPresetResource.TypeId, 0, 0x63B4);

    private const uint EmptyFnv = 0x811C9DC5;

    /// <summary>Builds a preset. Version 7 writes the per-entry regions and 16-bit tag values.</summary>
    private static byte[] Preset(
        uint version,
        int sculpts = 1,
        int modifiers = 2,
        bool floats = false,
        bool partReference = false,
        int tags = 2)
    {
        bool v12 = version == 12;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x3078u);                       // ageGenderFlags: teen to elder, male and female
        if (v12)
        {
            w.Write(0x2000u);                   // bodyFrameGender
            w.Write(1u);                        // species
        }
        w.Write(12u);                           // region (full face)
        if (v12)
            w.Write(2u);                        // bodySubType
        w.Write(0x1Fu);                         // archetype
        w.Write(30f);                           // displayIndex
        w.Write(EmptyFnv);
        w.Write(EmptyFnv);
        w.Write(sculpts);
        for (int i = 0; i < sculpts; i++)
        {
            w.Write(0xEC4311CEAB0EC5BDUL + (ulong)i);
            if (!v12)
                w.Write((uint)i);
        }
        w.Write(modifiers);
        for (int i = 0; i < modifiers; i++)
        {
            w.Write(0x90815B86380C265DUL + (ulong)i);
            w.Write(0.25f * (i + 1));
            if (!v12)
                w.Write(14u + (uint)i);
        }
        w.Write((byte)(floats ? 1 : 0));
        if (floats)
        {
            w.Write(0.41f);
            w.Write(0f);
            w.Write(0f);
            w.Write(0.26f);
        }
        if (v12)
        {
            w.Write((byte)(partReference ? 1 : 0));
            if (partReference)
            {
                w.Write(0x26475UL);
                w.Write(59u);
            }
        }
        w.Write(1f);                            // chanceForRandom
        w.Write(tags);
        for (int i = 0; i < tags; i++)
        {
            w.Write((ushort)0x6D);
            if (v12)
                w.Write(0xBBDu + (uint)i);
            else
                w.Write((ushort)(0xBBD + i));
        }
        return ms.ToArray();
    }

    [Fact]
    public void Parse_Version7_ReadsEveryField()
    {
        var preset = new CasPresetResource(Key, Preset(7, sculpts: 2, floats: true));

        preset.IsEmpty.Should().BeFalse();
        preset.Version.Should().Be(7u);
        preset.AgeGenderFlags.Should().Be(AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult |
                                          AgeGenderFlags.Elder | AgeGenderFlags.Male | AgeGenderFlags.Female);
        preset.BodyFrameGender.Should().BeNull();
        preset.Species.Should().BeNull();
        preset.Region.Should().Be(SimRegion.FullFace);
        preset.BodySubType.Should().BeNull();
        preset.Archetype.Should().Be(0x1Fu);
        preset.DisplayIndex.Should().Be(30f);
        preset.PresetNameKey.Should().Be(EmptyFnv);
        preset.PresetDescKey.Should().Be(EmptyFnv);
        preset.Sculpts.Should().Equal(
            new CasPresetSculpt(0xEC4311CEAB0EC5BD, 0),
            new CasPresetSculpt(0xEC4311CEAB0EC5BE, SimRegion.Nose));
        preset.Modifiers.Should().Equal(
            new CasPresetModifier(0x90815B86380C265D, 0.25f, SimRegion.Chest),
            new CasPresetModifier(0x90815B86380C265E, 0.5f, SimRegion.UpperChest));
        preset.IsPhysiqueSet.Should().BeTrue();
        preset.HeavyValue.Should().Be(0.41f);
        preset.FitValue.Should().Be(0f);
        preset.LeanValue.Should().Be(0f);
        preset.BonyValue.Should().Be(0.26f);
        preset.IsPartSet.Should().BeNull();
        preset.CasPartInstance.Should().BeNull();
        preset.PartBodyType.Should().BeNull();
        preset.ChanceForRandom.Should().Be(1f);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0xBBD), new CaspFlag(0x6D, 0xBBE));
    }

    [Fact]
    public void Parse_Version12_ReadsEveryField()
    {
        var preset = new CasPresetResource(Key, Preset(12, partReference: true));

        preset.Version.Should().Be(12u);
        preset.BodyFrameGender.Should().Be(AgeGenderFlags.Female);
        preset.Species.Should().Be(Species.Human);
        preset.Region.Should().Be(SimRegion.FullFace);
        preset.BodySubType.Should().Be(2u);
        preset.Archetype.Should().Be(0x1Fu);
        preset.DisplayIndex.Should().Be(30f);
        preset.Sculpts.Should().Equal(new CasPresetSculpt(0xEC4311CEAB0EC5BD, null));
        preset.Modifiers.Should().Equal(
            new CasPresetModifier(0x90815B86380C265D, 0.25f, null),
            new CasPresetModifier(0x90815B86380C265E, 0.5f, null));
        preset.IsPhysiqueSet.Should().BeFalse();
        preset.HeavyValue.Should().BeNull();
        preset.BonyValue.Should().BeNull();
        preset.IsPartSet.Should().BeTrue();
        preset.CasPartInstance.Should().Be(0x26475ul);
        preset.PartBodyType.Should().Be(BodyType.FurBody);
        preset.ChanceForRandom.Should().Be(1f);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0xBBD), new CaspFlag(0x6D, 0xBBE));
    }

    [Fact]
    public void Parse_Version12_BothOptionalBlocks()
    {
        var preset = new CasPresetResource(Key, Preset(12, floats: true, partReference: true));

        preset.IsPhysiqueSet.Should().BeTrue();
        new[] { preset.HeavyValue, preset.FitValue, preset.LeanValue, preset.BonyValue }
            .Should().Equal(0.41f, 0f, 0f, 0.26f);
        preset.IsPartSet.Should().BeTrue();
        preset.CasPartInstance.Should().Be(0x26475ul);
        preset.PartBodyType.Should().Be(BodyType.FurBody);
    }

    /// <summary>EAA32ADD:00000000:0000000000001FFC from Data/Client/ClientDeltaBuild0.package (version 12, 252 bytes).</summary>
    private static byte[] Export1FFC() => Convert.FromHexString(
        "0C00000078300000002000000100000000000000000000000100000000002041C59D1C81C59D1C8101000000BDC50EABCE1143EC0A000000" +
        "5D260C38865B8190EC51383E60CFD1120E4ED2EBB81E853EE4C67716C2CC12193D0A573E2EF6615ACA1FA311B81E853E2634CBD02EB262DE" +
        "8FC2F53D675D76312EC88DC785EBD13E49A4DD20975E93490000803ED04A51356D379EEC5C8F423EA492037795B1D3E4CDCCCC3DC8E37DB6" +
        "8521D10B0000803E00000000803F0B00000045004900000045004C00000045003801000045004A0000004500B40B00004500590000006D00" +
        "E90C00006D001E0500006D00A00800006D008D0600006D00E7080000");

    [Fact]
    public void Parse_ExportedPreset_MatchesSims4StudioExport()
    {
        // Sims4Studio: Region "EYES", Archetype "CAUCASIAN", DisplayIndex 10, PresetNameKey and PresetDescKey
        // 0x811C9DC5, BodyFrameGender 0x2000, BodySubType 0, one sculpt, 10 modifiers, IsPhisyiqueSet 0, ChanceForRandom
        // 1, 11 tags, IsPartSet 0, CASPartInstance 0, PartBodyType "None", AgeGenderFlags 0x3078, Species "Human".
        var data = Export1FFC();
        data.Should().HaveCount(252);

        var preset = new CasPresetResource(new ResourceKey(CasPresetResource.TypeId, 0, 0x1FFC), data);

        preset.Version.Should().Be(12u);
        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x3078);
        preset.BodyFrameGender.Should().Be(AgeGenderFlags.Female);
        preset.Species.Should().Be(Species.Human);              // "Human"
        preset.Region.Should().Be(0u);               // "EYES"
        preset.BodySubType.Should().Be(0u);
        preset.Archetype.Should().Be(1u);            // "CAUCASIAN" (the 1FFD export, "ASIAN", has 4)
        preset.DisplayIndex.Should().Be(10f);
        preset.PresetNameKey.Should().Be(EmptyFnv);
        preset.PresetDescKey.Should().Be(EmptyFnv);
        preset.Sculpts.Should().Equal(new CasPresetSculpt(0xEC4311CEAB0EC5BD, null));
        preset.Modifiers.Should().HaveCount(10);
        preset.Modifiers[0].Should().Be(new CasPresetModifier(0x90815B86380C265D, 0.180000007f, null));
        preset.Modifiers[5].Should().Be(new CasPresetModifier(0xC78DC82E31765D67, 0.409999996f, null));
        preset.Modifiers[9].Should().Be(new CasPresetModifier(0x0BD12185B67DE3C8, 0.25f, null));
        preset.IsPhysiqueSet.Should().BeFalse();
        preset.HeavyValue.Should().BeNull();
        preset.IsPartSet.Should().BeFalse();
        preset.CasPartInstance.Should().BeNull();
        preset.PartBodyType.Should().BeNull();
        preset.ChanceForRandom.Should().Be(1f);
        preset.Tags.Should().HaveCount(11);
        preset.Tags[0].Should().Be(new CaspFlag(0x45, 0x49));
        preset.Tags[^1].Should().Be(new CaspFlag(0x6D, 0x8E7));
        preset.Data.ToArray().Should().Equal(data);
    }

    /// <summary>EAA32ADD:00000000:00000000000063B4 from Data/Client/ClientDeltaBuild0.package (body preset, physique set).</summary>
    private static byte[] Export63B4() => Convert.FromHexString(
        "0C0000007820000000200000010000001C000000000000000000000000000000C59D1C81C59D1C81000000000C0000006A4F677D840D018D" +
        "A4703D3FA0BB58C54A6C265A0AD7A33D950306DFF00C6FEA3333733FE189AB7F80AFD2B10AD7233E17CAC02B86A658250000803FA6046D0C" +
        "95267C2B0000803F78F140F2AF2E1840CDCC4C3F693F428923387BE3B81E853E16C279FE854A92A5713D0A3F024CFDE1302B096ECDCC4C3F" +
        "68FE7A016032C47C0000803FBE38409451E42F680AD7233E0185EBD13E0000000000000000B81E853E000000803F060000006D00BD0B0000" +
        "6D00E90C00006D001E0500006D00A00800006D008D0600006D00E7080000");

    /// <summary>EAA32ADD:00000000:0000000000027B28 from Delta/EP04/ClientDeltaBuild0.package (fur preset, part set).</summary>
    private static byte[] Export27B28() => Convert.FromHexString(
        "0C00000078300000003000000200000020000000000000000000000000000000C59D1C81C59D1C810100000051D69D115B2BDFC900000000" +
        "000175640200000000003B0000000000803F020000007500DF0600006D001E050000");

    [Fact]
    public void Parse_PhysiquePreset_MatchesSims4StudioExport()
    {
        // Sims4Studio 63B4: Region "BODY", Archetype "NONE", DisplayIndex 0, Species "Human", no sculpts, 12 modifiers,
        // IsPhisyiqueSet 1, HeavyValue 0.41, FitValue 0, LeanValue 0, BonyValue 0.26, IsPartSet 0, 6 tags.
        var preset = new CasPresetResource(Key, Export63B4());

        preset.Region.Should().Be(SimRegion.Body);
        preset.Archetype.Should().Be(0u);
        preset.DisplayIndex.Should().Be(0f);
        preset.Species.Should().Be(Species.Human);
        preset.Sculpts.Should().BeEmpty();
        preset.Modifiers.Should().HaveCount(12);
        preset.Modifiers[0].Should().Be(new CasPresetModifier(0x8D010D847D674F6A, 0.74000001f, null));
        preset.IsPhysiqueSet.Should().BeTrue();
        preset.HeavyValue.Should().Be(0.409999996f);
        preset.FitValue.Should().Be(0f);
        preset.LeanValue.Should().Be(0f);
        preset.BonyValue.Should().Be(0.25999999f);
        preset.IsPartSet.Should().BeFalse();
        preset.ChanceForRandom.Should().Be(1f);
        preset.Tags.Should().HaveCount(6);
    }

    [Fact]
    public void Parse_FurPreset_MatchesSims4StudioExport()
    {
        // Sims4Studio 27B28: Region "FUR", Species "LargeDog", BodyFrameGender 0x3000, one sculpt, no modifiers,
        // IsPhisyiqueSet 0, IsPartSet 1, CASPartInstance 0x26475, PartBodyType "FurBody", AgeGenderFlags 0x3078.
        var preset = new CasPresetResource(Key, Export27B28());

        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x3078);
        preset.BodyFrameGender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female);
        preset.Species.Should().Be(Species.Dog);
        preset.Region.Should().Be(SimRegion.Fur);
        preset.BodySubType.Should().Be(0u);
        preset.Archetype.Should().Be(0u);
        preset.Sculpts.Should().Equal(new CasPresetSculpt(0xC9DF2B5B119DD651, null));
        preset.Modifiers.Should().BeEmpty();
        preset.IsPhysiqueSet.Should().BeFalse();
        preset.IsPartSet.Should().BeTrue();
        preset.CasPartInstance.Should().Be(0x26475ul);
        preset.PartBodyType.Should().Be(BodyType.FurBody);
        preset.ChanceForRandom.Should().Be(1f);
        preset.Tags.Should().Equal(new CaspFlag(0x75, 0x6DF), new CaspFlag(0x6D, 0x51E));
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(12u)]
    public void Parse_EmptyLists_AreAccepted(uint version)
    {
        var preset = new CasPresetResource(Key, Preset(version, sculpts: 0, modifiers: 0, tags: 0));

        preset.Sculpts.Should().BeEmpty();
        preset.Modifiers.Should().BeEmpty();
        preset.Tags.Should().BeEmpty();
    }

    [Theory]
    [InlineData(7u, false, false)]
    [InlineData(7u, true, false)]
    [InlineData(12u, false, false)]
    [InlineData(12u, true, true)]
    public void RoundTrip_IsByteIdentical(uint version, bool floats, bool partReference)
    {
        var data = Preset(version, floats: floats, partReference: partReference);

        new CasPresetResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var preset = new CasPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        preset.IsEmpty.Should().BeTrue();
        preset.Version.Should().Be(0u);
        preset.Sculpts.Should().BeEmpty();
        preset.Modifiers.Should().BeEmpty();
        preset.Tags.Should().BeEmpty();
        preset.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(8u)]
    [InlineData(11u)]
    [InlineData(13u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Preset(12);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(7u, false)]
    [InlineData(7u, true)]
    [InlineData(12u, false)]
    [InlineData(12u, true)]
    public void Parse_EveryTruncation_IsRefused(uint version, bool optionalBlocks)
    {
        var data = Preset(version, floats: optionalBlocks, partReference: optionalBlocks);

        for (int length = 1; length < data.Length; length++)
        {
            var act = () => new CasPresetResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"a length of {length} of {data.Length} is truncated");
        }
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(12u)]
    public void Parse_TrailingBytes_IsRefused(uint version)
    {
        byte[] data = [.. Preset(version), 0];

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(7u, 2)]
    [InlineData(12u, 2)]
    [InlineData(12u, 0xFF)]
    public void Parse_PhysiqueFlagNotZeroOrOne_IsRefused(uint version, byte flag)
    {
        var data = Preset(version, sculpts: 0, modifiers: 0, tags: 0);
        // Without lists: flags start after the header and the two empty counts.
        int offset = (version == 12 ? 40 : 28) + 8;
        data[offset].Should().Be(0);
        data[offset] = flag;

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*flag*");
    }

    [Fact]
    public void Parse_PartFlagNotZeroOrOne_IsRefused()
    {
        var data = Preset(12, sculpts: 0, modifiers: 0, tags: 0);
        data[49].Should().Be(0);
        data[49] = 2;

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*CAS part flag*");
    }

    [Theory]
    [InlineData(7u, 28, 1000u)]                 // sculpt count
    [InlineData(12u, 40, 0x20000001u)]          // sculpt count * 8 overflows 32 bits
    [InlineData(12u, 40, 0xFFFFFFFFu)]
    [InlineData(7u, 44, 1000u)]                 // modifier count (after one 12-byte sculpt)
    [InlineData(12u, 52, 0xFFFFFFFFu)]          // modifier count (after one 8-byte sculpt)
    public void Parse_CountLargerThanData_IsRefused(uint version, int offset, uint count)
    {
        var data = Preset(version);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(12u)]
    public void Parse_TagCountLargerThanData_IsRefused(uint version)
    {
        var data = Preset(version);
        int tagSize = version == 12 ? 6 : 4;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(data.Length - 2 * tagSize - 4), 3);

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CasPresetResource.TypeId.Should().Be(0xEAA32ADD);
        registry.GetWrapperType(CasPresetResource.TypeId).Should().Be<CasPresetResourceFactory>();

        var data = Preset(12);
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<CasPresetResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new CasPresetResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<CasPresetResource>().Which.IsEmpty.Should().BeTrue();
    }
}
