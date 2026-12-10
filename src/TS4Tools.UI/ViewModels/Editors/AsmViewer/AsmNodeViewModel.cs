// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// A box of the state machine diagram is a TS4Tools addition.

using CommunityToolkit.Mvvm.ComponentModel;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>What a box of the diagram stands for.</summary>
public enum AsmNodeKind
{
    /// <summary>The built-in start state <c>entry</c>.</summary>
    Entry,

    /// <summary>The built-in end state <c>exit</c>.</summary>
    Exit,

    /// <summary>A state of the document.</summary>
    State,

    /// <summary>A state that a connection names and that the document does not declare.</summary>
    NotDeclared,
}

/// <summary>The most serious problem of a state, as the border of its box shows it.</summary>
public enum AsmNodeMark
{
    /// <summary>No warning and no error. A note gives no mark.</summary>
    None,

    /// <summary>A warning and no error.</summary>
    Warning,

    /// <summary>An error.</summary>
    Error,
}

/// <summary>A box of the state machine diagram: a state, <c>entry</c> or <c>exit</c>.</summary>
public sealed partial class AsmNodeViewModel : ObservableObject
{
    /// <summary>The mark of the problems of the state. It changes when the scan of the game ends.</summary>
    [ObservableProperty]
    private AsmNodeMark _mark;

    /// <summary>The full name, all clips, and the problems of the state. It changes with the mark.</summary>
    [ObservableProperty]
    private string _toolTip;

    [ObservableProperty]
    private bool _isSelected;

    internal AsmNodeViewModel(string name, AsmNodeKind kind, IReadOnlyList<string> lines, string toolTip,
        double x, double y, double width, double height)
    {
        Name = name;
        Kind = kind;
        Lines = lines;
        _toolTip = toolTip;
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>The state name.</summary>
    public string Name { get; }

    public AsmNodeKind Kind { get; }

    /// <summary>The text of the box: the name, then up to four clips, then "(+N more)". A long line is cut.</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>The left edge of the box.</summary>
    public double X { get; }

    /// <summary>The top edge of the box.</summary>
    public double Y { get; }

    public double Width { get; }

    public double Height { get; }
}
