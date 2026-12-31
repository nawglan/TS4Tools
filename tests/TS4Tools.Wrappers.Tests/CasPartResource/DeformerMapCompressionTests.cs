// Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 697-802 (Compress) and 629-695 (Uncompress). The
// expected bytes are worked out by hand from those lines (see each test).

using AwesomeAssertions;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

public class DeformerMapCompressionTests
{
    private static readonly ResourceKey TestKey = new(DeformerMapResource.TypeId, 0, 0);

    private static readonly byte[] PixelA = [1, 2, 3];
    private static readonly byte[] PixelB = [4, 5, 6];

    // A map of one or more lines of the given width, version 7 unless changed.
    private static DeformerMapResource Map(int width, params ScanLine[] lines)
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty)
        {
            DoubledWidth = (uint)(width * 2),
            Height = (uint)lines.Length,
            MinCol = 0,
            MaxCol = (uint)(width - 1),
            MinRow = 0,
            MaxRow = (uint)(lines.Length - 1),
            HasRobeChannel = RobeChannel.Dropped,
        };
        map.ScanLines.AddRange(lines);
        return map;
    }

    private static ScanLine Line(RobeChannel robe, params byte[][] pixels) =>
        new() { RobeChannel = robe, UncompressedPixels = [.. pixels.SelectMany(p => p)] };

    private static byte[][] Repeat(byte[] pixel, int count) => [.. Enumerable.Repeat(pixel, count)];

    private static byte[] NoDelta(int count) => [.. Enumerable.Repeat((byte)0x80, count)];

    [Fact]
    public void Compress_TwoRuns_GivesTheRunsAndTheIndexTableOfMorphMaker()
    {
        // 10 pixels A and 10 pixels B: runs (10, A) and (10, B) at pixels 0 and 10 (lines 746-777). The last entry is
        // repeated: pixels 0, 10, 10, runs 0, 1, 1. step = 20 / 3 = 6; entry 1 starts at pixel 10 > 1 * 6, so it
        // takes entry 0; entry 2 starts at 10, not > 12, and stays (lines 779-790). Size 3 * 4 + 8 + 5 = 25, less
        // than the 4 + 60 of the old line.
        var map = Map(20, Line(RobeChannel.Dropped, [.. Repeat(PixelA, 10), .. Repeat(PixelB, 10)]));

        map.Compress();

        var line = map.ScanLines[0];
        line.IsCompressed.Should().BeTrue();
        line.RobeChannel.Should().Be(RobeChannel.Dropped);
        line.NumIndexes.Should().Be(3);
        line.PixelPosIndexes.Should().Equal(0, 0, 10);
        line.DataPosIndexes.Should().Equal(0, 0, 1);
        line.RleArrayOfPixels.Should().Equal(10, 1, 2, 3, 10, 4, 5, 6);
        line.ScanLineDataSize.Should().Be(25);
    }

    [Fact]
    public void Compress_ARunOfMoreThan255Pixels_IsSplit()
    {
        // 300 pixels A: a run of 255 (runSize < 255, line 753) and a run of 45, at pixels 0 and 255.
        var map = Map(300, Line(RobeChannel.Dropped, Repeat(PixelA, 300)));

        map.Compress();

        var line = map.ScanLines[0];
        line.RleArrayOfPixels.Should().Equal(255, 1, 2, 3, 45, 1, 2, 3);
        // pixels 0, 255, 255; step = 300 / 3 = 100: entry 1 (255 > 100) takes entry 0, entry 2 (255 > 200) too.
        line.PixelPosIndexes.Should().Equal(0, 0, 0);
        line.DataPosIndexes.Should().Equal(0, 0, 0);
    }

    [Fact]
    public void Compress_ARobeLine_KeepsTheRobeAndRunsOfSixBytes()
    {
        byte[] pixel = [1, 2, 3, 7, 8, 9];
        var map = Map(10, Line(RobeChannel.Present, Repeat(pixel, 10)));
        map.HasRobeChannel = RobeChannel.Present;

        map.Compress();

        var line = map.ScanLines[0];
        line.IsCompressed.Should().BeTrue();
        line.RobeChannel.Should().Be(RobeChannel.Present);
        line.RleArrayOfPixels.Should().Equal(10, 1, 2, 3, 7, 8, 9);
    }

    [Fact]
    public void Compress_ALineThatGrows_StaysUncompressed()
    {
        // 6 pixels A, B, A, B, A, B: 6 runs, 7 entries: 7 * 4 + 24 + 5 = 57, not below the 4 + 18 of the old line.
        var line = Line(RobeChannel.Dropped, PixelA, PixelB, PixelA, PixelB, PixelA, PixelB);
        var map = Map(6, line);

        map.Compress();

        map.ScanLines[0].Should().BeSameAs(line);
        map.ScanLines[0].IsCompressed.Should().BeFalse();
    }

    [Theory]
    // Two runs give 3 index entries: a stored size of 5 + 3 * 4 + 2 * 4 = 25. The old line stores 4 + 3 * width bytes.
    [InlineData(7, false)] // 25, the same size: MorphMaker keeps the compressed line (25 < 21 + 5, line 799)
    [InlineData(8, true)]  // 25 < 28
    public void Compress_PlannedDifference_ALineOfTheSameSizeStaysUncompressed(int width, bool compressed)
    {
        var line = Line(RobeChannel.Dropped, [.. Repeat(PixelA, 4), .. Repeat(PixelB, width - 4)]);
        var map = Map(width, line);

        map.Compress();

        map.ScanLines[0].IsCompressed.Should().Be(compressed);
        if (compressed)
            map.ScanLines[0].ScanLineDataSize.Should().Be(25);
        else
            map.ScanLines[0].Should().BeSameAs(line);
    }

    // Runs of 3 pixels: each run saves 9 - 4 - 4 = 1 byte (the pixels, less the run and its index entry), so a line of
    // more than 9 runs is smaller compressed, and only the count of index entries decides here. The count is one byte
    // (DMAP.cs line 799): 254 runs give 255 entries, the most.
    private static DeformerMapResource RunsOfThree(int runs)
    {
        var pixels = new List<byte[]>();
        for (int i = 0; i < runs; i++)
        {
            byte[] p = [(byte)i, (byte)(i >> 8), 9];
            pixels.Add(p);
            pixels.Add(p);
            pixels.Add(p);
        }

        return Map(runs * 3, Line(RobeChannel.Dropped, [.. pixels]));
    }

    [Fact]
    public void Compress_ByteMaxIndexEntries_IsCompressed()
    {
        var map = RunsOfThree(254);
        byte[] plain = [.. map.ScanLines[0].UncompressedPixels];

        map.Compress();

        var line = map.ScanLines[0];
        line.IsCompressed.Should().BeTrue();
        line.NumIndexes.Should().Be(255);
        var parsed = new DeformerMapResource(map.Key, map.Data);
        parsed.ScanLines[0].NumIndexes.Should().Be(255);
        parsed.Uncompress();
        parsed.ScanLines[0].UncompressedPixels.Should().Equal(plain);
    }

    [Fact]
    public void Compress_AboveByteMaxIndexEntries_StaysUncompressed()
    {
        // 255 runs give 256 entries. The compressed line would be smaller (256 * 4 + 255 * 4 + 5 = 2049 bytes, where
        // the plain line has 2295 + 4), so the size rule does not keep this line plain: only the entry count does.
        var map = RunsOfThree(255);

        map.Compress();

        map.ScanLines[0].IsCompressed.Should().BeFalse();
        _ = new DeformerMapResource(map.Key, map.Data);
    }

    [Theory]
    [InlineData(7u, (byte)3, true)]
    [InlineData(9u, (byte)3, true)]
    [InlineData(5u, (byte)3, false)]
    [InlineData(9u, (byte)4, false)]
    public void Compress_ALineOfNoDelta_IsEmptyOnlyInVersion7Or9With3BytesPerLayer(uint version, byte bytesPerLayer, bool empty)
    {
        var map = Map(30, new ScanLine { RobeChannel = RobeChannel.Present, UncompressedPixels = NoDelta(30 * 2 * bytesPerLayer) });
        map.HasRobeChannel = RobeChannel.Present;
        map.Version = version;
        map.B1 = bytesPerLayer;
        if (version >= 9)
            map.B3 = 2;
        if (version < 7)
        {
            map.Species = Species.Invalid;
            map.SkintightMinVal = 0;
            map.SkintightDelta = 0;
        }

        map.Compress();

        var line = map.ScanLines[0];
        line.IsEmpty.Should().Be(empty);
        if (empty)
        {
            // lines 728-733: an empty line (3 bytes) with a dropped robe
            line.ScanLineDataSize.Should().Be(3);
            line.RobeChannel.Should().Be(RobeChannel.Dropped);
        }
        else
        {
            line.IsCompressed.Should().BeTrue();
            line.RobeChannel.Should().Be(RobeChannel.Present);
            line.RleArrayOfPixels.Should().Equal([30, .. NoDelta(2 * bytesPerLayer)]);
        }

        var read = new DeformerMapResource(TestKey, map.Data);
        read.ScanLines[0].IsEmpty.Should().Be(empty);
    }

    [Fact]
    public void Compress_LeavesEmptyCompressedAndOtherFlagLinesAlone()
    {
        var empty = new ScanLine { IsEmpty = true };
        var otherFlag = new ScanLine { OtherFlag = 3, RobeChannel = RobeChannel.IsCopy };
        var map = Map(20, empty, Line(RobeChannel.Dropped, [.. Repeat(PixelA, 10), .. Repeat(PixelB, 10)]), otherFlag);
        map.Compress();
        var compressed = map.ScanLines[1];

        map.Compress();

        map.ScanLines[0].Should().BeSameAs(empty);
        map.ScanLines[1].Should().BeSameAs(compressed);
        map.ScanLines[2].Should().BeSameAs(otherFlag);
    }

    [Fact]
    public void Compress_ALineOfTheWrongLength_IsRefusedAndNoLineChanges()
    {
        var good = Line(RobeChannel.Dropped, Repeat(PixelA, 20));
        var map = Map(20, good, Line(RobeChannel.Dropped, Repeat(PixelA, 19)));

        var act = map.Compress;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 1: UncompressedPixels holds 57 bytes but the line needs 60*");
        map.ScanLines[0].Should().BeSameAs(good);
    }

    [Fact]
    public void Compress_ReversedColumns_AreRefused()
    {
        var map = Map(20, Line(RobeChannel.Dropped, Repeat(PixelA, 20)));
        map.MinCol = 30;

        var act = map.Compress;

        act.Should().Throw<InvalidOperationException>().WithMessage("DMAP MaxCol 19 is below MinCol 30*");
    }

    [Fact]
    public void Compress_ANullLine_IsRefused()
    {
        var map = Map(20, Line(RobeChannel.Dropped, Repeat(PixelA, 20)));
        map.ScanLines.Add(null!);

        var act = map.Compress;

        act.Should().Throw<InvalidOperationException>().WithMessage("DMAP scan line 1 is null*");
    }

    [Fact]
    public void CompressThenUncompress_GivesBackThePixels_AlsoAfterASave()
    {
        var random = new Random(7);
        var lines = new List<ScanLine>();
        for (int row = 0; row < 40; row++)
        {
            bool robe = row % 3 == 0;
            var pixels = new List<byte>();
            int col = 0;
            while (col < 64)
            {
                // runs of 1 to 20 pixels with a few values, and some rows of no delta
                int run = Math.Min(random.Next(1, 21), 64 - col);
                byte[] p = row % 7 == 3 ? NoDelta(robe ? 6 : 3) : [.. Enumerable.Range(0, robe ? 6 : 3).Select(_ => (byte)random.Next(0, 4))];
                for (int i = 0; i < run; i++)
                    pixels.AddRange(p);
                col += run;
            }

            lines.Add(new ScanLine { RobeChannel = robe ? RobeChannel.Present : RobeChannel.IsCopy, UncompressedPixels = [.. pixels] });
        }

        var map = Map(64, [.. lines]);
        map.HasRobeChannel = RobeChannel.Present;
        var skin = DeformerMapImageConverter.ToImage(map, DeformerMapImageType.Skin)!.Pixels;
        var robeImage = DeformerMapImageConverter.ToImage(map, DeformerMapImageType.Robe)!.Pixels;

        map.Compress();
        map.ScanLines.Should().Contain(l => l.IsCompressed).And.Contain(l => l.IsEmpty);
        var read = new DeformerMapResource(TestKey, map.Data);
        read.Uncompress();

        read.ScanLines.Should().OnlyContain(l => !l.IsCompressed && !l.IsEmpty);
        DeformerMapImageConverter.ToImage(read, DeformerMapImageType.Skin)!.Pixels.Should().Equal(skin);
        DeformerMapImageConverter.ToImage(read, DeformerMapImageType.Robe)!.Pixels.Should().Equal(robeImage);
        for (int row = 0; row < lines.Count; row++)
        {
            if (!lines[row].UncompressedPixels.AsSpan().ContainsAnyExcept((byte)0x80))
                continue; // an empty line comes back as 0x80 with a dropped robe
            read.ScanLines[row].RobeChannel.Should().Be(lines[row].RobeChannel);
            read.ScanLines[row].UncompressedPixels.Should().Equal(lines[row].UncompressedPixels);
        }
    }

    [Fact]
    public void Uncompress_AnEmptyLine_GivesNoDeltaWithADroppedRobe()
    {
        var map = Map(5, new ScanLine { IsEmpty = true });

        map.Uncompress();

        var line = map.ScanLines[0];
        line.IsEmpty.Should().BeFalse();
        line.IsCompressed.Should().BeFalse();
        line.RobeChannel.Should().Be(RobeChannel.Dropped);
        line.UncompressedPixels.Should().Equal(NoDelta(15));
        // MorphMaker stores the size 3 here (line 691); the size comes from the pixels.
        line.ScanLineDataSize.Should().Be(19);
        new DeformerMapResource(TestKey, map.Data).ScanLines[0].UncompressedPixels.Should().Equal(NoDelta(15));
    }

    [Fact]
    public void Uncompress_AnEmptyLineOfAMapWith4BytesPerLayer_StaysEmpty()
    {
        var empty = new ScanLine { IsEmpty = true };
        var map = Map(5, empty);
        map.Version = 9;
        map.B1 = 4;
        map.B3 = 2;

        map.Uncompress();

        map.ScanLines[0].Should().BeSameAs(empty);
    }

    [Fact]
    public void Uncompress_RunsOf4BytePixels_InAVersion9Map()
    {
        byte[] p = [1, 2, 3, 4];
        byte[] q = [5, 6, 7, 8];
        var map = Map(20, new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [.. Repeat(p, 12).SelectMany(x => x), .. Repeat(q, 8).SelectMany(x => x)] });
        map.Version = 9;
        map.B1 = 4;
        map.B3 = 2;
        var before = map.ScanLines[0].UncompressedPixels;

        map.Compress();
        map.ScanLines[0].RleArrayOfPixels.Should().Equal(12, 1, 2, 3, 4, 8, 5, 6, 7, 8);
        map.Uncompress();

        map.ScanLines[0].UncompressedPixels.Should().Equal(before);
    }

    [Fact]
    public void Uncompress_ADamagedLine_IsRefusedAndNoLineChanges()
    {
        var map = Map(20, new ScanLine { IsEmpty = true }, Line(RobeChannel.Dropped, [.. Repeat(PixelA, 10), .. Repeat(PixelB, 10)]));
        map.Compress();
        map.ScanLines[1].RleArrayOfPixels = [10, 1, 2, 3]; // the second run is missing
        var empty = map.ScanLines[0];

        var act = map.Uncompress;

        act.Should().Throw<InvalidDataException>().WithMessage("Scan line 1 run data is truncated.");
        map.ScanLines[0].Should().BeSameAs(empty);
        map.ScanLines[1].IsCompressed.Should().BeTrue();
    }

    [Fact]
    public void Uncompress_AnIndexTableOfOneEntry_IsRefused()
    {
        var map = Map(4, new ScanLine
        {
            IsCompressed = true,
            NumIndexes = 1,
            PixelPosIndexes = [0],
            DataPosIndexes = [0],
            RleArrayOfPixels = [4, 1, 2, 3],
        });

        var act = map.Uncompress;

        act.Should().Throw<InvalidDataException>().WithMessage("Scan line 0 has an invalid index table.");
    }
}
