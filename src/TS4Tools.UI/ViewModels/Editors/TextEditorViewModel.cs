using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors;

/// <remarks>
/// <para>Change tracking source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705
/// (resource_ResourceChanged). The editor buffer is only applied to the wrapper on
/// Apply, so becoming modified raises <see cref="ContentChanged"/> and
/// <see cref="GetData"/> flushes the pending buffer before serializing. Apply and Revert end the edits of the buffer
/// and raise <see cref="PendingEditsEnded"/> (issue #252, see <see cref="IBufferedEditorViewModel"/>).</para>
/// <para>XML pretty print (issue #125) is a TS4Tools addition: s4pe shows the text verbatim
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl). It is a view only: showing
/// or switching it is not an edit and writes nothing. The pretty text is computed only when that view is shown, and a
/// document <see cref="XmlLayout.TryPrettyPrint(string, out string)"/> refuses is shown as stored with the toggle disabled. An edit made
/// in the pretty view is collapsed back to the single-line form on Apply (<see cref="XmlLayout.TryCollapse(string, out string)"/>), or
/// written as typed if it is no longer well-formed XML; an edit made in the as-stored view is written as typed. After
/// Apply the editor shows the newly stored text, pretty-printed again in the pretty view.</para>
/// <para>The editor says why: <see cref="PrettyPrintUnavailableReason"/> (in the toggle's tooltip) is the formatter's
/// reason for showing a text as stored, and <see cref="MalformedWarning"/> is shown while an edit in the pretty view
/// cannot be collapsed, before Apply or Commit stores it as typed.</para>
/// </remarks>
public partial class TextEditorViewModel : ViewModelBase, IBufferedEditorViewModel, IDisposable
{
    /// <inheritdoc />
    public event EventHandler? ContentChanged;

    /// <inheritdoc />
    public event EventHandler? PendingEditsEnded;

    /// <inheritdoc />
    public bool HasPendingEdits => IsModified;

    private bool _disposed;
    private TextResource? _resource;
    private readonly PropertyChangedEventHandler _propertyChangedHandler;

    // The resource text as last loaded or applied; its pretty form once computed (null when not yet computed or
    // when it has none); and the text the editor showed for it: an edit is a difference from that text.
    private string _storedText = string.Empty;
    private string? _prettyText;
    private bool _prettyComputed;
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
    [NotifyPropertyChangedFor(nameof(PrettyPrintToolTip))]
    private bool _isModified;

    /// <summary>Whether the XML is shown pretty-printed.</summary>
    [ObservableProperty]
    private bool _isPrettyPrinted;

    /// <summary>
    /// Whether the stored text may have a pretty-printed view: true until the pretty text has been computed and
    /// found missing (the document is not single-line XML, is too large, or would not change).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTogglePrettyPrint))]
    private bool _canPrettyPrint;

    /// <summary>Whether the view can be switched now: switching while edits are unapplied would replace them.</summary>
    public bool CanTogglePrettyPrint => CanPrettyPrint && !IsModified;

    /// <summary>
    /// Why the stored text has no pretty-printed view (a sentence for the user); null when it has one or that is not
    /// known yet.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrettyPrintToolTip))]
    private string? _prettyPrintUnavailableReason;

    /// <summary>The tooltip of the pretty-print toggle: what it does and, when it is disabled, why.</summary>
    public string PrettyPrintToolTip
    {
        get
        {
            const string what = "Show the XML indented, one element per line. Viewing it never changes the stored "
                + "bytes; an edit made in this view is written back in single-line form (as typed if it leaves the "
                + "XML malformed).";
            if (PrettyPrintUnavailableReason is { } reason) return $"{what}\n\n{reason}";
            return IsModified ? $"{what}\n\nUnavailable while edits are not applied." : what;
        }
    }

    /// <summary>
    /// Shown while the text edited in the pretty view cannot be collapsed to the single-line form (it is not
    /// well-formed XML): what is wrong, and that Apply or Commit will store the text as typed. Null otherwise.
    /// </summary>
    [ObservableProperty]
    private string? _malformedWarning;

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
        SetStoredText(resource.Text);
        HasBom = resource.HasBom;
        ShowView(prettyPrintXml);
        IsModified = false;
        UpdateStats();
    }

    /// <summary>Records the stored text; its pretty form is computed when first needed.</summary>
    private void SetStoredText(string text)
    {
        _storedText = text;
        _prettyText = null;
        _prettyComputed = false;
        PrettyPrintUnavailableReason = null;
        // Cheap guess for the toggle; settled by EnsurePrettyText. A text the guess rules out is refused at once
        // (too long, or no markup at its start), so its reason costs nothing to get now.
        CanPrettyPrint = text.Length <= XmlLayout.MaxInputLength && text.AsSpan().TrimStart().StartsWith("<");
        if (!CanPrettyPrint) EnsurePrettyText();
    }

    /// <summary>
    /// Reads the resource again: the property grid edits the same wrapper, so its text and BOM may have changed
    /// since this editor loaded or applied them. A computed pretty form is kept when the text is unchanged.
    /// </summary>
    private void SyncStoredText()
    {
        if (_resource == null) return;
        HasBom = _resource.HasBom;
        if (!string.Equals(_resource.Text, _storedText, StringComparison.Ordinal))
        {
            SetStoredText(_resource.Text);
        }
    }

    /// <summary>Computes the pretty text of the stored text once; false when it has none.</summary>
    private bool EnsurePrettyText()
    {
        if (!_prettyComputed)
        {
            _prettyComputed = true;
            if (XmlLayout.TryPrettyPrint(_storedText, out var pretty, out var problem))
            {
                _prettyText = pretty;
            }
            else
            {
                PrettyPrintUnavailableReason = $"Not pretty-printed: {problem.Message}.";
            }
            CanPrettyPrint = _prettyText != null;
        }
        return _prettyText != null;
    }

    /// <summary>Shows the stored text, pretty-printed if asked and possible. Not an edit.</summary>
    private void ShowView(bool prettyPrinted)
    {
        _switchingView = true;
        try
        {
            IsPrettyPrinted = prettyPrinted && EnsurePrettyText();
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
        // Unapplied edits the switch would replace: keep the current view.
        if (IsModified)
        {
            _switchingView = true;
            try { IsPrettyPrinted = !value; }
            finally { _switchingView = false; }
            return;
        }
        // The switch shows the resource's current text (see SyncStoredText); with nothing to switch to, ShowView
        // shows it as stored.
        SyncStoredText();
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
        // A line ends at each LF (alone or in a CRLF). Counted without copying the text: this runs on every
        // keystroke, and a pretty-printed document has many lines.
        LineCount = string.IsNullOrEmpty(Text) ? 0 : Text.AsSpan().Count('\n') + 1;
        CharacterCount = Text.Length;
        IsXml = Text.AsSpan().TrimStart().StartsWith("<");

        var edited = _resource != null && !_switchingView && !string.Equals(Text, _shownText, StringComparison.Ordinal);
        if (edited)
        {
            IsModified = true;
        }

        // Warn before Apply or Commit: an edit in the pretty view that cannot be collapsed is stored as typed.
        MalformedWarning = edited && IsPrettyPrinted && !XmlLayout.CanCollapse(Text, out var problem)
            ? $"This edit cannot be written back in single-line form: {problem.Message}. "
                + "Apply or Commit will store the text as typed, with this view's line breaks and indentation."
            : null;
    }

    [RelayCommand]
    private void ApplyChanges()
    {
        // Nothing edited: write nothing, so the stored bytes stay exactly as they were.
        if (_resource == null || !IsModified) return;

        WriteBufferToResource();

        // The buffer holds no edits now. If the write changed the wrapper, the wrapper reported that itself before
        // this line. If it did not (the text and the BOM were the wrapper's already: a character typed and deleted,
        // or only layout whitespace in the pretty view), nothing reported anything, and without this signal the
        // main window would keep a change that no longer exists (issue #252).
        RaisePendingEditsEnded();
    }

    /// <summary>
    /// Raises <see cref="PendingEditsEnded"/>, but not when a handler of an earlier change signal of the same action
    /// edited the buffer again: the signal is only for a buffer with no edits (<see cref="IBufferedEditorViewModel"/>
    /// rule 3).
    /// </summary>
    private void RaisePendingEditsEnded()
    {
        if (!IsModified) PendingEditsEnded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Writes the edited text and BOM into the resource and shows what is stored then. The wrapper raises its
    /// change signal only for a value that differs from its own.
    /// </summary>
    private void WriteBufferToResource()
    {
        if (_resource == null) return;

        var text = Text;
        // Edited in the pretty view: write it back in single-line form (only layout whitespace is removed). Text
        // that is no longer well-formed cannot be collapsed safely and is written as typed.
        if (IsPrettyPrinted && XmlLayout.TryCollapse(text, out var collapsed))
        {
            text = collapsed;
        }

        _resource.Text = text;
        _resource.HasBom = HasBom;

        // Show what is now stored: pretty-printed again in the pretty view (or as stored if it has no pretty form).
        SetStoredText(_resource.Text);
        ShowView(IsPrettyPrinted);
        IsModified = false;
        UpdateStats();
    }

    [RelayCommand]
    private void RevertChanges()
    {
        if (_resource == null) return;

        var hadEdits = IsModified;
        SyncStoredText();
        ShowView(IsPrettyPrinted);
        IsModified = false;
        UpdateStats();

        // The editor shows the wrapper's text and BOM again, and nothing was written into the wrapper: the main
        // window decides whether the resource still has uncommitted changes (issue #252).
        if (hadEdits) RaisePendingEditsEnded();
    }

    /// <inheritdoc />
    /// <remarks>
    /// Applies any pending (un-applied) editor text before serializing. It does not raise
    /// <see cref="PendingEditsEnded"/>: the caller commits the returned data, and the commit ends the changes.
    /// </remarks>
    public ReadOnlyMemory<byte> GetData()
    {
        if (_resource == null) return ReadOnlyMemory<byte>.Empty;
        if (IsModified)
        {
            WriteBufferToResource();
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
