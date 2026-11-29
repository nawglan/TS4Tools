using AwesomeAssertions;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// XML pretty print and collapse for the text editor (issue #125). No legacy counterpart: s4pe shows text verbatim
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534).
/// </summary>
public sealed class XmlLayoutTests
{
    private static string Pretty(string text)
    {
        XmlLayout.TryPrettyPrint(text, out var pretty).Should().BeTrue();
        return pretty;
    }

    private static void ShouldRoundTrip(string original)
    {
        var pretty = Pretty(original);
        XmlLayout.TryCollapse(pretty, out var collapsed).Should().BeTrue();
        collapsed.Should().Be(original);
    }

    [Fact]
    public void NestedElements_OneElementPerLine_Indented()
    {
        Pretty("<I n=\"x\"><L n=\"list\"><T>1</T><T>2</T></L><E n=\"e\">A</E></I>").Should().Be(
            "<I n=\"x\">\n" +
            "  <L n=\"list\">\n" +
            "    <T>1</T>\n" +
            "    <T>2</T>\n" +
            "  </L>\n" +
            "  <E n=\"e\">A</E>\n" +
            "</I>");
    }

    [Fact]
    public void Declaration_AndTrailingComment_GoOnTheirOwnLines()
    {
        Pretty("<?xml version=\"1.0\" ?><I><T>1</T></I><!--end-->").Should().Be(
            "<?xml version=\"1.0\" ?>\n<I>\n  <T>1</T>\n</I>\n<!--end-->");
    }

    [Fact]
    public void Attributes_KeepQuotesEntitiesAndOrder()
    {
        const string original = "<I a='single \"q\"' b=\"&amp;&lt;&#x41;&gt;\" c = \"x > y\"><T  n='v' /></I>";
        var pretty = Pretty(original);
        pretty.Should().Contain("<I a='single \"q\"' b=\"&amp;&lt;&#x41;&gt;\" c = \"x > y\">");
        pretty.Should().Contain("<T  n='v' />");
        ShouldRoundTrip(original);
    }

    [Fact]
    public void TextContent_WithLeadingAndTrailingSpaces_IsUntouched()
    {
        const string original = "<I><T n=\"x\">  value  </T><T n=\"y\"> </T><T n=\"z\">a&amp;b</T></I>";
        Pretty(original).Should().Be("<I>\n  <T n=\"x\">  value  </T>\n  <T n=\"y\"> </T>\n  <T n=\"z\">a&amp;b</T>\n</I>");
        ShouldRoundTrip(original);
    }

    [Fact]
    public void MixedContent_IsNotIndented()
    {
        const string original = "<I><T>13081704491470715166<!--name--></T><p>Hello <b>big</b> world</p></I>";
        Pretty(original).Should().Be("<I>\n  <T>13081704491470715166<!--name--></T>\n  <p>Hello <b>big</b> world</p>\n</I>");
        ShouldRoundTrip(original);
    }

    [Fact]
    public void CommentsCDataAndProcessingInstructions_AreKeptVerbatim()
    {
        const string original = "<?xml version=\"1.0\" encoding=\"utf-8\"?><!-- head <x> --><I><!--  a  --><?pi  data ?><T><![CDATA[ <raw> & ]]></T></I>";
        var pretty = Pretty(original);
        pretty.Should().Be(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<!-- head <x> -->\n<I>\n  <!--  a  -->\n  <?pi  data ?>\n  <T><![CDATA[ <raw> & ]]></T>\n</I>");
        ShouldRoundTrip(original);
    }

    [Fact]
    public void CDataBesideElements_MakesMixedContent()
    {
        const string original = "<I><![CDATA[x]]><T>1</T></I>";
        Pretty(original).Should().Be(original);
        ShouldRoundTrip(original);
    }

    [Fact]
    public void SelfClosingAndEmptyPair_KeepTheirForm()
    {
        const string original = "<I><T/><T></T><U a=\"1\"/></I>";
        Pretty(original).Should().Be("<I>\n  <T/>\n  <T></T>\n  <U a=\"1\"/>\n</I>");
        ShouldRoundTrip(original);
    }

    [Fact]
    public void Doctype_IsKeptVerbatim()
    {
        const string original = "<!DOCTYPE I [<!ENTITY e \"a>b\">]><I><T>1</T></I>";
        Pretty(original).Should().Be("<!DOCTYPE I [<!ENTITY e \"a>b\">]>\n<I>\n  <T>1</T>\n</I>");
        ShouldRoundTrip(original);
    }

    [Fact]
    public void XmlSpaceAttribute_LeavesTheSubtreeAlone()
    {
        const string original = "<I><S xml:space=\"preserve\"><T>1</T><T>2</T></S><T>3</T></I>";
        Pretty(original).Should().Be("<I>\n  <S xml:space=\"preserve\"><T>1</T><T>2</T></S>\n  <T>3</T>\n</I>");
        ShouldRoundTrip(original);
    }

    [Fact]
    public void LeadingAndTrailingWhitespaceOfTheDocument_IsKept()
    {
        const string original = "<I><T>1</T></I>\n";
        Pretty(original).Should().Be("<I>\n  <T>1</T>\n</I>\n");
        ShouldRoundTrip(original);
    }

    [Theory]
    [InlineData("<I/>")]
    [InlineData("<I></I>")]
    [InlineData("<I>text only</I>")]
    [InlineData("<?xml version=\"1.0\" ?><I c=\"Aspiration\" i=\"aspiration\" m=\"aspirations.aspiration_tuning\" n=\"A\" s=\"3045018020\"><E n=\"aspiration_valid_age_type\">TEEN_OR_OLDER</E><T n=\"display_name\">0xE48E6A4E</T><L n=\"objectives\"><T>13081704491470715166<!--Objective--></T></L><V t=\"enabled\"><U n=\"enabled\"><T n=\"x\">1</T></U></V></I>")]
    [InlineData("<a xmlns:p=\"urn:x\"><p:b p:c=\"1\"/><!----><?p?></a>")]
    public void RoundTrip_IsExact(string original) => ShouldRoundTrip(original);

    [Theory]
    [InlineData("<I>\n  <T>1</T>\n</I>")]
    [InlineData("<I> <T>1</T></I>")]
    [InlineData("<?xml version=\"1.0\"?>\n<I><T>1</T></I>")]
    public void AlreadyHasLayoutWhitespace_IsNotPrettyPrinted(string original)
    {
        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse();
        pretty.Should().Be(original);
        XmlLayout.IsCollapsed(original).Should().BeFalse();
    }

    [Theory]
    [InlineData("<I><T>1</I>")]
    [InlineData("<I><T>1</T>")]
    [InlineData("<I a=\"1></I>")]
    [InlineData("<I>a < b</I>")]
    [InlineData("<I><T>1</T></I><J/>")]
    [InlineData("not xml at all")]
    [InlineData("<I>&undefined;</I>")]
    [InlineData("")]
    public void Malformed_IsRefused_AndKeptAsIs(string original)
    {
        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse();
        pretty.Should().Be(original);
        XmlLayout.TryCollapse(original, out var collapsed).Should().BeFalse();
        collapsed.Should().Be(original);
    }

    [Fact]
    public void Collapse_RemovesOnlyLayoutWhitespace_FromEditedText()
    {
        const string edited = "<?xml version=\"1.0\"?>\r\n<I>\r\n\t<T n=\"x\">  new value  </T>\n  <L>\n    <T>a <!--c--> b</T>\n  </L>\n  <T> </T>\n</I>";
        XmlLayout.TryCollapse(edited, out var collapsed).Should().BeTrue();
        collapsed.Should().Be("<?xml version=\"1.0\"?><I><T n=\"x\">  new value  </T><L><T>a <!--c--> b</T></L><T> </T></I>");
    }

    [Fact]
    public void DeepNesting_BeyondTheLimit_IsRefused()
    {
        var depth = XmlLayout.MaxDepth + 1;
        var deep = string.Concat(Enumerable.Repeat("<a>", depth)) + string.Concat(Enumerable.Repeat("</a>", depth));
        XmlLayout.TryPrettyPrint(deep, out _).Should().BeFalse();

        var allowed = string.Concat(Enumerable.Repeat("<a>", 100)) + "<b/>" + string.Concat(Enumerable.Repeat("</a>", 100));
        ShouldRoundTrip(allowed);
    }

    [Fact]
    public void LargeSingleLineDocument_FormatsQuickly()
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" ?><I c=\"Snippet\" i=\"snippet\" n=\"big\" s=\"1\">");
        var i = 0;
        while (sb.Length < 400_000)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<L n=\"l{i}\"><U><T n=\"a\">{i}</T><E n=\"b\">VALUE</E><V t=\"x\"><T>  {i} </T></V></U></L>");
            i++;
        }
        var original = sb.Append("</I>").ToString();

        var watch = Stopwatch.StartNew();
        var pretty = Pretty(original);
        XmlLayout.TryCollapse(pretty, out var collapsed).Should().BeTrue();
        watch.Stop();

        collapsed.Should().Be(original);
        pretty.Count(c => c == '\n').Should().BeGreaterThan(i * 6);
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5), "five times the size of an 80,000 character line");
    }
}
