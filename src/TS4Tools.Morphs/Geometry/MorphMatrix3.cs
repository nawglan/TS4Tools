// Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 1224-1384 (struct Matrix3D): FromScale at lines
// 1250-1253, Scale at 1262-1271, the product of two matrices at 1314-1325 with the product with a column at
// 1327-1337, and Inverse at 1339-1360. Only what the bone delta builder needs is ported, in double precision and with
// the order of the operations of the reference.
//
// The open report of the reference about a matrix inverse (https://github.com/CmarNYC-Tools/TS4MorphMaker/pull/14,
// "fixed Matrix4D.Inverse()": the 4x4 inverse returns the input matrix and not the inverse) is about Matrix4D, which
// the bone delta builder does not use. Matrix3D.Inverse returns the matrix of the cofactors divided by the
// determinant, which is the inverse; the tests check that M * M^-1 is the identity.

namespace TS4Tools.Morphs.Geometry;

/// <summary>A 3x3 matrix in double precision, as the struct <c>Matrix3D</c> of TS4 MorphMaker.</summary>
internal readonly struct MorphMatrix3
{
    private readonly double _m00, _m01, _m02, _m10, _m11, _m12, _m20, _m21, _m22;

    /// <summary>Creates the matrix from its values, row by row.</summary>
    public MorphMatrix3(double m00, double m01, double m02, double m10, double m11, double m12, double m20, double m21,
        double m22)
    {
        (_m00, _m01, _m02) = (m00, m01, m02);
        (_m10, _m11, _m12) = (m10, m11, m12);
        (_m20, _m21, _m22) = (m20, m21, m22);
    }

    /// <summary>The value in row <paramref name="row"/> and column <paramref name="column"/>, both from 0.</summary>
    public double this[int row, int column] => (row, column) switch
    {
        (0, 0) => _m00,
        (0, 1) => _m01,
        (0, 2) => _m02,
        (1, 0) => _m10,
        (1, 1) => _m11,
        (1, 2) => _m12,
        (2, 0) => _m20,
        (2, 1) => _m21,
        (2, 2) => _m22,
        _ => throw new ArgumentOutOfRangeException(nameof(row)),
    };

    /// <summary>The diagonal matrix of a scale. The scale is float, as the Vector3 of MorphMaker gives it.</summary>
    // Source: Geometry.cs lines 1250-1253 (scale.X of a Vector3 is a float)
    public static MorphMatrix3 FromScale(float x, float y, float z) => new(x, 0d, 0d, 0d, y, 0d, 0d, 0d, z);

    /// <summary>
    /// The length of each row, each value cast to float first: the scale that MorphMaker reads from a matrix.
    /// </summary>
    // Source: Geometry.cs lines 1262-1271 with Vector3.Magnitude at lines 74-81: each row becomes a Vector3 of floats
    // (the float constructor stores them as double), and Magnitude is the square root of the sum of the squares.
    public (double X, double Y, double Z) Scale => (
        Length((float)_m00, (float)_m01, (float)_m02),
        Length((float)_m10, (float)_m11, (float)_m12),
        Length((float)_m20, (float)_m21, (float)_m22));

    private static double Length(double x, double y, double z) => Math.Sqrt((x * x) + (y * y) + (z * z));

    /// <summary>The product <paramref name="m1"/> * <paramref name="m2"/>.</summary>
    // Source: Geometry.cs lines 1314-1325: column i of the result is m1 times column i of m2 (lines 1327-1337)
    public static MorphMatrix3 operator *(MorphMatrix3 m1, MorphMatrix3 m2)
    {
        var (c00, c10, c20) = m1.TimesColumn(m2._m00, m2._m10, m2._m20);
        var (c01, c11, c21) = m1.TimesColumn(m2._m01, m2._m11, m2._m21);
        var (c02, c12, c22) = m1.TimesColumn(m2._m02, m2._m12, m2._m22);
        return new MorphMatrix3(c00, c01, c02, c10, c11, c12, c20, c21, c22);
    }

    // Source: Geometry.cs lines 1327-1337: each sum starts at 0 and adds the three products in order.
    private (double X, double Y, double Z) TimesColumn(double v0, double v1, double v2)
    {
        double x1 = 0, y1 = 0, z1 = 0;
        x1 += _m00 * v0;
        y1 += _m10 * v0;
        z1 += _m20 * v0;
        x1 += _m01 * v1;
        y1 += _m11 * v1;
        z1 += _m21 * v1;
        x1 += _m02 * v2;
        y1 += _m12 * v2;
        z1 += _m22 * v2;
        return (x1, y1, z1);
    }

    /// <summary>The inverse: the cofactors divided by the determinant. A singular matrix gives infinite or NaN values,
    /// as in MorphMaker.</summary>
    // Source: Geometry.cs lines 1339-1360
    public MorphMatrix3 Inverse()
    {
        double det = (_m00 * ((_m11 * _m22) - (_m21 * _m12))) -
                     (_m01 * ((_m10 * _m22) - (_m12 * _m20))) +
                     (_m02 * ((_m10 * _m21) - (_m11 * _m20)));

        double invdet = 1d / det;

        return new MorphMatrix3(
            ((_m11 * _m22) - (_m21 * _m12)) * invdet,
            ((_m02 * _m21) - (_m01 * _m22)) * invdet,
            ((_m01 * _m12) - (_m02 * _m11)) * invdet,
            ((_m12 * _m20) - (_m10 * _m22)) * invdet,
            ((_m00 * _m22) - (_m02 * _m20)) * invdet,
            ((_m10 * _m02) - (_m00 * _m12)) * invdet,
            ((_m10 * _m21) - (_m20 * _m11)) * invdet,
            ((_m20 * _m01) - (_m00 * _m21)) * invdet,
            ((_m00 * _m11) - (_m10 * _m01)) * invdet);
    }
}
