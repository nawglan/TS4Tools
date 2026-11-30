using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.SimulationResource;

/// <summary>
/// Tests for <see cref="CasColorPaletteResource"/> (0xA7815676).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 16 game resources (all version 3, 36 color pairs, 0 or 1 tag): uint32 version,
///   uint32 unknown1, uint8 unknown2, uint32 colorCount, colorCount * (uint32, uint32), uint32 tagCount,
///   tagCount * (uint16 category, uint32 value).
/// - The literal below is the real resource A7815676:00000000:000000000006F734 (EP18). Its Sims4Studio export shows
///   U1 2, B1 1, Colors[0] = (#E3090D0D, #8C000000), Colors[1] = (#E32C2C2C, #E3281B39) and one tag with
///   CategoryNumber 0x6D and TagValueNumber 0x51E.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class CasColorPaletteResourceTests
{
    private static readonly ResourceKey Key = new(CasColorPaletteResource.TypeId, 0, 0x6F734);

    private const int ColorCountOffset = 9;
    private const int TagCountOffset = 13 + 36 * 8;

    /// <summary>A7815676:00000000:000000000006F734, 311 bytes: 36 pairs and 1 tag.</summary>
    private static byte[] Palette() => Convert.FromHexString(
        "030000000200000001240000000D0D09E30000008C2C2C2CE3391B28E3381B20E3623B34E31F1D1CE324180CE3A06D598CDF9848" +
        "6EB9E11B6E52614F8C313523E313241DE3121D14E3223326E3376A578C3091688C2F47528C001234E300224EE300386F8C223362" +
        "8C0E1341E300064E8C72408FE3452697E3311C80E3200F3EE3130D2BE33970908C22577AE3467BAC8CB4B4B48CD6D9E76EBFF8FF" +
        "6E0D0D09E30000008C2C2C2CE34C2940FF381B20E3623B34E31F1D1CE3724027FFA06D598CDF98486EB9E11B6E839879FF313523" +
        "E313241DE3121D14E3223326E3376A578C3091688C2F47528C001234E300224EE300386F8C2233628C1A1A4CFF2A28A1FF7D5DBB" +
        "FF452697E3311C80E3402772FF230E4CFF3970908C22577AE3467BAC8CB4B4B48CD6D9E76EBFF8FF6E010000006D001E050000");

    [Fact]
    public void Parse_RealPalette_MatchesSims4StudioExport()
    {
        var data = Palette();
        data.Should().HaveCount(311);

        var palette = new CasColorPaletteResource(Key, data);

        palette.IsEmpty.Should().BeFalse();
        palette.Version.Should().Be(3u);
        palette.Unknown1.Should().Be(2u);
        palette.Unknown2.Should().Be(1);
        palette.Colors.Should().HaveCount(36);
        palette.Colors[0].Should().Be(new CasColorPair(0xE3090D0D, 0x8C000000));
        palette.Colors[1].Should().Be(new CasColorPair(0xE32C2C2C, 0xE3281B39));
        palette.Colors[35].Should().Be(new CasColorPair(0x6EE7D9D6, 0x6EFFF8BF));
        palette.Tags.Should().Equal(new CasColorPaletteTag(0x6D, 0x51E));
    }

    [Fact]
    public void Parse_NoTags_IsAccepted()
    {
        // The 305-byte form of the game: the same data with a tag count of 0.
        var data = Palette().AsSpan(0, TagCountOffset + 4).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(TagCountOffset), 0);

        var palette = new CasColorPaletteResource(Key, data);

        palette.Colors.Should().HaveCount(36);
        palette.Tags.Should().BeEmpty();
        palette.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void PairAndTag_ToString_UseHex()
    {
        // The UI value view shows a value type with its own ToString (ValueBuilder); Sims4Studio shows #AARRGGBB.
        new CasColorPair(0xE3090D0D, 0x8C000000).ToString().Should().Be("#E3090D0D #8C000000");
        new CasColorPaletteTag(0x6D, 0x51E).ToString().Should().Be("0x006D: 0x0000051E");
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = Palette();

        new CasColorPaletteResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var palette = new CasColorPaletteResource(Key, ReadOnlyMemory<byte>.Empty);

        palette.IsEmpty.Should().BeTrue();
        palette.Version.Should().Be(0u);
        palette.Colors.Should().BeEmpty();
        palette.Tags.Should().BeEmpty();
        palette.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(2u)]
    [InlineData(4u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Palette();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new CasColorPaletteResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]    // color count truncated
    [InlineData(13)]    // no colors
    [InlineData(301)]   // no tag count
    [InlineData(305)]   // tag count 1, no tag
    [InlineData(310)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new CasColorPaletteResource(Key, Palette().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Palette(), 0];

        var act = () => new CasColorPaletteResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(ColorCountOffset, 38u)]
    [InlineData(ColorCountOffset, 0x20000001u)]     // count * 8 overflows 32 bits
    [InlineData(ColorCountOffset, 0xFFFFFFFFu)]
    [InlineData(TagCountOffset, 2u)]
    [InlineData(TagCountOffset, 0xFFFFFFFFu)]
    public void Parse_CountLargerThanData_IsRefused(int offset, uint count)
    {
        var data = Palette();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new CasColorPaletteResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CasColorPaletteResource.TypeId.Should().Be(0xA7815676);
        registry.GetWrapperType(CasColorPaletteResource.TypeId).Should().Be<CasColorPaletteResourceFactory>();

        var data = Palette();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<CasColorPaletteResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new CasColorPaletteResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<CasColorPaletteResource>().Which.IsEmpty.Should().BeTrue();
    }
}
