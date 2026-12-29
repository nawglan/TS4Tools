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
/// - TS4 MorphMaker reads and writes the type: legacy_references/TS4MorphMaker/src/CPRE.cs lines 66-123 (reader),
///   148-205 (writer), 125-146 (the defaults of a new preset) and 207-223 (the instance replacements).
/// - Layout of versions 7 and 12 verified against all 7,115 game resources (2,720 distinct contents). See the remarks of
///   <see cref="CasPresetResource"/>. The bytes of <see cref="Preset"/> are synthetic and follow the version checks of
///   the TS4 MorphMaker writer. Their values come from game data, for example EAA32ADD:00000000:00000000000063B4 (a
///   full-face preset with the four floats) and EAA32ADD:00000000:0000000000027B28 (EP04, a version 12 preset with a
///   CAS part reference). No resource of versions 8 to 11 exists, so those fixtures come from the version checks of
///   TS4 MorphMaker alone.
/// - The names are those of the Sims4Studio exports (CASPreset) of EAA32ADD:00000000:0000000000001FFC, 1FFD, 63B4 and
///   27B28; the real bytes of 1FFC, 63B4 and 27B28 are checked against their exports below.
/// - The writer builds the data from the properties, and the round trips below are byte-identical.
/// </summary>
public class CasPresetResourceTests
{
    private static readonly ResourceKey Key = new(CasPresetResource.TypeId, 0, 0x63B4);

    private const uint EmptyFnv = 0x811C9DC5;

    private const Archetypes AllArchetypes = Archetypes.Caucasian | Archetypes.African | Archetypes.Asian |
                                             Archetypes.MiddleEastern | Archetypes.NativeAmerican;

    /// <summary>
    /// Builds a preset in the write order of TS4 MorphMaker (CPRE.cs lines 148-205): bodyFrameGender from version 11,
    /// species from 8, subRegion from 9, a region for each sculpt and modifier before 9 (lines 255-258, 292-295),
    /// 32-bit tag values from 10 (lines 329-336) and the CAS part block in 12.
    /// </summary>
    private static byte[] Preset(
        uint version,
        int sculpts = 1,
        int modifiers = 2,
        bool floats = false,
        bool partReference = false,
        int tags = 2,
        float[]? physique = null,
        uint[]? tagValues = null)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x3078u);                       // ageGenderFlags: teen to elder, male and female
        if (version >= 11)
            w.Write(0x2000u);                   // bodyFrameGender
        if (version >= 8)
            w.Write(1u);                        // species
        w.Write(12u);                           // region (full face)
        if (version >= 9)
            w.Write(2u);                        // subRegion
        w.Write(0x1Fu);                         // archetype
        w.Write(30f);                           // displayIndex
        w.Write(EmptyFnv);
        w.Write(EmptyFnv);
        w.Write(sculpts);
        for (int i = 0; i < sculpts; i++)
        {
            w.Write(0xEC4311CEAB0EC5BDUL + (ulong)i);
            if (version < 9)
                w.Write((uint)i);
        }
        w.Write(modifiers);
        for (int i = 0; i < modifiers; i++)
        {
            w.Write(0x90815B86380C265DUL + (ulong)i);
            w.Write(0.25f * (i + 1));
            if (version < 9)
                w.Write(14u + (uint)i);
        }
        physique ??= floats ? [0.41f, 0f, 0f, 0.26f] : null;
        w.Write((byte)(physique != null ? 1 : 0));
        foreach (float value in physique ?? [])
            w.Write(value);
        if (version >= 12)
        {
            w.Write((byte)(partReference ? 1 : 0));
            if (partReference)
            {
                w.Write(0x26475UL);
                w.Write(59u);
            }
        }
        w.Write(1f);                            // chanceForRandom
        tagValues ??= [.. Enumerable.Range(0, tags).Select(i => 0xBBDu + (uint)i)];
        w.Write(tagValues.Length);
        foreach (uint value in tagValues)
        {
            w.Write((ushort)0x6D);
            if (version >= 10)
                w.Write(value);
            else
                w.Write((ushort)value);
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
        preset.SubRegion.Should().BeNull();
        preset.Archetype.Should().Be(AllArchetypes);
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
        preset.SubRegion.Should().Be(SimSubRegion.EarsDown);
        preset.Archetype.Should().Be(AllArchetypes);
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
        preset.SubRegion.Should().Be(SimSubRegion.None);
        preset.Archetype.Should().Be(Archetypes.Caucasian);           // "CAUCASIAN" (the 1FFD export, "ASIAN", has 4)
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
        preset.Archetype.Should().Be(Archetypes.None);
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
        preset.SubRegion.Should().Be(SimSubRegion.None);
        preset.Archetype.Should().Be(Archetypes.None);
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

    // Versions 6 and 13 lie just outside the versions with a known layout. The scan counts the exception type as
    // unsupported-version (ScanEngine catches UnsupportedResourceVersionException).
    [Theory]
    [InlineData(0u)]
    [InlineData(6u)]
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

    #region Versions 8 to 11

    // No game or mod resource of versions 8 to 11 exists. The fixtures follow the version checks of the TS4 MorphMaker
    // reader and writer (CPRE.cs lines 70-121 and 152-203), so the expected values are those that Preset writes.
    [Theory]
    [InlineData(8u)]
    [InlineData(9u)]
    [InlineData(10u)]
    [InlineData(11u)]
    public void Parse_Version8To11_ReadsEveryFieldAndRoundTrips(uint version)
    {
        var data = Preset(version, sculpts: 2, modifiers: 2, floats: true, tags: 2);

        var preset = new CasPresetResource(Key, data);

        preset.Version.Should().Be(version);
        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x3078);
        preset.BodyFrameGender.Should().Be(version >= 11 ? AgeGenderFlags.Female : null);
        preset.Species.Should().Be(Species.Human);
        preset.Region.Should().Be(SimRegion.FullFace);
        preset.SubRegion.Should().Be(version >= 9 ? SimSubRegion.EarsDown : null);
        preset.Archetype.Should().Be(AllArchetypes);
        preset.DisplayIndex.Should().Be(30f);
        preset.PresetNameKey.Should().Be(EmptyFnv);
        preset.PresetDescKey.Should().Be(EmptyFnv);
        if (version < 9)
        {
            preset.Sculpts.Should().Equal(
                new CasPresetSculpt(0xEC4311CEAB0EC5BD, SimRegion.Eyes),
                new CasPresetSculpt(0xEC4311CEAB0EC5BE, SimRegion.Nose));
            preset.Modifiers.Should().Equal(
                new CasPresetModifier(0x90815B86380C265D, 0.25f, SimRegion.Chest),
                new CasPresetModifier(0x90815B86380C265E, 0.5f, SimRegion.UpperChest));
        }
        else
        {
            preset.Sculpts.Should().Equal(
                new CasPresetSculpt(0xEC4311CEAB0EC5BD, null),
                new CasPresetSculpt(0xEC4311CEAB0EC5BE, null));
            preset.Modifiers.Should().Equal(
                new CasPresetModifier(0x90815B86380C265D, 0.25f, null),
                new CasPresetModifier(0x90815B86380C265E, 0.5f, null));
        }
        preset.IsPhysiqueSet.Should().BeTrue();
        new[] { preset.HeavyValue, preset.FitValue, preset.LeanValue, preset.BonyValue }
            .Should().Equal(0.41f, 0f, 0f, 0.26f);
        preset.IsPartSet.Should().BeNull();
        preset.CasPartInstance.Should().BeNull();
        preset.PartBodyType.Should().BeNull();
        preset.ChanceForRandom.Should().Be(1f);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0xBBD), new CaspFlag(0x6D, 0xBBE));
        preset.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(8u, 24, 12)]    // version, header size, sculpt size: version 8 adds species, keeps the entry regions
    [InlineData(9u, 28, 8)]     // version 9 adds subRegion and drops the entry regions
    [InlineData(10u, 28, 8)]
    [InlineData(11u, 32, 8)]    // version 11 adds bodyFrameGender
    public void Parse_Version8To11_FieldSizesFollowTheVersionChecks(uint version, int headerSize, int sculptSize)
    {
        // headerSize counts the bytes before the two keys. After the keys come the sculpt count and one sculpt.
        var data = Preset(version, sculpts: 1, modifiers: 0, tags: 0);
        int keysEnd = headerSize + 8;

        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(keysEnd - 4)).Should().Be(EmptyFnv);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(keysEnd)).Should().Be(1u);
        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(keysEnd + 4)).Should().Be(0xEC4311CEAB0EC5BDUL);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(keysEnd + 4 + sculptSize)).Should().Be(0u, "the modifier count");
        new CasPresetResource(Key, data).Sculpts.Should().ContainSingle()
            .Which.Instance.Should().Be(0xEC4311CEAB0EC5BDUL);
    }

    [Theory]
    [InlineData(9u)]
    [InlineData(10u)]
    public void Parse_TagValueWidth_ChangesAtVersion10(uint version)
    {
        // CPRE.cs lines 309-316: 16-bit tag values before version 10, 32-bit from version 10.
        var data = Preset(version, sculpts: 0, modifiers: 0, tags: 1);
        int tagSize = version >= 10 ? 6 : 4;

        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(data.Length - tagSize - 4)).Should().Be(1u);
        new CasPresetResource(Key, data).Tags.Should().Equal(new CaspFlag(0x6D, 0xBBD));
    }

    #endregion

    #region Values from TS4 MorphMaker

    [Fact]
    public void Parse_PhysiqueValues_AreHeavyFitLeanBonyInOrder()
    {
        // CPRE.cs lines 102-105 read heavyValue, fitValue, leanValue, bonyValue in that order. Four distinct values
        // show the place of each.
        var data = Preset(12, physique: [0.1f, 0.2f, 0.3f, 0.4f]);

        var preset = new CasPresetResource(Key, data);

        preset.HeavyValue.Should().Be(0.1f);
        preset.FitValue.Should().Be(0.2f);
        preset.LeanValue.Should().Be(0.3f);
        preset.BonyValue.Should().Be(0.4f);
        preset.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version_SetOnEmptyResource_WritesTheDefaultPresetOfMorphMaker()
    {
        // The bytes that a new TS4 MorphMaker preset (CPRE.cs lines 125-146) gives through its writer (lines 148-205):
        // version 12, ageGender None, bodyFrameGender Male & Female (0), species Human (1), region EYES (0), subRegion
        // None, archetype None, displayIndex 0, both keys 0x811C9DC5, no sculpts, no modifiers, isPhysiqueSet false,
        // isPartSet false, chanceForRandom 0, no tags.
        var expected = Convert.FromHexString(
            "0C000000" + "00000000" + "00000000" + "01000000" + "00000000" + "00000000" + "00000000" + "00000000" +
            "C59D1C81" + "C59D1C81" + "00000000" + "00000000" + "00" + "00" + "00000000" + "00000000");
        var preset = new CasPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        preset.Version = 12;

        preset.IsEmpty.Should().BeFalse();
        preset.IsDirty.Should().BeTrue();
        preset.Data.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void ReplaceInstances_ChangesOnlyThoseInstances_AndTheResultParsesAgain()
    {
        // ReplaceSculptInstance and ReplaceSmodInstance of TS4 MorphMaker (CPRE.cs lines 207-223), on the game preset
        // 1FFC. Its sculpt instance is at offset 44 and the instance of its first modifier at offset 56.
        var data = Export1FFC();
        var preset = new CasPresetResource(new ResourceKey(CasPresetResource.TypeId, 0, 0x1FFC), data);

        preset.ReplaceSculptInstance(0xEC4311CEAB0EC5BD, 0x1111222233334444).Should().Be(1);
        preset.ReplaceModifierInstance(0x90815B86380C265D, 0x5555666677778888).Should().Be(1);

        var expected = (byte[])data.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(expected.AsSpan(44), 0x1111222233334444);
        BinaryPrimitives.WriteUInt64LittleEndian(expected.AsSpan(56), 0x5555666677778888);
        var written = preset.Data.ToArray();
        written.Should().Equal(expected);
        var reread = new CasPresetResource(preset.Key, written);
        reread.Sculpts.Should().Equal(new CasPresetSculpt(0x1111222233334444, null));
        reread.Modifiers[0].Should().Be(new CasPresetModifier(0x5555666677778888, 0.180000007f, null));
        reread.Modifiers.Skip(1).Should().Equal(new CasPresetResource(preset.Key, data).Modifiers.Skip(1));
    }

    [Fact]
    public void ReplaceInstances_OfInstanceZero_ChangesNothing()
    {
        // CPRE.cs lines 211 and 220 skip an entry with the instance 0.
        var preset = new CasPresetResource(Key, Preset(12));
        preset.AddSculpt(new CasPresetSculpt(0, null));

        preset.ReplaceSculptInstance(0, 5).Should().Be(0);
        preset.ReplaceModifierInstance(0, 5).Should().Be(0);

        preset.Sculpts[^1].Instance.Should().Be(0ul);
    }

    #endregion

    #region Tags that the catalog tag table does not know

    [Fact]
    public void Tags_UnknownToTheCatalogTagTable_ParseAndRoundTrip()
    {
        // 0x00FFFFF1 and 0x00FFFFF2 stand for tags of a later game patch or of a mod: the catalog tag table has no
        // name for them. A version 12 preset stores a tag value in 32 bits.
        global::TS4Tools.Wrappers.CatalogResource.CatalogTagRegistry.TryGetTagName(0x00FFFFF1, out _).Should().BeFalse();
        global::TS4Tools.Wrappers.CatalogResource.CatalogTagRegistry.TryGetTagName(0x00FFFFF2, out _).Should().BeFalse();
        var data = Preset(12, tagValues: [0x00FFFFF1, 0x00FFFFF2]);

        var preset = new CasPresetResource(Key, data);

        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0x00FFFFF1), new CaspFlag(0x6D, 0x00FFFFF2));
        preset.Tags[0].ToString().Should().Contain("16777201", "the value shows as a number");
        preset.Data.ToArray().Should().Equal(data);
    }

    #endregion

    #region Edits

    [Fact]
    public void Edit_EveryProperty_IsWrittenAndParsesAgain()
    {
        var preset = new CasPresetResource(Key, Preset(12));

        preset.AgeGenderFlags = AgeGenderFlags.Adult | AgeGenderFlags.Male;
        preset.BodyFrameGender = AgeGenderFlags.Male;
        preset.Species = Species.Cat;
        preset.Region = SimRegion.Tail;
        preset.SubRegion = SimSubRegion.TailStub;
        preset.Archetype = Archetypes.Asian | Archetypes.African;
        preset.DisplayIndex = 999f;
        preset.PresetNameKey = 0x12345678;
        preset.PresetDescKey = 0x9ABCDEF0;
        preset.IsPhysiqueSet = true;
        preset.HeavyValue = 0.1f;
        preset.FitValue = 0.2f;
        preset.LeanValue = 0.3f;
        preset.BonyValue = 0.4f;
        preset.IsPartSet = true;
        preset.CasPartInstance = 0x26475;
        preset.PartBodyType = BodyType.FurBody;
        preset.ChanceForRandom = 0.5f;
        preset.AddSculpt(new CasPresetSculpt(0xAA, null));
        preset.SetModifier(1, new CasPresetModifier(0xBB, 0.75f, null));
        preset.RemoveModifier(preset.Modifiers[0]).Should().BeTrue();
        preset.AddTag(new CaspFlag(0x45, 0x10000));
        preset.SetTag(0, new CaspFlag(0x6D, 0xCE9));
        preset.RemoveTag(new CaspFlag(0x6D, 0xBBE)).Should().BeTrue();

        var reread = new CasPresetResource(Key, preset.Data);

        reread.AgeGenderFlags.Should().Be(AgeGenderFlags.Adult | AgeGenderFlags.Male);
        reread.BodyFrameGender.Should().Be(AgeGenderFlags.Male);
        reread.Species.Should().Be(Species.Cat);
        reread.Region.Should().Be(SimRegion.Tail);
        reread.SubRegion.Should().Be(SimSubRegion.TailStub);
        reread.Archetype.Should().Be(Archetypes.Asian | Archetypes.African);
        reread.DisplayIndex.Should().Be(999f);
        reread.PresetNameKey.Should().Be(0x12345678u);
        reread.PresetDescKey.Should().Be(0x9ABCDEF0u);
        new[] { reread.HeavyValue, reread.FitValue, reread.LeanValue, reread.BonyValue }
            .Should().Equal(0.1f, 0.2f, 0.3f, 0.4f);
        reread.IsPartSet.Should().BeTrue();
        reread.CasPartInstance.Should().Be(0x26475ul);
        reread.PartBodyType.Should().Be(BodyType.FurBody);
        reread.ChanceForRandom.Should().Be(0.5f);
        reread.Sculpts.Should().Equal(new CasPresetSculpt(0xEC4311CEAB0EC5BD, null), new CasPresetSculpt(0xAA, null));
        reread.Modifiers.Should().Equal(new CasPresetModifier(0xBB, 0.75f, null));
        reread.Tags.Should().Equal(new CaspFlag(0x6D, 0xCE9), new CaspFlag(0x45, 0x10000));
        reread.Data.ToArray().Should().Equal(preset.Data.ToArray());
    }

    [Fact]
    public void Edit_FlagsOff_RemoveTheirBlocks()
    {
        var preset = new CasPresetResource(Key, Preset(12, floats: true, partReference: true));

        preset.IsPhysiqueSet = false;
        preset.IsPartSet = false;

        preset.HeavyValue.Should().BeNull();
        preset.CasPartInstance.Should().BeNull();
        preset.PartBodyType.Should().BeNull();
        preset.Data.ToArray().Should().Equal(Preset(12));
    }

    [Fact]
    public void Edit_RaisesChanged_AndASetOfTheSameValueDoesNot()
    {
        var preset = new CasPresetResource(Key, Preset(12));
        int changes = 0;
        void OnChanged(object? sender, EventArgs e) => changes++;
        preset.Changed += OnChanged;
        try
        {
            preset.Region = SimRegion.FullFace;
            preset.DisplayIndex = 30f;
            changes.Should().Be(0);
            preset.IsDirty.Should().BeFalse();

            preset.DisplayIndex = 31f;
            changes.Should().Be(1);
            preset.IsDirty.Should().BeTrue();
        }
        finally
        {
            preset.Changed -= OnChanged;
        }
    }

    [Fact]
    public void Version_Raise7To12_FillsTheNewFieldsAndDropsTheEntryRegions()
    {
        // Preset(7) gives the sculpts the regions 0 and 1 and the modifier the region 14, and the preset the region 12.
        // The way out that the refusal names: give each entry the preset's region (possible below version 9).
        var preset = new CasPresetResource(Key, Preset(7, sculpts: 2, modifiers: 1));
        for (int i = 0; i < preset.Sculpts.Count; i++)
            preset.SetSculpt(i, preset.Sculpts[i] with { Region = preset.Region });
        preset.SetModifier(0, preset.Modifiers[0] with { Region = preset.Region });

        preset.Version = 12;

        preset.BodyFrameGender.Should().Be((AgeGenderFlags)0);
        preset.Species.Should().Be(Species.Human);
        preset.SubRegion.Should().Be(SimSubRegion.None);
        preset.IsPartSet.Should().BeFalse();
        preset.Sculpts.Should().OnlyContain(s => s.Region == null);
        preset.Modifiers.Should().OnlyContain(m => m.Region == null);
        var reread = new CasPresetResource(Key, preset.Data);
        reread.Version.Should().Be(12u);
        reread.Sculpts.Select(s => s.Instance).Should().Equal(0xEC4311CEAB0EC5BDUL, 0xEC4311CEAB0EC5BEUL);
        reread.Tags.Should().Equal(preset.Tags);
    }

    [Fact]
    public void Version_Raise7To12_WithAnEntryRegionOtherThanThePresetRegion_IsRefused()
    {
        // Version 9 and later have no region for each entry (TS4 MorphMaker CPRE.cs lines 236-239), so the region 0 of sculpt 0
        // would be lost. The message names the entry, its region and the way out.
        var preset = new CasPresetResource(Key, Preset(7, sculpts: 1, modifiers: 0));
        byte[] before = preset.Data.ToArray();

        var act = () => preset.Version = 12;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*sculpt 0 has the region Eyes, not the preset's Region FullFace*Give the sculpt the region FullFace first (SetSculpt)*");
        preset.Version.Should().Be(7u);
        preset.Data.ToArray().Should().Equal(before);
    }

    [Fact]
    public void Version_Raise7To12_WithAModifierRegionOtherThanThePresetRegion_IsRefused()
    {
        // Preset(7) gives modifier 0 the region 14 and the preset the region 12.
        var preset = new CasPresetResource(Key, Preset(7, sculpts: 0, modifiers: 1));

        var act = () => preset.Version = 12;

        act.Should().Throw<InvalidOperationException>().WithMessage("*modifier 0 has the region*(SetModifier)*");
        preset.SetModifier(0, preset.Modifiers[0] with { Region = preset.Region });
        preset.Version = 12;
        preset.Modifiers[0].Region.Should().BeNull();
    }

    [Fact]
    public void Version_Lower12To7_WithNonDefaultFields_IsRefusedUntilEachIsAtItsDefault()
    {
        // Preset(12) holds BodyFrameGender 0x2000, SubRegion 2 and a CAS part. Version 7 holds none of them, and the
        // defaults are those that a raise gives (BodyFrameGender 0, Species Human, SubRegion None, IsPartSet false).
        var preset = new CasPresetResource(Key, Preset(12, sculpts: 0, modifiers: 0, partReference: true));
        preset.Species = Species.Dog;

        AssertRefused("*has no BodyFrameGender: set BodyFrameGender to None first (it is Female)*");
        preset.BodyFrameGender = 0;
        AssertRefused("*has no Species: set Species to Human first (it is Dog)*");
        preset.Species = Species.Human;
        AssertRefused("*has no SubRegion: set SubRegion to None first*");
        preset.SubRegion = SimSubRegion.None;
        AssertRefused("*has no IsPartSet: set IsPartSet to false first*");
        preset.IsPartSet = false;

        preset.Version = 7;

        preset.BodyFrameGender.Should().BeNull();
        preset.Species.Should().BeNull();
        preset.SubRegion.Should().BeNull();
        preset.IsPartSet.Should().BeNull();
        preset.CasPartInstance.Should().BeNull();
        preset.Data.ToArray().Should().Equal(Preset(7, sculpts: 0, modifiers: 0));

        void AssertRefused(string message)
        {
            var act = () => preset.Version = 7;
            act.Should().Throw<InvalidOperationException>().WithMessage(message);
            preset.Version.Should().Be(12u);
        }
    }

    [Fact]
    public void Version_Lower12To7_WithEntries_GivesThemThePresetRegion()
    {
        // TS4 MorphMaker gives a new entry the preset's region (EditControls.cs lines 793-794 and 910-911).
        var preset = new CasPresetResource(Key, Preset(12, sculpts: 1, modifiers: 2));
        preset.BodyFrameGender = 0;
        preset.SubRegion = SimSubRegion.None;

        preset.Version = 7;

        preset.Sculpts.Should().OnlyContain(s => s.Region == SimRegion.FullFace);
        preset.Modifiers.Should().OnlyContain(m => m.Region == SimRegion.FullFace);
        new CasPresetResource(Key, preset.Data).Sculpts[0].Region.Should().Be(SimRegion.FullFace);
    }

    [Theory]
    [InlineData(7u)]
    public void Version_LowerThenRaise_WithDefaults_GivesTheSameBytes(uint lower)
    {
        // The defaults that a lower version drops are the values that the raise gives back, and the entry regions
        // that version 7 and 8 get are the preset's region, which the raise drops again.
        var preset = new CasPresetResource(Key, Preset(12, sculpts: 2, modifiers: 2, floats: true));
        preset.BodyFrameGender = 0;
        preset.SubRegion = SimSubRegion.None;
        byte[] before = preset.Data.ToArray();

        preset.Version = lower;
        preset.Version = 12;

        preset.Data.ToArray().Should().Equal(before);
    }

    [Theory]
    [InlineData(8u)]
    [InlineData(9u)]
    [InlineData(10u)]
    [InlineData(11u)]
    public void Version_KeptOnlyVersionRaisedTo12AndBack_GivesBackTheLoadedBytes(uint version)
    {
        // Versions 8 to 11 are kept only (DECISIONS.md D-0026): a preset that was loaded with one of them can go to 12
        // and back. Version 8 holds a region for each entry, so its fixture has none that a raise would lose.
        byte[] data = version == 8 ? Preset(8, sculpts: 0, modifiers: 0) : Preset(version);
        var preset = new CasPresetResource(Key, data);

        preset.Version = 12;
        preset.Version = version;

        preset.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(8u)]
    [InlineData(9u)]
    [InlineData(10u)]
    [InlineData(11u)]
    public void Version_KeptOnlyVersion_LoadedWithIt_GivesBackItsBytesAfterAContentEdit(uint version)
    {
        var preset = new CasPresetResource(Key, Preset(version));
        preset.Data.ToArray().Should().Equal(Preset(version));

        preset.DisplayIndex = 10f;

        byte[] expected = Preset(version);
        // displayIndex follows ageGenderFlags, bodyFrameGender (11+), species (8+), region, subRegion (9+), archetype.
        int offset = 4 + 4 + (version >= 11 ? 4 : 0) + 4 + 4 + (version >= 9 ? 4 : 0) + 4;
        BitConverter.TryWriteBytes(expected.AsSpan(offset), 10f);
        preset.Data.ToArray().Should().Equal(expected);
    }

    public static TheoryData<uint, uint> KeptOnlyVersionsAndOtherPresets => new()
    {
        { 8u, 0u }, { 9u, 0u }, { 10u, 0u }, { 11u, 0u },
        { 8u, 7u }, { 9u, 7u }, { 10u, 7u }, { 11u, 7u },
        { 8u, 12u }, { 9u, 12u }, { 10u, 12u }, { 11u, 12u },
        { 8u, 9u }, { 9u, 10u }, { 10u, 11u }, { 11u, 8u },
    };

    [Theory]
    [MemberData(nameof(KeptOnlyVersionsAndOtherPresets))]
    public void Version_KeptOnlyVersion_IsRefusedForAPresetThatWasNotLoadedWithIt(uint version, uint loaded)
    {
        // loaded 0 is a new preset: an empty resource that a set of 12 starts. Each other one is loaded from bytes.
        CasPresetResource preset;
        if (loaded == 0)
        {
            preset = new CasPresetResource(Key, ReadOnlyMemory<byte>.Empty);
            ((Action)(() => preset.Version = version)).Should().Throw<ArgumentOutOfRangeException>();
            preset.IsEmpty.Should().BeTrue();
            preset.Version = 12;
        }
        else
        {
            preset = new CasPresetResource(Key, loaded == 8 ? Preset(8, sculpts: 0, modifiers: 0) : Preset(loaded, sculpts: 0, modifiers: 0));
        }
        uint before = preset.Version;
        byte[] bytes = preset.Data.ToArray();

        var act = () => preset.Version = version;

        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage($"CAS preset: Version is {version}. The game has presets of version 7 and 12, and TS4 MorphMaker makes version 12. Version {version} is written only for a preset that was loaded with it. Set Version to 7 or 12.*");
        preset.Version.Should().Be(before);
        preset.Data.ToArray().Should().Equal(bytes);
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(12u)]
    public void Version_AllowedVersion_IsTakenByANewPresetAndByAKeptOnlyPreset(uint version)
    {
        var fresh = new CasPresetResource(Key, ReadOnlyMemory<byte>.Empty) { Version = version };
        new CasPresetResource(Key, fresh.Data).Version.Should().Be(version);

        // A preset that was loaded with the kept-only version 10 takes both versions too. A raise to 12 gives the new
        // BodyFrameGender the default 0 (Preset(12) writes 0x2000 at offset 8). Version 7 holds no SubRegion, so it is
        // set to its default first.
        var kept = new CasPresetResource(Key, Preset(10, sculpts: 0, modifiers: 0, tags: 0));
        if (version == 7)
            kept.SubRegion = SimSubRegion.None;
        kept.Version = version;

        byte[] expected = Preset(version, sculpts: 0, modifiers: 0, tags: 0);
        if (version == 12)
            BitConverter.TryWriteBytes(expected.AsSpan(8), 0u);
        kept.Data.ToArray().Should().Equal(expected);
    }

    #endregion

    #region Refusals

    [Fact]
    public void Empty_RefusesEveryEditUntilTheVersionIsSet()
    {
        var preset = new CasPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        new Action[]
        {
            () => preset.Region = SimRegion.Nose,
            () => preset.DisplayIndex = 1f,
            () => preset.IsPhysiqueSet = true,
            () => preset.Species = Species.Human,
            () => preset.AddSculpt(new CasPresetSculpt(1, null)),
            () => preset.AddModifier(new CasPresetModifier(1, 1f, null)),
            () => preset.AddTag(new CaspFlag(1, 1)),
        }.Should().AllSatisfy(act => act.Should().Throw<InvalidOperationException>().WithMessage("*empty*Version*"));
        preset.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(6u)]
    [InlineData(13u)]
    public void Version_Unsupported_IsRefused(uint version)
    {
        var preset = new CasPresetResource(Key, Preset(12));

        var act = () => preset.Version = version;

        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage($"CAS preset version {version} is not supported. Set Version to 7 or 12.*");
        preset.Version.Should().Be(12u);
    }

    [Fact]
    public void Version_Unsupported_OfAPresetLoadedWithVersion10_NamesVersion10AsAWayOut()
    {
        // The way out names each version that a set takes for this preset: 7 and 12, and the kept-only version 10
        // that the preset was loaded with (DECISIONS.md D-0026).
        var preset = new CasPresetResource(Key, Preset(10));

        var act = () => preset.Version = 13;

        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage("CAS preset version 13 is not supported. Set Version to 7, 10 or 12.*");
        preset.Version.Should().Be(10u);
    }

    [Fact]
    public void Version_Lower12To7_WithA32BitTagValue_IsRefused()
    {
        var preset = new CasPresetResource(Key, Preset(12, sculpts: 0, modifiers: 0, tagValues: [0x10000]));
        preset.BodyFrameGender = 0; // version 7 has no BodyFrameGender
        preset.SubRegion = SimSubRegion.None; // nor a SubRegion

        var act = () => preset.Version = 7;

        act.Should().Throw<InvalidOperationException>().WithMessage("*16 bits*0x10000*");
    }

    [Fact]
    public void Version_Lower12ToTheLoadedVersion9_WithA32BitTagValue_IsRefused()
    {
        // A preset that was loaded with version 9 can go back to 9 after a raise, with the same checks.
        var preset = new CasPresetResource(Key, Preset(9));
        preset.Version = 12;
        preset.AddTag(new CaspFlag(0x6D, 0x10000));

        var act = () => preset.Version = 9;

        act.Should().Throw<InvalidOperationException>().WithMessage("*version 9 stores tag values in 16 bits*0x10000*");
    }

    [Fact]
    public void GatedFields_RefuseAValueTheVersionCannotHold()
    {
        var v7 = new CasPresetResource(Key, Preset(7));
        var v12 = new CasPresetResource(Key, Preset(12));

        ((Action)(() => v7.BodyFrameGender = AgeGenderFlags.Female)).Should().Throw<InvalidOperationException>()
            .WithMessage("*version 7 has no BodyFrameGender*");
        ((Action)(() => v7.Species = Species.Human)).Should().Throw<InvalidOperationException>();
        ((Action)(() => v7.SubRegion = SimSubRegion.None)).Should().Throw<InvalidOperationException>();
        ((Action)(() => v7.IsPartSet = false)).Should().Throw<InvalidOperationException>();
        ((Action)(() => v12.BodyFrameGender = null)).Should().Throw<ArgumentNullException>();
        ((Action)(() => v12.SubRegion = null)).Should().Throw<ArgumentNullException>();
        ((Action)(() => v12.IsPartSet = null)).Should().Throw<ArgumentNullException>();
        ((Action)(() => v12.HeavyValue = 0.5f)).Should().Throw<InvalidOperationException>().WithMessage("*IsPhysiqueSet*");
        ((Action)(() => v12.CasPartInstance = 1)).Should().Throw<InvalidOperationException>().WithMessage("*IsPartSet*");
        v12.IsPhysiqueSet = true;
        ((Action)(() => v12.HeavyValue = null)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void ListMethods_RefuseAnEntryTheVersionCannotHold()
    {
        var v7 = new CasPresetResource(Key, Preset(7));
        var v12 = new CasPresetResource(Key, Preset(12));

        // A refusal whose cause is the version is an InvalidOperationException, as for the setters. A bad index is an
        // ArgumentOutOfRangeException, so that a caller can tell the two apart.
        ((Action)(() => v7.AddSculpt(new CasPresetSculpt(1, null)))).Should().Throw<InvalidOperationException>()
            .WithMessage("*needs a region for each sculpt*");
        ((Action)(() => v7.AddModifier(new CasPresetModifier(1, 1f, null)))).Should().Throw<InvalidOperationException>();
        ((Action)(() => v7.AddTag(new CaspFlag(0x6D, 0x10000)))).Should().Throw<InvalidOperationException>()
            .WithMessage("*16 bits*");
        ((Action)(() => v7.SetTag(0, new CaspFlag(0x6D, 0x10000)))).Should().Throw<InvalidOperationException>();
        ((Action)(() => v7.SetTag(9, new CaspFlag(0x6D, 1)))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => v12.AddSculpt(new CasPresetSculpt(1, SimRegion.Eyes)))).Should().Throw<InvalidOperationException>()
            .WithMessage("*has no region for each sculpt*");
        ((Action)(() => v12.SetModifier(0, new CasPresetModifier(1, 1f, SimRegion.Eyes)))).Should().Throw<InvalidOperationException>();
        ((Action)(() => v12.SetSculpt(5, new CasPresetSculpt(1, null)))).Should().Throw<ArgumentOutOfRangeException>();
        v12.Data.ToArray().Should().Equal(Preset(12));
    }

    [Fact]
    public void VersionRefusals_NameTheStepThatWorks()
    {
        // Each refusal names a step. The test does that step and repeats the edit.
        var v7 = new CasPresetResource(Key, Preset(7, sculpts: 0, modifiers: 0));
        var sculpt = new CasPresetSculpt(1, null);
        var wideTag = new CaspFlag(0x6D, 0x10000);

        ((Action)(() => v7.AddSculpt(sculpt))).Should().Throw<InvalidOperationException>()
            .WithMessage("*Give the sculpt a region, or set Version to 12 first.");
        ((Action)(() => v7.AddTag(wideTag))).Should().Throw<InvalidOperationException>()
            .WithMessage("*the new tag has the value 0x10000. Set Version to 12 first, or give the tag a value of 0xFFFF or less.");
        ((Action)(() => v7.BodyFrameGender = AgeGenderFlags.Female)).Should().Throw<InvalidOperationException>()
            .WithMessage("*Set Version to 12 first.");
        ((Action)(() => v7.IsPartSet = true)).Should().Throw<InvalidOperationException>()
            .WithMessage("*Set Version to 12 first.");
        v7.Version = 12;
        v7.AddSculpt(sculpt);
        v7.AddTag(wideTag);
        v7.BodyFrameGender = AgeGenderFlags.Female;
        v7.IsPartSet = true;
        var reread = new CasPresetResource(Key, v7.Data);
        reread.Sculpts.Should().Equal(sculpt);
        reread.Tags[^1].Should().Be(wideTag);
        reread.BodyFrameGender.Should().Be(AgeGenderFlags.Female);
        reread.IsPartSet.Should().BeTrue();

        var v12 = new CasPresetResource(Key, Preset(12));
        ((Action)(() => v12.AddModifier(new CasPresetModifier(1, 1f, SimRegion.Eyes)))).Should().Throw<InvalidOperationException>()
            .WithMessage("*Give the modifier no region (null), or set Version to 7 first.");
        v12.AddModifier(new CasPresetModifier(1, 1f, null));
        new CasPresetResource(Key, v12.Data).Modifiers[^1].Should().Be(new CasPresetModifier(1, 1f, null));
    }

    [Fact]
    public void Writer_RefusesAListItemThatWasChangedInPlace()
    {
        // The property grid replaces a list item through IList, without the methods of the wrapper (PropertyListAdapter).
        var v12 = new CasPresetResource(Key, Preset(12));
        var v7 = new CasPresetResource(Key, Preset(7));
        ((IList<CasPresetSculpt>)v12.Sculpts)[0] = new CasPresetSculpt(1, SimRegion.Eyes);
        ((IList<CaspFlag>)v7.Tags)[1] = new CaspFlag(0x6D, 0x10000);

        ((Func<ReadOnlyMemory<byte>>)(() => v12.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*version 12 has no region for each sculpt, and sculpt 0 has one. Give the sculpt no region (null)*");
        ((Func<ReadOnlyMemory<byte>>)(() => v7.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*tag 1 has the value 0x10000. Set Version to 12 first, or give the tag a value of 0xFFFF or less.");

        // The remedies that the messages name make the data write again.
        ((IList<CasPresetSculpt>)v12.Sculpts)[0] = new CasPresetSculpt(1, null);
        new CasPresetResource(Key, v12.Data).Sculpts[0].Should().Be(new CasPresetSculpt(1, null));
        ((IList<CaspFlag>)v7.Tags)[1] = new CaspFlag(0x6D, 0xFFFF);
        new CasPresetResource(Key, v7.Data).Tags[1].Should().Be(new CaspFlag(0x6D, 0xFFFF));
    }

    [Fact]
    public void Writer_EntryWithoutARegionInVersion7_IsWrittenAfterARaise()
    {
        // A property grid can clear the region of an entry of a version 7 preset. The refusal offers a raise to version
        // 12 (8 to 11 are kept only), and the raise works: an entry with no region has no region to lose.
        var v7 = new CasPresetResource(Key, Preset(7, sculpts: 1, modifiers: 0));
        ((IList<CasPresetSculpt>)v7.Sculpts)[0] = new CasPresetSculpt(5, null);

        ((Func<ReadOnlyMemory<byte>>)(() => v7.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*sculpt 0 has none. Give the sculpt a region, or set Version to 12 first.");
        v7.Version = 12;

        new CasPresetResource(Key, v7.Data).Sculpts.Should().Equal(new CasPresetSculpt(5, null));
    }

    #endregion

    [Fact]
    public void FloatSetters_CompareByTheirBits()
    {
        // Preset(12) holds DisplayIndex 30 and ChanceForRandom 1. A set of 0, then -0, writes -0: the record and float
        // equality take 0 and -0 as equal.
        var preset = new CasPresetResource(Key, Preset(12));
        preset.DisplayIndex = 0f;
        preset.ChanceForRandom = float.NaN;
        var reread = new CasPresetResource(Key, preset.Data);
        float otherNaN = BitConverter.Int32BitsToSingle(0x7FC00001);

        reread.DisplayIndex = -0f;
        reread.ChanceForRandom = otherNaN;

        reread.IsDirty.Should().BeTrue();
        var result = new CasPresetResource(Key, reread.Data);
        BitConverter.SingleToInt32Bits(result.DisplayIndex).Should().Be(BitConverter.SingleToInt32Bits(-0f));
        BitConverter.SingleToInt32Bits(result.ChanceForRandom).Should().Be(0x7FC00001);
    }
}
