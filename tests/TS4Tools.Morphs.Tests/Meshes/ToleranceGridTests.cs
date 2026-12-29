// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1970-1978 (AddIDNumbers) and 1047-1054 (the vertex
// split of GEOMsFromMS3D): the scan of legacy takes the first earlier vertex that matches and stops there. These
// tests check that ToleranceGrid gives that vertex for points added in any order, and that it stops as early.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

public class ToleranceGridTests
{
    [Fact]
    public void FindFirst_PointsAddedOutOfOrder_GivesTheSmallestIndexThatMatches()
    {
        // The MS3D import fills its slots out of order. With the early stop, a list in add order would give 5.
        var grid = new ToleranceGrid();
        grid.Add(5, Vector3.Zero);
        grid.Add(2, Vector3.Zero);
        grid.Add(9, Vector3.Zero);

        grid.FindFirst(Vector3.Zero, _ => true).Should().Be(2);
        grid.FindFirst(Vector3.Zero, i => i != 2).Should().Be(5);
    }

    [Fact]
    public void FindFirst_SmallerIndexInANeighbourCell_Wins()
    {
        // Cells are 2e-4 wide: 0 is in cell 0, 2.5e-4 in cell 1. The query at 1.2e-4 is within the tolerance of both.
        var grid = new ToleranceGrid();
        grid.Add(7, Vector3.Zero);
        grid.Add(3, new Vector3(2.5e-4f, 0f, 0f));
        var query = new Vector3(1.2e-4f, 0f, 0f);

        grid.FindFirst(query, i => true).Should().Be(3);
    }

    [Fact]
    public void FindFirst_PointsWithNoCell_AddedOutOfOrder_GivesTheSmallestIndex()
    {
        var grid = new ToleranceGrid();
        grid.Add(8, new Vector3(float.NaN, 0f, 0f));
        grid.Add(4, new Vector3(2e6f, 0f, 0f));
        grid.Add(6, Vector3.Zero);

        grid.FindFirst(new Vector3(float.NaN, 0f, 0f), _ => true).Should().Be(4);
        grid.FindFirst(Vector3.Zero, _ => true).Should().Be(4);
    }

    [Fact]
    public void FindFirst_ManyPointsThatMatchTheFirst_CallsTheMatchOnceForEachQuery()
    {
        // n points at one position that all match each other, added in ascending order (GeomVertexIds): the legacy
        // scan stops at the first earlier point each time, and the grid calls the match once for each query.
        const int n = 2000;
        var grid = new ToleranceGrid();
        long calls = 0;
        for (int i = 0; i < n; i++)
        {
            if (i > 0)
                grid.FindFirst(Vector3.One, _ => { calls++; return true; }).Should().Be(0);
            grid.Add(i, Vector3.One);
        }

        calls.Should().Be(n - 1);
    }

    [Fact]
    public void FindFirst_ManyMatchingPointsAddedInDescendingOrder_CallsTheMatchOnceForEachQuery()
    {
        // The MS3D import fills slots out of order. Here the points come in descending order, so each query finds
        // the smallest index first only if the lists are kept in ascending order; a list in add order would offer
        // every earlier point, n * (n - 1) / 2 calls in all.
        const int n = 2000;
        var grid = new ToleranceGrid();
        long calls = 0;
        for (int i = n - 1; i >= 0; i--)
        {
            if (i < n - 1)
                grid.FindFirst(Vector3.One, _ => { calls++; return true; }).Should().Be(i + 1);
            grid.Add(i, Vector3.One);
        }

        calls.Should().Be(n - 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void FindFirst_RandomAddOrder_GivesTheResultOfAScanOfAllPoints(int seed)
    {
        // Points in clusters around cell borders, some with no cell, added in a random order; the match accepts a
        // random subset. The scan of all points within the tolerance gives the expected smallest index.
        var random = new Random(seed);
        const int count = 1500;
        var positions = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            float Coord() => (random.Next(-2, 3) * 2e-4f) + (float)((random.NextDouble() - 0.5) * 3e-4);
            positions[i] = new Vector3(Coord(), Coord(), Coord());
            if (i % 101 == 0)
                positions[i] = new Vector3(float.NaN, 0f, 0f);
        }

        var accepted = new bool[count];
        for (int i = 0; i < count; i++)
            accepted[i] = random.Next(4) == 0;

        var order = Enumerable.Range(0, count).OrderBy(_ => random.Next()).ToArray();
        var grid = new ToleranceGrid();
        var added = new List<int>();
        foreach (int index in order)
        {
            var query = positions[index];
            bool Matches(int k) => accepted[k] && ToleranceGrid.IsEqual(query, positions[k]);
            int expected = added.Where(Matches).DefaultIfEmpty(-1).Min();

            grid.FindFirst(query, Matches).Should().Be(expected);

            grid.Add(index, positions[index]);
            added.Add(index);
        }
    }
}
