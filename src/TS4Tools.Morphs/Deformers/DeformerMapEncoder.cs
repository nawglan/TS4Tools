// Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 137-254 (the DMap constructor from delta arrays: the
// value range, the bytes of each pixel with 0x80 for no delta, the robe channel of each line and the vertical flip)
// and 403-426 (ScanLine from pixels: an uncompressed line).
//
// Planned differences from legacy:
// - The byte of a pixel. MorphMaker computes (byte)((v + minVal) * 255.0 / deltaVal) in double (lines 233-241), and
//   its own reader gives back minVal + byte * deltaVal / 255 (ToMorphMap, lines 886-890 and 907-909). minVal is
//   negative, so the double is 255 below the byte that the reader needs: it is -255 to 0, outside the range of a
//   byte. C# does not define that cast; the x64 runtimes that MorphMaker runs on (.NET Framework 4.8 and .NET 6) and
//   .NET 10 truncate to an int and keep its low 8 bits, which adds 256 and cuts the fraction of a negative number. So
//   each byte is 1 to 2 steps (deltaVal / 255) above the right one: with a range of 0.14, a delta of -0.01 reads back
//   as -0.009059. The builder writes the byte whose value under that reading is nearest to the delta: round((v -
//   minVal) * 255 / deltaVal), within 0 to 255, so that each component reads back within half a step. A component
//   with |v| <= 0.0001 stays 0x80 (no delta), as MorphMaker writes it and as the game writes it: the range of each of
//   the 1,292 version 7 maps of the game (1.130.87.1020) is symmetric, minVal = -deltaVal / 2, so that the exact byte
//   of a zero delta is 127.5, and in each of its 1,242 maps with data 0x80 is the most common byte (69.6% of all
//   skin-tight bytes). 0x80 is the nearest byte to 0 then, half a step above it, and MorphMaker's reader gives exactly 0
//   for it. DeformerMapRules.MorphMaker keeps MorphMaker's bytes, with the cast of the x64 runtimes ((byte)(int)), so
//   that the golden tests do not depend on the runtime.
// - The range in the header. MorphMaker writes the range -0.75 and 1.5 when MinCol is not below MaxCol (lines
//   187-191), its case of a map with no data (MinCol = width, MaxCol = 0), but it computes the bytes of the pixels
//   with the range of the data. For a map whose data is one column wide (MinCol = MaxCol) the header then gives the
//   game another range than the one the pixels were made with. The builder makes no map without data (it refuses
//   such input), so the port writes the range of the data in every case.
// - The robe of a line. MorphMaker compares the skin-tight and robe deltas of the whole row (lines 212-227), also
//   in the columns outside MinCol to MaxCol, which the map does not store. There both are within 0.00005 of 0 but can
//   still differ by 0.00005 or more, so that a line whose stored pixels are the same gets a robe channel of its own.
//   The port compares the columns that the line stores.

using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Morphs.Deformers;

/// <summary>Makes a <see cref="DeformerMapResource"/> from the deltas of the pixels, as TS4 MorphMaker's DMap constructor.</summary>
internal static class DeformerMapEncoder
{
    /// <summary>The byte of a pixel component with no delta.</summary>
    internal const byte NoDelta = 0x80;

    /// <summary>
    /// The map of version 7. <paramref name="skinDeltas"/> and <paramref name="robeDeltas"/> are [row][column];
    /// <paramref name="robeDeltas"/> is read only when <paramref name="robeChannel"/> is
    /// <see cref="RobeChannel.Present"/>. The columns and rows are those that hold data, before the flip.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 137-254, with verticalFlip true (MakeDMAP.cs lines
    // 547-552).
    internal static DeformerMapResource Encode(
        ResourceKey key, Species species, AgeGenderFlags ageGender, Physiques physique, RobeChannel robeChannel,
        ShapeOrNormals shapeOrNormals, uint minCol, uint maxCol, uint minRow, uint maxRow,
        Vector3[][] skinDeltas, Vector3[][]? robeDeltas, DeformerMapRules rules = DeformerMapRules.Fixed)
    {
        bool robePresent = robeChannel == RobeChannel.Present;
        var map = new DeformerMapResource(key, ReadOnlyMemory<byte>.Empty)
        {
            Version = 7,
            Height = (uint)skinDeltas.Length,
            DoubledWidth = (uint)(skinDeltas[0].Length * 2),
            AgeGender = ageGender,
            Species = species,
            Physique = physique,
            IsShapeOrNormals = shapeOrNormals,
            MinCol = minCol,
            MaxCol = maxCol,
            MinRow = minRow,
            MaxRow = maxRow,
            HasRobeChannel = robeChannel,
        };

        float minVal = float.MaxValue;
        float maxVal = float.MinValue;
        bool finite = true;
        for (uint h = minRow; h <= maxRow; h++)
        {
            for (uint w = minCol; w <= maxCol; w++)
            {
                Extend(skinDeltas[h][w], ref minVal, ref maxVal);
                finite &= IsFinite(skinDeltas[h][w]);
                if (robePresent)
                {
                    Extend(robeDeltas![h][w], ref minVal, ref maxVal);
                    finite &= IsFinite(robeDeltas[h][w]);
                }
            }
        }

        float tmp = Math.Max(Math.Abs(minVal), Math.Abs(maxVal)) + 0.05f;
        minVal = -tmp;
        float deltaVal = Math.Abs(minVal) * 2.0f;

        // Planned difference from legacy: MorphMaker writes the map with any range (DMAP.cs lines 207-214). The
        // range is twice the largest delta, so it is infinite for a delta that is finite and larger than half of
        // what a float holds, and then no byte of the map decodes to a number. A delta that is no number becomes a
        // byte like any other. This is the one place that every delta of a map and its range pass, whatever made
        // them (a difference of the meshes, the pairing of the normals, the weights of the sampler), so the refusal
        // is here. DeltaMesh refuses a difference that is not finite earlier, with the vertex in the message.
        if (!finite || !float.IsFinite(deltaVal))
        {
            string kind = shapeOrNormals == ShapeOrNormals.Shape ? "positions" : "normals";
            throw new MorphBuildException(MessageText.Format(
                $"The base and morph meshes differ too much in their {kind} for a map: a difference is not a finite number, or it is larger than 1.7e38, half of the largest value that the map holds. Correct the {kind} of the meshes."));
        }
        map.SkintightMinVal = minVal;
        map.SkintightDelta = deltaVal;
        if (robePresent)
        {
            map.RobeMinVal = minVal;
            map.RobeDelta = deltaVal;
        }

        int width = (int)(maxCol - minCol + 1);
        var lines = new List<ScanLine>((int)(maxRow - minRow + 1));
        for (uint r = minRow; r < maxRow + 1; r++)
        {
            var robeDataLine = robeChannel;
            if (robePresent)
            {
                // The stored columns are compared (see the planned difference), with the tolerance of MorphMaker's
                // Vector3 "==" (Enumerable.SequenceEqual calls IEquatable<Vector3>.Equals, Geometry.cs lines 171-174).
                var skinRow = skinDeltas[r].AsSpan((int)minCol, width);
                var robeRow = robeDeltas![r].AsSpan((int)minCol, width);
                if (RowsEqual(skinRow, robeRow))
                {
                    robeDataLine = RobeChannel.IsCopy;
                    if (AllAlmostZero(robeRow))
                        robeDataLine = RobeChannel.Dropped;
                }
            }

            var pixels = new byte[width * (robeDataLine == RobeChannel.Present ? 6 : 3)];
            int o = 0;
            for (uint c = minCol; c < maxCol + 1; c++)
            {
                o = AddPixel(pixels, o, skinDeltas[r][c], minVal, deltaVal, rules);
                if (robeDataLine == RobeChannel.Present)
                    o = AddPixel(pixels, o, robeDeltas![r][c], minVal, deltaVal, rules);
            }

            lines.Add(new ScanLine { RobeChannel = robeDataLine, UncompressedPixels = pixels });
        }

        // The flip turns the rows upside down: the first row of the map is the last row of the texture space.
        lines.Reverse();
        uint rows = map.MaxRow - map.MinRow;
        map.MinRow = map.Height - map.MaxRow - 1;
        map.MaxRow = map.MinRow + rows;
        map.ScanLines = lines;
        return map;
    }

    /// <summary>
    /// The byte of one pixel component (DMAP.cs lines 233-241): with <see cref="DeformerMapRules.Fixed"/> the byte whose
    /// value minVal + byte * deltaVal / 255 is nearest to <paramref name="v"/>, with
    /// <see cref="DeformerMapRules.MorphMaker"/> the byte of MorphMaker. See the planned difference above.
    /// </summary>
    internal static byte Quantize(float v, float minVal, float deltaVal, DeformerMapRules rules = DeformerMapRules.Fixed)
    {
        if (!(Math.Abs(v) > .0001f))
            return NoDelta;
        if (rules == DeformerMapRules.MorphMaker)
        {
            double scaled = (((double)v + minVal) * 255.0d) / deltaVal;
            return unchecked((byte)(int)scaled);
        }

        // The range holds every delta of the map with a margin of 0.05, so the clamp only guards the cast. Of two bytes
        // at the same distance either is as near; Math.Round takes the even one.
        double exact = ((double)v - minVal) * 255.0d / deltaVal;
        return (byte)Math.Clamp(Math.Round(exact), 0d, 255d);
    }

    private static int AddPixel(byte[] pixels, int o, Vector3 v, float minVal, float deltaVal, DeformerMapRules rules)
    {
        pixels[o] = Quantize(v.X, minVal, deltaVal, rules);
        pixels[o + 1] = Quantize(v.Y, minVal, deltaVal, rules);
        pixels[o + 2] = Quantize(v.Z, minVal, deltaVal, rules);
        return o + 3;
    }

    private static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static void Extend(Vector3 v, ref float minVal, ref float maxVal)
    {
        if (v.X < minVal) minVal = v.X;
        if (v.Y < minVal) minVal = v.Y;
        if (v.Z < minVal) minVal = v.Z;
        if (v.X > maxVal) maxVal = v.X;
        if (v.Y > maxVal) maxVal = v.Y;
        if (v.Z > maxVal) maxVal = v.Z;
    }

    private static bool RowsEqual(ReadOnlySpan<Vector3> a, ReadOnlySpan<Vector3> b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (!DeltaMesh.AlmostEqual(a[i], b[i]))
                return false;
        }

        return true;
    }

    private static bool AllAlmostZero(ReadOnlySpan<Vector3> row)
    {
        foreach (var v in row)
        {
            if (!DeltaMesh.IsAlmostZero(v))
                return false;
        }

        return true;
    }
}
