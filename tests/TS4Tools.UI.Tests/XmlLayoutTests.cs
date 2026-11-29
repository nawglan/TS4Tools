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
        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse("there is nowhere to add layout");
        pretty.Should().Be(original);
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
    [InlineData("<?xml version=\"1.0\" ?><I c=\"Aspiration\" i=\"aspiration\" m=\"aspirations.aspiration_tuning\" n=\"A\" s=\"3045018020\"><E n=\"aspiration_valid_age_type\">TEEN_OR_OLDER</E><T n=\"display_name\">0xE48E6A4E</T><L n=\"objectives\"><T>13081704491470715166<!--Objective--></T></L><V t=\"enabled\"><U n=\"enabled\"><T n=\"x\">1</T></U></V></I>")]
    [InlineData("<a xmlns:p=\"urn:x\"><p:b p:c=\"1\"/><!----><?p?></a>")]
    [InlineData("<I><T>a\nb</T><T> </T><U/></I>")]
    public void RoundTrip_IsExact(string original) => ShouldRoundTrip(original);

    [Theory]
    [InlineData("<I/>")]
    [InlineData("<I></I>")]
    [InlineData("<I>text only</I>")]
    [InlineData("<a>x</a>")]
    public void NothingToFormat_IsNotPrettyPrinted(string original)
    {
        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse("the pretty form would equal the stored text");
        pretty.Should().Be(original);
    }

    [Theory]
    [InlineData("<I>\n  <T>1</T>\n</I>")]
    [InlineData("<I> <T>1</T></I>")]
    [InlineData("<?xml version=\"1.0\"?>\n<I><T>1</T></I>")]
    public void AlreadyHasLayoutWhitespace_IsNotPrettyPrinted(string original)
    {
        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse();
        pretty.Should().Be(original);
    }

    [Theory]
    [InlineData("<I><T>value\n</T><U/></I>")]
    [InlineData("<I><T>\n value</T><U/></I>")]
    [InlineData("<I><T>a<!--c-->\r\n</T><U/></I>")]
    public void TextWithALineBreakAtItsEdge_IsNotPrettyPrinted(string original)
    {
        // Collapsing an edit would read that whitespace as layout and remove it, so the document is shown as stored.
        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse();
        pretty.Should().Be(original);
    }

    [Fact]
    public void TextWithALineBreakAtItsEdge_InsideXmlSpace_DoesNotBlockPrettyPrint()
    {
        ShouldRoundTrip("<I><S xml:space=\"preserve\"><T>value\n</T></S><U/></I>");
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

    [Theory]
    // A child replaced by text: the indentation around it is layout, not part of the value.
    [InlineData("<I>\n  <U>\n    hello\n  </U>\n</I>", "<I><U>hello</U></I>")]
    // The only child's line deleted.
    [InlineData("<I>\n  <L>\n    \n  </L>\n</I>", "<I><L></L></I>")]
    [InlineData("<I>\n  <L>\n  </L>\n</I>", "<I><L></L></I>")]
    // Text typed after a comment child.
    [InlineData("<I>\n  <T>\n    <!--c-->5\n  </T>\n</I>", "<I><T><!--c-->5</T></I>")]
    // Spaces typed on one line are content; line breaks inside text are content.
    [InlineData("<I>\n  <T>  x  </T>\n</I>", "<I><T>  x  </T></I>")]
    [InlineData("<I>\n  <T>a\n  b</T>\n</I>", "<I><T>a\n  b</T></I>")]
    [InlineData("<I>\n  <T>  a\n  b  </T>\n</I>", "<I><T>  a\n  b  </T></I>")]
    // xml:space subtrees are left alone.
    [InlineData("<I>\n  <S xml:space=\"preserve\">\n    <T>1</T>\n  </S>\n</I>", "<I><S xml:space=\"preserve\">\n    <T>1</T>\n  </S></I>")]
    public void Collapse_TreatsWhitespaceRunsWithLineBreaksNextToMarkupAsLayout(string edited, string expected)
    {
        XmlLayout.TryCollapse(edited, out var collapsed).Should().BeTrue();
        collapsed.Should().Be(expected);
    }

    [Theory]
    // Two lines of the pretty view joined (only the line break deleted): the indentation left between the elements
    // is layout. Stored, it would make the document read as laid out already and never pretty-print again.
    [InlineData("<I>\n  <T>1</T>  <U/>\n</I>", "<I><T>1</T><U/></I>")]
    [InlineData("<I>  <T>1</T>\n  <U/>\n</I>", "<I><T>1</T><U/></I>")]
    [InlineData("<?xml version=\"1.0\"?>  <I>\n  <T>1</T>\n</I>", "<?xml version=\"1.0\"?><I><T>1</T></I>")]
    // Spaces in a text-only element, in mixed content and under xml:space are content.
    [InlineData("<I>\n  <T> </T>\n</I>", "<I><T> </T></I>")]
    [InlineData("<I>\n  <T>a <b/> <c/></T>\n</I>", "<I><T>a <b/> <c/></T></I>")]
    [InlineData("<I>\n  <S xml:space=\"preserve\"><T>1</T>  <U/></S>\n</I>", "<I><S xml:space=\"preserve\"><T>1</T>  <U/></S></I>")]
    public void Collapse_RemovesSpacesBetweenElements_InElementOnlyContent(string edited, string expected)
    {
        XmlLayout.TryCollapse(edited, out var collapsed).Should().BeTrue();
        collapsed.Should().Be(expected);
    }

    [Fact]
    public void JoinedLines_CollapseToTextThatPrettyPrintsAgain()
    {
        XmlLayout.TryPrettyPrint("<I><T>1</T><U/></I>", out var pretty).Should().BeTrue();
        var joined = pretty.Replace("</T>\n", "</T>", StringComparison.Ordinal);
        joined.Should().Be("<I>\n  <T>1</T>  <U/>\n</I>");

        XmlLayout.TryCollapse(joined, out var collapsed).Should().BeTrue();
        XmlLayout.TryPrettyPrint(collapsed, out var again).Should().BeTrue();
        again.Should().Be(pretty);
    }

    [Theory]
    [InlineData("<a><b></a>", XmlLayoutRefusal.NotWellFormed)]
    [InlineData("plain text", XmlLayoutRefusal.NotWellFormed)]
    [InlineData("<a>\n<b/></a>", XmlLayoutRefusal.AlreadyLaidOut)]
    [InlineData("<a> <b/></a>", XmlLayoutRefusal.AlreadyLaidOut)]
    [InlineData("<a><b>\nx</b><c/></a>", XmlLayoutRefusal.LineBreakAtTextEdge)]
    [InlineData("<a>text</a>", XmlLayoutRefusal.NothingToIndent)]
    public void PrettyPrint_SaysWhyItRefuses(string original, XmlLayoutRefusal reason)
    {
        XmlLayout.TryPrettyPrint(original, out var pretty, out var problem).Should().BeFalse();

        pretty.Should().BeSameAs(original);
        problem!.Reason.Should().Be(reason);
        problem.Message.Should().NotBeNullOrWhiteSpace().And.NotEndWith(".");
    }

    [Fact]
    public void PrettyPrint_SaysWhyItRefuses_SizeAndDepthLimits()
    {
        var depth = XmlLayout.MaxDepth + 1;
        var deep = string.Concat(Enumerable.Repeat("<a>", depth)) + string.Concat(Enumerable.Repeat("</a>", depth));
        XmlLayout.TryPrettyPrint(deep, out _, out var tooDeep).Should().BeFalse();
        tooDeep!.Reason.Should().Be(XmlLayoutRefusal.TooDeep);

        var tooLong = "<a>" + new string('x', XmlLayout.MaxInputLength) + "</a>";
        XmlLayout.TryPrettyPrint(tooLong, out _, out var problem).Should().BeFalse();
        problem!.Reason.Should().Be(XmlLayoutRefusal.TooLong);

        var wide = new StringBuilder();
        for (var d = 0; d < 250; d++) wide.Append("<a>");
        for (var l = 0; l < 200_000; l++) wide.Append("<b/>");
        for (var d = 0; d < 250; d++) wide.Append("</a>");
        XmlLayout.TryPrettyPrint(wide.ToString(), out _, out var prettyTooLong).Should().BeFalse();
        prettyTooLong!.Reason.Should().Be(XmlLayoutRefusal.PrettyTooLong);
    }

    [Fact]
    public void PrettyPrint_HasNoProblemWhenItFormats()
    {
        XmlLayout.TryPrettyPrint("<a><b/></a>", out _, out var problem).Should().BeTrue();
        problem.Should().BeNull();
    }

    [Fact]
    public void NotWellFormed_MessageCarriesTheParserError()
    {
        XmlLayout.TryCollapse("<a>\n  <b>\n</a>", out var collapsed, out var problem).Should().BeFalse();

        collapsed.Should().Be("<a>\n  <b>\n</a>");
        problem!.Reason.Should().Be(XmlLayoutRefusal.NotWellFormed);
        problem.Message.Should().StartWith("the XML is not well-formed (").And.Contain("3", "the error is on line 3");
    }

    [Theory]
    [InlineData("<a>\n  <b/>\n</a>", true)]
    [InlineData("<a>\n  <b>\n</a>", false)]
    [InlineData("<a>\n  <b/>\n", false)]
    [InlineData("", false)]
    public void CanCollapse_AgreesWithTryCollapse(string edited, bool expected)
    {
        XmlLayout.CanCollapse(edited, out var problem).Should().Be(expected);
        XmlLayout.TryCollapse(edited, out _, out var collapseProblem).Should().Be(expected);

        (problem == null).Should().Be(expected);
        problem.Should().Be(collapseProblem);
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
    public void PrettyFormBeyondTheOutputCap_IsRefusedWithoutBeingBuilt()
    {
        // 250 levels deep with 200,000 leaves: 0.8 MB in, about 100 million characters if it were formatted.
        const int depth = 250;
        var sb = new StringBuilder();
        for (var d = 0; d < depth; d++) sb.Append("<a>");
        for (var l = 0; l < 200_000; l++) sb.Append("<b/>");
        for (var d = 0; d < depth; d++) sb.Append("</a>");
        var original = sb.ToString();

        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse();
        pretty.Should().BeSameAs(original);
    }

    [Fact]
    public void InputBeyondTheInputCap_IsRefused()
    {
        // 17 MB of single-line XML.
        var sb = new StringBuilder("<I>");
        while (sb.Length < 17_000_000) sb.Append("<T n=\"value\">12345</T>");
        var original = sb.Append("</I>").ToString();
        original.Length.Should().BeGreaterThan(XmlLayout.MaxInputLength);

        XmlLayout.TryPrettyPrint(original, out var pretty).Should().BeFalse();
        pretty.Should().BeSameAs(original);
    }

    [Fact]
    public void LargeSingleLineDocument_RoundTrips()
    {
        var sb = new StringBuilder("<?xml version=\"1.0\" ?><I c=\"Snippet\" i=\"snippet\" n=\"big\" s=\"1\">");
        var i = 0;
        while (sb.Length < 400_000)
        {
            sb.Append(CultureInfo.InvariantCulture, $"<L n=\"l{i}\"><U><T n=\"a\">{i}</T><E n=\"b\">VALUE</E><V t=\"x\"><T>  {i} </T></V></U></L>");
            i++;
        }
        var original = sb.Append("</I>").ToString();

        var pretty = Pretty(original);
        XmlLayout.TryCollapse(pretty, out var collapsed).Should().BeTrue();

        collapsed.Should().Be(original);
        pretty.Count(c => c == '\n').Should().BeGreaterThan(i * 6);
    }
}
