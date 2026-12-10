using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for AsmDocument. Legacy has no model of the Sims 4 XML state machine (TextResources.txt line 4 lists the
/// type as text). The fixture follows the layout of the game's XML state machines.
/// </summary>
public class AsmDocumentTests
{
    [Fact]
    public void DetectForm_TellsXmlFromTheBinaryContainer()
    {
        AsmDocument.DetectForm("DATA\u0001\u0001"u8).Should().Be(AsmForm.BinaryData);
        AsmDocument.DetectForm(PackedXmlFixture.Encode("<ASM name=\"a\"/>")).Should().Be(AsmForm.BinaryData);
        AsmDocument.DetectForm("\r\n<ASM name=\"a\"/>"u8).Should().Be(AsmForm.Xml);
        AsmDocument.DetectForm([0xEF, 0xBB, 0xBF, (byte)'<']).Should().Be(AsmForm.Xml);
        AsmDocument.DetectForm("hello"u8).Should().Be(AsmForm.Unknown);
        AsmDocument.DetectForm([]).Should().Be(AsmForm.Unknown);
    }

    [Fact]
    public void Parse_RejectsAnotherRoot_AndDataThatIsNoPackedXml()
    {
        var notPacked = () => AsmDocument.Parse("DATA\u0001\u0001\0\0"u8.ToArray());
        var tuning = () => AsmDocument.Parse("<I c=\"Buff\"/>"u8.ToArray());
        var packedTuning = () => AsmDocument.Parse(PackedXmlFixture.Encode("<I c=\"Buff\"/>"));

        notPacked.Should().Throw<ResourceFormatException>();
        tuning.Should().Throw<ResourceFormatException>().WithMessage("*'I'*");
        packedTuning.Should().Throw<ResourceFormatException>().WithMessage("*'I'*");
    }

    [Fact]
    public void BinaryForm_GivesTheSameModelAsTheXmlForm()
    {
        var binary = PackedXmlFixture.Encode(AsmTestData.Valid);

        var doc = AsmDocument.Parse(binary);
        var xml = AsmTestData.Parse(AsmTestData.Valid);

        doc.SourceForm.Should().Be(AsmForm.BinaryData);
        xml.SourceForm.Should().Be(AsmForm.Xml);
        doc.Name.Should().Be(xml.Name);
        doc.Actors.Select(a => (a.Name, a.Type)).Should().Equal(xml.Actors.Select(a => (a.Name, a.Type)));
        doc.Parameters.Select(p => p.Name).Should().Equal(xml.Parameters.Select(p => p.Name));
        doc.States.Select(s => (s.Name, s.Declarations.Count, s.Bodies.Count)).Should().Equal(xml.States.Select(s => (s.Name, s.Declarations.Count, s.Bodies.Count)));
        doc.Connections.Select(c => (c.From, c.To)).Should().Equal(xml.Connections.Select(c => (c.From, c.To)));
        doc.Controllers.Select(c => c.Expression).Should().Equal(xml.Controllers.Select(c => c.Expression));
        AsmValidator.Validate(doc).Should().BeEmpty();
    }

    [Fact]
    public void BinaryForm_WithoutAChange_GivesTheSourceBytes_AndAfterAnEditGivesXml()
    {
        var binary = PackedXmlFixture.Encode(AsmTestData.Valid);
        var doc = AsmDocument.Parse(binary);

        doc.ToBytes().Should().Equal(binary);
        AsmDocument.DetectForm(doc.ToXmlBytes()).Should().Be(AsmForm.Xml);

        doc.RenameState("Sit", "SitDown");

        var edited = doc.ToBytes();
        AsmDocument.DetectForm(edited).Should().Be(AsmForm.Xml);
        var again = AsmDocument.Parse(edited);
        again.States.Select(s => s.Name).Should().Equal("Wave", "SitDown");
        again.Xml.IsExact.Should().BeTrue();
        AsmTestData.Text(edited).Should().StartWith("<?xml version=\"1.0\"?>\r\n<ASM name=\"Test_Wave\" dcc=\"sage\">\r\n  <Actor name=\"x\" type=\"Sim\" master=\"true\" virtual=\"false\" />\r\n");
    }

    [Fact]
    public void Model_ReadsActorsParametersStatesConnectionsAndClips()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        doc.Name.Should().Be("Test_Wave");
        doc.Actors.Select(a => (a.Name, a.Type)).Should().Equal(("x", "Sim"), ("chair", "Object"));
        doc.Parameters.Select(p => p.Name).Should().Equal("x:age", "x:happy");
        doc.Parameters[0].Labels.Should().Equal("child", "teen", "adult");
        doc.Parameters[1].Labels.Should().BeNull();
        doc.States.Select(s => (s.Name, s.Declarations.Count, s.Bodies.Count)).Should().Equal(("Wave", 1, 1), ("Sit", 1, 1));
        doc.Connections.Select(c => (c.From, c.To)).Should().Equal(("entry", "Wave"), ("Wave", "Sit"), ("Sit", "exit"));
        doc.Controllers.Should().HaveCount(4);
        doc.Controllers[0].Kind.Should().Be("ClipController");
        doc.Controllers[0].Arguments.Should().Equal(new Dictionary<string, string> { ["clip"] = "a_wave_small_x", ["loop_count"] = "#1" });
        doc.Controllers[3].HasClipName.Should().BeFalse("its clip comes from a parameter");
        doc.ClipNames.Should().Equal("a_wave_small_x", "a_wave_big_x");
    }

    [Fact]
    public void Model_SkipsTheEditorData()
    {
        string xml = AsmTestData.Valid.Replace("</ASM>",
            "  <SwingPrivate><Actor name=\"ghost\" /><Controller target=\"ghost\" controller=\"@ClipController(clip=ghost_clip, loop_count=#1)\" /></SwingPrivate>\n</ASM>",
            StringComparison.Ordinal);

        var doc = AsmTestData.Parse(xml);

        doc.Actors.Should().HaveCount(2);
        doc.ClipNames.Should().NotContain("ghost_clip");
        AsmValidator.Validate(doc).Should().BeEmpty();
    }

    [Fact]
    public void InstanceOf_IsTheFnv64HashOfTheLowerCaseName()
    {
        AsmDocument.InstanceOf("Test_Wave").Should().Be(AsmDocument.InstanceOf("test_wave"));
        AsmDocument.InstanceOf("").Should().Be(0xCBF29CE484222325UL);
    }

    [Fact]
    public void ClipInstancesOf_GivesTheHashOfTheLowerCaseName_AndThatHashWithTheTopBitSet()
    {
        ulong hash = AsmDocument.InstanceOf("a_wave_x");
        AsmDocument.ClipInstancesOf("A_Wave_X").Should().Be((hash, hash | 0x8000_0000_0000_0000UL));
        AsmDocument.ClipInstancesOf("").Should().Be((0xCBF29CE484222325UL, 0xCBF29CE484222325UL));
    }

    [Fact]
    public void RenameState_ChangesTheStateElementsAndTheConnections_AndNothingElse()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        int changed = doc.RenameState("Sit", "SitDown");

        changed.Should().Be(4);
        string expected = AsmTestData.Text(data)
            .Replace("<State name=\"Sit\"", "<State name=\"SitDown\"", StringComparison.Ordinal)
            .Replace("to='Sit'", "to='SitDown'", StringComparison.Ordinal)
            .Replace("from=\"Sit\"", "from=\"SitDown\"", StringComparison.Ordinal);
        AsmTestData.Text(doc.ToBytes()).Should().Be(expected);
        AsmValidator.Validate(doc).Should().BeEmpty();
    }

    [Theory]
    [InlineData("Nope", "Other", "*does not exist*")]
    [InlineData("Sit", "Wave", "*exists already*")]
    [InlineData("Sit", "exit", "*built-in*")]
    [InlineData("entry", "Start", "*built-in*")]
    public void RenameState_RefusesAnEditThatBreaksTheGraph(string oldName, string newName, string message)
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.RenameState(oldName, newName);

        act.Should().Throw<AsmEditException>().WithMessage(message);
        doc.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void RenameActor_ChangesEachPlaceThatNamesTheActor()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        int changed = doc.RenameActor("x", "y");

        changed.Should().Be(9, "the actor, 2 parameters, the manifest, 2 selectors and 3 targets");
        doc.Actors.Select(a => a.Name).Should().Equal("y", "chair");
        doc.Parameters.Select(p => p.Name).Should().Equal("y:age", "y:happy");
        doc.Root.Element("PostureManifest")!.Attribute("actors")!.Value.Should().Be("y,chair");
        doc.Controllers.Select(c => c.Target).Should().Equal("y", "y", "y", "chair");
        AsmTestData.Text(doc.ToBytes()).Should().Contain("<PostureSelector parameter=\"y:posture\" unique_id=\"1\">");
        AsmValidator.Validate(doc).Should().BeEmpty();
    }

    [Theory]
    [InlineData("nobody", "y", "*does not exist*")]
    [InlineData("x", "chair", "*exists already*")]
    [InlineData("x", "a:b", "*not a valid actor name*")]
    public void RenameActor_RefusesABadName(string oldName, string newName, string message)
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.RenameActor(oldName, newName);

        act.Should().Throw<AsmEditException>().WithMessage(message);
    }

    [Fact]
    public void ReplaceClip_ChangesOnlyTheClipArgument_WithoutCase()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        int changed = doc.ReplaceClip("A_WAVE_BIG_X", "a_wave_huge_x");

        changed.Should().Be(2);
        AsmTestData.Text(doc.ToBytes()).Should().Be(
            AsmTestData.Text(data).Replace("clip=a_wave_big_x,", "clip=a_wave_huge_x,", StringComparison.Ordinal));
    }

    [Fact]
    public void ReplaceClip_RefusesAnUnknownClip_AndABadName()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var unknown = () => doc.ReplaceClip("no_such_clip", "a");
        var bad = () => doc.ReplaceClip("a_wave_big_x", "a, b");

        unknown.Should().Throw<AsmEditException>().WithMessage("*no controller plays*");
        bad.Should().Throw<AsmEditException>().WithMessage("*not a valid clip name*");
    }

    [Fact]
    public void AddConnection_PutsItAfterTheLastOne_WithTheSameIndent()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        doc.AddConnection("Wave", "exit");

        AsmTestData.Text(doc.ToBytes()).Should().Be(AsmTestData.Text(data).Replace(
            "  <Connection from=\"Sit\" to=\"exit\" />\r\n",
            "  <Connection from=\"Sit\" to=\"exit\" />\r\n  <Connection from=\"Wave\" to=\"exit\" />\r\n", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Wave", "Sit", "*exists already*")]
    [InlineData("Wave", "Nope", "*does not exist*")]
    [InlineData("exit", "Wave", "*cannot start at 'exit'*")]
    public void AddConnection_RefusesABadConnection(string from, string to, string message)
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.AddConnection(from, to);

        act.Should().Throw<AsmEditException>().WithMessage(message);
    }

    [Fact]
    public void RemoveConnection_RemovesTheElementAndItsLine()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        doc.RemoveConnection("Wave", "Sit").Should().Be(1);

        AsmTestData.Text(doc.ToBytes()).Should().Be(
            AsmTestData.Text(data).Replace("  <Connection from=\"Wave\"  to='Sit'/>\r\n", "", StringComparison.Ordinal));
        var missing = () => doc.RemoveConnection("Wave", "Sit");
        missing.Should().Throw<AsmEditException>().WithMessage("*does not exist*");
    }

    [Fact]
    public void AddThenRemoveConnection_GivesTheSourceBytes()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        doc.AddConnection("Wave", "exit");
        doc.RemoveConnection("Wave", "exit");

        doc.ToBytes().Should().Equal(data);
    }

    [Fact]
    public void CloneState_CopiesDeclarationBodyAndConnections_WithNewUniqueIds()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        int connections = doc.CloneState("Wave", "WaveFast");

        connections.Should().Be(2, "entry -> Wave and Wave -> Sit are copied");
        doc.States.Select(s => (s.Name, s.Declarations.Count, s.Bodies.Count)).Should().Equal(("Wave", 1, 1), ("WaveFast", 1, 1), ("Sit", 1, 1));
        doc.Connections.Select(c => (c.From, c.To)).Should().Equal(
            ("entry", "Wave"), ("entry", "WaveFast"), ("Wave", "Sit"), ("WaveFast", "Sit"), ("Sit", "exit"));
        var ids = doc.GameElements().Select(e => (string?)e.Attribute("unique_id")).Where(id => id is not null).ToList();
        ids.Should().OnlyHaveUniqueItems();
        ids.Should().Contain(["8", "9", "10", "11"], "the copy of IDs 1 to 4 continues after the largest ID, 7");
        AsmValidator.Validate(doc).Should().BeEmpty();

        string text = AsmTestData.Text(doc.ToBytes());
        text.Should().Contain("  <State name=\"Wave\" type=\"public\" skippable=\"false\" />\r\n  <State name=\"WaveFast\" type=\"public\" skippable=\"false\" />\r\n");
        text.Should().Contain("  </State>\r\n  <State name=\"WaveFast\" type=\"public\" skippable=\"false\">\r\n    <description></description>\r\n    <PostureSelector parameter=\"x:posture\" unique_id=\"8\">");
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Should().NotContain("\r", "each line end of the copy is CRLF");
    }

    [Fact]
    public void RemoveState_RemovesTheState_ItsBodies_AndItsConnections()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        int removed = doc.RemoveState("Wave");

        removed.Should().Be(2, "entry -> Wave and Wave -> Sit are removed");
        doc.States.Select(s => s.Name).Should().Equal("Sit");
        doc.Connections.Select(c => (c.From, c.To)).Should().Equal(("Sit", "exit"));
        AsmValidator.Validate(doc).Select(d => d.Rule).Should().NotContain(["ASM010", "ASM012"]);
        AsmTestData.Text(doc.ToBytes()).Should().NotContain("name=\"Wave\"").And.NotContain("a_wave_small_x");
    }

    [Fact]
    public void RemoveState_ThenTheSameAsCloneAndRemove_KeepsTheBytes()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        doc.CloneState("Wave", "Tmp").Should().Be(2);
        doc.RemoveState("Tmp").Should().Be(2);

        doc.ToBytes().Should().Equal(data);
    }

    [Fact]
    public void RemoveState_KeepsAReferenceInsideTheStateThatPointsIntoIt()
    {
        string xml = AsmTestData.Valid.Replace("</PostureSelector>", "<Reference target=\"3\" /></PostureSelector>", StringComparison.Ordinal);
        var doc = AsmTestData.Parse(xml);
        doc.ReferencesTo(doc.GameElements().First(e => (string?)e.Attribute("unique_id") == "3")).Should().ContainSingle("the Reference is in the state");

        doc.RemoveState("Wave").Should().Be(2);

        doc.States.Select(s => s.Name).Should().Equal("Sit");
    }

    [Fact]
    public void RemoveState_Refusals_ChangeNothing()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid.Replace(
            "<Controller target=\"chair\" controller=\"@ClipController(clip={chair_clip}, loop_count=#1)\" mask=\"\" unique_id=\"7\" />",
            "<Reference target=\"4\" />", StringComparison.Ordinal));

        var entry = () => doc.RemoveState("entry");
        var exit = () => doc.RemoveState("exit");
        var missing = () => doc.RemoveState("Nope");
        var referenced = () => doc.RemoveState("Wave");

        entry.Should().Throw<AsmEditException>().WithMessage("'entry' is a built-in state");
        exit.Should().Throw<AsmEditException>().WithMessage("'exit' is a built-in state");
        missing.Should().Throw<AsmEditException>().WithMessage("state 'Nope' does not exist");
        referenced.Should().Throw<AsmEditException>().WithMessage(
            "state 'Wave' holds content that a Reference in state 'Sit' points at (unique_id '4'); remove that Reference first");
        doc.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void CloneState_LeavesTheSourceBytes_AndTakesChangesToTheCopyOnly()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        doc.CloneState("Wave", "WaveFast", copyConnections: false);
        doc.ReplaceClip("a_wave_big_x", "a_wave_fast_x", "WaveFast").Should().Be(1);
        doc.SetStateAttribute("WaveFast", "skippable", "true").Should().Be(2);

        doc.Connections.Should().HaveCount(3);
        var original = doc.Root.Elements("State").Where(s => (string?)s.Attribute("name") == "Wave").ToList();
        original.Should().OnlyContain(s => (string?)s.Attribute("skippable") == "false");
        doc.ClipNames.Should().Equal("a_wave_small_x", "a_wave_big_x", "a_wave_fast_x");
        AsmValidator.Validate(doc).Should().ContainSingle().Which.Rule.Should().Be("ASM013", "the copy has no connection yet");
        // All lines of the source are still there, in order.
        var after = AsmTestData.Text(doc.ToBytes()).Split("\r\n").ToList();
        int at = 0;
        foreach (var line in AsmTestData.Text(data).Split("\r\n"))
        {
            at = after.IndexOf(line, at) + 1;
            at.Should().BeGreaterThan(0, $"the line '{line}' is kept");
        }
    }

    [Fact]
    public void CloneState_RemapsAReferenceIntoTheCopy_AndKeepsOneThatPointsOutside()
    {
        string xml = AsmTestData.Valid.Replace("<MakeController unique_id=\"5\">",
            "<Reference target=\"6\" />\n    <Reference target=\"3\" />\n    <MakeController unique_id=\"5\">", StringComparison.Ordinal);
        var doc = AsmTestData.Parse(xml);

        doc.CloneState("Sit", "Sit2");

        var copy = doc.Root.Elements("State").Last(s => (string?)s.Attribute("name") == "Sit2");
        string inside = (string)copy.Descendants("Controller").First().Attribute("unique_id")!;
        copy.Elements("Reference").Select(r => (string)r.Attribute("target")!).Should().Equal(inside, "3");
        inside.Should().NotBe("6");
    }

    [Theory]
    [InlineData("Nope", "New", "*does not exist*")]
    [InlineData("Wave", "Sit", "*exists already*")]
    [InlineData("Wave", "entry", "*built-in*")]
    public void CloneState_RefusesABadName(string source, string newName, string message)
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.CloneState(source, newName);

        act.Should().Throw<AsmEditException>().WithMessage(message);
        doc.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void AddState_AddsADeclarationAndABodyInTheLayoutOfTheFile()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        doc.AddState("Bow", "chair", "a_bow_chair");
        doc.AddConnection("Sit", "Bow");
        doc.AddConnection("Bow", "exit");

        AsmValidator.Validate(doc).Should().BeEmpty();
        string text = AsmTestData.Text(doc.ToBytes());
        text.Should().Contain("  <State name=\"Sit\" type=\"public\" skippable=\"false\" />\r\n  <State name=\"Bow\" type=\"public\" skippable=\"false\" />\r\n  <Connection from=\"entry\"");
        text.Should().EndWith(
            "  </State>\r\n  <State name=\"Bow\" type=\"public\" skippable=\"false\">\r\n"
            + "    <Controller target=\"chair\" controller=\"@ClipController(clip=a_bow_chair, loop_count=#1)\" mask=\"\" unique_id=\"8\" />\r\n"
            + "  </State>\r\n</ASM>");
    }

    [Fact]
    public void AddState_InAFileWithoutStates_UsesTheAttributesOfTheGame()
    {
        var doc = AsmTestData.Parse("<ASM name=\"n\">\n  <Actor name=\"x\" type=\"Sim\" />\n</ASM>");

        doc.AddState("Only", "x", "a_clip_x");
        doc.AddConnection("entry", "Only");
        doc.AddConnection("Only", "exit");

        AsmValidator.Validate(doc).Should().BeEmpty();
        AsmTestData.Text(doc.ToBytes()).Should().Be(
            "<ASM name=\"n\">\r\n  <Actor name=\"x\" type=\"Sim\" />\r\n"
            + "  <State name=\"Only\" type=\"public\" skippable=\"false\" interrupt_this=\"false\" focus=\"none\" facialoverlays=\"false\">\r\n"
            + "    <Controller target=\"x\" controller=\"@ClipController(clip=a_clip_x, loop_count=#1)\" overridePosture=\"false\" mask=\"\" track=\"normal\" transition_class_in=\"Default\" transition_class_out=\"Default\" ik_configuration=\"\" focus=\"none\" />\r\n"
            + "  </State>\r\n  <Connection from=\"entry\" to=\"Only\" />\r\n  <Connection from=\"Only\" to=\"exit\" />\r\n</ASM>");
    }

    [Theory]
    [InlineData("Wave", "x", "a", "*exists already*")]
    [InlineData("New", "nobody", "a", "*actor 'nobody' does not exist*")]
    [InlineData("New", "x", "a b", "*not a valid clip name*")]
    public void AddState_RefusesBadInput(string name, string actor, string clip, string message)
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.AddState(name, actor, clip);

        act.Should().Throw<AsmEditException>().WithMessage(message);
    }

    [Fact]
    public void ReplaceClip_InOneState_NeedsThatStateToPlayTheClip()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var notPlayed = () => doc.ReplaceClip("a_wave_small_x", "b", "Sit");
        var noState = () => doc.ReplaceClip("a_wave_small_x", "b", "Nope");

        notPlayed.Should().Throw<AsmEditException>().WithMessage("*no controller of state 'Sit' plays*");
        noState.Should().Throw<AsmEditException>().WithMessage("*state 'Nope' does not exist*");
        doc.ReplaceClip("a_wave_big_x", "b", "Sit").Should().Be(1);
        doc.ClipNames.Should().Contain("a_wave_big_x", "state Wave still plays it");
    }

    [Fact]
    public void SetStateAttribute_RefusesTheName_AndAnUnknownState()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var name = () => doc.SetStateAttribute("Wave", "name", "X");
        var missing = () => doc.SetStateAttribute("Nope", "focus", "none");

        name.Should().Throw<AsmEditException>().WithMessage("*RenameState*");
        missing.Should().Throw<AsmEditException>().WithMessage("*does not exist*");
        doc.SetStateAttribute("Wave", "skippable", "false").Should().Be(0, "the value is the same");
    }

    [Fact]
    public void AddActor_AddsAfterTheLastActor_WithTheAttributesThatTheOthersHave()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        doc.AddActor("y", "Sim");

        doc.Actors.Select(a => a.Name).Should().Equal("x", "chair", "y");
        AsmTestData.Text(doc.ToBytes()).Should().Contain(
            "  <Actor name=\"chair\" type=\"Object\" virtual=\"false\" />\r\n  <Actor name=\"y\" type=\"Sim\" master=\"false\" virtual=\"false\" />\r\n  <Parameter name=\"x:age\"");
        AsmValidator.Validate(doc).Should().BeEmpty();
    }

    [Fact]
    public void AddActor_InAFileWithoutActors_PutsItBeforeTheFirstParameter_WithVirtual()
    {
        var doc = AsmTestData.Parse("<ASM name=\"n\">\n  <Parameter name=\"x:a\" type=\"string\" />\n  <State name=\"S\" />\n</ASM>");

        doc.AddActor("x", "Prop");

        AsmTestData.Text(doc.ToBytes()).Should().Be(
            "<ASM name=\"n\">\r\n  <Actor name=\"x\" type=\"Prop\" virtual=\"false\" />\r\n  <Parameter name=\"x:a\" type=\"string\" />\r\n  <State name=\"S\" />\r\n</ASM>");
    }

    [Fact]
    public void AddActor_ThenRemoveActor_KeepsTheBytes()
    {
        foreach (string xml in new[] { AsmTestData.Valid, "<ASM name=\"n\">\n  <Parameter name=\"a\" type=\"string\" />\n</ASM>" })
        {
            var data = AsmTestData.Bytes(xml);
            var doc = AsmDocument.Parse(data);

            doc.AddActor("y", "Object");
            doc.RemoveActor("y");

            doc.ToBytes().Should().Equal(data);
        }
    }

    [Theory]
    [InlineData("x", "Sim", "*exists already*")]
    [InlineData("", "Sim", "*is empty*")]
    [InlineData("a:b", "Sim", "*not a valid actor name*")]
    [InlineData("a b", "Sim", "*not a valid actor name*")]
    [InlineData("a,b", "Sim", "*not a valid actor name*")]
    [InlineData("y", "sim", "*not an actor type (Sim, Object, Prop)*")]
    public void AddActor_Refusals_ChangeNothing(string name, string type, string message)
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.AddActor(name, type);

        act.Should().Throw<AsmEditException>().WithMessage(message);
        doc.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void RemoveActor_RemovesAnActorThatNothingUses()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);
        doc.AddActor("y", "Sim");

        doc.RemoveActor("y");

        doc.Actors.Select(a => a.Name).Should().Equal("x", "chair");
    }

    [Fact]
    public void RemoveActor_Refusals_ChangeNothing()
    {
        var doc = AsmTestData.Parse("""
            <ASM name="n">
              <Actor name="x" type="Sim" />
              <Actor name="chair" type="Object" />
              <Actor name="free" type="Object" />
              <State name="Wave" />
              <State name="Wave">
                <Controller target="chair" controller="@ClipController(clip=a, loop_count=#1)" />
                <Controller target="chair" controller="@ClipController(clip=b, loop_count=#1)" />
                <ParameterSelector parameter="x:age" unique_id="1" />
              </State>
            </ASM>
            """);

        var missing = () => doc.RemoveActor("nobody");
        var controllers = () => doc.RemoveActor("chair");
        var selector = () => doc.RemoveActor("x");

        missing.Should().Throw<AsmEditException>().WithMessage("actor 'nobody' does not exist");
        controllers.Should().Throw<AsmEditException>().WithMessage("actor 'chair' is used in 2 place(s), first by a controller in state 'Wave'*");
        selector.Should().Throw<AsmEditException>().WithMessage("actor 'x' is used in 1 place(s), first by a ParameterSelector in state 'Wave'*");
        doc.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void RemoveActor_RefusesAnActorThatAParameterOrAManifestNames()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.RemoveActor("chair");
        var withParameters = () => doc.RemoveActor("x");

        act.Should().Throw<AsmEditException>().WithMessage("actor 'chair' is used in 2 place(s), first by a PostureManifest*");
        withParameters.Should().Throw<AsmEditException>().WithMessage("actor 'x' is used in 8 place(s), first by the parameter 'x:age'*");
        doc.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void AddParameter_Enum_WritesLabelsAndDefault_AfterTheLastParameter()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        doc.AddParameter("x:mood", "enum", ["happy", "sad"]);

        doc.Parameters.Select(p => p.Name).Should().Equal("x:age", "x:happy", "x:mood");
        AsmTestData.Text(doc.ToBytes()).Should().Contain(
            "  <Parameter name=\"x:happy\" type=\"bool\" default=\"false\" />\r\n  <Parameter name=\"x:mood\" type=\"enum\" labels=\"happy,sad\" default=\"happy\" />\r\n  <PostureManifest");
        AsmValidator.Validate(doc).Should().BeEmpty();
    }

    [Fact]
    public void AddParameter_EnumWithADefault_BoolAndString()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        doc.AddParameter("x:mood", "enum", ["happy", "sad"], "sad");
        doc.AddParameter("x:flag", "bool");
        doc.AddParameter("x:flag2", "bool", null, "true");
        doc.AddParameter("x:text", "string");

        string text = AsmTestData.Text(doc.ToBytes());
        text.Should().Contain("<Parameter name=\"x:mood\" type=\"enum\" labels=\"happy,sad\" default=\"sad\" />");
        text.Should().Contain("<Parameter name=\"x:flag\" type=\"bool\" labels=\"true,false\" default=\"false\" />");
        text.Should().Contain("<Parameter name=\"x:flag2\" type=\"bool\" labels=\"true,false\" default=\"true\" />");
        text.Should().Contain("<Parameter name=\"x:text\" type=\"string\" />");
    }

    [Fact]
    public void AddParameter_WithoutAParameter_GoesAfterTheLastActor()
    {
        var doc = AsmTestData.Parse("<ASM name=\"n\">\n  <Actor name=\"x\" type=\"Sim\" />\n  <State name=\"S\" />\n</ASM>");

        doc.AddParameter("x:a", "string");

        AsmTestData.Text(doc.ToBytes()).Should().Be(
            "<ASM name=\"n\">\r\n  <Actor name=\"x\" type=\"Sim\" />\r\n  <Parameter name=\"x:a\" type=\"string\" />\r\n  <State name=\"S\" />\r\n</ASM>");
    }

    [Fact]
    public void AddParameter_ThenRemoveParameter_KeepsTheBytes()
    {
        var data = AsmTestData.Bytes(AsmTestData.Valid);
        var doc = AsmDocument.Parse(data);

        doc.AddParameter("x:mood", "enum", ["happy", "sad"]);
        doc.RemoveParameter("x:mood");
        doc.AddParameter("x:flag", "bool");
        doc.RemoveParameter("x:flag");

        doc.ToBytes().Should().Equal(data);
    }

    [Theory]
    [InlineData("x:age", "string", null, null, "*exists already*")]
    [InlineData("x:new", "int", null, null, "*not a parameter type (enum, bool, string)*")]
    [InlineData("", "string", null, null, "*is empty*")]
    [InlineData("x: new", "string", null, null, "*not a valid parameter name*")]
    [InlineData("x:new", "enum", null, null, "*needs at least one label*")]
    [InlineData("x:new", "enum", new string[0], null, "*needs at least one label*")]
    [InlineData("x:new", "enum", new[] { "a", "" }, null, "*label of an enum parameter is empty*")]
    [InlineData("x:new", "enum", new[] { "a", "a" }, null, "*label 'a' is in the list two times*")]
    [InlineData("x:new", "enum", new[] { "a,b" }, null, "*not a valid label*")]
    [InlineData("x:new", "enum", new[] { "a", "b" }, "c", "*default 'c' is not one of the labels*")]
    [InlineData("x:new", "bool", null, "yes", "*not 'true' or 'false'*")]
    [InlineData("x:new", "bool", new[] { "a" }, null, "*has no labels*")]
    [InlineData("x:new", "string", new[] { "a" }, null, "*has no labels*")]
    [InlineData("x:new", "string", null, "a", "*has no default*")]
    public void AddParameter_Refusals_ChangeNothing(string name, string type, string[]? labels, string? defaultValue, string message)
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid);

        var act = () => doc.AddParameter(name, type, labels, defaultValue);

        act.Should().Throw<AsmEditException>().WithMessage(message);
        doc.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void RemoveParameter_Refusals_ChangeNothing()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid.Replace("</PostureSelector>", "<ParameterSelector parameter=\"x:age\" unique_id=\"9\" /></PostureSelector>", StringComparison.Ordinal));

        var missing = () => doc.RemoveParameter("x:nope");
        var used = () => doc.RemoveParameter("x:age");

        missing.Should().Throw<AsmEditException>().WithMessage("parameter 'x:nope' does not exist");
        used.Should().Throw<AsmEditException>().WithMessage("parameter 'x:age' is used by 2 selector(s), first in state 'Wave'*");
        doc.Xml.IsModified.Should().BeFalse();
        doc.RemoveParameter("x:happy");
        doc.Parameters.Select(p => p.Name).Should().Equal("x:age");
    }

    [Fact]
    public void RemoveParameter_RefusesAParameterThatAControllerExpressionNames()
    {
        var doc = AsmTestData.Parse(AsmTestData.Valid.Replace("<Parameter name=\"x:happy\"", "<Parameter name=\"chair_clip\" type=\"string\" />\n  <Parameter name=\"x:happy\"", StringComparison.Ordinal));

        var act = () => doc.RemoveParameter("chair_clip");

        act.Should().Throw<AsmEditException>().WithMessage("parameter 'chair_clip' is used in 1 place(s), first by a controller in state 'Sit'*");
        doc.Xml.IsModified.Should().BeFalse();
    }
}
