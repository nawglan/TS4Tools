using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="SimHotspotControlResource"/> (0x8B18FF6E).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt line 163 lists the type only as UNKN .bnry.
/// - Layout verified against all 2,226 game resources (versions 11, 14 and 15, 839 distinct contents); see the remarks
///   of <see cref="SimHotspotControlResource"/>. The bytes below are synthetic and follow that layout. Their values come
///   from game data, for example 8B18FF6E:00000000:0000000000001FFB, which is version 11 in ClientFullBuild0 and
///   version 15 in ClientDeltaBuild0.
/// - Some names are those of the Sims4Studio exports (SimHotspotControlResource) of 1FFB and 2029 (version 15); their
///   real bytes are checked below. The other names, the enums and the write order come from TS4 MorphMaker
///   (legacy_references/TS4MorphMaker/src/HOTC.cs lines 59-79, 102-122 and 191-225).
/// - The writer builds the bytes from the fields, so an unchanged resource writes its original bytes.
/// </summary>
public class SimHotspotControlResourceTests
{
    private static readonly ResourceKey Key = new(SimHotspotControlResource.TypeId, 0, 0x1FFB);

    private const ulong Texture = 0xCA5002EA7F070803;

    private static readonly SimHotspotControlItem Item1 = new(
        (HotspotViewAngles)7, 0, 0.8f, 1.2f, 0xB0B635672CC1D594, 0x2B65B21C, 0xD69C1B17AA814F11, 0x491109EC1C455DF6);

    private static readonly SimHotspotControlItem Item2 = new((HotspotViewAngles)24, 1, 1.4f, 1.2f, 0x6969DBF365ECCCFA, 0, 0, 0x491109EC1C455DF6);

    /// <summary>Header size before the item count, per version.</summary>
    private static int HeaderSize(uint version) => version switch { 11 => 27, 14 => 36, _ => 40 };

    private static byte[] Hotspot(uint version, params SimHotspotControlItem[] items) => Hotspot(version, 32u, items);

    private static byte[] Hotspot(uint version, uint occultTypes, params SimHotspotControlItem[] items)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x2078u);                       // female, teen to elder
        if (version >= 14)
            w.Write(1u);                        // species
        if (version >= 15)
            w.Write(occultTypes);               // occultTypes
        w.Write((byte)1);                       // level
        w.Write((byte)100);                     // colorId
        w.Write((byte)4);                       // cursor
        w.Write(9u);                            // region
        if (version >= 14)
        {
            w.Write(3u);                        // subRegion
            w.Write((byte)2);                   // restrictToGender
        }
        w.Write(Texture);
        w.Write(19u);                           // unknown6
        w.Write((byte)items.Length);
        foreach (var s in items)
        {
            w.Write((byte)s.ViewAngles);
            w.Write(s.Flip);
            w.Write(s.Unknown3);
            w.Write(s.Unknown4);
            w.Write(s.ModifierInstanceId1);
            w.Write(s.ModifierInstanceId2);
            w.Write(s.ModifierInstanceId3);
            w.Write(s.ModifierInstanceId4);
        }
        return ms.ToArray();
    }

    [Theory]
    [InlineData(11u, 112)]
    [InlineData(14u, 121)]
    [InlineData(15u, 125)]
    public void Parse_ReadsEveryField(uint version, int expectedLength)
    {
        var data = Hotspot(version, Item1, Item2);
        data.Should().HaveCount(expectedLength);      // the sizes of game resources with two items

        var hotspot = new SimHotspotControlResource(Key, data);

        hotspot.IsEmpty.Should().BeFalse();
        hotspot.Version.Should().Be(version);
        hotspot.AgeGenderFlags.Should().Be(AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult |
                                           AgeGenderFlags.Elder | AgeGenderFlags.Female);
        hotspot.Species.Should().Be(version >= 14 ? Species.Human : null);
        hotspot.OccultTypes.Should().Be(version >= 15 ? OccultType.Werewolf : null);
        hotspot.Level.Should().Be(HotspotLevel.Micro);
        hotspot.ColorId.Should().Be(100);
        hotspot.Cursor.Should().Be(HotspotCursor.Diagonal);
        hotspot.Region.Should().Be(SimRegion.Ears);
        hotspot.SubRegion.Should().Be(version >= 14 ? SimSubRegion.TailLong : null);
        hotspot.RestrictToGender.Should().Be(version >= 14 ? HotspotGenderRestriction.Female : null);
        hotspot.CasHotSpotAtlasKey.Should().Be(Texture);
        hotspot.Unknown6.Should().Be(19u);
        hotspot.Items.Should().Equal(Item1, Item2);
    }

    /// <summary>8B18FF6E:00000000:0000000000001FFB from Data/Client/ClientDeltaBuild0.package (version 15, "Chin").</summary>
    private static byte[] Export1FFB() => Convert.FromHexString(
        "0F0000007820000001000000000000000064010400000000000000000308077FEA0250CA01000000020700CDCC4C3F9A99993F94D5C12C67" +
        "35B6B01CB2652B01114F81AA171B9CD60261F65D451CEC0009491118013333B33F9A99993FFACCEC65F3DB69909027336ECE6869B3AA171B" +
        "9CD60261F65D451CEC00094911");

    /// <summary>8B18FF6E:00000000:0000000000002029 from Data/Client/ClientDeltaBuild0.package (version 15, "Forehead").</summary>
    private static byte[] Export2029() => Convert.FromHexString(
        "0F000000782000000100000000000000005001060000000000000000EF9FAF0E2E52CD590B0000000207000000803F0000803F9461832C15" +
        "21105CA4815499E2353B8C1789DDF53FD2F4C1C10C5085465DCFF418010000803F0000803F17AFD11497EB809B9B13E4C1391DFFED1789DD" +
        "F53FD2F4C1C10C5085465DCFF4");

    [Fact]
    public void Parse_ExportedHotspots_MatchSims4StudioExports()
    {
        // Sims4Studio 1FFB: AgeGenderFlags 0x2078, Species "Human", OccultTypes 0, U2 0x04016400, U3 0, U4 0,
        // CASHotSpotAtlasKey 0xCA5002EA7F070803, U5 1, Items [{U1 7, U2 0, F1 0.8, F2 1.2, modifiers 0xB0B635672CC1D594,
        // 0x814F11012B65B21C, 0xF66102D69C1B17AA, 0x11490900EC1C455D}, {U1 24, U2 1, F1 1.4, F2 1.2, modifiers
        // 0x9069DBF365ECCCFA, 0xB36968CE6E332790, 0xF66102D69C1B17AA, 0x11490900EC1C455D}].
        var data = Export1FFB();
        var hotspot = new SimHotspotControlResource(Key, data);

        hotspot.Version.Should().Be(15u);
        hotspot.AgeGenderFlags.Should().Be((AgeGenderFlags)0x2078);
        hotspot.Species.Should().Be(Species.Human);
        hotspot.OccultTypes.Should().Be(0u);
        // Sims4Studio U2 0x04016400 = bytes 00 64 01 04: Level, ColorId, Cursor and the low byte of Region.
        hotspot.Level.Should().Be(HotspotLevel.Normal);
        hotspot.ColorId.Should().Be(0x64);
        hotspot.Cursor.Should().Be(HotspotCursor.HorizontalAndVerticalArrows);
        hotspot.Region.Should().Be(SimRegion.Chin);                 // chin
        hotspot.SubRegion.Should().Be(SimSubRegion.None);
        hotspot.RestrictToGender.Should().Be(HotspotGenderRestriction.None);
        hotspot.CasHotSpotAtlasKey.Should().Be(0xCA5002EA7F070803ul);
        hotspot.Unknown6.Should().Be(1u);
        hotspot.Items.Should().Equal(
            new SimHotspotControlItem(HotspotViewAngles.Front | HotspotViewAngles.ThreeQuarterRight | HotspotViewAngles.ThreeQuarterLeft, 0, 0.800000012f, 1.20000005f,
                0xB0B635672CC1D594, 0x814F11012B65B21C, 0xF66102D69C1B17AA, 0x11490900EC1C455D),
            new SimHotspotControlItem(HotspotViewAngles.ProfileRight | HotspotViewAngles.ProfileLeft, 1, 1.39999998f, 1.20000005f,
                0x9069DBF365ECCCFA, 0xB36968CE6E332790, 0xF66102D69C1B17AA, 0x11490900EC1C455D));
        hotspot.Data.ToArray().Should().Equal(data);

        // Sims4Studio 2029: U2 0x06015000, CASHotSpotAtlasKey 0x59CD522E0EAF9FEF, U5 11, F1 and F2 1 in both items.
        var forehead = new SimHotspotControlResource(Key, Export2029());
        forehead.ColorId.Should().Be(0x50);
        forehead.Cursor.Should().Be(HotspotCursor.HorizontalAndVerticalArrows);
        forehead.Region.Should().Be(SimRegion.Forehead);                // forehead
        forehead.CasHotSpotAtlasKey.Should().Be(0x59CD522E0EAF9FEFul);
        forehead.Unknown6.Should().Be(11u);
        forehead.Items.Should().HaveCount(2);
        forehead.Items[1].Should().Be(new SimHotspotControlItem((HotspotViewAngles)24, 1, 1f, 1f,
            0x9B80EB9714D1AF17, 0xEDFF1D39C1E4139B, 0xC1F4D23FF5DD8917, 0xF4CF5D4685500CC1));
    }

    [Theory]
    [InlineData(11u, 28)]
    [InlineData(14u, 37)]
    [InlineData(15u, 41)]
    public void Parse_NoItems_IsAccepted(uint version, int expectedLength)
    {
        var data = Hotspot(version);
        data.Should().HaveCount(expectedLength);

        var hotspot = new SimHotspotControlResource(Key, data);

        hotspot.Items.Should().BeEmpty();
        hotspot.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(14u)]
    [InlineData(15u)]
    public void RoundTrip_IsByteIdentical(uint version)
    {
        var data = Hotspot(version, Item1, Item2, Item1);

        new SimHotspotControlResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var hotspot = new SimHotspotControlResource(Key, ReadOnlyMemory<byte>.Empty);

        hotspot.IsEmpty.Should().BeTrue();
        hotspot.Version.Should().Be(0u);
        hotspot.Items.Should().BeEmpty();
        hotspot.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(10u)]
    [InlineData(12u)]
    [InlineData(13u)]
    [InlineData(16u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Hotspot(15, Item1);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new SimHotspotControlResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(14u)]
    [InlineData(15u)]
    public void Parse_EveryTruncation_IsRefused(uint version)
    {
        var data = Hotspot(version, Item1, Item2);

        for (int length = 1; length < data.Length; length++)
        {
            var act = () => new SimHotspotControlResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"a length of {length} of {data.Length} is truncated");
        }
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(15u)]
    public void Parse_TrailingBytes_IsRefused(uint version)
    {
        byte[] data = [.. Hotspot(version, Item1), 0];

        var act = () => new SimHotspotControlResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(11u, 3)]
    [InlineData(14u, 3)]
    [InlineData(15u, 0xFF)]
    public void Parse_ItemCountLargerThanData_IsRefused(uint version, byte count)
    {
        var data = Hotspot(version, Item1, Item2);
        data[HeaderSize(version)].Should().Be(2);
        data[HeaderSize(version)] = count;

        var act = () => new SimHotspotControlResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*items*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        SimHotspotControlResource.TypeId.Should().Be(0x8B18FF6E);
        registry.GetWrapperType(SimHotspotControlResource.TypeId).Should().Be<SimHotspotControlResourceFactory>();

        var data = Hotspot(15, Item1);
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<SimHotspotControlResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new SimHotspotControlResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<SimHotspotControlResource>().Which.IsEmpty.Should().BeTrue();
    }

    /// <summary>
    /// The enum values of TS4 MorphMaker (legacy_references/TS4MorphMaker/src/HOTC.cs lines 191-225).
    /// </summary>
    [Fact]
    public void Enums_HaveTheValuesOfMorphMaker()
    {
        Enum.GetValues<HotspotLevel>().Select(v => (byte)v).Should().Equal(0, 1, 2);
        Enum.GetNames<HotspotLevel>().Should().Equal("Normal", "Micro", "TopLevel");
        Enum.GetValues<HotspotViewAngles>().Select(v => (byte)v).Should().Equal(0, 1, 2, 4, 8, 16, 32);
        Enum.GetNames<HotspotViewAngles>().Should().Equal(
            "None", "Front", "ThreeQuarterRight", "ThreeQuarterLeft", "ProfileRight", "ProfileLeft", "Back");
        typeof(HotspotViewAngles).GetCustomAttribute<FlagsAttribute>().Should().NotBeNull();
        Enum.GetValues<HotspotGenderRestriction>().Select(v => (byte)v).Should().Equal(0, 1, 2);
        Enum.GetNames<HotspotGenderRestriction>().Should().Equal("None", "Male", "Female");
        Enum.GetValues<HotspotCursor>().Select(v => (byte)v).Should().Equal(0, 1, 2, 3, 4, 5);
        Enum.GetNames<HotspotCursor>().Should().Equal(
            "None", "HorizontalAndVerticalArrows", "HorizontalArrows", "VerticalArrows", "Diagonal", "Rotation");
    }

    [Fact]
    public void Parse_Version15_OccultFairy_ReadsEveryNamedField()
    {
        // OccultTypes 64 is the game's OccultType.FAIRY (simulation/sims/occult/occult_enums). The other values are
        // the fixture values of Hotspot().
        var data = Hotspot(15, 64u, Item1);

        var hotspot = new SimHotspotControlResource(Key, data);

        hotspot.OccultTypes.Should().Be(OccultType.Fairy);
        hotspot.Species.Should().Be(Species.Human);
        hotspot.Level.Should().Be(HotspotLevel.Micro);
        hotspot.ColorId.Should().Be(100);
        hotspot.Cursor.Should().Be(HotspotCursor.Diagonal);
        hotspot.SubRegion.Should().Be(SimSubRegion.TailLong);
        hotspot.RestrictToGender.Should().Be(HotspotGenderRestriction.Female);
        hotspot.Unknown6.Should().Be(19u);
        hotspot.Items.Should().Equal(Item1);
        hotspot.Items[0].ViewAngles.Should().Be(
            HotspotViewAngles.Front | HotspotViewAngles.ThreeQuarterRight | HotspotViewAngles.ThreeQuarterLeft);
        hotspot.Data.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// A version 11 resource has no species, sub-region or gender restriction. TS4 MorphMaker reads them anyway
    /// (HOTC.cs lines 63, 69 and 70), so it reads 9 bytes too many and runs past the end of this resource: its layout
    /// needs 37 bytes before the item count, and version 11 has 27. The wrapper reads it to the end.
    /// </summary>
    [Fact]
    public void Parse_Version11_ReadsTheLayoutThatMorphMakerCannotRead()
    {
        var data = Hotspot(11);
        data.Should().HaveCount(28);

        var hotspot = new SimHotspotControlResource(Key, data);

        hotspot.Species.Should().BeNull();
        hotspot.OccultTypes.Should().BeNull();
        hotspot.SubRegion.Should().BeNull();
        hotspot.RestrictToGender.Should().BeNull();
        hotspot.Region.Should().Be(SimRegion.Ears);
        hotspot.CasHotSpotAtlasKey.Should().Be(Texture);
        hotspot.Unknown6.Should().Be(19u);
        hotspot.Items.Should().BeEmpty();
        hotspot.Data.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// A resource built from nothing gives the bytes of TS4 MorphMaker <c>HOTC.Write</c> (HOTC.cs lines 102-122, the
    /// occult types only for version 15 and later; a new item has the floats 1 and 1 of <c>Slider()</c>, lines
    /// 148-154). The expected bytes are written here in that order.
    /// </summary>
    [Theory]
    [InlineData(14u)]
    [InlineData(15u)]
    public void Build_FromEmpty_WritesTheBytesOfMorphMaker(uint version)
    {
        var item = new SimHotspotControlItem(HotspotViewAngles.Front | HotspotViewAngles.Back, 1, 1f, 1f,
            0x1111111111111111, 0x2222222222222222, 0, 0x4444444444444444);
        var hotspot = (SimHotspotControlResource)new SimHotspotControlResourceFactory().CreateEmpty(Key);
        hotspot.Version = version;
        hotspot.AgeGenderFlags = (AgeGenderFlags)0x2078;
        hotspot.Species = Species.Dog;
        if (version >= 15)
            hotspot.OccultTypes = OccultType.Werewolf;
        hotspot.Level = HotspotLevel.TopLevel;
        hotspot.ColorId = 30;
        hotspot.Cursor = HotspotCursor.Rotation;
        hotspot.Region = SimRegion.Ears;
        hotspot.SubRegion = SimSubRegion.EarsDown;
        hotspot.RestrictToGender = HotspotGenderRestriction.Male;
        hotspot.CasHotSpotAtlasKey = Texture;
        hotspot.Unknown6 = 7;
        hotspot.AddItem(item);

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x2078u);                               // ageFrame
        w.Write(2u);                                    // species
        if (version >= 15)
            w.Write(32u);                               // occult
        w.Write((byte)2);                               // level
        w.Write((byte)30);                              // sliderID
        w.Write((byte)5);                               // cursor
        w.Write(9u);                                    // region
        w.Write(2u);                                    // subRegion
        w.Write((byte)1);                               // gender
        w.Write(Texture);                               // textureReference
        w.Write(7u);                                    // unknown4
        w.Write((byte)1);                               // slider count
        w.Write((byte)33);                              // angle
        w.Write(true);                                  // flip
        w.Write(1f); w.Write(1f);                       // unknown7
        w.Write(0x1111111111111111UL); w.Write(0x2222222222222222UL); w.Write(0UL); w.Write(0x4444444444444444UL);

        hotspot.IsEmpty.Should().BeFalse();
        hotspot.IsDirty.Should().BeTrue();
        hotspot.Data.ToArray().Should().Equal(ms.ToArray());
    }

    [Fact]
    public void Edit_ThenReparse_KeepsTheEdits()
    {
        var hotspot = new SimHotspotControlResource(Key, Hotspot(15, Item1, Item2));

        hotspot.Level = HotspotLevel.TopLevel;
        hotspot.ColorId = 250;
        hotspot.Region = SimRegion.Tail;
        hotspot.SubRegion = SimSubRegion.TailStub;
        hotspot.OccultTypes = OccultType.Fairy;
        hotspot.SetItem(1, Item2 with { Flip = 0, ViewAngles = HotspotViewAngles.Back });
        hotspot.RemoveItem(Item1).Should().BeTrue();
        hotspot.AddItem(Item1);

        var reloaded = new SimHotspotControlResource(Key, hotspot.Data);

        reloaded.Level.Should().Be(HotspotLevel.TopLevel);
        reloaded.ColorId.Should().Be(250);
        reloaded.Region.Should().Be(SimRegion.Tail);
        reloaded.SubRegion.Should().Be(SimSubRegion.TailStub);
        reloaded.OccultTypes.Should().Be(OccultType.Fairy);
        reloaded.Items.Should().Equal(Item2 with { Flip = 0, ViewAngles = HotspotViewAngles.Back }, Item1);

        hotspot.ClearItems();
        new SimHotspotControlResource(Key, hotspot.Data).Items.Should().BeEmpty();
    }

    [Fact]
    public void ReplaceModifierInstance_ReplacesEveryMatchAndNeverZero()
    {
        // TS4 MorphMaker ReplaceSmodInstance (HOTC.cs lines 124-135) skips ids of 0.
        var hotspot = new SimHotspotControlResource(Key, Hotspot(15, Item1, Item2));

        hotspot.ReplaceModifierInstance(0x491109EC1C455DF6, 0xABCD).Should().Be(2);
        hotspot.ReplaceModifierInstance(0, 0xABCD).Should().Be(0);

        var reloaded = new SimHotspotControlResource(Key, hotspot.Data);
        reloaded.Items[0].ModifierInstanceId4.Should().Be(0xABCD);
        reloaded.Items[1].ModifierInstanceId4.Should().Be(0xABCD);
        reloaded.Items[1].ModifierInstanceId2.Should().Be(0);
        reloaded.Items[1].ModifierInstanceId3.Should().Be(0);
    }

    [Fact]
    public void Values_OutsideTheEnums_RoundTrip()
    {
        // The enums hold the values of TS4 MorphMaker. Other values are kept, as the reader keeps them.
        var hotspot = new SimHotspotControlResource(Key, Hotspot(15, Item1));
        hotspot.Level = (HotspotLevel)9;
        hotspot.Cursor = (HotspotCursor)200;
        hotspot.RestrictToGender = (HotspotGenderRestriction)7;
        hotspot.SubRegion = (SimSubRegion)99;
        hotspot.SetItem(0, Item1 with { ViewAngles = (HotspotViewAngles)0xFF, Flip = 2 });

        var data = hotspot.Data.ToArray();
        var reloaded = new SimHotspotControlResource(Key, data);

        reloaded.Level.Should().Be((HotspotLevel)9);
        reloaded.Cursor.Should().Be((HotspotCursor)200);
        reloaded.RestrictToGender.Should().Be((HotspotGenderRestriction)7);
        reloaded.SubRegion.Should().Be((SimSubRegion)99);
        reloaded.Items[0].ViewAngles.Should().Be((HotspotViewAngles)0xFF);
        reloaded.Items[0].Flip.Should().Be(2);
        reloaded.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version_Change_AddsAndDropsTheVersionedFields()
    {
        var hotspot = new SimHotspotControlResource(Key, Hotspot(11, Item1));

        hotspot.Version = 15;
        // Every version 14 and 15 hotspot of the game holds a species from 1 to 6 (a survey of the game install of
        // December 2026: 161 and 503 distinct contents, none with 0), so a raise gives Human, as a new CAS preset of
        // TS4 MorphMaker has (CPRE.cs line 130).
        hotspot.Species.Should().Be(Species.Human);
        hotspot.OccultTypes.Should().Be(OccultType.None);
        hotspot.SubRegion.Should().Be(SimSubRegion.None);
        hotspot.RestrictToGender.Should().Be(HotspotGenderRestriction.None);
        var v15 = hotspot.Data.ToArray();
        v15.Should().HaveCount(Hotspot(15, Item1).Length);
        new SimHotspotControlResource(Key, v15).Items.Should().Equal(Item1);

        hotspot.Version = 11;
        hotspot.Species.Should().BeNull();
        hotspot.OccultTypes.Should().BeNull();
        hotspot.Data.ToArray().Should().Equal(Hotspot(11, Item1));
    }

    [Fact]
    public void Version_ChangeThatDropsAValue_IsRefused()
    {
        // Version 14 has no occult types: a change from 15 would lose the value 32 that the fixture holds.
        var hotspot = new SimHotspotControlResource(Key, Hotspot(15, Item1));

        var act = () => hotspot.Version = 14;

        act.Should().Throw<InvalidOperationException>().WithMessage("*OccultTypes*");
        hotspot.Version.Should().Be(15u);
        hotspot.OccultTypes = OccultType.None;
        hotspot.Version = 14;
        hotspot.OccultTypes.Should().BeNull();
        hotspot.Data.ToArray().Should().HaveCount(Hotspot(14, Item1).Length);
    }

    [Fact]
    public void Version_LowerTo11_RequiresTheDefaultSpecies()
    {
        // Version 11 has no species. A lower keeps no value only when the species is the one that a raise gives back.
        var hotspot = new SimHotspotControlResource(Key, Hotspot(14, Item1));
        hotspot.SubRegion = SimSubRegion.None;
        hotspot.RestrictToGender = HotspotGenderRestriction.None;
        hotspot.Species = Species.Dog;

        var act = () => hotspot.Version = 11;

        act.Should().Throw<InvalidOperationException>().WithMessage("*set Species to Human first (it is Dog)*");
        hotspot.Species = Species.Human;
        var v14 = hotspot.Data.ToArray();
        hotspot.Version = 11;
        hotspot.Data.ToArray().Should().Equal(Hotspot(11, Item1));
        hotspot.Version = 14;
        hotspot.Data.ToArray().Should().Equal(v14);
    }

    [Fact]
    public void VersionedField_Refusal_NamesTheStepThatWorks()
    {
        // The message names the version to set. That step makes the same edit work.
        var hotspot = new SimHotspotControlResource(Key, Hotspot(11, Item1));

        var act = () => hotspot.Species = Species.Cat;

        act.Should().Throw<InvalidOperationException>().WithMessage("*set Version to 14 or later first*");
        hotspot.Version = 14;
        hotspot.Species = Species.Cat;
        hotspot.Species.Should().Be(Species.Cat);
        ((Action)(() => hotspot.OccultTypes = OccultType.Werewolf)).Should().Throw<InvalidOperationException>()
            .WithMessage("*set Version to 15 first*");
        hotspot.Version = 15;
        hotspot.OccultTypes = OccultType.Werewolf;
        new SimHotspotControlResource(Key, hotspot.Data).OccultTypes.Should().Be(OccultType.Werewolf);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(12u)]
    [InlineData(16u)]
    public void Version_Unsupported_IsRefused(uint version)
    {
        var hotspot = new SimHotspotControlResource(Key, Hotspot(15, Item1));

        var act = () => hotspot.Version = version;

        act.Should().Throw<ArgumentOutOfRangeException>();
        hotspot.Version.Should().Be(15u);
    }

    [Fact]
    public void VersionedField_ThatTheVersionCannotHold_IsRefused()
    {
        var v11 = new SimHotspotControlResource(Key, Hotspot(11, Item1));
        var v14 = new SimHotspotControlResource(Key, Hotspot(14, Item1));

        ((Action)(() => v11.Species = Species.Human)).Should().Throw<InvalidOperationException>().WithMessage("*Species*");
        ((Action)(() => v11.SubRegion = SimSubRegion.None)).Should().Throw<InvalidOperationException>();
        ((Action)(() => v11.RestrictToGender = HotspotGenderRestriction.None)).Should().Throw<InvalidOperationException>();
        ((Action)(() => v14.OccultTypes = OccultType.None)).Should().Throw<InvalidOperationException>().WithMessage("*OccultTypes*");
        ((Action)(() => v14.Species = null)).Should().Throw<ArgumentException>().WithMessage("*Species*");
        v11.Species = null;                     // no change
        v11.IsDirty.Should().BeFalse();
        v11.Data.ToArray().Should().Equal(Hotspot(11, Item1));
        v14.Data.ToArray().Should().Equal(Hotspot(14, Item1));
    }

    [Fact]
    public void EmptyResource_RefusesEditsUntilVersionIsSet()
    {
        // An empty resource writes no bytes, so an edit of another field would be lost.
        var hotspot = new SimHotspotControlResource(Key, ReadOnlyMemory<byte>.Empty);

        ((Action)(() => hotspot.Region = SimRegion.Chin)).Should().Throw<InvalidOperationException>().WithMessage("*Version*");
        ((Action)(() => hotspot.AddItem(Item1))).Should().Throw<InvalidOperationException>();
        ((Action)(() => hotspot.Species = Species.Human)).Should().Throw<InvalidOperationException>();
        hotspot.IsDirty.Should().BeFalse();
        hotspot.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Items_AtMostTheOneByteCount()
    {
        var hotspot = new SimHotspotControlResource(Key, Hotspot(14));
        for (int i = 0; i < SimHotspotControlResource.MaxItemCount; i++)
            hotspot.AddItem(Item2);

        var act = () => hotspot.AddItem(Item1);

        act.Should().Throw<InvalidOperationException>().WithMessage("*255*");
        var reloaded = new SimHotspotControlResource(Key, hotspot.Data);
        reloaded.Items.Should().HaveCount(255);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void SetItem_OutsideTheList_IsRefused(int index)
    {
        var hotspot = new SimHotspotControlResource(Key, Hotspot(15, Item1));

        var act = () => hotspot.SetItem(index, Item2);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SetItem_ComparesTheFloatsByTheirBits()
    {
        // -0 equals 0 by record equality, and all NaN values are equal by it, but each writes other bytes.
        var zero = Item1 with { Unknown3 = 0f, Unknown4 = float.NaN };
        var edited = new SimHotspotControlResource(Key, Hotspot(15, Item1));
        edited.SetItem(0, zero);
        var hotspot = new SimHotspotControlResource(Key, edited.Data);
        float otherNaN = BitConverter.Int32BitsToSingle(0x7FC00001);

        hotspot.SetItem(0, zero with { Unknown3 = -0f, Unknown4 = otherNaN });

        hotspot.IsDirty.Should().BeTrue();
        var reloaded = new SimHotspotControlResource(Key, hotspot.Data);
        BitConverter.SingleToInt32Bits(reloaded.Items[0].Unknown3).Should().Be(BitConverter.SingleToInt32Bits(-0f));
        BitConverter.SingleToInt32Bits(reloaded.Items[0].Unknown4).Should().Be(0x7FC00001);
    }

    [Fact]
    public void SetItem_OfTheSameItem_IsNoChange()
    {
        var hotspot = new SimHotspotControlResource(Key, Hotspot(15, Item1));

        hotspot.SetItem(0, Item1);

        hotspot.IsDirty.Should().BeFalse();
    }
}
