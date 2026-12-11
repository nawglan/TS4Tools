using Avalonia.Controls;
using Avalonia.Layout;

namespace TS4Tools.UI.Services;

/// <summary>
/// The one window of the messages and questions of the application: a text that the user can select and copy, and a
/// row of buttons (issue #263). <see cref="ResourceOpsDialogService"/> (messages and questions of the resource
/// operations) and <see cref="DialogService"/> (the Yes/No/Cancel questions) both use it, and so do the messages of
/// the state machine editor, the thumbnail helper, the update check and the helper information of the settings.
/// </summary>
/// <remarks>
/// Take care when you change the builder. The commit and save questions of <see cref="DialogService"/> ("Commit changes
/// to ...?", the question about changes from outside, "Save now?") decide whether edits are committed or dropped, so
/// the order of the buttons, the default button and the cancel button must stay as the callers give them.
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs (the calls of CopyableMessageBox, for example lines 643-672
/// and 2617-2641) and legacy_references/Sims4Tools/s4pi Extras/CustomForms/CopyableMessageBox/
/// CopyableMessageBoxInternal.designer.cs lines 95-103.
/// </remarks>
internal static class ButtonsDialog
{
    /// <summary>
    /// Shows a modal message with the given buttons. Returns the index of the button pressed (or
    /// <paramref name="cancelIndex"/> if the window was closed, or when there is no <paramref name="owner"/>).
    /// </summary>
    public static async Task<int> ShowAsync(
        Window? owner, string message, string title, string[] labels, int defaultIndex, int cancelIndex)
    {
        if (owner == null) return cancelIndex;

        var (dialog, result) = Build(message, title, labels, defaultIndex, cancelIndex);
        await dialog.ShowDialog(owner);
        return result();
    }

    /// <summary>Shows a modal message with one OK button.</summary>
    public static Task ShowMessageAsync(Window? owner, string message, string title) =>
        ShowAsync(owner, message, title, ["OK"], defaultIndex: 0, cancelIndex: 0);

    /// <summary>
    /// Builds the window of <see cref="ShowAsync"/>. <c>Result</c> gives the index of the button pressed, or
    /// <paramref name="cancelIndex"/> while none was pressed.
    /// </summary>
    public static (Window Dialog, Func<int> Result) Build(
        string message, string title, string[] labels, int defaultIndex, int cancelIndex)
    {
        var result = cancelIndex;
        var dialog = new Window
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            MinWidth = 320,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Avalonia.Thickness(0, 16, 0, 0)
        };

        for (var i = 0; i < labels.Length; i++)
        {
            var index = i;
            var button = new Button
            {
                Content = labels[i],
                MinWidth = 72,
                IsDefault = i == defaultIndex,
                IsCancel = i == cancelIndex
            };
            button.Click += (_, _) =>
            {
                result = index;
                dialog.Close();
            };
            buttons.Children.Add(button);
        }

        dialog.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(16),
            Children =
            {
                // Selectable and focusable (issue #257): a message can hold text that the user needs, for example
                // the status that Copy Status Line could not put on the clipboard. Tab reaches the text, Ctrl+A
                // selects it and Ctrl+C copies it. As legacy: s4pe shows its messages in CopyableMessageBox, whose
                // text is a read-only TextBox (legacy_references/Sims4Tools/s4pi Extras/CustomForms/
                // CopyableMessageBox/CopyableMessageBoxInternal.designer.cs lines 95-103).
                new SelectableTextBlock
                {
                    Text = message,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    MaxWidth = 480,
                    Focusable = true
                },
                buttons
            }
        };

        return (dialog, () => result);
    }
}
