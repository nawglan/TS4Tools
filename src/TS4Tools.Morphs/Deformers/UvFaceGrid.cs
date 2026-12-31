// Source: no legacy counterpart. TS4 MorphMaker tests every face for every pixel (legacy_references/TS4MorphMaker/src/
// MakeDMAP.cs lines 654-703, with Triangle2D.PointInUV1Triangle in Geometry.cs lines 787-799).
// Planned difference from legacy (speed): this grid gives for each pixel the faces that can pass a test of
// PointInOrNearMesh there, so that the fast sampler skips the others. The proof that it skips only faces that pass
// neither test is in the remarks of the class.

namespace TS4Tools.Morphs.Deformers;

/// <summary>
/// For each tile of 16 x 16 pixels of a map, the indices (ascending) of the faces that can pass a test of
/// <see cref="DeformerMapSampler.PointInOrNearMesh"/> at a pixel of the tile: the inside test or the near test.
/// </summary>
/// <remarks>
/// <para>
/// Both tests need each barycentric weight that <see cref="UvTriangle.PointInUV1Triangle"/> computes in float to be
/// within -0.75 to 1.75 (the inside test within -0.0001 to 1.0001). The grid keeps a face for a pixel unless it proves
/// that the weights w1 and w2 of the face cannot both be in that range there. A face that it leaves out for a pixel
/// passes neither test, and such a face changes nothing in the loop of PointInOrNearMesh, so the loop over the kept
/// faces, in the same order, gives the same result.
/// </para>
/// <para>
/// The proof. Let A = P2.Y - P3.Y, B = P3.X - P2.X, C = P3.Y - P1.Y, E = P1.X - P3.X and D the denominator, each the
/// float that the test computes (the same expression every time). For the pixel p let a = p.X - P3.X and
/// b = p.Y - P3.Y, as real numbers (p.X and p.Y are whole numbers below 2^24, so they are exact floats). The test
/// computes w1 = fl(fl(fl(A * fl(a)) + fl(B * fl(b))) / D). With u = 2^-24, the numerator differs from the exact
/// A a + B b by at most 4u (|A| + |B|) r plus 1e-43 for the subnormal range, where r = max(|a|, |b|), and the
/// division adds a relative error of u. So when w1 is within -0.75 to 1.75, the exact value
/// we1 = (A a + B b) / D is within L - e1 to H + e1, with L = -0.75 - 1e-6, H = 1.75 + 1e-6,
/// e1 = k1 r + t, k1 = 4u (|A| + |B|) / |D| and t = 1e-43 / |D|. The same holds for w2 with C, E and k2.
/// Overflow gives an infinite or NaN weight, which fails both tests anyway.
/// </para>
/// <para>
/// With det = A E - B C not 0 and s = D / det, the exact map inverts: a = s (E we1 - B we2) and
/// b = s (A we2 - C we1). So r &lt;= |s| K max(|we1|, |we2|) &lt;= |s| K (H + k r + t), with
/// K = max(|E| + |B|, |A| + |C|) and k = max(k1, k2). When rho = |s| K k is below 0.5, r &lt;= |s| K (H + t) / (1 - rho)
/// = Rmax. Then e1 &lt;= k1 Rmax + t, and the interval product of the inverse map with the two ranges of we1 and we2
/// bounds a and b, so the pixel lies in a box around P3. The bounds are computed in double and widened by a relative
/// 1e-9 and 1e-6 pixels, far more than the rounding of the double arithmetic. A face whose box holds no pixel of the
/// map is kept for no pixel. A face with D = 0 is kept for no pixel: each weight is then infinite or NaN. A face with a
/// value that is not finite, with det = 0 or with rho of 0.5 or more (a sliver of a triangle) is kept for every
/// pixel, so that the grid never has to prove anything about it.
/// </para>
/// </remarks>
internal sealed class UvFaceGrid
{
    private const int TileShift = 4;
    private const int TileSize = 1 << TileShift;

    // Roundings of the float test (see the remarks).
    private const double Unit = 1.0 / (1 << 24);
    private const double NumeratorError = 4 * Unit;
    private const double SubnormalError = 1e-43;
    private const double Low = -0.75 - 1e-6;
    private const double High = 1.75 + 1e-6;

    // Widening of the bounds that are computed in double.
    private const double RelativeMargin = 1e-9;
    private const double AbsoluteMargin = 1e-6;

    private readonly int[][] _tiles;
    private readonly int _tilesX;

    internal UvFaceGrid(List<UvTriangle> faces, int width, int height)
    {
        _tilesX = (width + TileSize - 1) >> TileShift;
        int tilesY = (height + TileSize - 1) >> TileShift;
        var lists = new List<int>?[_tilesX * tilesY];
        for (int f = 0; f < faces.Count; f++)
        {
            switch (Classify(faces[f], width, height, out int c0, out int c1, out int r0, out int r1))
            {
                case Reach.None:
                    break;
                case Reach.Everywhere:
                    for (int t = 0; t < lists.Length; t++)
                        (lists[t] ??= []).Add(f);
                    break;
                default:
                    for (int ty = r0 >> TileShift; ty <= r1 >> TileShift; ty++)
                    {
                        for (int tx = c0 >> TileShift; tx <= c1 >> TileShift; tx++)
                            (lists[(ty * _tilesX) + tx] ??= []).Add(f);
                    }

                    break;
            }
        }

        _tiles = [.. lists.Select(l => l is null ? [] : l.ToArray())];
    }

    /// <summary>Where a face can pass a test.</summary>
    internal enum Reach
    {
        /// <summary>At no pixel of the map.</summary>
        None,

        /// <summary>Within the box of pixels that <see cref="Classify"/> gives.</summary>
        Box,

        /// <summary>The grid proves nothing: the face is kept for every pixel.</summary>
        Everywhere,
    }

    /// <summary>The indices of the faces to test at a pixel, ascending.</summary>
    internal int[] Candidates(int column, int row) => _tiles[((row >> TileShift) * _tilesX) + (column >> TileShift)];

    /// <summary>
    /// The box of pixels (columns <paramref name="c0"/> to <paramref name="c1"/>, rows <paramref name="r0"/> to
    /// <paramref name="r1"/>, within the map) outside which the face passes no test (see the remarks of the class).
    /// </summary>
    internal static Reach Classify(UvTriangle face, int width, int height, out int c0, out int c1, out int r0, out int r1)
    {
        c0 = c1 = r0 = r1 = 0;
        Vector2 p1 = face.P1, p2 = face.P2, p3 = face.P3;

        // The floats of UvTriangle.PointInUV1Triangle, with the same expressions.
        float a = p2.Y - p3.Y;
        float b = p3.X - p2.X;
        float c = p3.Y - p1.Y;
        float e = p1.X - p3.X;
        float denominator = ((p2.Y - p3.Y) * (p1.X - p3.X)) + ((p3.X - p2.X) * (p1.Y - p3.Y));
        if (!float.IsFinite(p1.X) || !float.IsFinite(p1.Y) || !float.IsFinite(p2.X) || !float.IsFinite(p2.Y)
            || !float.IsFinite(p3.X) || !float.IsFinite(p3.Y) || !float.IsFinite(a) || !float.IsFinite(b)
            || !float.IsFinite(c) || !float.IsFinite(e) || !float.IsFinite(denominator))
            return Reach.Everywhere;
        if (denominator == 0f)
            return Reach.None;

        // A float times a float is exact in double, so det has one rounding.
        double det = ((double)a * e) - ((double)b * c);
        if (det == 0)
            return Reach.Everywhere;

        double d = Math.Abs((double)denominator);
        double s = denominator / det;
        double kk = Math.Max(Math.Abs((double)e) + Math.Abs((double)b), Math.Abs((double)a) + Math.Abs((double)c));
        double k1 = NumeratorError * (Math.Abs((double)a) + Math.Abs((double)b)) / d;
        double k2 = NumeratorError * (Math.Abs((double)c) + Math.Abs((double)e)) / d;
        double t = SubnormalError / d;
        double rho = Math.Abs(s) * kk * Math.Max(k1, k2);
        if (!double.IsFinite(rho) || rho >= 0.5)
            return Reach.Everywhere;

        double rMax = Math.Abs(s) * kk * (High + t) / (1 - rho) * (1 + RelativeMargin);
        double s1 = ((k1 * rMax) + t) * (1 + RelativeMargin);
        double s2 = ((k2 * rMax) + t) * (1 + RelativeMargin);

        // a = s (E we1 - B we2), b = s (A we2 - C we1), with we1 in [Low - s1, High + s1], we2 in [Low - s2, High + s2].
        var w1 = (Low - s1, High + s1);
        var w2 = (Low - s2, High + s2);
        var x = Scale(Subtract(Scale(w1, e), Scale(w2, b)), s);
        var y = Scale(Subtract(Scale(w2, a), Scale(w1, c)), s);

        double xLow = p3.X + x.Low, xHigh = p3.X + x.High, yLow = p3.Y + y.Low, yHigh = p3.Y + y.High;
        double xMargin = (RelativeMargin * (Math.Abs(p3.X) + Math.Abs(x.Low) + Math.Abs(x.High))) + AbsoluteMargin;
        double yMargin = (RelativeMargin * (Math.Abs(p3.Y) + Math.Abs(y.Low) + Math.Abs(y.High))) + AbsoluteMargin;
        if (!double.IsFinite(xLow) || !double.IsFinite(xHigh) || !double.IsFinite(yLow) || !double.IsFinite(yHigh))
            return Reach.Everywhere;

        double cLow = Math.Max(Math.Ceiling(xLow - xMargin), 0);
        double cHigh = Math.Min(Math.Floor(xHigh + xMargin), width - 1);
        double rLow = Math.Max(Math.Ceiling(yLow - yMargin), 0);
        double rHigh = Math.Min(Math.Floor(yHigh + yMargin), height - 1);
        if (cLow > cHigh || rLow > rHigh)
            return Reach.None;

        c0 = (int)cLow;
        c1 = (int)cHigh;
        r0 = (int)rLow;
        r1 = (int)rHigh;
        return Reach.Box;
    }

    private static (double Low, double High) Scale((double Low, double High) v, double f) =>
        f >= 0 ? (v.Low * f, v.High * f) : (v.High * f, v.Low * f);

    private static (double Low, double High) Subtract((double Low, double High) v, (double Low, double High) w) =>
        (v.Low - w.High, v.High - w.Low);
}
