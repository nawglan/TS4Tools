// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it tests the edit session of the state machine editor, which legacy does not have.

using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>Tests for <see cref="AsmEditSession"/>: one place for each edit, and undo and redo as stored bytes.</summary>
public sealed class AsmEditSessionTests
{
    private static readonly ulong Instance = AsmDocument.InstanceOf("Test_Wave");

    private static readonly string Tuning = $"""
        <?xml version="1.0" encoding="utf-8"?>
        <I c="AnimationElement" i="animation" m="animation.animation_element" n="Test:Wave" s="17">
          <T n="asm_key">02D5DF13:00000000:{Instance:X16}</T>
          <L n="begin_states"><T>Wave</T></L>
        </I>
        """;

    private static readonly ResourceKey TuningKey = new(0x62E94D38, 0, 0x1234);

    private static AsmTuningFile ReadTuning() =>
        AsmTuningFile.TryRead("pkg:tuning", TuningKey, Encoding.UTF8.GetBytes(Tuning))!;

    private static AsmEditSession New(bool withTuning = false, string? machine = null) =>
        new(Encoding.UTF8.GetBytes(machine ?? AsmViewerViewModelTests.Machine), Instance, withTuning ? [ReadTuning()] : null);

    [Fact]
    public void Apply_ChangesTheDocument_AndUndoAndRedoGiveTheExactBytes()
    {
        var session = New();
        byte[] start = session.DocumentBytes();
        session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); return "added"; }).Should().Be(new AsmEditOutcome(true, "added"));
        byte[] edited = session.DocumentBytes();
        session.IsModified.Should().BeTrue();
        session.Undo();
        session.DocumentBytes().Should().Equal(start);
        session.IsModified.Should().BeFalse();
        session.Redo();
        session.DocumentBytes().Should().Equal(edited);
    }

    [Fact]
    public void Apply_OfAnEditThatTheLibraryRefusesInTheMiddle_LeavesTheBytesAsTheyWere()
    {
        var session = New();
        byte[] start = session.DocumentBytes();
        var outcome = session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); throw new AsmEditException("no"); });
        outcome.Should().Be(new AsmEditOutcome(false, "no"));
        session.DocumentBytes().Should().Equal(start);
        session.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void Apply_OfAnEditWhoseResultCannotBeWritten_LeavesTheBytesAsTheyWere()
    {
        var session = New();
        byte[] start = session.DocumentBytes();

        // A lone surrogate is not UTF-8: the edit itself ends, the store of its bytes after it throws.
        var apply = () => session.Apply((d, _) => { d.Root.SetAttributeValue("name", "\uD800"); return "set"; });

        apply.Should().Throw<EncoderFallbackException>();
        session.DocumentBytes().Should().Equal(start);
        session.IsModified.Should().BeFalse();
        session.CanUndo.Should().BeFalse();
    }

    [Fact]
    public void ARenameWithTuning_IsOneStep_AndUndoTakesBothBack()
    {
        var session = New(withTuning: true);
        session.Apply((d, tuning) =>
        {
            d.RenameState("Wave", "Greet");
            int values = tuning.Sum(t => t.RenameState(Instance, "Wave", "Greet"));
            return $"renamed, {values} tuning value(s)";
        }).Ok.Should().BeTrue();
        session.ChangedTuning().Should().ContainSingle();
        session.Validate(null).Should().NotContain(i => i.Rule == "ASM071");
        session.Undo();
        session.ChangedTuning().Should().BeEmpty();
        session.Document.States.Select(s => s.Name).Should().Contain("Wave");
        session.Redo();
        session.ChangedTuning().Should().ContainSingle();
    }

    [Fact]
    public void ARemoveOfAStateThatTuningNames_AddsASM071_AsANewError()
    {
        var session = New(withTuning: true);
        session.NewErrors(null).Should().BeEmpty();
        session.Apply((d, _) => { d.RemoveState("Wave"); return "removed"; }).Ok.Should().BeTrue();
        session.Validate(null).Should().Contain(i => i.Rule == "ASM071" && i.Message.StartsWith("pkg:tuning: ", StringComparison.Ordinal));
        session.NewErrors(null).Should().Contain(e => e.StartsWith("ASM071", StringComparison.Ordinal));
    }

    [Fact]
    public void NewErrors_LeavesOutTheErrorsThatTheDocumentHadWhenItWasOpened()
    {
        var tuning = AsmTuningFile.TryRead("pkg:tuning", TuningKey,
            Encoding.UTF8.GetBytes(Tuning.Replace("<T>Wave</T>", "<T>Bow</T>", StringComparison.Ordinal)))!;
        var session = new AsmEditSession(
            Encoding.UTF8.GetBytes(AsmViewerViewModelTests.Machine.Replace("<Actor name=\"x\" type=\"Sim\" />", "<Actor name=\"x\" type=\"Sim\" /><Actor name=\"x\" type=\"Sim\" />", StringComparison.Ordinal)),
            Instance, [tuning]);
        session.Validate(null).Should().Contain(i => i.Severity == AsmSeverity.Error);
        session.NewErrors(null).Should().BeEmpty();
        session.Apply((d, _) => { d.RemoveState("Bow"); return "removed"; }).Ok.Should().BeTrue();
        var errors = session.NewErrors(null);
        errors.Should().ContainSingle().Which.Should().StartWith("ASM071");
    }

    [Fact]
    public void AnEditWithoutAChange_AddsNoStep()
    {
        var session = New();
        session.Apply((_, _) => "nothing").Should().Be(new AsmEditOutcome(true, "nothing"));
        session.CanUndo.Should().BeFalse();
        session.IsModified.Should().BeFalse();
    }

    [Fact]
    public void ANewEdit_ClearsRedo()
    {
        var session = New();
        session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); return "a"; });
        session.Undo();
        session.CanRedo.Should().BeTrue();
        session.Apply((d, _) => { d.AddState("Extra", "x", "a_extra_x"); return "b"; });
        session.CanRedo.Should().BeFalse();
    }

    [Fact]
    public void TheHistory_KeepsTheLast100Steps()
    {
        var session = New();
        byte[]? afterFirst = null;
        for (int i = 0; i < 101; i++)
        {
            int n = i;
            session.Apply((d, _) => { d.AddState($"S{n}", "x", $"a_s{n}_x"); return "a"; }).Ok.Should().BeTrue();
            afterFirst ??= session.DocumentBytes();
        }
        for (int i = 0; i < 100; i++)
            session.Undo();
        session.CanUndo.Should().BeFalse();
        session.DocumentBytes().Should().Equal(afterFirst);
    }

    [Fact]
    public void MarkSaved_MakesTheCurrentBytesTheSavedOnes_AlsoForTuning()
    {
        var session = New(withTuning: true);
        session.Apply((d, tuning) =>
        {
            d.RenameState("Wave", "Greet");
            _ = tuning.Sum(t => t.RenameState(Instance, "Wave", "Greet"));
            return "r";
        });
        session.IsModified.Should().BeTrue();
        session.MarkSaved(intoPackage: true);
        session.IsModified.Should().BeFalse();
        session.ChangedTuning().Should().BeEmpty();
        session.Undo();
        session.IsModified.Should().BeTrue();
        session.ChangedTuning().Should().ContainSingle();
    }

    [Fact]
    public void MarkSaved_WithTheBytesOfTheSave_LeavesALaterEditUnsaved()
    {
        var session = New(withTuning: true);
        session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); return "added"; });
        var written = session.CaptureForSave();

        // An edit after the save took its bytes: the save did not write it.
        session.Apply((d, tuning) =>
        {
            d.RenameState("Wave", "Greet");
            _ = tuning.Sum(t => t.RenameState(Instance, "Wave", "Greet"));
            return "r";
        });
        session.MarkSaved(written, intoPackage: true);

        session.IsModified.Should().BeTrue();
        session.DiffersFromPackage.Should().BeTrue();
        session.ChangedTuning().Should().ContainSingle();
        session.Undo();
        session.IsModified.Should().BeFalse("the bytes are those that the save wrote");
        session.DiffersFromPackage.Should().BeFalse();
    }

    [Fact]
    public void MarkSaved_AfterTheTuningWasReadDuringTheSave_TakesTheTuningAsRead()
    {
        var session = New();
        session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); return "added"; });
        var written = session.CaptureForSave();
        session.SetTuning([ReadTuning()]);

        session.MarkSaved(written, intoPackage: true);

        session.IsModified.Should().BeFalse();
        session.ChangedTuning().Should().BeEmpty();
    }

    [Fact]
    public void ASaveAsOverride_MovesOnlyTheUnsavedBaseline_AndASaveIntoThePackageMovesBoth()
    {
        var session = New(withTuning: true);
        session.DiffersFromPackage.Should().BeFalse();
        session.Apply((d, tuning) =>
        {
            d.RenameState("Wave", "Greet");
            _ = tuning.Sum(t => t.RenameState(Instance, "Wave", "Greet"));
            return "r";
        });

        // An override: nothing is unsaved, but the open package still has the old bytes.
        session.MarkSaved(intoPackage: false);
        session.IsModified.Should().BeFalse();
        session.DiffersFromPackage.Should().BeTrue();
        session.ChangedTuning().Should().ContainSingle();
        session.TuningForOverride().Should().ContainSingle();

        // Into the package: the package has the bytes now; the override still needs the tuning that differs from the open.
        session.MarkSaved(intoPackage: true);
        session.IsModified.Should().BeFalse();
        session.DiffersFromPackage.Should().BeFalse();
        session.ChangedTuning().Should().BeEmpty();
        session.TuningForOverride().Should().ContainSingle().Which.Key.Should().Be(TuningKey);
        Encoding.UTF8.GetString(session.TuningForOverride()[0].Data).Should().Contain("<T>Greet</T>");

        // After an undo the bytes are those at open, but the package holds the rename: an override must carry the
        // tuning with the old name, so that it agrees with its own document.
        session.Undo();
        session.IsModified.Should().BeTrue();
        session.DiffersFromPackage.Should().BeTrue();
        session.ChangedTuning().Should().ContainSingle();
        session.TuningForOverride().Should().ContainSingle();
        Encoding.UTF8.GetString(session.TuningForOverride()[0].Data).Should().Contain("<T>Wave</T>");

        // Back to the open bytes in a package that holds them too: nothing to carry.
        session.MarkSaved(intoPackage: true);
        session.TuningForOverride().Should().BeEmpty();
    }

    [Fact]
    public void SetTuning_AfterTheRead_AddsTheTuningCheck_AndIsRefusedASecondTime()
    {
        var session = New();
        session.TuningRead.Should().BeFalse();
        session.Apply((d, _) => { d.RemoveState("Wave"); return "removed"; });
        session.SetTuning([ReadTuning()]);
        session.TuningRead.Should().BeTrue();
        session.Tuning.Should().ContainSingle();
        session.Validate(null).Should().Contain(i => i.Rule == "ASM071");
        session.Undo();
        session.Tuning.Should().ContainSingle();
        session.Validate(null).Should().NotContain(i => i.Rule == "ASM071");
        session.Invoking(s => s.SetTuning([])).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Changed_IsRaisedAfterEachChange()
    {
        var session = New();
        int count = 0;
        session.Changed += (_, _) => count++;
        session.Apply((d, _) => { d.AddConnection("Bow", "Wave"); return "a"; });
        session.Undo();
        session.Redo();
        session.SetTuning([]);
        session.MarkSaved(intoPackage: true);
        session.MarkSaved(intoPackage: false);
        count.Should().Be(6);
    }

    [Fact]
    public void AnErrorThatIsNotAnEditError_RestoresTheBytes_AndGoesOn()
    {
        var session = New();
        byte[] start = session.DocumentBytes();
        session.Invoking(s => s.Apply((d, _) => { d.AddConnection("Bow", "Wave"); throw new InvalidOperationException("boom"); }))
            .Should().Throw<InvalidOperationException>().WithMessage("boom");
        session.DocumentBytes().Should().Equal(start);
        session.CanUndo.Should().BeFalse();
    }
}
