using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="PetCoatPatternResource"/> (0xC4DFAE6D).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt). The age and gender flags are
///   CASPFlags.cs AgeGenderFlags; the tag list is the CAS part flag list (uint16 category, uint32 value).
/// - Layout verified against all 5,410 game resources (all version 6): uint32 version, uint32 age/gender, uint32
///   species flags, float, uint16, uint64, uint64, uint8, uint32 layer count, layers of (uint64 pelt layer, uint32
///   color), uint32 tag count, 6-byte tags.
/// - The literals below are real resources from the game. The wrapper keeps the original bytes, so a round trip is
///   byte-identical.
/// </summary>
public class PetCoatPatternResourceTests
{
    private static readonly ResourceKey Key = new(PetCoatPatternResource.TypeId, 0, 0x28D7E);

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

        var pattern = new PetCoatPatternResource(Key, data);

        pattern.IsEmpty.Should().BeFalse();
        pattern.Version.Should().Be(6u);
        pattern.AgeGender.Should().Be(AgeGenderFlags.Male | AgeGenderFlags.Female | AgeGenderFlags.Child |
            AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder);
        pattern.SpeciesFlags.Should().Be(0x14u);
        pattern.Unknown1.Should().Be(5f);
        pattern.Unknown2.Should().Be(0);
        pattern.Unknown3.Should().Be(0x28D7Dul);
        pattern.Unknown4.Should().Be(0ul);
        pattern.Unknown5.Should().Be(0);
        pattern.Layers.Should().Equal(new PeltLayer(0x1C50C, 0xFFDDCFB4), new PeltLayer(0x28CEA, 0xFF212121));
        pattern.Tags.Should().HaveCount(9);
        pattern.Tags[0].Should().Be(new CaspFlag(0x75, 0x6BA));
        pattern.Tags[^1].Should().Be(new CaspFlag(0x6D, 0x51E));
    }

    [Fact]
    public void Parse_HumanPattern_ReadsAllFields()
    {
        var pattern = new PetCoatPatternResource(Key, Human());

        pattern.AgeGender.Should().Be((AgeGenderFlags)0x3078);
        pattern.SpeciesFlags.Should().Be(0x02u);
        pattern.Unknown1.Should().Be(1f);
        pattern.Unknown2.Should().Be(10);
        pattern.Unknown3.Should().Be(0x72CD1ul);
        pattern.Unknown5.Should().Be(1);
        pattern.Layers.Should().HaveCount(5);
        pattern.Layers[0].Should().Be(new PeltLayer(0x70A10, 0xFF537EC8));
        pattern.Layers[4].Should().Be(new PeltLayer(0x71655, 0xFF392354));
        pattern.Tags.Should().Equal(new CaspFlag(0x6D, 0xCE9), new CaspFlag(0x8A, 0x1F80C));
    }

    [Fact]
    public void Parse_NoLayersNoTags_IsAccepted()
    {
        var data = Dog().AsSpan(0, LayerCountOffset + 4).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(LayerCountOffset), 0);
        data = [.. data, 0, 0, 0, 0];

        var pattern = new PetCoatPatternResource(Key, data);

        pattern.Layers.Should().BeEmpty();
        pattern.Tags.Should().BeEmpty();
        pattern.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { Dog(), Human() })
            new PetCoatPatternResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var pattern = new PetCoatPatternResource(Key, ReadOnlyMemory<byte>.Empty);

        pattern.IsEmpty.Should().BeTrue();
        pattern.Version.Should().Be(0u);
        pattern.Layers.Should().BeEmpty();
        pattern.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(7u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Dog();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new PetCoatPatternResource(Key, data);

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
        var act = () => new PetCoatPatternResource(Key, Dog().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Dog(), 0];

        var act = () => new PetCoatPatternResource(Key, data);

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

        var act = () => new PetCoatPatternResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        PetCoatPatternResource.TypeId.Should().Be(0xC4DFAE6D);
        registry.GetWrapperType(PetCoatPatternResource.TypeId).Should().Be<PetCoatPatternResourceFactory>();

        var data = Dog();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<PetCoatPatternResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new PetCoatPatternResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<PetCoatPatternResource>().Which.IsEmpty.Should().BeTrue();
    }
}
