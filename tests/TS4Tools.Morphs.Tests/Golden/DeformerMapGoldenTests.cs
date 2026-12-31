// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs (the deformer map builder) and DMAP.cs. The expected values in
// Data/dmap-expected.tsv (length, SHA-256 and the first 64 bytes of each map) come from that original code, compiled
// and run on .NET 10 on Linux (commit a229c8a01bcd5fea2dae54a9b8cfca2b41a948d3), on the synthetic meshes of
// Data/skin_*.obj.gz and Data/robe_*.obj.gz. The maps are not stored: they are up to 1.4 MB. See Data/README.md.

using System.Security.Cryptography;
using AwesomeAssertions;
using TS4Tools.Morphs.Building;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.Golden;

public class DeformerMapGoldenTests
{
    private static ObjMesh Mesh(string name) => ObjReader.Read(new MemoryStream(GoldenData.ReadGzip(name + ".obj.gz")));

    // The case names are the names of the oracle runs; Data/README.md lists the options of each.
    public static TheoryData<string> Cases =>
    [
        "dmap_small_human", "dmap_small_human_robe", "dmap_small_dog", "dmap_small_cat_robe", "dmap_small_human_compress",
        "dmap_small_human_robe_compress", "dmap_small_human_ignorenormals", "dmap_small_human_robeiscopy", "dmap_medium_human",
    ];

    private static DeformerMapBuildOptions Options(string name, string skinMorph = "skin_morph", bool? compress = null)
    {
        var robe = name.Contains("robe") && !name.Contains("robeiscopy");
        var (species, ageGender, physique) = name switch
        {
            "dmap_small_dog" => (Species.Dog, 0x1020u, (Physiques)100),
            "dmap_small_cat_robe" => (Species.Cat, 0x2004u, (Physiques)0),
            "dmap_small_human_robe_compress" => (Species.Human, 0x2020u, (Physiques)1),
            _ => (Species.Human, 0x3020u, (Physiques)100),
        };
        return new DeformerMapBuildOptions
        {
            SkinBase = Mesh("skin_base"),
            SkinMorph = Mesh(skinMorph),
            RobeBase = robe ? Mesh("robe_base") : null,
            RobeMorph = robe ? Mesh("robe_morph") : null,
            Species = species,
            AgeGender = (AgeGenderFlags)ageGender,
            Physique = physique,
            Size = name == "dmap_medium_human" ? DeformerMapSize.Final : DeformerMapSize.Draft,
            Compress = compress ?? name.Contains("compress"),
            IgnoreNormals = name.Contains("ignorenormals"),
            RobeIsCopyOfSkin = name.Contains("robeiscopy"),
        };
    }

    private static void Check(string name, string kind, DeformerMapResource map)
    {
        var row = GoldenData.ReadTsv("dmap-expected.tsv").Single(r => r[0] == name && r[1] == kind);
        var data = map.Data.ToArray();
        var hash = Convert.ToHexStringLower(SHA256.HashData(data));

        // The header first: a difference there is easier to read than a hash.
        var header = Convert.ToHexStringLower(data.AsSpan(0, Math.Min(64, data.Length)));
        header.Should().Be(row[4], $"{name} {kind}: the first 64 bytes");
        (data.Length == int.Parse(row[2], CultureInfo.InvariantCulture) && hash == row[3])
            .Should().BeTrue($"{name} {kind}: the port made {data.Length} bytes with SHA-256 {hash}, the original code {row[2]} bytes with {row[3]}");
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Build_GivesTheMapsOfTheOriginalMorphMakerCode(string name)
    {
        var result = await DeformerMapBuilder.BuildAsync(Options(name));

        Check(name, "shape", result.Shape);
        Check(name, "normals", result.Normals);
    }

    [Theory]
    [InlineData("dmap_small_human")]
    [InlineData("dmap_small_human_robe_compress")]
    public void Build_PlainAndFastSamplersGiveTheSameMaps(string name)
    {
        var options = Options(name);

        var plain = DeformerMapBuilder.Build(options, null, DeformerMapSamplerMode.Plain, CancellationToken.None);
        var fast = DeformerMapBuilder.Build(options, null, DeformerMapSamplerMode.Fast, CancellationToken.None);

        plain.Shape.Data.ToArray().Should().Equal(fast.Shape.Data.ToArray());
        plain.Normals.Data.ToArray().Should().Equal(fast.Normals.Data.ToArray());
        Check(name, "shape", plain.Shape);
        Check(name, "normals", plain.Normals);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Build_PlannedDifference_ASkinMorphEqualToTheBaseIsRefused(bool compress)
    {
        // The oracle (dmap_small_human_zero and dmap_small_human_zero_compress, morph = base) writes a map of 51 bytes
        // with no scan lines, for both shape and normals: version 7, width 512 (doubled), height 512, age and gender
        // 0x3020, species 1 (Human), physique 100, MinCol 256, MaxCol 0, MinRow 511, MaxRow 4294967295, skin-tight
        // range -0.75 and delta 1.5, total size 0. MinCol is above MaxCol, a map that the game cannot use. The port
        // refuses it with a MorphBuildException instead of writing it (planned difference from legacy).
        var options = Options("dmap_small_human", "skin_base", compress);

        var build = async () => await DeformerMapBuilder.BuildAsync(options);

        await build.Should().ThrowAsync<MorphBuildException>();
    }
}
