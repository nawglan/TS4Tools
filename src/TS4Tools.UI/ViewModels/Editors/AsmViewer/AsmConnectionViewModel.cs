// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and draws no graph.
// A line of the state machine diagram is a TS4Tools addition.

using TS4Tools.UI.Services;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>A line of the state machine diagram: a connection from one state to another.</summary>
public sealed class AsmConnectionViewModel
{
    internal AsmConnectionViewModel(AsmPlacedEdge edge)
    {
        From = edge.From;
        To = edge.To;
        Shape = edge.Shape;
        Points = edge.Points;
    }

    /// <summary>The name of the source state.</summary>
    public string From { get; }

    /// <summary>The name of the target state.</summary>
    public string To { get; }

    public AsmEdgeShape Shape { get; }

    /// <summary>The points of the line. A backward line and a loop have four points that the view draws as a curve.</summary>
    public IReadOnlyList<(double X, double Y)> Points { get; }
}
