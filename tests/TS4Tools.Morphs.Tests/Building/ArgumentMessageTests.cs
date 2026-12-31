using AwesomeAssertions;
using TS4Tools.Morphs.BlendGeometry;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Deformers;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.Building;

/// <summary>
/// The argument exceptions of the builders and of the rig lookup. An <see cref="ArgumentOutOfRangeException"/> that
/// holds the value gets a line "Actual value was ..." from .NET, in the current culture, so each site gives the
/// value in its own message only.
/// </summary>
public class ArgumentMessageTests
{
    private static DeformerMapBuildOptions Options(Species species = Species.Human,
        AgeGenderFlags ageGender = AgeGenderFlags.Adult | AgeGenderFlags.Female,
        Physiques physique = Physiques.Average, DeformerMapSize size = DeformerMapSize.Draft)
    {
        var skin = DeformerTestMesh.Grid(4, 4, 1);
        return new DeformerMapBuildOptions
        {
            ShapeKey = DeformerTestMesh.ShapeKey,
            NormalsKey = DeformerTestMesh.NormalsKey,
            SkinBase = skin,
            SkinMorph = DeformerTestMesh.Morph(skin),
            Species = species,
            AgeGender = ageGender,
            Physique = physique,
            Size = size,
        };
    }

    public static TheoryData<string, Action, string> RangeSites()
    {
        var edit = new BoneEdit { BoneHash = 1 };
        return new TheoryData<string, Action, string>
        {
            { "map species", () => _ = DeformerMapBuilder.BuildAsync(Options(species: Species.Fox)), "The species 5 is not Human, Dog, Cat, SmallDog or Horse, the species of TS4 MorphMaker." },
            { "map ages", () => _ = DeformerMapBuilder.BuildAsync(Options(ageGender: (AgeGenderFlags)0x100)), "The ages and genders 0x00000100 hold a flag that AgeGenderFlags does not name." },
            { "map physique", () => _ = DeformerMapBuilder.BuildAsync(Options(physique: (Physiques)10)), "The physique 10 is not 0 to 9 or 100 (Average), the physiques of TS4 MorphMaker." },
            { "map size", () => _ = DeformerMapBuilder.BuildAsync(Options(size: (DeformerMapSize)(-5))), "The size -5 is not Draft or Final." },
            { "bone unit", () => BoneDeltaBuilder.ToAdjustment(edit, (BoneAngleUnit)(-2), BoneSpace.Local, null), "The unit -2 is not a value of BoneAngleUnit (Degrees or Radians)." },
            { "bone space", () => BoneDeltaBuilder.ToAdjustment(edit, BoneAngleUnit.Degrees, (BoneSpace)7, null), "The space 7 is not a value of BoneSpace (Local or Global)." },
            { "bone value", () => BoneDeltaBuilder.ToAdjustment(new BoneEdit { BoneHash = 1, ScaleY = double.NegativeInfinity }, BoneAngleUnit.Degrees, BoneSpace.Local, null), "BoneEdit.ScaleY is -Infinity, and the values of a bone delta must be finite." },
            { "rig species", () => MorphRigs.GetRigName((Species)7, AgeGenderFlags.Adult), "The species 7 has no rig. The species with a rig are Human, Dog, Cat, SmallDog, Fox and Horse." },
            { "rig ages", () => MorphRigs.GetRigName(Species.Human, (AgeGenderFlags)0x80000000), "0x80000000 has flags that are no value of AgeGenderFlags." },
        };
    }

    [Theory]
    [MemberData(nameof(RangeSites))]
    public void ARangeError_GivesItsValueOneTime_InItsOwnMessage(string site, Action act, string message)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            // A culture with another minus sign and other digits for the line that .NET adds.
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            var ex = act.Should().Throw<ArgumentOutOfRangeException>(site).Which;
            ex.ActualValue.Should().BeNull(site);
            ex.Message.Should().Be($"{message} (Parameter '{ex.ParamName}')", site);
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void ANullItemOfAMeshList_IsNamed_BeforeTheTaskStarts()
    {
        var good = new MorphMesh();
        good.Groups.Add(new MorphMeshGroup("g"));
        good.Groups[0].Vertices.Add(new MorphMeshVertex());
        var nullGroup = new MorphMesh();
        nullGroup.Groups.Add(new MorphMeshGroup("g"));
        nullGroup.Groups.Add(null!);
        var nullVertex = new MorphMesh();
        nullVertex.Groups.Add(new MorphMeshGroup("head"));
        nullVertex.Groups[0].Vertices.Add(new MorphMeshVertex());
        nullVertex.Groups[0].Vertices.Add(null!);
        var options = new BlendGeometryBuildOptions("name");

        ((Action)(() => _ = BlendGeometryBuilder.BuildAsync(nullGroup, good, options)))
            .Should().Throw<ArgumentException>().WithParameterName("baseMesh").WithMessage("Group 2 of the base mesh is null.*");
        ((Action)(() => _ = BlendGeometryBuilder.BuildAsync(good, nullGroup, options)))
            .Should().Throw<ArgumentException>().WithParameterName("morphMesh").WithMessage("Group 2 of the morph mesh is null.*");
        ((Action)(() => _ = BlendGeometryBuilder.BuildAsync(good, nullVertex, options)))
            .Should().Throw<ArgumentException>().WithParameterName("morphMesh").WithMessage("Vertex 2 of group 1 ('head') of the morph mesh is null.*");

    }

    [Theory]
    [InlineData(0, "skin-tight base")]
    [InlineData(1, "skin-tight morph")]
    [InlineData(2, "robe base")]
    [InlineData(3, "robe morph")]
    public void ANullGroupOfEachMeshOfADeformerMap_IsNamed_BeforeTheTaskStarts(int slot, string what)
    {
        var skin = DeformerTestMesh.Grid(4, 4, 1);
        var meshes = new[] { skin, DeformerTestMesh.Morph(skin), DeformerTestMesh.Copy(skin), DeformerTestMesh.Morph(skin) };
        meshes[slot].Groups.Add(null!);
        int last = meshes[slot].Groups.Count;
        var options = new DeformerMapBuildOptions
        {
            ShapeKey = DeformerTestMesh.ShapeKey,
            NormalsKey = DeformerTestMesh.NormalsKey,
            SkinBase = meshes[0],
            SkinMorph = meshes[1],
            RobeBase = meshes[2],
            RobeMorph = meshes[3],
        };

        ((Action)(() => _ = DeformerMapBuilder.BuildAsync(options)))
            .Should().Throw<ArgumentException>().WithParameterName(nameof(options)).WithMessage($"Group {last} of the {what} mesh is null.*");
    }
}
