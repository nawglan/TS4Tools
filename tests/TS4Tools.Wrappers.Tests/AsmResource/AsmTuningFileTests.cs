using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for AsmTuningFile. Legacy has no counterpart: it shows tuning and a state machine as text
/// (TextResources.txt line 4) and does not follow the references from one to the other. The tuning is the
/// hand-written fixture of the command line tests that rename with tuning (AsmCommandTests).
/// </summary>
public class AsmTuningFileTests
{
    private const ulong AsmInstance = 0x0123456789ABCDEF;

    private const string Tuning = """
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="actor_name">x</T>
          <T n="asm_key">02D5DF13:00000000:0123456789ABCDEF</T>
          <L n="begin_states"><T>Wave<!--the only state--></T></L>
        </I>
        """;

    private static AsmTuningFile Read() => AsmTuningFile.TryRead("tuning.xml", null, Encoding.UTF8.GetBytes(Tuning))!;

    [Fact]
    public void TryRead_FindsTheReferences_AndRefusesWhatIsNotTuning()
    {
        var file = Read();
        file.Source.Should().Be("tuning.xml");
        file.Key.Should().BeNull();
        file.IsModified.Should().BeFalse();
        file.References.Should().ContainSingle();
        file.ReferencesTo(AsmInstance).Should().ContainSingle();
        file.ReferencesTo(0x1).Should().BeEmpty();
        AsmTuningFile.TryRead("x", null, new byte[] { 1, 2, 3 }).Should().BeNull();
        AsmTuningFile.TryRead("big", null, new byte[AsmTuningFile.MaxSize + 1]).Should().BeNull();
    }

    [Fact]
    public void TryRead_RefusesTuningThatNamesNoStateMachine_AndDamagedXml()
    {
        AsmTuningFile.TryRead("none", null, Encoding.UTF8.GetBytes(Tuning.Replace("asm_key", "other_key", StringComparison.Ordinal)))
            .Should().BeNull();
        AsmTuningFile.TryRead("damaged", null, Encoding.UTF8.GetBytes(Tuning.Replace("</I>", "", StringComparison.Ordinal)))
            .Should().BeNull();
    }

    [Fact]
    public void ReferencesTo_SkipsAKeyOfAnotherResourceType()
    {
        var file = AsmTuningFile.TryRead("tuning.xml", null,
            Encoding.UTF8.GetBytes(Tuning.Replace("02D5DF13:", "EE17C6AD:", StringComparison.Ordinal)))!;
        file.References.Should().ContainSingle();
        file.ReferencesTo(AsmInstance).Should().BeEmpty();
    }

    [Fact]
    public void RenameState_ChangesTheValues_AndKeepsTheRestOfTheBytes()
    {
        var file = Read();
        file.RenameState(AsmInstance, "Wave", "Greet").Should().Be(1);
        file.IsModified.Should().BeTrue();
        Encoding.UTF8.GetString(file.ToBytes()).Should().Be(Tuning.Replace(">Wave<", ">Greet<", StringComparison.Ordinal));
        file.RenameState(AsmInstance, "Nope", "X").Should().Be(0);
    }

    [Fact]
    public void RenameState_OfAnotherStateMachine_ChangesNothing()
    {
        var file = Read();
        file.RenameState(0x1, "Wave", "Greet").Should().Be(0);
        file.IsModified.Should().BeFalse();
        file.ToBytes().Should().Equal(Encoding.UTF8.GetBytes(Tuning));
    }

    [Fact]
    public void RenameActor_ChangesTheValues_AndKeepsTheRestOfTheBytes()
    {
        var file = Read();
        file.RenameActor(AsmInstance, "x", "y").Should().Be(1);
        file.IsModified.Should().BeTrue();
        Encoding.UTF8.GetString(file.ToBytes()).Should().Be(Tuning.Replace(">x<", ">y<", StringComparison.Ordinal));
        file.RenameActor(AsmInstance, "nope", "z").Should().Be(0);
    }

    [Fact]
    public void Validate_ReportsAStateOrAnActorThatTheStateMachineDoesNotHave()
    {
        var file = Read();
        var document = AsmTestData.Parse(AsmTestData.Valid);
        file.Validate(document, AsmInstance).Should().BeEmpty();
        document.RenameState("Wave", "Greet");
        file.Validate(document, AsmInstance).Should().ContainSingle().Which.Should().BeEquivalentTo(new { Rule = "ASM071", Severity = AsmSeverity.Error });
        file.Validate(document, AsmInstance).Single().Message.Should().StartWith("tuning.xml: ");
    }

    [Fact]
    public void Errors_OfTheValidator_HoldTheErrorsOfTheDocumentAndOfTheTuning_AsRuleAndMessage()
    {
        var file = Read();
        var document = AsmTestData.Parse(AsmTestData.Valid);
        AsmValidator.Errors(document, [file], AsmInstance).Should().BeEmpty();

        document.RenameState("Wave", "Greet");

        // The one rule of "an edit adds an error", for the command line and the editor: rule and message, no line.
        var errors = AsmValidator.Errors(document, [file], AsmInstance);
        errors.Should().ContainSingle().Which.Should().StartWith("ASM071: tuning.xml: ");
        AsmValidator.Validate(document, [file], AsmInstance).Should().Contain(i => i.Rule == "ASM071");
        // Tuning names a state machine by its instance. The instance is a parameter of its own, so a caller cannot
        // leave it out by accident: null (a state machine with no key) says that no tuning is checked.
        AsmValidator.Errors(document, [file], instance: null).Should().BeEmpty();
        AsmValidator.Errors(document, [], AsmInstance).Should().BeEmpty();
    }

    [Fact]
    public void Validate_ReportsAnActorThatTheStateMachineDoesNotHave()
    {
        var file = Read();
        var document = AsmTestData.Parse(AsmTestData.Valid);
        document.RenameActor("x", "sim");
        var issue = file.Validate(document, AsmInstance).Should().ContainSingle().Which;
        issue.Should().BeEquivalentTo(new { Rule = "ASM072", Severity = AsmSeverity.Error });
        issue.Message.Should().StartWith("tuning.xml: ");
        file.Validate(document, 0x1).Should().BeEmpty();
    }

    [Fact]
    public void Names_ShowTheNewNameAfterARename()
    {
        var file = Read();
        file.Names.Should().ContainSingle().Which.States.Single().Name.Should().Be("Wave");
        file.RenameState(AsmInstance, "Wave", "Greet").Should().Be(1);
        file.Names.Single().States.Single().Name.Should().Be("Greet");
        file.Names.Single().Actors.Single().Name.Should().Be("x");
        file.RenameActor(AsmInstance, "x", "y").Should().Be(1);
        file.Names.Single().Actors.Single().Should().BeEquivalentTo(new { Field = "actor_name", Name = "y" });
    }

    [Fact]
    public void CanBeTuning_IsFalseForAStateMachineAndAClip_AndForTooLargeData()
    {
        var other = new ResourceKey(0x03B33DDF, 0, 1);
        AsmTuningFile.CanBeTuning(other, 10).Should().BeTrue();
        AsmTuningFile.CanBeTuning(new ResourceKey(AsmDocument.TypeId, 0, 1), 10).Should().BeFalse();
        AsmTuningFile.CanBeTuning(new ResourceKey(AsmDocument.ClipTypeId, 0, 1), 10).Should().BeFalse();
        AsmTuningFile.CanBeTuning(other, AsmTuningFile.MaxSize).Should().BeTrue();
        AsmTuningFile.CanBeTuning(other, AsmTuningFile.MaxSize + 1L).Should().BeFalse();
    }

    private static IReadOnlyList<AsmTuningNames> NamesOf(ReadOnlyMemory<byte> data) =>
        AsmTuningFile.TryRead("x", null, data)?.Names ?? [];

    [Fact]
    public void Names_GiveTheNamesOfTuning_AndNothingForOtherData()
    {
        var names = NamesOf(Encoding.UTF8.GetBytes(Tuning));
        names.Should().ContainSingle().Which.States.Single().Name.Should().Be("Wave");
        NamesOf(new byte[] { 1, 2, 3 }).Should().BeEmpty();
        NamesOf(Encoding.UTF8.GetBytes(Tuning.Replace("asm_key", "other_key", StringComparison.Ordinal))).Should().BeEmpty();
        NamesOf(Encoding.UTF8.GetBytes(Tuning.Replace("</I>", "", StringComparison.Ordinal))).Should().BeEmpty();
        NamesOf(ReadOnlyMemory<byte>.Empty).Should().BeEmpty();
    }

    [Fact]
    public void Names_TwoReads_GiveTheSameListObject()
    {
        var file = Read();

        file.Names.Should().BeSameAs(file.Names);
    }

    [Fact]
    public void Names_AfterARenameThatChangesAValue_AreANewListWithTheNewName()
    {
        var file = Read();
        var before = file.Names;
        before.Single().States.Single().Name.Should().Be("Wave");

        file.RenameState(AsmInstance, "Wave", "Greet").Should().Be(1);

        var after = file.Names;
        after.Should().NotBeSameAs(before);
        after.Single().States.Single().Name.Should().Be("Greet");
        after.Should().BeSameAs(file.Names);

        file.RenameActor(AsmInstance, "x", "y").Should().Be(1);
        file.Names.Should().NotBeSameAs(after);
        file.Names.Single().Actors.Single().Name.Should().Be("y");
    }

    [Fact]
    public void Names_AfterARenameThatChangesNothing_AreTheSameList()
    {
        var file = Read();
        var before = file.Names;

        file.RenameState(AsmInstance, "Nope", "X").Should().Be(0);
        file.RenameState(0x1, "Wave", "Greet").Should().Be(0);
        file.RenameActor(AsmInstance, "Nope", "X").Should().Be(0);

        file.Names.Should().BeSameAs(before);
    }
}
