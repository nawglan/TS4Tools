using AwesomeAssertions;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The layout of the state machine diagram puts the boxes in columns and gives each line its points.
/// </summary>
public sealed class AsmGraphLayoutTests
{
    private static AsmLayoutNode N(string name, double w = 100, double h = 40) => new(name, w, h);

    [Fact]
    public void Compute_PutsEachNodeInTheColumnOfItsDistanceFromEntry_AndExitLast()
    {
        var result = AsmGraphLayout.Compute(
            [N("entry"), N("A"), N("B"), N("C"), N("exit")],
            [new("entry", "A"), new("A", "B"), new("A", "exit"), new("B", "C"), new("C", "exit")]);
        result.Nodes.ToDictionary(n => n.Name, n => n.Column).Should().Equal(new Dictionary<string, int>
        { ["entry"] = 0, ["A"] = 1, ["B"] = 2, ["C"] = 3, ["exit"] = 4 });
        result.Nodes.Single(n => n.Name == "entry").X.Should().Be(AsmGraphLayout.Margin);
    }

    [Fact]
    public void Compute_PutsANodeThatEntryDoesNotReach_BeforeExit()
    {
        var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("Lost"), N("exit")], [new("entry", "A"), new("A", "exit")]);
        var column = result.Nodes.ToDictionary(n => n.Name, n => n.Column);
        column["Lost"].Should().Be(2);
        column["exit"].Should().Be(3);
    }

    [Fact]
    public void Compute_KeepsTheDocumentOrderInAColumn_WithoutOverlap()
    {
        var result = AsmGraphLayout.Compute([N("entry"), N("B", h: 60), N("A"), N("exit")], [new("entry", "B"), new("entry", "A")]);
        var b = result.Nodes.Single(n => n.Name == "B");
        var a = result.Nodes.Single(n => n.Name == "A");
        a.Y.Should().BeGreaterThanOrEqualTo(b.Y + b.Height + AsmGraphLayout.RowGap);
        a.X.Should().Be(b.X);
    }

    [Fact]
    public void Compute_GivesTheShapeOfEachEdge()
    {
        var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("B"), N("exit")],
            [new("entry", "A"), new("A", "B"), new("B", "A"), new("A", "A"), new("A", "Gone")]);
        result.Edges.Should().HaveCount(4, "an edge to a node that does not exist is left out");
        result.Edges.Single(e => e is { From: "A", To: "B" }).Shape.Should().Be(AsmEdgeShape.Forward);
        result.Edges.Single(e => e is { From: "B", To: "A" }).Shape.Should().Be(AsmEdgeShape.Backward);
        result.Edges.Single(e => e is { From: "A", To: "A" }).Shape.Should().Be(AsmEdgeShape.Loop);
        result.Edges.Single(e => e.Shape == AsmEdgeShape.Forward && e.From == "A").Points.Should().HaveCount(2);
        result.Edges.Single(e => e.Shape == AsmEdgeShape.Backward).Points.Should().HaveCount(4);
    }

    [Fact]
    public void Compute_WithOnlyEntryAndExit_AndWithNoNode_Works()
    {
        AsmGraphLayout.Compute([N("entry"), N("exit")], []).Nodes.Select(n => n.Column).Should().Equal(0, 1);
        AsmGraphLayout.Compute([], []).Nodes.Should().BeEmpty();
    }

    [Fact]
    public void Compute_IsTheSameForTheSameInput_AndTheSizeHoldsAllNodes()
    {
        var nodes = new[] { N("entry"), N("A", 150, 80), N("B"), N("exit") };
        var edges = new AsmLayoutEdge[] { new("entry", "A"), new("A", "B"), new("B", "exit") };
        var first = AsmGraphLayout.Compute(nodes, edges);
        first.Should().BeEquivalentTo(AsmGraphLayout.Compute(nodes, edges));
        first.Nodes.Should().OnlyContain(n => n.X + n.Width <= first.Width - AsmGraphLayout.Margin + 0.001 && n.Y + n.Height <= first.Height - AsmGraphLayout.Margin + 0.001);
    }

    [Fact]
    public void Compute_ForwardEdgeJoinsTheSideMiddles_AndTheBackwardOfAPairGoesBelow()
    {
        var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("B"), N("exit")], [new("entry", "A"), new("A", "B"), new("B", "A")]);
        var a = result.Nodes.Single(n => n.Name == "A");
        var b = result.Nodes.Single(n => n.Name == "B");
        var forward = result.Edges.Single(e => e is { From: "A", To: "B" }).Points;
        forward[0].Should().Be((a.X + a.Width, a.Y + a.Height / 2));
        forward[1].Should().Be((b.X, b.Y + b.Height / 2));
        var backward = result.Edges.Single(e => e is { From: "B", To: "A" }).Points;
        backward[0].Should().Be((b.X + b.Width / 2, b.Y + b.Height));
        backward[3].Should().Be((a.X + a.Width / 2, a.Y + a.Height));
        backward[1].Y.Should().BeGreaterThan(Math.Max(a.Y + a.Height, b.Y + b.Height));
    }

    [Fact]
    public void Compute_BackwardEdgeWithoutAReverseEdge_GoesAboveBothBoxes()
    {
        var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("B"), N("exit")], [new("entry", "A"), new("A", "B"), new("B", "entry")]);
        var edge = result.Edges.Single(e => e is { From: "B", To: "entry" });
        edge.Shape.Should().Be(AsmEdgeShape.Backward);
        edge.Points[0].Y.Should().Be(result.Nodes.Single(n => n.Name == "B").Y);
        edge.Points[1].Y.Should().BeLessThan(result.Nodes.Min(n => n.Y));
    }
    [Fact]
    public void Compute_SameColumnEdge_JoinsTheRightSides_WithACurveRightOfTheColumn()
    {
        // A and B are both in column 1. B is wider, so the curve clears B.
        var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("B", w: 160), N("exit")],
            [new("entry", "A"), new("entry", "B"), new("B", "A")]);
        var a = result.Nodes.Single(n => n.Name == "A");
        var b = result.Nodes.Single(n => n.Name == "B");
        a.Column.Should().Be(b.Column);
        var edge = result.Edges.Single(e => e is { From: "B", To: "A" });
        edge.Shape.Should().Be(AsmEdgeShape.Backward);
        var controlX = b.X + 160 + AsmGraphLayout.ColumnGap / 2;
        edge.Points.Should().Equal(
            (b.X + b.Width, b.Y + b.Height / 2),
            (controlX, b.Y + b.Height / 2),
            (controlX, a.Y + a.Height / 2),
            (a.X + a.Width, a.Y + a.Height / 2));
        result.Width.Should().BeGreaterThanOrEqualTo(controlX, "the canvas holds the curve");
    }

    [Fact]
    public void Compute_SameColumnPair_TheEdgeFromTheLaterBoxUsesTheLeftSides()
    {
        var result = AsmGraphLayout.Compute([N("entry"), N("A"), N("B"), N("exit")],
            [new("entry", "A"), new("entry", "B"), new("A", "B"), new("B", "A")]);
        var a = result.Nodes.Single(n => n.Name == "A");
        var b = result.Nodes.Single(n => n.Name == "B");
        var right = AsmGraphLayout.Compute([N("entry"), N("A"), N("B"), N("exit")],
            [new("entry", "A"), new("entry", "B"), new("A", "B")]).Edges.Single(e => e is { From: "A", To: "B" });
        result.Edges.Single(e => e is { From: "A", To: "B" }).Points.Should().Equal(right.Points, "the first edge of the pair keeps the right side");
        var rightX = a.X + a.Width + AsmGraphLayout.ColumnGap / 2;
        right.Points.Should().Equal(
            (a.X + a.Width, a.Y + a.Height / 2), (rightX, a.Y + a.Height / 2), (rightX, b.Y + b.Height / 2), (b.X + b.Width, b.Y + b.Height / 2));

        var leftX = b.X - AsmGraphLayout.ColumnGap / 2;
        result.Edges.Single(e => e is { From: "B", To: "A" }).Points.Should().Equal(
            (b.X, b.Y + b.Height / 2), (leftX, b.Y + b.Height / 2), (leftX, a.Y + a.Height / 2), (a.X, a.Y + a.Height / 2));
    }
}
