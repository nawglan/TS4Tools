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

    [Theory]
    [InlineData("ASM071: t.xml: state 'x' is not a state", true)]
    [InlineData("ASM072: t.xml: actor", true)]
    [InlineData("ASM030: parameter 'a' is defined more than once", false)]
    [InlineData("ASM0710: x", false)]
    [InlineData("asm071: x", false)]
    [InlineData("", false)]
    public void IsTuningError_IsTrueForRulesAsm071AndAsm072Only(string error, bool expected) =>
        AsmValidator.IsTuningError(error).Should().Be(expected);

    [Fact]
    public void ToNames_GivesTheKeyTheFieldsAndThePlacesWithoutTheComment()
    {
        var xml = StyledXml.Parse(AsmTestData.Bytes(Tuning));
        var reference = AsmTuningReference.Find(xml.Root).Single();

        var names = reference.ToNames();

        names.Key.Should().Be(new ResourceKey(AsmDocument.TypeId, 0, 0x0123456789ABCDEF));
        names.States.Select(n => (n.Field, n.Name)).Should().Equal(("begin_states", "Wave"), ("end_states", "Sit"), ("end_states", "exit"));
        names.Actors.Select(n => (n.Field, n.Name)).Should().Equal(("actor_name", "x"), ("target_name", "chair"));
        var elements = reference.States.Concat(reference.Actors).ToList();
        foreach (var (name, element) in names.States.Concat(names.Actors).Zip(elements))
        {
            var (line, column) = StyledXml.PositionOf(element);
            (name.Line, name.Column).Should().Be((line, column));
            name.Line.Should().BeGreaterThan(0);
        }
    }

    private static AsmTuningNames NamesOfTuning(string tuning) =>
        AsmTuningReference.Find(StyledXml.Parse(AsmTestData.Bytes(tuning)).Root).Single().ToNames();

    [Fact]
    public void NamesValidate_GivesTheFindingsOfTheReference_StatesBeforeActors_AndSkipsEntryAndExit()
    {
        string tuning = Tuning.Replace(">Sit<", ">Stand<", StringComparison.Ordinal).Replace(">chair<", ">table<", StringComparison.Ordinal);
        var reference = AsmTuningReference.Find(StyledXml.Parse(AsmTestData.Bytes(tuning)).Root).Single();
        var document = AsmTestData.Parse(AsmTestData.Valid);

        var fromNames = reference.ToNames().Validate(document);

        fromNames.Should().Equal(reference.Validate(document));
        fromNames.Select(i => i.Rule).Should().Equal("ASM071", "ASM072");
        fromNames[1].Message.Should().Contain("target_name 'table'");
        fromNames.Should().OnlyContain(i => i.Line > 0 && i.Column > 0);
        // "exit" is in end_states of the fixture and gives no finding.
        fromNames.Should().NotContain(i => i.Message.Contains("'exit'", StringComparison.Ordinal));
        var entry = new AsmTuningNames(new ResourceKey(AsmDocument.TypeId, 0, 1),
            [new AsmTuningName("begin_states", "entry", 1, 1), new AsmTuningName("end_states", "exit", 1, 1)], []);
        entry.Validate(document).Should().BeEmpty();
    }

    [Fact]
    public void TuningRules_AreTheStateRuleAndTheActorRule_AndIsTuningErrorKnowsEachOfThem()
    {
        AsmTuningNames.StateRule.Should().Be("ASM071");
        AsmTuningNames.ActorRule.Should().Be("ASM072");
        AsmTuningNames.Rules.Should().Equal("ASM071", "ASM072");
        foreach (string rule in AsmTuningNames.Rules)
            AsmValidator.IsTuningError(rule + ": x").Should().BeTrue(rule);
        AsmValidator.IsTuningError("ASM070: x").Should().BeFalse();
        AsmValidator.IsTuningError("ASM0710: x").Should().BeFalse();
        AsmValidator.IsTuningError("x ASM071: y").Should().BeFalse();
        AsmValidator.IsTuningError("ASM071").Should().BeFalse("there is no rule part before a colon and a space");
    }

    [Fact]
    public void NamesValidate_GivesOnlyTheRulesOfTheTuningRuleList_ForAStateAndAnActorFinding()
    {
        string tuning = Tuning.Replace(">Sit<", ">Stand<", StringComparison.Ordinal).Replace(">chair<", ">table<", StringComparison.Ordinal);

        var issues = NamesOfTuning(tuning).Validate(AsmTestData.Parse(AsmTestData.Valid));

        issues.Should().HaveCount(2);
        issues.Select(i => i.Rule).Should().Equal(AsmTuningNames.StateRule, AsmTuningNames.ActorRule);
        issues.Should().OnlyContain(i => AsmTuningNames.Rules.Contains(i.Rule));
    }

    [Fact]
    public void NamesIsFor_ComparesTheTypeAndTheInstance_NotTheGroup()
    {
        var names = new AsmTuningNames(new ResourceKey(AsmDocument.TypeId, 0x55, 0x10), [], []);
        names.IsFor(0x10).Should().BeTrue();
        names.IsFor(0x11).Should().BeFalse();
        new AsmTuningNames(new ResourceKey(AsmDocument.ClipTypeId, 0, 0x10), [], []).IsFor(0x10).Should().BeFalse();
    }

    private static AsmTuningSummary Summary(string tuning, string source = "res") =>
        new(source, null, AsmTuningReference.Find(StyledXml.Parse(AsmTestData.Bytes(tuning)).Root).Select(r => r.ToNames()).ToList());

    private const ulong TuningInstance = 0x0123456789ABCDEF;

    [Fact]
    public void TuningFindings_HaveNoSource_UntilWithSource_AndFollowTheOrderOfTheTuning()
    {
        var document = AsmTestData.Parse(AsmTestData.Valid);
        string bad1 = Tuning.Replace(">Sit<", ">S1<", StringComparison.Ordinal);
        string bad2 = Tuning.Replace(">Sit<", ">S2<", StringComparison.Ordinal);
        var first = Summary(bad1, "first");
        var second = Summary(bad2, "second");

        var findings = AsmValidator.TuningFindings(document, [first, second], TuningInstance);

        findings.Select(f => f.Tuning.Source).Should().Equal("first", "second");
        findings[0].Issue.Message.Should().NotContain("first").And.Contain("'S1'");
        findings[0].WithSource().Message.Should().StartWith("first: ").And.EndWith(findings[0].Issue.Message);
        findings[1].WithSource().Message.Should().StartWith("second: ");
        AsmValidator.TuningFindings(document, [second, first], TuningInstance).Select(f => f.Tuning.Source).Should().Equal("second", "first");
    }

    [Fact]
    public void TuningFindings_KeepTheOrderOfTheReferencesOfOneResource()
    {
        var document = AsmTestData.Parse(AsmTestData.Valid);
        var a = new AsmTuningNames(new ResourceKey(AsmDocument.TypeId, 0, TuningInstance), [new AsmTuningName("begin_states", "A", 1, 1)], []);
        var b = new AsmTuningNames(new ResourceKey(AsmDocument.TypeId, 0, TuningInstance), [new AsmTuningName("begin_states", "B", 2, 1)], []);

        var findings = AsmValidator.TuningFindings(document, [new AsmTuningSummary("r", null, [a, b])], TuningInstance);

        findings.Select(f => f.Issue.Line).Should().Equal(1, 2);
    }

    [Fact]
    public void TuningFindings_GiveNothingForANullInstanceOrForTuningOfAnotherInstance()
    {
        var document = AsmTestData.Parse(AsmTestData.Valid);
        var bad = Summary(Tuning.Replace(">Sit<", ">S1<", StringComparison.Ordinal));
        AsmValidator.TuningFindings(document, [bad], TuningInstance).Should().NotBeEmpty();
        AsmValidator.TuningFindings(document, [bad], null).Should().BeEmpty();
        AsmValidator.TuningFindings(document, [bad], 0x1).Should().BeEmpty();
    }

    [Fact]
    public void TuningFindings_OfASummary_EqualThoseOfTheFile()
    {
        var document = AsmTestData.Parse(AsmTestData.Valid);
        string bad = Tuning.Replace(">Sit<", ">S1<", StringComparison.Ordinal).Replace(">chair<", ">table<", StringComparison.Ordinal);
        var file = AsmTuningFile.TryRead("tuning.xml", null, AsmTestData.Bytes(bad))!;
        var summary = new AsmTuningSummary("tuning.xml", null, file.Names);

        var fromFile = AsmValidator.TuningFindings(document, [file], TuningInstance);
        var fromSummary = AsmValidator.TuningFindings(document, [summary], TuningInstance);

        fromFile.Should().HaveCount(2);
        fromSummary.Select(f => f.Issue).Should().Equal(fromFile.Select(f => f.Issue));
        fromSummary.Select(f => f.WithSource()).Should().Equal(fromFile.Select(f => f.WithSource()));
    }

    [Fact]
    public void ValidateAndErrors_GiveTheSameForTheFilesAndForTheirSummaries()
    {
        var document = AsmTestData.Parse(AsmTestData.Valid);
        document.RenameState("Wave", "Greet");
        document.RenameActor("x", "sim");
        var file = AsmTuningFile.TryRead("tuning.xml", null, AsmTestData.Bytes(Tuning))!;
        var summary = new AsmTuningSummary("tuning.xml", null, file.Names);

        var viaFile = AsmValidator.Validate(document, [file], TuningInstance);
        var viaSummary = AsmValidator.Validate(document, [summary], TuningInstance);

        viaFile.Should().Contain(i => i.Rule == "ASM071").And.Contain(i => i.Rule == "ASM072");
        viaSummary.Should().Equal(viaFile);
        AsmValidator.Errors(document, [summary], TuningInstance).Should().Equal(AsmValidator.Errors(document, [file], TuningInstance));
        AsmValidator.Errors(document, [summary], TuningInstance).Should().NotBeEmpty();
    }
}
