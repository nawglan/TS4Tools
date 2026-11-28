using Avalonia.Controls;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// A floating window that displays a preview control in a separate window.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2910-2936 (f_FloatControl),
///         lines 2938-2943 (f_FormClosed disposes the form, and with it the floated control)
/// </remarks>
public partial class FloatingPreviewWindow : Window
{
    private IDisposable? _ownedContent;

    public FloatingPreviewWindow()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Sets the content to display in the floating window.
    /// </summary>
    /// <param name="content">The control to display.</param>
    /// <param name="resourceName">Optional resource name to show in title.</param>
    /// <param name="ownedContent">
    /// Something the window disposes when it closes - the editor view model behind <paramref name="content"/>,
    /// which nothing else owns once the preview is floated. An image viewer holds its bitmap in native memory.
    /// </param>
    public void SetContent(Control content, string? resourceName = null, IDisposable? ownedContent = null)
    {
        if (!ReferenceEquals(_ownedContent, ownedContent))
        {
            _ownedContent?.Dispose();
        }

        _ownedContent = ownedContent;
        ContentHost.Content = content;

        if (!string.IsNullOrEmpty(resourceName))
        {
            Title = $"Preview - {resourceName}";
        }
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        // Detach the view first so nothing draws a released bitmap.
        ContentHost.Content = null;
        _ownedContent?.Dispose();
        _ownedContent = null;
    }
}
