using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="PeltPresetResource"/> (0xC4DFAE6D).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt). The age and gender flags are
///   CASPFlags.cs AgeGenderFlags; the tag list is the CAS part flag list (uint16 category, uint32 value).
/// - Layout verified against all 5,410 game resources (all version 6): uint32 version, uint32 AgeGenderFlags, uint32
///   U1, float SortOrder, uint16 SecondaryDisplayIndex, uint64 PrototypeId, uint32 U2, uint32 U3, uint8
///   AllowForRandom, uint32 layer count, PeltLayers of (uint64 LayerID, uint32 Color), uint32 tag count, 6-byte tags.
///   The names are those of the Sims4Studio exports (PeltPresetResource) of 1C433 and 1C434.
/// - The literals below are real resources from the game. The wrapper keeps the original bytes, so a round trip is
///   byte-identical.
/// </summary>
public class PeltPresetResourceTests
{
    private static readonly ResourceKey Key = new(PeltPresetResource.TypeId, 0, 0x28D7E);

    private const int LayerCountOffset = 35;
    private const int TagCountOffset = 39 + 2 * 12;

    /// <summary>C4DFAE6D:00000000:0000000000028D7E from EP04/ClientFullBuild0.package (2 layers, 9 tags).</summary>
    private static byte[] Dog() => Convert.FromHexString(
        "060000007C300000140000000000A04000007D8D020000000000000000000000000000020000000CC5010000000000B4CFDDFF" +
        "EA8C020000000000212121FF090000007500BA0600007500C20600007C00D407000041005D0000004100690000007A00740700" +
        "007A00790700007A00760700006D001E050000");

    /// <summary>C4DFAE6D:00000000:0000000000071E48 from EP19/ClientFullBuild0.package (human, 5 layers, 2 tags).</summary>
    private static byte[] Human() => Convert.FromHexString(
        "0600000078300000020000000000803F0A00D12C07000000000000000000000000000105000000100A070000000000C87E53FF" +
        "5216070000000000A02353FF5316070000000000AB8DE4FF541607000000000072CAFAFF5516070000000000542339FF0200" +
        "00006D00E90C00008A000CF80100");

    [Fact]
    public void Parse_DogPattern_ReadsAllFields()
    {
        var data = Dog();
        data.Should().HaveCount(121);

        var pattern = new PeltPresetResource(Key, data);

        pattern.IsEmpty.Should().BeFalse();
        pattern.Version.Should().Be(6u);
        pattern.AgeGenderFlags.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female | AgeGenderFlags.Child |
            AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder);
        pattern.Unknown1.Should().Be(0x14u);
        pattern.SortOrder.Should().Be(5f);
        pattern.SecondaryDisplayIndex.Should().Be(0);
        pattern.PrototypeId.Should().Be(0x28D7Dul);
        pattern.Unknown2.Should().Be(0u);
        pattern.Unknown3.Should().Be(0u);
        pattern.AllowForRandom.Should().BeFalse();
        pattern.PeltLayers.Should().Equal(new PeltLayer(0x1C50C, 0xFFDDCFB4), new PeltLayer(0x28CEA, 0xFF212121));
        pattern.Tags.Should().HaveCount(9);
        pattern.Tags[0].Should().Be(new CaspFlag(0x75, 0x6BA));
        pattern.Tags[^1].Should().Be(new CaspFlag(0x6D, 0x51E));
    }

    [Fact]
    public void Parse_HumanPattern_ReadsAllFields()
    {
        var pattern = new PeltPresetResource(Key, Human());

        pattern.AgeGenderFlags.Should().Be((AgeGenderFlags)0x3078);
        pattern.Unknown1.Should().Be(0x02u);
        pattern.SortOrder.Should().Be(1f);
        pattern.SecondaryDisplayIndex.Should().Be(10);
        pattern.PrototypeId.Should().Be(0x72CD1ul);
        pattern.AllowForRandom.Should().BeTrue();
        pattern.PeltLayers.Should().HaveCount(5);
        pattern.PeltLayers[0].Should().Be(new PeltLayer(0x70A10, 0xFF537EC8));
        pattern.PeltLayers[4].Should().Be(new PeltLayer(0x71655, 0xFF392354));
        pattern.Tags.Should().Equal(new CaspFlag(0x6D, 0xCE9), new CaspFlag(0x8A, 0x1F80C));
    }

    /// <summary>C4DFAE6D:00000000:000000000001C433 from Delta/EP04/ClientDeltaBuild0.package (3 layers, 7 tags).</summary>
    private static byte[] Export1C433() => Convert.FromHexString(
        "060000007C300000140000000000004000009657020000000000000000000000000001030000000CC5010000000000CBCFCFFF81C3010000" +
        "000000254579FF80C3010000000000212121FF070000007500CB0600007C00D007000041005D0000004100410000004100690000007A007D" +
        "0700006D001E050000");

    /// <summary>C4DFAE6D:00000000:000000000001C434 from Delta/EP04/ClientDeltaBuild0.package (3 layers, 11 tags).</summary>
    private static byte[] Export1C434() => Convert.FromHexString(
        "060000007C300000140000000000A04000009957020000000000000000000000000001030000000CC5010000000000CBCFCFFF6D75020000" +
        "000000326496FF6E75020000000000212121FF0B0000007500C70600007500D70600007500C80600007500CC0600007500FB0600007C00CC" +
        "07000041005D0000004100690000007A007D0700007A007F0700006D001E050000");

    [Fact]
    public void Parse_ExportedPresets_MatchSims4StudioExports()
    {
        // Sims4Studio 1C434: U1 0x14, SortOrder 5, SecondaryDisplayIndex 0, PrototypeId 0x25799, U2 0, U3 0,
        // AllowForRandom true, PeltLayers [(0x1C50C, #FFCFCFCB), (0x2756D, #FF966432), (0x2756E, #FF212121)],
        // 11 tags, AgeGenderFlags 0x307C.
        var data = Export1C434();
        var preset = new PeltPresetResource(Key, data);

        preset.Version.Should().Be(6u);
        preset.AgeGenderFlags.Should().Be((AgeGenderFlags)0x307C);
        preset.Unknown1.Should().Be(0x14u);
        preset.SortOrder.Should().Be(5f);
        preset.SecondaryDisplayIndex.Should().Be(0);
        preset.PrototypeId.Should().Be(0x25799ul);
        preset.Unknown2.Should().Be(0u);
        preset.Unknown3.Should().Be(0u);
        preset.AllowForRandom.Should().BeTrue();
        preset.PeltLayers.Should().Equal(
            new PeltLayer(0x1C50C, 0xFFCFCFCB), new PeltLayer(0x2756D, 0xFF966432), new PeltLayer(0x2756E, 0xFF212121));
        preset.Tags.Should().HaveCount(11);
        preset.Tags[0].Should().Be(new CaspFlag(0x75, 0x6C7));
        preset.Tags[5].Should().Be(new CaspFlag(0x7C, 0x7CC));
        preset.Tags[^1].Should().Be(new CaspFlag(0x6D, 0x51E));
        preset.Data.ToArray().Should().Equal(data);

        // Sims4Studio 1C433: SortOrder 2, PrototypeId 0x25796, PeltLayers [(0x1C50C, #FFCFCFCB), (0x1C381, #FF794525),
        // (0x1C380, #FF212121)].
        var other = new PeltPresetResource(Key, Export1C433());
        other.SortOrder.Should().Be(2f);
        other.PrototypeId.Should().Be(0x25796ul);
        other.AllowForRandom.Should().BeTrue();
        other.PeltLayers.Should().Equal(
            new PeltLayer(0x1C50C, 0xFFCFCFCB), new PeltLayer(0x1C381, 0xFF794525), new PeltLayer(0x1C380, 0xFF212121));
        other.Tags.Should().HaveCount(7);
    }

    [Fact]
    public void Parse_NoLayersNoTags_IsAccepted()
    {
        var data = Dog().AsSpan(0, LayerCountOffset + 4).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(LayerCountOffset), 0);
        data = [.. data, 0, 0, 0, 0];

        var pattern = new PeltPresetResource(Key, data);

        pattern.PeltLayers.Should().BeEmpty();
        pattern.Tags.Should().BeEmpty();
        pattern.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Dog(), Human() })
            new PeltPresetResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var pattern = new PeltPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        pattern.IsEmpty.Should().BeTrue();
        pattern.Version.Should().Be(0u);
        pattern.PeltLayers.Should().BeEmpty();
        pattern.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(7u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Dog();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new PeltPresetResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(20)]
    [InlineData(35)]    // no layer count
    [InlineData(45)]    // inside the first layer
    [InlineData(63)]    // no tag count
    [InlineData(120)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new PeltPresetResource(Key, Dog().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Dog(), 0];

        var act = () => new PeltPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(LayerCountOffset, 9u)]
    [InlineData(LayerCountOffset, 0x15555556u)]    // count * 12 overflows 32 bits
    [InlineData(LayerCountOffset, 0xFFFFFFFFu)]
    [InlineData(TagCountOffset, 10u)]
    [InlineData(TagCountOffset, 0xFFFFFFFFu)]
    public void Parse_CountLargerThanData_IsRefused(int offset, uint count)
    {
        var data = Dog();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new PeltPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        PeltPresetResource.TypeId.Should().Be(0xC4DFAE6D);
        registry.GetWrapperType(PeltPresetResource.TypeId).Should().Be<PeltPresetResourceFactory>();

        var data = Dog();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<PeltPresetResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new PeltPresetResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<PeltPresetResource>().Which.IsEmpty.Should().BeTrue();
    }
}
