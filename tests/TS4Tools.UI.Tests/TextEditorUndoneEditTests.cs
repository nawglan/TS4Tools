using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Issue #254 point 1: an edit that the user undoes by hand in the text editor (a character typed and deleted, the BOM
/// toggled and toggled back) leaves no edit in the buffer. <see cref="TextEditorViewModel.IsModified"/> is true only
/// while the text or the BOM differs from what the editor shows for the wrapper, and the end of the edits is reported
/// (<see cref="IBufferedEditorViewModel.PendingEditsEnded"/>), so that the main window can end the change.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: its text control is read-only (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs
/// lines 474-534, TextControl). The test oracle is the buffer itself: a buffer that equals what the editor showed holds
/// no edit.
/// </remarks>
public sealed class TextEditorUndoneEditTests
{
    private static readonly ResourceKey Key = new(0x03B33DDF, 0, 0x2541);

    private const string Plain = "plain text";

    private const string SingleLineXml =
        "<?xml version=\"1.0\" ?><I c=\"Aspiration\" n=\"x\" s=\"1\"><T n=\"display_name\">0xE48E6A4E</T></I>";

    private static TextResource Resource(string text, bool bom = false)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new TextResource(Key, bom ? [0xEF, 0xBB, 0xBF, .. bytes] : bytes);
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

    [Fact]
    public void TypeAndDelete_EndsTheEdits_WithOneEndSignal()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);

        w.Editor.Text = Plain + "x";
        w.Editor.IsModified.Should().BeTrue();
        w.Started.Should().Be(1);

        w.Editor.Text = Plain;

        w.Editor.IsModified.Should().BeFalse("the text is the shown text again");
        w.Editor.HasPendingEdits.Should().BeFalse();
        w.Ended.Should().Be(1);
        resource.Text.Should().Be(Plain, "nothing was written");
    }

    [Fact]
    public void TypeAgainAfterTheEditsEnded_RaisesTheStartSignalAgain()
    {
        // "A signal for each start of edits": the main window hears of the new edits only through it.
        using var w = new Watched(Resource(Plain));
        w.Editor.Text = Plain + "x";
        w.Editor.Text = Plain;

        w.Editor.Text = Plain + "y";

        w.Editor.IsModified.Should().BeTrue();
        w.Started.Should().Be(2);
        w.Ended.Should().Be(1);
    }

    [Fact]
    public void MoreTypingThatStaysEdited_RaisesNoSignal()
    {
        using var w = new Watched(Resource(Plain));
        w.Editor.Text = Plain + "x";
        w.Editor.Text = Plain + "xy";
        w.Editor.Text = Plain + "x";

        w.Started.Should().Be(1);
        w.Ended.Should().Be(0);
    }

    [Fact]
    public void BomToggledAndToggledBack_EndsTheEdits()
    {
        var resource = Resource(Plain, bom: true);
        using var w = new Watched(resource);

        w.Editor.HasBom = false;
        w.Editor.IsModified.Should().BeTrue();
        w.Started.Should().Be(1);

        w.Editor.HasBom = true;

        w.Editor.IsModified.Should().BeFalse();
        w.Ended.Should().Be(1);
        resource.HasBom.Should().BeTrue();
    }

    [Fact]
    public void TextTypedBackWhileTheBomDiffers_StaysEdited_UntilTheBomIsBackToo()
    {
        using var w = new Watched(Resource(Plain));
        w.Editor.HasBom = true;
        w.Editor.Text = Plain + "x";
        w.Editor.Text = Plain;

        w.Editor.IsModified.Should().BeTrue("the BOM still differs from the one that the editor showed");
        w.Ended.Should().Be(0);

        w.Editor.HasBom = false;

        w.Editor.IsModified.Should().BeFalse();
        w.Ended.Should().Be(1);
        w.Started.Should().Be(1, "the buffer held edits from the first change to the last");
    }

    // The property grid edits the same wrapper, and the editor follows it (issue #258, see TextEditorOutsideChangeTests).
    // The BOM of the buffer is compared with the BOM that the editor shows for the wrapper of now, as its text is.

    [Fact]
    public void BomChangedInTheWrapper_ThenTypeAndDelete_EndsTheEdits()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        resource.HasBom = true; // as the property grid does

        w.Editor.Text = Plain + "x";
        w.Editor.Text = Plain;

        w.Editor.IsModified.Should().BeFalse("the buffer is what the editor shows");
        w.Ended.Should().Be(1);
        resource.HasBom.Should().BeTrue("the editor wrote nothing");
    }

    [Fact]
    public void BomChangedInTheWrapper_ThenTheCheckBoxToggled_IsAnEdit_AndApplyEndsIt()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        resource.HasBom = true; // as the property grid does
        w.Editor.HasBom.Should().BeTrue("the editor shows the BOM of the wrapper");

        w.Editor.HasBom = false;

        w.Editor.IsModified.Should().BeTrue("the user changed the BOM that the editor shows");
        w.Started.Should().Be(1);

        w.Editor.ApplyChangesCommand.Execute(null);

        w.Editor.IsModified.Should().BeFalse();
        w.Editor.HasPendingEdits.Should().BeFalse();
        w.Ended.Should().Be(1);
        resource.HasBom.Should().BeFalse();
    }

    [Fact]
    public void ApplyAfterTheEditsEnded_WritesNothing_AndRaisesNothing()
    {
        var resource = Resource(Plain);
        using var w = new Watched(resource);
        var changes = 0;
        void OnChanged(object? sender, EventArgs e) => changes++;
        resource.Changed += OnChanged;
        try
        {
            w.Editor.Text = Plain + "x";
            w.Editor.Text = Plain;
            w.Editor.ApplyChangesCommand.Execute(null);
            w.Editor.RevertChangesCommand.Execute(null);
        }
        finally
        {
            resource.Changed -= OnChanged;
        }

        changes.Should().Be(0);
        w.Ended.Should().Be(1, "only the undo by hand ended edits");
    }

    [Fact]
    public void EditUndoneInThePrettyView_EndsTheEdits_AndTheToggleIsEnabledAgain()
    {
        var resource = Resource(SingleLineXml);
        using var w = new Watched(resource, prettyPrint: true);
        w.Editor.IsPrettyPrinted.Should().BeTrue();
        var pretty = w.Editor.Text;

        w.Editor.Text = pretty.Replace("0xE48E6A4E", "0x1", StringComparison.Ordinal);
        w.Editor.CanTogglePrettyPrint.Should().BeFalse("a switch would replace the edit");

        w.Editor.Text = pretty;

        w.Editor.IsModified.Should().BeFalse();
        w.Editor.CanTogglePrettyPrint.Should().BeTrue();
        w.Editor.PrettyPrintToolTip.Should().NotContain("Unavailable while edits are not applied");
        w.Ended.Should().Be(1);
        resource.Text.Should().Be(SingleLineXml);
    }

    [Fact]
    public void MalformedEditUndoneInThePrettyView_ClearsTheWarning()
    {
        using var w = new Watched(Resource(SingleLineXml), prettyPrint: true);
        var pretty = w.Editor.Text;

        w.Editor.Text = pretty.Replace("</I>", "</X>", StringComparison.Ordinal);
        w.Editor.MalformedWarning.Should().NotBeNull();

        w.Editor.Text = pretty;

        w.Editor.MalformedWarning.Should().BeNull();
        w.Editor.IsModified.Should().BeFalse();
        w.Ended.Should().Be(1);
    }
}
