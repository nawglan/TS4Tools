using AwesomeAssertions;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The question "An external program changed X. Commit its changes?" (issue #239). The dialog is an Avalonia window,
/// so these tests check the text and the default button that the window gets, with no window.
/// </summary>
/// <remarks>
/// Legacy (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 3217-3241) has the buttons Yes and No, and the default
/// is Yes. The default Cancel and the text of the answers are planned differences, see
/// <see cref="DialogService.AskCommitExternalChangesAsync"/>.
/// </remarks>
public class ExternalChangesQuestionTests
{
    /// <summary>The answer that the dialog service gives for the button with this index, as it maps it itself.</summary>
    private static CommitPromptResult AnswerOfButton(int index) =>
        DialogService.ToCommitPromptResult(ButtonsDialog.ToYesNoCancel(index));

    [Fact]
    public void TheDefaultButton_IsCancel_SoEnterKeepsTheDataInAFile()
    {
        // The mapping, not the constant, says what a button means: a reorder of the mapping fails here.
        AnswerOfButton(0).Should().Be(CommitPromptResult.Commit);
        AnswerOfButton(1).Should().Be(CommitPromptResult.Discard);
        AnswerOfButton(DialogService.ExternalChangesDefaultIndex).Should().Be(CommitPromptResult.Cancel);
    }

    [Fact]
    public void TheDialog_GetsTheQuestionAndTheDefaultButtonCancel()
    {
        var (message, defaultIndex) = DialogService.ExternalChangesPrompt("Example");

        message.Should().Be(DialogService.ExternalChangesQuestion("Example"));
        AnswerOfButton(defaultIndex).Should().Be(CommitPromptResult.Cancel);
    }

    [Fact]
    public void TheText_NamesTheResource_AndSaysWhatNoAndCancelDo()
    {
        var text = DialogService.ExternalChangesQuestion("Example");

        text.Should().Be("An external program changed Example.\nCommit its changes?\n\n"
            + "No drops the changes. Cancel keeps them in a file.");
    }
}
