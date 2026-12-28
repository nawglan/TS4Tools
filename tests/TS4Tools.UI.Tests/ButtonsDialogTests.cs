using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views.Dialogs;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The window of the messages and questions (<see cref="ButtonsDialog"/>) and the windows that show their text
/// through it (issue #263).
/// </summary>
public sealed class ButtonsDialogTests
{
    [Fact]
    public Task Build_Message_TheTextCanBeSelectedAndCopied_WithTheKeyboard() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
    {
        const string message = "The status could not be copied to the clipboard: busy\n\nThe status:\nA long status";
        var (dialog, _) = ButtonsDialog.Build(message, "Copy Status Line", ["OK"], 0, 0);
        dialog.Show();
        try
        {
            var text = dialog.GetLogicalDescendants().OfType<SelectableTextBlock>().Single();
            text.Text.Should().Be(message);
            text.Focusable.Should().BeTrue("a keyboard user reaches the text with Tab");

            text.Focus().Should().BeTrue();
            text.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.A,
                KeyModifiers = KeyModifiers.Control
            });

            text.SelectedText.Should().Be(message, "Ctrl+A selects the whole message, and Ctrl+C copies it");
        }
        finally
        {
            dialog.Close();
        }
    });

    [Theory]
    [InlineData("Commit changes to x?", 1)]
    [InlineData("An external program changed x.\nCommit its changes?", DialogService.ExternalChangesDefaultIndex)]
    [InlineData("Current package has unsaved changes.\nSave now?", 2)]
    public Task Build_Question_TheTextCanBeSelectedAndCopied_WithTheKeyboard(string message, int defaultIndex) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            // The Yes/No/Cancel questions of DialogService (commit, external changes, save) use the window of the
            // message dialog, so their text is selectable too. The window comes from the build method of
            // DialogService, so that the test checks the buttons that these questions really get.
            var (dialog, result) = DialogService.BuildYesNoCancelDialog(message, defaultIndex);
            dialog.Show();
            try
            {
                dialog.Title.Should().Be("TS4Tools");
                var buttons = dialog.GetLogicalDescendants().OfType<Button>().ToList();
                buttons.Select(b => b.Content).Should().Equal("_Yes", "_No", "Cancel");
                buttons.Select(b => b.IsDefault).Should().Equal(Enumerable.Range(0, 3).Select(i => i == defaultIndex));
                buttons.Select(b => b.IsCancel).Should().Equal(false, false, true);
                result().Should().Be(2, "closing the window with no button is Cancel");

                var text = dialog.GetLogicalDescendants().OfType<SelectableTextBlock>().Single();
                text.Text.Should().Be(message);
                text.Focusable.Should().BeTrue("a keyboard user reaches the text with Tab");
                text.Focus().Should().BeTrue();
                text.RaiseEvent(new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent,
                    Key = Key.A,
                    KeyModifiers = KeyModifiers.Control
                });
                text.SelectedText.Should().Be(message, "Ctrl+A selects the whole question, and Ctrl+C copies it");
            }
            finally
            {
                dialog.Close();
            }
        });

    [Theory]
    [InlineData(0, "_Yes", CommitPromptResult.Commit)]
    [InlineData(1, "_No", CommitPromptResult.Discard)]
    [InlineData(2, "Cancel", CommitPromptResult.Cancel)]
    public Task Build_Question_EachButtonGivesItsAnswer(int index, string label, CommitPromptResult expected) =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            // DialogService maps the index of the clicked button to the answer: Yes commits (or saves), No discards
            // (or does not save), Cancel cancels. A change of the button order would turn No into a commit.
            var (dialog, result) = DialogService.BuildYesNoCancelDialog("Commit changes to x?", defaultIndex: 1);
            dialog.Show();
            try
            {
                var button = dialog.GetLogicalDescendants().OfType<Button>().ElementAt(index);
                button.Content.Should().Be(label);
                dialog.IsVisible.Should().BeTrue();

                button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

                // A click that left the window open would make every commit and save question wait forever.
                dialog.IsVisible.Should().BeFalse("a click closes the dialog");
                result().Should().Be(index);
                DialogService.ToCommitPromptResult(ButtonsDialog.ToYesNoCancel(result())).Should().Be(expected);
            }
            finally
            {
                dialog.Close();
            }
        });

    [Fact]
    public Task ShowAsync_WithNoOwner_GivesTheCancelIndex_AndBuildsNoWindow() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
    {
        (await ButtonsDialog.ShowAsync(null, "m", "t", ButtonsDialog.YesNoCancelLabels, 0, 2)).Should().Be(2);

        var built = false;
        (await ButtonsDialog.ShowAsync(null, () =>
        {
            built = true;
            return ButtonsDialog.Build("m", "t", ["OK"], 0, 0);
        }, cancelIndex: 7)).Should().Be(7);
        built.Should().BeFalse();
    });

    [Fact]
    public void ToYesNoCancel_GivesTheAnswerOfEachButton_AndCancelForEveryOtherIndex()
    {
        // The one mapping from the index of a button to the answer, for both dialog services.
        ButtonsDialog.YesNoCancelLabels.Should().Equal("_Yes", "_No", "Cancel");
        ButtonsDialog.ToYesNoCancel(0).Should().Be(YesNoCancelResult.Yes);
        ButtonsDialog.ToYesNoCancel(1).Should().Be(YesNoCancelResult.No);
        ButtonsDialog.ToYesNoCancel(ButtonsDialog.YesNoCancelCancelIndex).Should().Be(YesNoCancelResult.Cancel);
        ButtonsDialog.ToYesNoCancel(-1).Should().Be(YesNoCancelResult.Cancel);
        ButtonsDialog.ToYesNoCancel(3).Should().Be(YesNoCancelResult.Cancel);
    }

    /// <summary>Shows a message through <paramref name="show"/> and checks the text control of the window it opens.</summary>
    private static async Task AssertTextCanBeSelectedAsync(
        Func<Window, Task> show, string expectedText, string expectedTitle, Window? existingOwner = null)
    {
        var owner = existingOwner ?? new Window();
        if (existingOwner == null) owner.Show();
        try
        {
            var task = show(owner);
            var dialog = owner.OwnedWindows.Single();
            try
            {
                dialog.Title.Should().Be(expectedTitle);
                var text = dialog.GetLogicalDescendants().OfType<SelectableTextBlock>().Single();
                text.Text.Should().Contain(expectedText);
                text.Focusable.Should().BeTrue("a keyboard user reaches the text with Tab");
                text.Focus().Should().BeTrue();
                text.RaiseEvent(new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent,
                    Key = Key.A,
                    KeyModifiers = KeyModifiers.Control
                });
                text.SelectedText.Should().Be(text.Text, "Ctrl+A selects the whole text, and Ctrl+C copies it");
            }
            finally
            {
                dialog.Close();
            }
            await task;
        }
        finally
        {
            if (existingOwner == null) owner.Close();
        }
    }

    [Fact]
    public Task ThumbnailHelperMessageBox_TheTextCanBeSelected() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        AssertTextCanBeSelectedAsync(o => MessageBox.ShowAsync(o, "Error converting files: x", "Error"),
            "Error converting files: x", "Error"));

    [Fact]
    public Task UpdateCheckFailedWindow_TheTextCanBeSelected() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        AssertTextCanBeSelectedAsync(o => MainWindowViewModel.ShowUpdateCheckFailedAsync(o, "no network"),
            "no network", "Update Check Failed"));

    [Fact]
    public Task HelperInfoWindow_TheTextCanBeSelected() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
    {
        var settings = new SettingsWindow();
        settings.Show();
        try
        {
            var item = new HelperSettingItem { Id = "h1", Label = "Helper One", Description = "d", Command = "cmd" };
            await AssertTextCanBeSelectedAsync(_ => settings.ShowHelperInfoAsync(item), "Command: cmd", "Helper: Helper One", settings);
        }
        finally
        {
            settings.Close();
        }
    });

    /// <summary>
    /// The licence button of the settings window says when the page did not open (issue #377): the window has no
    /// status bar, so the URL and the cause come as a message whose text can be copied.
    /// </summary>
    [Fact]
    public Task SettingsLicence_TheOpenFails_AMessageGivesTheUrlAndTheCause() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
    {
        var targets = new List<string>();
        var settings = new SettingsWindow
        {
            OpenLicence = target =>
            {
                targets.Add(target);
                return Task.FromResult<string?>("The program that opens it ended with code 3.");
            },
        };
        settings.Show();
        try
        {
            await AssertTextCanBeSelectedAsync(_ => settings.OpenLicenceAsync(),
                $"Could not open the licence {MainWindowViewModel.LicenceUrl}: The program that opens it ended with code 3. "
                + "Open it in a web browser.", "Licence", settings);
            targets.Should().Equal(MainWindowViewModel.LicenceUrl);
        }
        finally
        {
            settings.Close();
        }
    });

    [Fact]
    public Task SettingsLicence_TheOpenWorks_NoMessage() => HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
    {
        var targets = new List<string>();
        var settings = new SettingsWindow
        {
            OpenLicence = target =>
            {
                targets.Add(target);
                return Task.FromResult<string?>(null);
            },
        };
        settings.Show();
        try
        {
            // The open of the test returns a completed task, so a message would be open when the call returns. The
            // look comes before the await: a message that nothing closes would make the await wait with no end.
            var open = settings.OpenLicenceAsync();

            settings.OwnedWindows.Should().BeEmpty("an open that worked shows no message");
            open.IsCompleted.Should().BeTrue("nothing is left to wait for");
            await open;
            targets.Should().Equal(MainWindowViewModel.LicenceUrl);
        }
        finally
        {
            settings.Close();
        }
    });
}
