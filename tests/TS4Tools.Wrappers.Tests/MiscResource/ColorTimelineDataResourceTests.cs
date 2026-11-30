using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MiscResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MiscResource;

/// <summary>
/// Tests for <see cref="ColorTimelineDataResource"/> (0xFD57A8D7).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineDataResource.cs lines
///   203-239 (ColorTimeLine.Parse: version, 16 curves, poiId, 2 curves, sunrise, sunset, 5 curves, stars appear,
///   stars disappear, and from version 14 a remapTimeline byte) and lines 501-509 (a point is 5 floats r, g, b, a, time).
///   Legacy has no handler for 0xFD57A8D7; it reads this structure only inside 0x19301120.
/// - Layout verified against all 14 game resources (all version 16): the legacy ColorTimeLine, then one more curve and
///   two floats (0 in all of them). The Sims4Studio exports (ColorTimelineDataResource) of 0FC8A34AFF6CD727 and
///   288A55F9A30BC07E show the legacy names in the same order, then U1 (the curve), F1 and F2 (the two floats).
/// - Most fixtures are built here: curve n (0 to 23, in file order) has n % 3 + 1 points whose r value is n, so each
///   property can be matched to its position in the file.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class ColorTimelineDataResourceTests
{
    private static readonly ResourceKey Key = new(ColorTimelineDataResource.TypeId, 0, 0x0FC8A34AFF6CD727);

    private const int FirstCurveCountOffset = 4;

    private static void WriteCurve(List<byte> bytes, int curve)
    {
        int count = curve % 3 + 1;
        WriteUInt32(bytes, (uint)count);
        for (int i = 0; i < count; i++)
        {
            WriteSingle(bytes, curve);
            WriteSingle(bytes, i);
            WriteSingle(bytes, 128);
            WriteSingle(bytes, 1);
            WriteSingle(bytes, count == 1 ? 0 : i / (float)(count - 1));
        }
    }

    private static void WriteUInt32(List<byte> bytes, uint value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, value);
        bytes.AddRange(b.ToArray());
    }

    private static void WriteSingle(List<byte> bytes, float value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(b, value);
        bytes.AddRange(b.ToArray());
    }

    /// <summary>A version 16 timeline in the layout of the game resources.</summary>
    private static byte[] Timeline(uint version = 16, float unknown1 = 0, float unknown2 = 0)
    {
        var bytes = new List<byte>();
        WriteUInt32(bytes, version);
        int curve = 0;
        for (int i = 0; i < 16; i++) WriteCurve(bytes, curve++);
        WriteUInt32(bytes, 0x1234);         // point of interest id
        for (int i = 0; i < 2; i++) WriteCurve(bytes, curve++);
        WriteSingle(bytes, 6);              // sunrise
        WriteSingle(bytes, 18);             // sunset
        for (int i = 0; i < 5; i++) WriteCurve(bytes, curve++);
        WriteSingle(bytes, 18);             // stars appear
        WriteSingle(bytes, 6);              // stars disappear
        bytes.Add(1);                       // remap timeline
        WriteCurve(bytes, curve);           // unknown colors (curve 23)
        WriteSingle(bytes, unknown1);
        WriteSingle(bytes, unknown2);
        return [.. bytes];
    }

    [Fact]
    public void Parse_Timeline_ReadsEveryFieldInLegacyOrder()
    {
        var timeline = new ColorTimelineDataResource(Key, Timeline());

        timeline.IsEmpty.Should().BeFalse();
        timeline.Version.Should().Be(16u);
        IReadOnlyList<TimelineColorData>[] curves =
        [
            timeline.AmbientColors, timeline.DirectionalColors, timeline.ShadowColors, timeline.SkyHorizonColors,
            timeline.FogStartRange, timeline.FogEndRange, timeline.SkyHorizonDarkColors, timeline.SkyLightColors,
            timeline.SkyDarkColors, timeline.SunColors, timeline.HaloColors, timeline.SunDarkCloudColors,
            timeline.SunLightCloudColors, timeline.HorizonDarkCloudColors, timeline.HorizonLightCloudColors,
            timeline.CloudShadowCloudColors, timeline.BloomThresholds, timeline.BloomIntensities,
            timeline.DenseFogColors, timeline.DenseFogStartRange, timeline.DenseFogEndRange,
            timeline.MoonRadiusMultipliers, timeline.SunRadiusMultipliers, timeline.UnknownList,
        ];
        for (int n = 0; n < curves.Length; n++)
        {
            curves[n].Should().HaveCount(n % 3 + 1, $"curve {n}");
            curves[n].Should().OnlyContain(p => p.R == n && p.B == 128 && p.A == 1, $"curve {n}");
        }
        timeline.HaloColors[1].Should().Be(new TimelineColorData(10, 1, 128, 1, 1));
        timeline.PointOfInterestId.Should().Be(0x1234u);
        timeline.SunriseTime.Should().Be(6);
        timeline.SunsetTime.Should().Be(18);
        timeline.StarsAppearTime.Should().Be(18);
        timeline.StarsDisappearTime.Should().Be(6);
        timeline.RemapTimeline.Should().BeTrue();
        timeline.Unknown1.Should().Be(0f);
        timeline.Unknown2.Should().Be(0f);
    }

    [Fact]
    public void Parse_NonZeroTrailingValues_AreRead()
    {
        var timeline = new ColorTimelineDataResource(Key, Timeline(unknown1: 5, unknown2: -0.25f));

        timeline.Unknown1.Should().Be(5f);
        timeline.Unknown2.Should().Be(-0.25f);
    }

    /// <summary>FD57A8D7:00000000:288A55F9A30BC07E (Data/Client delta), version 16, 2,929 bytes.</summary>
    private static byte[] Export288A() => Convert.FromHexString(
        "100000000A000000C0BE7E42929181422423934200000C4300000000C0BE7E42929181422423934200000C43F4FD543E4746DA42B6B4E842" +
        "7E7D05430000E64224977F3E4746DA42B6B4E8427E7D05430000E642F4FDD43E4746DA42B6B4E8427E7D05430000E6422B18153F4746DA42" +
        "B6B4E8427E7D05430000E6420F0B353F72718D426E6D91425C5BA3420000FE42A8574A3FA5A4A44197961642C5C3C342000080420000803F" +
        "EAE86841C6C4C44181808042000080420000803FC0BE7E42929181422423934200000C430000803F08000000575656429D9B5B4274727242" +
        "0000604200000000575656429D9B5B427472724200006042F4FD543EA7A68642A7A68642A7A686420000944224977F3EA6A5F542A6A5F542" +
        "A6A5F54200000743F4FDD43EA6A5F542A6A5F542A6A5F542000007432B18153FA7A68642A7A68642A7A68642000094420F0B353F57565642" +
        "9D9B5B427472724200006042A8574A3F575656429D9B5B4274727242000060420000803F08000000D1D070426F6E6E420F0F8F4200009842" +
        "00000000D1D070426F6E6E420F0F8F4200009842F4FD543E7978884236369A42E2E1C5420000AE4224977F3E0F0F07430F0F07430F0F0743" +
        "00000C43F4FDD43E0F0F07430F0F07430F0F074300000C432B18153F7978884236369A42E2E1C5420000AE420F0B353FD1D070426F6E6E42" +
        "0F0F8F4200009842A8574A3FD1D070426F6E6E420F0F8F42000098420000803F080000000504544205045442DCDA5A4200005A4300000000" +
        "05045442DCDA5A42B3B1614200005A43F4FD543E4746DE424746DE42F5F3EB4200005A4324977F3E3D3C00433D3C00437F7E0A4300005A43" +
        "2497FF3E9A98D0429A98D0424746DE4200005A430F0B353F0504544205045442DCDA5A4200005A43A8574A3F2524A4412524A441D3D1B141" +
        "00005A430000803F0504544205045442DCDA5A4200005A430000803F0200000000000000000000000000000000007F430000000000000000" +
        "000000000000000000007F430000803F090000000000C8420000C8420000C84200007F43000000000000C8420000C8420000C84200007F43" +
        "0000003E0000C8420000C8420000C84200007F430000803E0000C8420000C8420000C84200007F43ABAAAA3E0000C8420000C8420000C842" +
        "00007F430000003F0000C8420000C8420000C84200007F430000203F0000C8420000C8420000C84200007F430000403F0000C8420000C842" +
        "0000C84200007F435655553F0000C8420000C8420000C84200007F430000803F0700000005045442DCDA5A42B3B1614200005A4300000000" +
        "05045442DCDA5A42B3B1614200005A43F4FD543E1514BC425756C6429A98D04200005A4324977F3EF3F101435E5D05437F7E0A4300005A43" +
        "2497FF3E1514BC425756C6429A98D04200005A430F0B353F05045442DCDA5A42B3B1614200005A43A8574A3F05045442DCDA5A42B3B16142" +
        "00005A430000803F0800000025242442252424422524244200005A430000000025242442252424422524244200005A43F4FD543E1514BC42" +
        "ECEAC2422E2DCD4200005A4324977F3E565511430C0B1343E3E1194300005A432497FF3EDCDADA424746DE42F5F3EB4200005A430F0B353F" +
        "25242442252424422524244200005A43A8574A3FDCDA5A41DCDA5A41DCDA5A4100005A430000803F25242442252424422524244200005A43" +
        "0000803F0800000025242442252424422524244200005A430000000025242442252424422524244200005A43F4FD543EECEAC242C3C1C942" +
        "0504D44200005A4324977F3E04031F43DBD92543B2B02C4300005A432497FF3EECEAC2425756C642C3C1C94200005A430F0B353F25242442" +
        "252424422524244200005A43A8574A3F2524A4421514BC42716FD74200005A430000803F25242442252424422524244200005A430000803F" +
        "02000000605F1F41605F1F41605F1F4100007E4300000000605F1F41605F1F41605F1F4100007E430000803F050000000000000000000000" +
        "0000000000007E430000000000000000000000000000000000007E4377BE1F3FA19FEF41A19FEF41A19FEF41000049435BB13F3F00000000" +
        "000000000000000000007E43F4FD543F00000000000000000000000000007E430000803F0800000088874F4288874F4288874F4200007543" +
        "0000000088874F4288874F4288874F4200007543F4FD543ED9D7C7422928C0422928C0420000754324977F3EC0BEE242C0BEE2426F6EEA42" +
        "000075432B18953E1F1E10431F1E104392911D43000075432497FF3ED9D7C742D9D7C7428887CF42000075430F0B353F88874F4288874F42" +
        "88874F4200007543A8574A3F88874F4288874F4288874F42000075430000803F08000000BAB99941BAB999411A19A9410000754300000000" +
        "88874F4288874F423837574200007543F4FD543E605FD342605FD3423837D7420000754324977F3E6F6E0843838206435B5A0A4300007543" +
        "2B18953E565523436A69214342412543000075432497FF3EABAA0243BFBE004383820643000075430F0B353F1A1929421A19294279783842" +
        "00007543A8574A3FBAB99941BAB999411A19A941000075430000803F0800000047466E4247466E42ABAA8242000075430000000047466E42" +
        "47466E42ABAA824200007543F4FD543EB8B6DE42B8B6DE42B8B6DE420000654324977F3EDDDBF742DDDBF7427573FB42000065432B18953E" +
        "0F0E1E430F0E1E430F0E1E43000065432497FF3E9391C5429391C5422A29C942000065430F0B353F47466E4247466E42ABAA824200007543" +
        "A8574A3F47466E4247466E42ABAA8242000075430000803F08000000BAB99941BAB999411A19A9410000754300000000BAB99941BAB99941" +
        "1A19A94100007543F4FD543E2928C0425150BC42B1AFCB420000754324977F3EF7F57542F7F57542F7F57542000075432B18953EF7F5F542" +
        "F7F5F542BFBE0043000075432497FF3EABAA8242A7A57D4233328E42000075430F0B353F5B5A8A425B5A8A420B0A924200007543A8574A3F" +
        "BAB99941BAB999411A19A941000075430000803F0200000000002042000020420000204200007F4300000000000020420000204200002042" +
        "00007F430000803F0000000005000000464E2A3E464E2A3E464E2A3E00007F430000000003D6633E03D6633E03D6633E00007F43EE57813E" +
        "295C8F3E295C8F3E295C8F3E00007F430000003F265A5F3E265A5F3E265A5F3E00007F435E353F3F464E2A3E464E2A3E464E2A3E00007F43" +
        "0000803F07000000CDCCCC3DCDCCCC3DCDCCCC3D00007F4300000000CDCCCC3DCDCCCC3DCDCCCC3D00007F430000803ECDCCCC3DCDCCCC3D" +
        "CDCCCC3D00007F43CECCAC3E1A57283E1A57283E1A57283E00007F436292003FCDCCCC3DCDCCCC3DCDCCCC3D00007F43ABAA2A3FCDCCCC3D" +
        "CDCCCC3DCDCCCC3D00007F430000603FCDCCCC3DCDCCCC3DCDCCCC3D00007F430000803F0000C04000009041070000000504544205045442" +
        "DCDA5A4200005A430000000005045442DCDA5A42B3B1614200005A43C3642A3E4746DE424746DE42F5F3EB4200005A43F4FD543E3D3C0043" +
        "3D3C00437F7E0A4300005A432497FF3E9A98D0429A98D0424746DE4200005A430F0B353F0504544205045442DCDA5A4200005A43A8574A3F" +
        "0504544205045442DCDA5A4200005A430000803F0200000000008C4200008C4200008C4200007F430000000000008C4200008C4200008C42" +
        "00007F430000803F020000000000C4420000C4420000C44200007F43000000000000C4420000C4420000C44200007F430000803F00000000" +
        "00000000000090410000C04001080000000000004300000043000000430000803F000000000000004300000043000000430000803F2A3A12" +
        "3E0000004300000043000000430000803F2A3A923E0000004300000043000000430000803F3F57DB3E000000430000004300000043000080" +
        "3F2A3A123F0000004300000043000000430000803FB4C8363F0000004300000043000000430000803F3F575B3F0000004300000043000000" +
        "430000803F0000803F0000000000000000");

    [Fact]
    public void Parse_ExportedTimeline_MatchesSims4StudioExport()
    {
        var data = Export288A();
        data.Should().HaveCount(2929);

        var timeline = new ColorTimelineDataResource(new ResourceKey(ColorTimelineDataResource.TypeId, 0, 0x288A55F9A30BC07E), data);

        // Values as the Sims4Studio export shows them (Alpha, Red, Green, Blue are the floats a, r, g, b).
        timeline.Version.Should().Be(16u);
        timeline.AmbientColors.Should().HaveCount(10);
        timeline.AmbientColors[0].Should().Be(new TimelineColorData(63.6862793f, 64.784317f, 73.568634f, 140, 0));
        timeline.AmbientColors[2].Should().Be(new TimelineColorData(109.13726f, 116.352951f, 133.490204f, 115, 0.249599993f));
        timeline.DirectionalColors.Should().HaveCount(8);
        timeline.FogStartRange.Should().Equal(new TimelineColorData(0, 0, 0, 255, 0), new TimelineColorData(0, 0, 0, 255, 1));
        timeline.FogEndRange.Should().HaveCount(9);
        timeline.HaloColors.Should().HaveCount(5);
        timeline.HaloColors[2].Should().Be(new TimelineColorData(29.9529438f, 29.9529438f, 29.9529438f, 201, 0.74879998f));
        timeline.CloudShadowCloudColors.Should().HaveCount(2);
        timeline.PointOfInterestId.Should().Be(0u);
        timeline.BloomThresholds.Should().HaveCount(5);
        timeline.BloomThresholds[1].R.Should().Be(0.222496077f);
        timeline.BloomIntensities.Should().HaveCount(7);
        timeline.SunriseTime.Should().Be(6);
        timeline.SunsetTime.Should().Be(18);
        timeline.DenseFogColors.Should().HaveCount(7);
        timeline.DenseFogStartRange.Should().Equal(new TimelineColorData(70, 70, 70, 255, 0), new TimelineColorData(70, 70, 70, 255, 1));
        timeline.DenseFogEndRange.Should().Equal(new TimelineColorData(98, 98, 98, 255, 0), new TimelineColorData(98, 98, 98, 255, 1));
        timeline.MoonRadiusMultipliers.Should().BeEmpty();
        timeline.SunRadiusMultipliers.Should().BeEmpty();
        timeline.StarsAppearTime.Should().Be(18);
        timeline.StarsDisappearTime.Should().Be(6);
        timeline.RemapTimeline.Should().BeTrue();
        timeline.UnknownList.Should().HaveCount(8);                                             // Sims4Studio U1
        timeline.UnknownList.Should().OnlyContain(p => p.R == 128 && p.G == 128 && p.B == 128 && p.A == 1);
        timeline.UnknownList[1].Time.Should().Be(0.142800003f);
        timeline.Unknown1.Should().Be(0f);                                                      // Sims4Studio F1
        timeline.Unknown2.Should().Be(0f);                                                      // Sims4Studio F2
        timeline.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = Timeline();

        new ColorTimelineDataResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var timeline = new ColorTimelineDataResource(Key, ReadOnlyMemory<byte>.Empty);

        timeline.IsEmpty.Should().BeTrue();
        timeline.Version.Should().Be(0u);
        timeline.AmbientColors.Should().BeEmpty();
        timeline.UnknownList.Should().BeEmpty();
        timeline.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(13u)]
    [InlineData(14u)]
    [InlineData(15u)]
    [InlineData(17u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var act = () => new ColorTimelineDataResource(Key, Timeline(version));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(7)]      // first curve count truncated
    [InlineData(27)]     // first point truncated
    [InlineData(-5)]     // unknown1 truncated
    [InlineData(-1)]     // unknown2 truncated
    public void Parse_Truncated_IsRefused(int length)
    {
        var data = Timeline();
        int cut = length < 0 ? data.Length + length : length;

        var act = () => new ColorTimelineDataResource(Key, data.AsMemory(0, cut));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. Timeline(), 0];

        var act = () => new ColorTimelineDataResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x0CCCCCCDu)]     // count * 20 overflows 32 bits
    [InlineData(0xFFFFFFFFu)]
    [InlineData(10000u)]
    public void Parse_CountLargerThanData_IsRefused(uint count)
    {
        var data = Timeline();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(FirstCurveCountOffset), count);

        var act = () => new ColorTimelineDataResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        ColorTimelineDataResource.TypeId.Should().Be(0xFD57A8D7);
        registry.GetWrapperType(ColorTimelineDataResource.TypeId).Should().Be<ColorTimelineDataResourceFactory>();

        var data = Timeline();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<ColorTimelineDataResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new ColorTimelineDataResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<ColorTimelineDataResource>().Which.IsEmpty.Should().BeTrue();
    }
}
