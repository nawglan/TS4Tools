using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Issue #258: the property grid and the text editor edit the same wrapper. The editor follows a change of the wrapper
/// that it did not make itself. A field (the text, the BOM) that the editor holds no edit of shows the new value of the
/// wrapper. A text that the user edited stays as typed, and the editor warns that Apply or Commit writes it over the
/// change. Before the fix, the editor kept its old copy, and an Apply or a Commit wrote it over the change of the grid
/// with no message.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: its text control is read-only (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs
/// lines 474-534, TextControl), so only the grid edits a text. The test oracle is the wrapper: a value that the grid
/// wrote stays in it unless the user edited the same field in the editor.
/// </remarks>
public sealed class TextEditorOutsideChangeTests
{
    private static readonly ResourceKey Key = new(0x03B33DDF, 0, 0x2580);

    private const string Plain = "plain text";

    private const string SingleLineXml =
        "<?xml version=\"1.0\" ?><I c=\"Aspiration\" n=\"x\" s=\"1\"><T n=\"display_name\">0xE48E6A4E</T></I>";

    private const string OtherSingleLineXml =
        "<?xml version=\"1.0\" ?><I c=\"Aspiration\" n=\"y\" s=\"2\"><T n=\"display_name\">0x00000001</T></I>";

    private static TextResource Resource(string text, bool bom = false)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new TextResource(Key, bom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes);
    }

    private static string Pretty(string text)
    {
        XmlLayout.TryPrettyPrint(text, out var pretty, out _).Should().BeTrue();
        return pretty;
    }

    /// <summary>An editor with counters of its two signals.</summary>
    private sealed class Watched : IDisposable
    {
        public Watched(TextResource resource, bool prettyPrint = false)
        {
            Editor = new TextEditorViewModel();
            Editor.LoadResource(resource, prettyPrint);
            Editor.ContentChanged += OnContentChanged;
            Editor.PendingEditsEnded += OnPendingEditsEnded;
        }

        public TextEditorViewModel Editor { get; }

        public int Started { get; private set; }

        public int Ended { get; private set; }

        private void OnContentChanged(object? sender, EventArgs e) => Started++;

        private void OnPendingEditsEnded(object? sender, EventArgs e)
        {
            Editor.HasPendingEdits.Should().BeFalse("the end signal is only for an empty buffer");
            Ended++;
        }

        public void Dispose()
        {
            Editor.ContentChanged -= OnContentChanged;
            Editor.PendingEditsEnded -= OnPendingEditsEnded;
            Editor.Dispose();
        }
    }

    // ---- The lost edit of the issue ----

    [Fact]
    public void GridChangesText_ThenTypeAndApply_KeepsTheTypedText_AndTheGridBom()
    {
        // The user types after the grid changed the text: the editor showed the grid's text first, so the typed text
        // is an edit of it.
        var resource = Resource(Plain);
        using var w = new Watched(resource);

        resource.Text = "from grid";
        w.Editor.Text.Should().Be("from grid", "the editor shows the text of the wrapper");
        w.Editor.Text = "from grid, typed";
        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be("from grid, typed");
    }

    [Fact]
    public void GridChangesBom_ThenTypeAndApply_KeepsTheGridBom()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);

        resource.HasBom = true; // as the property grid does
        w.Editor.Text = Plain + " typed";
        w.Editor.ApplyChangesCommand.Execute(null);

        resource.HasBom.Should().BeTrue("the user did not change the BOM in the editor");
        resource.Text.Should().Be(Plain + " typed");
    }

    [Fact]
    public void GridChangesTextAndBom_ThenTypeAndGetData_KeepsTheGridValues()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);

        resource.Text = "from grid";
        resource.HasBom = true;
        w.Editor.HasBom.Should().BeTrue();
        w.Editor.Text += "!";
        var data = w.Editor.GetData();

        data.ToArray().Should().Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("from grid!")]);
    }

    // ---- No pending edits: the editor follows ----

    [Fact]
    public void NoPendingEdits_EditorShowsTheNewTextAndBom_AndReportsNothing()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);

        resource.Text = "from grid";
        resource.HasBom = true;

        w.Editor.Text.Should().Be("from grid");
        w.Editor.HasBom.Should().BeTrue();
        w.Editor.IsModified.Should().BeFalse("showing the wrapper is not an edit");
        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Editor.CharacterCount.Should().Be("from grid".Length);
        w.Started.Should().Be(0);
        w.Ended.Should().Be(0);
    }

    [Fact]
    public void NoPendingEdits_ApplyAfterTheChange_WritesNothing()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        resource.Text = "from grid";

        var changes = 0;
        void OnChanged(object? sender, EventArgs e) => changes++;
        resource.Changed += OnChanged;
        try
        {
            w.Editor.ApplyChangesCommand.Execute(null);
            w.Editor.GetData();
        }
        finally
        {
            resource.Changed -= OnChanged;
        }

        changes.Should().Be(0);
        resource.Text.Should().Be("from grid");
    }

    // ---- A pending edit of one field, a change of the other field ----

    [Fact]
    public void PendingTextEdit_GridChangesBom_BomFollows_TextKept_ApplyWritesBoth()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";

        resource.HasBom = true;

        w.Editor.HasBom.Should().BeTrue("the user did not change the BOM");
        w.Editor.Text.Should().Be("typed");
        w.Editor.IsModified.Should().BeTrue();
        w.Editor.OutsideChangeWarning.Should().BeNull("the grid changed a field that the user did not edit");
        w.Ended.Should().Be(0);

        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be("typed");
        resource.HasBom.Should().BeTrue();
        w.Ended.Should().Be(1);
    }

    [Fact]
    public void PendingBomEdit_GridChangesText_TextFollows_BomKept_ApplyWritesBoth()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.HasBom = true;

        resource.Text = "from grid";

        w.Editor.Text.Should().Be("from grid", "the user did not edit the text");
        w.Editor.HasBom.Should().BeTrue();
        w.Editor.IsModified.Should().BeTrue("the BOM edit is still pending");
        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Started.Should().Be(1, "only the BOM edit started the edits");
        w.Ended.Should().Be(0);

        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be("from grid");
        resource.HasBom.Should().BeTrue();
        w.Ended.Should().Be(1);
    }

    [Fact]
    public void PendingBomEdit_GridSetsTheSameBom_EndsTheEdits_WithNoEndSignal()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.HasBom = true;

        resource.HasBom = true;

        w.Editor.IsModified.Should().BeFalse("the buffer is what the wrapper holds");
        w.Ended.Should().Be(0, "the wrapper reports the write of the grid itself");
        w.Editor.OutsideChangeWarning.Should().BeNull();
    }

    // ---- A conflict on the text ----

    [Fact]
    public void Conflict_KeepsTheBuffer_Warns_ApplyWritesTheBuffer_AndEndsTheWarning()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";

        resource.Text = "from grid";

        w.Editor.Text.Should().Be("typed", "typed text is never dropped with no question");
        w.Editor.IsModified.Should().BeTrue();
        w.Editor.OutsideChangeWarning.Should().NotBeNull();
        w.Editor.OutsideChangeWarning.Should().Contain("property grid");
        w.Ended.Should().Be(0);

        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be("typed");
        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Editor.IsModified.Should().BeFalse();
        w.Ended.Should().Be(1);
    }

    [Fact]
    public void Conflict_RevertShowsTheGridText_AndEndsTheWarning()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";
        resource.Text = "from grid";

        w.Editor.RevertChangesCommand.Execute(null);

        w.Editor.Text.Should().Be("from grid");
        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Editor.IsModified.Should().BeFalse();
        w.Ended.Should().Be(1);
        resource.Text.Should().Be("from grid");
    }

    [Fact]
    public void Conflict_UndoByHandToTheOldText_KeepsTheEdits()
    {
        // The old text is no longer what the wrapper holds: the buffer still differs from the wrapper, so Apply must
        // stay possible.
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = Plain + "x";
        resource.Text = "from grid";

        w.Editor.Text = Plain;

        w.Editor.IsModified.Should().BeTrue("the wrapper holds another text");
        w.Ended.Should().Be(0);
        w.Editor.ApplyChangesCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void Conflict_UserTypesTheGridText_EndsTheEditsAndTheWarning()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";
        resource.Text = "from grid";

        w.Editor.Text = "from grid";

        w.Editor.IsModified.Should().BeFalse();
        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Ended.Should().Be(1);
    }

    [Fact]
    public void Conflict_GetData_WritesTheBuffer_AndEndsTheWarning()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";
        resource.Text = "from grid";

        w.Editor.GetData().ToArray().Should().Equal(Encoding.UTF8.GetBytes("typed"));

        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Ended.Should().Be(0, "GetData raises no end signal: its caller commits");
    }

    [Fact]
    public void GridSetsTheTextToTheBuffer_EndsTheEdits_WithNoEndSignal()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";

        resource.Text = "typed";

        w.Editor.IsModified.Should().BeFalse("the buffer is what the wrapper holds");
        w.Editor.HasPendingEdits.Should().BeFalse();
        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Ended.Should().Be(0, "the wrapper reports the write of the grid itself");
        w.Started.Should().Be(1);
    }

    // ---- The pretty view ----

    [Fact]
    public void PrettyView_NoEdits_ShowsTheNewTextPrettyPrinted()
    {
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        w.Editor.IsPrettyPrinted.Should().BeTrue();

        resource.Text = OtherSingleLineXml;

        w.Editor.IsPrettyPrinted.Should().BeTrue();
        w.Editor.Text.Should().Be(Pretty(OtherSingleLineXml));
        w.Editor.IsModified.Should().BeFalse();
        w.Started.Should().Be(0);
    }

    [Fact]
    public void PrettyView_NoEdits_NewTextWithNoPrettyForm_IsShownAsStored()
    {
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);

        resource.Text = Plain;

        w.Editor.IsPrettyPrinted.Should().BeFalse();
        w.Editor.Text.Should().Be(Plain);
        w.Editor.IsModified.Should().BeFalse();
        w.Started.Should().Be(0);
    }

    [Fact]
    public void PrettyView_Conflict_KeepsTheBuffer_AndApplyCollapsesIt()
    {
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        var typed = w.Editor.Text.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal);
        w.Editor.Text = typed;

        resource.Text = OtherSingleLineXml;

        w.Editor.Text.Should().Be(typed);
        w.Editor.IsPrettyPrinted.Should().BeTrue("a switch of the view is refused while the buffer holds edits");
        w.Editor.OutsideChangeWarning.Should().NotBeNull();

        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(SingleLineXml.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal));
    }

    [Fact]
    public void PrettyView_Conflict_UserTypesThePrettyGridText_EndsTheEdits()
    {
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        w.Editor.Text += " ";
        resource.Text = OtherSingleLineXml;

        w.Editor.Text = Pretty(OtherSingleLineXml);

        w.Editor.IsModified.Should().BeFalse("the buffer shows what the wrapper holds");
        w.Ended.Should().Be(1);
    }

    [Fact]
    public void PrettyView_Conflict_NewTextWithNoPrettyForm_EditsEnd_ViewGoesBackToAsStored_AndApplyKeepsTheLineBreaks()
    {
        // The grid writes a text that is laid out over several lines already: it has no pretty form. When the buffer
        // becomes equal to it, the editor shows the text as stored. A later edit is made in the as-stored view, so
        // Apply writes it as typed.
        var multiLine = Pretty(OtherSingleLineXml);
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        w.Editor.Text = w.Editor.Text.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal);
        resource.Text = multiLine;
        XmlLayout.TryPrettyPrint(multiLine, out _, out _).Should().BeFalse("the test needs a text with no pretty form");

        w.Editor.Text = multiLine;

        w.Editor.IsModified.Should().BeFalse();
        w.Editor.IsPrettyPrinted.Should().BeFalse("the text has no pretty form, so it is shown as stored");
        w.Editor.Text.Should().Be(multiLine);

        var typed = multiLine.Replace("0x00000001", "0x00000002", StringComparison.Ordinal);
        w.Editor.Text = typed;
        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(typed, "an edit made in the as-stored view is written as typed");
    }

    [Fact]
    public void PrettyView_Conflict_NewTextWithNoPrettyForm_EditKept_ApplyCollapsesTheEdit()
    {
        // The buffer still holds the edit typed in the pretty view: Apply collapses it, as for every edit made in
        // that view.
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        w.Editor.Text = w.Editor.Text.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal);

        resource.Text = Pretty(OtherSingleLineXml);

        w.Editor.IsModified.Should().BeTrue();
        w.Editor.IsPrettyPrinted.Should().BeTrue("the edit was typed in the pretty view");

        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(SingleLineXml.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal));
    }

    [Fact]
    public void PrettyView_Conflict_NewTextWithNoPrettyForm_TextEditEndsWhileBomEditLasts_ApplyKeepsTheLineBreaks()
    {
        // The BOM edit keeps the edits of the buffer, but the text holds no edit: the view goes back to as stored,
        // and Apply writes the grid's text as it is, with the toggled BOM.
        var multiLine = Pretty(OtherSingleLineXml);
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        w.Editor.Text = w.Editor.Text.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal);
        w.Editor.HasBom = true;
        resource.Text = multiLine;
        XmlLayout.TryPrettyPrint(multiLine, out _, out _).Should().BeFalse("the test needs a text with no pretty form");

        w.Editor.Text = multiLine;

        w.Editor.IsModified.Should().BeTrue("the BOM edit lasts");
        w.Editor.IsPrettyPrinted.Should().BeFalse("the text holds no edit and has no pretty form");

        w.Editor.ApplyChangesCommand.Execute(null);

        resource.Text.Should().Be(multiLine, "the only edit left was the BOM");
        resource.HasBom.Should().BeTrue();
    }

    [Fact]
    public void PrettyView_GridWritesTheTypedTextWithNoPrettyForm_ViewGoesBackToAsStored_Silently()
    {
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        w.Editor.Text = w.Editor.Text.Replace("0xE48E6A4E", "0x12345678", StringComparison.Ordinal);
        var typed = w.Editor.Text;
        XmlLayout.TryPrettyPrint(typed, out _, out _).Should().BeFalse("the test needs a text with no pretty form");

        resource.Text = typed;

        w.Editor.IsPrettyPrinted.Should().BeFalse();
        w.Editor.IsModified.Should().BeFalse();
        w.Editor.Text.Should().Be(typed);
        w.Ended.Should().Be(0, "the wrapper reports the write of the grid itself");
    }

    // ---- The editor's own writes, and the subscription ----

    [Fact]
    public void OwnApply_IsNotAnOutsideChange()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";
        w.Editor.HasBom = true;

        w.Editor.ApplyChangesCommand.Execute(null);

        w.Editor.OutsideChangeWarning.Should().BeNull();
        w.Editor.Text.Should().Be("typed");
        w.Ended.Should().Be(1, "only the Apply ends the edits");
        w.Started.Should().Be(1);
    }

    [Fact]
    public void Dispose_Unsubscribes()
    {
        var resource = Resource(Plain);
        var w = new Watched(resource);
        w.Dispose();

        resource.Text = "from grid";

        w.Editor.Text.Should().Be(Plain);
    }

    [Fact]
    public void LoadOfAnotherWrapper_UnsubscribesFromTheOldOne()
    {
        var first = Resource(Plain);
        var second = Resource("second");
        using var w = new Watched(first);
        w.Editor.LoadResource(second);

        first.Text = "from grid";
        first.HasBom = true;

        w.Editor.Text.Should().Be("second");
        w.Editor.HasBom.Should().BeFalse();
        w.Editor.IsModified.Should().BeFalse();

        second.Text = "second, from grid";
        w.Editor.Text.Should().Be("second, from grid", "the editor follows the wrapper it shows");
    }

    [Fact]
    public void Load_EndsTheWarning()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        w.Editor.Text = "typed";
        resource.Text = "from grid";
        w.Editor.OutsideChangeWarning.Should().NotBeNull();

        w.Editor.LoadResource(Resource("other"));

        w.Editor.OutsideChangeWarning.Should().BeNull();
    }
}
