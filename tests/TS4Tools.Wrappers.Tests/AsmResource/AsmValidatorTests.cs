using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for AsmValidator and AsmTuningReference. Legacy checks no state machine. Each rule that is an error holds
/// for all XML state machines of the game (see the comment at the top of AsmValidator.cs), and the fixture has the
/// game's layout.
/// </summary>
public class AsmValidatorTests
{
    private static IReadOnlyList<AsmIssue> Check(string xml, AsmValidationOptions? options = null) =>
        AsmValidator.Validate(AsmTestData.Parse(xml), options);

    private static string Edit(string oldText, string newText)
    {
        AsmTestData.Valid.Should().Contain(oldText);
        return AsmTestData.Valid.Replace(oldText, newText, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidStateMachine_HasNoIssue()
    {
        Check(AsmTestData.Valid).Should().BeEmpty();
    }

    [Theory]
    [InlineData("<ASM name=\"Test_Wave\" dcc=\"sage\">", "<ASM dcc=\"sage\">", "ASM002", AsmSeverity.Error)]
    [InlineData("<Connection from=\"entry\" to=\"Wave\" />", "<Connection from=\"entry\" to=\"Wav\" />", "ASM010", AsmSeverity.Error)]
    [InlineData("<Connection from=\"Sit\" to=\"exit\" />", "<Connection from=\"Sat\" to=\"exit\" />", "ASM010", AsmSeverity.Error)]
    [InlineData("<State name=\"Sit\" type=\"public\" skippable=\"false\" />", "<State name=\"Sit\" type=\"public\" skippable=\"false\" /><State name=\"Sit\" />", "ASM011", AsmSeverity.Error)]
    [InlineData("<State name=\"Sit\" type=\"public\" skippable=\"false\" />", "", "ASM012", AsmSeverity.Warning)]
    [InlineData("<Connection from=\"Wave\"  to='Sit'/>", "", "ASM013", AsmSeverity.Warning)]
    [InlineData("<Connection from=\"Sit\" to=\"exit\" />", "", "ASM014", AsmSeverity.Warning)]
    [InlineData("<Actor name=\"chair\" type=\"Object\" virtual=\"false\" />", "<Actor name=\"x\" type=\"Object\" virtual=\"false\" /><Actor name=\"chair\" />", "ASM020", AsmSeverity.Error)]
    [InlineData("<Controller target=\"chair\"", "<Controller target=\"table\"", "ASM021", AsmSeverity.Error)]
    [InlineData("<PostureManifest actors=\"x,chair\">", "<PostureManifest actors=\"x,sofa\">", "ASM021", AsmSeverity.Error)]
    [InlineData("<Parameter name=\"x:happy\" type=\"bool\" default=\"false\" />", "<Parameter name=\"x:age\" type=\"bool\" />", "ASM030", AsmSeverity.Error)]
    [InlineData("<ParameterSelector parameter=\"x:age\"", "<ParameterSelector parameter=\"x:mood\"", "ASM031", AsmSeverity.Error)]
    [InlineData("<Choice value=\"child,teen\">", "<Choice value=\"child,toddler\">", "ASM032", AsmSeverity.Warning)]
    [InlineData("<PostureSelector parameter=\"x:posture\"", "<PostureSelector parameter=\"table:posture\"", "ASM033", AsmSeverity.Error)]
    [InlineData("<Parameter name=\"x:happy\"", "<Parameter name=\"z:happy\"", "ASM034", AsmSeverity.Warning)]
    [InlineData("controller=\"@ClipController(clip=a_wave_small_x, loop_count=#1)\"", "controller=\"ClipController a_wave_small_x\"", "ASM040", AsmSeverity.Error)]
    [InlineData("unique_id=\"4\"", "unique_id=\"3\"", "ASM050", AsmSeverity.Note)]
    public void OneDefect_GivesOneIssueOfItsRule(string oldText, string newText, string rule, AsmSeverity severity)
    {
        var issues = Check(Edit(oldText, newText));

        issues.Should().ContainSingle(i => i.Rule == rule).Which.Severity.Should().Be(severity);
        issues.Where(i => i.Rule != rule && i.Severity == AsmSeverity.Error).Should().BeEmpty();
    }

    private const string TwoStatesOneClip = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Two" dcc="sage">
          <Actor name="x" type="Sim" master="true" virtual="false" />
          <State name="A" type="public" />
          <State name="B" type="public" />
          <Connection from="entry" to="A" />
          <Connection from="A" to="B" />
          <Connection from="B" to="exit" />
          <State name="A" type="public">
            <Controller target="x" controller="@ClipController(clip=gone_x, loop_count=#1)" mask="" />
          </State>
          <State name="B" type="public">
            <Controller target="x" controller="@ClipController(clip=GONE_X, loop_count=#1)" mask="" />
          </State>
        </ASM>
        """;

    private const string TwoStatesOneId = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Two" dcc="sage">
          <Actor name="x" type="Sim" master="true" virtual="false" />
          <State name="A" type="public" />
          <State name="B" type="public" />
          <Connection from="entry" to="A" />
          <Connection from="A" to="B" />
          <Connection from="B" to="exit" />
          <State name="A" type="public">
            <Controller target="x" controller="@ClipController(clip=a_one, loop_count=#1)" mask="" unique_id="7" />
          </State>
          <State name="B" type="public">
            <Controller target="x" controller="@ClipController(clip=a_two, loop_count=#1)" mask="" unique_id="7" />
          </State>
        </ASM>
        """;

    [Fact]
    public void Validate_GivesTheStateOfAProblemInAState()
    {
        var issues = Check(Edit("parameter=\"x:age\" unique_id", "parameter=\"x:nope\" unique_id"));
        issues.Single(i => i.Rule == "ASM031").States.Should().Equal("Wave");
    }

    [Fact]
    public void Validate_GivesEachStateThatPlaysAMissingClip_InOneProblem()
    {
        var issue = Check(TwoStatesOneClip, new AsmValidationOptions { ClipExists = _ => false }).Single(i => i.Rule == "ASM041");
        issue.States.Should().Equal("A", "B");
    }

    [Fact]
    public void Validate_GivesEachStateOfADuplicateUniqueId()
    {
        Check(TwoStatesOneId).Single(i => i.Rule == "ASM050").States.Should().Equal("A", "B");
    }

    [Fact]
    public void TheFindingsOfTwoRunsOnTheSameDocument_AreEqual_AlsoWithStates()
    {
        string xml = Edit("parameter=\"x:age\"", "parameter=\"x:nope\"");

        var first = Check(xml);
        var second = Check(xml);

        first.Should().Contain(i => i.States.Count > 0, "the test needs a finding with a state");
        first.SequenceEqual(second).Should().BeTrue("a finding compares its states by content");
        first.Select(i => i.GetHashCode()).Should().Equal(second.Select(i => i.GetHashCode()));
        new HashSet<AsmIssue>(first).IsSupersetOf(second).Should().BeTrue();

        first.Should().OnlyContain(i => !(i.States is List<string>), "a finding leaves the checker with states that do not change");

        var withState = first.First(i => i.States.Count > 0);
        (withState with { States = ["Other"] }).Should().NotBe(withState, "another state is another finding");
        (withState with { States = [.. withState.States] }).Should().Be(withState);
    }

    [Fact]
    public void Validate_GivesNoStateForAConnectionProblem()
    {
        Check(Edit("<Connection from=\"Sit\" to=\"exit\" />", "<Connection from=\"Sit\" to=\"Gone\" />"))
            .First(i => i.Rule == "ASM010").States.Should().BeEmpty();
    }

    [Fact]
    public void Issue_HasTheLineOfTheElement()
    {
        var issue = Check(Edit("<Connection from=\"entry\" to=\"Wave\" />", "<Connection from=\"entry\" to=\"Wav\" />"))
            .Single(i => i.Rule == "ASM010");

        issue.Line.Should().Be(12);
        issue.Message.Should().Contain("'Wav'");
    }

    [Fact]
    public void Clips_AreReportedOnlyWithALookup_AndOncePerName()
    {
        Check(AsmTestData.Valid).Should().NotContain(i => i.Rule == "ASM041");

        var issues = Check(AsmTestData.Valid, new AsmValidationOptions { ClipExists = name => name == "a_wave_small_x" });

        issues.Should().ContainSingle(i => i.Rule == "ASM041")
            .Which.Message.Should().Contain("a_wave_big_x", "it is played twice and reported once");
    }

    [Fact]
    public void Instance_IsComparedWithTheHashOfTheName_WithoutTheTopBit()
    {
        ulong hash = AsmDocument.InstanceOf("Test_Wave");

        Check(AsmTestData.Valid, new AsmValidationOptions { Instance = hash }).Should().BeEmpty();
        Check(AsmTestData.Valid, new AsmValidationOptions { Instance = hash ^ 0x8000_0000_0000_0000UL }).Should().BeEmpty();
        Check(AsmTestData.Valid, new AsmValidationOptions { Instance = hash + 1 })
            .Should().ContainSingle().Which.Rule.Should().Be("ASM060");
    }

    [Fact]
    public void StatesWithoutDeclarations_AreNotReported()
    {
        const string xml = """
            <ASM name="n">
              <Actor name="x" type="Sim" />
              <Connection from="entry" to="A" />
              <Connection from="A" to="exit" />
              <State name="A"><Controller target="x" controller="@ClipController(clip=c, loop_count=#1)" /></State>
            </ASM>
            """;

        Check(xml).Should().BeEmpty();
    }

    private const string Tuning = """
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="1">
          <T n="actor_name">x</T>
          <T n="asm_key">02D5DF13:00000000:0123456789ABCDEF</T>
          <L n="begin_states"><T>Wave<!--first--></T></L>
          <L n="end_states"><T>Sit</T><T>exit</T></L>
          <T n="target_name">chair</T>
          <T n="carry_target_name"/>
        </I>
        """;

    [Fact]
    public void TuningReference_FindsTheKeyTheStatesAndTheActors()
    {
        var xml = StyledXml.Parse(AsmTestData.Bytes(Tuning));

        var reference = AsmTuningReference.Find(xml.Root).Should().ContainSingle().Subject;

        reference.Key.Should().Be(new ResourceKey(AsmDocument.TypeId, 0, 0x0123456789ABCDEF));
        reference.States.Select(AsmTuningReference.DirectText).Should().Equal("Wave", "Sit", "exit");
        reference.Actors.Select(AsmTuningReference.DirectText).Should().Equal("x", "chair");
        reference.Validate(AsmTestData.Parse(AsmTestData.Valid)).Should().BeEmpty();
    }

    [Fact]
    public void TuningReference_ReportsAStateAndAnActorThatTheStateMachineDoesNotHave()
    {
        string tuning = Tuning.Replace(">Sit<", ">Stand<", StringComparison.Ordinal).Replace(">chair<", ">table<", StringComparison.Ordinal);
        var reference = AsmTuningReference.Find(StyledXml.Parse(AsmTestData.Bytes(tuning)).Root).Single();

        var issues = reference.Validate(AsmTestData.Parse(AsmTestData.Valid));

        issues.Select(i => (i.Rule, i.Severity)).Should().Equal(("ASM071", AsmSeverity.Error), ("ASM072", AsmSeverity.Error));
        issues[0].Message.Should().Contain("'Stand'").And.Contain("Test_Wave");
        issues[1].Message.Should().Contain("target_name 'table'");
    }

    [Fact]
    public void TuningReference_SkipsAKeyThatCannotBeRead()
    {
        var xml = StyledXml.Parse("<I><T n=\"asm_key\">not a key</T></I>"u8.ToArray());

        AsmTuningReference.Find(xml.Root).Should().BeEmpty();
    }
}
