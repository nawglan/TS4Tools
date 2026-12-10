using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for the selector edits of AsmDocument. Legacy has no counterpart (TextResources.txt line 4 lists the type
/// as text). The fixture follows the layout of the game's XML state machines: a selector with choices, and a
/// Reference that shares the content of another choice.
/// </summary>
public class AsmSelectorTests
{
    private const string Machine = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Wave">
          <Actor name="x" type="Sim" />
          <Parameter name="x:age" type="enum" labels="child,teen,adult" default="adult" />
          <Parameter name="x:mood" type="enum" labels="happy,sad" default="happy" />
          <State name="Wave" type="public" />
          <State name="Bow" type="public" />
          <Connection from="entry" to="Wave" />
          <Connection from="Wave" to="Bow" />
          <Connection from="Bow" to="exit" />
          <State name="Wave" type="public">
            <description />
            <ParameterSelector parameter="x:age" unique_id="3">
              <Choice value="child">
                <Controller target="x" controller="@ClipController(clip=c_wave_x, loop_count=#1)" unique_id="1">
                  <TransitionClassList>
                    <Transition transition_class_name="Default" />
                  </TransitionClassList>
                </Controller>
              </Choice>
              <Choice value="adult">
                <RandomSelector repeatweight="1" unique_id="4">
                  <Choice weight="1" avoidRepeat="False">
                    <Controller target="x" controller="@ClipController(clip=a_wave_x, loop_count=#1)" unique_id="2" />
                  </Choice>
                  <Choice weight="2" avoidRepeat="False">
                    <Reference target="1" />
                  </Choice>
                </RandomSelector>
              </Choice>
            </ParameterSelector>
          </State>
          <State name="Bow" type="public">
            <description />
            <Controller target="x" controller="@ClipController(clip=a_bow_x, loop_count=#1)" unique_id="5">
              <TransitionClassList>
                <Transition transition_class_name="Default" />
              </TransitionClassList>
            </Controller>
          </State>
        </ASM>
        """;

    private static string Edited(AsmDocument document) => AsmTestData.Text(document.ToBytes());

    private static void ShouldHaveNoError(AsmDocument document) =>
        AsmValidator.Validate(document).Where(i => i.Severity == AsmSeverity.Error).Should().BeEmpty();

    [Fact]
    public void SelectorsOf_ListsTheSelectorsInDocumentOrder_WithWhatEachChoiceHolds()
    {
        var selectors = AsmTestData.Parse(Machine).SelectorsOf("Wave");

        selectors.Should().HaveCount(2);
        selectors[0].Should().BeEquivalentTo(new { Index = 1, Kind = "ParameterSelector", Parameter = "x:age", Id = "3", Depth = 0 });
        selectors[0].Choices.Select(c => c.Value).Should().Equal("child", "adult");
        selectors[0].Choices[0].Clips.Should().Equal("c_wave_x");
        selectors[0].Choices[1].Clips.Should().BeEmpty("the clip is in the selector below");
        selectors[0].Choices[1].NestedSelectors.Should().Equal(2);
        selectors[1].Should().BeEquivalentTo(new { Index = 2, Kind = "RandomSelector", Parameter = (string?)null, Id = "4", Depth = 1 });
        selectors[1].Choices.Select(c => c.Weight).Should().Equal("1", "2");
        selectors[1].Choices[1].References.Should().Equal("1");
    }

    [Fact]
    public void SelectorsOf_AStateWithoutASelector_IsEmpty_AndAMissingStateThrows()
    {
        var document = AsmTestData.Parse(Machine);

        document.SelectorsOf("Bow").Should().BeEmpty();
        FluentActions.Invoking(() => document.SelectorsOf("Gone")).Should().Throw<AsmEditException>().WithMessage("*'Gone' does not exist*");
    }

    [Fact]
    public void AddChoice_CopiesAChoiceWithNewIds_AndKeepsTheLayout()
    {
        var document = AsmTestData.Parse(Machine);

        int index = document.AddChoice("Wave", "x:age", "teen", like: "child").Choice;

        index.Should().Be(3);
        string text = Edited(document);
        text.Should().Contain("""
                  </Choice>
                  <Choice value="teen">
                    <Controller target="x" controller="@ClipController(clip=c_wave_x, loop_count=#1)" unique_id="6">
                      <TransitionClassList>
                        <Transition transition_class_name="Default" />
                      </TransitionClassList>
                    </Controller>
                  </Choice>
                </ParameterSelector>
            """.ReplaceLineEndings(document.Xml.NewLine));
        ShouldHaveNoError(document);
        AsmTestData.Parse(text).SelectorsOf("Wave")[0].Choices.Select(c => c.Value).Should().Equal("child", "adult", "teen");
    }

    [Fact]
    public void AddChoice_ToARandomSelector_SetsTheWeight_AndRemapsAReferenceInsideTheCopy()
    {
        var document = AsmTestData.Parse(Machine);

        document.AddChoice("Wave", "random", "5", like: "#1");
        document.AddChoice("Wave", "x:age", "teen", like: "adult");

        var selectors = document.SelectorsOf("Wave");
        selectors[1].Choices.Select(c => c.Weight).Should().Equal("1", "2", "5");
        // The copy of 'adult' holds a copy of the random selector; the reference to '1' points outside the copy and stays.
        selectors[0].Choices[2].NestedSelectors.Should().Equal(3);
        selectors[2].Choices[1].References.Should().Equal("1");
        selectors[2].Id.Should().NotBe("4");
    }

    [Fact]
    public void AddChoice_RejectsAValueThatExists_AMissingSelector_AndAnAmbiguousOne()
    {
        var document = AsmTestData.Parse(Machine);

        FluentActions.Invoking(() => document.AddChoice("Wave", "x:age", "child")).Should().Throw<AsmEditException>().WithMessage("*has a choice 'child' already*");
        FluentActions.Invoking(() => document.AddChoice("Wave", "x:mood", "sad")).Should().Throw<AsmEditException>().WithMessage("*no selector 'x:mood'*#1 ParameterSelector x:age*");
        FluentActions.Invoking(() => document.AddChoice("Wave", null, "teen")).Should().Throw<AsmEditException>().WithMessage("*has 2 selectors*");
        FluentActions.Invoking(() => document.AddChoice("Bow", null, "teen")).Should().Throw<AsmEditException>().WithMessage("*has no selector*");
        FluentActions.Invoking(() => document.AddChoice("Wave", "#1", "teen", like: "old")).Should().Throw<AsmEditException>().WithMessage("*no choice 'old'*'child', 'adult'*");
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void RemoveChoice_RemovesTheChoiceAndItsLine()
    {
        var document = AsmTestData.Parse(Machine);

        document.RemoveChoice("Wave", "#2", "#2");

        string text = Edited(document);
        text.Should().NotContain("Reference").And.NotContain("weight=\"2\"");
        text.Should().Contain("""
                      </Choice>
                    </RandomSelector>
            """.ReplaceLineEndings(document.Xml.NewLine));
        ShouldHaveNoError(document);
    }

    [Fact]
    public void RemoveChoice_RefusesAChoiceThatAReferencePointsInto_AndTheOnlyChoice()
    {
        var document = AsmTestData.Parse(Machine);

        FluentActions.Invoking(() => document.RemoveChoice("Wave", "x:age", "child")).Should().Throw<AsmEditException>().WithMessage("*Reference in choice '#2' of selector '4' in state 'Wave' points at unique_id '1', inside the choice to remove*");
        document.RemoveChoice("Wave", "random", "#2");
        FluentActions.Invoking(() => document.RemoveChoice("Wave", "random", "#1")).Should().Throw<AsmEditException>().WithMessage("*only one*");
    }

    [Fact]
    public void SetChoiceClip_ChangesOnlyTheChoice()
    {
        var document = AsmTestData.Parse(Machine);

        int changed = document.SetChoiceClip("Wave", "x:age", "child", "c_wave_big_x").Controllers;

        changed.Should().Be(1);
        document.SelectorsOf("Wave")[0].Choices[0].Clips.Should().Equal("c_wave_big_x");
        document.ClipNames.Should().Equal("c_wave_big_x", "a_wave_x", "c_wave_x", "a_bow_x");
    }

    [Fact]
    public void SetChoiceClip_OnAChoiceThatAnotherChoicePointsInto_GivesTheOtherChoiceACopyWithTheOldClip()
    {
        var document = AsmTestData.Parse(Machine);

        document.SetChoiceClip("Wave", "x:age", "child", "c_wave_big_x").Controllers.Should().Be(1);

        // The random choice #2 of 'adult' had a Reference to the controller of 'child'.
        string text = Edited(document);
        text.Should().Contain("""
                      <Choice weight="2" avoidRepeat="False">
                        <Controller target="x" controller="@ClipController(clip=c_wave_x, loop_count=#1)" unique_id="6">
                          <TransitionClassList>
                            <Transition transition_class_name="Default" />
                          </TransitionClassList>
                        </Controller>
                      </Choice>
            """.ReplaceLineEndings(document.Xml.NewLine));
        text.Should().NotContain("Reference");
        document.SelectorsOf("Wave")[1].Choices[1].Clips.Should().Equal("c_wave_x");
        ShouldHaveNoError(document);
    }

    // A third choice of x:age that plays the RandomSelector of 'adult' through a Reference, as game files do.
    private static readonly string SharedSelectorMachine = Machine.Replace(
        "<Choice value=\"adult\">",
        "<Choice value=\"teen\"><Reference target=\"4\" /></Choice><Choice value=\"adult\">",
        StringComparison.Ordinal);

    [Fact]
    public void SetChoiceClip_InASelectorThatAnotherChoicePlaysThroughAReference_GivesTheOtherChoiceACopy()
    {
        var document = AsmTestData.Parse(SharedSelectorMachine);

        document.SetChoiceClip("Wave", "random", "#1", "new_x").Controllers.Should().Be(1);

        var selectors = document.SelectorsOf("Wave");
        selectors.Should().HaveCount(3, "'teen' has its own copy of the RandomSelector now");
        var teen = selectors.Single(s => s.Kind == "RandomSelector" && s.Id != "4");
        teen.Choices[0].Clips.Should().Equal(["a_wave_x"], "the copy keeps the old clip");
        selectors.Single(s => s.Id == "4").Choices[0].Clips.Should().Equal("new_x");
        selectors[0].Choices.Single(c => c.Value == "teen").References.Should().BeEmpty();
        document.ClipNames.Should().Contain(["new_x", "a_wave_x"]);
        ShouldHaveNoError(document);
        AsmValidator.Validate(document).Should().NotContain(i => i.Rule == "ASM050", "the copy has its own unique_id values");
    }

    [Fact]
    public void AddChoice_InASelectorThatAnotherChoicePlaysThroughAReference_GivesTheOtherChoiceACopyFirst()
    {
        var document = AsmTestData.Parse(SharedSelectorMachine);

        int added = document.AddChoice("Wave", "4", "5", "#1").Choice;

        // 'teen' has its own copy of the selector now.
        var selectors = document.SelectorsOf("Wave");
        selectors.Should().HaveCount(3);
        selectors[0].Choices.Single(c => c.Value == "teen").References.Should().BeEmpty();
        var teen = selectors.Single(s => s.Kind == "RandomSelector" && s.Id != "4");
        teen.Choices.Select(c => c.Weight).Should().Equal(["1", "2"], "the other choice does not get the new choice");
        selectors.Single(s => s.Id == "4").Choices.Select(c => c.Weight).Should().Equal("1", "2", "5");
        added.Should().Be(3);
        ShouldHaveNoError(document);
        AsmValidator.Validate(document).Should().NotContain(i => i.Rule == "ASM050");

        // The added choice can be removed again: no Reference shares the selector now.
        document.RemoveChoice("Wave", "4", "#3");
        document.SelectorsOf("Wave").Single(s => s.Id == "4").Choices.Should().HaveCount(2);
    }

    [Fact]
    public void AddChoice_ThenSetChoiceClip_InASharedSelector_LeavesTheOtherChoiceAsItWas()
    {
        var document = AsmTestData.Parse(SharedSelectorMachine);

        int added = document.AddChoice("Wave", "4", "5", "#1").Choice;
        document.SetChoiceClip("Wave", "4", $"#{added}", "new_x").Controllers.Should().Be(1);

        var teen = document.SelectorsOf("Wave").Single(s => s.Kind == "RandomSelector" && s.Id != "4");
        teen.Choices.Select(c => c.Weight).Should().Equal("1", "2");
        teen.Choices[0].Clips.Should().Equal("a_wave_x");
    }

    [Fact]
    public void AddChoice_InASelectorWithAReferenceToItself_MakesNoCopy()
    {
        // A choice of the RandomSelector holds a Reference to its own selector: that is a cycle, not shared content.
        var document = AsmTestData.Parse(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"4\" />", StringComparison.Ordinal));

        document.AddChoice("Wave", "4", "5", "#1");
        document.SelectorsOf("Wave").Should().HaveCount(2);
        document.RemoveChoice("Wave", "4", "#3");
        document.SetChoiceClip("Wave", "4", "#1", "new_x").Controllers.Should().Be(1);
        document.SelectorsOf("Wave").Should().HaveCount(2, "no copy is made for a Reference inside the selector that it points at");
    }

    // 'teen' holds a RandomSelector whose choice plays the controller of 'child' through a Reference, and the
    // second random choice of 'adult' plays that selector through a Reference: two levels.
    private static readonly string TwoLevelMachine = Machine
        .Replace("<Reference target=\"1\" />", "<Reference target=\"7\" />", StringComparison.Ordinal)
        .Replace(
            "<Choice value=\"adult\">",
            "<Choice value=\"teen\"><RandomSelector unique_id=\"7\"><Choice weight=\"1\"><Reference target=\"1\" /></Choice></RandomSelector></Choice><Choice value=\"adult\">",
            StringComparison.Ordinal);

    [Fact]
    public void SetChoiceClip_OnContentBehindTwoReferences_CopiesBothLevels()
    {
        var document = AsmTestData.Parse(TwoLevelMachine);
        Edited(document).Should().Contain("<Reference target=\"7\" />", "the fixture has the second level");

        var edit = document.SetChoiceClip("Wave", "4", "#2", "new_x");

        edit.Should().Be(new AsmChoiceEdit(2, 1, 2));
        string text = Edited(document);
        text.Should().NotContain("<Reference target=\"7\" />");
        text.Should().Contain("<Reference target=\"1\" />", "the selector of 'teen' keeps its Reference");
        document.ClipNames.Should().Contain(["c_wave_x", "new_x", "a_wave_x"]);
        document.SelectorsOf("Wave").Single(s => s.Id == "7").Choices[0].References.Should().Equal("1");
        ShouldHaveNoError(document);
    }

    [Fact]
    public void SetChoiceClip_WithTheClipThatTheChoicePlays_ChangesNothing()
    {
        var document = AsmTestData.Parse(Machine);

        document.SetChoiceClip("Wave", "random", "#2", "c_wave_x").Should().Be(new AsmChoiceEdit(2, 0, 0));

        document.Xml.IsModified.Should().BeFalse("no copy is made when the clip stays the same");
    }

    [Fact]
    public void UnshareChoice_GivesTheChoiceItsOwnContent_AndKeepsWhatItPlays()
    {
        var document = AsmTestData.Parse(TwoLevelMachine);

        document.UnshareChoice("Wave", "4", "#2").Should().Be(2);

        var own = document.SelectorsOf("Wave").Single(s => s.Kind == "RandomSelector" && s.Id is not ("4" or "7"));
        own.Choices[0].Clips.Should().Equal("c_wave_x");
        own.Choices[0].References.Should().BeEmpty();
        document.UnshareChoice("Wave", "4", "#2").Should().Be(0, "the choice has no Reference now");
        ShouldHaveNoError(document);
        AsmValidator.Validate(document).Should().NotContain(i => i.Rule == "ASM050");
    }

    [Fact]
    public void AddChoice_WithAClip_InASharedSelector_ReportsTheCopies()
    {
        var document = AsmTestData.Parse(SharedSelectorMachine);

        var edit = document.AddChoice("Wave", "4", "5", "#1", "new_x");

        edit.Should().Be(new AsmChoiceEdit(3, 1, 1));
        FluentActions.Invoking(() => document.AddChoice("Wave", "4", "6", oldClip: "a_wave_x")).Should().Throw<AsmEditException>().WithMessage("*needs the new clip*");
        FluentActions.Invoking(() => document.AddChoice("Wave", "4", "6", clip: "bad name")).Should().Throw<AsmEditException>().WithMessage("*not a valid clip name*");
    }

    [Fact]
    public void RemoveChoice_Refusal_NamesTheChoiceWithTheReference()
    {
        var document = AsmTestData.Parse(SharedSelectorMachine);

        FluentActions.Invoking(() => document.RemoveChoice("Wave", "random", "#1"))
            .Should().Throw<AsmEditException>().WithMessage("*a Reference in choice 'teen' of selector '3' in state 'Wave' points at unique_id '4'*unshare-choice with state 'Wave', choice 'teen', selector '3'*");

        // The advice works: after it, the choice can be removed. The copy of the selector holds a Reference too,
        // so two references get a copy.
        document.UnshareChoice("Wave", "x:age", "teen").Should().Be(2);
        document.RemoveChoice("Wave", "4", "#1");
    }

    [Fact]
    public void RemoveChoice_Refusal_ForAReferenceThatIsNotInAChoice_GivesNoUnshareAdvice()
    {
        // The state 'Bow' plays the RandomSelector of 'Wave' through a Reference directly in its body.
        var document = AsmTestData.Parse(Machine.Replace(
            "<State name=\"Bow\" type=\"public\">\n    <description />".ReplaceLineEndings(),
            "<State name=\"Bow\" type=\"public\">\n    <description /><Reference target=\"4\" />".ReplaceLineEndings(),
            StringComparison.Ordinal));
        Edited(document).Should().Contain("<description /><Reference target=\"4\" />", "the fixture has the Reference");

        FluentActions.Invoking(() => document.RemoveChoice("Wave", "random", "#1")).Should().Throw<AsmEditException>()
            .WithMessage("*a Reference in state 'Bow' (not in a choice) points at unique_id '4'*no action gives that Reference a copy*")
            .Which.Message.Should().NotContain("unshare-choice");
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void RemoveChoice_InASelectorThatAnotherChoicePlaysThroughAReference_Throws()
    {
        var document = AsmTestData.Parse(SharedSelectorMachine);

        FluentActions.Invoking(() => document.RemoveChoice("Wave", "random", "#1"))
            .Should().Throw<AsmEditException>().WithMessage("*unique_id '4', an element that holds the choice*");
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void SetChoiceClip_LeavesAReferenceFromOutside_ToContentThatDoesNotPlayTheClip()
    {
        // 'child' plays two clips; the Reference of the other choice points at the one that does not change.
        var document = AsmTestData.Parse(Machine.Replace(
            "<Choice value=\"child\">",
            "<Choice value=\"child\"><Controller target=\"x\" controller=\"@ClipController(clip=c_nod_x)\" unique_id=\"9\" />",
            StringComparison.Ordinal));

        document.SetChoiceClip("Wave", "x:age", "child", "c_nod_big_x", "c_nod_x").Controllers.Should().Be(1);

        Edited(document).Should().Contain("<Reference target=\"1\" />");
    }

    [Fact]
    public void SetChoiceClip_WithAReferenceFromOutsideToASharedUniqueId_Throws()
    {
        var document = AsmTestData.Parse(Machine.Replace(
            "<Choice value=\"child\">",
            "<Choice value=\"child\"><Controller target=\"x\" controller=\"@ClipController(clip=c_nod_x)\" unique_id=\"1\" />",
            StringComparison.Ordinal));

        FluentActions.Invoking(() => document.SetChoiceClip("Wave", "x:age", "child", "new_x", "c_nod_x"))
            .Should().Throw<AsmEditException>().WithMessage("*unique_id '1', which 2 elements have*");
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void AddChoice_WithALabelOfAChoiceWithSeveralLabels_Throws()
    {
        var document = AsmTestData.Parse(Machine.Replace("<Choice value=\"child\">", "<Choice value=\"child,teen\">", StringComparison.Ordinal));

        FluentActions.Invoking(() => document.AddChoice("Wave", "x:age", "teen")).Should().Throw<AsmEditException>().WithMessage("*has a choice 'child,teen' already*");
        FluentActions.Invoking(() => document.AddChoice("Wave", "x:age", "teen,child")).Should().Throw<AsmEditException>().WithMessage("*has a choice 'child,teen' already*");
        FluentActions.Invoking(() => document.AddChoice("Wave", "x:age", "teen,")).Should().Throw<AsmEditException>().WithMessage("*empty label*");
        FluentActions.Invoking(() => document.SetChoiceClip("Wave", "x:age", "teen", "new_x")).Should().Throw<AsmEditException>().WithMessage("*it has: 'child,teen', 'adult'*");
        document.Xml.IsModified.Should().BeFalse();

        document.SetChoiceClip("Wave", "x:age", "child,teen", "new_x").Controllers.Should().Be(1);
    }

    [Fact]
    public void AddSelector_WithAValueOfSeveralLabels_MakesOneChoiceForIt()
    {
        var document = AsmTestData.Parse(Machine);

        document.AddSelector("Bow", "x:age", ["child,teen", "adult"]).Should().Be(2);

        document.SelectorsOf("Bow")[0].Choices.Select(c => c.Value).Should().Equal("child,teen", "adult");
        FluentActions.Invoking(() => AsmTestData.Parse(Machine).AddSelector("Bow", "x:age", ["child,teen", "teen"]))
            .Should().Throw<AsmEditException>().WithMessage("*given twice*");
        FluentActions.Invoking(() => AsmTestData.Parse(Machine).AddSelector("Bow", "x:age", ["child,baby"]))
            .Should().Throw<AsmEditException>().WithMessage("*'baby' is not a label*");
    }

    [Fact]
    public void SetChoiceClip_OnAReference_GivesTheChoiceItsOwnCopy_AtItsDepth()
    {
        var document = AsmTestData.Parse(Machine);

        int changed = document.SetChoiceClip("Wave", "random", "#2", "a_wave_alt_x").Controllers;

        changed.Should().Be(1);
        string text = Edited(document);
        text.Should().Contain("""
                      <Choice weight="2" avoidRepeat="False">
                        <Controller target="x" controller="@ClipController(clip=a_wave_alt_x, loop_count=#1)" unique_id="6">
                          <TransitionClassList>
                            <Transition transition_class_name="Default" />
                          </TransitionClassList>
                        </Controller>
                      </Choice>
            """.ReplaceLineEndings(document.Xml.NewLine));
        text.Should().Contain("clip=c_wave_x", "the choice that was referenced keeps its clip");
        text.Should().NotContain("Reference");
        ShouldHaveNoError(document);
    }

    [Fact]
    public void SetChoiceClip_WithSeveralClips_NeedsTheOldClip()
    {
        var document = AsmTestData.Parse(Machine.Replace(
            "<Controller target=\"x\" controller=\"@ClipController(clip=a_wave_x, loop_count=#1)\" unique_id=\"2\" />",
            "<Controller target=\"x\" controller=\"@ClipController(clip=a_wave_x, loop_count=#1)\" unique_id=\"2\" /><Controller target=\"x\" controller=\"@ClipController(clip=a_nod_x)\" unique_id=\"9\" />",
            StringComparison.Ordinal));

        FluentActions.Invoking(() => document.SetChoiceClip("Wave", "random", "#1", "new_x")).Should().Throw<AsmEditException>().WithMessage("*plays 2 clips (a_wave_x, a_nod_x)*");
        FluentActions.Invoking(() => document.SetChoiceClip("Wave", "random", "#1", "new_x", "other_x")).Should().Throw<AsmEditException>().WithMessage("*does not play clip 'other_x'*");
        FluentActions.Invoking(() => document.SetChoiceClip("Wave", "random", "#1", "bad name")).Should().Throw<AsmEditException>().WithMessage("*not a valid clip name*");
        document.Xml.IsModified.Should().BeFalse();

        document.SetChoiceClip("Wave", "random", "#1", "new_x", "A_NOD_X").Controllers.Should().Be(1);
        document.SelectorsOf("Wave")[1].Choices[0].Clips.Should().Equal("a_wave_x", "new_x");
    }

    [Fact]
    public void ClipsOfChoice_GivesWhatTheChoicePlays_AlsoBelowItAndThroughAReference()
    {
        var document = AsmTestData.Parse(Machine);

        // 'adult' plays a clip in the selector below it and one through the Reference of that selector.
        document.ClipsOfChoice("Wave", "x:age", "adult").Should().Equal("a_wave_x", "c_wave_x");
        document.ClipsOfChoice("Wave", "x:age", "child").Should().Equal("c_wave_x");
        // A choice that plays only through a Reference: its AsmChoice.Clips is empty, this list is not.
        document.SelectorsOf("Wave")[1].Choices[1].Clips.Should().BeEmpty();
        document.ClipsOfChoice("Wave", "random", "#2").Should().Equal("c_wave_x");
        FluentActions.Invoking(() => document.ClipsOfChoice("Wave", "x:age", "teen")).Should().Throw<AsmEditException>();
        document.Xml.IsModified.Should().BeFalse();

        // It is the list that SetChoiceClip names when the clip to replace is needed.
        FluentActions.Invoking(() => document.SetChoiceClip("Wave", "x:age", "adult", "new_x")).Should().Throw<AsmEditException>()
            .WithMessage("*plays 2 clips (a_wave_x, c_wave_x)*");
    }

    [Fact]
    public void SetChoiceClip_ReferenceWithoutATarget_ThrowsAndChangesNothing()
    {
        var document = AsmTestData.Parse(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"77\" />", StringComparison.Ordinal));

        FluentActions.Invoking(() => document.SetChoiceClip("Wave", "random", "#2", "new_x")).Should().Throw<AsmEditException>().WithMessage("*'77' is not a unique_id*");
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void AddSelector_PutsTheContentOfTheStateIntoOneChoiceForEachLabel()
    {
        var document = AsmTestData.Parse(Machine);

        int choices = document.AddSelector("Bow", "x:mood");

        choices.Should().Be(2);
        Edited(document).Should().Contain("""
              <State name="Bow" type="public">
                <description />
                <ParameterSelector parameter="x:mood" unique_id="6">
                  <Choice value="happy">
                    <Controller target="x" controller="@ClipController(clip=a_bow_x, loop_count=#1)" unique_id="5">
                      <TransitionClassList>
                        <Transition transition_class_name="Default" />
                      </TransitionClassList>
                    </Controller>
                  </Choice>
                  <Choice value="sad">
                    <Controller target="x" controller="@ClipController(clip=a_bow_x, loop_count=#1)" unique_id="7">
                      <TransitionClassList>
                        <Transition transition_class_name="Default" />
                      </TransitionClassList>
                    </Controller>
                  </Choice>
                </ParameterSelector>
              </State>
            """.ReplaceLineEndings(document.Xml.NewLine));
        ShouldHaveNoError(document);
        AsmValidator.Validate(document).Should().NotContain(i => i.Rule == "ASM050", "each copy has its own unique_id");

        document.SetChoiceClip("Bow", "x:mood", "sad", "a_bow_sad_x").Controllers.Should().Be(1);
        document.SelectorsOf("Bow")[0].Choices.Select(c => c.Clips.Single()).Should().Equal("a_bow_x", "a_bow_sad_x");
    }

    [Fact]
    public void AddSelector_WithValues_UsesThem_AndRejectsWhatIsNotALabel()
    {
        var document = AsmTestData.Parse(Machine);

        FluentActions.Invoking(() => document.AddSelector("Bow", "x:age", ["child", "old"])).Should().Throw<AsmEditException>().WithMessage("*'old' is not a label of parameter 'x:age'*");
        FluentActions.Invoking(() => document.AddSelector("Bow", "x:size")).Should().Throw<AsmEditException>().WithMessage("*'x:size' is not declared*");
        FluentActions.Invoking(() => document.AddSelector("Bow", "x:age", ["child", "child"])).Should().Throw<AsmEditException>().WithMessage("*given twice*");
        document.Xml.IsModified.Should().BeFalse();

        document.AddSelector("Bow", "x:age", ["child", "adult"]).Should().Be(2);
        document.SelectorsOf("Bow")[0].Choices.Select(c => c.Value).Should().Equal("child", "adult");
    }

    [Fact]
    public void Edits_OfABinaryStateMachine_GiveXml()
    {
        var document = AsmDocument.Parse(PackedXmlFixture.Encode(Machine));

        document.AddChoice("Wave", "x:age", "teen");
        document.SetChoiceClip("Wave", "x:age", "teen", "t_wave_x", "a_wave_x");

        var again = AsmDocument.Parse(document.ToBytes());
        again.SourceForm.Should().Be(AsmForm.Xml);
        again.SelectorsOf("Wave")[0].Choices.Select(c => c.Value).Should().Equal("child", "adult", "teen");
        again.ClipNames.Should().Contain("t_wave_x");
    }

    [Fact]
    public void ReferenceTargets_GivesTheElementThatAReferencePointsAt()
    {
        var document = AsmTestData.Parse(Machine);
        var reference = document.GameElements().Single(e => e.Name == "Reference");
        document.ReferenceTargets(reference).Should().ContainSingle().Which.Attribute("unique_id")!.Value.Should().Be("1");
    }

    [Fact]
    public void ReferenceTargets_IsEmptyForNoTarget_AndGivesAllForADuplicateId()
    {
        var none = AsmTestData.Parse(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"99\" />", StringComparison.Ordinal));
        none.ReferenceTargets(none.GameElements().Single(e => e.Name == "Reference")).Should().BeEmpty();

        var two = AsmTestData.Parse(Machine.Replace("unique_id=\"2\"", "unique_id=\"1\"", StringComparison.Ordinal));
        two.ReferenceTargets(two.GameElements().Single(e => e.Name == "Reference")).Should().HaveCount(2);
    }

    [Fact]
    public void ReferencesTo_GivesTheReferencesFromOutside_AndNotACycle()
    {
        var document = AsmTestData.Parse(Machine);
        var controller = document.GameElements().Single(e => (string?)e.Attribute("unique_id") == "1");
        document.ReferencesTo(controller).Should().ContainSingle();
        document.ReferencesTo(document.GameElements().Single(e => (string?)e.Attribute("unique_id") == "2")).Should().BeEmpty();

        // A Reference inside the selector that it points at is a cycle.
        var cycle = AsmTestData.Parse(Machine.Replace("<Reference target=\"1\" />", "<Reference target=\"4\" />", StringComparison.Ordinal));
        cycle.ReferencesTo(cycle.GameElements().Single(e => (string?)e.Attribute("unique_id") == "4")).Should().BeEmpty();
    }

    [Fact]
    public void ControllersOf_ListsTheControllersOfAState_WithTheirNumbers()
    {
        var document = AsmTestData.Parse(Machine);
        document.ControllersOf("Bow").Should().ContainSingle().Which.Should().BeEquivalentTo(new { Index = 1, Id = "5", InSelector = false });
        document.ControllersOf("Wave").Select(c => (c.Index, c.Id, c.InSelector)).Should().Equal((1, "1", true), (2, "2", true));
        document.ControllersOf("Bow")[0].Controller.Clip.Should().Be("a_bow_x");
        FluentActions.Invoking(() => document.ControllersOf("Gone")).Should().Throw<AsmEditException>().WithMessage("*state 'Gone' does not exist*");
    }

    [Fact]
    public void SetControllerClip_ChangesOnlyThatController_AndGivesAReferrerACopy()
    {
        var document = AsmTestData.Parse(Machine);
        document.SetControllerClip("Wave", "1", "c_wave_big_x").Should().Be(new AsmControllerEdit(1, 1, 1));
        document.ClipNames.Should().Contain(["c_wave_big_x", "c_wave_x"], "the choice that pointed at the controller keeps the old clip");
        Edited(document).Should().NotContain("<Reference");
        ShouldHaveNoError(document);

        AsmTestData.Parse(Machine).SetControllerClip("Bow", "#1", "a_bow_big_x").Should().Be(new AsmControllerEdit(1, 1, 0));
    }

    [Fact]
    public void SetControllerClip_InASelectorThatAReferenceElsewherePlays_GivesThatReferenceACopyWithTheOldClip()
    {
        // Bow plays the random selector of Wave through a Reference; the edit of a controller in it must not reach Bow.
        const string BowController = "<Controller target=\"x\" controller=\"@ClipController(clip=a_bow_x";
        var document = AsmTestData.Parse(Machine.Replace(BowController, "<Reference target=\"4\" />" + BowController, StringComparison.Ordinal));

        document.SetControllerClip("Wave", "#2", "new_x").Should().Be(new AsmControllerEdit(2, 1, 1));

        document.ControllersOf("Wave").Select(c => c.Controller.Clip).Should().Equal("c_wave_x", "new_x");
        document.ControllersOf("Bow").Select(c => c.Controller.Clip).Should().Equal("a_wave_x", "a_bow_x");
        ShouldHaveNoError(document);
    }

    [Fact]
    public void SetControllerClip_Refusals_ChangeNothing()
    {
        var document = AsmTestData.Parse(Machine);
        FluentActions.Invoking(() => document.SetControllerClip("Gone", "1", "x")).Should().Throw<AsmEditException>().WithMessage("*state 'Gone' does not exist*");
        FluentActions.Invoking(() => document.SetControllerClip("Bow", "9", "x")).Should().Throw<AsmEditException>().WithMessage("*no controller '9'*#1*");
        FluentActions.Invoking(() => document.SetControllerClip("Bow", "#2", "x")).Should().Throw<AsmEditException>().WithMessage("*no controller '#2'*#1*");
        FluentActions.Invoking(() => document.SetControllerClip("Bow", "5", "bad name")).Should().Throw<AsmEditException>().WithMessage("*not a valid clip name*");
        document.Xml.IsModified.Should().BeFalse();
        document.SetControllerClip("Bow", "5", "a_bow_x").Should().Be(new AsmControllerEdit(1, 0, 0));
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void SetControllerClip_RefusesAControllerWhoseClipIsAParameter()
    {
        var document = AsmTestData.Parse(Machine.Replace("clip=a_bow_x", "clip={x:clip}", StringComparison.Ordinal));
        FluentActions.Invoking(() => document.SetControllerClip("Bow", "5", "a_bow_big_x")).Should().Throw<AsmEditException>().WithMessage("*plays no clip name*");
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void SetControllerClip_RefusesAUniqueIdThatSeveralControllersHave()
    {
        var document = AsmTestData.Parse(Machine.Replace("unique_id=\"2\"", "unique_id=\"1\"", StringComparison.Ordinal));
        FluentActions.Invoking(() => document.SetControllerClip("Wave", "1", "new_x")).Should().Throw<AsmEditException>().WithMessage("*2 controllers*#1*#2*");
        document.Xml.IsModified.Should().BeFalse();
    }

    [Fact]
    public void ReferenceTargets_RefusesAnElementThatIsNotAReference()
    {
        var document = AsmTestData.Parse(Machine);
        FluentActions.Invoking(() => document.ReferenceTargets(document.Root)).Should().Throw<ArgumentException>();
    }
}
