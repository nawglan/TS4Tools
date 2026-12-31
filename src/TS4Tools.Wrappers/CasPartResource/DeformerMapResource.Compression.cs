// Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 697-802 (Compress), 629-695 (Uncompress) and 517-581
// (the decoder of a compressed line in ToBitMap, which Uncompress repeats). s4pi has no compression (its writer stores
// the lines as it read them, legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines
// 249-267) and the same decoder in ToBitMap (lines 353-416).

namespace TS4Tools.Wrappers.CasPartResource;

public sealed partial class DeformerMapResource
{
    /// <summary>The pixel value that stands for "no delta" in a 3-byte pixel layer.</summary>
    private const byte NoDeltaPixel = 0x80;

    /// <summary>The longest run of a compressed line: its length is one byte.</summary>
    private const int MaxRunLength = byte.MaxValue;

    /// <summary>
    /// Compresses each uncompressed scan line whose compressed form is shorter, as TS4 MorphMaker does when it saves a
    /// map that it made with "Compress" set.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A port of TS4 MorphMaker's <c>DMap.Compress</c> (legacy_references/TS4MorphMaker/src/DMAP.cs lines 697-802). For
    /// each uncompressed line (not empty, not compressed, <see cref="ScanLine.OtherFlag"/> 0):
    /// </para>
    /// <list type="bullet">
    /// <item>A line whose bytes are all 0x80 (no delta) becomes an empty line (<see cref="ScanLine.IsEmpty"/>), in a map
    /// of version 7 or 9 with 3 bytes per layer only.</item>
    /// <item>Any other line becomes a run-length line: a run is a pixel and the number of pixels (1 to 255) that repeat
    /// it, and the index table names the run that holds a pixel for every few pixels, in MorphMaker's layout. The line
    /// keeps its <see cref="ScanLine.RobeChannel"/>. The new line replaces the old one only when it has at most 255
    /// index entries and its stored size (<see cref="ScanLine.ScanLineDataSize"/>) is smaller than the stored size of
    /// the old line, so a line with many changes stays uncompressed.</item>
    /// </list>
    /// <para>
    /// Planned differences from legacy (TS4 MorphMaker, the reference for this method):
    /// </para>
    /// <list type="bullet">
    /// <item>A pixel has <see cref="BytesPerLayer"/> bytes in each layer, where MorphMaker takes 3. The game's version 9
    /// maps with 4 bytes per layer have compressed lines whose runs hold 4-byte layers (see
    /// <see cref="ScanLine.RleArrayOfPixels"/>), so the runs follow the map. For every other map the result is the
    /// same.</item>
    /// <item>MorphMaker makes an empty line in any map, but it compresses only the version 7 maps that it makes (DMAP.cs
    /// line 141, MakeDMAP.cs lines 416-422). The game has empty lines only in maps of version 7 and 9, and 0x80 means no
    /// delta only in a 3-byte layer (<see cref="DeformerMapImageConverter"/>). So in a map of another version or with
    /// another layer size, a line of 0x80 becomes a run-length line, not an empty line: this method puts a map into no
    /// form that neither the game nor MorphMaker has (DECISIONS.md D-0026).</item>
    /// <item>MorphMaker does nothing when <see cref="MaxCol"/> is 0 (line 699), its test for a map with no data, which is
    /// also true for a map whose only column is 0. This method compresses such a map too.</item>
    /// <item>MorphMaker keeps the compressed line when its stored size is below the number of pixel bytes plus 5 (line
    /// 799), that is when it is not larger than the old line (4 bytes and the pixels): a compressed line of the same
    /// size replaces it, which gains nothing and makes the reader decode the runs. This method keeps it only when it is
    /// smaller. The game does the same: each of the 198,831 compressed lines of the game maps with 3 bytes per layer
    /// (version 1.130.87.1020) is at least 24 bytes smaller than its pixels uncompressed would be.</item>
    /// <item>MorphMaker throws an <see cref="IndexOutOfRangeException"/> or reads the wrong bytes when an uncompressed
    /// line does not hold the pixels of the width. This method checks every line before it changes any, and refuses
    /// such a map with an <see cref="InvalidOperationException"/>, so that the map is left as it was.</item>
    /// </list>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <see cref="ScanLines"/> or one of its lines is null, <see cref="MaxCol"/> is below <see cref="MinCol"/> or the
    /// width is above 8,192, or an uncompressed line does not hold width x layers x <see cref="BytesPerLayer"/> bytes.
    /// The map does not change then.
    /// </exception>
    public void Compress()
    {
        var lines = LinesToProcess(nameof(Compress), l => !l.IsEmpty && !l.IsCompressed && l.OtherFlag == 0);
        if (lines.Count == 0)
            return;

        int width = CheckedWidth(nameof(Compress));
        int bytesPerLayer = BytesPerLayer;
        foreach (int i in lines)
        {
            var line = ScanLines[i];
            long expected = (long)width * LayerCount(line) * bytesPerLayer;
            if (line.UncompressedPixels.Length != expected)
                throw new InvalidOperationException(
                    $"DMAP scan line {i}: UncompressedPixels holds {line.UncompressedPixels.Length} bytes but the line needs {expected} ({width} pixels x {LayerCount(line)} x {bytesPerLayer} bytes per layer), so the map cannot be compressed.");
        }

        // An empty line only where the game has empty lines and 0x80 means no delta (see the remarks).
        bool makeEmptyLines = bytesPerLayer == 3 && Version is VersionRanges or VersionLayerBytes;
        foreach (int i in lines)
        {
            var compressed = CompressLine(ScanLines[i], width, bytesPerLayer, makeEmptyLines);
            if (compressed is not null)
                ScanLines[i] = compressed;
        }
    }

    /// <summary>
    /// Gives each compressed scan line its pixels as an uncompressed line, and each empty line a line of 0x80 (no
    /// delta), as TS4 MorphMaker's <c>DMap.Uncompress</c> does.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A port of legacy_references/TS4MorphMaker/src/DMAP.cs lines 629-695. A compressed line becomes an uncompressed
    /// line with the same <see cref="ScanLine.RobeChannel"/> and the pixels that its runs give: the decoder of
    /// MorphMaker and s4pi (the index table gives the run where the search for a pixel starts). An empty line becomes
    /// an uncompressed line of 0x80 with the robe channel <see cref="RobeChannel.Dropped"/>, which gives the same image
    /// (<see cref="DeformerMapImageConverter.ToImage"/>). A line with <see cref="ScanLine.OtherFlag"/> does not change,
    /// as in MorphMaker.
    /// </para>
    /// <para>
    /// Planned differences from legacy: a pixel has <see cref="BytesPerLayer"/> bytes in each layer, where MorphMaker
    /// takes 3 (see <see cref="Compress"/>). An empty line of a map with another layer size than 3 stays empty, because
    /// what no delta is in such a layer is not known. MorphMaker gives the new line of an empty line the stored size 3
    /// (DMAP.cs line 691), so its writer stores a line that no reader reads; here the size comes from the pixels
    /// (<see cref="ScanLine.ScanLineDataSize"/>). MorphMaker does nothing when <see cref="MaxCol"/> is 0 (line 631), and
    /// it throws an <see cref="IndexOutOfRangeException"/> or a <see cref="DivideByZeroException"/> for a damaged
    /// compressed line. This method decodes every line before it changes any.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// <see cref="ScanLines"/> or one of its lines is null, or <see cref="MaxCol"/> is below <see cref="MinCol"/> or the
    /// width is above 8,192. The map does not change then.
    /// </exception>
    /// <exception cref="InvalidDataException">
    /// A compressed line cannot be decoded: its index table or its runs do not fit the width. The map does not change
    /// then.
    /// </exception>
    public void Uncompress()
    {
        int bytesPerLayer = BytesPerLayer;
        var lines = LinesToProcess(nameof(Uncompress), l => l.IsCompressed && !l.IsEmpty && l.OtherFlag == 0
                                                            || l.IsEmpty && bytesPerLayer == 3);
        if (lines.Count == 0)
            return;

        int width = CheckedWidth(nameof(Uncompress));
        var pixels = new byte[lines.Count][];
        for (int k = 0; k < lines.Count; k++)
        {
            var line = ScanLines[lines[k]];
            if (line.IsEmpty)
            {
                pixels[k] = new byte[width * 3];
                pixels[k].AsSpan().Fill(NoDeltaPixel);
            }
            else
            {
                pixels[k] = DecodeRunLengthLine(line, width, LayerCount(line) * bytesPerLayer, lines[k]);
            }
        }

        for (int k = 0; k < lines.Count; k++)
        {
            var line = ScanLines[lines[k]];
            ScanLines[lines[k]] = new ScanLine
            {
                RobeChannel = line.IsEmpty ? RobeChannel.Dropped : line.RobeChannel,
                UncompressedPixels = pixels[k],
                Width = width,
            };
        }
    }

    // The indices of the lines that the method changes, after a check that the list and its lines are not null.
    private List<int> LinesToProcess(string method, Func<ScanLine, bool> select)
    {
        if (ScanLines is null)
            throw new InvalidOperationException($"DMAP ScanLines is null, so {method} has no lines. Set it to a list of scan lines.");
        var lines = new List<int>();
        for (int i = 0; i < ScanLines.Count; i++)
        {
            var line = ScanLines[i]
                ?? throw new InvalidOperationException($"DMAP scan line {i} is null, so {method} cannot run. Remove it or set a scan line.");
            if (select(line))
                lines.Add(i);
        }

        return lines;
    }

    // The width of a line in pixels, MaxCol - MinCol + 1, with the column rules of the reader and the writer.
    private int CheckedWidth(string method)
    {
        long width = (long)MaxCol - MinCol + 1;
        if (MaxCol < MinCol)
            throw new InvalidOperationException(
                $"DMAP MaxCol {MaxCol} is below MinCol {MinCol}, so {method} has no width. Set MaxCol to MinCol or higher.");
        if (width > MaxWidth)
            throw new InvalidOperationException(
                $"DMAP MinCol {MinCol} to MaxCol {MaxCol} gives a width of {width}, above the {MaxWidth} that the file can hold, so {method} cannot run. Lower MaxCol.");
        return (int)width;
    }

    // Two layers (skin-tight and robe) when the robe of the line is present, else one.
    private static int LayerCount(ScanLine line) => line.RobeChannel == RobeChannel.Present ? 2 : 1;

    // Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 716-799, one line. Returns null to keep the line
    // uncompressed (line 799).
    private static ScanLine? CompressLine(ScanLine line, int width, int bytesPerLayer, bool makeEmptyLine)
    {
        byte[] uncompressed = line.UncompressedPixels;
        if (makeEmptyLine && !uncompressed.AsSpan().ContainsAnyExcept(NoDeltaPixel))
            return new ScanLine { IsEmpty = true, RobeChannel = RobeChannel.Dropped, Width = width };

        int pixelSize = LayerCount(line) * bytesPerLayer;
        var compressed = new List<byte>();
        var pixelIndexes = new List<ushort>();
        var dataIndexes = new List<ushort>();
        var current = uncompressed.AsSpan(0, pixelSize);
        int runStart = 0;
        int runSize = 0;
        for (int j = 0; j < width; j++)
        {
            var pixel = uncompressed.AsSpan(j * pixelSize, pixelSize);
            if (current.SequenceEqual(pixel) && runSize < MaxRunLength)
            {
                runSize++;
                continue;
            }

            AddRun(compressed, pixelIndexes, dataIndexes, runStart, runSize, current, pixelSize);
            runStart = j;
            runSize = 1;
            current = pixel;
        }

        AddRun(compressed, pixelIndexes, dataIndexes, runStart, runSize, current, pixelSize);

        // MorphMaker repeats the last entry, and then gives entry s the run of entry s - 1 when its run starts after
        // pixel s * (width / count) (lines 779-790). A reader searches from the entry of pixel j / (1 + width /
        // (count - 1)), which so always starts at or before pixel j.
        pixelIndexes.Add(pixelIndexes[^1]);
        dataIndexes.Add(dataIndexes[^1]);
        int step = width / pixelIndexes.Count;
        for (int s = 1; s < pixelIndexes.Count; s++)
        {
            if (pixelIndexes[s] > s * step)
            {
                pixelIndexes[s] = pixelIndexes[s - 1];
                dataIndexes[s] = dataIndexes[s - 1];
            }
        }

        // The index count is one byte, and the stored size of the new line (4 header bytes, the count, 4 bytes for
        // each entry and the runs) must be below the stored size of the old line (4 header bytes and the pixels).
        // MorphMaker compares it with the pixel count plus 5 (line 799), which also keeps a line of the same size (see
        // the remarks of Compress).
        if (pixelIndexes.Count > byte.MaxValue
            || (pixelIndexes.Count * 4) + compressed.Count + 5 >= uncompressed.Length + 4)
            return null;

        return new ScanLine
        {
            IsCompressed = true,
            RobeChannel = line.RobeChannel,
            NumIndexes = (byte)pixelIndexes.Count,
            PixelPosIndexes = [.. pixelIndexes],
            DataPosIndexes = [.. dataIndexes],
            RleArrayOfPixels = [.. compressed],
            Width = width,
        };
    }

    // Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 759-768 and 771-777: the entry of a run and the run.
    private static void AddRun(
        List<byte> compressed, List<ushort> pixelIndexes, List<ushort> dataIndexes, int runStart, int runSize,
        ReadOnlySpan<byte> pixel, int pixelSize)
    {
        pixelIndexes.Add((ushort)runStart);
        dataIndexes.Add((ushort)(compressed.Count / (pixelSize + 1)));
        compressed.Add((byte)runSize);
        foreach (byte b in pixel)
            compressed.Add(b);
    }

    /// <summary>
    /// The pixels of a compressed line, <paramref name="width"/> x <paramref name="pixelSize"/> bytes. The decoder of
    /// TS4 MorphMaker and s4pi, with a check of every index and offset.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 653-676, and legacy_references/Sims4Tools/s4pi
    /// Wrappers/CASPartResource/DeformerMapResource.cs lines 353-416. Planned difference from legacy: both throw an
    /// <see cref="IndexOutOfRangeException"/> or a <see cref="DivideByZeroException"/> for a damaged line; this decoder
    /// throws an <see cref="InvalidDataException"/> that names the line.
    /// </remarks>
    /// <exception cref="InvalidDataException">The index table or the runs do not fit the width.</exception>
    internal static byte[] DecodeRunLengthLine(ScanLine scan, int width, int pixelSize, int row)
    {
        if (scan.NumIndexes < 2 || scan.PixelPosIndexes.Length < scan.NumIndexes || scan.DataPosIndexes.Length < scan.NumIndexes)
            throw new InvalidDataException($"Scan line {row} has an invalid index table.");

        var rle = scan.RleArrayOfPixels;
        var pixels = new byte[width * pixelSize];
        // Increment for indexing in pixel space (1 entry was added for the remainder of the division).
        uint step = 1U + (uint)(width / (scan.NumIndexes - 1));
        for (int j = 0; j < width; j++)
        {
            uint idx = (uint)j / step;
            if (idx >= scan.NumIndexes)
                throw new InvalidDataException($"Scan line {row} index out of range.");

            uint pixelPosX = scan.PixelPosIndexes[idx];
            uint dataPos = (uint)scan.DataPosIndexes[idx] * (uint)(pixelSize + 1); // +1 for the run length byte
            if (dataPos >= rle.Length)
                throw new InvalidDataException($"Scan line {row} data position out of range.");

            uint runLength = rle[dataPos];

            // Unwind runs until the run covering pixel j is found.
            while (j >= pixelPosX + runLength)
            {
                pixelPosX += runLength;
                dataPos += (uint)(1 + pixelSize);
                if (dataPos >= rle.Length)
                    throw new InvalidDataException($"Scan line {row} run data is truncated.");
                runLength = rle[dataPos];
            }

            uint pixelStart = dataPos + 1;
            if (pixelStart + (uint)pixelSize > rle.Length)
                throw new InvalidDataException($"Scan line {row} pixel data is truncated.");

            rle.AsSpan((int)pixelStart, pixelSize).CopyTo(pixels.AsSpan(j * pixelSize));
        }

        return pixels;
    }
}
