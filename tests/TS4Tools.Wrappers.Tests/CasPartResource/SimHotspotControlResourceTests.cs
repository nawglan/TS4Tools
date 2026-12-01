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
/// - The names are those of the Sims4Studio exports (SimHotspotControlResource) of 1FFB and 2029 (version 15); their
///   real bytes are checked below. Sims4Studio groups the 12 bytes after OccultTypes as three uint32 (U2, U3, U4); the
///   wrapper keeps its byte-level split, which the game data supports (see the class remarks).
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class SimHotspotControlResourceTests
{
    private static readonly ResourceKey Key = new(SimHotspotControlResource.TypeId, 0, 0x1FFB);

    private const ulong Texture = 0xCA5002EA7F070803;

    private static readonly SimHotspotControlItem Item1 = new(
        7, 0, 0.8f, 1.2f, 0xB0B635672CC1D594, 0x2B65B21C, 0xD69C1B17AA814F11, 0x491109EC1C455DF6);

    private static readonly SimHotspotControlItem Item2 = new(24, 1, 1.4f, 1.2f, 0x6969DBF365ECCCFA, 0, 0, 0x491109EC1C455DF6);

    /// <summary>Header size before the item count, per version.</summary>
    private static int HeaderSize(uint version) => version switch { 11 => 27, 14 => 36, _ => 40 };

    private static byte[] Hotspot(uint version, params SimHotspotControlItem[] items)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x2078u);                       // female, teen to elder
        if (version >= 14)
            w.Write(1u);                        // species
        if (version >= 15)
            w.Write(32u);                       // occultTypes
        w.Write((byte)1);                       // unknown1
        w.Write((byte)100);                     // unknown2
        w.Write((byte)4);                       // unknown3
        w.Write(9u);                            // region
        if (version >= 14)
        {
            w.Write(3u);                        // unknown4
            w.Write((byte)2);                   // unknown5
        }
        w.Write(Texture);
        w.Write(19u);                           // unknown6
        w.Write((byte)items.Length);
        foreach (var s in items)
        {
            w.Write(s.Unknown1);
            w.Write(s.Unknown2);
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
        hotspot.Unknown1.Should().Be(1);
        hotspot.Unknown2.Should().Be(100);
        hotspot.Unknown3.Should().Be(4);
        hotspot.Region.Should().Be(SimRegion.Ears);
        hotspot.Unknown4.Should().Be(version >= 14 ? 3u : null);
        hotspot.Unknown5.Should().Be(version >= 14 ? (byte)2 : null);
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
        // Sims4Studio U2 0x04016400 = bytes 00 64 01 04: Unknown1, Unknown2, Unknown3 and the low byte of Region.
        hotspot.Unknown1.Should().Be(0x00);
        hotspot.Unknown2.Should().Be(0x64);
        hotspot.Unknown3.Should().Be(0x01);
        hotspot.Region.Should().Be(SimRegion.Chin);                 // chin
        hotspot.Unknown4.Should().Be(0u);
        hotspot.Unknown5.Should().Be((byte)0);
        hotspot.CasHotSpotAtlasKey.Should().Be(0xCA5002EA7F070803ul);
        hotspot.Unknown6.Should().Be(1u);
        hotspot.Items.Should().Equal(
            new SimHotspotControlItem(7, 0, 0.800000012f, 1.20000005f,
                0xB0B635672CC1D594, 0x814F11012B65B21C, 0xF66102D69C1B17AA, 0x11490900EC1C455D),
            new SimHotspotControlItem(24, 1, 1.39999998f, 1.20000005f,
                0x9069DBF365ECCCFA, 0xB36968CE6E332790, 0xF66102D69C1B17AA, 0x11490900EC1C455D));
        hotspot.Data.ToArray().Should().Equal(data);

        // Sims4Studio 2029: U2 0x06015000, CASHotSpotAtlasKey 0x59CD522E0EAF9FEF, U5 11, F1 and F2 1 in both items.
        var forehead = new SimHotspotControlResource(Key, Export2029());
        forehead.Unknown2.Should().Be(0x50);
        forehead.Unknown3.Should().Be(0x01);
        forehead.Region.Should().Be(SimRegion.Forehead);                // forehead
        forehead.CasHotSpotAtlasKey.Should().Be(0x59CD522E0EAF9FEFul);
        forehead.Unknown6.Should().Be(11u);
        forehead.Items.Should().HaveCount(2);
        forehead.Items[1].Should().Be(new SimHotspotControlItem(24, 1, 1f, 1f,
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
}
