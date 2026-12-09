using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for StyledXml. There is no legacy XML model: legacy TextResource.cs (lines 46-77) keeps the stream and
/// returns it unchanged, and these tests hold StyledXml to the same rule for each node that was not changed.
/// </summary>
public class StyledXmlTests
{
    [Theory]
    [InlineData("<?xml version=\"1.0\" ?><I c=\"A\" s=\"1\"><T n=\"a\">1<!--one--></T><L n=\"l\"/><U></U></I>")]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<I c='A'  s = \"1\" >\r\n  <T n=\"a\" />\r\n  <V t=\"x\"/>\r\n</I>\r\n")]
    [InlineData("\r\n<ASM name=\"n\">\r\n  <description></description><![CDATA[a\r\nb]]><?pi data?>\r\n</ASM><!-- after -->\r\n")]
    [InlineData("<a>1 &gt; 0 &amp; x &#65279; > y</a>")]
    public void UnchangedDocument_IsExact_AndGivesTheSameBytes(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);

        var xml = StyledXml.Parse(data);

        xml.IsExact.Should().BeTrue();
        xml.IsModified.Should().BeFalse();
        xml.ToBytes().Should().Equal(data);
    }

    [Fact]
    public void ByteOrderMark_IsKept_AfterAChange()
    {
        byte[] data = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("<a><b n=\"1\"/></a>")];
        var xml = StyledXml.Parse(data);

        xml.Root.Element("b")!.SetAttributeValue("n", "2");

        xml.IsModified.Should().BeTrue();
        xml.ToBytes().Should().Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("<a><b n=\"2\"/></a>")]);
    }

    [Fact]
    public void ChangedAttribute_KeepsTheOtherCharactersOfTheTag_AndAllOtherNodes()
    {
        const string before = "<?xml version=\"1.0\"?>\r\n<r>\r\n  <a  x='1'   y = \"2\" />\r\n  <b></b><c/>\r\n  <!-- note -->\r\n</r>\r\n";
        var xml = StyledXml.Parse(Encoding.UTF8.GetBytes(before));

        xml.Root.Element("a")!.SetAttributeValue("y", "it's <3 & \"q\"");

        Encoding.UTF8.GetString(xml.ToBytes()).Should().Be(
            "<?xml version=\"1.0\"?>\r\n<r>\r\n  <a  x='1'   y = \"it's &lt;3 &amp; &quot;q&quot;\" />\r\n  <b></b><c/>\r\n  <!-- note -->\r\n</r>\r\n");
    }

    [Fact]
    public void ChangedAttribute_InSingleQuotes_EscapesTheApostrophe()
    {
        var xml = StyledXml.Parse("<r><a x='1'/></r>"u8.ToArray());

        xml.Root.Element("a")!.SetAttributeValue("x", "it's \"q\"");

        Encoding.UTF8.GetString(xml.ToBytes()).Should().Be("<r><a x='it&apos;s \"q\"'/></r>");
    }

    [Fact]
    public void ChangedText_KeepsTheCommentAfterIt()
    {
        var xml = StyledXml.Parse("<I><T n=\"a\">1<!--one--></T></I>"u8.ToArray());

        xml.Root.Element("T")!.Nodes().OfType<XText>().First().Value = "2 > 1";

        Encoding.UTF8.GetString(xml.ToBytes()).Should().Be("<I><T n=\"a\">2 &gt; 1<!--one--></T></I>");
    }

    [Fact]
    public void AddedElement_UsesTheSelfClosingStyleOfTheDocument_AndCrLf()
    {
        var xml = StyledXml.Parse("<r>\r\n  <a />\r\n  <b />\r\n</r>"u8.ToArray());

        xml.Root.Element("b")!.AddAfterSelf(new XText("\n  "), new XElement("c", new XAttribute("n", "1")));

        Encoding.UTF8.GetString(xml.ToBytes()).Should().Be("<r>\r\n  <a />\r\n  <b />\r\n  <c n=\"1\" />\r\n</r>");
    }

    [Fact]
    public void ElementThatGetsAChild_IsNoLongerSelfClosing()
    {
        var xml = StyledXml.Parse("<r><a n=\"1\"/><b></b></r>"u8.ToArray());

        xml.Root.Element("a")!.Add(new XElement("c"));
        xml.Root.Element("b")!.RemoveNodes();

        Encoding.UTF8.GetString(xml.ToBytes()).Should().Be("<r><a n=\"1\"><c/></a><b/></r>");
    }

    [Fact]
    public void PositionOf_GivesTheLineOfTheSource()
    {
        var xml = StyledXml.Parse("<r>\r\n  <a/>\r\n  <b/>\r\n</r>"u8.ToArray());

        StyledXml.PositionOf(xml.Root.Element("b")!).Should().Be((3, 4));
        StyledXml.PositionOf(new XElement("new")).Should().Be((0, 0));
    }

    [Theory]
    [InlineData("<a><b></a>")]
    [InlineData("not xml")]
    [InlineData("")]
    [InlineData("<!DOCTYPE a [<!ENTITY e \"x\">]><a>&e;</a>")]
    public void MalformedOrUnsafeXml_Throws(string text)
    {
        var act = () => StyledXml.Parse(Encoding.UTF8.GetBytes(text));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void InvalidUtf8_AndUtf16_Throw()
    {
        var invalid = () => StyledXml.Parse(new byte[] { (byte)'<', (byte)'a', 0xFF, (byte)'/', (byte)'>' });
        var utf16 = () => StyledXml.Parse(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("<a/>")).ToArray());

        invalid.Should().Throw<ResourceFormatException>();
        utf16.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void NestingDeeperThanTheLimit_Throws()
    {
        string text = string.Concat(Enumerable.Repeat("<a>", StyledXml.MaxDepth + 1)) + string.Concat(Enumerable.Repeat("</a>", StyledXml.MaxDepth + 1));

        var act = () => StyledXml.Parse(Encoding.UTF8.GetBytes(text));

        act.Should().Throw<ResourceFormatException>().WithMessage("*deeper*");
    }
}
