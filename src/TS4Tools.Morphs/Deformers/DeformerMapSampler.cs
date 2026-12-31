// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 562-640 (GetDeltas), 642-709 (PointInOrNearMesh),
// 711-744 (GetInterpolatedDeltas), 746-794 (DeltaPoint, ReferencePoint); legacy_references/TS4MorphMaker/src/
// Geometry.cs lines 580-595 (Vector2.Distance and "=="), 668-702 (Dot, DistanceFromLineRestricted) and 118-197 (the
// Vector3 operators: each component in float).
//
// The arithmetic is MorphMaker's, operation by operation and with the same float and double casts, so that each pixel
// gets the same bits. Legacy behaviour that is kept on purpose:
// - DeltaPoint.Equals(object) calls object.Equals (reference equality), but List.Contains uses the
//   IEquatable<DeltaPoint>.Equals of the class, which compares the texture coordinates with the tolerance of
//   Vector2 "==" (0.00005). That is the comparison that runs, and the port uses it.
// - ReferencePoint has no Equals, so refPoints.Contains (line 721) compares references and is always false: every
//   point is added. The port adds every point.
//
// Planned difference from legacy (the order of reference points at the same distance): refPoints.Sort() (line 723) is
// List.Sort, which is not stable, and only the first two points count. Of points at the same distance, which ones
// come first depends on the sort algorithm of the runtime (for three points, .NET swaps the first and the last when
// the last is nearer, which can put the second before the first). The port takes the two nearest points, and of
// points at the same distance the one that comes first in the list (the order of the faces), as a stable sort does,
// so that the result does not depend on the runtime.
//
// Planned difference from legacy (speed): MorphMaker tests every face of the mesh for every pixel, on one thread.
// The fast sampler runs the rows in parallel and tests only the faces that UvFaceGrid gives for the pixel: every face
// that can pass either test of PointInOrNearMesh there (inside, or barycentric weights within -0.75 to 1.75), in the
// order of the face list. A face that passes neither test changes nothing in the loop, so the result is bit for bit
// the result of the plain sampler, which tests every face on one thread as MorphMaker does. UvFaceGrid gives the
// proof; a test compares both samplers pixel for pixel.

namespace TS4Tools.Morphs.Deformers;

/// <summary>Which sampler <see cref="DeformerMapSampler.GetDeltas"/> uses.</summary>
internal enum DeformerMapSamplerMode
{
    /// <summary>MorphMaker's loop: every face for every pixel, one row after the other.</summary>
    Plain,

    /// <summary>Rows in parallel and only the faces of <see cref="UvFaceGrid"/>: the same result, faster.</summary>
    Fast,
}

/// <summary>Samples the position and normal deltas of a delta mesh onto the pixels of a map.</summary>
internal static class DeformerMapSampler
{
    /// <summary>
    /// The deltas of every pixel, [row][column]. <paramref name="report"/> gets MorphMaker's progress numbers:
    /// <paramref name="progress"/> first, then 9 more, one for each ninth of the rows.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 562-640
    internal static void GetDeltas(
        IEnumerable<Vector2> changedPointUvs, List<UvTriangle> facesUV1, float workWidth, float workHeight,
        bool ignoreNormals, DeformerMapSamplerMode mode, int progress, Action<int> report, CancellationToken ct,
        out Vector3[][] deltas, out Vector3[][] normals)
    {
        report(progress);
        var d = new Vector3[(int)workHeight][];
        var n = new Vector3[(int)workHeight][];
        float maxDistance = workWidth / 100f;
        ct.ThrowIfCancellationRequested();

        float minUVx = float.MaxValue;
        float maxUVx = float.MinValue;
        float minUVy = float.MaxValue;
        float maxUVy = 0f;
        foreach (var uv in changedPointUvs)
        {
            if (uv.X < minUVx) minUVx = uv.X;
            if (uv.X > maxUVx) maxUVx = uv.X;
            if (uv.Y < minUVy) minUVy = uv.Y;
            if (uv.Y > maxUVy) maxUVy = uv.Y;
        }

        minUVx = Math.Max((((minUVx * 2f) - 1f) * workWidth) - (workWidth / 20f), 0f);
        maxUVx = Math.Min((((maxUVx * 2f) - 1f) * workWidth) + (workWidth / 20f), workWidth);
        minUVy = Math.Max((minUVy * workHeight) - (workHeight / 20f), 0f);
        maxUVy = Math.Min((maxUVy * workHeight) + (workHeight / 20f), workHeight);

        var grid = mode == DeformerMapSamplerMode.Fast ? new UvFaceGrid(facesUV1, (int)workWidth, (int)workHeight) : null;
        var bounds = new UvBounds(minUVx, maxUVx, minUVy, maxUVy);

        // MorphMaker reports a step after the row at which its counter reaches a ninth of the height, 9 times
        // (lines 601-613). The rows between two reports are one block: the fast sampler runs the rows of a block in
        // parallel, and reports only after the whole block, so the steps come in the same order as in MorphMaker.
        int tmp = (int)workHeight / 9;
        int counter = 0, steps = 1, blockStart = 0;
        for (int r = 0; r < workHeight; r++)
        {
            counter++;
            if (counter >= tmp && steps < 10)
            {
                // The step comes before row r in MorphMaker, so the block ends with row r - 1.
                SampleRows(blockStart, r);
                blockStart = r;
                ct.ThrowIfCancellationRequested();
                progress++;
                report(progress);
                counter = 0;
                steps++;
            }
        }

        SampleRows(blockStart, (int)workHeight);
        deltas = d;
        normals = n;

        void SampleRows(int from, int to)
        {
            if (grid is null)
            {
                for (int r = from; r < to; r++)
                {
                    ct.ThrowIfCancellationRequested();
                    SampleRow(r, facesUV1, null, workWidth, maxDistance, ignoreNormals, bounds, d, n);
                }

                return;
            }

            Parallel.For(from, to, new ParallelOptions { CancellationToken = ct },
                r => SampleRow(r, facesUV1, grid, workWidth, maxDistance, ignoreNormals, bounds, d, n));
        }
    }

    /// <summary>The texture area of the changed points, in pixels (MakeDMAP.cs lines 596-599).</summary>
    private readonly record struct UvBounds(float MinX, float MaxX, float MinY, float MaxY);

    // Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 614-637, one row
    private static void SampleRow(
        int r, List<UvTriangle> faces, UvFaceGrid? grid, float workWidth, float maxDistance, bool ignoreNormals,
        UvBounds bounds, Vector3[][] deltas, Vector3[][] normals)
    {
        var rowDeltas = new Vector3[(int)workWidth];
        var rowNormals = new Vector3[(int)workWidth];
        for (int c = 0; c < workWidth; c++)
        {
            if (r < bounds.MinY || r > bounds.MaxY || c < bounds.MinX || c > bounds.MaxX)
                continue; // a new Vector3, as the array already holds

            if (PointInOrNearMesh(c, r, faces, grid?.Candidates(c, r), maxDistance, out var pos, out var norm))
            {
                rowDeltas[c] = pos;
                rowNormals[c] = ignoreNormals ? default : norm;
            }
        }

        deltas[r] = rowDeltas;
        normals[r] = rowNormals;
    }

    /// <summary>
    /// The interpolated deltas of a pixel from the faces that hold it or are near it, or false when no face does.
    /// <paramref name="candidates"/> lists the indices of the faces to test, ascending, or is null for every face.
    /// </summary>
    // Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 642-709
    internal static bool PointInOrNearMesh(
        int w, int h, List<UvTriangle> facesUV1, int[]? candidates, float maxDistance, out Vector3 pos, out Vector3 norm)
    {
        float x = w;
        float y = h;
        const float Padding = 0.75f;
        const float Lowval = 0f - Padding;
        const float Highval = 1f + Padding;
        var point = new Vector2(x, y);
        List<DeltaPoint>? refVerts = null;

        int count = candidates?.Length ?? facesUV1.Count;
        for (int k = 0; k < count; k++)
        {
            var face = facesUV1[candidates is null ? k : candidates[k]];
            if (face.PointInUV1Triangle(point, out float w0, out float w1, out float w2))
            {
                pos = default;
                norm = default;
                pos = MulAdd(pos, face.Position1, w0);
                norm = MulAdd(norm, face.Normal1, w0);
                pos = MulAdd(pos, face.Position2, w1);
                norm = MulAdd(norm, face.Normal2, w1);
                pos = MulAdd(pos, face.Position3, w2);
                norm = MulAdd(norm, face.Normal3, w2);
                return true;
            }

            if (Lowval <= w0 && w0 <= Highval && Lowval <= w1 && w1 <= Highval && Lowval <= w2 && w2 <= Highval)
            {
                var faceVerts = new List<DeltaPoint>(3);
                float pointDistance;
                if (w0 >= 0f) faceVerts.Add(new DeltaPoint(face.P1, face.Position1, face.Normal1));
                if (w1 >= 0f) faceVerts.Add(new DeltaPoint(face.P2, face.Position2, face.Normal2));
                if (w2 >= 0f) faceVerts.Add(new DeltaPoint(face.P3, face.Position3, face.Normal3));
                if (faceVerts.Count == 2)
                {
                    if (!DistanceFromLineRestricted(point, faceVerts[0].Uv, faceVerts[1].Uv, out pointDistance, out int endpointIndex))
                    {
                        var d = faceVerts[endpointIndex];
                        faceVerts.Clear();
                        faceVerts.Add(d);
                    }
                }
                else if (faceVerts.Count == 1)
                {
                    pointDistance = Distance(point, faceVerts[0].Uv);
                }
                else
                {
                    // MorphMaker gives up on the pixel here, also when an earlier face was near (line 691).
                    pos = default;
                    norm = default;
                    return false;
                }

                if (pointDistance < maxDistance)
                {
                    refVerts ??= [];
                    if (refVerts.Count == 2 && faceVerts.Count == 1) continue;
                    if (faceVerts.Count == 2 && refVerts.Count == 1) refVerts.Clear();
                    foreach (var p in faceVerts)
                    {
                        if (!ContainsUv(refVerts, p.Uv)) refVerts.Add(p);
                    }
                }
            }
        }

        if (refVerts is { Count: > 0 })
        {
            GetInterpolatedDeltas(point, refVerts, out pos, out norm);
            return true;
        }

        pos = default;
        norm = default;
        return false;
    }

    // Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 711-744
    internal static void GetInterpolatedDeltas(Vector2 point, List<DeltaPoint> deltaPoints, out Vector3 pos, out Vector3 norm)
    {
        if (deltaPoints.Count == 1)
        {
            pos = deltaPoints[0].DeltaPosition;
            norm = deltaPoints[0].DeltaNormal;
            return;
        }

        var refPoints = new List<ReferencePoint>(deltaPoints.Count);
        foreach (var p in deltaPoints)
        {
            float distance = Distance(p.Uv, point);
            if (distance < 0.001)
            {
                pos = p.DeltaPosition;
                norm = p.DeltaNormal;
                return;
            }

            refPoints.Add(new ReferencePoint(distance, p.DeltaPosition, p.DeltaNormal));
        }

        // The two nearest points, the first in the list of points at the same distance (see the planned difference):
        // the first two of a stable sort with the comparison of ReferencePoint.
        int first = 0;
        for (int i = 1; i < refPoints.Count; i++)
        {
            if (refPoints[i].CompareTo(refPoints[first]) < 0)
                first = i;
        }

        int second = first == 0 ? 1 : 0;
        for (int i = second + 1; i < refPoints.Count; i++)
        {
            if (i != first && refPoints[i].CompareTo(refPoints[second]) < 0)
                second = i;
        }

        const int NumRefs = 2;
        Span<int> nearest = [first, second];
        Span<float> d = stackalloc float[NumRefs];
        float dt = 0;
        for (int i = 0; i < NumRefs; i++)
        {
            d[i] = 1f / (float)Math.Pow(refPoints[nearest[i]].Distance, 3d);
            dt += d[i];
        }

        pos = default;
        norm = default;
        for (int i = 0; i < NumRefs; i++)
        {
            float weight = d[i] / dt;
            pos = MulAdd(pos, refPoints[nearest[i]].DeltaPosition, weight);
            norm = MulAdd(norm, refPoints[nearest[i]].DeltaNormal, weight);
        }
    }

    // "sum += v * s" of MorphMaker's Vector3 (Geometry.cs lines 118-129 and 181-192): each component multiplied and
    // then added in float, in two roundings.
    private static Vector3 MulAdd(Vector3 sum, Vector3 v, float s)
    {
        float x = v.X * s;
        float y = v.Y * s;
        float z = v.Z * s;
        return new Vector3(sum.X + x, sum.Y + y, sum.Z + z);
    }

    // List<DeltaPoint>.Contains with the IEquatable<DeltaPoint>.Equals of MorphMaker (MakeDMAP.cs lines 771-774).
    private static bool ContainsUv(List<DeltaPoint> points, Vector2 uv)
    {
        foreach (var p in points)
        {
            if (UvEquals(p.Uv, uv))
                return true;
        }

        return false;
    }

    // Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 587-595 (Vector2 "==")
    private static bool UvEquals(Vector2 v1, Vector2 v2)
    {
        const float Epsilon = 0.00005f;
        return Math.Abs(v1.X - v2.X) < Epsilon && Math.Abs(v1.Y - v2.Y) < Epsilon;
    }

    // Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 580-585. The differences are taken in float and
    // then widened, as in MorphMaker.
    internal static float Distance(Vector2 a, Vector2 b)
    {
        double deltaX = a.X - b.X;
        double deltaY = a.Y - b.Y;
        return (float)Math.Sqrt(Math.Pow(deltaX, 2d) + Math.Pow(deltaY, 2d));
    }

    // Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 668-702
    internal static bool DistanceFromLineRestricted(Vector2 point, Vector2 p1, Vector2 p2, out float distance, out int endpointIndex)
    {
        float tmpX = point.X - p1.X;
        float tmpY = point.Y - p1.Y;
        float lineX = p2.X - p1.X;
        float lineY = p2.Y - p1.Y;

        float lineLenSq = (lineX * lineX) + (lineY * lineY);
        float dot = (tmpX * lineX) + (tmpY * lineY);
        float distanceOnSegment = dot / lineLenSq;

        endpointIndex = 0;
        if (distanceOnSegment >= 0f && distanceOnSegment <= 1f)
        {
            float px = lineX * distanceOnSegment;
            float py = lineY * distanceOnSegment;
            var projectedPoint = new Vector2(p1.X + px, p1.Y + py);
            distance = Distance(point, projectedPoint);
            return true;
        }

        if (distanceOnSegment > 1f) endpointIndex = 1;
        distance = Distance(point, endpointIndex == 0 ? p1 : p2);
        return false;
    }

    /// <summary>A corner of a face near a pixel (MakeDMAP.cs lines 746-775). The group of legacy is not read.</summary>
    internal readonly record struct DeltaPoint(Vector2 Uv, Vector3 DeltaPosition, Vector3 DeltaNormal);

    /// <summary>A corner with its distance from the pixel, ordered by the distance (MakeDMAP.cs lines 777-794).</summary>
    private readonly struct ReferencePoint(float distance, Vector3 deltaPosition, Vector3 deltaNormal)
        : IComparable<ReferencePoint>
    {
        public float Distance { get; } = distance;

        public Vector3 DeltaPosition { get; } = deltaPosition;

        public Vector3 DeltaNormal { get; } = deltaNormal;

        public int CompareTo(ReferencePoint other) => Distance.CompareTo(other.Distance);
    }
}
