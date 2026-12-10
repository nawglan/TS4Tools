using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for AsmGraph. Legacy has no counterpart: it shows a state machine as text (TextResources.txt line 4) and
/// draws no graph. The expected text is Mermaid flowchart syntax.
/// </summary>
public class AsmGraphTests
{
    private const string Machine = """
        <ASM name="Test_Wave">
          <Actor name="x" type="Sim" />
          <State name="Wave" type="public" />
          <State name="Bow" type="public" />
          <Connection from="entry" to="Wave" />
          <Connection from="Wave" to="Bow" />
          <Connection from="Bow" to="exit" />
          <State name="Wave" type="public">
            <Controller target="x" controller="@ClipController(clip=a_wave_x, loop_count=#1)" />
          </State>
          <State name="Bow" type="public">
            <Controller target="x" controller="@ClipController(clip=a_bow_x, loop_count=#1)" />
          </State>
        </ASM>
        """;

    [Fact]
    public void ToMermaid_WritesOneNodeForEachState_AndOneArrowForEachConnection()
    {
        string text = AsmGraph.ToMermaid(AsmTestData.Parse(Machine));

        text.Should().Be(
            "---\n" +
            "title: \"Test_Wave\"\n" +
            "---\n" +
            "flowchart LR\n" +
            "    s_entry([entry])\n" +
            "    s0[\"Wave<br/>a_wave_x\"]\n" +
            "    s1[\"Bow<br/>a_bow_x\"]\n" +
            "    s_exit([exit])\n" +
            "    s_entry --> s0\n" +
            "    s0 --> s1\n" +
            "    s1 --> s_exit\n");
    }

    [Fact]
    public void ToMermaid_WithoutClips_WritesOnlyTheStateNames()
    {
        string text = AsmGraph.ToMermaid(AsmTestData.Parse(Machine), new AsmGraphOptions { ShowClips = false });

        text.Should().Contain("    s0[\"Wave\"]\n").And.NotContain("a_wave_x");
    }

    [Fact]
    public void ToMermaid_LimitsTheClipsOfOneState_AndCountsTheRest()
    {
        string many = Machine.Replace(
            "<Controller target=\"x\" controller=\"@ClipController(clip=a_wave_x, loop_count=#1)\" />",
            string.Concat(Enumerable.Range(1, 6).Select(i => $"<Controller target=\"x\" controller=\"@ClipController(clip=c{i})\" />")),
            StringComparison.Ordinal);

        string text = AsmGraph.ToMermaid(AsmTestData.Parse(many), new AsmGraphOptions { MaxClipsPerState = 2 });

        text.Should().Contain("s0[\"Wave<br/>c1<br/>c2<br/>(+4 more)\"]");
    }

    [Fact]
    public void ToMermaid_DrawsAStateThatIsNotDeclared_WithADashedBorder()
    {
        string broken = Machine.Replace("<Connection from=\"Bow\" to=\"exit\" />", "<Connection from=\"Bow\" to=\"Gone\" />", StringComparison.Ordinal);

        string text = AsmGraph.ToMermaid(AsmTestData.Parse(broken));

        text.Should().Contain("    m0[\"Gone<br/>(not declared)\"]:::missing\n");
        text.Should().Contain("    s1 --> m0\n");
        text.Should().Contain("    classDef missing stroke-dasharray: 5 5\n");
    }

    [Fact]
    public void ToMermaid_WritesARepeatedConnectionOnce_AndSkipsEditorData()
    {
        string repeated = Machine
            .Replace("<Connection from=\"Wave\" to=\"Bow\" />", "<Connection from=\"Wave\" to=\"Bow\" /><Connection from=\"Wave\" to=\"Bow\" />", StringComparison.Ordinal)
            .Replace("<Controller target=\"x\" controller=\"@ClipController(clip=a_bow_x, loop_count=#1)\" />",
                "<Controller target=\"x\" controller=\"@ClipController(clip=a_bow_x)\" /><SwingPrivate><Controller target=\"x\" controller=\"@ClipController(clip=editor_only)\" /></SwingPrivate>",
                StringComparison.Ordinal);

        string text = AsmGraph.ToMermaid(AsmTestData.Parse(repeated));

        text.Split("s0 --> s1").Should().HaveCount(2);
        text.Should().NotContain("editor_only");
    }

    [Fact]
    public void ControllersOf_AndClipsOf_ReadAllBodies_SkipEditorData_AndListEachClipOnce()
    {
        // Two bodies; a clip that repeats in other letter case; a clip that is a parameter; a controller in editor data.
        string xml = """
            <ASM name="Test_Clips">
              <Actor name="x" type="Sim" />
              <Actor name="y" type="Object" />
              <State name="Wave" type="public">
                <ParameterSelector parameter="x:age">
                  <Choice value="child"><Controller target="x" controller="@ClipController(clip=c_wave_x)" /></Choice>
                  <Choice value="adult"><Controller target="y" controller="@ClipController(clip={x:clipParam})" /></Choice>
                </ParameterSelector>
                <SwingPrivate><Controller target="x" controller="@ClipController(clip=editor_only)" /></SwingPrivate>
              </State>
              <State name="Wave" type="public">
                <Controller target="x" controller="@ClipController(clip=C_WAVE_X)" />
                <Controller target="x" controller="@ClipController(clip=a_wave_x)" />
              </State>
            </ASM>
            """;
        var state = AsmTestData.Parse(xml).States.Single();

        AsmGraph.ControllersOf(state).Select(c => (c.Target, c.Clip)).Should().Equal(
            ("x", "c_wave_x"), ("y", "{x:clipParam}"), ("x", "C_WAVE_X"), ("x", "a_wave_x"));
        AsmGraph.ClipsOf(state).Should().Equal("c_wave_x", "a_wave_x");
    }

    [Fact]
    public void ToMermaid_EscapesTheCharactersThatMermaidReads()
    {
        string odd = Machine
            .Replace("name=\"Test_Wave\"", "name=\"A &quot;B&quot; \\C\"", StringComparison.Ordinal)
            .Replace("name=\"Wave\"", "name=\"W &lt;a&gt; &quot;q&quot; #1; &amp;\"", StringComparison.Ordinal)
            .Replace("\"Wave\"", "\"W &lt;a&gt; &quot;q&quot; #1; &amp;\"", StringComparison.Ordinal);

        string text = AsmGraph.ToMermaid(AsmTestData.Parse(odd));

        text.Should().Contain("title: \"A \\\"B\\\" \\\\C\"\n");
        text.Should().Contain("s0[\"W #lt;a#gt; #quot;q#quot; #35;1#59; #amp;<br/>a_wave_x\"]");
    }
}
