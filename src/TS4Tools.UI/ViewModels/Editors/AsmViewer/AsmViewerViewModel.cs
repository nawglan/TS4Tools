// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// The read-only viewer of a state machine (diagram, inspector of a state, problems) is a TS4Tools addition.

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
/// The view model reads the document and never changes it. The diagram and the problems are fixed when it is
/// created, except for the clip check, which <see cref="SetGameScan"/> updates when the scan of the game ends.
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

    private readonly AsmDocument _document;
    private readonly ulong? _instance;
    private readonly IPreviewClipboard? _clipboard;
    private readonly Dictionary<string, AsmState> _states = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<AsmConnection> _connections;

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
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(clips);
        _document = document;
        _clips = clips;
        _instance = instance;
        _clipboard = clipboard;
        _startedWithGame = clips.GameChecked;
        Title = $"State machine: {document.Name}  ({title})";

        foreach (var state in document.States)
            _states.TryAdd(state.Name, state);
        _connections = document.Connections;

        (Nodes, Connections, CanvasWidth, CanvasHeight) = BuildDiagram();
        RefreshProblems();
    }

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

    /// <summary><c>State machine: &lt;name&gt;  (&lt;key&gt;)</c>.</summary>
    public string Title { get; }

    /// <summary><c>entry</c>, each state in document order, each state that is not declared, and <c>exit</c>.</summary>
    public IReadOnlyList<AsmNodeViewModel> Nodes { get; }

    public IReadOnlyList<AsmConnectionViewModel> Connections { get; }

    public double CanvasWidth { get; }

    public double CanvasHeight { get; }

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
        if (_document.ReferenceTargets(item.Element) is not [var target, ..])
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
        string text = AsmGraph.ToMermaid(_document);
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
        var issues = AsmValidator.Validate(_document, new AsmValidationOptions
        {
            Instance = _instance,
            ClipExists = name =>
            {
                bool found = _clips.Find(name).Source != AsmClipSource.NotFound;
                if (!found)
                    notFound.Add(name);
                return found;
            },
        });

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

        int shared = id is null ? 0 : _document.ReferencesTo(element).Count;
        string? sharedText = shared > 0 ? string.Create(CultureInfo.InvariantCulture, $"shared by {shared}") : null;
        return new AsmTreeItemViewModel(kind, text, sharedText, element, children, toolTip);
    }

    private static string ControllerText(AsmController controller)
    {
        string body = controller.HasClipName ? $"clip {controller.Clip}" : controller.Expression;
        return controller.Target is { Length: > 0 } target ? $"{target}: {body}" : body;
    }

    private string ReferenceText(XElement reference)
    {
        var targets = _document.ReferenceTargets(reference);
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
