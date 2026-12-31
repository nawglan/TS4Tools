// Source: legacy_references/TS4MorphMaker/src/Enums.cs lines 26-33 (the Species enum of MorphMaker: LittleDog = 4,
// Werewolf = 5, Horse = 6), MakeDMAP.cs lines 331-336 (the species of a deformer map) and 547-560 (the map header),
// with Species and SpeciesExtended in simulation/sims/sim_info_types of the game scripts (INVALID 0, HUMAN 1, DOG 2,
// CAT 3, SMALLDOG 4, FOX 5, HORSE 6). MorphMaker issue 8 shows a horse preset that is written as a fox because the
// editor stores a list position as a species. These tests show that the builders store the species of the game, never
// the Werewolf value 5 of MorphMaker, and that the original MorphMaker writes 6 for a horse map and 4 for a small dog
// map in the header (checked with the oracle of the port: Horse gives 6, LittleDog 4, Dog 2, Cat 3, Human 1).

using AwesomeAssertions;
using TS4Tools.Morphs.Deformers;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Morphs.Tests.Deformers;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Morphs.Tests.Building;

public class SpeciesValueTests
{
    [Fact]
    public void TheSpeciesEnum_HasTheValuesOfTheGameScripts()
    {
        ((uint)Species.Invalid).Should().Be(0);
        ((uint)Species.Human).Should().Be(1);
        ((uint)Species.Dog).Should().Be(2);
        ((uint)Species.Cat).Should().Be(3);
        ((uint)Species.SmallDog).Should().Be(4);
        ((uint)Species.Fox).Should().Be(5);
        ((uint)Species.Horse).Should().Be(6);
    }

    [Theory]
    [InlineData(Species.Human, 1u)]
    [InlineData(Species.Dog, 2u)]
    [InlineData(Species.Cat, 3u)]
    [InlineData(Species.SmallDog, 4u)]
    [InlineData(Species.Horse, 6u)]
    public async Task DeformerMapBuilder_StoresTheSpeciesOfTheGameInTheHeader(Species species, uint value)
    {
        var skin = DeformerTestMesh.Grid(24, 40, seed: 1);
        var result = await DeformerMapBuilder.BuildAsync(new DeformerMapBuildOptions
        {
            SkinBase = skin,
            SkinMorph = DeformerTestMesh.Morph(skin),
            Species = species,
            AgeGender = AgeGenderFlags.Adult | AgeGenderFlags.Female,
            Physique = Physiques.Average,
            ShapeKey = new ResourceKey(DeformerMapResource.TypeId, 0, 0x11),
            NormalsKey = new ResourceKey(DeformerMapResource.TypeId, 0, 0x22),
        }, cancellationToken: TestContext.Current.CancellationToken);

        // Read the bytes back, as a file: the species is the fifth uint32 of the header (DMAP.cs lines 81-85).
        foreach (var built in new[] { result.Shape, result.Normals })
        {
            var map = new DeformerMapResource(built.Key, built.Data);
            ((uint)map.Species).Should().Be(value);
            BitConverter.ToUInt32(built.Data.Span.Slice(16, 4)).Should().Be(value);
        }
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(5u)]
    [InlineData(7u)]
    [InlineData(0xFFFFFFFFu)]
    public async Task DeformerMapBuilder_RefusesAValueThatIsNotACommonGameSpecies(uint value)
    {
        // 5 is the Werewolf of MorphMaker and the Fox of the game: the builder takes neither.
        var skin = DeformerTestMesh.Grid(24, 40, seed: 1);
        var options = new DeformerMapBuildOptions { ShapeKey = DeformerTestMesh.ShapeKey, NormalsKey = DeformerTestMesh.NormalsKey, SkinBase = skin, SkinMorph = DeformerTestMesh.Morph(skin), Species = (Species)value };

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => DeformerMapBuilder.BuildAsync(options, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(Species.Human, AgeGenderFlags.Adult, "auRig")]
    [InlineData(Species.Dog, AgeGenderFlags.Adult, "adRig")]
    [InlineData(Species.Cat, AgeGenderFlags.Adult, "acRig")]
    [InlineData(Species.SmallDog, AgeGenderFlags.Adult, "alRig")]
    [InlineData(Species.Fox, AgeGenderFlags.Adult, "axRig")]
    [InlineData(Species.Horse, AgeGenderFlags.Adult, "ahRig")]
    [InlineData(Species.Horse, AgeGenderFlags.Child, "chRig")]
    public void MorphRigs_MapsEachGameSpeciesToItsRig(Species species, AgeGenderFlags age, string rig)
    {
        MorphRigs.GetRigName(species, age).Should().Be(rig);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(7u)]
    public void MorphRigs_RefusesAValueThatIsNotAGameSpecies(uint value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MorphRigs.GetRigName((Species)value, AgeGenderFlags.Adult));
    }
}
