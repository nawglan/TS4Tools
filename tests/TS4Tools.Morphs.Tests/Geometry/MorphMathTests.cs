// Source: legacy_references/TS4MorphMaker/src/Geometry.cs lines 893-1185 (Quaternion) and 1224-1384 (Matrix3D). The
// open upstream report https://github.com/CmarNYC-Tools/TS4MorphMaker/pull/14 is about Matrix4D.Inverse, which returns
// its input; these tests show that the ported 3x3 inverse is the inverse.

using AwesomeAssertions;
using TS4Tools.Morphs.Geometry;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Morphs.Tests.Geometry;

public class MorphMathTests
{
    [Fact]
    public void MatrixTimesItsInverse_IsTheIdentity()
    {
        // A matrix with no zero and no symmetry, determinant 1 * (5 * 10 - 8 * 6) - 2 * (4 * 10 - 6 * 7) + 3 * (4 * 8
        // - 5 * 7) = 2 + 4 - 9 = -3.
        var m = new MorphMatrix3(1, 2, 3, 4, 5, 6, 7, 8, 10);

        var inverse = m.Inverse();

        foreach (var product in new[] { m * inverse, inverse * m })
        {
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                    product[r, c].Should().BeApproximately(r == c ? 1d : 0d, 1e-12);
            }
        }
        // The first cofactor (5 * 10 - 8 * 6 = 2) divided by the determinant.
        inverse[0, 0].Should().BeApproximately(-2d / 3d, 1e-15);
    }

    [Fact]
    public void MatrixTimesItsInverse_IsTheIdentity_ForARotationWithANonUniformScale()
    {
        // The matrix of the bone delta code: the inverse of a rotation times a scale of (2, 0.5, 3). Reference
        // Geometry.cs lines 1339-1360 gives the true inverse (issue 406 is about Matrix4D only).
        var m = MorphQuaternion.FromEuler(0.4, -0.7, 1.1).ToMatrix().Inverse() * MorphMatrix3.FromScale(2f, 0.5f, 3f);

        var inverse = m.Inverse();

        foreach (var product in new[] { m * inverse, inverse * m })
        {
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                    product[r, c].Should().BeApproximately(r == c ? 1d : 0d, 1e-12);
            }
        }
    }

    [Fact]
    public void Inverse_OfANonUnitQuaternion_IsTheInverseOfItsUnitQuaternion()
    {
        // Reference Geometry.cs lines 1081-1094 scales the result to unit length. So q * q^-1 is the identity for a
        // unit q (the rotations of the builders), and for another q it is the identity times the length of q: here
        // (1, 2, 2, 4) has length 5.
        var q = new MorphQuaternion(1, 2, 2, 4);

        var product = q * q.Inverse();
        var unit = q.Normalize();
        var unitProduct = unit * unit.Inverse();

        product.X.Should().BeApproximately(0, 1e-15);
        product.Y.Should().BeApproximately(0, 1e-15);
        product.Z.Should().BeApproximately(0, 1e-15);
        product.W.Should().BeApproximately(5, 1e-14);
        unitProduct.X.Should().BeApproximately(0, 1e-15);
        unitProduct.Y.Should().BeApproximately(0, 1e-15);
        unitProduct.Z.Should().BeApproximately(0, 1e-15);
        unitProduct.W.Should().BeApproximately(1, 1e-15);
    }

    [Fact]
    public void MatrixProduct_IsRowsTimesColumns()
    {
        var a = new MorphMatrix3(1, 2, 0, 0, 1, 0, 0, 0, 1);
        var b = new MorphMatrix3(1, 0, 0, 3, 1, 0, 0, 0, 2);

        var p = a * b;

        // Row 0 of a, (1, 2, 0), times the columns of b: (1 + 6, 2, 0).
        p[0, 0].Should().Be(7);
        p[0, 1].Should().Be(2);
        p[0, 2].Should().Be(0);
        p[1, 0].Should().Be(3);
        p[2, 2].Should().Be(2);
    }

    [Fact]
    public void Scale_IsTheLengthOfEachRow_OfTheFloatValues()
    {
        var m = new MorphMatrix3(3, 4, 0, 0, 0, 2, 0.1, 0, 0);

        var (x, y, z) = m.Scale;

        x.Should().Be(5);
        y.Should().Be(2);
        z.Should().Be(0.1f); // Geometry.cs line 1268 casts each value to float first
    }

    [Fact]
    public void QuaternionProduct_IsTheHamiltonProduct()
    {
        // i * j = k, j * i = -k.
        var i = new MorphQuaternion(1, 0, 0, 0);
        var j = new MorphQuaternion(0, 1, 0, 0);

        (i * j).Should().Be(new MorphQuaternion(0, 0, 1, 0));
        (j * i).Should().Be(new MorphQuaternion(0, 0, -1, 0));
    }

    [Fact]
    public void Inverse_IsTheConjugateOverTheSquaredLength_ScaledToUnitLength()
    {
        // (0, 0, 0, 2): conjugate (0, 0, 0, 2) / 4 = (0, 0, 0, 0.5), scaled to unit length (0, 0, 0, 1).
        new MorphQuaternion(0, 0, 0, 2).Inverse().Should().Be(MorphQuaternion.Identity);
        new MorphQuaternion(0, 0, 0, 0).Inverse().Should().Be(MorphQuaternion.Identity);
        var q = MorphQuaternion.FromEuler(0.3, -0.2, 0.1);
        var p = q * q.Inverse();
        p.X.Should().BeApproximately(0, 1e-15);
        p.W.Should().BeApproximately(1, 1e-15);
    }

    [Fact]
    public void ToEuler_GivesBackTheAnglesOfFromEuler()
    {
        var (x, y, z) = MorphQuaternion.FromEuler(0.3, -0.2, 0.1).ToEuler();

        ((double)x).Should().BeApproximately(0.3, 1e-6);
        ((double)y).Should().BeApproximately(-0.2, 1e-6);
        ((double)z).Should().BeApproximately(0.1, 1e-6);
    }

    [Theory]
    [InlineData(0f, 0f, 0f, 0f)]
    [InlineData(0f, 0f, 0f, 1f)]
    public void LocalRotation_OfAnEmptyOrientation_IsTheIdentity(float x, float y, float z, float w)
    {
        RigRotations.LocalRotation(new MeshVector4(x, y, z, w)).Should().Be(MorphQuaternion.Identity);
    }

    [Fact]
    public void LocalRotation_ScalesAnOrientationThatIsNotOfUnitLength_AndKeepsTheSignOfW()
    {
        // Planned difference from legacy: Balance would give (0, 0.6, 0, sqrt(1.36)) for the first and drop the sign
        // of w of the second.
        var scaled = RigRotations.LocalRotation(new MeshVector4(0f, 1.2f, 0f, 1.6f));
        scaled.Y.Should().BeApproximately(0.6, 1e-7);
        scaled.W.Should().BeApproximately(0.8, 1e-7);
        var negative = RigRotations.LocalRotation(new MeshVector4(0.3f, 0f, 0f, -0.4f));
        negative.W.Should().BeLessThan(0);
        negative.X.Should().BeApproximately(0.6, 1e-7);
    }
}
