using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MediaResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MediaResource;

/// <summary>
/// Tests for <see cref="ScaleformResource"/> (<c>_GFX</c> 0x62ECC59A).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 138 (0x62ECC59A _GFX .gfx).
/// - Layout verified against game data (UI.package, 243 resources): 'GFX', a version byte (14, 15 or 17), a
///   little-endian uint32 file length equal to the resource length, then an SWF body: RECT frame size, uint16 8.8
///   frame rate, uint16 frame count. The literal below is the real header of a game resource (1024x768, 30 fps).
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class ScaleformResourceTests
{
    private static readonly ResourceKey Key = new(ScaleformResource.TypeId, 0, 0x1);

    /// <summary>GFX v15, 25 bytes: RECT with nBits 16 (0, 20480, 0, 15360 twips), 30 fps, 1 frame, 4 tag bytes.</summary>
    private static byte[] Gfx() =>
    [
        0x47, 0x46, 0x58, 0x0F, 0x19, 0x00, 0x00, 0x00,
        0x80, 0x00, 0x02, 0x80, 0x00, 0x00, 0x01, 0xE0, 0x00, // RECT (9 bytes)
        0x00, 0x1E, 0x01, 0x00,                               // frame rate 30.0, frame count 1
        0x00, 0x00, 0x00, 0x00,                               // tags
    ];

    [Fact]
    public void Parse_ReadsHeaderAndFrameHeader()
    {
        var data = Gfx();

        var gfx = new ScaleformResource(Key, data);

        gfx.Version.Should().Be(15);
        gfx.FileLength.Should().Be(25u);
        gfx.FrameXMin.Should().Be(0);
        gfx.FrameXMax.Should().Be(20480);
        gfx.FrameYMin.Should().Be(0);
        gfx.FrameYMax.Should().Be(15360);
        gfx.FrameRate.Should().Be(30.0);
        gfx.FrameCount.Should().Be(1);
        gfx.Length.Should().Be(25);
        gfx.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_NegativeRectValues_AreSignExtended()
    {
        // nBits 4: values -1 (1111), 7 (0111), -8 (1000), 0 (0000) -> 5 + 16 = 21 bits -> 3 bytes.
        byte[] data =
        [
            0x47, 0x46, 0x58, 0x0E, 0x0F, 0x00, 0x00, 0x00,
            0x27, 0xBC, 0x00,                                 // 00100 1111 0111 1000 0000 0
            0x80, 0x0C, 0x05, 0x00,                           // frame rate 12.5, 5 frames
        ];

        var gfx = new ScaleformResource(Key, data);

        gfx.Version.Should().Be(14);
        gfx.FrameXMin.Should().Be(-1);
        gfx.FrameXMax.Should().Be(7);
        gfx.FrameYMin.Should().Be(-8);
        gfx.FrameYMax.Should().Be(0);
        gfx.FrameRate.Should().Be(12.5);
        gfx.FrameCount.Should().Be(5);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var gfx = new ScaleformResource(Key, ReadOnlyMemory<byte>.Empty);

        gfx.IsEmpty.Should().BeTrue();
        gfx.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]     // header truncated
    [InlineData(8)]     // declared length no longer matches
    [InlineData(16)]
    [InlineData(24)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new ScaleformResource(Key, Gfx().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData("FWS")]     // plain SWF
    [InlineData("CWS")]
    [InlineData("gfx")]
    public void Parse_WrongSignature_IsRefused(string signature)
    {
        var data = Gfx();
        Encoding.ASCII.GetBytes(signature).CopyTo(data, 0);

        var act = () => new ScaleformResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(24u)]
    [InlineData(26u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_DeclaredLengthMismatch_IsRefused(uint length)
    {
        var data = Gfx();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), length);

        var act = () => new ScaleformResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_RectLargerThanData_IsRefused()
    {
        // nBits 31 needs 16 bytes of RECT, but only 12 bytes of body remain.
        var data = Gfx();
        data[8] = 31 << 3;

        var act = () => new ScaleformResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    private static byte[] WithDeclaredLength(int length)
    {
        var shortened = Gfx().AsSpan(0, length).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(shortened.AsSpan(4), (uint)length);
        return shortened;
    }

    [Theory]
    [InlineData(8)]     // no frame header at all
    [InlineData(16)]    // RECT truncated
    [InlineData(20)]    // frame rate and count truncated (RECT is complete)
    public void Parse_TruncatedWithMatchingLength_IsRefused(int length)
    {
        var act = () => new ScaleformResource(Key, WithDeclaredLength(length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_MinimalFrameHeaderWithNoTags_IsAccepted()
    {
        new ScaleformResource(Key, WithDeclaredLength(21)).FrameCount.Should().Be(1);
    }

    /// <summary>CFX v15: declared UNCOMPRESSED length 1000, then a zlib stream (78 9C ...) of 8 bytes.</summary>
    private static byte[] Cfx() =>
    [
        0x43, 0x46, 0x58, 0x0F, 0xE8, 0x03, 0x00, 0x00,
        0x78, 0x9C, 0x63, 0x60, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01,
    ];

    [Fact]
    public void Parse_Compressed_ExposesHeaderOnlyAndRoundTrips()
    {
        var data = Cfx();

        var gfx = new ScaleformResource(Key, data);

        gfx.IsCompressed.Should().BeTrue();
        gfx.Version.Should().Be(15);
        gfx.FileLength.Should().Be(1000u, "for CFX it is the uncompressed length, not the resource length");
        gfx.Length.Should().Be(18);
        gfx.FrameXMin.Should().Be(0);
        gfx.FrameXMax.Should().Be(0);
        gfx.FrameYMin.Should().Be(0);
        gfx.FrameYMax.Should().Be(0);
        gfx.FrameRate.Should().Be(0);
        gfx.FrameCount.Should().Be(0);
        gfx.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Uncompressed_IsNotCompressed()
    {
        new ScaleformResource(Key, Gfx()).IsCompressed.Should().BeFalse();
    }

    [Theory]
    [InlineData(7)]     // header truncated
    [InlineData(8)]     // no zlib stream
    [InlineData(13)]    // stream shorter than a header plus checksum
    public void Parse_CompressedTruncated_IsRefused(int length)
    {
        var act = () => new ScaleformResource(Key, Cfx().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(7u)]
    public void Parse_CompressedHostileLength_IsRefused(uint uncompressed)
    {
        var data = Cfx();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), uncompressed);

        var act = () => new ScaleformResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_CompressedWithoutZlibHeader_IsRefused()
    {
        var data = Cfx();
        data[9] = 0x00;     // 0x7800 % 31 != 0

        var act = () => new ScaleformResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_CompressedWithHugeDeclaredLength_IsAcceptedWithoutDecompressing()
    {
        var data = Cfx();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 0xFFFFFFFF);

        new ScaleformResource(Key, data).FileLength.Should().Be(0xFFFFFFFFu);
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        ScaleformResource.TypeId.Should().Be(0x62ECC59A);
        registry.GetWrapperType(ScaleformResource.TypeId).Should().Be<ScaleformResourceFactory>();

        var data = Gfx();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<ScaleformResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new ScaleformResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<ScaleformResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
