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
}
