using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for AsmEditText. Each test pins a text literally: these are the texts of <c>ts4tools asm</c>, documented in
/// docs/agent-guide.md, and the state machine editor shows them in its status line. Legacy has no counterpart.
/// </summary>
public class AsmEditTextTests
{
    [Fact]
    public void Renames()
    {
        AsmEditText.RenameState("Wave", "Greet", 4).Should().Be("state 'Wave' -> 'Greet' in 4 attribute(s)");
        AsmEditText.RenameActor("x", "z", 7).Should().Be("actor 'x' -> 'z' in 7 attribute(s)");
        AsmEditText.RenameTuningValues(2, "Wave", "Greet").Should().Be("2 tuning value(s) 'Wave' -> 'Greet'");
        AsmEditText.TuningValuesSuffix(3).Should().Be(", 3 tuning value(s)");
        AsmEditText.TuningValuesSuffix(0).Should().BeEmpty();
    }

    [Fact]
    public void ReplaceClip_CloneState_AddState_AddSelector()
    {
        AsmEditText.ReplaceClip("c_wave_x", "a_nod_x", 1).Should().Be("clip 'c_wave_x' -> 'a_nod_x' in 1 controller(s)");
        AsmEditText.CloneState("Wave", "Wave2", 2, 0, 0).Should().Be("cloned state 'Wave' as 'Wave2' with 2 connection(s), 0 clip(s) swapped, 0 attribute(s) set");
        AsmEditText.CloneState("Wave", "Wave2", 1, 3, 4).Should().Be("cloned state 'Wave' as 'Wave2' with 1 connection(s), 3 clip(s) swapped, 4 attribute(s) set");
        AsmEditText.AddState("Nod", "x", "a_nod_x", 0).Should().Be("added state 'Nod' (actor 'x', clip 'a_nod_x') with 0 connection(s)");
        AsmEditText.AddSelector("Bow", "x:mood", 2).Should().Be("state 'Bow': added a ParameterSelector on 'x:mood' with 2 choice(s)");
    }

    [Fact]
    public void AddChoice_HasTheClipPartAndTheCopiesPartWhenGiven()
    {
        AsmEditText.AddChoice("Wave", "teen", new AsmChoiceEdit(3, 0, 0), null).Should().Be("state 'Wave': added choice 'teen' (#3)");
        AsmEditText.AddChoice("Wave", "teen", new AsmChoiceEdit(3, 1, 0), "a_nod_x")
            .Should().Be("state 'Wave': added choice 'teen' (#3), clip 'a_nod_x' in 1 controller(s)");
        AsmEditText.AddChoice("Wave", "teen", new AsmChoiceEdit(3, 1, 2), "a_nod_x")
            .Should().Be("state 'Wave': added choice 'teen' (#3), clip 'a_nod_x' in 1 controller(s), 2 Reference(s) replaced by a copy of the shared content");
    }

    [Fact]
    public void ChoiceAndControllerEdits()
    {
        AsmEditText.RemoveChoice("Wave", "#1").Should().Be("state 'Wave': removed choice '#1'");
        AsmEditText.SetChoiceClip("Wave", "child", "a_nod_x", new AsmChoiceEdit(0, 1, 0))
            .Should().Be("state 'Wave': choice 'child' plays 'a_nod_x' in 1 controller(s)");
        AsmEditText.SetChoiceClip("Wave", "child", "a_nod_x", new AsmChoiceEdit(0, 1, 1))
            .Should().Be("state 'Wave': choice 'child' plays 'a_nod_x' in 1 controller(s), 1 Reference(s) replaced by a copy of the shared content");
        AsmEditText.SetControllerClip("Bow", "5", "a_nod_x", new AsmControllerEdit(0, 1, 0))
            .Should().Be("state 'Bow': controller '5' plays 'a_nod_x' in 1 controller(s)");
        AsmEditText.SetControllerClip("Bow", "5", "a_nod_x", new AsmControllerEdit(0, 2, 3))
            .Should().Be("state 'Bow': controller '5' plays 'a_nod_x' in 2 controller(s), 3 Reference(s) replaced by a copy of the shared content");
        AsmEditText.UnshareChoice("Wave", "#2", 0).Should().Be("state 'Wave': choice '#2' has its own content");
        AsmEditText.UnshareChoice("Wave", "#2", 1)
            .Should().Be("state 'Wave': choice '#2' has its own content, 1 Reference(s) replaced by a copy of the shared content");
    }

    [Fact]
    public void StateActorAndConnectionEdits()
    {
        AsmEditText.RemoveState("Bow", 2).Should().Be("removed state 'Bow' with 2 connection(s)");
        AsmEditText.AddActor("y", "Object").Should().Be("added actor 'y' (Object)");
        AsmEditText.RemoveActor("y").Should().Be("removed actor 'y'");
        AsmEditText.Connect("Bow", "Wave").Should().Be("added connection 'Bow' -> 'Wave'");
        AsmEditText.Disconnect("Wave", "Bow", 1).Should().Be("removed 1 connection(s) 'Wave' -> 'Bow'");
    }

    [Fact]
    public void Parameters()
    {
        var element = new System.Xml.Linq.XElement("Parameter");
        AsmEditText.AddParameter(new AsmParameter("x:size", "enum", ["small", "big"], "small", element))
            .Should().Be("added parameter 'x:size' (enum: small, big; default small)");
        AsmEditText.AddParameter(new AsmParameter("x:on", "bool", null, "false", element)).Should().Be("added parameter 'x:on' (bool; default false)");
        AsmEditText.AddParameter(new AsmParameter("x:name", "string", null, null, element)).Should().Be("added parameter 'x:name' (string)");
        AsmEditText.RemoveParameter("x:mood").Should().Be("removed parameter 'x:mood'");
    }
}
