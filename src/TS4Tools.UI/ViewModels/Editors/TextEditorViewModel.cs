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
/// <para>A planned difference from legacy (issue #254): <see cref="IsModified"/> is true only while the text or the BOM
/// differs from what the editor shows for the wrapper. That is the wrapper of now: the editor follows each change of
/// the wrapper that it did not make itself (issue #258, see <see cref="OnResourceChanged"/>). An edit that the user
/// undoes by hand (a character typed and deleted, the BOM toggled and toggled back) ends the edits of the buffer and
/// raises <see cref="PendingEditsEnded"/>, as a Revert does. Legacy has no counterpart: its text control is read-only, and its dirty flag is cleared only by a
/// load or a commit (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 700-705, 2669 and 3071). Kept set, the flag
/// would enable Commit and make the next command ask "Commit changes to ...?" about data that is the stored data, and
/// a Commit there would mark the package changed.</para>
/// <para>XML pretty print (issue #125) is a TS4Tools addition: s4pe shows the text verbatim
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl). It is a view only: showing
/// or switching it is not an edit and writes nothing. The pretty text is computed only when that view is shown, and a
/// document <see cref="XmlLayout.TryPrettyPrint(string, out string)"/> refuses is shown as stored with the toggle disabled. An edit made
/// in the pretty view is collapsed back to the single-line form on Apply (<see cref="XmlLayout.TryCollapse(string, out string)"/>), or
/// written as typed if it is no longer well-formed XML; an edit made in the as-stored view is written as typed. After
/// Apply the editor shows the newly stored text, pretty-printed again in the pretty view. While an edit typed in the
/// pretty view lasts, the view stays pretty even after the grid wrote a text with no pretty form, and Apply collapses
/// that edit. As soon as the text holds no edit, the view goes back to as stored (<see cref="UpdateStats"/>).</para>
/// <para>The editor says why: <see cref="PrettyPrintUnavailableReason"/> (in the toggle's tooltip) is the formatter's
/// reason for showing a text as stored, and <see cref="MalformedWarning"/> is shown while an edit in the pretty view
/// cannot be collapsed, before Apply or Commit stores it as typed.</para>
/// <para>A planned difference from legacy (issue #258): the property grid edits the same wrapper, and the editor
/// follows those edits (<see cref="OnResourceChanged"/>). A field that the user did not edit in the editor (the text,
/// the BOM) shows the new value. A text that the user edited stays as typed, and <see cref="OutsideChangeWarning"/>
/// says that Apply or Commit writes it over the change. A text typed in the pretty view keeps that view, also when the
/// new text has no pretty form: Apply collapses the typed text, and the view goes back to as stored as soon as the text
/// holds no edit. A change of the grid that makes the buffer equal to the wrapper
/// ends the edits of the buffer with no <see cref="PendingEditsEnded"/>: the wrapper reports the write itself. Legacy has no such case: its text control is read-only
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl), so only the grid edits a
/// text. Before this, the editor kept its old copy, and an Apply or a Commit wrote it over the edit of the grid with no
/// message.</para>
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
    private readonly EventHandler _resourceChangedHandler;

    // Set while the editor writes its buffer into the wrapper (WriteBufferToResource): the change signals of the wrapper
    // that the write raises are the editor's own, not a change from outside (OnResourceChanged).
    private bool _writingResource;

    // The text of the wrapper (as loaded, applied, or changed from outside, see OnResourceChanged); its pretty form once
    // computed (null when not yet computed or when it has none); and the text that the editor shows for it: an edit is a
    // difference from that text.
    private string _storedText = string.Empty;
    private string? _prettyText;
    private bool _prettyComputed;
    private string _shownText = string.Empty;
    private bool _switchingView;

    // Set while the editor takes the BOM flag from the wrapper (a load, a Revert, a switch of the view): that is not an
    // edit of the user, so it neither starts nor ends the edits of the buffer. Only OnHasBomChanged tests it: ReadBom
    // changes no other bound property, so no other change handler runs while it is set.
    private bool _readingBom;

    // The BOM flag of the wrapper, as the editor shows it: read at a load, a Revert, a switch of the view and a change
    // of the wrapper from outside (OnResourceChanged), and written by an Apply. An edit of the BOM is a difference from
    // it, as an edit of the text is a difference from _shownText.
    private bool _shownBom;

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

    /// <summary>
    /// Shown while the text in the editor holds an edit and the property grid changed the text of the wrapper after the
    /// edit started (issue #258): Apply or Commit writes the editor's text over that change, and Revert shows it. Null
    /// otherwise.
    /// </summary>
    [ObservableProperty]
    private string? _outsideChangeWarning;

    private const string OutsideTextChangeWarning =
        "The property grid changed this text after your edit started. Apply or Commit writes the text in this editor "
        + "over that change. Revert shows the changed text.";

    public TextEditorViewModel()
    {
        _propertyChangedHandler = (_, e) =>
        {
            // A change of the text by the user. Only an edit of the user ends the edits of the buffer with the end
            // signal (see UpdateModified).
            if (e.PropertyName == nameof(Text) && UpdateStats())
            {
                RaisePendingEditsEnded();
            }
        };
        PropertyChanged += _propertyChangedHandler;
        _resourceChangedHandler = OnResourceChanged;
    }

    /// <summary>Shows <paramref name="resource"/> as stored.</summary>
    public void LoadResource(TextResource resource) => LoadResource(resource, prettyPrintXml: false);

    /// <summary>
    /// Shows <paramref name="resource"/>, pretty-printed when <paramref name="prettyPrintXml"/> is set (the
    /// PrettyPrintXml setting) and the text has a pretty-printed form.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The data of <paramref name="resource"/> is not text (<see cref="TextResource.CanSetText"/> is false). The
    /// wrapper refuses each edit of it, so the editor could not write what it shows.
    /// <see cref="Services.ResourceViewerFactory"/> shows such a resource as hex.
    /// </exception>
    public void LoadResource(TextResource resource, bool prettyPrintXml)
    {
        ArgumentNullException.ThrowIfNull(resource);
        if (!resource.CanSetText)
            throw new ArgumentException("The data of the resource is not text, so the text editor cannot edit it.", nameof(resource));
        if (_resource != null) _resource.Changed -= _resourceChangedHandler;
        _resource = resource;
        resource.Changed += _resourceChangedHandler;
        SetStoredText(resource.Text);
        ReadBom();
        ShowView(prettyPrintXml);
        IsModified = false;
        _ = UpdateStats();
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
    /// Reads the resource again. The editor follows each change of the wrapper (<see cref="OnResourceChanged"/>), so
    /// after a load this changes nothing unless the wrapper changed with no report. A computed pretty form is kept when
    /// the text is unchanged.
    /// </summary>
    private void SyncStoredText()
    {
        if (_resource == null) return;
        ReadBom();
        if (!string.Equals(_resource.Text, _storedText, StringComparison.Ordinal))
        {
            SetStoredText(_resource.Text);
        }
    }

    /// <summary>Shows the wrapper's BOM flag, and records it as shown. Not an edit (see <see cref="_readingBom"/>).</summary>
    private void ReadBom()
    {
        _readingBom = true;
        try
        {
            _shownBom = _resource?.HasBom ?? false;
            HasBom = _shownBom;
        }
        finally { _readingBom = false; }
    }

    /// <summary>
    /// The wrapper changed. A change that the editor made itself (<see cref="_writingResource"/>) is not handled here.
    /// Any other change comes from outside the editor: the property grid, which edits the same wrapper. Each field is
    /// handled on its own:
    /// <list type="bullet">
    /// <item>The BOM: the editor takes the wrapper's flag as the shown flag. If the user did not toggle the BOM, the
    /// check box shows the new flag. If the user toggled it, the check box already holds the new flag (the flag has two
    /// values), so the BOM is no longer an edit.</item>
    /// <item>The text, when the user did not edit it: the editor shows the new text (pretty-printed in the pretty
    /// view, if it has a pretty form).</item>
    /// <item>The text, when the user edited it: the typed text stays, so that no typed text is dropped with no
    /// question. The shown text becomes the new text of the wrapper, so that the buffer is compared with what the
    /// wrapper holds now: an undo by hand back to the old text keeps the edits (Apply stays possible), and a buffer
    /// that equals the new text holds no edit. While the edit lasts, <see cref="OutsideChangeWarning"/> says that
    /// Apply or Commit writes the typed text over the change.</item>
    /// </list>
    /// To show the wrapper is not an edit of the user: it raises no <see cref="ContentChanged"/>. If the change makes
    /// the buffer equal to the wrapper (the grid wrote what the user typed, or the BOM that the user chose), the edits
    /// of the buffer end with no <see cref="PendingEditsEnded"/>.
    /// </summary>
    /// <remarks>
    /// <para>A planned difference from legacy (issue #258): legacy has no editor that holds a text while the grid
    /// changes it. Its text control is read-only (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines
    /// 474-534, TextControl), so only the grid edits a text.</para>
    /// <para>Why the end is silent. The change is a write into the wrapper, and the wrapper reports it itself: the main
    /// window takes that report as an edit (its handler of the wrapper's Changed signal), and the grid reports its edit
    /// after the write too (PropertyValueChanged). The main window reads <see cref="HasPendingEdits"/> itself when it
    /// needs it. So the resource stays changed, as after every edit in the grid, and the next prompt path compares the
    /// data (MainWindowViewModel.EndChangeIfNothingToCommit). A <see cref="PendingEditsEnded"/> here gave nothing more.
    /// It made the result depend on the order of the handlers of the wrapper's Changed signal, which no code enforces
    /// (the editor subscribes in <see cref="LoadResource(TextResource, bool)"/>, before the main window subscribes in
    /// SetResourceEditState). With the editor first, the main window compared the data before it knew of the write,
    /// and the resource went changed, not changed, changed within one write of the grid. TextEditorGridChangeCommitTests
    /// tests both orders.</para>
    /// </remarks>
    private void OnResourceChanged(object? sender, EventArgs e)
    {
        if (_writingResource || _resource == null || !ReferenceEquals(sender, _resource)) return;

        // Rule for this method: change Text only through ShowView and HasBom only through ReadBom. Their guards
        // (_switchingView, _readingBom) keep such a change from counting as an edit of the user, which would start
        // edits or raise PendingEditsEnded.
        if (_resource.HasBom != _shownBom) ReadBom();

        var text = _resource.Text;
        if (!string.Equals(text, _storedText, StringComparison.Ordinal))
        {
            var textEdited = IsTextEdited();
            SetStoredText(text);
            if (textEdited)
            {
                // Keep the typed text and the view it was typed in: Apply collapses an edit made in the pretty view.
                // That holds also when the new text has no pretty form: the shown text is then the text as stored,
                // and the view goes back to as stored as soon as the text holds no edit (UpdateStats).
                _shownText = IsPrettyPrinted && EnsurePrettyText() ? _prettyText! : _storedText;
                OutsideChangeWarning = OutsideTextChangeWarning;
            }
            else
            {
                ShowView(IsPrettyPrinted);
            }
        }

        // Ends the edits (and the warning) if the buffer equals the wrapper now. The result is not used: this end
        // raises no end signal (see the remarks of OnResourceChanged). It starts none: a field that held no edit shows
        // the wrapper.
        _ = UpdateStats();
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
        // A toggle by the user. Only an edit of the user ends the edits of the buffer with the end signal.
        if (!_readingBom && UpdateModified(IsTextEdited())) RaisePendingEditsEnded();
    }

    /// <summary>Whether the text differs from the text that the editor showed for the wrapper.</summary>
    private bool IsTextEdited() => !string.Equals(Text, _shownText, StringComparison.Ordinal);

    /// <summary>
    /// Follows the buffer: it holds edits while the text or the BOM differs from what the editor showed for the wrapper
    /// (<see cref="_shownText"/>, <see cref="_shownBom"/>). A change made by the editor itself (a load, a view switch,
    /// an Apply, a Revert) is not an edit: those set <see cref="IsModified"/> themselves.
    /// </summary>
    /// <param name="textEdited">The result of <see cref="IsTextEdited"/> for the current text.</param>
    /// <returns>
    /// True when this call ended the edits of the buffer (the buffer equals the wrapper again). It raises no
    /// <see cref="PendingEditsEnded"/> itself. Only the callers that stand for an edit of the user raise it, as after a
    /// Revert, because nothing was written into the wrapper (issue #254): the handler of a change of
    /// <see cref="Text"/>, and <see cref="OnHasBomChanged(bool)"/>. An end because the editor follows a change of the wrapper
    /// from outside (<see cref="OnResourceChanged"/>) stays silent.
    /// </returns>
    /// <remarks>
    /// The caller passes the text compare, so that a keystroke compares the text once, as it did before issue #254: an
    /// ordinal compare that stops at the first difference, and at once for a text of another length.
    /// <para>The end signal is the caller's decision, so that a new call site cannot raise it by default (inside a
    /// write of the grid, for example).</para>
    /// </remarks>
    private bool UpdateModified(bool textEdited)
    {
        if (_resource == null || _switchingView) return false;

        if (textEdited || HasBom != _shownBom)
        {
            // A start of edits raises ContentChanged (OnIsModifiedChanged); more edits raise nothing.
            IsModified = true;
            return false;
        }

        if (!IsModified) return false;
        IsModified = false;
        return true;
    }

    /// <summary>
    /// Updates the counts and the warnings after a change of the text, and follows the buffer with
    /// <see cref="UpdateModified"/>. The pretty view of a stored text with no pretty form lasts only while the text
    /// holds an edit typed in that view (Apply collapses that edit). As soon as the text holds no edit, this shows the
    /// text as stored.
    /// </summary>
    /// <returns>The result of <see cref="UpdateModified"/>: true when this call ended the edits of the buffer.</returns>
    private bool UpdateStats()
    {
        // A line ends at each LF (alone or in a CRLF). Counted without copying the text: this runs on every
        // keystroke, and a pretty-printed document has many lines.
        LineCount = string.IsNullOrEmpty(Text) ? 0 : Text.AsSpan().Count('\n') + 1;
        CharacterCount = Text.Length;
        IsXml = Text.AsSpan().TrimStart().StartsWith("<");

        // The editor sets IsModified itself for its own changes of the text; for an edit of the user it follows the
        // buffer (UpdateModified).
        var textEdited = IsTextEdited();

        // The pretty view stays set while an edit typed in it lasts, also when the grid wrote a text with no pretty
        // form (OnResourceChanged). As soon as the text holds no edit (a BOM edit can still last), show that text as
        // stored: the text is the same, and a later edit is made in the as-stored view, so Apply writes it as typed.
        if (!textEdited && _resource != null && !_switchingView && IsPrettyPrinted && !EnsurePrettyText())
        {
            ShowView(false);
        }

        var edited = _resource != null && !_switchingView && textEdited;
        var ended = UpdateModified(textEdited);

        // The conflict with a change of the grid ends with the edit of the text: an Apply, a Revert, GetData, a load,
        // or a text that equals the wrapper's text again.
        if (!textEdited) OutsideChangeWarning = null;

        // Warn before Apply or Commit: an edit in the pretty view that cannot be collapsed is stored as typed.
        MalformedWarning = edited && IsPrettyPrinted && !XmlLayout.CanCollapse(Text, out var problem)
            ? $"This edit cannot be written back in single-line form: {problem.Message}. "
                + "Apply or Commit will store the text as typed, with this view's line breaks and indentation."
            : null;
        return ended;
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
    /// edited the buffer again: the end signal is only for an empty buffer (see <see cref="IBufferedEditorViewModel"/>).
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

        _writingResource = true;
        try
        {
            _resource.Text = text;
            _resource.HasBom = HasBom;
        }
        finally
        {
            _writingResource = false;
        }
        _shownBom = _resource.HasBom;

        // Show what is now stored: pretty-printed again in the pretty view (or as stored if it has no pretty form).
        SetStoredText(_resource.Text);
        ShowView(IsPrettyPrinted);
        IsModified = false;
        _ = UpdateStats();
    }

    [RelayCommand]
    private void RevertChanges()
    {
        if (_resource == null) return;

        var hadEdits = IsModified;
        SyncStoredText();
        ShowView(IsPrettyPrinted);
        IsModified = false;
        _ = UpdateStats();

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
        if (_resource != null) _resource.Changed -= _resourceChangedHandler;
        GC.SuppressFinalize(this);
    }
}
