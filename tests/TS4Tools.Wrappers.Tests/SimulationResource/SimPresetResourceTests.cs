using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="SimPresetResource"/> (0x105205BA).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt lists the type only as UNKN. The age and gender flags are CASPFlags.cs
///   AgeGenderFlags; the tag list is the CAS part flag list (16-bit values in version 2, 32-bit in version 5).
/// - Layout verified against all 2,964 game resources with data (versions 1, 2 and 5; 44 more are empty):
///   v1 uint32 version, uint32 AgeGenderFlags, uint32 Species, float SortOrder, uint64 SimInfoFileInstanceId; v2 adds a
///   tag list; v5 adds a uint32 (U1) after the species and, after the float, uint16 (U2), uint64 PrototypeId, a
///   byte-counted SwatchColors list and a uint64 DST image key (VariantThumbnailInstance). Names from the Sims4Studio
///   exports (SimPresetResource) of the version 5 resources 324A and 32E4.
/// - TS4 MorphMaker reads and writes version 5 (legacy_references/TS4MorphMaker/src/SPRE.cs lines 41-65 and 67-89) in
///   the same layout. It names U1 isCASPreset (the property CasPresetFlag) and reads PrototypeId as presetID and
///   unknown3, two uint32 values.
/// - The literals below are real resources from the game. The writer builds the data from the properties, and the
///   round trips below are byte-identical.
/// </summary>
public class SimPresetResourceTests
{
    private static readonly ResourceKey Key = new(SimPresetResource.TypeId, 0, 0x2525F);

    private const int ColorCountOffset = 30;
    private const int Version5TagCountOffset = 31 + 3 * 4 + 16;

    /// <summary>105205BA:00000000:000000000000324A from Data/Client/ClientFullBuild0.package (version 1).</summary>
    private static byte[] Version1() => Convert.FromHexString("010000001010000001000000000000404CFB94CFB5E5389B");

    /// <summary>105205BA:00000000:0000000000015189 from EP01/ClientFullBuild0.package (version 2).</summary>
    private static byte[] Version2() => Convert.FromHexString(
        "0200000078100000010000000000484289421B60B52A3B36010000006D001F30");

    /// <summary>105205BA:00000000:000000000002525F from EP04/ClientFullBuild0.package (version 5, 3 colors, 8 tags).</summary>
    private static byte[] Version5() => Convert.FromHexString(
        "050000007830000004000000000000000000484200002DC6020000000000031F4899FF202020FFC2C2C2FFBA9B20CEF327DA25" +
        "23A69F98687359C1080000007500AE06000079005C0700007C00D007000041005D00000041005B0000004100690000007800" +
        "590700006D001E050000");

    [Fact]
    public void Parse_Version1_ReadsAllFields()
    {
        var preset = new SimPresetResource(Key, Version1());

        preset.IsEmpty.Should().BeFalse();
        preset.Version.Should().Be(1u);
        preset.AgeGenderFlags.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.YoungAdult);
        preset.Species.Should().Be(Species.Human);
        preset.SortOrder.Should().Be(2f);
        preset.CasPresetFlag.Should().BeNull();
        preset.Unknown2.Should().BeNull();
        preset.PrototypeId.Should().BeNull();
        preset.SwatchColors.Should().BeEmpty();
        preset.VariantThumbnailInstance.Should().BeNull();
        preset.SimInfoFileInstanceId.Should().Be(0x9B38E5B5CF94FB4Cul);
        preset.Tags.Should().BeEmpty();
    }

    [Fact]
    public void Parse_Version2_ReadsSixteenBitTags()
    {
        var preset = new SimPresetResource(Key, Version2());

        preset.Version.Should().Be(2u);
        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x1078);
        preset.SortOrder.Should().Be(50f);
        preset.SimInfoFileInstanceId.Should().Be(0x363B2AB5601B4289ul);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0x301F));
    }

    [Fact]
    public void Parse_Version5_ReadsAllFields()
    {
        var data = Version5();
        data.Should().HaveCount(111);

        var preset = new SimPresetResource(Key, data);

        preset.Version.Should().Be(5u);
        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x3078);
        preset.Species.Should().Be(Species.SmallDog);
        preset.CasPresetFlag.Should().Be(0u);
        preset.SortOrder.Should().Be(50f);
        preset.Unknown2.Should().Be((ushort)0);
        preset.PrototypeId.Should().Be(0x2C62Dul);
        preset.SwatchColors.Should().Equal(0xFF99481Fu, 0xFF202020u, 0xFFC2C2C2u);
        preset.VariantThumbnailInstance.Should().Be(0x25DA27F3CE209BBAul);
        preset.SimInfoFileInstanceId.Should().Be(0xC1597368989FA623ul);
        preset.Tags.Should().HaveCount(8);
        preset.Tags[0].Should().Be(new CaspFlag(0x75, 0x6AE));
        preset.Tags[^1].Should().Be(new CaspFlag(0x6D, 0x51E));
    }

    /// <summary>105205BA:00000000:000000000000324A from Data/Client/ClientDeltaBuild0.package (version 5).</summary>
    private static byte[] Export324A() => Convert.FromHexString(
        "05000000101000000100000001000000000000400000CF310000000000000000000000000000004CFB94CFB5E5389B030000006D001E0500" +
        "006D008D0600006D00E7080000");

    /// <summary>105205BA:00000000:00000000000032E4 from Data/Client/ClientDeltaBuild0.package (version 5).</summary>
    private static byte[] Export32E4() => Convert.FromHexString(
        "05000000102000000100000001000000000040410000CF31000000000000000000000000000000A26418F6E1258D8A030000006D001E0500" +
        "006D008D0600006D00E7080000");

    [Fact]
    public void Parse_ExportedPresets_MatchSims4StudioExports()
    {
        // Sims4Studio 324A: U1 1, SortOrder 2, U2 0, SimInfoFileInstanceId 0x9B38E5B5CF94FB4C, three Occult tags,
        // AgeGenderFlags 0x1010, Species "Human", PrototypeId 0x31CF, SwatchColors [], VariantThumbnailInstance 0.
        var preset = new SimPresetResource(Key, Export324A());

        preset.Version.Should().Be(5u);
        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x1010);
        preset.Species.Should().Be(Species.Human);
        preset.CasPresetFlag.Should().Be(1u);
        preset.SortOrder.Should().Be(2f);
        preset.Unknown2.Should().Be((ushort)0);
        preset.PrototypeId.Should().Be(0x31CFul);
        preset.SwatchColors.Should().BeEmpty();
        preset.VariantThumbnailInstance.Should().Be(0ul);
        preset.SimInfoFileInstanceId.Should().Be(0x9B38E5B5CF94FB4Cul);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0x51E), new CaspFlag(0x6D, 0x68D), new CaspFlag(0x6D, 0x8E7));

        // Sims4Studio 32E4: SortOrder 12, SimInfoFileInstanceId 0x8A8D25E1F61864A2, AgeGenderFlags 0x2010.
        var other = new SimPresetResource(Key, Export32E4());
        other.AgeGenderFlags.Should().Be((AgeGenderFlags)0x2010);
        other.SortOrder.Should().Be(12f);
        other.SimInfoFileInstanceId.Should().Be(0x8A8D25E1F61864A2ul);
        other.Data.ToArray().Should().Equal(Export32E4());
    }

    /// <summary>105205BA:00000000:000000000002525F from Delta/EP04/ClientDeltaBuild0.package (version 5, 3 colors).</summary>
    private static byte[] Export2525F() => Convert.FromHexString(
        "050000007830000004000000000000000000484200002DC6020000000000031F4899FF202020FFC2C2C2FFBA9B20CEF327DA2523A69F9868" +
        "7359C1080000007500CB0600007900660700007C00D007000041005D00000041005B0000004100690000007800630700006D001E050000");

    [Fact]
    public void Parse_SmallDogPreset_MatchesSims4StudioExport()
    {
        // Sims4Studio 2525F: Species "SmallDog", U1 0, SortOrder 50, U2 0, PrototypeId 0x2C62D, SwatchColors
        // [#FF99481F, #FF202020, #FFC2C2C2], VariantThumbnailInstance 0x25DA27F3CE209BBA, SimInfoFileInstanceId
        // 0xC1597368989FA623, 8 tags. Species 4 and U1 0 differ, which places them; the only uint64 after the colors is
        // the variant thumbnail.
        var preset = new SimPresetResource(Key, Export2525F());

        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x3078);
        preset.Species.Should().Be(Species.SmallDog);
        preset.CasPresetFlag.Should().Be(0u);
        preset.SortOrder.Should().Be(50f);
        preset.Unknown2.Should().Be((ushort)0);
        preset.PrototypeId.Should().Be(0x2C62Dul);
        preset.SwatchColors.Should().Equal(0xFF99481Fu, 0xFF202020u, 0xFFC2C2C2u);
        preset.VariantThumbnailInstance.Should().Be(0x25DA27F3CE209BBAul);
        preset.SimInfoFileInstanceId.Should().Be(0xC1597368989FA623ul);
        preset.Tags.Should().HaveCount(8);
        preset.Tags[0].Should().Be(new CaspFlag(0x75, 0x6CB));
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Version1(), Version2(), Version5() })
            new SimPresetResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var preset = new SimPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        preset.IsEmpty.Should().BeTrue();
        preset.Version.Should().Be(0u);
        preset.Tags.Should().BeEmpty();
        preset.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    [InlineData(4u)]
    [InlineData(6u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Version5();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_Version1WithTrailingTagList_IsRefused()
    {
        // A version 2 body labelled version 1 has 10 bytes after the outfit key.
        var data = Version2();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 1);

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(23)]
    [InlineData(24)]    // version 2 without tag count
    [InlineData(31)]
    public void Parse_TruncatedVersion2_IsRefused(int length)
    {
        var act = () => new SimPresetResource(Key, Version2().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(20)]
    [InlineData(30)]    // no color count
    [InlineData(35)]    // inside the first color
    [InlineData(Version5TagCountOffset)]
    [InlineData(110)]
    public void Parse_TruncatedVersion5_IsRefused(int length)
    {
        var act = () => new SimPresetResource(Key, Version5().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Version5(), 0];

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ColorCountLargerThanData_IsRefused()
    {
        var data = Version5();
        data[ColorCountOffset] = 0xFF;

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(9u)]
    [InlineData(0x2AAAAAABu)]    // count * 6 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    public void Parse_TagCountLargerThanData_IsRefused(uint count)
    {
        var data = Version5();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(Version5TagCountOffset), count);

        var act = () => new SimPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        SimPresetResource.TypeId.Should().Be(0x105205BA);
        registry.GetWrapperType(SimPresetResource.TypeId).Should().Be<SimPresetResourceFactory>();

        var data = Version5();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<SimPresetResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new SimPresetResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<SimPresetResource>().Which.IsEmpty.Should().BeTrue();
    }

    /// <summary>
    /// A version 5 preset in the write order of TS4 MorphMaker (SPRE.cs lines 67-89 and 125-136): version, ageGender,
    /// species, isCASPreset, sortPriority, unknown2, presetID (uint32), unknown3 (uint32, 0 as in all game data), the
    /// byte count of coatSwatches and the colors, coatPatternLink, simOutfitLink, the int32 tag count and the tags
    /// (uint16 type, uint32 value). The values are those of the game preset 2525F.
    /// </summary>
    private static byte[] MorphMakerVersion5()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(5u);
        w.Write(0x3078u);
        w.Write(4u);
        w.Write(0u);                    // isCASPreset
        w.Write(50f);                   // sortPriority
        w.Write((ushort)0);             // unknown2
        w.Write(0x2C62Du);              // presetID
        w.Write(0u);                    // unknown3
        w.Write((byte)2);
        w.Write(0xFF99481Fu);
        w.Write(0xFF202020u);
        w.Write(0x25DA27F3CE209BBAUL);  // coatPatternLink
        w.Write(0xC1597368989FA623UL);  // simOutfitLink
        w.Write(1);
        w.Write((ushort)0x6D);
        w.Write(0x51Eu);
        return ms.ToArray();
    }

    [Fact]
    public void Parse_MorphMakerWriteOrder_IsTheVersion5Layout()
    {
        var data = MorphMakerVersion5();

        var preset = new SimPresetResource(Key, data);

        preset.Version.Should().Be(5u);
        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x3078);
        preset.Species.Should().Be(Species.SmallDog);
        preset.CasPresetFlag.Should().Be(0u);
        preset.SortOrder.Should().Be(50f);
        preset.Unknown2.Should().Be((ushort)0);
        preset.PrototypeId.Should().Be(0x2C62Dul, "presetID is the lower half and unknown3 (0) the upper half");
        preset.SwatchColors.Should().Equal(0xFF99481Fu, 0xFF202020u);
        preset.VariantThumbnailInstance.Should().Be(0x25DA27F3CE209BBAul);
        preset.SimInfoFileInstanceId.Should().Be(0xC1597368989FA623ul);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0x51E));
        preset.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RoundTrip_AfterAnEditThatIsUndone_IsByteIdentical()
    {
        // Versions 1 and 2 are not in TS4 MorphMaker. The writer gives back the game bytes after a change and its undo.
        foreach (var data in new[] { Version1(), Version2(), Version5() })
        {
            var preset = new SimPresetResource(Key, data);
            float sortOrder = preset.SortOrder;

            preset.SortOrder = sortOrder + 1;
            preset.Data.ToArray().Should().NotEqual(data);
            preset.SortOrder = sortOrder;

            preset.IsDirty.Should().BeTrue();
            preset.Data.ToArray().Should().Equal(data);
        }
    }

    [Fact]
    public void Edit_Version5_IsWrittenAndParsesAgain()
    {
        var preset = new SimPresetResource(Key, Version5());

        preset.AgeGenderFlags = AgeGenderFlags.Adult | AgeGenderFlags.Female;
        preset.Species = Species.Fox;
        preset.CasPresetFlag = 1;
        preset.SortOrder = 7f;
        preset.Unknown2 = 15;
        preset.PrototypeId = 0x31CF;
        preset.SetSwatchColor(0, 0xFF000000);
        preset.RemoveSwatchColorAt(1);
        preset.AddSwatchColor(0xFFFFFFFF);
        preset.VariantThumbnailInstance = 0;
        preset.SimInfoFileInstanceId = 0x1234;
        preset.ClearTags();
        preset.AddTag(new CaspFlag(0x6D, 0x10000));

        var reread = new SimPresetResource(Key, preset.Data);

        reread.AgeGenderFlags.Should().Be(AgeGenderFlags.Adult | AgeGenderFlags.Female);
        reread.Species.Should().Be(Species.Fox);
        reread.CasPresetFlag.Should().Be(1u);
        reread.SortOrder.Should().Be(7f);
        reread.Unknown2.Should().Be((ushort)15);
        reread.PrototypeId.Should().Be(0x31CFul);
        reread.SwatchColors.Should().Equal(0xFF000000u, 0xFFC2C2C2u, 0xFFFFFFFFu);
        reread.VariantThumbnailInstance.Should().Be(0ul);
        reread.SimInfoFileInstanceId.Should().Be(0x1234ul);
        reread.Tags.Should().Equal(new CaspFlag(0x6D, 0x10000));
    }

    [Fact]
    public void Edit_Version2_IsWrittenAndParsesAgain()
    {
        var preset = new SimPresetResource(Key, Version2());

        preset.SetTag(0, new CaspFlag(0x6D, 0xFFFF));
        preset.AddTag(new CaspFlag(0x45, 0x49));
        preset.SimInfoFileInstanceId = 0x99;

        var reread = new SimPresetResource(Key, preset.Data);
        reread.Version.Should().Be(2u);
        reread.Tags.Should().Equal(new CaspFlag(0x6D, 0xFFFF), new CaspFlag(0x45, 0x49));
        reread.SimInfoFileInstanceId.Should().Be(0x99ul);
    }

    [Fact]
    public void Version_SetOnEmptyResource_StartsWithZeros()
    {
        var preset = new SimPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        preset.Version = 5;

        preset.IsEmpty.Should().BeFalse();
        preset.CasPresetFlag.Should().Be(0u);
        preset.Unknown2.Should().Be((ushort)0);
        preset.PrototypeId.Should().Be(0ul);
        preset.VariantThumbnailInstance.Should().Be(0ul);
        // 4 version + 4 age and gender + 4 species + 4 flag + 4 sort order + 2 + 8 prototype + 1 color count
        // + 8 thumbnail + 8 outfit + 4 tag count.
        preset.Data.ToArray().Should().Equal([5, 0, 0, 0, .. new byte[47]]);
    }

    [Fact]
    public void Version_Raise2To5_FillsTheVersion5FieldsWithZero()
    {
        var preset = new SimPresetResource(Key, Version2());

        preset.Version = 5;

        preset.CasPresetFlag.Should().Be(0u);
        preset.Unknown2.Should().Be((ushort)0);
        preset.PrototypeId.Should().Be(0ul);
        preset.VariantThumbnailInstance.Should().Be(0ul);
        var v5 = new SimPresetResource(Key, preset.Data);
        v5.Tags.Should().Equal(new CaspFlag(0x6D, 0x301F));
        v5.SimInfoFileInstanceId.Should().Be(0x363B2AB5601B4289ul);
    }

    [Fact]
    public void Version_Lower5To2_WithANonZeroVersion5Field_IsRefused()
    {
        // 324A of the Sims4Studio export holds PrototypeId 0x31CF. Version 2 has no such field, and 0 is the value that
        // a raise to version 5 gives it, so any other value would be lost.
        var preset = new SimPresetResource(Key, Version2());
        preset.Version = 5;
        preset.PrototypeId = 0x31CF;

        var act = () => preset.Version = 2;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*version 2 has no PrototypeId: set PrototypeId to 0 first (it is 12751)*");
        preset.Version.Should().Be(5u);
        preset.PrototypeId.Should().Be(0x31CFul);
    }

    [Fact]
    public void Version_Lower5To2_RefusesEachVersion5FieldUntilItIsZero()
    {
        var preset = new SimPresetResource(Key, Version2());
        preset.Version = 5;
        preset.CasPresetFlag = 1;
        preset.Unknown2 = 5;
        preset.VariantThumbnailInstance = 0x25DA27F3CE209BBA;

        AssertRefused("*no CasPresetFlag*");
        preset.CasPresetFlag = 0;
        AssertRefused("*no Unknown2*");
        preset.Unknown2 = 0;
        AssertRefused("*no VariantThumbnailInstance*");
        preset.VariantThumbnailInstance = 0;

        preset.Version = 2;

        preset.CasPresetFlag.Should().BeNull();
        preset.Data.ToArray().Should().Equal(Version2());

        void AssertRefused(string message)
        {
            var act = () => preset.Version = 2;
            act.Should().Throw<InvalidOperationException>().WithMessage(message);
            preset.Version.Should().Be(5u);
        }
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    public void Version_LowerThenRaise_WithZeroVersion5Fields_GivesTheSameBytes(uint lower)
    {
        // The game resource 2525F with the version 5 fields at 0, and with no colors and tags, which versions 1 and 2
        // cannot hold.
        var preset = new SimPresetResource(Key, Version5());
        preset.ClearSwatchColors();
        preset.ClearTags();
        preset.VariantThumbnailInstance = 0;
        preset.PrototypeId = 0;
        byte[] before = preset.Data.ToArray();

        preset.Version = lower;
        preset.Version = 5;

        preset.Data.ToArray().Should().Equal(before);
    }

    [Fact]
    public void Empty_RefusesEveryEditUntilTheVersionIsSet()
    {
        var preset = new SimPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        new Action[]
        {
            () => preset.SortOrder = 1f,
            () => preset.Species = Species.Human,
            () => preset.PrototypeId = 1,
            () => preset.AddSwatchColor(1),
            () => preset.AddTag(new CaspFlag(1, 1)),
        }.Should().AllSatisfy(act => act.Should().Throw<InvalidOperationException>().WithMessage("*empty*Version*"));
        preset.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    [InlineData(6u)]
    public void Version_Unsupported_IsRefused(uint version)
    {
        var preset = new SimPresetResource(Key, Version5());

        var act = () => preset.Version = version;

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage($"*version {version} is not supported*");
    }

    [Fact]
    public void Version_ThatCannotHoldTheColorsOrTags_IsRefused()
    {
        var v5 = new SimPresetResource(Key, Version5());
        var v2 = new SimPresetResource(Key, Version2());
        var wide = new SimPresetResource(Key, Export324A());
        wide.SetTag(0, new CaspFlag(0x6D, 0x10000));

        ((Action)(() => v5.Version = 2)).Should().Throw<InvalidOperationException>().WithMessage("*no colors*3*");
        ((Action)(() => v2.Version = 1)).Should().Throw<InvalidOperationException>().WithMessage("*no tags*1*");
        ((Action)(() => wide.Version = 2)).Should().Throw<InvalidOperationException>().WithMessage("*16 bits*0x10000*");
        v5.Version.Should().Be(5u);
        v2.Version.Should().Be(2u);
    }

    [Fact]
    public void FieldsAndLists_RefuseAValueTheVersionCannotHold()
    {
        var v1 = new SimPresetResource(Key, Version1());
        var v2 = new SimPresetResource(Key, Version2());
        var v5 = new SimPresetResource(Key, Version5());

        ((Action)(() => v1.AddTag(new CaspFlag(0x6D, 1)))).Should().Throw<InvalidOperationException>().WithMessage("*no tags*");
        // A refusal whose cause is the version is an InvalidOperationException in every version. A bad index is an
        // ArgumentOutOfRangeException, so that a caller can tell the two apart.
        ((Action)(() => v2.AddTag(new CaspFlag(0x6D, 0x10000)))).Should().Throw<InvalidOperationException>()
            .WithMessage("*16 bits*");
        ((Action)(() => v2.SetTag(0, new CaspFlag(0x6D, 0x10000)))).Should().Throw<InvalidOperationException>();
        ((Action)(() => v2.SetTag(5, new CaspFlag(0x6D, 1)))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => v2.AddSwatchColor(0xFF000000))).Should().Throw<InvalidOperationException>().WithMessage("*no colors*");
        ((Action)(() => v2.PrototypeId = 1)).Should().Throw<InvalidOperationException>()
            .WithMessage("*version 2 has no PrototypeId*");
        ((Action)(() => v5.PrototypeId = null)).Should().Throw<ArgumentNullException>();
        ((Action)(() => v5.SetSwatchColor(3, 0))).Should().Throw<ArgumentOutOfRangeException>();
        v1.Data.ToArray().Should().Equal(Version1());
        v2.Data.ToArray().Should().Equal(Version2());
        v5.Data.ToArray().Should().Equal(Version5());
    }

    [Fact]
    public void AddSwatchColor_RefusesMoreThanTheByteCountCanHold()
    {
        var preset = new SimPresetResource(Key, Export324A());
        for (int i = 0; i < SimPresetResource.MaxSwatchColors; i++)
            preset.AddSwatchColor((uint)i);

        var act = () => preset.AddSwatchColor(0);

        act.Should().Throw<InvalidOperationException>().WithMessage("*at most 255 colors*");
        new SimPresetResource(Key, preset.Data).SwatchColors.Should().HaveCount(255);
    }

    [Fact]
    public void Writer_RefusesATagThatWasChangedInPlace()
    {
        // The property grid replaces a list item through IList, without the methods of the wrapper (PropertyListAdapter).
        var preset = new SimPresetResource(Key, Version2());
        ((IList<CaspFlag>)preset.Tags)[0] = new CaspFlag(0x6D, 0x10000);

        var act = () => preset.Data;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*tag 0 has the value 0x10000. Set Version to 5 first, or give the tag a value of 0xFFFF or less.");
        // The remedy that the message names makes the data write again.
        preset.Version = 5;
        new SimPresetResource(Key, preset.Data).Tags[0].Should().Be(new CaspFlag(0x6D, 0x10000));
    }

    [Fact]
    public void VersionRefusals_NameTheStepThatWorks()
    {
        // Each refusal names a step. The test does that step and repeats the edit.
        var preset = new SimPresetResource(Key, Version1());
        var tag = new CaspFlag(0x6D, 0x10000);

        ((Action)(() => preset.AddTag(tag))).Should().Throw<InvalidOperationException>()
            .WithMessage("*has no tags. They start at version 2. Set Version to 2 or later first.");
        preset.Version = 2;
        ((Action)(() => preset.AddTag(tag))).Should().Throw<InvalidOperationException>()
            .WithMessage("*the new tag has the value 0x10000. Set Version to 5 first, or give the tag a value of 0xFFFF or less.");
        ((Action)(() => preset.AddSwatchColor(0xFF000000))).Should().Throw<InvalidOperationException>()
            .WithMessage("*Set Version to 5 first.");
        ((Action)(() => preset.PrototypeId = 7)).Should().Throw<InvalidOperationException>()
            .WithMessage("*Set Version to 5 first.");
        preset.Version = 5;
        preset.AddTag(tag);
        preset.AddSwatchColor(0xFF000000);
        preset.PrototypeId = 7;
        var reread = new SimPresetResource(Key, preset.Data);
        reread.Tags.Should().Equal(tag);
        reread.SwatchColors.Should().Equal(0xFF000000u);
        reread.PrototypeId.Should().Be(7ul);
    }

    [Fact]
    public void SortOrder_ComparesByItsBits()
    {
        // Version5() (2525F) holds SortOrder 50. A set of 0, then -0, writes -0: float equality takes them as equal.
        var preset = new SimPresetResource(Key, Version5());
        preset.SortOrder = 0f;
        var reread = new SimPresetResource(Key, preset.Data);

        reread.SortOrder = -0f;

        reread.IsDirty.Should().BeTrue();
        BitConverter.SingleToInt32Bits(new SimPresetResource(Key, reread.Data).SortOrder)
            .Should().Be(BitConverter.SingleToInt32Bits(-0f));
    }
}

