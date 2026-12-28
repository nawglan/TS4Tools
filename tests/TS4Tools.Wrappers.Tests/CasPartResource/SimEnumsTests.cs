using AwesomeAssertions;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Pins the enum values to the game's own: <c>BodyType</c> in sims/outfits/outfit_enums.pyc, <c>SimRegion</c> in
/// cas/cas_enums.pyc, <c>Species</c>/<c>SpeciesExtended</c>/<c>Gender</c> in sims/sim_info_types.pyc and
/// <c>OccultType</c> in sims/occult/occult_enums.pyc (all in Data/Simulation/Gameplay/simulation.zip).
/// </summary>
public class SimEnumsTests
{
    [Theory]
    [InlineData(59, "FurBody")]
    [InlineData(60, "Ears")]
    [InlineData(61, "Tail")]
    [InlineData(62, "SkinDetailNoseColor")]
    [InlineData(63, "EyeColorSecondary")]
    [InlineData(64, "OccultBrow")]
    [InlineData(65, "OccultEyeSocket")]
    [InlineData(66, "OccultEyeLid")]
    [InlineData(67, "OccultMouth")]
    [InlineData(68, "OccultLeftCheek")]
    [InlineData(69, "OccultRightCheek")]
    [InlineData(70, "OccultNeckScar")]
    [InlineData(71, "ForearmScar")]
    [InlineData(72, "Acne")]
    [InlineData(73, "Fingernail")]
    [InlineData(74, "Toenail")]
    [InlineData(75, "HairColorOverride")]
    [InlineData(76, "Bite")]
    [InlineData(77, "BodyFreckles")]
    [InlineData(78, "BodyHairArm")]
    [InlineData(79, "BodyHairLeg")]
    [InlineData(80, "BodyHairTorsoFront")]
    [InlineData(81, "BodyHairTorsoBack")]
    [InlineData(82, "BodyScarArmLeft")]
    [InlineData(83, "BodyScarArmRight")]
    [InlineData(84, "BodyScarTorsoFront")]
    [InlineData(85, "BodyScarTorsoBack")]
    [InlineData(86, "BodyScarLegLeft")]
    [InlineData(87, "BodyScarLegRight")]
    [InlineData(88, "AttachmentBack")]
    [InlineData(89, "SkinDetailAcnePuberty")]
    [InlineData(90, "ScarFace")]
    [InlineData(91, "BirthmarkFace")]
    [InlineData(92, "BirthmarkTorsoBack")]
    [InlineData(93, "BirthmarkTorsoFront")]
    [InlineData(94, "BirthmarkArms")]
    [InlineData(95, "MoleFace")]
    [InlineData(96, "MoleChestUpper")]
    [InlineData(97, "MoleBackUpper")]
    [InlineData(98, "BirthmarkLegs")]
    [InlineData(99, "StretchMarksFront")]
    [InlineData(100, "StretchMarksBack")]
    [InlineData(101, "Saddle")]
    [InlineData(102, "Bridle")]
    [InlineData(103, "Reins")]
    [InlineData(104, "Blanket")]
    [InlineData(105, "SkinDetailHoofColor")]
    [InlineData(106, "HairMane")]
    [InlineData(107, "HairTail")]
    [InlineData(108, "HairForelock")]
    [InlineData(109, "HairFeathers")]
    [InlineData(110, "Horn")]
    [InlineData(111, "TailBase")]
    [InlineData(112, "BirthmarkOccult")]
    [InlineData(113, "TattooHead")]
    [InlineData(114, "Wings")]
    [InlineData(115, "HeadDeco")]
    [InlineData(116, "SkinSpecularity")]
    [InlineData(117, "BaseLayer")]
    [InlineData(118, "Unused")]
    public void BodyType_HoldsTheGameMembers59To118(int value, string name)
    {
        ((BodyType)value).ToString().Should().Be(name);
        Enum.Parse<BodyType>(name).Should().Be((BodyType)value);
    }

    [Fact]
    public void BodyType_KeepsLegacyNamesForRenamedGameMembers()
    {
        // Game names: 4 TEETH, 9 CUMMERBUND, 29 LIPS_TICK, 37 EYELASHES.
        ((uint)BodyType.Face).Should().Be(4u);
        ((uint)BodyType.Accessories).Should().Be(9u);
        ((uint)BodyType.Lipstick).Should().Be(29u);
        ((uint)BodyType.Mascara).Should().Be(37u);
        ((uint)BodyType.Wings).Should().Be(114u);
        ((uint)BodyType.Unused).Should().Be(118u);
    }

    [Theory]
    [InlineData(BodyType.FurBody, 59)]
    [InlineData(BodyType.Ears, 60)]
    [InlineData(BodyType.Tail, 61)]
    [InlineData(BodyType.SkinDetailNoseColor, 62)]
    [InlineData(BodyType.EyeColorSecondary, 63)]
    public void ExcludePartFlag_BitNIsBodyTypeN(BodyType bodyType, int bit)
    {
        ((uint)bodyType).Should().Be((uint)bit);
        var flag = Enum.Parse<ExcludePartFlag>(bodyType.ToString());
        ((ulong)flag).Should().Be(1ul << bit);
    }

    [Fact]
    public void OccultTypesDisabled_HoldsAllGameOccultTypes()
    {
        ((uint)OccultTypesDisabled.Human).Should().Be(1u);
        ((uint)OccultTypesDisabled.Alien).Should().Be(2u);
        ((uint)OccultTypesDisabled.Vampire).Should().Be(4u);
        ((uint)OccultTypesDisabled.Mermaid).Should().Be(8u);
        ((uint)OccultTypesDisabled.Witch).Should().Be(16u);
        ((uint)OccultTypesDisabled.Werewolf).Should().Be(32u);
        ((uint)OccultTypesDisabled.Fairy).Should().Be(64u);
    }

    [Fact]
    public void SkinToneType_MatchesTheGame()
    {
        // CASSkinToneType in cas/cas_enums.pyc (simulation.zip).
        ((ushort)SkinToneType.All).Should().Be(0);
        ((ushort)SkinToneType.Warm).Should().Be(1);
        ((ushort)SkinToneType.Neutral).Should().Be(2);
        ((ushort)SkinToneType.Cool).Should().Be(3);
        ((ushort)SkinToneType.Misc).Should().Be(4);
    }

    [Fact]
    public void OccultType_MatchesTheGame()
    {
        ((uint)OccultType.Human).Should().Be(1u);
        ((uint)OccultType.Alien).Should().Be(2u);
        ((uint)OccultType.Vampire).Should().Be(4u);
        ((uint)OccultType.Mermaid).Should().Be(8u);
        ((uint)OccultType.Witch).Should().Be(16u);
        ((uint)OccultType.Werewolf).Should().Be(32u);
        ((uint)OccultType.Fairy).Should().Be(64u);
        (OccultType.Human | OccultType.Werewolf).ToString().Should().Be("Human, Werewolf");
    }

    [Fact]
    public void Species_MatchesTheGame()
    {
        ((uint)Species.Invalid).Should().Be(0u);
        ((uint)Species.Human).Should().Be(1u);
        ((uint)Species.Dog).Should().Be(2u);
        ((uint)Species.Cat).Should().Be(3u);
        ((uint)Species.SmallDog).Should().Be(4u);
        ((uint)Species.Fox).Should().Be(5u);
        ((uint)Species.Horse).Should().Be(6u);
    }

    [Theory]
    [InlineData(SimRegion.Eyes, 0u)]
    [InlineData(SimRegion.Nose, 1u)]
    [InlineData(SimRegion.Mouth, 2u)]
    [InlineData(SimRegion.Cheeks, 3u)]
    [InlineData(SimRegion.Chin, 4u)]
    [InlineData(SimRegion.Jaw, 5u)]
    [InlineData(SimRegion.Forehead, 6u)]
    [InlineData(SimRegion.Brows, 8u)]
    [InlineData(SimRegion.Ears, 9u)]
    [InlineData(SimRegion.Head, 10u)]
    [InlineData(SimRegion.FullFace, 12u)]
    [InlineData(SimRegion.Chest, 14u)]
    [InlineData(SimRegion.UpperChest, 15u)]
    [InlineData(SimRegion.Neck, 16u)]
    [InlineData(SimRegion.Shoulders, 17u)]
    [InlineData(SimRegion.UpperArm, 18u)]
    [InlineData(SimRegion.LowerArm, 19u)]
    [InlineData(SimRegion.Hands, 20u)]
    [InlineData(SimRegion.Waist, 21u)]
    [InlineData(SimRegion.Hips, 22u)]
    [InlineData(SimRegion.Belly, 23u)]
    [InlineData(SimRegion.Butt, 24u)]
    [InlineData(SimRegion.Thighs, 25u)]
    [InlineData(SimRegion.LowerLeg, 26u)]
    [InlineData(SimRegion.Feet, 27u)]
    [InlineData(SimRegion.Body, 28u)]
    [InlineData(SimRegion.UpperBody, 29u)]
    [InlineData(SimRegion.LowerBody, 30u)]
    [InlineData(SimRegion.Tail, 31u)]
    [InlineData(SimRegion.Fur, 32u)]
    [InlineData(SimRegion.ForeLegs, 33u)]
    [InlineData(SimRegion.HindLegs, 34u)]
    [InlineData(SimRegion.Invalid, 64u)]
    public void SimRegion_MatchesTheGame(SimRegion region, uint value)
    {
        ((uint)region).Should().Be(value);
    }

    [Theory]
    [InlineData(2u, "Mouth")]
    [InlineData(20u, "Hands")]
    [InlineData(27u, "Feet")]
    [InlineData(33u, "ForeLegs")]
    public void SimRegion_GameAliasValuesPrintTheHumanName(uint value, string name)
    {
        // The game's MUZZLE, FRONTFEET, BACKFEET and WINGS share these values; alias members would print instead.
        ((SimRegion)value).ToString().Should().Be(name);
        Enum.GetNames<SimRegion>().Should().OnlyHaveUniqueItems();
        Enum.GetValues<SimRegion>().Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void AgeGenderFlags_GenderBitsMatchTheGameGender()
    {
        ((uint)AgeGenderFlags.Male).Should().Be(4096u);
        ((uint)AgeGenderFlags.Female).Should().Be(8192u);
    }

    // Source: legacy_references/TS4MorphMaker/src/Enums.cs lines 163-172 (the game scripts have no such enum).
    [Fact]
    public void SimSubRegion_HasTheMorphMakerValues()
    {
        Enum.GetValues<SimSubRegion>().Select(v => (v.ToString(), (uint)v)).Should().Equal(
            ("None", 0u), ("EarsUp", 1u), ("EarsDown", 2u), ("TailLong", 3u), ("TailRing", 4u), ("TailScrew", 5u),
            ("TailStub", 6u));
    }
}
