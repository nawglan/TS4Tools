// Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 893-1185 (struct Quaternion): the constructor from an
// Euler at lines 920-941, Identity at 1009-1012, isEmpty, isIdentity and isNormalized at 1014-1030, Normalize at
// 1032-1039, the products at 1054-1060 and 1069-1074, Conjugate and Inverse at 1076-1094, toEuler at 1096-1108 and
// toMatrix3x3 at 1110-1123. Only what the bone delta builder and the MS3D export need is ported, in double precision
// and with the order of the operations of the reference, so that a result has the bits of MorphMaker.
//
// Planned difference from legacy: Quaternion.Balance (Geometry.cs lines 1041-1052) is not ported. It sets
// w = sqrt(1 - (x*x - y*y - z*z)): the sign of x*x is wrong, so the result is not of unit length when y or z is not 0
// (for (0, 0.6, 0, 0.8) it gives w = sqrt(1.36)), and it drops the sign of w, which turns a rotation into another one.
// Every place that calls Balance calls Normalize here (divide by the length, Geometry.cs lines 1032-1039), as
// GeomMeshExporter.EulerOf did first. See BoneRotations.LocalRotation and BoneDeltaBuilder.ToEdit for the places.

namespace TS4Tools.Morphs.Geometry;

/// <summary>A quaternion in double precision, as the struct <c>Quaternion</c> of TS4 MorphMaker.</summary>
/// <param name="X">The X part.</param>
/// <param name="Y">The Y part.</param>
/// <param name="Z">The Z part.</param>
/// <param name="W">The W part.</param>
internal readonly record struct MorphQuaternion(double X, double Y, double Z, double W)
{
    /// <summary>The rotation that changes nothing: (0, 0, 0, 1).</summary>
    // Source: Geometry.cs lines 1009-1012
    public static MorphQuaternion Identity => new(0d, 0d, 0d, 1d);

    /// <summary>True for (0, 0, 0, 0) and (0, 0, 0, 1), which MorphMaker both reads as no rotation.</summary>
    // Source: Geometry.cs lines 1014-1017
    public bool IsEmpty => X == 0d && Y == 0d && Z == 0d && (W == 1d || W == 0d);

    /// <summary>True for (0, 0, 0, 1).</summary>
    // Source: Geometry.cs lines 1019-1022
    public bool IsIdentity => X == 0d && Y == 0d && Z == 0d && W == 1d;

    /// <summary>True when the square of the length is 1 within 1e-6.</summary>
    // Source: Geometry.cs lines 1024-1030
    public bool IsNormalized => Math.Abs(((X * X) + (Y * Y) + (Z * Z) + (W * W)) - 1d) <= .000001d;

    /// <summary>
    /// The rotation of Euler angles in radians: <paramref name="bank"/> about X, <paramref name="heading"/> about Y and
    /// <paramref name="attitude"/> about Z, scaled to unit length.
    /// </summary>
    // Source: Geometry.cs lines 920-941 (bank = euler.X, heading = euler.Y, attitude = euler.Z)
    public static MorphQuaternion FromEuler(double bank, double heading, double attitude)
    {
        double c1 = Math.Cos(heading / 2);
        double s1 = Math.Sin(heading / 2);
        double c2 = Math.Cos(attitude / 2);
        double s2 = Math.Sin(attitude / 2);
        double c3 = Math.Cos(bank / 2);
        double s3 = Math.Sin(bank / 2);
        double w = (c1 * c2 * c3) + (s1 * s2 * s3);
        double x = (c1 * c2 * s3) - (s1 * s2 * c3);
        double y = (s1 * c2 * c3) + (c1 * s2 * s3);
        double z = (c1 * s2 * c3) - (s1 * c2 * s3);
        return new MorphQuaternion(x, y, z, w).Normalize();
    }

    /// <summary>The quaternion divided by its length. A quaternion of length 0 gives NaN parts, as in MorphMaker.</summary>
    // Source: Geometry.cs lines 1032-1039
    public MorphQuaternion Normalize()
    {
        double magnitude = Math.Sqrt((X * X) + (Y * Y) + (Z * Z) + (W * W));
        return new MorphQuaternion(X / magnitude, Y / magnitude, Z / magnitude, W / magnitude);
    }

    /// <summary>The Hamilton product <paramref name="q"/> * <paramref name="r"/>.</summary>
    // Source: Geometry.cs lines 1054-1060
    public static MorphQuaternion operator *(MorphQuaternion q, MorphQuaternion r) => new(
        (r.W * q.X) + (r.X * q.W) - (r.Y * q.Z) + (r.Z * q.Y),
        (r.W * q.Y) + (r.X * q.Z) + (r.Y * q.W) - (r.Z * q.X),
        (r.W * q.Z) - (r.X * q.Y) + (r.Y * q.X) + (r.Z * q.W),
        (r.W * q.W) - (r.X * q.X) - (r.Y * q.Y) - (r.Z * q.Z));

    /// <summary>The product with the vector (x, y, z) taken as the quaternion (x, y, z, 0).</summary>
    // Source: Geometry.cs lines 1069-1074
    public MorphQuaternion TimesVector(double x, double y, double z) => this * new MorphQuaternion(x, y, z, 0d);

    /// <summary>(-X, -Y, -Z, W).</summary>
    // Source: Geometry.cs lines 1076-1079
    public MorphQuaternion Conjugate() => new(-X, -Y, -Z, W);

    /// <summary>
    /// The conjugate divided by the square of the length, then scaled to unit length; the identity for a quaternion of
    /// length 0.
    /// </summary>
    // Source: Geometry.cs lines 1081-1094
    public MorphQuaternion Inverse()
    {
        double norm = (X * X) + (Y * Y) + (Z * Z) + (W * W);
        if (norm > 0d)
            return new MorphQuaternion(-X / norm, -Y / norm, -Z / norm, W / norm).Normalize();
        return Identity;
    }

    /// <summary>The Euler angles in radians (about X, Y and Z), each cast to float as MorphMaker stores them.</summary>
    // Source: Geometry.cs lines 1096-1108
    public (float X, float Y, float Z) ToEuler()
    {
        float x = (float)Math.Atan2(2 * ((Y * Z) + (W * X)), (W * W) - (X * X) - (Y * Y) + (Z * Z));
        double r21 = -2 * ((X * Z) - (W * Y));
        if (r21 < -1d)
            r21 = -1;
        if (r21 > 1d)
            r21 = 1;
        float y = (float)Math.Asin(r21);
        float z = (float)Math.Atan2(2 * ((X * Y) + (W * Z)), (W * W) + (X * X) - (Y * Y) - (Z * Z));
        return (x, y, z);
    }

    /// <summary>The rotation matrix of the quaternion.</summary>
    // Source: Geometry.cs lines 1110-1123
    public MorphMatrix3 ToMatrix() => new(
        1d - (2d * Y * Y) - (2d * Z * Z), (2d * X * Y) - (2d * Z * W), (2d * X * Z) + (2d * Y * W),
        (2d * X * Y) + (2d * Z * W), 1d - (2d * X * X) - (2d * Z * Z), (2d * Y * Z) - (2d * X * W),
        (2d * X * Z) - (2d * Y * W), (2d * Y * Z) + (2d * X * W), 1d - (2d * X * X) - (2d * Y * Y));
}
