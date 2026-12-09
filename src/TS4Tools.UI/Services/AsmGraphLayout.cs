// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it places the boxes and lines of a state machine diagram, a TS4Tools addition.

namespace TS4Tools.UI.Services;

/// <summary>A box to place: its name and its size.</summary>
public sealed record AsmLayoutNode(string Name, double Width, double Height);

/// <summary>A line to place, from one box name to another.</summary>
public sealed record AsmLayoutEdge(string From, string To);

/// <summary>A placed box. <c>X</c> and <c>Y</c> are the top left corner.</summary>
public sealed record AsmPlacedNode(string Name, int Column, double X, double Y, double Width, double Height);

/// <summary>The shape of a line.</summary>
public enum AsmEdgeShape
{
    /// <summary>To a higher column: a straight line.</summary>
    Forward,

    /// <summary>
    /// To a lower column: a curve over or under the boxes. To another box of the same column: a curve beside the
    /// column, from side to side.
    /// </summary>
    Backward,

    /// <summary>From a box to itself.</summary>
    Loop,
}

/// <summary>A placed line. A backward line and a loop have four points that the view draws as a curve.</summary>
public sealed record AsmPlacedEdge(string From, string To, AsmEdgeShape Shape, IReadOnlyList<(double X, double Y)> Points);

/// <summary>The placed boxes and lines, and the size that holds them.</summary>
public sealed record AsmLayoutResult(IReadOnlyList<AsmPlacedNode> Nodes, IReadOnlyList<AsmPlacedEdge> Edges, double Width, double Height);

/// <summary>
/// Places the boxes of a state machine in columns and gives each line its points.
/// </summary>
/// <remarks>
/// The column of a box is its shortest distance from the entry box. The exit box is alone in the last column.
/// The same input gives the same output.
/// </remarks>
public static class AsmGraphLayout
{
    /// <summary>The space between two columns.</summary>
    public const double ColumnGap = 80;

    /// <summary>The space between two boxes of a column.</summary>
    public const double RowGap = 24;

    /// <summary>The space around the whole diagram.</summary>
    public const double Margin = 24;

    // How far a loop reaches out of the box, and how far from the corner it starts.
    private const double LoopReach = 24;
    private const double LoopInset = 16;

    /// <summary>Places the boxes and the lines.</summary>
    /// <param name="nodes">The boxes, in document order. A name that occurs twice counts once.</param>
    /// <param name="edges">The lines. A line that names an unknown box is left out.</param>
    /// <param name="entry">The name of the box in column 0.</param>
    /// <param name="exit">The name of the box in the last column.</param>
    public static AsmLayoutResult Compute(IReadOnlyList<AsmLayoutNode> nodes, IReadOnlyList<AsmLayoutEdge> edges,
        string entry = "entry", string exit = "exit")
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);

        var unique = new List<AsmLayoutNode>();
        var byName = new Dictionary<string, AsmLayoutNode>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            if (byName.TryAdd(node.Name, node))
                unique.Add(node);
        }

        var validEdges = edges.Where(e => byName.ContainsKey(e.From) && byName.ContainsKey(e.To)).ToList();
        var column = AssignColumns(unique, validEdges, entry, exit);

        // Group the boxes by column, in document order.
        var columnCount = column.Count == 0 ? 0 : column.Values.Max() + 1;
        var groups = new List<AsmLayoutNode>[columnCount];
        for (var i = 0; i < columnCount; i++)
            groups[i] = [];
        foreach (var node in unique)
            groups[column[node.Name]].Add(node);

        double ColumnHeight(List<AsmLayoutNode> g) => g.Count == 0 ? 0 : g.Sum(n => n.Height) + (g.Count - 1) * RowGap;
        var tallest = groups.Length == 0 ? 0 : groups.Max(ColumnHeight);

        var placed = new Dictionary<string, AsmPlacedNode>(StringComparer.Ordinal);
        var x = Margin;
        for (var c = 0; c < groups.Length; c++)
        {
            var group = groups[c];
            var y = Margin + (tallest - ColumnHeight(group)) / 2;
            foreach (var node in group)
            {
                placed[node.Name] = new AsmPlacedNode(node.Name, c, x, y, node.Width, node.Height);
                y += node.Height + RowGap;
            }

            x += (group.Count == 0 ? 0 : group.Max(n => n.Width)) + ColumnGap;
        }

        var placedEdges = validEdges.Select(e => PlaceEdge(e, placed, unique, validEdges)).ToList();

        var width = groups.Length == 0 ? 2 * Margin : x - ColumnGap + Margin;
        // A curve beside the last column reaches less far than its control points: they bound it.
        width = placedEdges.SelectMany(e => e.Points).Select(p => p.X).Append(width).Max();
        var height = tallest + 2 * Margin;
        return new AsmLayoutResult(unique.Select(n => placed[n.Name]).ToList(), placedEdges, width, height);
    }

    private static Dictionary<string, int> AssignColumns(List<AsmLayoutNode> nodes, List<AsmLayoutEdge> edges, string entry, string exit)
    {
        var column = new Dictionary<string, int>(StringComparer.Ordinal);
        var hasEntry = nodes.Any(n => n.Name == entry);
        var hasExit = nodes.Any(n => n.Name == exit) && exit != entry;

        // Breadth-first search from the entry. The search does not go on from the exit box.
        if (hasEntry)
        {
            column[entry] = 0;
            var queue = new Queue<string>();
            queue.Enqueue(entry);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (hasExit && current == exit)
                    continue;
                foreach (var edge in edges.Where(e => e.From == current))
                {
                    if (column.TryAdd(edge.To, column[current] + 1))
                        queue.Enqueue(edge.To);
                }
            }
        }

        if (hasExit)
            column.Remove(exit);

        // Boxes that the entry does not reach share one column after the reached boxes.
        var lastReached = column.Count == 0 ? -1 : column.Values.Max();
        foreach (var node in nodes)
        {
            if (!column.ContainsKey(node.Name) && !(hasExit && node.Name == exit))
                column[node.Name] = lastReached + 1;
        }

        if (hasExit)
            column[exit] = column.Count == 0 ? 0 : column.Values.Max() + 1;
        return column;
    }

    private static AsmPlacedEdge PlaceEdge(AsmLayoutEdge edge, Dictionary<string, AsmPlacedNode> placed,
        List<AsmLayoutNode> order, List<AsmLayoutEdge> edges)
    {
        var from = placed[edge.From];
        var to = placed[edge.To];

        if (edge.From == edge.To)
        {
            // Rule: a loop starts on the top edge, leaves above the box, and comes back to the right edge.
            var right = from.X + from.Width;
            return new AsmPlacedEdge(edge.From, edge.To, AsmEdgeShape.Loop,
            [
                (right - LoopInset, from.Y),
                (right - LoopInset, from.Y - LoopReach),
                (right + LoopReach, from.Y - LoopReach),
                (right, from.Y + LoopInset),
            ]);
        }

        if (to.Column > from.Column)
        {
            return new AsmPlacedEdge(edge.From, edge.To, AsmEdgeShape.Forward,
            [
                (from.X + from.Width, from.Y + from.Height / 2),
                (to.X, to.Y + to.Height / 2),
            ]);
        }

        var reverseExists = edges.Any(e => e.From == edge.To && e.To == edge.From);

        if (to.Column == from.Column)
        {
            // Rule: a line within one column joins the side middles of the boxes with a curve beside the column, so
            // that it does not run through a box between them. It goes on the right, with the control points half a
            // column gap right of the wider box. When the reverse line exists, the line from the later box in
            // document order goes on the left, half a column gap left of the column.
            var left = reverseExists && order.FindIndex(n => n.Name == edge.From) > order.FindIndex(n => n.Name == edge.To);
            var fromY = from.Y + from.Height / 2;
            var toY = to.Y + to.Height / 2;
            double fromX, toX, sideX;
            if (left)
            {
                fromX = from.X;
                toX = to.X;
                sideX = Math.Min(from.X, to.X) - ColumnGap / 2;
            }
            else
            {
                fromX = from.X + from.Width;
                toX = to.X + to.Width;
                sideX = Math.Max(fromX, toX) + ColumnGap / 2;
            }
            return new AsmPlacedEdge(edge.From, edge.To, AsmEdgeShape.Backward,
                [(fromX, fromY), (sideX, fromY), (sideX, toY), (toX, toY)]);
        }

        // Rule: a line to a lower column goes under the boxes when the reverse line exists (it is then forward), and
        // over the boxes when it does not.
        var below = reverseExists;

        // The control points sit one row gap beyond the outer side of both boxes.
        var startX = from.X + from.Width / 2;
        var endX = to.X + to.Width / 2;
        double startY, endY, controlY;
        if (below)
        {
            startY = from.Y + from.Height;
            endY = to.Y + to.Height;
            controlY = Math.Max(startY, endY) + RowGap;
        }
        else
        {
            startY = from.Y;
            endY = to.Y;
            controlY = Math.Min(startY, endY) - RowGap;
        }

        return new AsmPlacedEdge(edge.From, edge.To, AsmEdgeShape.Backward,
            [(startX, startY), (startX, controlY), (endX, controlY), (endX, endY)]);
    }
}
