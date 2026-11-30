using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.Blueprint;

/// <summary>
/// Tests for <see cref="BlueprintImageResource"/> (<c>_BPI</c> 0xD33C281E).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 222 (0xD33C281E _BPI .bpi) and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs lines 40 and 59.
/// - Layout worked out from all 449 game resources: a 24-byte header (uint32 payload length = length - 24, uint32,
///   uint64 0x3C0E789B4824FC8E, uint32 1 or 2, uint32), then the payload, whose whole 8-byte blocks are XORed with
///   41 25 E6 CD 47 BA B2 1A and whose last length % 8 bytes are stored plain. The decoded payload is a JFIF JPEG with
///   an ALFA segment (legacy ThumbnailResource.cs lines 119-123), followed by 0 or 8 unknown bytes.
/// - The real bytes below are the first 40 bytes of D33C281E:00000002:03BC13C0CB9E01CB (ClientDeltaBuild0).
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class BlueprintImageResourceTests
{
    private static readonly ResourceKey Key = new(BlueprintImageResource.TypeId, 2, 0x03BC13C0CB9E01CB);

    private const ulong GameUnknown2 = 0x3C0E789B4824FC8E;

    /// <summary>The first 40 bytes of D33C281E:00000002:03BC13C0CB9E01CB (10,841 bytes).</summary>
    private static readonly byte[] RealStart = Convert.FromHexString(
        "412A0000000000008EFC24489B780E3C0200000000000000BEFD192D47AAF85C0863E6CC46BAB21B");

    /// <summary>A fake PNG for the ALFA segment (the wrapper does not decode it).</summary>
    private static readonly byte[] AlphaPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03];

    /// <summary>
    /// A JPEG marker structure: SOI, JFIF APP0, ALFA APP0, DQT, SOS, entropy data with a stuffed 0xFF00 and a restart
    /// marker, EOI. Only the markers matter to the wrapper.
    /// </summary>
    private static byte[] Jpeg(byte[]? alpha = null)
    {
        var b = new List<byte> { 0xFF, 0xD8 };
        b.AddRange([0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);
        alpha ??= AlphaPng;
        int segment = 10 + alpha.Length;
        b.AddRange([0xFF, 0xE0, (byte)(segment >> 8), (byte)segment, 0x41, 0x4C, 0x46, 0x41]);
        b.AddRange([(byte)(alpha.Length >> 24), (byte)(alpha.Length >> 16), (byte)(alpha.Length >> 8), (byte)alpha.Length]);
        b.AddRange(alpha);
        b.AddRange([0xFF, 0xDB, 0x00, 0x04, 0x00, 0x01]);
        b.AddRange([0xFF, 0xDA, 0x00, 0x08, 0x01, 0x01, 0x00, 0x00, 0x3F, 0x00]);
        b.AddRange([0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56, 0x78]);
        b.AddRange([0xFF, 0xD9]);
        return [.. b];
    }

    private static byte[] Build(byte[] picture, byte[] trailer, uint unknown1 = 0, uint unknown3 = 2, uint unknown4 = 0)
    {
        byte[] plain = [.. picture, .. trailer];
        var data = new byte[BlueprintImageResource.HeaderSize + plain.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)plain.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), unknown1);
        BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(8), GameUnknown2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), unknown3);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), unknown4);
        BlueprintImageResource.TransformPayload(plain).CopyTo(data, BlueprintImageResource.HeaderSize);
        return data;
    }

    [Fact]
    public void TransformPayload_XorsWholeBlocksAndKeepsThePartialBlock()
    {
        byte[] plain = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xAA, 0xBB, 0xCC];

        var coded = BlueprintImageResource.TransformPayload(plain);

        coded.Should().Equal(
            0x41, 0x25, 0xE6, 0xCD, 0x47, 0xBA, 0xB2, 0x1A,
            0x41, 0x25, 0xE6, 0xCD, 0x47, 0xBA, 0xB2, 0x1A,
            0xAA, 0xBB, 0xCC);
        BlueprintImageResource.TransformPayload(coded).Should().Equal(plain);
    }

    [Fact]
    public void TransformPayload_RealStart_DecodesToTheJfifHeader()
    {
        var decoded = BlueprintImageResource.TransformPayload(RealStart.AsSpan(BlueprintImageResource.HeaderSize));

        // FF D8 (SOI), FF E0 00 10 "JFIF" 00, version 1.1, no units, density 1 x 1.
        decoded.Should().Equal(Convert.FromHexString("FFD8FFE000104A464946000101000001"));
        BinaryPrimitives.ReadUInt32LittleEndian(RealStart).Should().Be(10841u - 24);
        BinaryPrimitives.ReadUInt64LittleEndian(RealStart.AsSpan(8)).Should().Be(GameUnknown2);
    }

    [Fact]
    public void Parse_ReadsHeaderPictureAlphaAndTrailer()
    {
        var picture = Jpeg();
        byte[] trailer = [1, 2, 3, 4, 5, 6, 7, 8];
        var data = Build(picture, trailer, unknown1: 1200, unknown3: 2);

        var bpi = new BlueprintImageResource(Key, data);

        bpi.IsEmpty.Should().BeFalse();
        bpi.Length.Should().Be(data.Length);
        bpi.PayloadLength.Should().Be((uint)(picture.Length + trailer.Length));
        bpi.Unknown1.Should().Be(1200u);
        bpi.Unknown2.Should().Be(GameUnknown2);
        bpi.Unknown3.Should().Be(2u);
        bpi.Unknown4.Should().Be(0u);
        bpi.Picture.ToArray().Should().Equal(picture);
        bpi.Trailer.ToArray().Should().Equal(trailer);
        bpi.DecodedPayload.ToArray().Should().Equal([.. picture, .. trailer]);
        bpi.HasEmbeddedAlpha.Should().BeTrue();
        bpi.AlphaPngData.ToArray().Should().Equal(AlphaPng);
    }

    [Fact]
    public void Parse_PictureToTheLastByte_HasNoTrailer()
    {
        // The game's other form: no trailer, Unknown3 1 and a non-zero Unknown4. The picture's length is not a
        // multiple of 8, so its last bytes (with the end marker) are stored plain.
        var picture = Jpeg();
        (picture.Length % 8).Should().NotBe(0);
        var data = Build(picture, [], unknown3: 1, unknown4: 0x017D4E6C);
        data[^2..].Should().Equal(0xFF, 0xD9);

        var bpi = new BlueprintImageResource(Key, data);

        bpi.Picture.ToArray().Should().Equal(picture);
        bpi.Trailer.Length.Should().Be(0);
        bpi.Unknown3.Should().Be(1u);
        bpi.Unknown4.Should().Be(0x017D4E6Cu);
    }

    [Fact]
    public void Parse_WithoutAlfa_HasNoAlpha()
    {
        var picture = Jpeg();
        // Rename the ALFA segment so it is an ordinary APP0 segment.
        picture[24] = (byte)'X';

        var bpi = new BlueprintImageResource(Key, Build(picture, []));

        bpi.HasEmbeddedAlpha.Should().BeFalse();
        bpi.AlphaPngData.Length.Should().Be(0);
        bpi.Picture.ToArray().Should().Equal(picture);
    }

    [Fact]
    public void Parse_RoundTripsByteIdentical()
    {
        var data = Build(Jpeg(), [9, 9, 9, 9, 9, 9, 9, 9], unknown3: 1);

        new BlueprintImageResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Empty_StaysEmpty()
    {
        var bpi = new BlueprintImageResource(Key, ReadOnlyMemory<byte>.Empty);

        bpi.IsEmpty.Should().BeTrue();
        bpi.Data.Length.Should().Be(0);
        bpi.Picture.Length.Should().Be(0);
        bpi.Trailer.Length.Should().Be(0);
        bpi.HasEmbeddedAlpha.Should().BeFalse();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(23)]
    public void Parse_ShorterThanTheHeader_IsRefused(int length)
    {
        var act = () => new BlueprintImageResource(Key, new byte[length]);

        act.Should().Throw<ResourceFormatException>().WithMessage("*only*");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(0x10000)]
    public void Parse_PayloadLengthMismatch_IsRefused(int delta)
    {
        var data = Build(Jpeg(), []);
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)(data.Length - BlueprintImageResource.HeaderSize + delta));

        var act = () => new BlueprintImageResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*payload bytes*");
    }

    [Fact]
    public void Parse_PayloadNotObfuscated_IsRefused()
    {
        // A plain JPEG after the header decodes to garbage: the start marker is not there.
        var picture = Jpeg();
        var data = Build(picture, []);
        picture.CopyTo(data, BlueprintImageResource.HeaderSize);

        var act = () => new BlueprintImageResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*start marker*");
    }

    [Fact]
    public void Parse_TruncatedPicture_IsRefused()
    {
        var picture = Jpeg();

        var act = () => new BlueprintImageResource(Key, Build(picture[..^2], []));

        act.Should().Throw<ResourceFormatException>().WithMessage("*no end marker*");
    }

    [Fact]
    public void Parse_SegmentLengthPastTheData_IsRefused()
    {
        var picture = Jpeg();
        picture[4] = 0x7F; // JFIF APP0 length 0x7F10

        var act = () => new BlueprintImageResource(Key, Build(picture, []));

        act.Should().Throw<ResourceFormatException>().WithMessage("*bad length*");
    }

    [Fact]
    public void Parse_SegmentLengthBelowTwo_IsRefused()
    {
        var picture = Jpeg();
        picture[4] = 0;
        picture[5] = 1;

        var act = () => new BlueprintImageResource(Key, Build(picture, []));

        act.Should().Throw<ResourceFormatException>().WithMessage("*bad length*");
    }

    [Fact]
    public void Parse_AlfaLengthPastItsSegment_IsRefused()
    {
        var picture = Jpeg();
        picture[31] = (byte)(AlphaPng.Length + 1); // big-endian low byte of the ALFA length

        var act = () => new BlueprintImageResource(Key, Build(picture, []));

        act.Should().Throw<ResourceFormatException>().WithMessage("*ALFA length*");
    }

    [Fact]
    public void Parse_NoMarkerWhereOneIsExpected_IsRefused()
    {
        var picture = Jpeg();
        picture[20] = 0x00; // the ALFA segment no longer starts with 0xFF

        var act = () => new BlueprintImageResource(Key, Build(picture, []));

        act.Should().Throw<ResourceFormatException>().WithMessage("*no marker*");
    }

    [Fact]
    public void Factory_CreatesTheWrapper()
    {
        var factory = new BlueprintImageResourceFactory();

        factory.Create(Key, Build(Jpeg(), [])).Should().BeOfType<BlueprintImageResource>();
        factory.CreateEmpty(Key).Data.Length.Should().Be(0);
    }
}
