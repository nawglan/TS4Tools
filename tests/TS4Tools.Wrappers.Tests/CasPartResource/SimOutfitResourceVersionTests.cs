// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SimOutfitResource.cs lines 66-174 (baseline layout)
// Versions 0x15-0x26 have no legacy code: the fixtures below follow the layouts derived from the Sims 4 Studio
// SimInfoResource field names plus byte analysis, verified against every resource of each version in the
// installed game (see SimOutfitResource). No game data is embedded; all bytes are synthetic.

using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Version-branch tests for <see cref="SimOutfitResource"/>: one synthetic fixture per layout, written here
/// independently of the wrapper, checked for field values and a byte-identical rewrite.
/// </summary>
public class SimOutfitResourceVersionTests
{
    private static readonly ResourceKey TestKey = new(SimOutfitResource.TypeId, 0, 0x1234);

    /// <summary>Writes a SIMO with the layout of <paramref name="version"/> and distinct values in every field.</summary>
    private static byte[] BuildFixture(uint version)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0u); // TGI offset, patched below
        for (int i = 0; i < 8; i++) w.Write(0.125f * (i + 1)); // physique
        w.Write(0x10u); // age: young adult
        w.Write(0x2000u); // gender: female
        if (version >= 0x15) w.Write(3u); // species
        if (version >= 0x16) w.Write(0x20u); // U2
        if (version >= 0x20)
        {
            w.Write(2); // pronoun count
            w.Write(3); w.Write("she"u8.ToArray());
            w.Write(0); // empty pronoun
        }
        w.Write(0x2F5Aul); // skin tone
        if (version >= 0x1C) w.Write(-0.05f); // skin tone value shift
        if (version >= 0x18)
        {
            w.Write((byte)1); // pelt layers
            w.Write(0x1C50Cul); w.Write(0xFFA06534u);
        }
        w.Write((byte)2); w.Write((byte)0); w.Write((byte)1); // sculpts
        w.Write((byte)1); w.Write((byte)2); w.Write(0.25f); // face modifiers
        w.Write((byte)1); w.Write((byte)2); w.Write(0.5f); // body modifiers
        if (version >= 0x25)
        {
            w.Write((byte)1); w.Write((byte)2); w.Write(0.75f); // aged face modifiers
            w.Write((byte)0); // aged body modifiers
        }
        w.Write(0x6B77251Au); w.Write(0.1f); w.Write(0x1122334455667788ul); w.Write(0xFFFFFFFFu); w.Write(1u); // voice block
        w.Write(1); // outfit categories
        w.Write((byte)5); w.Write(7u); w.Write(1); // category 5, U 7, 1 outfit
        w.Write(0xABCDul); // outfit id
        if (version >= 0x26)
        {
            w.Write(3); w.Write(0x433EFFFFDE2ul); w.Write(0x1E000000600ul); w.Write(0ul);
        }
        else
        {
            w.Write(0x433EFFFFDE2ul);
            if (version >= 0x17) w.Write(0x1E000000600ul);
        }
        w.Write((byte)1); // match hair style
        w.Write(2); // parts
        for (byte p = 0; p < 2; p++)
        {
            w.Write(p); w.Write(2u + p); // TGI index, body type
            if (version >= 0x1C) w.Write(0x4000000000000000ul + p);
            if (version >= 0x21) w.Write(0x99ul + p);
            if (version >= 0x25) w.Write((byte)(p + 1));
        }
        w.Write((byte)0); // genetic sculpts
        w.Write((byte)0); // genetic face modifiers
        w.Write((byte)0); // genetic body modifiers
        for (int i = 0; i < 4; i++) w.Write(0.5f * i); // genetic physique
        w.Write((byte)1); w.Write((byte)0); w.Write(2u); // genetic parts: index, body type
        if (version >= 0x25) { w.Write(0x4000000000000000ul); w.Write((byte)1); }
        if (version >= 0x20) { w.Write((byte)1); w.Write((byte)1); w.Write(28u); } // growth parts
        w.Write(0x6B77251Au); w.Write(0.2f); // genetic voice
        if (version >= 0x20) w.Write(63u); else w.Write((byte)3); // flags
        w.Write(0x62BDul); // aspiration
        w.Write((byte)2); w.Write(0x2386ul); w.Write(0x6D0Dul); // traits
        long tgiStart = ms.Position;
        w.Write((byte)2);
        w.Write(0x240Cul); w.Write(0u); w.Write(0x034AEECBu);
        w.Write(0x5F68ul); w.Write(0u); w.Write(0x034AEECBu);
        ms.Position = 4;
        w.Write((uint)(tgiStart - 8));
        return ms.ToArray();
    }

    public static TheoryData<uint> VerifiedNewVersions => [0x15, 0x16, 0x17, 0x18, 0x1B, 0x1C, 0x20, 0x21, 0x25, 0x26];

    [Theory]
    [MemberData(nameof(VerifiedNewVersions))]
    public void NewVersion_RoundTripsByteIdentical(uint version)
    {
        byte[] data = BuildFixture(version);

        var resource = new SimOutfitResource(TestKey, data);

        resource.Version.Should().Be(version);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [MemberData(nameof(VerifiedNewVersions))]
    public void NewVersion_ReadsFieldValues(uint version)
    {
        var r = new SimOutfitResource(TestKey, BuildFixture(version));

        r.Unknown8.Should().Be(1.0f);
        r.Age.Should().Be((AgeGenderFlags)0x10);
        r.Gender.Should().Be((AgeGenderFlags)0x2000);
        r.Species.Should().Be(Species.Cat);
        r.U2.Should().Be(version >= 0x16 ? OccultType.Werewolf : OccultType.None);
        r.Pronouns.Should().Equal(version >= 0x20 ? ["she", ""] : Array.Empty<string>());
        r.SkinToneReference.Should().Be(0x2F5Aul);
        r.SkinToneValShift.Should().Be(version >= 0x1C ? -0.05f : 0f);
        r.PeltLayers.Should().Equal(version >= 0x18 ? [new PeltLayer(0x1C50C, 0xFFA06534)] : Array.Empty<PeltLayer>());
        r.Unknown9.Should().Equal(0, 1);
        r.SliderReferences1.Should().Equal(new SliderReference(2, 0.25f));
        r.SliderReferences2.Should().Equal(new SliderReference(2, 0.5f));
        r.AgedFaceModifiers.Should().Equal(version >= 0x25 ? [new SliderReference(2, 0.75f)] : Array.Empty<SliderReference>());
        BinaryPrimitives.ReadUInt32LittleEndian(r.Unknown10).Should().Be(0x6B77251Au);

        var category = r.Unknown11.Should().ContainSingle().Subject;
        category.BlockIndex.Should().Be(5);
        category.Unknown1.Should().Be(7u);
        var outfit = category.UnknownReferenceList.Should().ContainSingle().Subject;
        outfit.OutfitId.Should().Be(0xABCDul);
        outfit.MatchHairStyle.Should().Be(1);
        if (version >= 0x26)
        {
            outfit.OutfitFlagsArray.Should().Equal(0x433EFFFFDE2ul, 0x1E000000600ul, 0ul);
        }
        else
        {
            outfit.OutfitFlags.Should().Be(0x433EFFFFDE2ul);
            outfit.OutfitFlagsHigh.Should().Be(version >= 0x17 ? 0x1E000000600ul : 0ul);
        }
        outfit.UnknownReference2List.Should().HaveCount(2);
        var part = outfit.UnknownReference2List[1];
        part.TgiIndex.Should().Be(1);
        part.BodyType.Should().Be(BodyType.Head);
        part.ColorShift.Should().Be(version >= 0x1C ? 0x4000000000000001ul : 0ul);
        part.ObjectId.Should().Be(version >= 0x21 ? 0x9Aul : 0ul);
        part.LayerId.Should().Be(version >= 0x25 ? (byte)2 : (byte)0);

        if (version >= 0x25)
        {
            r.SliderReferences5.Should().BeEmpty();
            r.GeneticParts.Should().Equal(new GeneticPartReference(0, BodyType.Hair, 0x4000000000000000, 1));
        }
        else
        {
            r.GeneticParts.Should().BeEmpty();
            r.SliderReferences5.Should().ContainSingle().Which.Index.Should().Be(0);
        }
        r.GrowthParts.Should().Equal(version >= 0x20 ? [new OutfitUnknownReference2(1, BodyType.FacialHair)] : Array.Empty<OutfitUnknownReference2>());
        r.Unknown13.Should().HaveCount(version >= 0x20 ? 12 : 9);
        r.Unknown13[8].Should().Be(version >= 0x20 ? (byte)63 : (byte)3);
        r.CaspReference.Should().Be(0x62BDul);
        r.DataReferenceList.Should().Equal(0x2386ul, 0x6D0Dul);
        r.TgiList.Should().HaveCount(2);
        r.TgiList[1].Instance.Should().Be(0x5F68ul);
    }

    [Theory]
    [InlineData(OccultType.Human, 1u)]
    [InlineData(OccultType.Alien, 2u)]
    [InlineData(OccultType.Vampire, 4u)]
    [InlineData(OccultType.Mermaid, 8u)]
    [InlineData(OccultType.Witch, 16u)]
    [InlineData(OccultType.Werewolf, 32u)]
    [InlineData(OccultType.Fairy, 64u)]
    public void OccultType_WritesTheGameBitAndReadsItBack(OccultType occult, uint bits)
    {
        var r = new SimOutfitResource(TestKey, BuildFixture(0x16));
        r.U2 = occult;

        var reparsed = new SimOutfitResource(TestKey, r.Data);

        reparsed.U2.Should().Be(occult);
        ((uint)reparsed.U2).Should().Be(bits);
        reparsed.Data.ToArray().Should().Equal(r.Data.ToArray());
    }

    [Fact]
    public void LegacyVersion_FixtureRoundTripsAndKeepsLegacyView()
    {
        byte[] data = BuildFixture(0x12);

        var r = new SimOutfitResource(TestKey, data);

        r.Species.Should().Be(0u);
        var outfit = r.Unknown11[0].UnknownReferenceList[0];
        outfit.UnknownBlob.Should().HaveCount(17);
        BinaryPrimitives.ReadUInt64LittleEndian(outfit.UnknownBlob).Should().Be(0xABCDul);
        outfit.UnknownBlob[16].Should().Be(1);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void ModifiedNewVersion_RewritesAndReparses()
    {
        var r = new SimOutfitResource(TestKey, BuildFixture(0x26));
        r.Pronouns[1] = "her";
        r.PeltLayers.Add(new PeltLayer(0x26F88, 0xFF785445));
        r.Unknown11[0].UnknownReferenceList[0].OutfitFlagsArray.Add(0x55ul);

        var reparsed = new SimOutfitResource(TestKey, r.Data);

        reparsed.Pronouns.Should().Equal("she", "her");
        reparsed.PeltLayers.Should().HaveCount(2);
        reparsed.Unknown11[0].UnknownReferenceList[0].OutfitFlagsArray.Should().HaveCount(4);
        reparsed.TgiList.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(0x19u)]
    [InlineData(0x1Au)]
    [InlineData(0x1Du)]
    [InlineData(0x1Fu)]
    [InlineData(0x22u)]
    [InlineData(0x24u)]
    [InlineData(0x27u)]
    public void UnverifiedVersion_IsRefused(uint version)
    {
        byte[] data = BuildFixture(0x26);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new SimOutfitResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>().Which.Version.Should().Be(version);
    }

    [Fact]
    public void NewVersion_LayoutNotEndingAtTgiList_Throws()
    {
        // One byte the 0x16 layout does not know sits before the TGI list: it must be refused, not dropped.
        byte[] fixture = BuildFixture(0x16);
        int tgiStart = (int)BinaryPrimitives.ReadUInt32LittleEndian(fixture.AsSpan(4)) + 8;
        byte[] data = [.. fixture.AsSpan(0, tgiStart), 0x00, .. fixture.AsSpan(tgiStart)];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)(tgiStart + 1 - 8));

        var act = () => new SimOutfitResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*TGI list*");
    }

    [Fact]
    public void NewVersion_InvalidUtf8Pronoun_Throws()
    {
        byte[] data = BuildFixture(0x20);
        int she = data.AsSpan().IndexOf("she"u8);
        data[she] = 0xFF;

        var act = () => new SimOutfitResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*UTF-8*");
    }

    [Fact]
    public void Serialize_Unknown13OfWrongSizeForVersion_Throws()
    {
        var r = new SimOutfitResource(TestKey, BuildFixture(0x1C));
        r.Version = 0x20; // 0x20 needs a 12-byte Unknown13, the parsed one has 9

        var act = () => r.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*Unknown13*");
    }


    [Fact]
    public void Serialize_PronounLongerThanParserAccepts_Throws()
    {
        var r = new SimOutfitResource(TestKey, BuildFixture(0x26));
        r.Pronouns[1] = new string('a', 1025);

        FluentActions.Invoking(() => r.Data).Should().Throw<InvalidOperationException>().WithMessage("*at most 1024*");
    }

    [Fact]
    public void Serialize_PronounWithLoneSurrogate_ThrowsInvalidOperation()
    {
        var r = new SimOutfitResource(TestKey, BuildFixture(0x26));
        r.Pronouns[1] = "\uD800";

        FluentActions.Invoking(() => r.Data).Should().Throw<InvalidOperationException>().WithMessage("*not valid Unicode*");
    }

    // Kept-only versions (DECISIONS.md D-0026): the game has 0x12, 0x14 and the newer versions above. TS4 MorphMaker
    // makes no sim outfit. The other legacy layout versions are written only for a resource that was loaded with them.

    public static TheoryData<uint> KeptOnlyVersions => [0x00, 0x01, 0x11, 0x13];

    // Offset of the age in every layout: version, TGI offset, eight physique floats.
    private const int AgeOffset = 8 + 32;

    [Theory]
    [MemberData(nameof(KeptOnlyVersions))]
    public void KeptOnlyVersion_LoadedWithIt_GivesBackItsBytes_AfterAnEditAndAfterAChangeAwayAndBack(uint version)
    {
        var data = BuildFixture(version);
        var r = new SimOutfitResource(TestKey, data);

        r.Data.ToArray().Should().Equal(data);

        r.Age = AgeGenderFlags.Adult;
        var edited = (byte[])data.Clone();
        BitConverter.TryWriteBytes(edited.AsSpan(AgeOffset), (uint)AgeGenderFlags.Adult);
        r.Data.ToArray().Should().Equal(edited);

        r.Version = 0x14;
        var as14 = (byte[])edited.Clone();
        BitConverter.TryWriteBytes(as14.AsSpan(0), 0x14u);
        r.Data.ToArray().Should().Equal(as14);
        r.Version = version;
        r.Data.ToArray().Should().Equal(edited);
    }

    [Theory]
    [MemberData(nameof(KeptOnlyVersions))]
    public void KeptOnlyVersion_NewOrLoadedWithAnotherVersion_IsRefusedByTheWriter(uint version)
    {
        var fresh = new SimOutfitResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var game = new SimOutfitResource(TestKey, BuildFixture(0x12));
        var latest = new SimOutfitResource(TestKey, BuildFixture(0x26));
        var otherKept = new SimOutfitResource(TestKey, BuildFixture(version == 0x13 ? 0x11u : 0x13u));

        foreach (var r in new[] { fresh, game, latest, otherKept })
        {
            r.Version = version;
            var act = () => r.Data;

            act.Should().Throw<InvalidOperationException>().WithMessage(
                $"SimOutfit: Version is 0x{version:X}. The game has sim outfits of version 0x12, 0x14, 0x15 to 0x18, 0x1B, 0x1C, 0x20, 0x21, 0x25 and 0x26, and TS4 MorphMaker makes no sim outfit. Version 0x{version:X} is written only for a sim outfit that was loaded with it. Set Version to one of the versions of the game, for example 0x14 (the same layout).");
        }
    }

    [Theory]
    [InlineData(0x12u)]
    [InlineData(0x14u)]
    public void GameVersionOfTheLegacyLayout_IsWrittenForANewResourceAndForAKeptOnlyResource(uint version)
    {
        var fresh = new SimOutfitResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = version };
        new SimOutfitResource(TestKey, fresh.Data).Version.Should().Be(version);

        var kept = new SimOutfitResource(TestKey, BuildFixture(0x13));
        kept.Version = version;
        kept.Data.ToArray().Should().Equal(BuildFixture(version));
    }

    [Theory]
    [MemberData(nameof(VerifiedNewVersions))]
    public void GameVersion_IsWrittenAfterAChangeFromAKeptOnlyVersion(uint version)
    {
        // The newer layouts add fields: a resource of a kept-only version that is set to one of them writes and reads
        // back with that version (Unknown13 grows to 12 bytes from 0x20).
        var r = new SimOutfitResource(TestKey, BuildFixture(0x01)) { Version = version };
        if (version >= 0x20)
            r.Unknown13 = [.. r.Unknown13, 0, 0, 0];

        new SimOutfitResource(TestKey, r.Data).Version.Should().Be(version);
    }
}
