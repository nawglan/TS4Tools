// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: legacy shows a state machine as text and has no edit session, no undo and
// no link from a state machine to the tuning that names it.

using TS4Tools.Wrappers;

namespace TS4Tools.UI.Services;

/// <summary>What an edit did, for the status line. Ok is false for an edit that the library refused.</summary>
public sealed record AsmEditOutcome(bool Ok, string Message);

/// <summary>One document with the tuning that names it, an undo history, and the errors that it had when it was opened.</summary>
public sealed class AsmEditSession
{
    /// <summary>The number of steps that undo keeps.</summary>
    public const int MaxSteps = 100;

    private readonly List<Snapshot> _undo = [];
    private readonly List<Snapshot> _redo = [];
    private readonly byte[] _openDocument;
    private byte[][] _openTuning = [];

    // Two baselines. The saved one (for IsModified) moves on each save; the package one (what the open package holds)
    // moves only on a save into the open package. A save as override moves the saved one only.
    private byte[] _savedDocument;
    private byte[][] _savedTuning = [];
    private byte[] _packageDocument;
    private byte[][] _packageTuning = [];
    private (string Source, ResourceKey? Key)[] _tuningIdentity = [];

    /// <summary>Opens a document. <paramref name="tuning"/> keeps only the files that name <paramref name="instance"/>.</summary>
    public AsmEditSession(ReadOnlyMemory<byte> documentBytes, ulong? instance, IReadOnlyList<AsmTuningFile>? tuning = null)
    {
        Instance = instance;
        Document = AsmDocument.Parse(documentBytes);
        _openDocument = Document.ToBytes();
        _savedDocument = _openDocument;
        _packageDocument = _openDocument;
        Tuning = [];
        if (tuning is not null)
        {
            Adopt(tuning);
            TuningRead = true;
        }
    }

    /// <summary>The document. A new object after <see cref="Undo"/>, <see cref="Redo"/> and a refused edit.</summary>
    public AsmDocument Document { get; private set; }

    /// <summary>The instance of the state machine, when it is known.</summary>
    public ulong? Instance { get; }

    /// <summary>Only the files that name this state machine.</summary>
    public IReadOnlyList<AsmTuningFile> Tuning { get; private set; }

    /// <summary>False until <see cref="SetTuning"/> (or a constructor call with tuning).</summary>
    public bool TuningRead { get; private set; }

    /// <summary>True when an undo step exists.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>True when a redo step exists.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>True when the bytes differ from the bytes at open or at the last <see cref="MarkSaved(AsmSaveBytes, bool)"/> of either kind.</summary>
    public bool IsModified => !DocumentBytes().AsSpan().SequenceEqual(_savedDocument) || TuningThatDiffers(_savedTuning).Count > 0;

    /// <summary>
    /// True when the document or the tuning differs from what the open package holds: the bytes at open or at the last
    /// <see cref="MarkSaved(AsmSaveBytes, bool)"/> into the package. A save as override does not change it.
    /// </summary>
    public bool DiffersFromPackage => !DocumentBytes().AsSpan().SequenceEqual(_packageDocument) || ChangedTuning().Count > 0;

    /// <summary>Raised after <see cref="Apply"/>, <see cref="Undo"/>, <see cref="Redo"/>, <see cref="SetTuning"/> and <see cref="MarkSaved(AsmSaveBytes, bool)"/>.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Stores the bytes, runs the edit, and on an <see cref="AsmEditException"/> restores the stored bytes. The edit
    /// returns the status text and gets the tuning to change it (a rename).
    /// </summary>
    /// <returns>Ok with the text of the edit, or not Ok with the message of the library.</returns>
    public AsmEditOutcome Apply(Func<AsmDocument, IReadOnlyList<AsmTuningFile>, string> edit)
    {
        ArgumentNullException.ThrowIfNull(edit);
        var before = Capture();
        AsmEditOutcome outcome;
        Snapshot after;
        try
        {
            outcome = new AsmEditOutcome(true, edit(Document, Tuning));
            // Inside the try: an edit whose bytes cannot be stored is taken back too, or it would have no undo step.
            after = Capture();
        }
        catch (AsmEditException ex)
        {
            Restore(before);
            RaiseChanged();
            return new AsmEditOutcome(false, ErrorText.Of(ex));
        }
        catch
        {
            Restore(before);
            RaiseChanged();
            throw;
        }

        if (!after.SameAs(before))
        {
            _undo.Add(before);
            if (_undo.Count > MaxSteps)
                _undo.RemoveAt(0);
            _redo.Clear();
        }
        RaiseChanged();
        return outcome;
    }

    /// <summary>Goes back one step. Does nothing without one.</summary>
    public void Undo()
    {
        if (_undo.Count == 0)
            return;
        _redo.Add(Capture());
        Restore(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        RaiseChanged();
    }

    /// <summary>Goes forward one step. Does nothing without one.</summary>
    public void Redo()
    {
        if (_redo.Count == 0)
            return;
        _undo.Add(Capture());
        Restore(_redo[^1]);
        _redo.RemoveAt(_redo.Count - 1);
        RaiseChanged();
    }

    /// <summary>The background read of the tuning ended. Allowed one time.</summary>
    /// <exception cref="InvalidOperationException">The tuning was set before.</exception>
    public void SetTuning(IReadOnlyList<AsmTuningFile> tuning)
    {
        ArgumentNullException.ThrowIfNull(tuning);
        if (TuningRead)
            throw new InvalidOperationException("The tuning was read already.");
        Adopt(tuning);
        TuningRead = true;
        // No edit touched the tuning before this call, so each step before it holds the bytes that were read.
        var bytes = _openTuning;
        for (int i = 0; i < _undo.Count; i++)
            _undo[i] = _undo[i] with { Tuning = bytes };
        for (int i = 0; i < _redo.Count; i++)
            _redo[i] = _redo[i] with { Tuning = bytes };
        RaiseChanged();
    }

    /// <summary>The findings of the checker for the document, with ASM071 and ASM072 of the tuning.</summary>
    public IReadOnlyList<AsmIssue> Validate(Func<string, bool>? clipExists) => Validate(Document, Tuning, clipExists);

    /// <summary>The errors (rule and message) that the document has now and did not have when it was opened.</summary>
    public IReadOnlyList<string> NewErrors(Func<string, bool>? clipExists)
    {
        var tuning = _openTuning.Select((b, i) => ReadTuning(i, b)).ToList();
        var atOpen = Validate(AsmDocument.Parse(_openDocument), tuning, clipExists)
            .Where(i => i.Severity == AsmSeverity.Error)
            .Select(Describe)
            .ToHashSet(StringComparer.Ordinal);
        return Validate(clipExists)
            .Where(i => i.Severity == AsmSeverity.Error)
            .Select(Describe)
            .Where(e => !atOpen.Contains(e))
            .ToList();
    }

    /// <summary>The bytes of the document: what <see cref="AsmDocument.ToBytes"/> gives.</summary>
    public byte[] DocumentBytes() => Document.ToBytes();

    /// <summary>
    /// The tuning with a key whose bytes differ from what the open package holds: the bytes at open or at the last
    /// <see cref="MarkSaved(AsmSaveBytes, bool)"/> into the package. A save into the open package writes these.
    /// </summary>
    public IReadOnlyList<(ResourceKey Key, byte[] Data)> ChangedTuning() => TuningThatDiffers(_packageTuning);

    /// <summary>
    /// The tuning that a save as override writes: each one with a key whose bytes differ from the bytes at open or from
    /// what the open package holds. So the override package agrees with its own document whatever the package holds,
    /// also after an undo that follows a save into the package.
    /// </summary>
    public IReadOnlyList<(ResourceKey Key, byte[] Data)> TuningForOverride() => TuningThatDiffers(_openTuning, _packageTuning);

    /// <summary>
    /// The bytes that a save is about to write: the document and each tuning file as they are now. A save takes them
    /// before its first await and gives them to <see cref="MarkSaved(AsmSaveBytes, bool)"/> when it ends, so that the
    /// baselines get the bytes that were written and not bytes of a later moment. The editor also refuses each edit
    /// while a save runs, so this is a second safeguard: it holds also for a save that does not go through the editor.
    /// </summary>
    public AsmSaveBytes CaptureForSave() => new(DocumentBytes(), Tuning.Select(t => t.ToBytes()).ToArray(), _tuningIdentity);

    /// <summary>
    /// For tests: makes the current bytes the saved ones. A save has awaits, and an edit during them would be marked
    /// as saved, so a save takes its bytes first and calls <see cref="MarkSaved(AsmSaveBytes, bool)"/>.
    /// </summary>
    internal void MarkSaved(bool intoPackage) => MarkSaved(CaptureForSave(), intoPackage);

    /// <summary>Makes the bytes that a save wrote the saved ones.</summary>
    /// <param name="written">What <see cref="CaptureForSave"/> gave before the save.</param>
    /// <param name="intoPackage">
    /// True for a save into the open package, which also makes them what the package holds. False for a save as
    /// override.
    /// </param>
    public void MarkSaved(AsmSaveBytes written, bool intoPackage)
    {
        ArgumentNullException.ThrowIfNull(written);
        _savedDocument = written.Document;
        // The tuning was read during the save (SetTuning): the save wrote none of it, and no edit touched it before
        // that read, so the bytes that were read are the saved ones.
        _savedTuning = ReferenceEquals(written.TuningIdentity, _tuningIdentity) ? written.Tuning : _openTuning;
        if (intoPackage)
        {
            _packageDocument = _savedDocument;
            _packageTuning = _savedTuning;
        }
        RaiseChanged();
    }

    /// <summary>The tuning with a key whose bytes differ from those of at least one of the baselines.</summary>
    private List<(ResourceKey Key, byte[] Data)> TuningThatDiffers(params byte[][][] baselines)
    {
        var changed = new List<(ResourceKey, byte[])>();
        for (int i = 0; i < Tuning.Count; i++)
        {
            if (Tuning[i].Key is not { } key)
                continue;
            byte[] data = Tuning[i].ToBytes();
            if (baselines.Any(b => !data.AsSpan().SequenceEqual(b[i])))
                changed.Add((key, data));
        }
        return changed;
    }

    private List<AsmIssue> Validate(AsmDocument document, IReadOnlyList<AsmTuningFile> tuning, Func<string, bool>? clipExists)
    {
        var issues = AsmValidator.Validate(document, new AsmValidationOptions { Instance = Instance, ClipExists = clipExists }).ToList();
        if (Instance is { } instance)
        {
            foreach (var file in tuning)
                issues.AddRange(file.Validate(document, instance));
        }
        return issues;
    }

    private static string Describe(AsmIssue issue) => issue.Rule + ": " + issue.Message;

    private void Adopt(IReadOnlyList<AsmTuningFile> tuning)
    {
        var own = Instance is { } instance ? tuning.Where(t => t.ReferencesTo(instance).Count > 0).ToList() : [];
        Tuning = own;
        _tuningIdentity = own.Select(t => (t.Source, t.Key)).ToArray();
        _openTuning = own.Select(t => t.ToBytes()).ToArray();
        _savedTuning = _openTuning;
        _packageTuning = _openTuning;
    }

    private Snapshot Capture() => new(DocumentBytes(), Tuning.Select(t => t.ToBytes()).ToArray());

    private void Restore(Snapshot snapshot)
    {
        Document = AsmDocument.Parse(snapshot.Document);
        Tuning = snapshot.Tuning.Select((b, i) => ReadTuning(i, b)).ToList();
    }

    private AsmTuningFile ReadTuning(int index, byte[] bytes) =>
        AsmTuningFile.TryRead(_tuningIdentity[index].Source, _tuningIdentity[index].Key, bytes)
        ?? throw new InvalidOperationException($"The tuning file '{_tuningIdentity[index].Source}' no longer names a state machine.");

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private sealed record Snapshot(byte[] Document, byte[][] Tuning)
    {
        public bool SameAs(Snapshot other) =>
            Document.AsSpan().SequenceEqual(other.Document)
            && Tuning.Length == other.Tuning.Length
            && Tuning.Zip(other.Tuning).All(p => p.First.AsSpan().SequenceEqual(p.Second));
    }
}

/// <summary>The bytes of one save (<see cref="AsmEditSession.CaptureForSave"/>).</summary>
public sealed class AsmSaveBytes
{
    internal AsmSaveBytes(byte[] document, byte[][] tuning, object tuningIdentity)
    {
        Document = document;
        Tuning = tuning;
        TuningIdentity = tuningIdentity;
    }

    /// <summary>The bytes of the document.</summary>
    public byte[] Document { get; }

    internal byte[][] Tuning { get; }

    internal object TuningIdentity { get; }
}
