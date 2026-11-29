using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors;

/// <remarks>
/// <para>Change tracking source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705
/// (resource_ResourceChanged). The editor buffer is only applied to the wrapper on
/// Apply, so becoming modified raises <see cref="ContentChanged"/> and
/// <see cref="GetData"/> flushes the pending buffer before serializing.</para>
/// <para>XML pretty print (issue #125) is a TS4Tools addition: s4pe shows the text verbatim
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl). It is a view only. The
/// stored text is shown indented when it is well-formed XML in single-line form (<see cref="XmlLayout"/>); showing
/// or switching that view is not an edit and writes nothing. When an edit is applied, the text is written in the
/// form the resource was stored in: collapsed back to a single line if it was stored that way, as typed otherwise
/// (and as typed when the edited text is no longer well-formed, since it cannot then be collapsed safely).</para>
/// </remarks>
public partial class TextEditorViewModel : ViewModelBase, IResourceEditorViewModel, IDisposable
{
    /// <inheritdoc />
    public event EventHandler? ContentChanged;

    private bool _disposed;
    private TextResource? _resource;
    private readonly PropertyChangedEventHandler _propertyChangedHandler;

    // The resource text as last loaded or applied, its pretty-printed form (null when it has none), and the text
    // the editor showed for it: an edit is a difference from that text.
    private string _storedText = string.Empty;
    private string? _prettyText;
    private string _shownText = string.Empty;
    private bool _switchingView;

    [ObservableProperty]
    private string _text = string.Empty;

    [ObservableProperty]
    private bool _isXml;

    [ObservableProperty]
    private int _lineCount;

    [ObservableProperty]
    private int _characterCount;

    [ObservableProperty]
    private bool _hasBom;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTogglePrettyPrint))]
    private bool _isModified;

    /// <summary>Whether the XML is shown pretty-printed.</summary>
    [ObservableProperty]
    private bool _isPrettyPrinted;

    /// <summary>Whether the stored text is well-formed XML in single-line form, so it has a pretty-printed view.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTogglePrettyPrint))]
    private bool _canPrettyPrint;

    /// <summary>Whether the view can be switched now: switching while edits are unapplied would replace them.</summary>
    public bool CanTogglePrettyPrint => CanPrettyPrint && !IsModified;

    public TextEditorViewModel()
    {
        _propertyChangedHandler = (_, e) =>
        {
            if (e.PropertyName == nameof(Text))
            {
                UpdateStats();
            }
        };
        PropertyChanged += _propertyChangedHandler;
    }

    /// <summary>Shows <paramref name="resource"/> as stored.</summary>
    public void LoadResource(TextResource resource) => LoadResource(resource, prettyPrintXml: false);

    /// <summary>
    /// Shows <paramref name="resource"/>, pretty-printed when <paramref name="prettyPrintXml"/> is set (the
    /// PrettyPrintXml setting) and the text has a pretty-printed form.
    /// </summary>
    public void LoadResource(TextResource resource, bool prettyPrintXml)
    {
        ArgumentNullException.ThrowIfNull(resource);
        _resource = resource;
        ReadStoredText();
        HasBom = resource.HasBom;
        ShowView(prettyPrintXml);
        IsModified = false;
        UpdateStats();
    }

    private void ReadStoredText()
    {
        _storedText = _resource?.Text ?? string.Empty;
        CanPrettyPrint = XmlLayout.TryPrettyPrint(_storedText, out var pretty);
        _prettyText = CanPrettyPrint ? pretty : null;
    }

    /// <summary>Shows the stored text, pretty-printed if asked and possible. Not an edit.</summary>
    private void ShowView(bool prettyPrinted)
    {
        _switchingView = true;
        try
        {
            IsPrettyPrinted = prettyPrinted && _prettyText != null;
            _shownText = IsPrettyPrinted ? _prettyText! : _storedText;
            Text = _shownText;
        }
        finally
        {
            _switchingView = false;
        }
    }

    partial void OnIsPrettyPrintedChanged(bool value)
    {
        if (_switchingView) return;
        if (!CanTogglePrettyPrint)
        {
            // Nothing to switch to, or unapplied edits the switch would replace: keep the current view.
            _switchingView = true;
            try { IsPrettyPrinted = !value; }
            finally { _switchingView = false; }
            return;
        }
        ShowView(value);
    }

    partial void OnIsModifiedChanged(bool value)
    {
        if (value)
        {
            ContentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnHasBomChanged(bool value)
    {
        if (_resource != null && value != _resource.HasBom)
        {
            IsModified = true;
        }
    }

    private void UpdateStats()
    {
        // Count lines properly handling both LF and CRLF
        LineCount = string.IsNullOrEmpty(Text) ? 0 : Text.Replace("\r\n", "\n").Split('\n').Length;
        CharacterCount = Text.Length;
        IsXml = Text.TrimStart().StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
             || Text.TrimStart().StartsWith('<');

        if (_resource != null && !_switchingView && !string.Equals(Text, _shownText, StringComparison.Ordinal))
        {
            IsModified = true;
        }
    }

    [RelayCommand]
    private void ApplyChanges()
    {
        // Nothing edited: write nothing, so the stored bytes stay exactly as they were.
        if (_resource == null || !IsModified) return;

        var text = Text;
        // Stored in single-line form: write it back that way (only layout whitespace between markup is removed).
        if (_prettyText != null && XmlLayout.TryCollapse(text, out var collapsed))
        {
            text = collapsed;
        }

        _resource.Text = text;
        _resource.HasBom = HasBom;

        // Keep what the user typed on screen; it is now the text without edits.
        ReadStoredText();
        _switchingView = true;
        try
        {
            if (IsPrettyPrinted && _prettyText == null) IsPrettyPrinted = false;
            _shownText = Text;
        }
        finally
        {
            _switchingView = false;
        }
        IsModified = false;
    }

    [RelayCommand]
    private void RevertChanges()
    {
        if (_resource == null) return;

        HasBom = _resource.HasBom;
        ShowView(IsPrettyPrinted);
        IsModified = false;
        UpdateStats();
    }

    /// <inheritdoc />
    /// <remarks>Applies any pending (un-applied) editor text before serializing.</remarks>
    public ReadOnlyMemory<byte> GetData()
    {
        if (_resource == null) return ReadOnlyMemory<byte>.Empty;
        if (IsModified)
        {
            ApplyChanges();
        }
        return _resource.Data;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        PropertyChanged -= _propertyChangedHandler;
        GC.SuppressFinalize(this);
    }
}
