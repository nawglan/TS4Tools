using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MediaResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MediaResource;

/// <summary>
/// Tests for <see cref="VideoResource"/> (<c>_AVI</c> 0x376840D7).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 99 (0x376840D7 _AVI .avi).
/// - The data is not RIFF/AVI. Verified against game data (277 resources, 7 empty): an Electronic Arts block stream.
///   Each block is a 4-byte tag, a little-endian uint32 size that includes the 8 header bytes, and the payload; the
///   chain covers the data exactly. 251 resources start with 'SCHl', 19 start with 'MVhd'. The 24-byte 'MVhd' payload
///   is codec ('vp60'), uint16 width, uint16 height, uint32 frame count, uint32 largest frame, uint32 rate numerator,
///   uint32 rate denominator.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class VideoResourceTests
{
    private static readonly ResourceKey Key = new(VideoResource.TypeId, 0, 0x1);

    private static readonly byte[] SchlBlock =
    [
        0x53, 0x43, 0x48, 0x6C, 0x0C, 0x00, 0x00, 0x00, 0x47, 0x53, 0x54, 0x52,         // SCHl, 12, "GSTR"
    ];

    private static readonly byte[] MvhdBlock =
    [
        0x4D, 0x56, 0x68, 0x64, 0x20, 0x00, 0x00, 0x00,                                 // MVhd, 32
        0x76, 0x70, 0x36, 0x30, 0x00, 0x01, 0x90, 0x00,                                 // vp60, 256, 144
        0x02, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00,                                 // 2 frames, largest 256
        0x98, 0x3A, 0x00, 0x00, 0xE8, 0x03, 0x00, 0x00,                                 // 15000 / 1000
    ];

    private static readonly byte[] ScelBlock = [0x53, 0x43, 0x45, 0x6C, 0x08, 0x00, 0x00, 0x00];

    private static byte[] Video() => [.. SchlBlock, .. MvhdBlock, .. ScelBlock];

    [Fact]
    public void Parse_ReadsBlocksAndMovieHeader()
    {
        var data = Video();

        var video = new VideoResource(Key, data);

        video.Blocks.Should().Equal(
            new MediaBlock("SCHl", 0, 4),
            new MediaBlock("MVhd", 12, 24),
            new MediaBlock("SCEl", 44, 0));
        video.HasMovieHeader.Should().BeTrue();
        video.Codec.Should().Be("vp60");
        video.Width.Should().Be(256);
        video.Height.Should().Be(144);
        video.FrameCount.Should().Be(2u);
        video.FrameRateNumerator.Should().Be(15000u);
        video.FrameRateDenominator.Should().Be(1000u);
        video.Length.Should().Be(52);
        video.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_StartingWithMovieHeader_IsAccepted()
    {
        byte[] data = [.. MvhdBlock, .. ScelBlock];

        var video = new VideoResource(Key, data);

        video.Blocks.Should().HaveCount(2);
        video.Width.Should().Be(256);
        video.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_WithoutMovieHeader_HasNoHeaderFields()
    {
        byte[] data = [.. SchlBlock, .. ScelBlock];

        var video = new VideoResource(Key, data);

        video.HasMovieHeader.Should().BeFalse();
        video.Codec.Should().BeEmpty();
        video.Width.Should().Be(0);
        video.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_DoesNotAliasInput()
    {
        var data = Video();
        var video = new VideoResource(Key, data);

        data[8] = 0xFF;

        video.Data.Span[8].Should().Be(0x47);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var video = new VideoResource(Key, ReadOnlyMemory<byte>.Empty);

        video.IsEmpty.Should().BeTrue();
        video.Blocks.Should().BeEmpty();
        video.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]     // first block header truncated
    [InlineData(11)]    // first block payload truncated
    [InlineData(13)]    // second block header truncated
    [InlineData(43)]    // MVhd payload truncated
    [InlineData(47)]    // SCEl header truncated
    [InlineData(51)]    // SCEl header truncated
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new VideoResource(Key, Video().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData("RIFF")]
    [InlineData("MV0F")]
    [InlineData("SCDl")]
    [InlineData("\0\0\0\0")]
    public void Parse_WrongFirstTag_IsRefused(string tag)
    {
        var data = Video();
        Encoding.Latin1.GetBytes(tag).CopyTo(data, 0);

        var act = () => new VideoResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]            // would loop forever without the minimum
    [InlineData(7u)]            // smaller than its own header
    [InlineData(0x1000u)]       // past the end
    [InlineData(0xFFFFFFFFu)]
    [InlineData(0xFFFFFFF8u)]   // offset + size wraps in 32 bits
    public void Parse_HostileBlockSize_IsRefused(uint size)
    {
        var data = Video();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12 + 4), size);

        var act = () => new VideoResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_BlockEndingBeforeTrailingBytes_IsRefused()
    {
        byte[] data = [.. Video(), 0x00, 0x00, 0x00];

        var act = () => new VideoResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_MovieHeaderTooSmall_IsRefused()
    {
        // MVhd with size 16 (8 payload bytes): the chain is intact but the header is not.
        byte[] data = [.. SchlBlock, 0x4D, 0x56, 0x68, 0x64, 0x10, 0x00, 0x00, 0x00, 0x76, 0x70, 0x36, 0x30, 0x00, 0x01, 0x90, 0x00];

        var act = () => new VideoResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        VideoResource.TypeId.Should().Be(0x376840D7);
        registry.GetWrapperType(VideoResource.TypeId).Should().Be<VideoResourceFactory>();

        var data = Video();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<VideoResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new VideoResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<VideoResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
