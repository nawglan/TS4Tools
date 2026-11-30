using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AudioResource;

/// <summary>
/// Tests for <see cref="AudioConfigurationResource"/> (0xFD04E3BE, PRPX).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; it only names the type in s4pi Extras/Extensions/Extensions.txt line 271.
/// - Layout verified against all 198,961 game resources with data (versions 1 to 7): uint16 version, uint64 parent
///   key, counted samples, counted global condition groups, eight counted header lists, float gain, float attenuation,
///   four bytes (aggregate gain, three polyphony values), counted properties, then 0, 1, 2, 6, 7, 8 or 9 counted lists
///   for versions 1 to 7. See the class remarks.
/// - The literals are the real resources FD04E3BE:00000000:000214009A648AA4 (version 3, 129 bytes), 000214009A648AA5
///   (version 3, 145 bytes) and the root D27D923B395AB4E0 (version 7, 2,609 bytes), whose Sims4Studio exports
///   (AudioConfigurationResource) give the names.
///   The other inputs are built from the surveyed layout.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class AudioConfigurationResourceTests
{
    private static readonly ResourceKey Key = new(AudioConfigurationResource.TypeId, 0, 0x000214009A648AA4);

    /// <summary>FD04E3BE:00000000:000214009A648AA4 in Data/Client/ClientDeltaBuild1.package.</summary>
    private static byte[] RealVersion3() => Convert.FromHexString(
        "030026A9C90AABB3097703000000208551F6C8393CAF228551F6C8393CAFF78651F6C83A3CAF0000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000002000000C871702405000B0000000A2020" +
        "2020202020202020E62874C60200640000000000000000000000");

    /// <summary>FD04E3BE:00000000:000214009A648AA5 in Data/Client/ClientDeltaBuild1.package.</summary>
    private static byte[] RealVersion3FiveSamples() => Convert.FromHexString(
        "030027A9C90AABB3097705000000AC9E54F6C8BF3FAFAF9E54F6C8BF3FAFAE9E54F6C8BF3FAFA89E54F6C8BF3FAFAA9E54F6C8BF3FAF0000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000002000000C87170240500" +
        "0B0000000A20202020202020202020E62874C60200640000000000000000000000");

    [Fact]
    public void Parse_RealVersion3FiveSamples_MatchesSims4StudioExport()
    {
        // Sims4Studio: Version 3, ParentKey 0x7709B3AB0AC9A927, 5 Samples, every list empty, Gain, Attenuation,
        // AggregateGain and PolyphonyDiffersFromBase1..3 0, Properties.ConfigEntries [{String "\n          ",
        // 0x247071C8}, {UInt32 0x64, 0xC67428E6}].
        var data = RealVersion3FiveSamples();
        data.Should().HaveCount(145);

        var r = new AudioConfigurationResource(Key, data);

        r.Version.Should().Be(3);
        r.ParentKey.Should().Be(0x7709B3AB0AC9A927);
        r.Samples.Should().Equal(
            0xAF3FBFC8F6549EAC, 0xAF3FBFC8F6549EAF, 0xAF3FBFC8F6549EAE, 0xAF3FBFC8F6549EA8, 0xAF3FBFC8F6549EAA);
        r.GlobalConditions.Should().BeEmpty();
        r.IMusic.Should().BeEmpty();
        r.MoodPitchChange.Should().BeEmpty();
        r.MoodFreqPeriods.Should().BeEmpty();
        r.MoodFreqOffsets.Should().BeEmpty();
        r.MoodAttenuations.Should().BeEmpty();
        r.MoodPlays.Should().BeEmpty();
        r.VuMeterFacialOverlayModsOffset.Should().BeEmpty();
        r.VuMeterFacialOverlayModsScale.Should().BeEmpty();
        r.Gain.Should().Be(0f);
        r.Attenuation.Should().Be(0f);
        r.AggregateGain.Should().Be(0);
        r.PolyphonyDiffersFromBase1.Should().Be(0);
        r.PolyphonyDiffersFromBase2.Should().Be(0);
        r.PolyphonyDiffersFromBase3.Should().Be(0);
        r.Properties.Select(p => (p.Key, p.DataType, p.Data)).Should().Equal(
            (0x247071C8u, AudioConfigDataType.Text, (object)"\n          "),
            (0xC67428E6u, AudioConfigDataType.Integer32, (object)100u));
        r.SamplesWeights.Should().BeEmpty();
        r.UnknownList1.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    /// <summary>FD04E3BE:00000000:D27D923B395AB4E0 in Data/Client/ClientDeltaBuild1.package: the root, version 7, 2,609 bytes.</summary>
    private static byte[] RealRoot() => Convert.FromHexString(
        "07000000000000000000000000000000000000000000000000000000000000000000000000000F0000002839000000000000012939000000" +
        "000000012A39000000000000012B39000000000000012C39000000000000012D39000000000000012E39000000000000012F390000000000" +
        "0001303900000000000001313900000000000001323900000000000001333900000000000001343900000000000001353900000000000001" +
        "36390000000000000109000000CDA0C52B00000000AE354F6500000000BFCAE78200000000E4AA8E9900000000847DC8A9000000009053AD" +
        "C2000000000792AFC200000000F7046EDE00000000CC4568F20000000009000000CDA0C52B0000803FAE354F650000803FBFCAE782000080" +
        "3FE4AA8E990000803F847DC8A90000803F9053ADC20000803F0792AFC20000803FF7046EDE0000803FCC4568F20000803F00000000000000" +
        "00000000007A0000008AD35D010100000000007624A201010000000000E4E05D090100000000001068F70A01000080BB469906500D010000" +
        "0000008E197A0F01000000803F72AE171101000000803FA2C21912040000F2E703140200207EF156EF43D114020098C4274513EFDF190100" +
        "0000803F7B0D681C010000000000A644C91C040000A82CC51F01000000000037BD93210100000080C058D87823040001C871702405000B00" +
        "00000A20202020202020202020E19EA42D040001E3BB262E01000000A0400E757B2E0100000000005552E92F0200A8AEF8F5A10BA0300100" +
        "00002F441DA18F3201000000000093ECC0330200DB3BA32CCA980234010000000000BA8DB4340100000000008890243901000000000093AD" +
        "8F3A010000000000BB7AE83A01000000803F3E41693B01000000000024A5023C0100000000004A38AB3F0300D8C0C6C91549ADDE71651440" +
        "010000000000E3A59F40010000000000E69D2441010000000000B04D694301000000000069DC8544010000000000BF9A2F4501000000803F" +
        "325C3447010000000000BB76CE48010000000000FFB4BE4D0100CDCCCC3DEDDA8A4E0600020000000000000000000000FFE6DBAE00000000" +
        "000000000000803F00000000000000000000000000000000D958695004000094D114550100000000004EBA59550100000000009FDF545601" +
        "00000000003701A35801000000803F3821D75D010000002F445FB758600500000000009239F86201000000000010C10D6401000080BB4654" +
        "849A6701000080BB46D7FB556A010000000000188D4A6C010000000000DEA8676D010000000000769A4A7401000000000062A11276010000" +
        "000000EDCF8F76040000C988787A010000000000DCAD127E010000000000A5A08D8004000003BAA484060002000000000000000000803FFF" +
        "E6DBAE0000803F000000000000803F0000803F000000000000803F0000000032A0F18504000031515588010000000000A0EDA18801000000" +
        "803F7C2338890600020000000000000000000000FFE6DBAE00000000000000000000803F000070C20000000000000000000070C2927F298B" +
        "010000000000A464568B01000080BB4626B5BC8B060003000000000048C200000000000048C2000000000000000000000000000000000000" +
        "48C20000000000000000000048420000000000000000000000000000000048971C8D04000022B21F8D010000000000342193910100000080" +
        "3FB6A822930300C7F89FB16BFF2BFCEC8C2993010000000000C0618E9B0100000040C08181359C01000000803F7C219B9C0400001F909C9D" +
        "0600020000000000000000000000FFE6DBAE00000000000000000000803F0000000000000000000000000000000028F4079E0200D02A366F" +
        "B05EEB9E0600020000000000000000000000FFE6DBAE00000000000000000000803F000000000000000000000000000000004BE9F6A20100" +
        "0080BB46417A7AA3010000000000F1ECEFA60100000000002A2DF0A70400008D74D0A801000000803F2AC4DAAB01000000A0C06C26E1AE01" +
        "000000F0414FF9EFAE0100000000002D2B36B1010000000000E93959B3060002000000000000000080BB46FFE6DBAE0080BB460000000000" +
        "00803F0080BB46000000000080BB4600000000180B99B604000059A35DBA010000000000F9F4F7BA020001000000D4DE07C20400003682A3" +
        "C3010000000000588868C40200F5483888A28306C5010000000000E62874C602006400000048D8D0D0060003000000000048C20000000000" +
        "0048C200000000000000000000000000000000000048C200000000000000000000484200000000000000000000000000000000E7BAE7D301" +
        "000000164436C232D4040000ABB91CD9010000000000E1605FDD06000200000000000000000070C2FFE6DBAE000070C2000000000000803F" +
        "000070C200000000000070C200000000E4B779DF01000000A0C02A5F6AE001000000803F0A1257E102000100000068EC63E5010000000000" +
        "40B71DEB010000000000C79084EC010000000000C6F863ED0100000000004D183EEF0600090000000000000000000000FFE6DBAE00000000" +
        "00000000097ED93C856C70BE0000000000000000F07E0DC14F86E93EF86269C1097ED93C856C70BE04A505C2DA711C3F9E0CC8C14F86E93E" +
        "F86269C1DD6F86C2A7C83F3FD14A0AC2DA711C3F9E0CC8C17B9B8AC2C217563F2C2C28C2A7C83F3FD14A0AC2E470ABC28341683FF39B45C2" +
        "C217563F2C2C28C28B72CFC27278763FF49E5CC28341683FF39B45C28637CFC20000803F000070C27278763FF49E5CC24A2602C3C1C989EF" +
        "04000024D8D5F401000000000061E4FAF701000000803F036085F8040000554C2BF906000200000000000000000070C2FFE6DBAE000070C2" +
        "000000000000803F0000000000000000000070C200007042C1BAF0F901000000F041EE511BFB040000667A59FB020001000000AEDE1BFC04" +
        "000056C88DFD010000000000D198BAFD01000000803F00000000000000000C00000058BA4AD8EDA9720E01EEC408A9D78C811D019342B4DA" +
        "751E5B62019AE1C6EC09A7E57B01FC692F3405C5DC8A017BDD6ED234F6C88C016F2F3D99386BBB8E01F02025BE4C892CAB015B9772B8A17A" +
        "A9B40138662401D81D99B9013AD4E78226D0E2CF01F21CD5146716E9F9010D000000496C12230CBA2B2A01CCBA332EA86FD833014F6DAE1E" +
        "6536F03401B0642E959FAC7B5D01024CFF9A2FC7EC6001E03BE2480778F26D014A2DDF948E1BF87701BB6C3F4F07C752780165554E6A2B46" +
        "C67F01395FBB5A954BE9890173679BBD7DAA31B901044E9B2893D508D401A3FFE52B9318CCDA0106000000F3BA14F17EDBCA1C0126BC14F1" +
        "7EDCCA1C01264FE38E7EBD786F0179D7B81AD2FB54A5016E8BA9BED35718CD01DA169B6B18C7C4D801030000009FB35A5D073D9791019414" +
        "F419937320BA0166E242EB252E56F10104000000D3F1D765C5DFFD2601D4F1D765C5DFFD2601D5F1D765C5DFFD2601D6F1D765C5DFFD2601" +
        "03000000EA080C76E492E62B01524F2EF794D1553501A82F81326EBE29DE01060000000C929A34738C511B010D929A34738C511B010F929A" +
        "34738C511B010CEA8487031F32FE010EEA8487031F32FE010FEA8487031F32FE01");

    [Fact]
    public void Parse_Root_MatchesSims4StudioExport()
    {
        // Sims4Studio: Version 7, ParentKey 0, MoodPlays 15 (Key 0x3928.., Value true), vuMeterFacialOverlayModsOffset
        // and Scale 9 entries each (values 0 and 1), 122 Properties entries of the data types Float, UInt32, UInt64,
        // Boolean, String and Curve, SamplesWeights [], L1 12, L2 13, L3 6, L4 3, L5 4, L6 3, L7 6 entries.
        var data = RealRoot();
        data.Should().HaveCount(2609);

        var r = new AudioConfigurationResource(new ResourceKey(AudioConfigurationResource.TypeId, 0, 0xD27D923B395AB4E0), data);

        r.Version.Should().Be(7);
        r.ParentKey.Should().Be(0ul);
        r.Samples.Should().BeEmpty();
        r.GlobalConditions.Should().BeEmpty();
        r.MoodPlays.Should().HaveCount(15);
        r.MoodPlays[0].Should().Be(new AudioIdFlag(0x3928, 1));
        r.VuMeterFacialOverlayModsOffset.Should().HaveCount(9).And.OnlyContain(e => e.Value == 0f);
        r.VuMeterFacialOverlayModsScale.Should().HaveCount(9).And.OnlyContain(e => e.Value == 1f);
        r.VuMeterFacialOverlayModsOffset.Select(e => e.Key).Should().Equal(r.VuMeterFacialOverlayModsScale.Select(e => e.Key));
        r.VuMeterFacialOverlayModsOffset[0].Key.Should().Be(0x2BC5A0CDu);
        r.Properties.Should().HaveCount(122);
        r.Properties.Select(p => p.DataType).Distinct().Should().BeEquivalentTo(
        [
            AudioConfigDataType.Real, AudioConfigDataType.Integer32, AudioConfigDataType.Integer64,
            AudioConfigDataType.Flag, AudioConfigDataType.Text, AudioConfigDataType.Curve,
        ]);
        r.Properties[3].Should().Match<AudioConfigEntry>(p => p.Key == 0x0AF76810 && p.FloatValue == 24000f);
        r.Properties[7].Should().Match<AudioConfigEntry>(p => p.Key == 0x1219C2A2 && p.DataType == AudioConfigDataType.Flag);
        var curve = r.Properties.Single(p => p.Key == 0x4E8ADAED);
        curve.Curve.Should().Equal(
            new AudioCurvePoint(0, 0, -1.00000001e-10f, 0, 0),
            new AudioCurvePoint(1, 0, 0, 0, 0));
        r.SamplesWeights.Should().BeEmpty();
        r.UnknownList1.Should().BeEmpty();                  // not shown by Sims4Studio
        r.Seasons.Should().HaveCount(12);                   // L1
        r.Seasons[0].Should().Be(new AudioIdFlag(0x0E72A9EDD84ABA58, 1));
        r.Weather.Should().HaveCount(13);                   // L2
        r.Temperatures.Should().HaveCount(6);               // L3
        r.UnknownList2.Should().HaveCount(3);               // L4
        r.UnknownList3.Should().HaveCount(4);               // L5
        r.UnknownList4.Should().HaveCount(3);               // L6
        r.UnknownList5.Should().HaveCount(6);               // L7
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_RealVersion3_ReadsAllFields()
    {
        var data = RealVersion3();
        data.Should().HaveCount(129);

        var resource = new AudioConfigurationResource(Key, data);

        resource.IsEmpty.Should().BeFalse();
        resource.Version.Should().Be(3);
        resource.ParentKey.Should().Be(0x7709B3AB0AC9A926);
        resource.Samples.Should().Equal(0xAF3C39C8F6518520, 0xAF3C39C8F6518522, 0xAF3C3AC8F65186F7);
        resource.GlobalConditions.Should().BeEmpty();
        resource.IMusic.Should().BeEmpty();
        resource.VuMeterFacialOverlayModsScale.Should().BeEmpty();
        resource.Gain.Should().Be(0f);
        resource.AggregateGain.Should().Be(0);
        resource.Properties.Should().HaveCount(2);
        resource.Properties[0].Key.Should().Be(0x247071C8);
        resource.Properties[0].DataType.Should().Be(AudioConfigDataType.Text);
        resource.Properties[0].Text.Should().Be("\n          ");
        resource.Properties[1].Key.Should().Be(0xC67428E6);
        resource.Properties[1].Name.Should().Be("randomize_probability");
        resource.Properties[1].DataType.Should().Be(AudioConfigDataType.Integer32);
        resource.Properties[1].IntegerValue.Should().Be(100);
        resource.SamplesWeights.Should().BeEmpty();
        resource.UnknownList1.Should().BeEmpty();
        resource.Seasons.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version7_AllSectionsAndPropertyTypes()
    {
        var data = Layout.Full(7);

        var r = new AudioConfigurationResource(Key, data);

        r.Version.Should().Be(7);
        r.ParentKey.Should().Be(0x1111222233334444);
        r.Samples.Should().Equal(0xAAAA000000000001, 0xAAAA000000000002);
        r.GlobalConditions.Should().HaveCount(1);
        r.GlobalConditions[0].Select(p => p.Name).Should().Equal("type", "name", null);
        r.GlobalConditions[0][0].Text.Should().Be("AmbienceTimeOfDayGC");
        r.GlobalConditions[0][2].DataType.Should().Be(AudioConfigDataType.Curve);
        r.GlobalConditions[0][2].Curve.Should().Equal(
            new AudioCurvePoint(0f, -60f, -1e-10f, -60f, 0f),
            new AudioCurvePoint(1f, 0f, 0f, -60f, 60f));
        r.IMusic.Should().ContainSingle().Which.Values.Should().Equal(-60f, -3f, -60f, -60f, -60f, -60f, -60f, -60f);
        r.IMusic[0].Hash.Should().Be(0x41FB395Bu);
        r.MoodPitchChange.Should().Equal(new AudioIdFloat(0x3928, 200f));
        r.MoodFreqPeriods.Should().Equal(new AudioIdFloat(0x3929, 10f));
        r.MoodFreqOffsets.Should().Equal(new AudioIdFloat(0x392A, 5f));
        r.MoodAttenuations.Should().Equal(new AudioIdFloat(0x392B, -2f));
        r.MoodPlays.Should().Equal(new AudioIdFlag(0x392C, 1), new AudioIdFlag(0x392D, 0));
        r.VuMeterFacialOverlayModsOffset.Should().Equal(new AudioHashFloat(0xDE6E04F7, 0f));
        r.VuMeterFacialOverlayModsScale.Should().Equal(new AudioHashFloat(0xDE6E04F7, 1.3f));
        r.Gain.Should().Be(float.PositiveInfinity);
        r.Attenuation.Should().Be(-3f);
        r.AggregateGain.Should().Be(1);
        r.PolyphonyDiffersFromBase1.Should().Be(2);
        r.PolyphonyDiffersFromBase2.Should().Be(3);
        r.PolyphonyDiffersFromBase3.Should().Be(4);

        r.Properties.Select(p => p.DataType).Should().Equal(
            AudioConfigDataType.Real, AudioConfigDataType.Integer32, AudioConfigDataType.Integer64, AudioConfigDataType.Flag,
            AudioConfigDataType.Text, AudioConfigDataType.Curve);
        r.Properties[0].Name.Should().Be("max_distance");
        r.Properties[0].FloatValue.Should().Be(12f);
        r.Properties[0].Data.Should().Be(12f);
        r.Properties[1].Name.Should().Be("polyphony");
        r.Properties[1].Data.Should().Be(2u);
        r.Properties[2].IntegerValue.Should().Be(0x79EF4F8ABAD10C7E);
        r.Properties[2].Data.Should().Be(0x79EF4F8ABAD10C7EUL);
        r.Properties[3].Name.Should().Be("is_3d");
        r.Properties[3].Data.Should().Be((byte)1);
        r.Properties[4].Text.Should().Be("Hip Hop");
        r.Properties[5].Name.Should().Be("distance_attenuation");
        r.Properties[5].Curve.Should().BeEmpty();
        r.Properties[0].Text.Should().BeNull();
        r.Properties[0].Curve.Should().BeEmpty();
        r.Properties[4].IntegerValue.Should().Be(0);

        r.SamplesWeights.Should().Equal(new AudioIdValue(0xAAAA000000000001, 1), new AudioIdValue(0xAAAA000000000002, 99));
        r.UnknownList1.Should().Equal(new AudioIdValue(0xC558EC22FEB9AC34, 1), new AudioIdValue(0xAF3565A3FB6A42C4, 2));
        r.Seasons.Should().Equal(new AudioIdFlag(FnvHash.Fnv64("spring early"), 1));
        r.Weather.Should().Equal(new AudioIdFlag(FnvHash.Fnv64("sunny"), 1), new AudioIdFlag(FnvHash.Fnv64("cloudy"), 0));
        r.Temperatures.Should().Equal(new AudioIdFlag(FnvHash.Fnv64("cold"), 1));
        r.UnknownList2.Should().Equal(new AudioIdFlag(0x91973D075D5AB39F, 1));
        r.UnknownList3.Should().Equal(new AudioIdFlag(0x26FDDFC565D7F1D4, 0));
        r.UnknownList4.Should().Equal(new AudioIdFlag(0x2BE692E4760C08EA, 1));
        r.UnknownList5.Should().Equal(new AudioIdFlag(0x1B518C73349A920D, 1));
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 6)]
    [InlineData(5, 7)]
    [InlineData(6, 8)]
    [InlineData(7, 9)]
    public void Parse_EachVersion_ReadsItsTrailingLists(int version, int trailingLists)
    {
        // Every list after the properties holds one entry, so each one shows whether the version has it.
        var data = Layout.Minimal((ushort)version, trailingLists);

        var r = new AudioConfigurationResource(Key, data);

        r.Version.Should().Be((ushort)version);
        IReadOnlyCollection<object>[] lists =
        [
            [.. r.SamplesWeights.Cast<object>()], [.. r.UnknownList1.Cast<object>()], [.. r.Seasons.Cast<object>()],
            [.. r.Weather.Cast<object>()], [.. r.Temperatures.Cast<object>()], [.. r.UnknownList2.Cast<object>()],
            [.. r.UnknownList3.Cast<object>()], [.. r.UnknownList4.Cast<object>()], [.. r.UnknownList5.Cast<object>()],
        ];
        lists.Select(l => l.Count).Should().Equal(Enumerable.Range(0, 9).Select(i => i < trailingLists ? 1 : 0));
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version2WithVersion3Layout_IsRefused()
    {
        // A version 3 body with a version 2 header leaves the second trailing list over.
        var data = Layout.Minimal(3, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(data, 2);

        var act = () => new AudioConfigurationResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(0x0300)]
    public void Parse_OtherVersion_IsRefused(int version)
    {
        var data = RealVersion3();
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)version);

        var act = () => new AudioConfigurationResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_EveryTruncation_IsRefused()
    {
        var data = Layout.Full(7);

        for (int length = 1; length < data.Length; length++)
        {
            var act = () => new AudioConfigurationResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"length {length} of {data.Length}");
        }
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. RealVersion3(), 0];

        var act = () => new AudioConfigurationResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(10, 15u)]              // sample count: 15 * 8 bytes do not fit
    [InlineData(10, 0x20000001u)]      // count * 8 overflows 32 bits
    [InlineData(38, 0xFFFFFFFFu)]      // global condition groups
    [InlineData(42, 15u)]              // first header list: 15 * 8 bytes do not fit
    [InlineData(46, 0x15555556u)]      // count * 12 overflows 32 bits
    [InlineData(86, 0xFFFFFFFFu)]      // property count
    [InlineData(86, 13u)]
    [InlineData(96, 30u)]              // text length: 29 bytes remain
    [InlineData(121, 1u)]              // first trailing list
    [InlineData(125, 0xFFFFFFFFu)]     // second trailing list
    public void Parse_CountLargerThanData_IsRefused(int offset, uint count)
    {
        var data = RealVersion3();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new AudioConfigurationResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(0xFFFF)]
    public void Parse_UnknownPropertyType_IsRefused(int type)
    {
        var data = RealVersion3();
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(94), (ushort)type); // type of the first property

        var act = () => new AudioConfigurationResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*unknown value type*");
    }

    [Fact]
    public void Entry_ToString_ShowsNameTypeAndValue()
    {
        var r = new AudioConfigurationResource(Key, Layout.Full(7));

        r.Properties[0].ToString().Should().Be("max_distance (0xF9F0BAC1) Real = 12");
        r.Properties[4].ToString().Should().Be("0x247071C8 Text = \"Hip Hop\"");
        r.GlobalConditions[0][2].ToString().Should().Be("0xDE4BBDE9 Curve = curve [(0, -60), (1, 0)]");
    }

    [Fact]
    public void KnownNames_AreTheFnv32HashesOfTheNames()
    {
        AudioConfigEntry.KnownNames.Should().NotBeEmpty();
        foreach (var (hash, name) in AudioConfigEntry.KnownNames)
            FnvHash.Fnv32(name).Should().Be(hash, name);

        AudioConfigEntry.KnownNames[0xF9F0BAC1].Should().Be("max_distance");
        AudioConfigEntry.KnownNames[0x2DA49EE1].Should().Be("is_3d");
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var r = new AudioConfigurationResource(Key, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Version.Should().Be(0);
        r.Samples.Should().BeEmpty();
        r.Properties.Should().BeEmpty();
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        AudioConfigurationResource.TypeId.Should().Be(0xFD04E3BE);
        registry.GetWrapperType(AudioConfigurationResource.TypeId).Should().Be<AudioConfigurationResourceFactory>();

        var data = RealVersion3();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<AudioConfigurationResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new AudioConfigurationResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<AudioConfigurationResource>().Which.IsEmpty.Should().BeTrue();
    }

    /// <summary>Writes resources in the surveyed layout.</summary>
    private static class Layout
    {
        /// <summary>Every section filled, every property type used, all trailing lists of the version.</summary>
        public static byte[] Full(ushort version)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(version);
            w.Write(0x1111222233334444UL);
            w.Write(2); w.Write(0xAAAA000000000001UL); w.Write(0xAAAA000000000002UL);

            w.Write(1);                                         // global condition groups
            w.Write(3);
            Text(w, 0xB10F785D, "AmbienceTimeOfDayGC");         // "type"
            Text(w, 0x2F8B3BF4, "AmbienceTimeOfDayGC");         // "name"
            w.Write(0xDE4BBDE9); w.Write((ushort)6); w.Write(2);
            w.Write(0f); w.Write(-60f); w.Write(-1e-10f); w.Write(-60f); w.Write(0f);
            w.Write(1f); w.Write(0f); w.Write(0f); w.Write(-60f); w.Write(60f);

            w.Write(1); w.Write(0x41FB395B); w.Write(8);        // iMusic
            foreach (float f in (float[])[-60f, -3f, -60f, -60f, -60f, -60f, -60f, -60f])
                w.Write(f);
            float[] headerFloats = [200f, 10f, 5f, -2f];
            for (int i = 0; i < 4; i++)                          // the four mood lists
            {
                w.Write(1); w.Write(0x3928UL + (ulong)i); w.Write(headerFloats[i]);
            }
            w.Write(2); w.Write(0x392CUL); w.Write((byte)1); w.Write(0x392DUL); w.Write((byte)0); // MoodPlays
            w.Write(1); w.Write(0xDE6E04F7); w.Write(0f);       // vuMeterFacialOverlayModsOffset
            w.Write(1); w.Write(0xDE6E04F7); w.Write(1.3f);     // vuMeterFacialOverlayModsScale
            w.Write(float.PositiveInfinity); w.Write(-3f);      // gain, attenuation
            w.Write((byte)1); w.Write((byte)2); w.Write((byte)3); w.Write((byte)4); // aggregate gain, polyphony 1..3

            w.Write(6);                                         // properties, one of each type
            w.Write(0xF9F0BAC1); w.Write((ushort)1); w.Write(12f);
            w.Write(0xBAF7F4F9); w.Write((ushort)2); w.Write(2u);
            w.Write(0x8AABA7DE); w.Write((ushort)3); w.Write(0x79EF4F8ABAD10C7EUL);
            w.Write(0x2DA49EE1); w.Write((ushort)4); w.Write((byte)1);
            Text(w, 0x247071C8, "Hip Hop");
            w.Write(0xEF3E184D); w.Write((ushort)6); w.Write(0);

            if (version >= 2) { w.Write(2); w.Write(0xAAAA000000000001UL); w.Write(1u); w.Write(0xAAAA000000000002UL); w.Write(99u); }
            if (version >= 3) { w.Write(2); w.Write(0xC558EC22FEB9AC34UL); w.Write(1u); w.Write(0xAF3565A3FB6A42C4UL); w.Write(2u); }
            if (version >= 4)
            {
                Flags(w, (FnvHash.Fnv64("spring early"), 1));
                Flags(w, (FnvHash.Fnv64("sunny"), 1), (FnvHash.Fnv64("cloudy"), 0));
                Flags(w, (FnvHash.Fnv64("cold"), 1));
                Flags(w, (0x91973D075D5AB39F, 1));
            }
            if (version >= 5) Flags(w, (0x26FDDFC565D7F1D4, 0));
            if (version >= 6) Flags(w, (0x2BE692E4760C08EA, 1));
            if (version >= 7) Flags(w, (0x1B518C73349A920D, 1));
            w.Flush();
            return stream.ToArray();
        }

        /// <summary>Empty header lists, no properties, and <paramref name="trailingLists"/> lists of one entry.</summary>
        public static byte[] Minimal(ushort version, int trailingLists)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(version);
            w.Write(0UL);
            for (int i = 0; i < 10; i++)
                w.Write(0);                                     // samples, groups, 8 header lists
            w.Write(0f); w.Write(0f); w.Write(0u);
            w.Write(0);                                         // properties
            for (int i = 0; i < trailingLists; i++)
            {
                w.Write(1); w.Write(0x100UL + (ulong)i);
                if (i < 2) w.Write(1u); else w.Write((byte)1);
            }
            w.Flush();
            return stream.ToArray();
        }

        private static void Text(BinaryWriter w, uint hash, string text)
        {
            w.Write(hash); w.Write((ushort)5); w.Write(text.Length); w.Write(Encoding.ASCII.GetBytes(text));
        }

        private static void Flags(BinaryWriter w, params (ulong Id, byte Flag)[] entries)
        {
            w.Write(entries.Length);
            foreach (var (id, flag) in entries) { w.Write(id); w.Write(flag); }
        }
    }
}
