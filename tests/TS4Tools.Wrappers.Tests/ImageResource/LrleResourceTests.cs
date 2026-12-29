using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="LrleResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x2BC04EDF; neither
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt nor
///   legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ImageResources.txt lists it. The legacy RLE wrapper
///   (RLEResource.cs) is the unrelated DXT5-based RLE2/RLES format.
/// - Layout verified against 8,974 game resources (2,769 version 0, 6,205 V002): "LRLE", uint32 version,
///   uint16 width, uint16 height, uint32 mipCount, uint32 mipOffset[mipCount] (relative to the mip data, first 0),
///   V002 only: uint32 paletteCount + uint32 palette[], then the mip blocks.
/// - Version 0 command grammar verified on all 24,949 game version 0 mips (exact byte and pixel counts).
/// - Pixel layout confirmed against a reference decoder: DecodeMipRgba's mip 0 is byte-identical to the PNG that
///   Sims4Studio exports for 2BC04EDF:00000000:CC4F406CB33CB2C9 (version 0) and 2BC04EDF:00000000:B782B6C14B7B7056
///   (V002), both in Data/Client/ClientDeltaBuild6.package, and for a third-party V002 resource. From those exports:
///   4x4 blocks, blocks row by row, each block row-major; version 0 op 3 channel-planar; stored bytes B, G, R, A.
///   The layout tests below encode those facts (see LrleRealDataTests for the hash check against the exports).
/// All byte arrays below are hand-encoded; pixels are written as the stored B, G, R, A bytes and expected as R, G, B, A.
/// </summary>
public class LrleResourceTests
{
    private static readonly ResourceKey TestKey = new(LrleResource.TypeId, 0, 0x001D69128639F88B);

    // A 4x4 version 0 mip exercising every top-level op and every byte-RLE sub-op: 16 pixels.
    private static readonly byte[] MipAllOps =
    [
        0x08,                                           // op 0, count 2: two zero pixels
        0x09, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, // op 1, count 2: two literal pixels
        0x0E, 0xAA, 0xBB, 0xCC, 0xDD,                   // op 2, count 3: AA BB CC DD three times
        0x0B,                                           // op 3, count 2: 8 planar bytes follow as byte-RLE
        0x05, 0x01, 0x02,                               //   v & 1: 2 literal bytes 01 02
        0x12, 0x07,                                     //   v & 3 == 2: byte 07 four times
        0x08,                                           //   v & 3 == 0: two zero bytes
        0x1C,                                           // op 0, count 7: seven zero pixels
    ];

    // As RGBA (stored B G R A, bytes 0 and 2 swapped). A 4x4 mip is one block, so stream order is raster order.
    private static readonly byte[] MipAllOpsPixels =
    [
        0, 0, 0, 0, 0, 0, 0, 0,
        0x33, 0x22, 0x11, 0x44, 0x77, 0x66, 0x55, 0x88,
        0xCC, 0xBB, 0xAA, 0xDD, 0xCC, 0xBB, 0xAA, 0xDD, 0xCC, 0xBB, 0xAA, 0xDD,
        0x07, 0x07, 0x01, 0x00,                         // planar: pixel 0 takes byte 0 of each channel group
        0x07, 0x07, 0x02, 0x00,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    ];

    private static byte[] Build(uint version, ushort width, ushort height, uint[]? palette, params byte[][] mips)
    {
        var bytes = new List<byte>();
        void U32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); bytes.AddRange(b); }
        bytes.AddRange("LRLE"u8.ToArray());
        U32(version);
        bytes.AddRange([(byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8)]);
        U32((uint)mips.Length);
        uint offset = 0;
        foreach (var mip in mips) { U32(offset); offset += (uint)mip.Length; }
        if (palette is not null)
        {
            U32((uint)palette.Length);
            foreach (uint colour in palette) U32(colour);
        }
        foreach (var mip in mips) bytes.AddRange(mip);
        return [.. bytes];
    }

    [Fact]
    public void Parse_VersionZero_ReadsFieldsAndRoundTrips()
    {
        // 4x8 image: mip 0 is 0x80 0x01 (LEB128 128 = op 0, 32 zero pixels), mip 1 is 0x20 (op 0, 8 pixels).
        var data = Build(0, 4, 8, null, [0x80, 0x01], [0x20]);

        var resource = new LrleResource(TestKey, data);

        resource.Version.Should().Be(LrleResource.VersionZero);
        resource.Width.Should().Be(4);
        resource.Height.Should().Be(8);
        resource.Palette.Should().BeEmpty();
        resource.Mips.Should().HaveCount(2);
        resource.Mips[0].Should().Equal(0x80, 0x01);
        resource.Mips[1].Should().Equal(0x20);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_LiteralHeaderBytes_AreLaidOutAsDocumented()
    {
        byte[] data =
        [
            0x4C, 0x52, 0x4C, 0x45,                     // "LRLE"
            0x56, 0x30, 0x30, 0x32,                     // "V002"
            0x04, 0x00, 0x08, 0x00,                     // width 4, height 8
            0x02, 0x00, 0x00, 0x00,                     // 2 mips
            0x00, 0x00, 0x00, 0x00,                     // mip 0 at 0
            0x03, 0x00, 0x00, 0x00,                     // mip 1 at 3
            0x02, 0x00, 0x00, 0x00,                     // 2 palette colours
            0x11, 0x22, 0x33, 0xFF,                     // colour 0
            0x44, 0x55, 0x66, 0xFF,                     // colour 1
            0xA1, 0xB2, 0xC3,                           // mip 0 (3 bytes, opaque)
            0xD4,                                       // mip 1 (1 byte, opaque)
        ];

        var resource = new LrleResource(TestKey, data);

        resource.Version.Should().Be(LrleResource.VersionV002);
        resource.Width.Should().Be(4);
        resource.Height.Should().Be(8);
        resource.Palette.Should().Equal(0xFF332211u, 0xFF665544u);
        resource.Mips.Should().HaveCount(2);
        resource.Mips[0].Should().Equal(0xA1, 0xB2, 0xC3);
        resource.Mips[1].Should().Equal(0xD4);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenReserialize_RecomputesOffsets()
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, [0x40]));
        resource.Mips[0] = MipAllOps;
        resource.Mips.Add([0x10]);

        var data = resource.Data.ToArray();

        data.Should().Equal(Build(0, 4, 4, null, MipAllOps, [0x10]));
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(20)).Should().Be((uint)MipAllOps.Length);
    }

    [Fact]
    public void CreateEmpty_SerializesTo16BytesAndReparses()
    {
        var empty = new LrleResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new LrleResource(TestKey, data);

        data.Should().Equal(0x4C, 0x52, 0x4C, 0x45, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        parsed.Version.Should().Be(LrleResource.VersionZero);
        parsed.Mips.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(0x31303056u)]   // "V001"
    [InlineData(0x33303056u)]   // "V003"
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var act = () => new LrleResource(TestKey, Build(version, 4, 4, null, [0x40]));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new LrleResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 1 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Serialize_VersionZeroWithPalette_IsRefused()
    {
        var resource = new LrleResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.Palette.Add(0xFF000000);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*no palette*");
    }

    [Fact]
    public void Parse_WrongMagic_IsRefused()
    {
        var data = Build(0, 4, 4, null, [0x40]);
        data[0] = (byte)'X';

        var act = () => new LrleResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(15)]
    public void Parse_TruncatedHeader_IsRefused(int length)
    {
        var act = () => new LrleResource(TestKey, Build(0, 4, 4, null, [0x40]).AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0xFFFFFFFFu)]
    [InlineData(0x40000001u)]   // 4 * count wraps in 32 bits
    [InlineData(2u)]            // one more offset than the 4 bytes that remain
    public void Parse_OversizedMipCount_IsRefused(uint count)
    {
        var data = Build(0, 4, 4, null, [0x40]);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), count);

        var act = () => new LrleResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_OversizedPaletteCount_IsRefused()
    {
        var data = Build(LrleResource.VersionV002, 4, 4, [0xFF000000], [0x40]);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), 0x40000000);

        var act = () => new LrleResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_V002MissingPaletteCount_IsRefused()
    {
        var data = Build(LrleResource.VersionV002, 4, 4, null);   // no mips, no palette count

        var act = () => new LrleResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*palette count*");
    }

    [Theory]
    [InlineData(1u, 0u)]       // first offset not 0
    [InlineData(0u, 9u)]       // second offset past the data
    public void Parse_BadMipOffsets_AreRefused(uint first, uint second)
    {
        var data = Build(0, 4, 4, null, [0x40], [0x10]);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), first);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), second);

        var act = () => new LrleResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_DecreasingMipOffsets_AreRefused()
    {
        var data = Build(0, 4, 4, null, [0x40], [0x10], [0x04]);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), 2);   // mip 1 at 2
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), 1);   // mip 2 at 1

        var act = () => new LrleResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_MipDataWithoutMips_IsRefused()
    {
        var data = Build(0, 4, 4, null);
        var withTrailing = new byte[data.Length + 1];
        data.CopyTo(withTrailing, 0);

        var act = () => new LrleResource(TestKey, withTrailing);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void DecodeMipRgba_VersionZero_DecodesEveryOp()
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, MipAllOps));

        resource.DecodeMipRgba(0).Should().Equal(MipAllOpsPixels);
    }

    [Fact]
    public void DecodeMipRgba_VersionZero_LiteralCountIsOneByteAndRunCountIsLeb128()
    {
        // 8x8 = 64 pixels: 0x81 is op 1 with count 0x81 >> 2 = 32 (no varint continuation),
        // then 0x82 0x01 is the LEB128 value 130: op 2 with count 32.
        var mip = new List<byte> { 0x81 };
        for (int p = 0; p < 32; p++) mip.AddRange([(byte)p, 0x10, 0x20, 0x30]);
        mip.AddRange([0x82, 0x01, 0x9A, 0x9B, 0x9C, 0x9D]);
        var resource = new LrleResource(TestKey, Build(0, 8, 8, null, [.. mip]));

        var pixels = resource.DecodeMipRgba(0);

        // Stream pixels 31, 32 and 63 (end of block 1, start of block 2, end of block 3) land on raster pixels
        // (7, 3), (0, 4) and (7, 7): indices 31, 32 and 63 again in an 8x8 image.
        pixels.Should().HaveCount(64 * 4);
        pixels[(31 * 4)..(32 * 4)].Should().Equal(0x20, 0x10, 31, 0x30);
        pixels[(32 * 4)..(33 * 4)].Should().Equal(0x9C, 0x9B, 0x9A, 0x9D);
        pixels[(63 * 4)..].Should().Equal(0x9C, 0x9B, 0x9A, 0x9D);
    }

    [Fact]
    public void DecodeMipRgba_SmallMipLevels_UseShiftedDimensions()
    {
        // mip 1 of an 8x16 image is 4x8 = 32 pixels: op 0 count 32.
        var resource = new LrleResource(TestKey, Build(0, 8, 16, null, [0x00, 0x02], [0x80, 0x01]));

        resource.MipWidth(1).Should().Be(4);
        resource.MipHeight(1).Should().Be(8);
        resource.DecodeMipRgba(1).Should().HaveCount(32 * 4).And.OnlyContain(b => b == 0);
    }

    [Theory]
    [InlineData(new byte[] { 0x44 })]                    // op 0 count 17 > 16 pixels
    [InlineData(new byte[] { 0x38 })]                    // op 0 count 14: two pixels short
    [InlineData(new byte[] { 0x08, 0x05 })]              // 2 zero pixels, then op 1 count 1 without its pixel
    [InlineData(new byte[] { 0x40, 0x00 })]              // 16 pixels, then a leftover byte
    [InlineData(new byte[] { 0x05, 0x01, 0x02 })]        // op 1 literal pixel cut short
    [InlineData(new byte[] { 0x80 })]                    // varint never ends
    [InlineData(new byte[] { 0x07, 0x0B, 1, 2, 3, 4, 5 })] // op 3 count 1 (4 bytes): byte-RLE literal of 5 passes it
    [InlineData(new byte[] { 0x07, 0x12 })]              // op 3: run byte missing
    [InlineData(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x10 })] // varint wider than 32 bits
    public void DecodeMipRgba_MalformedStream_IsRefused(byte[] mip)
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, mip));

        var act = () => resource.DecodeMipRgba(0);

        act.Should().Throw<ResourceFormatException>();
    }

    // Palette for the V002 tests; colours are stored little-endian, so 0xFF332211 is the bytes 11 22 33 FF.
    private static readonly uint[] SmallPalette = [0xFF332211, 0xFF665544, 0xFF998877];

    // A 4x4 V002 mip exercising every V002 command: 2 + 1 + 3 + 4 + 6 = 16 pixels.
    private static readonly byte[] V002AllOps =
    [
        0x09, 0x00, 0x01,                               // v & 3 == 1, count 2: palette indices 0, 1 (varints)
        0x07, 0xA1, 0xB2, 0xC3, 0xD4,                   // v & 3 == 3, count 1: one raw pixel
        0x1A, 0x01,                                     // v & 7 == 2, count 3: palette index 1 (1 byte)
        0x24, 0x02, 0x00,                               // v & 7 == 4, count 4: palette index 2 (uint16)
        0x36, 0xE1, 0xE2, 0xE3, 0xE4,                   // v & 7 == 6, count 6: one raw pixel, repeated
    ];

    [Fact]
    public void DecodeMipRgba_V002_DecodesEveryCommand()
    {
        var resource = new LrleResource(TestKey, Build(LrleResource.VersionV002, 4, 4, SmallPalette, V002AllOps));

        var pixels = resource.DecodeMipRgba(0);

        // One 4x4 block (raster order); palette colours and raw pixels are both stored B G R A.
        pixels.Should().Equal(
        [
            0x33, 0x22, 0x11, 0xFF, 0x66, 0x55, 0x44, 0xFF,
            0xC3, 0xB2, 0xA1, 0xD4,
            0x66, 0x55, 0x44, 0xFF, 0x66, 0x55, 0x44, 0xFF, 0x66, 0x55, 0x44, 0xFF,
            0x99, 0x88, 0x77, 0xFF, 0x99, 0x88, 0x77, 0xFF, 0x99, 0x88, 0x77, 0xFF, 0x99, 0x88, 0x77, 0xFF,
            0xE3, 0xE2, 0xE1, 0xE4, 0xE3, 0xE2, 0xE1, 0xE4, 0xE3, 0xE2, 0xE1, 0xE4,
            0xE3, 0xE2, 0xE1, 0xE4, 0xE3, 0xE2, 0xE1, 0xE4, 0xE3, 0xE2, 0xE1, 0xE4,
        ]);
    }

    [Fact]
    public void DecodeMipRgba_V002_CommandsAndLiteralIndicesAreLeb128()
    {
        // 131 colours; colour k is k, k, k, FF.
        var palette = Enumerable.Range(0, 131).Select(k => 0xFF000000u | (uint)(k * 0x010101)).ToArray();
        // 4x8 image (32 pixels): 0x82 0x01 is the varint 130 (v & 7 == 2, count 16) with 1-byte index 5;
        // 0x7A (count 15) with index 6; 0x05 (literal, count 1) with varint index 0x82 0x01 = 130.
        byte[] mip = [0x82, 0x01, 0x05, 0x7A, 0x06, 0x05, 0x82, 0x01];
        var resource = new LrleResource(TestKey, Build(LrleResource.VersionV002, 4, 8, palette, mip));

        var pixels = resource.DecodeMipRgba(0);

        pixels.Should().HaveCount(32 * 4);
        pixels[0..4].Should().Equal(5, 5, 5, 0xFF);
        pixels[(15 * 4)..(16 * 4)].Should().Equal(5, 5, 5, 0xFF);
        pixels[(16 * 4)..(17 * 4)].Should().Equal(6, 6, 6, 0xFF);
        pixels[(31 * 4)..].Should().Equal(130, 130, 130, 0xFF);
    }

    [Theory]
    [InlineData(new byte[] { 0x05, 0x03 })]                      // literal index 3, palette has 3 colours
    [InlineData(new byte[] { 0x7A, 0x03 })]                      // 1-byte run index 3
    [InlineData(new byte[] { 0x7C, 0x00, 0x01 })]                // uint16 run index 256
    [InlineData(new byte[] { 0x80, 0x01, 0x00 })]                // low bits 000: never seen, refused
    [InlineData(new byte[] { 0x8A, 0x01, 0x00 })]                // run of 17 > 16 pixels
    [InlineData(new byte[] { 0x72, 0x00 })]                      // 14 pixels: two short
    [InlineData(new byte[] { 0x82, 0x01, 0x00, 0x00 })]          // 16 pixels, then a leftover byte
    [InlineData(new byte[] { 0x07, 0xA1, 0xB2 })]                // raw pixel cut short
    [InlineData(new byte[] { 0x84, 0x01, 0x00 })]                // uint16 index cut short
    public void DecodeMipRgba_V002MalformedStream_IsRefused(byte[] mip)
    {
        var resource = new LrleResource(TestKey, Build(LrleResource.VersionV002, 4, 4, SmallPalette, mip));

        var act = () => resource.DecodeMipRgba(0);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void DecodeMipRgba_UnknownVersion_IsNotSupported()
    {
        // An unknown version can only be set while there are no mips; mips added afterwards cannot be decoded.
        var resource = new LrleResource(TestKey, ReadOnlyMemory<byte>.Empty) { Width = 4, Height = 4, Version = 1 };
        resource.Mips.Add(MipAllOps);

        var act = () => resource.DecodeMipRgba(0);

        act.Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void Version_ChangedWhileMipsHoldData_IsRefused()
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, MipAllOps));

        var act = () => resource.Version = LrleResource.VersionV002;

        act.Should().Throw<InvalidOperationException>().WithMessage("*clear Mips*");
        resource.Version.Should().Be(LrleResource.VersionZero);
    }

    [Fact]
    public void Version_ChangedAfterClearingMips_IsAllowed()
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, MipAllOps));
        resource.Mips.Clear();

        resource.Version = LrleResource.VersionV002;
        resource.Version = LrleResource.VersionV002;  // setting the current version is always allowed

        resource.Version.Should().Be(LrleResource.VersionV002);
    }

    [Fact]
    public void Serialize_NullMip_IsRefused()
    {
        var resource = new LrleResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.Mips.Add(null!);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*mip 0 is null*");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void DecodeMipRgba_BadLevel_IsRefused(int level)
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, MipAllOps));

        var act = () => resource.DecodeMipRgba(level);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();
        var data = Build(0, 4, 4, null, MipAllOps);

        LrleResource.TypeId.Should().Be(0x2BC04EDF);
        registry.GetWrapperType(LrleResource.TypeId).Should().Be<LrleResourceFactory>();
        var resource = registry.CreateResource(TestKey, data, alwaysDefault: false);

        resource.Should().BeOfType<LrleResource>().Which.Mips.Should().HaveCount(1);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new LrleResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<LrleResource>().Which.Mips.Should().BeEmpty();
    }

    [Fact]
    public void Factory_Dxt5Data_IsHandedToRleResource()
    {
        // Mods store RLE2 textures under the LRLE type id: "DXT5" "RLE2", width 4, height 4, 0 mips, reserved.
        byte[] data =
        [
            (byte)'D', (byte)'X', (byte)'T', (byte)'5', (byte)'R', (byte)'L', (byte)'E', (byte)'2',
            4, 0, 4, 0, 0, 0, 0, 0,
        ];

        var resource = new LrleResourceFactory().Create(TestKey, data);

        resource.Should().BeOfType<RleResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_DataWithOtherMagic_IsStillRefusedAsLrle()
    {
        byte[] data = [(byte)'D', (byte)'X', (byte)'T', (byte)'1', 0, 0, 0, 0, 4, 0, 4, 0, 0, 0, 0, 0];

        var act = () => new LrleResourceFactory().Create(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void DecodeMipRgba_DimensionsOverTheDecodeCap_AreRefusedBeforeAllocating()
    {
        // 16384 x 16384 with a one-byte mip: a tiny file must not be able to demand a gigabyte of output.
        var resource = new LrleResource(TestKey, Build(0, 16384, 16384, null, [0x00]));

        var act = () => resource.DecodeMipRgba(0);

        act.Should().Throw<ResourceFormatException>().WithMessage("*at most*");
    }

    [Fact]
    public void Parse_MoreThan32Mips_IsRefused()
    {
        var mips = Enumerable.Repeat(new byte[] { 0x00 }, 33).ToArray();

        var act = () => new LrleResource(TestKey, Build(0, 4, 4, null, mips));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Serialize_MoreThan32Mips_IsRefused()
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, MipAllOps));
        for (int i = 0; i < 32; i++)
            resource.Mips.Add([0x00]);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Parse_ZeroLengthMip_RoundTrips()
    {
        // Two mips with equal offsets: the first is empty. Accepted, and written back unchanged.
        var data = Build(0, 4, 4, null, [], MipAllOps);

        var resource = new LrleResource(TestKey, data);

        resource.Mips.Should().HaveCount(2);
        resource.Mips[0].Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    // Stored pixel p of a literal run: B = p (its stream index), G = 0x11, R = 0x22, A = 0x33.
    private static byte[] LiteralRun(int count, int first = 0)
    {
        var bytes = new List<byte> { (byte)((count << 2) | 1) };
        for (int p = first; p < first + count; p++) bytes.AddRange([(byte)p, 0x11, 0x22, 0x33]);
        return [.. bytes];
    }

    // Stream index of each raster pixel, row by row, i.e. the B value DecodeMipRgba must put there.
    private static void ShouldHaveStreamIndices(byte[] rgba, int[] expected)
    {
        rgba.Should().HaveCount(expected.Length * 4);
        for (int i = 0; i < expected.Length; i++)
            rgba[(i * 4)..(i * 4 + 4)].Should().Equal([0x22, 0x11, (byte)expected[i], 0x33], $"raster pixel {i}");
    }

    [Fact]
    public void DecodeMipRgba_Unswizzles4x4BlocksRowByRow()
    {
        // 8x8: four blocks of 16 stream pixels, top-left, top-right, bottom-left, bottom-right, each row-major
        // (the layout the Sims4Studio exports of CC4F406CB33CB2C9 and B782B6C14B7B7056 confirm).
        var resource = new LrleResource(TestKey, Build(0, 8, 8, null, [.. LiteralRun(32), .. LiteralRun(32, 32)]));

        ShouldHaveStreamIndices(resource.DecodeMipRgba(0),
        [
             0,  1,  2,  3, 16, 17, 18, 19,
             4,  5,  6,  7, 20, 21, 22, 23,
             8,  9, 10, 11, 24, 25, 26, 27,
            12, 13, 14, 15, 28, 29, 30, 31,
            32, 33, 34, 35, 48, 49, 50, 51,
            36, 37, 38, 39, 52, 53, 54, 55,
            40, 41, 42, 43, 56, 57, 58, 59,
            44, 45, 46, 47, 60, 61, 62, 63,
        ]);
    }

    [Fact]
    public void DecodeMipRgba_StoredBgraBecomesRgba()
    {
        // One colour stored as 01 02 03 04 (blue, green, red, alpha per the Sims4Studio exports) and one V002 palette
        // colour 0xFF332211 (stored 11 22 33 FF).
        var inline = new LrleResource(TestKey, Build(0, 4, 4, null, [0x42, 0x01, 0x02, 0x03, 0x04]));
        var palette = new LrleResource(TestKey, Build(LrleResource.VersionV002, 4, 4, SmallPalette, [0x82, 0x01, 0x00]));

        inline.DecodeMipRgba(0).Chunk(4).Should().AllSatisfy(px => px.Should().Equal(0x03, 0x02, 0x01, 0x04));
        palette.DecodeMipRgba(0).Chunk(4).Should().AllSatisfy(px => px.Should().Equal(0x33, 0x22, 0x11, 0xFF));
    }

    [Theory]
    [InlineData(6, 5)]
    [InlineData(4, 6)]
    [InlineData(7, 8)]
    [InlineData(0, 4)]   // a stored width of 0 gives a mip width of 1
    [InlineData(4, 0)]
    public void DecodeMipRgba_SideNotAMultipleOf4_IsNotSupported(ushort width, ushort height)
    {
        var resource = new LrleResource(TestKey, Build(0, width, height, null, [0x40]));

        var act = () => resource.DecodeMipRgba(0);

        act.Should().Throw<NotSupportedException>().WithMessage("*not a multiple of 4*not confirmed*");
    }

    [Fact]
    public void DecodeMipRgba_SideBelow4_IsNotSupportedAndNamesTheMipSize()
    {
        // Mip 1 of 4x16 is 2x8.
        var resource = new LrleResource(TestKey, Build(0, 4, 16, null, [0x80, 0x02], LiteralRun(16)));

        var act = () => resource.DecodeMipRgba(1);

        act.Should().Throw<NotSupportedException>().WithMessage("*mip 1 is 2 x 8*");
        resource.DecodeMipRgba(0).Should().HaveCount(4 * 16 * 4);   // the 4 x 16 mip 0 still decodes
    }

    [Fact]
    public void Parse_SideNotAMultipleOf4_StillParsesAndRoundTrips()
    {
        var data = Build(0, 6, 5, null, LiteralRun(30), [0x08]);

        var resource = new LrleResource(TestKey, data);

        resource.Width.Should().Be(6);
        resource.Mips.Should().HaveCount(2);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void DecodeMipRgba_EmptyMip_IsRefused()
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, Array.Empty<byte>()));

        var act = () => resource.DecodeMipRgba(0);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void DecodeMipRgba_EmptyV002Mip_IsRefused()
    {
        var resource = new LrleResource(TestKey, Build(LrleResource.VersionV002, 4, 4, SmallPalette, Array.Empty<byte>()));

        var act = () => resource.DecodeMipRgba(0);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void DecodeMipRgba_VersionZeroOnePixelShort_LeavesTheLastPixelZero()
    {
        // Op 2 count 15 and then the data ends, as in 64 third-party resources (never in game data); Sims4Studio
        // opens them. The missing pixel is the bottom-right corner, the last pixel of the last block.
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, [0x3E, 0x01, 0x02, 0x03, 0x04]));

        var pixels = resource.DecodeMipRgba(0);

        pixels[..(15 * 4)].Chunk(4).Should().AllSatisfy(px => px.Should().Equal(0x03, 0x02, 0x01, 0x04));
        pixels[(15 * 4)..].Should().Equal(0, 0, 0, 0);
    }

    [Fact]
    public void DecodeMipRgba_V002OnePixelShort_LeavesTheLastPixelZero()
    {
        // 8x8: 63 pixels of palette colour 1 (v & 7 == 2, count 63 = varint 0xFA 0x03), then the data ends.
        var resource = new LrleResource(TestKey, Build(LrleResource.VersionV002, 8, 8, SmallPalette, [0xFA, 0x03, 0x01]));

        var pixels = resource.DecodeMipRgba(0);

        pixels[..(63 * 4)].Chunk(4).Should().AllSatisfy(px => px.Should().Equal(0x66, 0x55, 0x44, 0xFF));
        pixels[(63 * 4)..].Should().Equal(0, 0, 0, 0);
    }

    [Fact]
    public void DecodeMipRgba_OnePixelShort_DoesNotChangeParsingOrRoundTrip()
    {
        var data = Build(LrleResource.VersionV002, 4, 4, SmallPalette, [0x7A, 0x00]);

        var resource = new LrleResource(TestKey, data);

        resource.DecodeMipRgba(0).Should().HaveCount(16 * 4);
        resource.Mips[0].Should().Equal(0x7A, 0x00);
        resource.Data.ToArray().Should().Equal(data);
    }

    // ------------------------------------------------------------------ ImportRgba (encoder)
    //
    // There is no legacy encoder; the rules come from a survey of the game's 6,205 V002 resources (see the
    // ImportRgba remarks): maximal runs of 2 or more equal pixels, literals with no two equal neighbours, the 1-byte
    // run index below 256, raw commands only for colours outside a full palette, one palette for all mips, and mips
    // made with an alpha-weighted 2 x 2 box filter.

    private static LrleResource NewEmpty() => new(TestKey, ReadOnlyMemory<byte>.Empty);

    // Stream position (4x4 blocks row by row, each block row-major) of raster pixel (x, y).
    private static int StreamIndex(int x, int y, int width) => ((y / 4) * (width / 4) + x / 4) * 16 + (y % 4) * 4 + x % 4;

    // Raster RGBA built from a colour per stream position; colour is 0xAARRGGBB.
    private static byte[] FromStream(int width, int height, Func<int, uint> colourAt)
    {
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                uint c = colourAt(StreamIndex(x, y, width));
                int d = (y * width + x) * 4;
                rgba[d] = (byte)(c >> 16);
                rgba[d + 1] = (byte)(c >> 8);
                rgba[d + 2] = (byte)c;
                rgba[d + 3] = (byte)(c >> 24);
            }
        }
        return rgba;
    }

    private static byte[] Image(string kind, int width, int height)
    {
        var rgba = new byte[width * height * 4];
        var random = new Random(1234);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int d = (y * width + x) * 4;
                int p = y * width + x;
                switch (kind)
                {
                    case "flat":
                        rgba[d] = 0x40; rgba[d + 1] = 0x80; rgba[d + 2] = 0xC0; rgba[d + 3] = 0xFF;
                        break;
                    case "gradient":
                        rgba[d] = (byte)(x * 255 / (width - 1)); rgba[d + 1] = (byte)(y * 255 / (height - 1));
                        rgba[d + 2] = 0x20; rgba[d + 3] = (byte)(255 - x * 255 / (width - 1));
                        break;
                    case "noise":
                        random.NextBytes(rgba.AsSpan(d, 4));
                        break;
                    case "transparent":
                        // Fully transparent, with colour left in some pixels (the encoder clears it: MorphMaker LRLE.cs
                        // lines 577-582, 591-596, 613-618).
                        rgba[d] = (byte)(x < width / 2 ? 0 : 0x55); rgba[d + 3] = 0;
                        break;
                    case "manycolours":
                        // Every pixel a different colour: more than 65,536 colours in mip 0 alone.
                        rgba[d] = (byte)p; rgba[d + 1] = (byte)(p >> 8); rgba[d + 2] = (byte)(p >> 16); rgba[d + 3] = 0xFF;
                        break;
                }
            }
        }
        return rgba;
    }

    // What the encoder stores for mip 0: a pixel with alpha 0 becomes 00 00 00 00 (MorphMaker LRLE.cs lines 577-582,
    // 591-596 and 613-618 set the colour to 0 when the alpha is 0).
    private static byte[] ClearTransparent(byte[] rgba)
    {
        var copy = (byte[])rgba.Clone();
        for (int d = 0; d < copy.Length; d += 4)
        {
            if (copy[d + 3] == 0)
                copy.AsSpan(d, 4).Clear();
        }
        return copy;
    }

    // The mip filter the survey found: a 2 x 2 box, colour weighted by alpha, each channel rounded to nearest. A
    // result with alpha 0 is 00 00 00 00.
    private static byte[] ExpectedDownsample(byte[] src, int width, int height)
    {
        int nw = width / 2, nh = height / 2;
        var dst = new byte[nw * nh * 4];
        for (int y = 0; y < nh; y++)
        {
            for (int x = 0; x < nw; x++)
            {
                int[] o = [((2 * y) * width + 2 * x) * 4, ((2 * y) * width + 2 * x + 1) * 4,
                    ((2 * y + 1) * width + 2 * x) * 4, ((2 * y + 1) * width + 2 * x + 1) * 4];
                int sa = o.Sum(q => src[q + 3]);
                int t = (y * nw + x) * 4;
                if ((sa + 2) / 4 == 0)
                    continue;
                for (int c = 0; c < 3; c++)
                    dst[t + c] = (byte)((o.Sum(q => src[q + c] * src[q + 3]) + sa / 2) / sa);
                dst[t + 3] = (byte)((sa + 2) / 4);
            }
        }
        return dst;
    }

    private enum Cmd { IndexLiteral, RawLiteral, IndexRun1, IndexRun2, RawRun }

    // Parses a V002 mip into its commands and the colour of each pixel in stream order (0xAARRGGBB).
    private static List<(Cmd Kind, int Count, uint[] Colours)> Commands(byte[] mip, List<uint> palette)
    {
        var result = new List<(Cmd, int, uint[])>();
        int i = 0;
        uint Varint() { uint v = 0; for (int s = 0; ; s += 7) { byte b = mip[i++]; v |= (uint)(b & 0x7F) << s; if ((b & 0x80) == 0) return v; } }
        while (i < mip.Length)
        {
            uint v = Varint();
            if ((v & 3) == 1)
            {
                int n = (int)(v >> 2);
                var colours = new uint[n];
                for (int k = 0; k < n; k++) colours[k] = palette[(int)Varint()];
                result.Add((Cmd.IndexLiteral, n, colours));
            }
            else if ((v & 3) == 3)
            {
                int n = (int)(v >> 2);
                var colours = new uint[n];
                for (int k = 0; k < n; k++, i += 4) colours[k] = BinaryPrimitives.ReadUInt32LittleEndian(mip.AsSpan(i));
                result.Add((Cmd.RawLiteral, n, colours));
            }
            else
            {
                int n = (int)(v >> 3);
                (Cmd kind, uint colour) = (v & 7) switch
                {
                    2 => (Cmd.IndexRun1, palette[mip[i++]]),
                    4 => (Cmd.IndexRun2, palette[BinaryPrimitives.ReadUInt16LittleEndian(mip.AsSpan((i += 2) - 2))]),
                    6 => (Cmd.RawRun, BinaryPrimitives.ReadUInt32LittleEndian(mip.AsSpan((i += 4) - 4))),
                    _ => throw new InvalidOperationException($"command 0x{v:X} has low bits 000"),
                };
                result.Add((kind, n, [colour]));
            }
        }
        return result;
    }

    [Theory]
    [InlineData("flat", 16, 16)]
    [InlineData("gradient", 64, 32)]
    [InlineData("noise", 32, 64)]
    [InlineData("transparent", 16, 32)]
    [InlineData("manycolours", 512, 256)]
    public void ImportRgba_Mip0DecodesToTheInputWithTransparentPixelsClearedAndLowerMipsToTheFilter(string kind, int width, int height)
    {
        var rgba = Image(kind, width, height);
        var resource = NewEmpty();

        resource.ImportRgba(rgba, width, height);

        resource.Version.Should().Be(LrleResource.VersionV002);
        resource.Width.Should().Be((ushort)width);
        resource.Height.Should().Be((ushort)height);
        resource.Mips.Should().HaveCount(int.Log2(Math.Min(width, height)) - 1);
        resource.Palette.Count.Should().BeLessThanOrEqualTo(65536);
        var expected = ClearTransparent(rgba);
        resource.DecodeMipRgba(0).Should().Equal(expected);
        for (int level = 1; level < resource.Mips.Count; level++)
        {
            expected = ExpectedDownsample(expected, resource.MipWidth(level - 1), resource.MipHeight(level - 1));
            resource.DecodeMipRgba(level).Should().Equal(expected, $"mip {level}");
        }
    }

    [Fact]
    public void ImportRgba_SerializedResourceReparsesToTheSamePixels()
    {
        var rgba = Image("gradient", 32, 16);
        var resource = NewEmpty();
        resource.ImportRgba(rgba, 32, 16);

        var data = resource.Data.ToArray();
        var parsed = new LrleResource(TestKey, data);

        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)).Should().Be(LrleResource.VersionV002);
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8)).Should().Be(32);
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(10)).Should().Be(16);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12)).Should().Be(3u);   // log2(16) - 1: 32x16, 16x8, 8x4
        parsed.Palette.Should().Equal(resource.Palette);
        for (int level = 0; level < 3; level++)
            parsed.DecodeMipRgba(level).Should().Equal(resource.DecodeMipRgba(level));
        parsed.DecodeMipRgba(0).Should().Equal(ClearTransparent(rgba));   // the gradient has alpha 0 in its last column
    }

    [Fact]
    public void ImportRgba_FlatImage_IsOneOneByteIndexRunPerMip()
    {
        var resource = NewEmpty();

        resource.ImportRgba(Image("flat", 16, 16), 16, 16);

        resource.Palette.Should().Equal(0xFF4080C0u);   // R 40, G 80, B C0, A FF is stored C0 80 40 FF
        resource.Mips[0].Should().Equal(0x82, 0x10, 0x00);   // varint (256 << 3) | 2, index 0
        resource.Mips[1].Should().Equal(0x82, 0x04, 0x00);   // 64 pixels: (64 << 3) | 2 = 0x202
        resource.Mips[2].Should().Equal(0x82, 0x01, 0x00);   // 16 pixels
    }

    [Fact]
    public void ImportRgba_RunOfAColourWithIndexOver255_UsesTheUInt16Run()
    {
        // 32x32, every stream pixel a different colour except stream pixels 0 and 1 (white). Colours with equal
        // reference counts are ordered by value, so white (one run, the largest value) gets the last index (> 255).
        var rgba = FromStream(32, 32, s => s <= 1 ? 0xFFFFFFFFu : 0xFF000000u | (uint)(s * 37));
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 32, 32);

        var commands = Commands(resource.Mips[0], resource.Palette);
        commands[0].Kind.Should().Be(Cmd.IndexRun2);
        commands[0].Count.Should().Be(2);
        commands[0].Colours.Should().Equal(0xFFFFFFFFu);
        resource.Palette.IndexOf(0xFFFFFFFFu).Should().BeGreaterThan(255);
        commands.Skip(1).Should().AllSatisfy(c => c.Kind.Should().Be(Cmd.IndexLiteral));
        resource.DecodeMipRgba(0).Should().Equal(rgba);
    }

    [Fact]
    public void ImportRgba_MoreThan65536Colours_UsesRawCommandsForTheColoursLeftOut()
    {
        // 512x256, stream pattern a b c c (repeated with new colours): 2-pixel literals and 2-pixel runs, 98,304
        // colours in mip 0, nearly all with one reference. Equal counts are ordered by value, so the palette keeps
        // the smaller values (the start of the stream) and the colours of the end of the stream are stored raw.
        var rgba = FromStream(512, 256, s => 0xFF000000u | (uint)(s % 4 == 3 ? s - 1 : s));
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 512, 256);

        resource.Palette.Should().HaveCount(65536);
        var commands = Commands(resource.Mips[0], resource.Palette);
        commands.Should().Contain(c => c.Kind == Cmd.IndexLiteral);
        commands.Should().Contain(c => c.Kind == Cmd.IndexRun2);
        commands.Should().Contain(c => c.Kind == Cmd.RawLiteral);
        commands.Should().Contain(c => c.Kind == Cmd.RawRun);
        var inPalette = resource.Palette.ToHashSet();
        commands.Count(c => c.Kind == Cmd.RawRun && inPalette.Contains(c.Colours[0]))
            .Should().Be(0, "a run of a palette colour is an index run");
        // A literal with any colour outside the palette is raw as a whole, as in the two full-palette game resources.
        commands.Count(c => c.Kind == Cmd.RawLiteral && c.Colours.All(inPalette.Contains))
            .Should().Be(0, "a raw literal holds at least one colour outside the palette");
        commands.Zip(commands.Skip(1)).Count(p => p.First.Kind is Cmd.IndexLiteral or Cmd.RawLiteral
                && p.Second.Kind is Cmd.IndexLiteral or Cmd.RawLiteral)
            .Should().Be(0, "a literal is never split");
        resource.DecodeMipRgba(0).Should().Equal(rgba);
    }

    [Fact]
    public void ImportRgba_Commands_FollowTheGameRules()
    {
        // Short repeats mixed with distinct pixels: every stretch of 2 or more equal pixels must be a run, no literal
        // may hold two equal neighbours, and no two runs in a row may have the same colour.
        uint[] pattern = [1, 2, 2, 3, 4, 4, 4, 5, 6, 7, 7, 8, 8, 9, 1, 1];
        var rgba = FromStream(64, 64, s => 0xFF000000u | (pattern[s % pattern.Length] * 0x0F0F0Fu) + (uint)(s / 256));
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 64, 64);

        foreach (var mip in resource.Mips)
        {
            var commands = Commands(mip, resource.Palette);
            commands.Should().NotBeEmpty();
            commands.Should().AllSatisfy(c => c.Count.Should().BePositive());
            uint? previousLast = null;
            foreach (var (kind, count, colours) in commands)
            {
                if (kind is Cmd.IndexRun1 or Cmd.IndexRun2 or Cmd.RawRun)
                {
                    count.Should().BeGreaterThanOrEqualTo(2);
                    if (kind == Cmd.IndexRun1)
                        resource.Palette.IndexOf(colours[0]).Should().BeLessThan(256);
                    else if (kind == Cmd.IndexRun2)
                        resource.Palette.IndexOf(colours[0]).Should().BeGreaterThanOrEqualTo(256);
                    previousLast.Should().NotBe(colours[0]);
                    previousLast = colours[0];
                }
                else
                {
                    for (int k = 1; k < count; k++)
                        colours[k].Should().NotBe(colours[k - 1]);
                    previousLast.Should().NotBe(colours[0]);
                    previousLast = colours[^1];
                }
            }
        }
        resource.DecodeMipRgba(0).Should().Equal(rgba);
    }

    [Fact]
    public void ImportRgba_Palette_IsOrderedByReferenceCountThenValue()
    {
        // A reference is one palette index written to the stream: each literal pixel, and each run once. The counts
        // are taken over all mips, which share the palette. A few repeated colours give unequal counts.
        uint[] repeated = [0xFF102030, 0xFF405060, 0x80706050, 0x00000000];
        var rgba = FromStream(16, 16, s => s % 5 == 0 ? repeated[(s / 5) % 4] : 0xFF000000u | (uint)(s * 977));
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 16, 16);

        var references = new Dictionary<uint, int>();
        foreach (var mip in resource.Mips)
        {
            foreach (var (kind, _, colours) in Commands(mip, resource.Palette))
            {
                foreach (uint c in colours)
                    references[c] = references.GetValueOrDefault(c) + 1;
            }
        }
        resource.Palette.Should().OnlyHaveUniqueItems();
        resource.Palette.Should().HaveCount(references.Count);
        for (int k = 1; k < resource.Palette.Count; k++)
        {
            uint a = resource.Palette[k - 1], b = resource.Palette[k];
            (references[a] > references[b] || (references[a] == references[b] && a < b))
                .Should().BeTrue($"palette {k - 1} ({a:X8}, {references[a]} refs) comes before {k} ({b:X8}, {references[b]} refs)");
        }
    }

    [Fact]
    public void ImportRgba_IntoVersionZeroResource_SwitchesToV002AndRaisesChanged()
    {
        var resource = new LrleResource(TestKey, Build(0, 4, 4, null, MipAllOps));
        int changed = 0;
        EventHandler handler = (_, _) => changed++;
        resource.Changed += handler;
        var rgba = Image("gradient", 8, 8);

        resource.ImportRgba(rgba, 8, 8);
        resource.Changed -= handler;

        resource.Version.Should().Be(LrleResource.VersionV002);
        resource.Mips.Should().HaveCount(2);
        resource.IsDirty.Should().BeTrue();
        changed.Should().Be(1);
        new LrleResource(TestKey, resource.Data).DecodeMipRgba(0).Should().Equal(ClearTransparent(rgba));
    }

    [Fact]
    public void ImportRgba_SmallestImage_Is4x4WithOneMip()
    {
        var rgba = Image("noise", 4, 4);
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 4, 4);

        resource.Mips.Should().HaveCount(1);   // log2(4) - 1
        resource.DecodeMipRgba(0).Should().Equal(rgba);
    }

    [Theory]
    [InlineData(0, 4, 0)]                  // width 0
    [InlineData(4, -4, 64)]                // negative height
    [InlineData(65536, 4, 64)]             // width does not fit in uint16
    [InlineData(16384, 8192, 64)]          // over MaxDecodePixels (checked before the buffer length)
    [InlineData(8, 8, 255)]                // buffer length is not width * height * 4
    [InlineData(6, 8, 6 * 8 * 4)]          // width not a multiple of 4
    [InlineData(2, 2, 2 * 2 * 4)]          // smaller than one block
    [InlineData(24, 24, 24 * 24 * 4)]      // 3 mips: 24, 12, 6; mip 2 is not a multiple of 4
    [InlineData(8, 12, 8 * 12 * 4)]        // 2 mips: 8 x 12, 4 x 6
    public void ImportRgba_InvalidInput_IsRefusedAndLeavesTheResourceUnchanged(int width, int height, int length)
    {
        var data = Build(LrleResource.VersionV002, 4, 4, SmallPalette, V002AllOps);
        var resource = new LrleResource(TestKey, data);

        var act = () => resource.ImportRgba(new byte[length], width, height);

        act.Should().Throw<ArgumentException>();   // ArgumentOutOfRangeException derives from it
        resource.IsDirty.Should().BeFalse();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(4, 4, true)]
    [InlineData(8, 4, true)]
    [InlineData(16, 16, true)]             // 3 mips: 16, 8, 4
    [InlineData(32768, 4, true)]           // a long side is fine while the pixel count is not over the cap
    [InlineData(8192, 8192, true)]         // exactly MaxDecodePixels
    [InlineData(0, 4, false)]
    [InlineData(4, -4, false)]
    [InlineData(65536, 4, false)]
    [InlineData(16384, 8192, false)]       // over MaxDecodePixels
    [InlineData(6, 8, false)]
    [InlineData(2, 2, false)]
    [InlineData(24, 24, false)]            // mip 2 is 6 x 6
    [InlineData(8, 12, false)]             // mip 1 is 4 x 6
    public void CanEncode_AgreesWithImportRgba(int width, int height, bool expected)
    {
        LrleResource.CanEncode(width, height).Should().Be(expected);

        if (expected)
        {
            // A size ImportRgba accepts gets as far as the buffer length check.
            var act = () => NewEmpty().ImportRgba(new byte[1], width, height);
            act.Should().Throw<ArgumentException>().WithMessage("*length*");
        }
        else
        {
            // A refused size is refused for the size, also when the buffer has the right length.
            long bytes = (long)width * height * 4;
            var buffer = new byte[bytes is > 0 and <= 1 << 20 ? bytes : 1];
            var act = () => NewEmpty().ImportRgba(buffer, width, height);
            act.Should().Throw<ArgumentException>().Where(e => !e.Message.Contains("length"));
        }
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(65536, 4)]
    [InlineData(16384, 8192)]
    public void ImportRgba_BadSizes_AreArgumentOutOfRange(int width, int height)
    {
        var act = () => NewEmpty().ImportRgba(new byte[16], width, height);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(8, 8, 255, "*length*")]
    [InlineData(24, 24, 24 * 24 * 4, "*multiple of 4*")]
    public void ImportRgba_BadLayout_IsArgumentExceptionWithAClearMessage(int width, int height, int length, string message)
    {
        var act = () => NewEmpty().ImportRgba(new byte[length], width, height);

        act.Should().Throw<ArgumentException>().WithMessage(message);
    }

    [Theory]
    [InlineData(16384, 8192)]
    [InlineData(8192, 16384)]   // the height is what makes it too large
    public void ImportRgba_TooManyPixels_NamesBothSidesInTheMessage(int width, int height)
    {
        var act = () => NewEmpty().ImportRgba(new byte[16], width, height);

        act.Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage($"*width {width} x height {height}*{(long)width * height}*{LrleResource.MaxDecodePixels}*");
    }

    [Fact]
    public void ImportRgba_MipFilter_MatchesHandComputedValues()
    {
        // 8x8 gives 2 mips; mip 1 pixel (gx, gy) is filtered from mip 0 pixels (2gx..2gx+1, 2gy..2gy+1), listed
        // below top left, top right, bottom left, bottom right as (R, G, B, A). The rest of the image is 0.
        //
        // Group (0, 0), alphas 255, 0, 0, 0 and distinct colours: only the opaque pixel counts.
        //   sa = 255; R = (10 * 255 + 255 / 2) / 255 = (2550 + 127) / 255 = 2677 / 255 = 10 (10.498)
        //   G = (5100 + 127) / 255 = 20, B = (7650 + 127) / 255 = 30; A = (255 + 2) / 4 = 64 (64.25)
        //   (the straight box would give R = (10 + 200 + 7 + 99 + 2) / 4 = 79)
        // Group (1, 0), all alphas 0: alpha = 2 / 4 = 0, so the whole pixel is 0 (MorphMaker clears the colour of a
        //   pixel with alpha 0; the plain mean would have been 25, 35, 45).
        // Group (0, 1), alphas 1, 0, 0, 1: every channel lands on .5 and rounds up.
        //   sa = 2; R = (10 + 11 + 1) / 2 = 11 (10.5), G = (100 + 103 + 1) / 2 = 102 (101.5),
        //   B = (0 + 255 + 1) / 2 = 128 (127.5), A = (2 + 2) / 4 = 1 (0.5)
        var rgba = new byte[8 * 8 * 4];
        void Set(int x, int y, byte r, byte g, byte b, byte a)
        {
            int d = (y * 8 + x) * 4;
            (rgba[d], rgba[d + 1], rgba[d + 2], rgba[d + 3]) = (r, g, b, a);
        }
        Set(0, 0, 10, 20, 30, 255); Set(1, 0, 200, 100, 50, 0); Set(0, 1, 7, 7, 7, 0); Set(1, 1, 99, 99, 99, 0);
        Set(2, 0, 10, 20, 30, 0); Set(3, 0, 20, 30, 40, 0); Set(2, 1, 30, 40, 50, 0); Set(3, 1, 41, 50, 61, 0);
        Set(0, 2, 10, 100, 0, 1); Set(1, 2, 50, 50, 50, 0); Set(0, 3, 60, 60, 60, 0); Set(1, 3, 11, 103, 255, 1);
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 8, 8);

        var mip1 = resource.DecodeMipRgba(1);
        mip1.AsSpan(0, 4).ToArray().Should().Equal(10, 20, 30, 64);
        mip1.AsSpan(4, 4).ToArray().Should().Equal(0, 0, 0, 0);
        mip1.AsSpan(16, 4).ToArray().Should().Equal(11, 102, 128, 1);
        mip1.AsSpan(8, 4).ToArray().Should().Equal(0, 0, 0, 0);   // an all-zero group stays zero
    }

    [Fact]
    public void ImportRgba_Exactly65536Colours_AreAllInThePaletteWithNoRawCommands()
    {
        // 16384 x 4 has one mip (log2(4) - 1), so mip 0 holds all the colours: 65,536, all different, no equal
        // neighbours, so the mip is one literal. Every colour has one reference, so the palette is in value order.
        var rgba = FromStream(16384, 4, s => 0xFF000000u | (uint)s);
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 16384, 4);

        resource.Mips.Should().HaveCount(1);
        resource.Palette.Should().HaveCount(65536);
        resource.Palette.Should().Equal(Enumerable.Range(0, 65536).Select(s => 0xFF000000u | (uint)s));
        var commands = Commands(resource.Mips[0], resource.Palette);
        commands.Should().ContainSingle().Which.Kind.Should().Be(Cmd.IndexLiteral);
        commands[0].Count.Should().Be(65536);
        resource.DecodeMipRgba(0).Should().Equal(rgba);
    }

    [Fact]
    public void ImportRgba_65537Colours_LeavesTheLastByOrderOutAndStoresItsLiteralRaw()
    {
        // 16388 x 4 (one mip, 65,552 pixels): stream pixels 0 to 65,536 are 65,537 different colours, and the last
        // 15 pixels repeat colours 0 to 14, which so have 2 references. The palette keeps those 15 first, then the
        // colours with one reference by value, and has no room for the largest, 0xFF010000. The mip is one literal
        // (no equal neighbours) that holds that colour, so the whole literal is raw.
        var rgba = FromStream(16388, 4, s => 0xFF000000u | (uint)(s <= 65536 ? s : s - 65537));
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 16388, 4);

        resource.Palette.Should().HaveCount(65536);
        resource.Palette.Should().NotContain(0xFF010000u);
        resource.Palette.Take(16).Should().Equal(Enumerable.Range(0, 16).Select(s => 0xFF000000u | (uint)s));
        var commands = Commands(resource.Mips[0], resource.Palette);
        commands.Should().ContainSingle().Which.Kind.Should().Be(Cmd.RawLiteral);
        commands[0].Count.Should().Be(16388 * 4);
        resource.DecodeMipRgba(0).Should().Equal(rgba);
    }

    [Fact]
    public void ImportRgba_MoreThanAMillionColours_RanksThePaletteByCountThenValue()
    {
        // Over 2^20 colours the reference counts are found by sorting instead of in a dictionary; the palette must be
        // the same: the 65,536 most referenced colours, equal counts by value. Every third stream pixel takes one of
        // 150,000 colours (so those have 2 or 3 references in mip 0), the others are unique; the lower mips add more.
        var rgba = FromStream(1024, 1024, s => s % 3 == 0
            ? 0xFF000000u | (uint)(s / 3 % 150_000) * 7u
            : 0x80000000u | (uint)s);
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 1024, 1024);

        var references = new Dictionary<uint, int>();
        foreach (var mip in resource.Mips)
        {
            foreach (var (kind, _, colours) in Commands(mip, resource.Palette))
            {
                foreach (uint c in colours)
                    references[c] = references.GetValueOrDefault(c) + 1;
            }
        }
        references.Count.Should().BeGreaterThan(1 << 20, "the test needs the sorting path");
        var expected = references.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Take(65536).Select(p => p.Key);
        resource.Palette.Should().Equal(expected);
        resource.DecodeMipRgba(0).Should().Equal(rgba);
    }

    [Fact]
    public void ImportRgba_FullyTransparentPixels_AreStoredAs00000000InEveryMip()
    {
        // Expected values from MorphMaker LRLE.cs lines 577-582, 591-596 and 613-618 (AddColor, HasColor and
        // GetColorIndex set the colour to 0 when the alpha is 0) and from the game data: none of the 6,205 V002
        // palettes holds a colour with alpha 0 and a colour other than 0.
        var rgba = new byte[16 * 16 * 4];
        for (int p = 0; p < 16 * 16; p++)
        {
            bool transparent = p % 3 != 0;
            (rgba[p * 4], rgba[p * 4 + 1], rgba[p * 4 + 2], rgba[p * 4 + 3]) =
                ((byte)(p + 1), (byte)(p * 3), (byte)(p * 7), (byte)(transparent ? 0 : 200));
        }
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 16, 16);

        for (int level = 0; level < resource.Mips.Count; level++)
        {
            var pixels = resource.DecodeMipRgba(level);
            for (int d = 0; d < pixels.Length; d += 4)
            {
                if (pixels[d + 3] == 0)
                    pixels.AsSpan(d, 3).ToArray().Should().Equal([0, 0, 0], $"mip {level} pixel {d / 4} has alpha 0");
            }
        }
        resource.DecodeMipRgba(0).Should().Equal(ClearTransparent(rgba));
        resource.Palette.Should().NotContain(c => (c >> 24) == 0 && c != 0);
        resource.Palette.Should().Contain(0u, "the cleared pixels are one colour");
    }

    [Fact]
    public void ImportRgba_GroupWithAlphasOneZeroZeroZero_GivesAPixelOf00000000InMip1()
    {
        // The filter gives alpha (1 + 0 + 0 + 0 + 2) / 4 = 0 for the group. The colour of the one pixel with alpha 1
        // must not stay in the mip (MorphMaker clears the colour of a pixel with alpha 0, LRLE.cs lines 577-582).
        var rgba = new byte[8 * 8 * 4];
        (rgba[0], rgba[1], rgba[2], rgba[3]) = (200, 100, 50, 1);
        for (int d = 4; d < 7; d++) rgba[d] = 0xFF;   // pixel (1, 0): colour with alpha 0
        var resource = NewEmpty();

        resource.ImportRgba(rgba, 8, 8);

        resource.DecodeMipRgba(1).AsSpan(0, 4).ToArray().Should().Equal(0, 0, 0, 0);
        resource.DecodeMipRgba(0).AsSpan(0, 4).ToArray().Should().Equal(200, 100, 50, 1);
    }

    [Theory]
    [InlineData(2048, 4096, 10)]
    [InlineData(1024, 2048, 9)]
    [InlineData(2048, 1024, 9)]
    public void ImportRgba_MipCountFollowsTheGame(int width, int height, int expectedMips)
    {
        // The game has 10 mips for 2048 x 4096 (32 resources) and 9 for 1024 x 2048 and 2048 x 1024. MorphMaker
        // always writes 9 (LRLE.cs lines 728-735 and 908); this class follows the game.
        var rgba = new byte[width * height * 4];
        var resource = NewEmpty();

        resource.ImportRgba(rgba, width, height);

        resource.Mips.Should().HaveCount(expectedMips);
        new LrleResource(TestKey, resource.Data.ToArray()).Mips.Should().HaveCount(expectedMips);
    }

    [Fact]
    public void DecodeMipRgba_VersionZeroPlanarCommandWithTwoByteLengths_DecodesLikeMorphMaker()
    {
        // Built from MorphMaker's ReadMipV1 (LRLE.cs lines 118-247, op 3) and ReadEmbeddedRLE (lines 249-304):
        // op 3 with count 63 reads 252 planar bytes as sub-commands. Sub-command 1 is a literal run of 130 bytes
        // (low bit 1, count = (b0 & 0x7F) >> 1 + (b1 << 6) = 2 + 128): bytes 85 02. Sub-command 2 is a run of 122
        // zero bytes (low bits 00, count = (b0 & 0x7F) >> 2 + (b1 << 5) = 26 + 96): bytes E8 03. The planar bytes
        // are channel by channel: byte ch * 63 + p belongs to pixel p. Pixel 63 is op 0, count 1 (byte 04).
        var literal = new byte[130];
        for (int i = 0; i < literal.Length; i++) literal[i] = (byte)(i * 3 + 1);
        var mip = new List<byte> { 0xFF, 0x85, 0x02 };
        mip.AddRange(literal);
        mip.AddRange([0xE8, 0x03, 0x04]);
        var resource = new LrleResource(TestKey, Build(0, 8, 8, null, [.. mip]));

        var rgba = resource.DecodeMipRgba(0);

        var expected = new byte[8 * 8 * 4];
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int s = StreamIndex(x, y, 8);
                byte Stored(int ch) => s < 63 && ch * 63 + s < literal.Length ? literal[ch * 63 + s] : (byte)0;
                int d = (y * 8 + x) * 4;
                (expected[d], expected[d + 1], expected[d + 2], expected[d + 3]) =
                    (Stored(2), Stored(1), Stored(0), Stored(3));   // stored B, G, R, A
            }
        }
        rgba.Should().Equal(expected);
        resource.Data.ToArray().Should().Equal(Build(0, 8, 8, null, [.. mip]));
    }

    [Fact]
    public void DecodeMipRgba_V002RunWithAThreeByteLength_DecodesLikeMorphMaker()
    {
        // MorphMaker GetRepeatRunLength (LRLE.cs lines 466-477) reads a varint of up to 3 bytes. A run of 4096 pixels
        // with a 1-byte palette index is v = (4096 << 3) | 2 = 32770, which is 82 80 02 as LEB128, then index 0.
        var resource = new LrleResource(TestKey, Build(LrleResource.VersionV002, 64, 64, [0xFF336699u],
            [0x82, 0x80, 0x02, 0x00]));

        var rgba = resource.DecodeMipRgba(0);

        rgba.Length.Should().Be(64 * 64 * 4);
        for (int d = 0; d < rgba.Length; d += 4)
            rgba.AsSpan(d, 4).ToArray().Should().Equal(0x33, 0x66, 0x99, 0xFF);   // stored bytes 99 66 33 FF: B, G, R, A
    }
}
