using FluentAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Registration of game resource types whose payload is an already-supported format but that have no legacy handler
/// claim (found by the full-game scan, docs/unsupported-resources.md).
///
/// LEGACY ANALYSIS:
/// - Type tags (THUM / _XML / _IMG) come from legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt.
/// - Thumbnail format: legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs (JFIF + ALFA).
/// - Text: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs.
/// - DDS: legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/DDS.cs.
/// Payload shapes were verified against the game install (JFIF+ALFA for all sampled thumbnails, "&lt;xml&gt;" or
/// "&lt;?xml" text, "DDS " files).
/// </summary>
public class GameFormatTypeRegistrationTests
{
    private static readonly ResourceHandlerRegistry Registry = ResourceHandlerRegistry.CreateDefault();

    [Theory]
    [InlineData(0xA1FF2FC4u)]
    [InlineData(0x8E71065Du)]
    [InlineData(0xB67673A2u)]
    [InlineData(0xAB19BCBAu)]
    [InlineData(0xBD491726u)]
    public void ThumbnailTypes_ResolveToThumbnailResource(uint type)
    {
        Registry.GetWrapperType(type).Should().Be<ThumbnailResourceFactory>();

        // JFIF header followed by the ALFA block, as in the game's thumbnails.package files.
        var data = new byte[48];
        new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F' }.CopyTo(data, 0);
        "ALFA"u8.CopyTo(data.AsSpan(24));
        var resource = Registry.CreateResource(new ResourceKey(type, 2, 1), data, alwaysDefault: false);

        resource.Should().BeOfType<ThumbnailResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0x0333406Cu, "<xml>\r\nI accept\r\n</xml>")]
    [InlineData(0xA576C2E7u, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Root/>")]
    public void XmlTypes_ResolveToTextResource(uint type, string text)
    {
        Registry.GetWrapperType(type).Should().Be<TextResourceFactory>();

        var bytes = Encoding.UTF8.GetBytes(text);
        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), bytes, alwaysDefault: false);

        resource.Should().BeOfType<TextResource>();
        ((TextResource)resource).Text.Should().Be(text);
        resource.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void XmlType_WithBom_RoundTripsBytes()
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "<?xml version=\"1.0\"?><R/>"u8];
        var resource = Registry.CreateResource(new ResourceKey(0xA576C2E7, 0x001407EC, 1), bytes, alwaysDefault: false);

        var text = resource.Should().BeOfType<TextResource>().Subject;
        text.HasBom.Should().BeTrue();
        text.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void ImgType_ResolvesToImageResource()
    {
        Registry.GetWrapperType(0xB6C8B6A0).Should().Be<ImageResourceFactory>();

        var dds = DdsImage.CreateSolid(0xFF804020, 4, 4).SaveToDds();
        var resource = Registry.CreateResource(new ResourceKey(0xB6C8B6A0, 0, 1), dds, alwaysDefault: false);

        resource.Should().BeOfType<ImageResource>();
    }

    [Theory]
    [InlineData(0x6DFF1A66u)]
    [InlineData(0x62E94D38u)]
    [InlineData(0xB93A9915u)]
    public void NonMatchingTypes_StayUnwrapped(uint type)
    {
        // Payloads are not text/JFIF/DDS (encrypted blob, "DATA" binary, binary table): deliberately not registered.
        Registry.GetWrapperType(type).Should().NotBe<TextResourceFactory>();
        Registry.GetWrapperType(type).Should().NotBe<ThumbnailResourceFactory>();
        Registry.GetWrapperType(type).Should().NotBe<ImageResourceFactory>();
    }
}
