using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests of the conversion of SimData XML (the form that Sims 4 Studio exports) to the binary form of the game.
/// </summary>
public class SimDataXmlTests
{
    internal const string SampleXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <SimData version="0x00000101" u="0x00000000">
          <Instances>
            <I name="sample" schema="Sample" type="Object">
              <T name="label">Hi</T>
              <L name="numbers">
                <T type="Int64">5</T>
                <T type="Int64">-1</T>
              </L>
              <V name="pick" variant="0x00000010" schema="Flags">
                <T name="a">1</T>
                <T name="b">0</T>
                <T name="c">1</T>
              </V>
              <T name="size">0.1</T>
            </I>
          </Instances>
          <Schemas>
            <Schema name="Sample" schema_hash="0x11111111">
              <Columns>
                <Column name="label" type="String" flags="0x00000000"/>
                <Column name="numbers" type="Vector" flags="0x00000000"/>
                <Column name="pick" type="Variant" flags="0x00000000"/>
                <Column name="size" type="Single" flags="0x00000000"/>
              </Columns>
            </Schema>
            <Schema name="Flags" schema_hash="0x22222222">
              <Columns>
                <Column name="a" type="Boolean" flags="0x00000000"/>
                <Column name="b" type="Boolean" flags="0x00000000"/>
                <Column name="c" type="Boolean" flags="0x00000000"/>
              </Columns>
            </Schema>
          </Schemas>
        </SimData>
        """;

    internal const string SampleHex =
        "44415441010100001800000004000000E0000000020000000000000000000000" +
        "B7010000FF98DA23C80000000D000000180000006C0000000100000000000080" +
        "C59D1C81C40000000D00000003000000700000000100000000000080C59D1C81" +
        "000000800100000001000000640000000300000000000080C59D1C8100000080" +
        "0800000008000000580000000200000000000000000000000000000000000000" +
        "300000003C000000020000001400000010000000CDCCCC3D0000000000000000" +
        "0100010000000000000000000000000048690000000000000000000000000000" +
        "0500000000000000FFFFFFFFFFFFFFFFD4000000FF98DA231111111118000000" +
        "2000000004000000C900000032F6CD6822222222030000005800000003000000" +
        "9F000000729FFE230A00000014000000000000807E0000006D0864660E000000" +
        "0400000000000080720000006633E780150000000C0000000000008050000000" +
        "7D7A86E10B00000000000000000000805F0000007C5D0C050000000002000000" +
        "00000080490000007D5D0C05000000000100000000000080330000007E5D0C05" +
        "0000000000000000000000806C6162656C006E756D62657273007069636B0073" +
        "697A650053616D706C6500610062006300466C6167730073616D706C6500";

    // A checkout on Windows can turn the line ends of this file into \r\n. The bytes must not depend on that.
    private static string Sample => SampleXml.ReplaceLineEndings("\n");

    private static byte[] ToBinary(string xml) => SimDataXml.FromXml(Encoding.UTF8.GetBytes(xml));

    [Fact]
    public void FromXml_Sample_GivesTheGameLayout()
    {
        ToBinary(Sample).Should().Equal(Convert.FromHexString(SampleHex));
    }

    [Theory]
    [InlineData("Boolean", "1", "01")]
    [InlineData("Int8", "-1", "FF")]
    [InlineData("UInt8", "200", "C8")]
    [InlineData("Int16", "-2", "FEFF")]
    [InlineData("UInt16", "65535", "FFFF")]
    [InlineData("Int32", "-3", "FDFFFFFF")]
    [InlineData("UInt32", "4", "04000000")]
    [InlineData("Int64", "-1", "FFFFFFFFFFFFFFFF")]
    [InlineData("UInt64", "1", "0100000000000000")]
    [InlineData("TableSetReference", "258", "0201000000000000")]
    [InlineData("LocalizationKey", "0x4CAF0020", "2000AF4C")]
    [InlineData("Single", "0.5", "0000003F")]
    [InlineData("Float2", "1,2", "0000803F00000040")]
    [InlineData("Float3", "1,2,0.5", "0000803F000000400000003F")]
    [InlineData("Float4", "1,2,0.5,0", "0000803F000000400000003F00000000")]
    [InlineData("ResourceKey", "00B2D882-00000001-0000000000000002", "020000000000000082D8B20001000000")]
    public void FromXml_EachType_StoresTheValue(string type, string text, string rowHex)
    {
        var xml = $"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="one" schema="S" type="Object">
                  <T name="x">{text}</T>
                </I>
              </Instances>
              <Schemas>
                <Schema name="S" schema_hash="0x00000001">
                  <Columns>
                    <Column name="x" type="{type}" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """;

        var data = ToBinary(xml);

        // The first entry of the table list is at 32. Its row offset is at 52, relative to its own position.
        var rows = 52 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(52));
        var expected = Convert.FromHexString(rowHex);
        data.AsSpan(rows, expected.Length).ToArray().Should().Equal(expected);
    }

    [Fact]
    public void FromXml_CommaCulture_ReadsThePoint()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            ToBinary(Sample).Should().Equal(Convert.FromHexString(SampleHex));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void FromXml_Utf16OrBom_GivesTheSameBytes()
    {
        var expected = Convert.FromHexString(SampleHex);
        byte[] utf8 = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Sample)];
        var utf16Text = Sample.Replace("encoding=\"utf-8\"", "encoding=\"utf-16\"", StringComparison.Ordinal);
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(utf16Text)];

        SimDataXml.FromXml(utf8).Should().Equal(expected);
        SimDataXml.FromXml(utf16).Should().Equal(expected);
    }

    [Theory]
    [InlineData(">5<", ">abc<", "'abc'")]
    [InlineData(">5<", ">abc<", "Int64")]
    [InlineData("name=\"a\">1<", "name=\"a\">2<", "Boolean")]
    [InlineData("<T name=\"size\">0.1</T>", "", "size")]
    [InlineData("name=\"size\">", "name=\"sise\">", "sise")]
    [InlineData("<T type=\"Int64\">-1</T>", "<T type=\"Int32\">-1</T>", "one type")]
    [InlineData("schema=\"Flags\"", "schema=\"None\"", "None")]
    [InlineData("type=\"Single\"", "type=\"Double\"", "Double")]
    public void FromXml_BadInput_NamesTheLine(string oldText, string newText, string part)
    {
        Sample.Split(oldText).Should().HaveCount(2, "the text to replace must occur once");
        var xml = Sample.Replace(oldText, newText, StringComparison.Ordinal);

        var act = () => ToBinary(xml);

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        message.Should().Contain(part);
        message.Should().MatchRegex(@"line \d+");
    }

    [Theory]
    [InlineData("<I/>")]
    [InlineData("")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\"><Instances>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE SimData [<!ENTITY x \"y\">]><SimData/>")]
    public void FromXml_NotSimData_Throws(string xml)
    {
        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void FromXml_TooDeep_Throws()
    {
        // 64 variants that hold an object, and one without a value inside them: 65 nested levels.
        const int Levels = 64;
        var nested = new StringBuilder();
        for (var i = 0; i < Levels; i++)
        {
            nested.Append("<V name=\"v\" variant=\"0x00000001\" schema=\"N\">");
        }

        nested.Append("<V name=\"v\" variant=\"0x00000001\"/>");
        for (var i = 0; i < Levels; i++)
        {
            nested.Append("</V>");
        }

        var xml = $"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="deep" schema="N" type="Object">{nested}</I>
              </Instances>
              <Schemas>
                <Schema name="N" schema_hash="0x00000001">
                  <Columns>
                    <Column name="v" type="Variant" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """;

        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>().WithMessage("*64*");
    }

    [Fact]
    public void FromXml_WideRowsInAVector_StopsAtTheByteLimit()
    {
        // 1,000 ResourceKey columns give a row of 16,000 bytes. 7,000 empty items would need 112,000,000 bytes,
        // more than the limit of 104,857,600. The XML is about 300 KB. The limit must stop the conversion before the
        // rows are added, so the message is not the one about the missing columns of the first item.
        var columns = new StringBuilder();
        for (var i = 0; i < 1_000; i++)
        {
            columns.Append(CultureInfo.InvariantCulture, $"<Column name=\"k{i}\" type=\"ResourceKey\" flags=\"0x00000000\"/>");
        }

        var items = new StringBuilder();
        for (var i = 0; i < 7_000; i++)
        {
            items.Append("\n<U type=\"Object\" schema=\"Big\"/>");
        }

        var xml = $"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="wide" schema="List" type="Object">
                  <L name="items">{items}</L>
                </I>
              </Instances>
              <Schemas>
                <Schema name="List" schema_hash="0x00000001">
                  <Columns>
                    <Column name="items" type="Vector" flags="0x00000000"/>
                  </Columns>
                </Schema>
                <Schema name="Big" schema_hash="0x00000002">
                  <Columns>{columns}</Columns>
                </Schema>
              </Schemas>
            </SimData>
            """;

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var act = () => ToBinary(xml);

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        // The vector is on line 4 and each item on a line of its own: the check of the vector stopped it.
        message.Should().Be("The element on line 4 makes the SimData larger than the limit of 104,857,600 bytes.");
        allocated.Should().BeLessThan(32L * 1024 * 1024);
    }
}
