using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests the <see cref="IResourceEditorViewModel.ContentChanged"/> signal that drives Commit enablement
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705, resource_ResourceChanged).
/// </summary>
public class EditorChangeSignalTests
{
    [Fact]
    public void StblEditor_EditingValue_RaisesContentChanged()
    {
        var resource = new StblResource(new ResourceKey(0x220557DA, 0, 0), ReadOnlyMemory<byte>.Empty);
        resource.Add(1, "a");
        using var vm = new StblEditorViewModel();
        vm.LoadResource(resource);
        var count = 0;
        vm.ContentChanged += (_, _) => count++;

        vm.Entries[0].Value = "b";

        count.Should().Be(1);
    }

    [Fact]
    public void StblEditor_EditingNewlyAddedEntry_WritesThroughToResource()
    {
        var resource = new StblResource(new ResourceKey(0x220557DA, 0, 0), ReadOnlyMemory<byte>.Empty);
        using var vm = new StblEditorViewModel();
        vm.LoadResource(resource);
        vm.NewKeyText = "0x00000005";
        vm.NewValueText = "added";
        vm.AddEntryCommand.Execute(null);

        vm.Entries.Single().Value = "edited";

        resource[5].Should().Be("edited");
    }

    [Fact]
    public void StblEditor_Dispose_StopsForwardingResourceChanges()
    {
        var resource = new StblResource(new ResourceKey(0x220557DA, 0, 0), ReadOnlyMemory<byte>.Empty);
        resource.Add(1, "a");
        var vm = new StblEditorViewModel();
        vm.LoadResource(resource);
        var count = 0;
        vm.ContentChanged += (_, _) => count++;
        var entry = vm.Entries[0];

        vm.Dispose();
        entry.Value = "b";
        resource.Add(2, "c");

        count.Should().Be(0);
        resource[1].Should().Be("a", "entry edits are no longer written through after dispose");
    }

    [Fact]
    public void NameMapEditor_Delete_RaisesContentChanged()
    {
        var resource = new NameMapResource(new ResourceKey(0x0166038C, 0, 0), ReadOnlyMemory<byte>.Empty);
        resource.Add(7, "seven");
        using var vm = new NameMapEditorViewModel();
        vm.LoadResource(resource);
        var count = 0;
        vm.ContentChanged += (_, _) => count++;

        vm.SelectedEntry = vm.Entries[0];
        vm.DeleteEntryCommand.Execute(null);

        count.Should().Be(1);
        resource.ContainsKey(7).Should().BeFalse();
    }

    [Fact]
    public void TextEditor_TypingText_RaisesContentChangedAndGetDataIncludesIt()
    {
        var resource = new TextResource(new ResourceKey(0x03B33DDF, 0, 0), ReadOnlyMemory<byte>.Empty) { Text = "old" };
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        var count = 0;
        vm.ContentChanged += (_, _) => count++;

        vm.Text = "new";

        count.Should().Be(1);
        new TextResource(resource.Key, vm.GetData()).Text.Should().Be("new");
    }

    // Issue #252: the text editor says when its buffer stops holding edits (Revert, Apply), so that the main window can
    // clear the flag of uncommitted changes when the wrapper was not changed.

    private static TextResource NewTextResource(string text) =>
        new(new ResourceKey(0x03B33DDF, 0, 0), ReadOnlyMemory<byte>.Empty) { Text = text };

    [Fact]
    public void TextEditor_RevertAfterAnEdit_RaisesPendingEditsEnded_AndWritesNothingIntoTheWrapper()
    {
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        var ended = 0;
        var wrapperChanged = 0;
        vm.PendingEditsEnded += (_, _) => ended++;
        resource.Changed += (_, _) => wrapperChanged++;

        vm.Text = "new";
        vm.HasPendingEdits.Should().BeTrue();
        vm.RevertChangesCommand.Execute(null);

        ended.Should().Be(1);
        wrapperChanged.Should().Be(0, "Revert only drops the buffer");
        vm.Text.Should().Be("old");
        vm.IsModified.Should().BeFalse();
        vm.HasPendingEdits.Should().BeFalse();
    }

    [Fact]
    public void TextEditor_RevertOfAToggledBom_RaisesPendingEditsEnded_AndRestoresTheBomOfTheWrapper()
    {
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        var ended = 0;
        vm.PendingEditsEnded += (_, _) => ended++;

        vm.HasBom = !resource.HasBom;
        vm.IsModified.Should().BeTrue();
        vm.RevertChangesCommand.Execute(null);

        ended.Should().Be(1);
        vm.HasBom.Should().Be(resource.HasBom);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void TextEditor_RevertOrApplyWithNoEdits_DoesNotRaisePendingEditsEnded()
    {
        using var vm = new TextEditorViewModel();
        vm.LoadResource(NewTextResource("old"));
        var ended = 0;
        vm.PendingEditsEnded += (_, _) => ended++;

        vm.RevertChangesCommand.Execute(null);
        vm.ApplyChangesCommand.Execute(null);

        ended.Should().Be(0, "no edits ended");
    }

    [Fact]
    public void TextEditor_Load_DoesNotRaisePendingEditsEnded()
    {
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        var ended = 0;
        vm.PendingEditsEnded += (_, _) => ended++;

        vm.LoadResource(resource);
        vm.Text = "new";
        vm.LoadResource(resource);

        ended.Should().Be(0, "a load replaces the editor's resource: the main window sets its state for the load itself");
    }

    [Fact]
    public void TextEditor_ApplyThatChangesTheWrapper_RaisesPendingEditsEnded_AfterTheWrapperReportedTheChange()
    {
        // The order is the contract (IBufferedEditorViewModel, "the wrapper reports its changes"): when the signal
        // comes, the main window knows from the wrapper whether the wrapper holds a change.
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        List<string> signals = [];
        resource.Changed += (_, _) => signals.Add("wrapper changed");
        vm.PendingEditsEnded += (_, _) => signals.Add("pending edits ended");

        vm.Text = "new";
        vm.ApplyChangesCommand.Execute(null);

        signals.Should().Equal("wrapper changed", "pending edits ended");
        resource.Text.Should().Be("new");
    }

    [Fact]
    public void TextEditor_StoredTextTypedAgain_RaisesPendingEditsEnded_AndTheWrapperReportsNothing()
    {
        // A character typed and deleted: the buffer shows the stored text again, so its edits end at once (issue #254),
        // and nothing was written, so the wrapper is silent. Only this signal tells the main window that the edits
        // ended. An Apply after it has nothing to write and raises nothing.
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        var ended = 0;
        var wrapperChanged = 0;
        vm.PendingEditsEnded += (_, _) => ended++;
        resource.Changed += (_, _) => wrapperChanged++;

        vm.Text = "oldx";
        vm.Text = "old";
        vm.IsModified.Should().BeFalse("the buffer equals the shown text");
        ended.Should().Be(1);
        vm.ApplyChangesCommand.Execute(null);

        ended.Should().Be(1);
        wrapperChanged.Should().Be(0);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void TextEditor_ApplyOfLayoutWhitespaceInThePrettyView_RaisesPendingEditsEnded_AndTheWrapperReportsNothing()
    {
        // An edit of the pretty view that is only layout collapses to the stored single-line text.
        const string singleLine = "<I n=\"a\"><T n=\"b\">1</T><T n=\"c\">2</T></I>";
        var resource = NewTextResource(singleLine);
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource, prettyPrintXml: true);
        vm.IsPrettyPrinted.Should().BeTrue();
        var ended = 0;
        var wrapperChanged = 0;
        vm.PendingEditsEnded += (_, _) => ended++;
        resource.Changed += (_, _) => wrapperChanged++;

        vm.Text = vm.Text.Replace("<T n=\"c\">", "\n\n      <T n=\"c\">", StringComparison.Ordinal);
        vm.IsModified.Should().BeTrue();
        vm.ApplyChangesCommand.Execute(null);

        ended.Should().Be(1);
        wrapperChanged.Should().Be(0);
        resource.Text.Should().Be(singleLine);
    }

    [Fact]
    public void TextEditor_FirstEditAfterEachEndOfTheEdits_RaisesContentChangedAgain()
    {
        // IBufferedEditorViewModel, "a signal for each start of edits": the main window ends the change at
        // PendingEditsEnded and at a commit, so it must hear of the next edit. One signal for each load is not enough.
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        var changed = 0;
        vm.ContentChanged += (_, _) => changed++;

        vm.Text = "typed";
        changed.Should().Be(1);
        vm.RevertChangesCommand.Execute(null);
        vm.Text = "typed after the revert";
        changed.Should().Be(2, "the first edit after a Revert");
        vm.ApplyChangesCommand.Execute(null);
        vm.Text = "typed after the apply";
        changed.Should().Be(3, "the first edit after an Apply");
        vm.GetData();
        vm.Text = "typed after the commit";
        changed.Should().Be(4, "the first edit after GetData, the flush of a commit");
        vm.LoadResource(resource);
        vm.Text = "typed after the load";
        changed.Should().Be(5, "the first edit after a load");
    }

    [Fact]
    public void TextEditor_GetData_DoesNotRaisePendingEditsEnded()
    {
        // GetData is the flush of a commit: the commit ends the changes itself.
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        var ended = 0;
        vm.PendingEditsEnded += (_, _) => ended++;

        vm.Text = "new";
        new TextResource(resource.Key, vm.GetData()).Text.Should().Be("new");

        ended.Should().Be(0);
        vm.IsModified.Should().BeFalse();
    }

    [Fact]
    public void TextEditor_BufferEditedAgainDuringRevert_DoesNotRaisePendingEditsEnded()
    {
        // IBufferedEditorViewModel, "the end signal is only for an empty buffer". A handler that edits the
        // buffer during the Revert leaves edits in it, so the signal must not come.
        var resource = NewTextResource("old");
        using var vm = new TextEditorViewModel();
        vm.LoadResource(resource);
        var ended = 0;
        vm.PendingEditsEnded += (_, _) => ended++;
        vm.Text = "new";
        PropertyChangedEventHandler editAgain = (_, e) =>
        {
            if (e.PropertyName == nameof(TextEditorViewModel.IsModified) && !vm.IsModified) vm.Text = "typed during the revert";
        };
        vm.PropertyChanged += editAgain;

        vm.RevertChangesCommand.Execute(null);
        vm.PropertyChanged -= editAgain;

        vm.HasPendingEdits.Should().BeTrue();
        ended.Should().Be(0);
    }

    [Fact]
    public void PropertyGrid_SettingValue_RaisesPropertyValueChanged()
    {
        var resource = new TextResource(new ResourceKey(0x03B33DDF, 0, 0), ReadOnlyMemory<byte>.Empty) { Text = "old" };
        using var vm = new PropertyGridViewModel();
        vm.LoadResource(resource);
        var count = 0;
        vm.PropertyValueChanged += (_, _) => count++;

        vm.Properties.Single(p => p.Name == nameof(TextResource.Text)).Value = "new";

        count.Should().Be(1);
        resource.Text.Should().Be("new");
    }

    [Fact]
    public void PropertyGrid_Dispose_StopsRaisingPropertyValueChanged()
    {
        var resource = new TextResource(new ResourceKey(0x03B33DDF, 0, 0), ReadOnlyMemory<byte>.Empty) { Text = "old" };
        var vm = new PropertyGridViewModel();
        vm.LoadResource(resource);
        var item = vm.Properties.Single(p => p.Name == nameof(TextResource.Text));
        var count = 0;
        vm.PropertyValueChanged += (_, _) => count++;

        vm.Dispose();
        item.Value = "new";

        count.Should().Be(0);
    }
}
