using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AudioResource;

/// <summary>
/// Tests for <see cref="SoundHeaderResource"/> (0x01A527DB, .snr) and <see cref="SoundStreamResource"/> (0x01EEF63A, .sns).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; it only names the types in s4pi Extras/Extensions/Extensions.txt lines 8 and 11.
/// - The layout comes from a survey of all 570,632 game resources of both types with data (0 exceptions): two big-endian
///   uint32 header words (version, codec, channel config, sample rate / type, loop flag, sample count), an optional
///   loop start and loop offset, and blocks (flags, uint24 size incl. 8 header bytes, uint32 samples, payload) for
///   type 0 and for the whole SNS. See the class remarks.
/// - The hex literals are real resources: 01A527DB:001407EC:124D439540E7B89B (8 bytes, stream) in
///   Delta/EP01/ClientDeltaBuild0.package, 4ECA302E0F08565F (16 bytes, stream + loop) in EP02/ClientFullBuild0.package,
///   4E0BA1C3F0B341E4 (198 bytes, RAM) in EP10/ClientFullBuild0.package, and the pair 5F676B35DA31710C (16-byte SNR,
///   1,088-byte SNS with 19 blocks) in Data/Client/ClientFullBuild5.package. The other inputs are built from the layout.
/// - The wrappers keep the original bytes, so a round trip is byte-identical.
/// </summary>
public class SoundResourceTests
{
    private static readonly ResourceKey HeaderKey = new(SoundHeaderResource.TypeId, 0x001407EC, 0x5F676B35DA31710C);
    private static readonly ResourceKey StreamKey = new(SoundStreamResource.TypeId, 0x001407EC, 0x5F676B35DA31710C);

    private static byte[] RealStream() => Convert.FromHexString("0504ac4440901098");

    private static byte[] RealStreamLoop() => Convert.FromHexString("0504ac44603680cf0000000000000000");

    private static byte[] RealPairHeader() => Convert.FromHexString("0500ac446000ac440000000000000000");

    private static byte[] RealRam() => Convert.FromHexString(
        "0500ac44000005be000000be000005be00cc0000034800000040eeccf8000034800000040000002f000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000cc000003480000004000ccf80000348000000400cc0000034800" +
        "00004000ccf80000348000000400cc000003480000004000ccf800003480000004");

    private static byte[] RealPairStream() => Convert.FromHexString(
        "00000096000004af00cc0000034800000040eeccf8000034800000040000002f0000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000000cc000003480000004000ccf800003480000004000000300000090000cc0000034800" +
        "00004000ccf80000348000000400cc000003480000004000ccf8000034800000040000001c0000048000cc000003480000004000ccf800" +
        "003480000004000000300000090000cc000003480000004000ccf80000348000000400cc000003480000004000ccf80000348000000400" +
        "0000300000090000cc000003480000004000ccf80000348000000400cc000003480000004000ccf8000034800000040000001c00000480" +
        "00cc000003480000004000ccf800003480000004000000300000090000cc000003480000004000ccf80000348000000400cc0000034800" +
        "00004000ccf8000034800000040000001c0000048000cc000003480000004000ccf800003480000004000000300000090000cc00000348" +
        "0000004000ccf80000348000000400cc000003480000004000ccf800003480000004000000300000090000cc000003480000004000ccf8" +
        "0000348000000400cc000003480000004000ccf8000034800000040000001c0000048000cc000003480000004000ccf800003480000004" +
        "000000300000090000cc000003480000004000ccf80000348000000400cc000003480000004000ccf80000348000000400000030000009" +
        "0000cc000003480000004000ccf80000348000000400cc000003480000004000ccf8000034800000040000001c0000048000cc00000348" +
        "0000004000ccf800003480000004000000300000090000cc000003480000004000ccf80000348000000400cc000003480000004000ccf8" +
        "000034800000040000001c0000048000cc000003480000004000ccf800003480000004000000300000090000cc000003480000004000cc" +
        "f80000348000000400cc000003480000004000ccf800003480000004000000300000090000cc000003480000004000ccf8000034800000" +
        "0400cc000003480000004000ccf800003480000004800000f20000299500cc000003480000004000ccf80000348000000400cc00000348" +
        "0000004000ccf80000348000000400cc000003480000004000ccf80000348000000400cc000003480000004000ccf80000348000000400" +
        "cc000003480000004000ccf80000348000000400cc000003480000004000ccf80000348000000400cc000003480000004000ccf8000034" +
        "8000000400cc000003480000004000ccf80000348000000400cc000003480000004000ccf80000348000000400cc000003480000004000" +
        "ccf80000348000000400cc000003480000004000ccf8000034800000040000000000000000000000000000");

    /// <summary>One block: flags, size (whole block), samples, then <c>size - 8</c> payload bytes.</summary>
    private static byte[] Block(byte flags, int size, uint samples, byte fill = 0xAB)
    {
        var b = new byte[size];
        b[0] = flags;
        b[1] = (byte)(size >> 16);
        b[2] = (byte)(size >> 8);
        b[3] = (byte)size;
        b[4] = (byte)(samples >> 24);
        b[5] = (byte)(samples >> 16);
        b[6] = (byte)(samples >> 8);
        b[7] = (byte)samples;
        Array.Fill(b, fill, 8, size - 8);
        return b;
    }

    private static byte[] Header(uint h1, uint h2, uint? loopStart = null, uint? loopOffset = null, params byte[][] blocks)
    {
        var bytes = new List<byte>();
        AddU32(bytes, h1);
        AddU32(bytes, h2);
        if (loopStart is { } s) AddU32(bytes, s);
        if (loopOffset is { } o) AddU32(bytes, o);
        foreach (var block in blocks) bytes.AddRange(block);
        return [.. bytes];
    }

    private static void AddU32(List<byte> bytes, uint v)
    {
        bytes.Add((byte)(v >> 24));
        bytes.Add((byte)(v >> 16));
        bytes.Add((byte)(v >> 8));
        bytes.Add((byte)v);
    }

    // version 0, codec 5, channel config 1, rate 44100
    private const uint H1 = (5u << 24) | (1u << 18) | 44100;

    private static uint H2(uint type, bool loop, uint samples) => (type << 30) | (loop ? 0x2000_0000u : 0) | samples;

    // ---------------------------------------------------------------- header

    [Fact]
    public void Header_RealStream_ParsesFields()
    {
        var data = RealStream();
        var r = new SoundHeaderResource(HeaderKey, data);

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(0);
        r.Codec.Should().Be(SoundCodec.EaLayer3V2);
        r.ChannelConfig.Should().Be(1);
        r.ChannelCount.Should().Be(2);
        r.SampleRate.Should().Be(44100);
        r.StreamType.Should().Be(SoundStreamType.Stream);
        r.IsLooped.Should().BeFalse();
        r.SampleCount.Should().Be(0x901098);
        r.LoopStartSample.Should().BeNull();
        r.LoopStartOffset.Should().BeNull();
        r.Blocks.Should().BeEmpty();
        r.Duration.TotalSeconds.Should().BeApproximately(0x901098 / 44100.0, 1e-6);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Header_RealStreamLoop_ParsesLoopFields()
    {
        var data = RealStreamLoop();
        var r = new SoundHeaderResource(HeaderKey, data);

        r.StreamType.Should().Be(SoundStreamType.Stream);
        r.IsLooped.Should().BeTrue();
        r.SampleCount.Should().Be(0x3680CF);
        r.LoopStartSample.Should().Be(0u);
        r.LoopStartOffset.Should().Be(0u);
        r.Blocks.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Header_RealRam_WalksItsOneBlock()
    {
        var data = RealRam();
        data.Should().HaveCount(198);

        var r = new SoundHeaderResource(HeaderKey, data);

        r.Codec.Should().Be(SoundCodec.EaLayer3V2);
        r.ChannelConfig.Should().Be(0);
        r.ChannelCount.Should().Be(1);
        r.SampleRate.Should().Be(44100);
        r.StreamType.Should().Be(SoundStreamType.Ram);
        r.IsLooped.Should().BeFalse();
        r.SampleCount.Should().Be(0x5BE);
        r.LoopStartSample.Should().BeNull();
        r.Blocks.Should().HaveCount(1);
        var block = r.Blocks[0];
        block.Offset.Should().Be(8);
        block.Flags.Should().Be(0);
        block.Size.Should().Be(0xBE);
        block.SampleCount.Should().Be(0x5BE);
        block.Payload.Length.Should().Be(0xBE - 8);
        block.IsEndOfSegment.Should().BeFalse();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Header_RamPayloads_AreSlicesOfTheOriginalBytes()
    {
        var r = new SoundHeaderResource(HeaderKey, RealRam());

        r.Blocks[0].Payload.ToArray().Should().Equal(r.Data.Span[16..].ToArray());
        r.Data.Span.Overlaps(r.Blocks[0].Payload.Span, out int offset).Should().BeTrue();
        offset.Should().Be(16);
    }

    [Fact]
    public void Header_RealPair_HeaderMatchesStreamSampleCount()
    {
        var header = new SoundHeaderResource(HeaderKey, RealPairHeader());
        var stream = new SoundStreamResource(StreamKey, RealPairStream());

        header.StreamType.Should().Be(SoundStreamType.Stream);
        header.IsLooped.Should().BeTrue();
        header.ChannelConfig.Should().Be(0);
        header.SampleCount.Should().Be(44100);
        header.LoopStartSample.Should().Be(0u);
        header.LoopStartOffset.Should().Be(0u);
        // The SNS carries the audio of the stream header: its block samples add up to the header's sample count.
        stream.TotalSampleCount.Should().Be(header.SampleCount);
    }

    [Fact]
    public void Header_BuiltRam_SingleBlock()
    {
        var data = Header(H1, H2(0, false, 1152), blocks: Block(0, 20, 1152));

        var r = new SoundHeaderResource(HeaderKey, data);

        r.StreamType.Should().Be(SoundStreamType.Ram);
        r.Blocks.Select(b => (b.Offset, b.Size, b.SampleCount)).Should().Equal((8, 20, 1152u));
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Header_BuiltRamLoop_TwoBlocks()
    {
        var data = Header(H1, H2(0, true, 3000), loopStart: 1000, blocks: [Block(0, 16, 1000), Block(0, 30, 2000)]);

        var r = new SoundHeaderResource(HeaderKey, data);

        r.IsLooped.Should().BeTrue();
        r.LoopStartSample.Should().Be(1000u);
        r.LoopStartOffset.Should().BeNull();   // a RAM header has no stream offset
        r.Blocks.Select(b => (b.Offset, b.Size, b.SampleCount)).Should().Equal((12, 16, 1000u), (28, 30, 2000u));
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Header_BuiltStream_HasNoBlocks()
    {
        var data = Header(H1, H2(1, false, 5000));

        var r = new SoundHeaderResource(HeaderKey, data);

        r.StreamType.Should().Be(SoundStreamType.Stream);
        r.Blocks.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Header_BuiltStreamLoop_NonZeroLoopFields()
    {
        var data = Header(H1, H2(1, true, 5000), loopStart: 1152, loopOffset: 0x1234);

        var r = new SoundHeaderResource(HeaderKey, data);

        r.LoopStartSample.Should().Be(1152u);
        r.LoopStartOffset.Should().Be(0x1234u);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Header_Codec4_IsNamedEaLayer3V1()
    {
        var data = Header((4u << 24) | 32000, H2(0, false, 100), blocks: Block(0, 8, 100));

        var r = new SoundHeaderResource(HeaderKey, data);

        r.Codec.Should().Be(SoundCodec.EaLayer3V1);
        r.SampleRate.Should().Be(32000);
    }

    [Fact]
    public void Header_UnknownCodec_IsKeptAsANumber()
    {
        var data = Header((9u << 24) | 48000, H2(1, false, 100));

        var r = new SoundHeaderResource(HeaderKey, data);

        ((int)r.Codec).Should().Be(9);
        r.Codec.Should().NotBe(SoundCodec.EaLayer3V1).And.NotBe(SoundCodec.EaLayer3V2);
    }

    [Fact]
    public void Header_ChannelConfig15_Is16Channels()
    {
        var data = Header((5u << 24) | (15u << 18) | 44100, H2(1, false, 100));

        var r = new SoundHeaderResource(HeaderKey, data);

        r.ChannelConfig.Should().Be(15);
        r.ChannelCount.Should().Be(16);
    }

    [Fact]
    public void Header_SampleRateZero_DurationIsZero()
    {
        var r = new SoundHeaderResource(HeaderKey, Header(5u << 24, H2(1, false, 100)));

        r.Duration.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Header_SampleCountOfBlocksDifferingFromHeader_IsNotRefused()
    {
        var data = Header(H1, H2(0, false, 99), blocks: Block(0, 8, 1));

        var r = new SoundHeaderResource(HeaderKey, data);

        r.SampleCount.Should().Be(99u);
        r.Blocks[0].SampleCount.Should().Be(1u);
    }

    [Fact]
    public void Header_BlockWithEndOfSegmentFlag_IsReported()
    {
        var r = new SoundHeaderResource(HeaderKey, Header(H1, H2(0, false, 10), blocks: Block(0x80, 8, 10)));

        r.Blocks[0].IsEndOfSegment.Should().BeTrue();
    }

    [Fact]
    public void Header_Empty_StaysEmpty()
    {
        var r = new SoundHeaderResource(HeaderKey, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Blocks.Should().BeEmpty();
        r.ChannelCount.Should().Be(0);
        r.LoopStartSample.Should().BeNull();
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Header_SupportedVersions_AreZeroOnly()
    {
        SoundHeaderResource.SupportedVersions.Should().Equal(0u);
        SoundHeaderResource.MaxSupportedVersion.Should().Be(0u);
    }

    [Fact]
    public void Header_NonZeroVersion_IsRefused()
    {
        var data = Header((1u << 28) | H1, H2(1, false, 10));

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(2u)]
    [InlineData(3u)]
    public void Header_UnknownStreamType_IsRefused(uint type)
    {
        var data = Header(H1, H2(type, false, 10));

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*stream type*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void Header_TruncatedBeforeTheTwoHeaderWords_IsRefused(int length)
    {
        var data = RealStream()[..length];

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Header_LoopFlagWithoutLoopStart_IsRefused()
    {
        var data = Header(H1, H2(0, true, 10));

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*loop start*");
    }

    [Fact]
    public void Header_StreamLoopWithoutOffset_IsRefused()
    {
        var data = Header(H1, H2(1, true, 10), loopStart: 0);

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*loop offset*");
    }

    [Fact]
    public void Header_StreamWithTrailingBytes_IsRefused()
    {
        var data = Header(H1, H2(1, false, 10), blocks: Block(0, 8, 0));

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*unexpected bytes*");
    }

    [Fact]
    public void Header_BlockSizeBelowEight_IsRefused()
    {
        var block = Block(0, 8, 0);
        block[3] = 7;
        var data = Header(H1, H2(0, false, 0), blocks: block);

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*size 7*");
    }

    [Fact]
    public void Header_BlockRunningPastTheEnd_IsRefused()
    {
        var block = Block(0, 20, 5);
        var data = Header(H1, H2(0, false, 5), blocks: block[..19]);

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*only 19 bytes remain*");
    }

    [Fact]
    public void Header_TrailingBytesTooShortForABlockHeader_AreRefused()
    {
        var data = Header(H1, H2(0, false, 5), blocks: [Block(0, 16, 5), [1, 2, 3]]);

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*truncated block header*");
    }

    [Fact]
    public void Header_MoreBlocksThanTheCap_IsRefused()
    {
        var blocks = Enumerable.Range(0, SoundHeaderResource.MaxBlockCount + 1).Select(_ => Block(0, 8, 0)).ToArray();
        var data = Header(H1, H2(0, false, 0), blocks: blocks);

        var act = () => new SoundHeaderResource(HeaderKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*more than*");
    }

    // ---------------------------------------------------------------- stream

    [Fact]
    public void Stream_RealPair_Walks19BlocksEndingWithTheSegmentFlag()
    {
        var data = RealPairStream();
        data.Should().HaveCount(1088);

        var r = new SoundStreamResource(StreamKey, data);

        r.IsEmpty.Should().BeFalse();
        r.Blocks.Should().HaveCount(19);
        r.Blocks[0].Offset.Should().Be(0);
        r.Blocks[0].Size.Should().Be(0x96);
        r.Blocks[0].SampleCount.Should().Be(1199u);
        r.Blocks[^1].Flags.Should().Be(0x80);
        r.Blocks[^1].IsEndOfSegment.Should().BeTrue();
        r.Blocks.Take(18).Should().OnlyContain(b => !b.IsEndOfSegment);
        r.Blocks.Sum(b => (long)b.Size).Should().Be(data.Length);
        r.TotalSampleCount.Should().Be(44100);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Stream_Blocks_AreContiguousSlicesOfTheOriginalBytes()
    {
        var r = new SoundStreamResource(StreamKey, RealPairStream());

        int expected = 0;
        foreach (var b in r.Blocks)
        {
            b.Offset.Should().Be(expected);
            b.Payload.Length.Should().Be(b.Size - 8);
            r.Data.Span.Overlaps(b.Payload.Span, out int offset).Should().BeTrue();
            offset.Should().Be(b.Offset + 8);
            expected += b.Size;
        }
    }

    [Fact]
    public void Stream_Built_SumsSamplesAsLong()
    {
        var data = Block(0, 9, uint.MaxValue).Concat(Block(0x80, 8, 10)).ToArray();

        var r = new SoundStreamResource(StreamKey, data);

        r.Blocks.Should().HaveCount(2);
        r.TotalSampleCount.Should().Be(uint.MaxValue + 10L);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Stream_SizeField_Uses24Bits()
    {
        var data = Block(0x80, 0x01_0203, 7);

        var r = new SoundStreamResource(StreamKey, data);

        r.Blocks[0].Size.Should().Be(0x01_0203);
        r.Blocks[0].Payload.Length.Should().Be(0x01_0203 - 8);
    }

    [Fact]
    public void Stream_Empty_HasNoBlocks()
    {
        var r = new SoundStreamResource(StreamKey, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Blocks.Should().BeEmpty();
        r.TotalSampleCount.Should().Be(0);
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Stream_BlockSizeBelowEight_IsRefused()
    {
        var block = Block(0x80, 8, 0);
        block[3] = 0;

        var act = () => new SoundStreamResource(StreamKey, block);

        act.Should().Throw<ResourceFormatException>().WithMessage("*size 0*");
    }

    [Fact]
    public void Stream_BlockRunningPastTheEnd_IsRefused()
    {
        var data = Block(0, 40, 1)[..39];

        var act = () => new SoundStreamResource(StreamKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*only 39 bytes remain*");
    }

    [Fact]
    public void Stream_TrailingBytes_AreRefused()
    {
        var data = Block(0, 16, 1).Concat(new byte[] { 0, 0, 0 }).ToArray();

        var act = () => new SoundStreamResource(StreamKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*truncated block header*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    public void Stream_TruncatedBlockHeader_IsRefused(int length)
    {
        var data = Block(0x80, 16, 1)[..length];

        var act = () => new SoundStreamResource(StreamKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    private static byte[] MinimalBlocks(int count)
    {
        var data = new byte[count * 8];
        for (int i = 0; i < count; i++)
            data[i * 8 + 3] = 8;
        return data;
    }

    [Fact]
    public void Stream_MaxBlockCount_Loads()
    {
        var r = new SoundStreamResource(StreamKey, MinimalBlocks(SoundStreamResource.MaxBlockCount));

        r.Blocks.Should().HaveCount(SoundStreamResource.MaxBlockCount);
    }

    [Fact]
    public void Stream_MoreThanMaxBlockCount_IsRefused()
    {
        var data = MinimalBlocks(SoundStreamResource.MaxBlockCount + 1);

        var act = () => new SoundStreamResource(StreamKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*more than*blocks*");
    }
}
