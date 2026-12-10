// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// The viewer and editor of a state machine (diagram, inspector of a state, problems, edits) is a TS4Tools addition.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>
/// The state machine viewer: the diagram of one <see cref="AsmDocument"/>, the inspector of the selected state, and
/// the problems of the checker.
/// </summary>
/// <remarks>
/// A view model of the first constructor reads the document and never changes it. A view model of the second
/// constructor edits the document of an <see cref="AsmEditSession"/> (see <c>AsmViewerViewModel.Editing.cs</c>) and
/// builds the view again after each edit, undo and redo. <see cref="SetGameScan"/> updates the clip check when the
/// scan of the game ends.
/// </remarks>
public sealed partial class AsmViewerViewModel : ObservableObject
{
    /// <summary>The most characters of a line in a box. A longer line is cut and ends with "…".</summary>
    public const int MaxLineLength = 40;

    /// <summary>A content tree with at most this many items opens fully. A larger one opens its first level only.</summary>
    public const int FullyOpenLimit = 40;

    public const double MinZoom = 0.25;
    public const double MaxZoom = 4.0;

    /// <summary>The smallest zoom that <see cref="FitZoom"/> sets. A diagram that needs less scrolls.</summary>
    public const double MinFitZoom = 0.5;
    private const double ZoomStep = 1.25;

    // The size of a box comes from fixed numbers, so that no font is needed.
    private const double CharWidth = 7.5;
    private const double LineHeight = 18;
    private const double BoxPaddingX = 24;
    private const double BoxPaddingY = 16;
    private const double MinBoxWidth = 72;

    private const string ClipRule = "ASM041";

    private static readonly FrozenSet<string> SelectorElements =
        new[] { "ParameterSelector", "PostureSelector", "RandomSelector" }.ToFrozenSet(StringComparer.Ordinal);

    // The document of a view-only view model, which has no session.
    private readonly AsmDocument? _viewDocument;
    private readonly AsmEditSession? _session;
    private readonly ulong? _instance;
    private readonly IPreviewClipboard? _clipboard;
    private readonly string _baseTitle;
    private readonly Dictionary<string, AsmState> _states = new(StringComparer.Ordinal);
    private IReadOnlyList<AsmConnection> _connections = [];
    private IReadOnlyList<AsmNodeViewModel> _nodes = [];
    private IReadOnlyList<AsmConnectionViewModel> _connectionLines = [];
    private double _canvasWidth;
    private double _canvasHeight;

    // The full name and all clips of each box, before its problems.
    private readonly Dictionary<AsmNodeViewModel, string> _baseToolTips = [];

    private AsmClipIndex _clips;
    private readonly bool _startedWithGame;
    private AsmGameScan? _gameScan;
    private string _stateHeader = "";
    private string _actorsText = "";
    private IReadOnlyList<string> _connectionsFrom = [];
    private IReadOnlyList<string> _connectionsTo = [];
    private IReadOnlyList<AsmTreeItemViewModel> _tree = [];
    private IReadOnlyList<AsmNamedItemViewModel> _actors = [];
    private IReadOnlyList<AsmNamedItemViewModel> _parameters = [];

    /// <summary>The results of the checker, with the clip check of <see cref="AsmClipIndex"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoProblems))]
    private IReadOnlyList<AsmProblemViewModel> _problems = [];

    /// <summary>Where the clips were checked: in this package and the game, in this package while the scan runs, or in this package only.</summary>
    [ObservableProperty]
    private string _problemsNote = "";

    [ObservableProperty]
    private AsmNodeViewModel? _selectedNode;

    /// <summary>The scale of the diagram, from <see cref="MinZoom"/> to <see cref="MaxZoom"/>.</summary>
    [ObservableProperty]
    private double _zoom = 1.0;

    [ObservableProperty]
    private string _statusText = "";

    /// <summary>Creates the viewer of a state machine.</summary>
    /// <param name="document">The state machine. It is not changed.</param>
    /// <param name="title">The key of the resource, for the window title.</param>
    /// <param name="clips">The clips of the package and, when it was scanned, of the game.</param>
    /// <param name="instance">The instance ID of the resource, for the hash check of the name (ASM060), or null.</param>
    /// <param name="clipboard">The clipboard for Copy as Mermaid, or null when there is none.</param>
    public AsmViewerViewModel(AsmDocument document, string title, AsmClipIndex clips, ulong? instance = null, IPreviewClipboard? clipboard = null)
        : this(null, document ?? throw new ArgumentNullException(nameof(document)), instance, title, clips, NoDialogs.Instance, null, false, clipboard)
    {
    }

    /// <summary>Creates the editor of a state machine.</summary>
    /// <param name="session">The document with its tuning and its undo history.</param>
    /// <param name="title">The key of the resource, for the window title.</param>
    /// <param name="clips">The clips of the package and, when it was scanned, of the game.</param>
    /// <param name="dialogs">
    /// The questions of the editor: the first value of <see cref="Dialogs"/>. Null: none yet (<see cref="HasDialogs"/> is
    /// false), and the window sets its own.
    /// </param>
    /// <param name="saveTarget">Where a save goes, or null when the editor cannot save.</param>
    /// <param name="editable">
    /// False when the main window holds a change of the resource that is not committed: the view model is then for
    /// viewing only, and <see cref="ViewOnlyReason"/> says why.
    /// </param>
    /// <param name="clipboard">The clipboard for Copy as Mermaid, or null when there is none.</param>
    public AsmViewerViewModel(AsmEditSession session, string title, AsmClipIndex clips, IAsmEditorDialogs? dialogs,
        IAsmSaveTarget? saveTarget, bool editable, IPreviewClipboard? clipboard = null)
        : this(session ?? throw new ArgumentNullException(nameof(session)), null, session.Instance, title, clips, dialogs ?? NoDialogs.Instance,
            saveTarget, editable, clipboard)
    {
    }

    private AsmViewerViewModel(AsmEditSession? session, AsmDocument? document, ulong? instance, string title, AsmClipIndex clips,
        IAsmEditorDialogs dialogs, IAsmSaveTarget? saveTarget, bool editable, IPreviewClipboard? clipboard)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(dialogs);
        _session = session;
        _viewDocument = document;
        _clips = clips;
        _instance = instance;
        _clipboard = clipboard;
        _saveTarget = saveTarget;
        Dialogs = dialogs;
        _startedWithGame = clips.GameChecked;
        IsEditable = session is not null && editable;
        ViewOnlyReason = saveTarget is not null && !editable ? "Commit or revert the change in the main window to edit here." : null;
        _baseTitle = $"State machine: {CurrentDocument.Name}  ({title})";

        BuildView();
        if (_session is not null)
        {
            _session.Changed += OnSessionChanged;
            UpdateEditState();
        }
    }

    /// <summary>The document that the view shows: the one of the session, which undo, redo and a refused edit replace.</summary>
    private AsmDocument CurrentDocument => _session?.Document ?? _viewDocument!;

    /// <summary>What the clip check covers: one text for each way that the scan of the game can end.</summary>
    private string ClipCheckNote()
    {
        const string PackageOnly = "Clips are checked in this package only.";
        const string BasePackage = "Data/Client/ClientFullBuild0.package";

        // No scan gave a result: it is running, or the index had the game at the start.
        if (_gameScan is not { } scan)
        {
            return _startedWithGame
                ? "Clips are checked in this package and in the installed game."
                : "Clips are checked in this package. The check of the installed game is running.";
        }

        // A folder is shown without the profile folder of the user, as other paths in the application are.
        string folder = ErrorText.Redact(scan.Folder);
        switch (scan.Status)
        {
            case AsmGameScanStatus.Found:
                if (scan.Folder is null)
                    return "Clips are checked in this package and in the installed game.";
                string notReadable = scan.Skipped > 0 ? $", {AsmGameClipScan.Count(scan.Skipped, "file")} not readable" : "";
                return "Clips are checked in this package and in the installed game. "
                    + $"Game folder: {folder} ({AsmGameClipScan.Count(scan.Packages, "package file")}, {AsmGameClipScan.Count(scan.Clips.Count, "clip")}{notReadable}).";
            case AsmGameScanStatus.NotFound:
                return "The installed game was not found, so clips are checked in this package only. Set the game folder in the settings.";
            case AsmGameScanStatus.NotAGameFolder:
                if (scan.NotFullPath)
                    return $"The game folder of the settings ({folder}) is not a full path, so it is not used. {PackageOnly} Enter the full path of the game folder in the settings (a path that starts with ~ is not a full path).";
                return scan.FromVariable
                    ? $"The folder of the variable TS4TOOLS_GAME_DIR ({folder}) is not the game: it has no {BasePackage}. {PackageOnly} Correct the variable, or set the game folder in the settings."
                    : $"The game folder of the settings ({folder}) is not the game: it has no {BasePackage}. {PackageOnly} Correct the game folder in the settings.";
            case AsmGameScanStatus.Failed:
                // The advice fits the case: no folder is known, files were not readable, or the folder has no clips.
                string where = scan.Folder is null ? "" : $" Game folder: {folder}.";
                string advice = scan.Folder is null
                    ? "Open the viewer again to scan again."
                    : scan.Skipped > 0
                        ? "Make sure that the game folder and its disk are readable, then open the viewer again."
                        : "Make sure that the folder holds the full game, then open the viewer again.";
                return $"The scan of the installed game failed ({scan.Detail}), so clips are checked in this package only.{where} {advice}";
            default:
                throw new UnreachableException($"A scan status without a note: {scan.Status}");
        }
    }

    /// <summary>True when the scan of the game ended, with or without a game. Also true when the index had the game at the start.</summary>
    public bool GameScanEnded => _gameScan is not null || _startedWithGame;

    /// <summary><c>State machine: &lt;name&gt;  (&lt;key&gt;)</c>, with <c> *</c> after it while the document is modified.</summary>
    public string Title => IsModified ? _baseTitle + " *" : _baseTitle;

    /// <summary>
    /// <c>entry</c>, each state in document order, each state that is not declared, and <c>exit</c>. A new list after
    /// each edit.
    /// </summary>
    public IReadOnlyList<AsmNodeViewModel> Nodes
    {
        get => _nodes;
        private set => SetProperty(ref _nodes, value);
    }

    public IReadOnlyList<AsmConnectionViewModel> Connections
    {
        get => _connectionLines;
        private set => SetProperty(ref _connectionLines, value);
    }

    public double CanvasWidth
    {
        get => _canvasWidth;
        private set => SetProperty(ref _canvasWidth, value);
    }

    public double CanvasHeight
    {
        get => _canvasHeight;
        private set => SetProperty(ref _canvasHeight, value);
    }

    public bool HasNoProblems => Problems.Count == 0;

    /// <summary>
    /// <c>State: Wave   type=public skippable=false</c> for a state, the name for <c>entry</c> and <c>exit</c>, or
    /// empty with no selection.
    /// </summary>
    public string StateHeader => _stateHeader;

    /// <summary><c>Actors: x, y</c>: the actors that the controllers of the selected state name.</summary>
    public string ActorsText => _actorsText;

    /// <summary>The states that connect to the selected one.</summary>
    public IReadOnlyList<string> ConnectionsFrom => _connectionsFrom;

    /// <summary>The states that the selected one connects to.</summary>
    public IReadOnlyList<string> ConnectionsTo => _connectionsTo;

    /// <summary>The content tree of the selected state.</summary>
    public IReadOnlyList<AsmTreeItemViewModel> Tree => _tree;

    /// <summary>The actors with their type, in document order. A new list after each edit.</summary>
    public IReadOnlyList<AsmNamedItemViewModel> Actors
    {
        get => _actors;
        private set => SetProperty(ref _actors, value);
    }

    /// <summary>The parameters with their type and labels, in document order. A new list after each edit.</summary>
    public IReadOnlyList<AsmNamedItemViewModel> Parameters
    {
        get => _parameters;
        private set => SetProperty(ref _parameters, value);
    }

    /// <summary>
    /// The scan of the game ended. Updates the clip check: the problems, the marks, the tooltips and
    /// <see cref="ProblemsNote"/>, which says how the scan ended.
    /// </summary>
    public void SetGameScan(AsmGameScan scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        _gameScan = scan;
        _clips = _clips.WithGame(scan.Status == AsmGameScanStatus.Found ? scan.Clips : null);
        OnPropertyChanged(nameof(GameScanEnded));
        RefreshProblems();
        foreach (var item in Flatten(_tree))
        {
            if (item.Kind == AsmTreeItemKind.Controller)
                item.ToolTip = ClipToolTip(AsmDocument.ReadController(item.Element));
        }
    }

    /// <summary>Selects the state with this name. Null, or a name that is not a box, clears the selection.</summary>
    [RelayCommand]
    private void SelectState(string? name) =>
        SelectedNode = name is null ? null : Nodes.FirstOrDefault(n => n.Name == name);

    /// <summary>Selects the first state of the problem. A problem without a state keeps the selection.</summary>
    [RelayCommand]
    private void SelectProblem(AsmProblemViewModel? problem)
    {
        if (problem?.States is [var first, ..])
            SelectState(first);
    }

    /// <summary>
    /// Selects the first target of a reference: its state first, then the item of the target in the tree. A reference
    /// without a target does nothing.
    /// </summary>
    [RelayCommand]
    private void GoToReference(AsmTreeItemViewModel? item)
    {
        if (item is not { Kind: AsmTreeItemKind.Reference })
            return;
        if (CurrentDocument.ReferenceTargets(item.Element) is not [var target, ..])
            return;
        if (target.Ancestors("State").LastOrDefault() is not { } state)
            return;
        string name = (string?)state.Attribute("name") ?? "";
        if (SelectedNode?.Name != name)
            SelectState(name);

        foreach (var other in Flatten(_tree))
            other.IsSelected = false;
        if (FindPath(_tree, target) is not { } path)
            return;
        foreach (var parent in path.Take(path.Count - 1))
            parent.IsExpanded = true;
        path[^1].IsSelected = true;
    }

    /// <summary>
    /// Sets the zoom so that the whole diagram fits in a viewport of this size: 100% when it fits at 100%, otherwise
    /// the zoom that fits (in whole percent), but not below <see cref="MinFitZoom"/>. An empty viewport changes nothing.
    /// </summary>
    public void FitZoom(double viewportWidth, double viewportHeight)
    {
        if (viewportWidth <= 0 || viewportHeight <= 0 || CanvasWidth <= 0 || CanvasHeight <= 0)
            return;
        double fit = Math.Min(viewportWidth / CanvasWidth, viewportHeight / CanvasHeight);
        // Rounded down, so that the diagram fits also after the rounding.
        Zoom = fit >= 1 ? 1.0 : Math.Max(MinFitZoom, Math.Floor(fit * 100) / 100);
    }

    [RelayCommand]
    private void ZoomIn() => Zoom = Math.Min(MaxZoom, Zoom * ZoomStep);

    [RelayCommand]
    private void ZoomOut() => Zoom = Math.Max(MinZoom, Zoom / ZoomStep);

    [RelayCommand]
    private void ZoomReset() => Zoom = 1.0;

    /// <summary>Puts the diagram as Mermaid text (<see cref="AsmGraph.ToMermaid"/>) on the clipboard.</summary>
    [RelayCommand]
    private async Task CopyMermaidAsync()
    {
        if (_clipboard is null)
        {
            StatusText = "No clipboard is available.";
            return;
        }
        string text = AsmGraph.ToMermaid(CurrentDocument);
        var clipboard = _clipboard;
        if (await ClipboardCall.TryAsync(() => clipboard.SetTextAsync(text)) is { } failure)
        {
            StatusText = ClipboardCall.CopyFailed("The diagram", failure);
            return;
        }
        StatusText = "Copied the diagram as Mermaid text.";
    }

    partial void OnSelectedNodeChanged(AsmNodeViewModel? oldValue, AsmNodeViewModel? newValue)
    {
        oldValue?.IsSelected = false;
        newValue?.IsSelected = true;
        // A state that the user selects ends the selection of a line, so that Delete removes what was chosen last.
        if (newValue is not null)
            SelectedConnection = null;

        var state = newValue is null ? null : _states.GetValueOrDefault(newValue.Name);
        _stateHeader = newValue is null ? "" : Header(newValue, state);
        _actorsText = state is null ? "" : ActorsOf(state);
        _connectionsFrom = newValue is null ? [] : [.. _connections.Where(c => c.To == newValue.Name).Select(c => c.From).Distinct(StringComparer.Ordinal)];
        _connectionsTo = newValue is null ? [] : [.. _connections.Where(c => c.From == newValue.Name).Select(c => c.To).Distinct(StringComparer.Ordinal)];
        _tree = state is null ? [] : BuildTree(state);

        OnPropertyChanged(nameof(StateHeader));
        OnPropertyChanged(nameof(ActorsText));
        OnPropertyChanged(nameof(ConnectionsFrom));
        OnPropertyChanged(nameof(ConnectionsTo));
        OnPropertyChanged(nameof(Tree));
    }

    // Diagram

    /// <summary>
    /// Builds the view from the current document: the diagram, the problems and the selection. The constructor and
    /// each edit, undo and redo call it.
    /// </summary>
    /// <param name="select">
    /// The state to select. Null keeps the selected state when the document still has it; after an edit that made a
    /// state (or renamed one), the edit names it.
    /// </param>
    /// <param name="keepTreeOf">
    /// The state whose content tree keeps its open and selected items: the selected one, or the old name of a renamed
    /// state. Null keeps nothing.
    /// </param>
    private void BuildView(string? select = null, string? keepTreeOf = null)
    {
        string? before = SelectedNode?.Name;
        var treeState = keepTreeOf is not null && keepTreeOf == before ? CaptureTree(_tree) : null;
        var selectedLine = SelectedConnection is { } line ? (line.From, line.To) : ((string, string)?)null;

        var document = CurrentDocument;
        _states.Clear();
        foreach (var state in document.States)
            _states.TryAdd(state.Name, state);
        _connections = document.Connections;
        _baseToolTips.Clear();

        var (nodes, lines, width, height) = BuildDiagram();
        // The old boxes are not shown any more; the selection moves to a box of the new list.
        SelectedNode = null;
        Nodes = nodes;
        Connections = lines;
        CanvasWidth = width;
        CanvasHeight = height;
        Actors = [.. document.Actors.Select(a => new AsmNamedItemViewModel(a.Name, a.Type ?? ""))];
        Parameters = [.. document.Parameters.Select(p => new AsmNamedItemViewModel(p.Name, ParameterDetail(p)))];
        RefreshProblems();

        SelectState(select ?? before);
        if (treeState is not null)
            RestoreTree(_tree, treeState);
        SelectedConnection = selectedLine is { } wanted ? lines.FirstOrDefault(c => (c.From, c.To) == wanted) : null;
    }

    private (IReadOnlyList<AsmNodeViewModel>, IReadOnlyList<AsmConnectionViewModel>, double, double) BuildDiagram()
    {
        // A State element with the name entry or exit counts as that built-in box, as in AsmGraph.
        var boxes = new List<(string Name, AsmNodeKind Kind)> { (AsmDocument.EntryState, AsmNodeKind.Entry) };
        var seen = new HashSet<string>(StringComparer.Ordinal) { AsmDocument.EntryState, AsmDocument.ExitState };
        foreach (var name in _states.Keys)
        {
            if (seen.Add(name))
                boxes.Add((name, AsmNodeKind.State));
        }
        foreach (var connection in _connections)
        {
            if (seen.Add(connection.From))
                boxes.Add((connection.From, AsmNodeKind.NotDeclared));
            if (seen.Add(connection.To))
                boxes.Add((connection.To, AsmNodeKind.NotDeclared));
        }
        boxes.Add((AsmDocument.ExitState, AsmNodeKind.Exit));

        var texts = boxes.Select(box =>
        {
            // The clips of a box are those of `asm graph`.
            IReadOnlyList<string> clips = box.Kind == AsmNodeKind.State ? AsmGraph.ClipsOf(_states[box.Name]) : [];
            return (box.Name, box.Kind, Lines: BoxLines(box.Name, clips), ToolTip: BaseToolTip(box.Name, box.Kind, clips));
        }).ToList();
        var layout = AsmGraphLayout.Compute(
            [.. texts.Select(t => new AsmLayoutNode(t.Name, BoxWidth(t.Lines), BoxHeight(t.Lines)))],
            // A repeated connection is one line, as in AsmGraph.
            [.. _connections.Select(c => new AsmLayoutEdge(c.From, c.To)).Distinct()]);
        var placed = layout.Nodes.ToDictionary(n => n.Name, StringComparer.Ordinal);

        var nodes = new List<AsmNodeViewModel>(texts.Count);
        foreach (var (name, kind, lines, toolTip) in texts)
        {
            var at = placed[name];
            var node = new AsmNodeViewModel(name, kind, lines, toolTip, at.X, at.Y, at.Width, at.Height);
            _baseToolTips.Add(node, toolTip);
            nodes.Add(node);
        }
        return (nodes, [.. layout.Edges.Select(e => new AsmConnectionViewModel(e))], layout.Width, layout.Height);
    }

    /// <summary><c>enum: child, teen, adult</c>: the type of a parameter, with its labels when it has some.</summary>
    private static string ParameterDetail(AsmParameter parameter)
    {
        string type = parameter.Type ?? "";
        return parameter.Labels is { Count: > 0 } labels ? $"{type}: {string.Join(", ", labels)}" : type;
    }

    private static List<string> BoxLines(string name, IReadOnlyList<string> clips)
    {
        int max = new AsmGraphOptions().MaxClipsPerState;
        var lines = new List<string> { Cut(name) };
        lines.AddRange(clips.Take(max).Select(Cut));
        if (clips.Count > max)
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"(+{clips.Count - max} more)"));
        return lines;
    }

    private static string Cut(string line) => line.Length <= MaxLineLength ? line : line[..(MaxLineLength - 1)] + "…";

    private static double BoxWidth(List<string> lines) =>
        Math.Max(MinBoxWidth, (Math.Min(MaxLineLength, lines.Max(l => l.Length)) * CharWidth) + BoxPaddingX);

    private static double BoxHeight(List<string> lines) => (lines.Count * LineHeight) + BoxPaddingY;

    private static string BaseToolTip(string name, AsmNodeKind kind, IReadOnlyList<string> clips)
    {
        var text = new StringBuilder(name);
        if (kind == AsmNodeKind.NotDeclared)
            text.Append("\n(not declared)");
        foreach (var clip in clips)
            text.Append('\n').Append(clip);
        return text.ToString();
    }

    // Problems

    private void RefreshProblems()
    {
        // The checker reports a missing clip one time, at the first call of ClipExists that answers false, so the
        // names that were not found are in the order of the ASM041 findings.
        var notFound = new List<string>();
        bool ClipExists(string name)
        {
            bool found = _clips.Find(name).Source != AsmClipSource.NotFound;
            if (!found)
                notFound.Add(name);
            return found;
        }

        // The session adds ASM071 and ASM072 of the tuning that names the state machine.
        var issues = _session is not null
            ? _session.Validate(ClipExists)
            : AsmValidator.Validate(CurrentDocument, new AsmValidationOptions { Instance = _instance, ClipExists = ClipExists });

        var problems = new List<AsmProblemViewModel>(issues.Count);
        int clip = 0;
        foreach (var issue in issues)
        {
            if (issue.Rule != ClipRule)
            {
                problems.Add(new AsmProblemViewModel(issue.Severity, issue.Rule, issue.Message, issue.States));
                continue;
            }
            string name = notFound[clip++];
            problems.Add(_clips.GameChecked
                ? new AsmProblemViewModel(AsmSeverity.Warning, ClipRule,
                    $"clip '{name}' was not found in this package or in the installed game (a pack that is not installed, or another package of the mod)",
                    issue.States)
                : new AsmProblemViewModel(AsmSeverity.Note, ClipRule, $"clip '{name}' is not in this package", issue.States));
        }
        Problems = problems;
        ProblemsNote = ClipCheckNote();

        foreach (var node in Nodes)
        {
            var own = problems.Where(p => p.States.Contains(node.Name, StringComparer.Ordinal)).ToList();
            node.Mark = own.Any(p => p.Severity == AsmSeverity.Error) ? AsmNodeMark.Error
                : own.Any(p => p.Severity == AsmSeverity.Warning) ? AsmNodeMark.Warning
                : AsmNodeMark.None;
            var toolTip = new StringBuilder(_baseToolTips[node]);
            if (own.Count > 0)
                toolTip.Append('\n');
            foreach (var problem in own)
                toolTip.Append('\n').Append(problem.Severity.ToString().ToLowerInvariant()).Append(' ').Append(problem.Rule).Append(": ").Append(problem.Message);
            node.ToolTip = toolTip.ToString();
        }
    }

    // Inspector

    private static string Header(AsmNodeViewModel node, AsmState? state)
    {
        if (node.Kind is AsmNodeKind.Entry or AsmNodeKind.Exit)
            return node.Name;
        if (state is null)
            return $"State: {node.Name}   (not declared)";
        var element = state.Declarations.Concat(state.Bodies).First();
        var attributes = element.Attributes().Where(a => a.Name != "name").Select(a => $"{a.Name.LocalName}={a.Value}").ToList();
        return attributes.Count == 0 ? $"State: {node.Name}" : $"State: {node.Name}   {string.Join(" ", attributes)}";
    }

    private static string ActorsOf(AsmState state)
    {
        var actors = AsmGraph.ControllersOf(state)
            .Select(c => c.Target)
            .OfType<string>()
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return actors.Count == 0 ? "Actors: none" : $"Actors: {string.Join(", ", actors)}";
    }

    private List<AsmTreeItemViewModel> BuildTree(AsmState state)
    {
        List<AsmTreeItemViewModel> tree = state.Bodies.Count == 1
            ? ContentOf(state.Bodies[0])
            : [.. state.Bodies.Select((body, i) => new AsmTreeItemViewModel(AsmTreeItemKind.Element,
                string.Create(CultureInfo.InvariantCulture, $"State body {i + 1}"), null, body, ContentOf(body)))];

        // A small tree opens fully, a large one opens its first level.
        bool small = Flatten(tree).Take(FullyOpenLimit + 1).Count() <= FullyOpenLimit;
        foreach (var item in small ? Flatten(tree) : tree)
            item.IsExpanded = true;
        return tree;
    }

    private List<AsmTreeItemViewModel> ContentOf(XElement parent)
    {
        var items = new List<AsmTreeItemViewModel>();
        foreach (var child in parent.Elements())
        {
            if (child.Name == "description" || AsmDocument.IsEditorData(child))
                continue;
            if (ItemOf(child) is { } item)
                items.Add(item);
        }
        return items;
    }

    /// <summary>The item of an element, or null when the element and all below it show nothing.</summary>
    private AsmTreeItemViewModel? ItemOf(XElement element)
    {
        string tag = element.Name.LocalName;
        var kind = SelectorElements.Contains(tag) ? AsmTreeItemKind.Selector
            : tag switch
            {
                "Choice" => AsmTreeItemKind.Choice,
                "Controller" => AsmTreeItemKind.Controller,
                "Reference" => AsmTreeItemKind.Reference,
                _ => AsmTreeItemKind.Element,
            };
        string? id = (string?)element.Attribute("unique_id");
        // A reference is a leaf: the tree does not follow it.
        var children = kind == AsmTreeItemKind.Reference ? [] : ContentOf(element);
        if (kind == AsmTreeItemKind.Element && id is null && children.Count == 0)
            return null;

        string? toolTip = null;
        string text;
        switch (kind)
        {
            case AsmTreeItemKind.Selector:
                text = (string?)element.Attribute("parameter") is { Length: > 0 } parameter ? $"{tag} {parameter}" : tag;
                break;
            case AsmTreeItemKind.Choice:
                // A weight is shown only in a RandomSelector, where it chooses the content.
                text = (string?)element.Attribute("value")
                    ?? (element.Parent?.Name == "RandomSelector" && (string?)element.Attribute("weight") is { } weight
                        ? $"weight {weight}"
                        : "choice");
                break;
            case AsmTreeItemKind.Controller:
                var controller = AsmDocument.ReadController(element);
                text = ControllerText(controller);
                toolTip = ClipToolTip(controller);
                break;
            case AsmTreeItemKind.Reference:
                text = ReferenceText(element);
                break;
            default:
                text = tag;
                break;
        }
        if (kind is AsmTreeItemKind.Selector or AsmTreeItemKind.Element && id is not null)
            text += $"  (id {id})";

        int shared = id is null ? 0 : CurrentDocument.ReferencesTo(element).Count;
        string? sharedText = shared > 0 ? string.Create(CultureInfo.InvariantCulture, $"shared by {shared}") : null;
        return new AsmTreeItemViewModel(kind, text, sharedText, element, children, toolTip)
        {
            CanSetClip = IsEditable && kind switch
            {
                AsmTreeItemKind.Choice => true,
                // A controller in a choice changes through its choice.
                AsmTreeItemKind.Controller => AsmDocument.ReadController(element).HasClipName
                    && !element.Ancestors().TakeWhile(a => a.Name != "State").Any(a => a.Name == "Choice"),
                _ => false,
            },
            CanRemove = IsEditable && kind == AsmTreeItemKind.Choice,
            CanUnshare = IsEditable && kind == AsmTreeItemKind.Choice && Flatten(children).Any(c => c.Kind == AsmTreeItemKind.Reference),
            CanAddChoice = IsEditable && kind == AsmTreeItemKind.Selector,
        };
    }

    private static string ControllerText(AsmController controller)
    {
        string body = controller.HasClipName ? $"clip {controller.Clip}" : controller.Expression;
        return controller.Target is { Length: > 0 } target ? $"{target}: {body}" : body;
    }

    private string ReferenceText(XElement reference)
    {
        var targets = CurrentDocument.ReferenceTargets(reference);
        string what = targets.Count switch
        {
            0 => "target not found",
            1 => TargetText(targets[0]),
            _ => string.Create(CultureInfo.InvariantCulture, $"{targets.Count} targets"),
        };
        return $"→ reference to {(string?)reference.Attribute("target")} ({what})";
    }

    private static string TargetText(XElement target)
    {
        if (target.Name != "Controller")
            return target.Name.LocalName;
        var controller = AsmDocument.ReadController(target);
        return controller.HasClipName ? $"controller, clip {controller.Clip}" : "controller";
    }

    /// <summary>Where the clip of a controller was found, or null for a controller without a clip name.</summary>
    private string? ClipToolTip(AsmController controller)
    {
        if (!controller.HasClipName)
            return null;
        var (source, pack) = _clips.Find(controller.Clip!);
        return source switch
        {
            AsmClipSource.Package => "in this package",
            AsmClipSource.Game => $"in the game: {pack}",
            _ => _clips.GameChecked ? "not found" : "not in this package (the game is not checked)",
        };
    }

    /// <summary>
    /// The open and the selected state of each item, by the key of the item: its <c>unique_id</c>, else its place in
    /// the tree (the position of each item on the way down).
    /// </summary>
    private static Dictionary<string, (bool Expanded, bool Selected)> CaptureTree(IReadOnlyList<AsmTreeItemViewModel> tree)
    {
        var state = new Dictionary<string, (bool, bool)>(StringComparer.Ordinal);
        foreach (var (item, key) in Keyed(tree, ""))
            state.TryAdd(key, (item.IsExpanded, item.IsSelected));
        return state;
    }

    /// <summary>Gives each item that has a key in <paramref name="state"/> its open and selected state.</summary>
    private static void RestoreTree(IReadOnlyList<AsmTreeItemViewModel> tree, Dictionary<string, (bool Expanded, bool Selected)> state)
    {
        bool selected = false;
        foreach (var (item, key) in Keyed(tree, ""))
        {
            if (!state.TryGetValue(key, out var was))
                continue;
            item.IsExpanded = was.Expanded;
            // One item at most: an id that two items share would otherwise select both.
            item.IsSelected = was.Selected && !selected;
            selected |= item.IsSelected;
        }
    }

    private static IEnumerable<(AsmTreeItemViewModel Item, string Key)> Keyed(IReadOnlyList<AsmTreeItemViewModel> items, string place)
    {
        for (int i = 0; i < items.Count; i++)
        {
            string at = string.Create(CultureInfo.InvariantCulture, $"{place}/{i}");
            string? id = (string?)items[i].Element.Attribute("unique_id");
            yield return (items[i], id is null ? "at:" + at : "id:" + id);
            foreach (var below in Keyed(items[i].Children, at))
                yield return below;
        }
    }

    private static IEnumerable<AsmTreeItemViewModel> Flatten(IEnumerable<AsmTreeItemViewModel> items) =>
        items.SelectMany(i => new[] { i }.Concat(Flatten(i.Children)));

    /// <summary>The items from the top of the tree down to the item of <paramref name="element"/>, or null.</summary>
    private static List<AsmTreeItemViewModel>? FindPath(IReadOnlyList<AsmTreeItemViewModel> items, XElement element)
    {
        foreach (var item in items)
        {
            if (item.Element == element)
                return [item];
            if (FindPath(item.Children, element) is { } below)
            {
                below.Insert(0, item);
                return below;
            }
        }
        return null;
    }
}
