// Source: legacy_references/TS4MorphMaker/src/DMAP.cs lines 137-254 (the DMap constructor from delta arrays: the
// value range, the bytes of each pixel with 0x80 for no delta, the robe channel of each line and the vertical flip)
// and 403-426 (ScanLine from pixels: an uncompressed line).
//
// Planned differences from legacy:
// - The byte of a pixel. MorphMaker computes (byte)((v + minVal) * 255.0 / deltaVal) in double. minVal is minus the
//   largest absolute value minus 0.05, so the double is always negative (-255 to 0), outside the range of a byte.
//   C# does not define the result of that cast. The x64 runtimes that MorphMaker runs on (.NET Framework 4.8 and
//   .NET 6: TS4MorphMaker.csproj, TS4MorphMaker.NET.csproj) truncate to an int and keep its low 8 bits: -127.5
//   gives 129 (0x81). The port states that rule ((byte)(int)), so that its bytes do not depend on the runtime. The
//   code of MorphMaker, run on .NET 10 for the golden tests, gives the same bytes.
// - The range in the header. MorphMaker writes the range -0.75 and 1.5 when MinCol is not below MaxCol (lines
//   187-191), its case of a map with no data (MinCol = width, MaxCol = 0), but it computes the bytes of the pixels
//   with the range of the data. For a map whose data is one column wide (MinCol = MaxCol) the header then gives the
//   game another range than the one the pixels were made with. The builder makes no map without data (it refuses
//   such input), so the port writes the range of the data in every case.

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
        Vector3[][] skinDeltas, Vector3[][]? robeDeltas)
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
        for (uint h = minRow; h <= maxRow; h++)
        {
            for (uint w = minCol; w <= maxCol; w++)
            {
                Extend(skinDeltas[h][w], ref minVal, ref maxVal);
                if (robePresent)
                    Extend(robeDeltas![h][w], ref minVal, ref maxVal);
            }
        }

        float tmp = Math.Max(Math.Abs(minVal), Math.Abs(maxVal)) + 0.05f;
        minVal = -tmp;
        float deltaVal = Math.Abs(minVal) * 2.0f;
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
                // The whole row is compared, with the tolerance of MorphMaker's Vector3 "==" (Enumerable.SequenceEqual
                // calls IEquatable<Vector3>.Equals, Geometry.cs lines 171-174).
                var skinRow = skinDeltas[r];
                var robeRow = robeDeltas![r];
                if (RowsEqual(skinRow, robeRow))
                {
                    robeDataLine = RobeChannel.IsCopy;
                    if (robeRow.All(DeltaMesh.IsAlmostZero))
                        robeDataLine = RobeChannel.Dropped;
                }
            }

            var pixels = new byte[width * (robeDataLine == RobeChannel.Present ? 6 : 3)];
            int o = 0;
            for (uint c = minCol; c < maxCol + 1; c++)
            {
                o = AddPixel(pixels, o, skinDeltas[r][c], minVal, deltaVal);
                if (robeDataLine == RobeChannel.Present)
                    o = AddPixel(pixels, o, robeDeltas![r][c], minVal, deltaVal);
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

    /// <summary>The byte of one pixel component (DMAP.cs lines 233-241); see the planned difference above.</summary>
    internal static byte Quantize(float v, float minVal, float deltaVal)
    {
        if (!(Math.Abs(v) > .0001f))
            return NoDelta;
        double scaled = (((double)v + minVal) * 255.0d) / deltaVal;
        return unchecked((byte)(int)scaled);
    }

    private static int AddPixel(byte[] pixels, int o, Vector3 v, float minVal, float deltaVal)
    {
        pixels[o] = Quantize(v.X, minVal, deltaVal);
        pixels[o + 1] = Quantize(v.Y, minVal, deltaVal);
        pixels[o + 2] = Quantize(v.Z, minVal, deltaVal);
        return o + 3;
    }

    private static void Extend(Vector3 v, ref float minVal, ref float maxVal)
    {
        if (v.X < minVal) minVal = v.X;
        if (v.Y < minVal) minVal = v.Y;
        if (v.Z < minVal) minVal = v.Z;
        if (v.X > maxVal) maxVal = v.X;
        if (v.Y > maxVal) maxVal = v.Y;
        if (v.Z > maxVal) maxVal = v.Z;
    }

    private static bool RowsEqual(Vector3[] a, Vector3[] b)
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
}
