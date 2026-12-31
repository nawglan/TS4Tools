// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs (the BGEO builder). The expected files in Data/*.bgeo are
// the output of that original code, compiled and run on .NET 10 on Linux (commit a229c8a01bcd5fea2dae54a9b8cfca2b41a948d3),
// on the synthetic head meshes of Data/head_*.obj.gz. See Data/README.md.

using AwesomeAssertions;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.Meshes;
using Xunit;

namespace TS4Tools.Morphs.Tests.Golden;

public class BlendGeometryGoldenTests
{
    // case name, morph mesh file, options: mirror, ignore normals.
    public static TheoryData<string, string, bool, bool> Cases => new()
    {
        { "bgeo_plain", "head_morph", false, false },
        { "bgeo_mirror", "head_morph_right", true, false },
        { "bgeo_nomirror_right", "head_morph_right", false, false },
        { "bgeo_ignorenormals", "head_morph", false, true },
        { "bgeo_reordered", "head_morph_reordered", false, false },
        { "bgeo_zero", "head_zero_morph", false, false },
    };

    private static MorphMesh Mesh(string name) =>
        MorphMeshImporter.FromObj(ObjReader.Read(new MemoryStream(GoldenData.ReadGzip(name + ".obj.gz"))));

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Build_GivesTheBytesOfTheOriginalMorphMakerCode(string name, string morph, bool mirror, bool ignoreNormals)
    {
        var expected = GoldenData.ReadBytes(name + ".bgeo");

        var resource = await BlendGeometryBuilder.BuildAsync(
            Mesh("head_base"),
            Mesh(morph),
            new BlendGeometryBuildOptions("testmorph") { MirrorRightToLeft = mirror, IgnoreNormals = ignoreNormals });

        // The key of a BGEO that MorphMaker names "testmorph": the FNV-64 hash with the high bit set.
        resource.Key.ResourceType.Should().Be(0x067CAA11u);
        resource.Key.ResourceGroup.Should().Be(0u);
        resource.Key.Instance.Should().Be(0x8AAF55B8BAD861E5UL);

        var actual = resource.Data.ToArray();
        var first = GoldenData.FirstDifference(expected, actual);
        first.Should().Be(-1, $"the first byte that differs is at offset {first} (expected length {expected.Length}, actual {actual.Length})");
    }
}
