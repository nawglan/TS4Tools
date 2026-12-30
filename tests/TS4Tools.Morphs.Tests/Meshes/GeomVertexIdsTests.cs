// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 1960-1987 (AddIDNumbers), 246-249 (isBase), 1989-2014
// (insertVertexIDinFormatList) and 3364-3368 (IsEqual). The expected IDs are derived by hand from those lines.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

public class GeomVertexIdsTests
{
    private static GeomTestMesh Mesh(uint[] usages, params (Vector3 Position, Vector3 Normal, Vector2 Uv)[] vertices)
    {
        var mesh = new GeomTestMesh { Usages = usages };
        foreach (var (p, n, uv) in vertices)
            mesh.Vertices.Add(new GeomTestVertex { Position = p, Normal = n, Uvs = [uv, uv], Id = 999 });
        return mesh;
    }

    private static uint[] Ids(GeomBlock block) =>
        [.. block.Vertices!.Vertices.Select(v => ((VertexIDElement)v.GetElement(GeomUsageType.VertexID)!).Id)];

    [Fact]
    public void AddIdNumbers_SharedAndDistinctVertices_GivesTheIdsOfLegacy()
    {
        // Lines 1967-1985: vertex 1 equals vertex 0 in position and normal (its UV differs, which is not compared), so
        // it takes ID 10; vertex 2 has another normal and vertex 3 another position, so they take 11 and 12; vertex 4
        // equals vertex 2 and takes 11. The next number is 13.
        var n = Vector3.UnitZ;
        var block = Mesh([1, 2, 3, 4, 5, 6],
            (Vector3.Zero, n, Vector2.Zero),
            (Vector3.Zero, n, Vector2.One),
            (Vector3.Zero, Vector3.UnitX, Vector2.Zero),
            (Vector3.One, n, Vector2.Zero),
            (Vector3.Zero, Vector3.UnitX, Vector2.One)).Block();

        int next = GeomVertexIds.AddIdNumbers(block, 10);

        next.Should().Be(13);
        Ids(block).Should().Equal(10u, 10u, 11u, 12u, 11u);
        // insertVertexIDinFormatList: the entry goes right after the weights entry.
        block.VertexFormats!.Formats.Select(f => (uint)f.Usage).Should().Equal(1u, 2u, 3u, 4u, 5u, 10u, 6u);
    }

    [Fact]
    public void AddIdNumbers_ToleranceEdge_SharesJustInsideAndNotAtTheLimit()
    {
        // IsEqual is |x - y| < 1e-4f. Vertex 1 (0.00009f) is inside and takes ID 0; vertex 2 (0.0001f) is not below
        // 1e-4f and takes ID 1. The normal of vertex 3 is 9.0e-5 from that of vertex 0, so it takes 0. The normal of
        // vertex 4 is 1.00002e-4 from that of vertex 0 (outside), but 1e-5 from that of vertex 3, so the scan finds
        // vertex 3 and gives ID 0: the comparison is not transitive, and the first earlier match decides.
        var n = Vector3.UnitZ;
        var block = Mesh([1, 2, 3, 4, 5],
            (Vector3.Zero, n, Vector2.Zero),
            (new Vector3(0.00009f, 0f, 0f), n, Vector2.Zero),
            (new Vector3(0f, 0.0001f, 0f), n, Vector2.Zero),
            (Vector3.Zero, new Vector3(0f, 0f, 1.00009f), Vector2.Zero),
            (Vector3.Zero, new Vector3(0f, 0f, 1.0001f), Vector2.Zero)).Block();

        GeomVertexIds.AddIdNumbers(block, 0).Should().Be(2);

        Ids(block).Should().Equal(0u, 0u, 1u, 0u, 0u);
    }

    [Fact]
    public void AddIdNumbers_NegativeStart_StartsAtZero()
    {
        var block = Mesh([1, 2, 3, 4, 5], (Vector3.Zero, Vector3.UnitZ, Vector2.Zero), (Vector3.One, Vector3.UnitZ, Vector2.Zero)).Block();

        // Line 1965: nextnum = Math.Max(0, startnum).
        GeomVertexIds.AddIdNumbers(block, -5).Should().Be(2);
        Ids(block).Should().Equal(0u, 1u);
    }

    [Fact]
    public void AddIdNumbers_GeomWithIds_RenumbersEveryVertex()
    {
        // Line 1963 adds no entry when there is one; line 1985 replaces every ID.
        var block = GeomTestMesh.Triangle().Block();
        int formats = block.VertexFormats!.Count;

        GeomVertexIds.AddIdNumbers(block, 50).Should().Be(53);

        block.VertexFormats.Count.Should().Be(formats);
        Ids(block).Should().Equal(50u, 51u, 52u);
    }

    [Fact]
    public void AddIdNumbers_GeomWithoutWeights_AddsTheEntryAtTheEnd()
    {
        var block = Mesh([1, 2, 3, 4], (Vector3.Zero, Vector3.UnitZ, Vector2.Zero)).Block();

        GeomVertexIds.AddIdNumbers(block, 0);

        block.VertexFormats!.Formats.Select(f => (uint)f.Usage).Should().Equal(1u, 2u, 3u, 4u, 10u);
    }

    [Fact]
    public void AddIdNumbers_MorphMesh_IsRefused()
    {
        // isBase is Fcount > 3 (lines 246-249); a morph GEOM has position, normal and vertex ID.
        var block = Mesh([1, 2, 10], (Vector3.Zero, Vector3.UnitZ, Vector2.Zero)).Block();

        var act = () => GeomVertexIds.AddIdNumbers(block, 0);

        block.GetVertexIdState().Should().Be(GeomVertexIdState.NotBaseMesh);
        act.Should().Throw<ArgumentException>().Which.Message.Should().Be(
            "The GEOM is not a base mesh: it has 3 vertex formats, and a base mesh has more than 3. The vertex-ID tool " +
            "of TS4 MorphMaker numbers only a base mesh, and a morph mesh (position, normal and vertex ID) gets no new " +
            "IDs. Give the base mesh GEOM instead. (Parameter 'geom')");
    }

    [Fact]
    public void AddIdNumbers_GeomWithoutNormals_IsRefused()
    {
        var block = Mesh([1, 3, 4, 5], (Vector3.Zero, Vector3.UnitZ, Vector2.Zero)).Block();

        var act = () => GeomVertexIds.AddIdNumbers(block, 0);

        block.GetVertexIdState().Should().Be(GeomVertexIdState.CanAddVertexIdEntry);
        act.Should().Throw<ArgumentException>().WithMessage("Vertex 1 of the GEOM has no normal.*");
        block.VertexFormats!.Count.Should().Be(4);
    }

    [Fact]
    public void AddIdNumbers_StartNearIntMaxValue_IsRefusedAndChangesNothing()
    {
        var block = Mesh([1, 2, 3, 4, 5], (Vector3.Zero, Vector3.UnitZ, Vector2.Zero), (Vector3.One, Vector3.UnitZ, Vector2.Zero)).Block();

        var act = () => GeomVertexIds.AddIdNumbers(block, int.MaxValue - 1);

        act.Should().Throw<ArgumentOutOfRangeException>();
        block.VertexFormats!.Count.Should().Be(5);
    }

    [Fact]
    public void AddIdNumbers_SerializedAndReadAgain_KeepsTheIds()
    {
        var n = Vector3.UnitZ;
        var block = Mesh([1, 2, 3, 3, 7, 4, 5, 6],
            (Vector3.Zero, n, Vector2.Zero), (Vector3.One, n, Vector2.Zero), (Vector3.Zero, n, Vector2.One)).Block();
        GeomVertexIds.AddIdNumbers(block, 7);

        var again = new GeomBlock(block.Serialize().Span);

        Ids(again).Should().Equal(7u, 8u, 7u);
        again.VertexFormats!.Formats.Select(f => (uint)f.Usage).Should().Equal(1u, 2u, 3u, 3u, 7u, 4u, 5u, 10u, 6u);
    }

    [Fact]
    public void AddIdNumbers_TwoWeightsEntries_IsRefusedAndChangesNothing()
    {
        // insertVertexIDinFormatList (lines 1989-2014) has room for one new entry and inserts one after each weights
        // entry, so MorphMaker throws for this GEOM.
        var block = Mesh([1, 2, 3, 4, 5, 4, 5, 6], (Vector3.Zero, Vector3.UnitZ, Vector2.Zero)).Block();
        var data = block.Serialize().ToArray();

        var act = () => GeomVertexIds.AddIdNumbers(block, 0);

        block.GetVertexIdState().Should().Be(GeomVertexIdState.SeveralWeightsEntries);
        act.Should().Throw<ArgumentException>().Which.Message.Should().Be(
            "The GEOM has 2 weights entries in its vertex formats. The VertexID entry goes right after the weights " +
            "entry, and the vertex-ID tool of TS4 MorphMaker fails for a GEOM with more than one. No game GEOM has such " +
            "a list, so this GEOM is not one that the game or MorphMaker makes. Give a base mesh GEOM with one weights " +
            "entry or none. (Parameter 'geom')");
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void AddIdNumbers_TwoVertexIdEntries_GivesTheIdToBoth()
    {
        // Legacy reads both entries into one ID array (line 1322) and writes that array at each entry (line 1475).
        var block = Mesh([1, 2, 10, 4, 5, 10],
            (Vector3.Zero, Vector3.UnitZ, Vector2.Zero), (Vector3.One, Vector3.UnitZ, Vector2.Zero)).Block();

        GeomVertexIds.AddIdNumbers(block, 4);

        block.VertexFormats!.Formats.Select(f => (uint)f.Usage).Should().Equal(1u, 2u, 10u, 4u, 5u, 10u);
        block.Vertices!.Vertices.Select(v => v.Elements.OfType<VertexIDElement>().Select(e => e.Id).ToArray())
            .Should().BeEquivalentTo(new[] { new uint[] { 4, 4 }, [5, 5] }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void AddIdNumbers_EveryFormatList_OfUpTo6Entries_TakesExactlyTheListsOfLegacy()
    {
        // Every sequence of 0 to 6 usages over the 8 values of GeomUsageType (299,593 lists), as a GEOM with no vertex.
        // The oracle is a port of AddIDNumbers on an int array (see LegacyAddIdNumbersFormats). AddIdNumbers must take
        // exactly the lists for which the oracle gives a list, give that list, and leave a refused GEOM as it was; for
        // a list with no VertexID entry it must take exactly the lists that GeomBlock.AddVertexIds takes. The state of
        // GeomBlock.GetVertexIdState must be the state of the oracle's outcome.
        uint[] values = [.. Enum.GetValues<GeomUsageType>().Select(u => (uint)u)];
        values.Should().HaveCount(8);
        int cases = 0, taken = 0, disagreements = 0;
        var perState = new Dictionary<GeomVertexIdState, int>();
        var examples = new List<string>();

        foreach (uint[] usages in AllLists(values, 6))
        {
            cases++;
            var mesh = new GeomTestMesh { Usages = usages };
            var data = mesh.Build();
            var block = new GeomBlock(data);
            var (outcome, expected) = LegacyAddIdNumbersFormats([.. usages.Select(u => (int)u)]);
            var expectedState = outcome switch
            {
                LegacyOutcome.NotBase => GeomVertexIdState.NotBaseMesh,
                LegacyOutcome.HasEntry => GeomVertexIdState.HasVertexIdEntry,
                LegacyOutcome.Fails => GeomVertexIdState.SeveralWeightsEntries,
                _ => GeomVertexIdState.CanAddVertexIdEntry,
            };
            var state = block.GetVertexIdState();
            perState[state] = perState.GetValueOrDefault(state) + 1;

            int[]? actual;
            try
            {
                GeomVertexIds.AddIdNumbers(block, 0).Should().Be(0);
                actual = [.. block.VertexFormats!.Formats.Select(f => (int)f.Usage)];
                taken++;
            }
            catch (ArgumentException)
            {
                actual = block.Serialize().ToArray().AsSpan().SequenceEqual(data) ? null : [-1];
            }

            bool same = actual is null ? expected is null : expected is not null && actual.SequenceEqual(expected);
            bool agreesWithAddVertexIds = true;
            if (!usages.Contains(10u))
            {
                var other = new GeomBlock(data);
                bool addVertexIdsTakes;
                try
                {
                    other.AddVertexIds();
                    addVertexIdsTakes = true;
                }
                catch (InvalidOperationException)
                {
                    addVertexIdsTakes = false;
                }

                agreesWithAddVertexIds = addVertexIdsTakes == (actual is not null);
            }

            if (!same || !agreesWithAddVertexIds || state != expectedState)
            {
                disagreements++;
                if (examples.Count < 10)
                    examples.Add($"[{string.Join(",", usages)}]: expected [{string.Join(",", expected ?? [])}], " +
                        $"got [{string.Join(",", actual ?? [])}], agrees with AddVertexIds: {agreesWithAddVertexIds}, " +
                        $"state {state}, expected state {expectedState}");
            }
        }

        string counts = string.Join(", ", perState.OrderBy(p => p.Key).Select(p => $"{p.Key}: {p.Value}"));
        cases.Should().Be(299_593);
        taken.Should().Be(271_879);
        disagreements.Should().Be(0, string.Join("; ", examples));
        perState.GetValueOrDefault(GeomVertexIdState.NoVertexFormats).Should().Be(0, counts);
        perState.GetValueOrDefault(GeomVertexIdState.NotBaseMesh).Should().Be(585, counts);
        perState.GetValueOrDefault(GeomVertexIdState.HasVertexIdEntry).Should().Be(162_151, counts);
        perState.GetValueOrDefault(GeomVertexIdState.SeveralWeightsEntries).Should().Be(27_129, counts);
        perState.GetValueOrDefault(GeomVertexIdState.CanAddVertexIdEntry).Should().Be(109_728, counts);
    }

    /// <summary>Every sequence of 0 to <paramref name="maxLength"/> items over <paramref name="values"/>.</summary>
    private static IEnumerable<uint[]> AllLists(uint[] values, int maxLength)
    {
        for (int length = 0; length <= maxLength; length++)
        {
            var digits = new int[length];
            while (true)
            {
                yield return [.. digits.Select(d => values[d])];
                int k = length - 1;
                while (k >= 0 && ++digits[k] == values.Length)
                    digits[k--] = 0;
                if (k < 0)
                    break;
            }
        }
    }

    /// <summary>What AddIDNumbers of TS4 MorphMaker does with the format list of a GEOM with no vertex.</summary>
    private enum LegacyOutcome
    {
        /// <summary>isBase is false: AddIDNumbers throws a MeshException (line 1962).</summary>
        NotBase,

        /// <summary>The list has the entry: insertVertexIDinFormatList returns at once (line 1991).</summary>
        HasEntry,

        /// <summary>insertVertexIDinFormatList writes past its array (line 1998 or 2002).</summary>
        Fails,

        /// <summary>insertVertexIDinFormatList inserts the entry (lines 1992-2012).</summary>
        Inserts,
    }

    /// <summary>
    /// The outcome of AddIDNumbers of TS4 MorphMaker for a GEOM with no vertex, and the format list after it (null
    /// where it throws). A direct port of legacy_references/TS4MorphMaker/src/GEOM.cs on an array of usages: isBase
    /// (lines 246-249), AddIDNumbers (lines 1962-1963), hasVertexIDs (lines 265-271: false here, because the ID array
    /// of a GEOM with no vertex is empty) and insertVertexIDinFormatList (lines 1989-2014). It does not count the
    /// weights entries: a failure is the write past the array.
    /// </summary>
    private static (LegacyOutcome Outcome, int[]? Formats) LegacyAddIdNumbersFormats(int[] vertexFormatList)
    {
        if (!(vertexFormatList.Length > 3))
            return (LegacyOutcome.NotBase, null);              // line 1962: MeshException
        if (Array.IndexOf(vertexFormatList, 10) >= 0)
            return (LegacyOutcome.HasEntry, vertexFormatList); // line 1991
        var newFormat = new int[vertexFormatList.Length + 1];
        if (Array.IndexOf(vertexFormatList, 5) >= 0)
        {
            int ind = 0;
            for (int i = 0; i < vertexFormatList.Length; i++)
            {
                if (ind >= newFormat.Length)
                    return (LegacyOutcome.Fails, null);        // line 1998: IndexOutOfRangeException
                newFormat[ind] = vertexFormatList[i];
                ind += 1;
                if (vertexFormatList[i] == 5)
                {
                    if (ind >= newFormat.Length)
                        return (LegacyOutcome.Fails, null);    // line 2002: IndexOutOfRangeException
                    newFormat[ind] = 10;
                    ind += 1;
                }
            }
        }
        else
        {
            Array.Copy(vertexFormatList, newFormat, vertexFormatList.Length);
            newFormat[vertexFormatList.Length] = 10;
        }

        return (LegacyOutcome.Inserts, newFormat);
    }

    /// <summary>The scan of legacy (lines 1967-1984), written out, to compare with the grid.</summary>
    private static uint[] LegacyScan(Vector3[] positions, Vector3[] normals, int start, out int next)
    {
        var ids = new uint[positions.Length];
        int nextNumber = Math.Max(0, start);
        for (int i = 0; i < positions.Length; i++)
        {
            bool increment = true;
            for (int j = 0; j < i; j++)
            {
                if (ToleranceGrid.IsEqual(positions[i], positions[j]) && ToleranceGrid.IsEqual(normals[i], normals[j]))
                {
                    ids[i] = ids[j];
                    increment = false;
                    break;
                }
            }

            if (increment)
                ids[i] = (uint)nextNumber++;
        }

        next = nextNumber;
        return ids;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Number_RandomClusters_GivesTheIdsOfTheLegacyScan(int seed)
    {
        // Points in tight clusters around cell borders (multiples of 2e-4), so that chains of points within the
        // tolerance cross cells, with a few huge and NaN coordinates that have no cell, and normals from a small set.
        var random = new Random(seed);
        int count = 3000;
        var positions = new Vector3[count];
        var normals = new Vector3[count];
        Vector3[] normalSet = [Vector3.UnitZ, Vector3.UnitY, new Vector3(0f, 0f, 1.00005f)];
        for (int i = 0; i < count; i++)
        {
            float Coord() => (random.Next(-3, 4) * 2e-4f) + (float)((random.NextDouble() - 0.5) * 3e-4);
            positions[i] = new Vector3(Coord(), Coord(), Coord());
            if (i % 97 == 0)
                positions[i] = new Vector3(2e6f + (float)random.NextDouble(), 0f, 0f);
            if (i % 211 == 0)
                positions[i] = new Vector3(float.NaN, 0f, 0f);
            normals[i] = normalSet[random.Next(normalSet.Length)];
        }

        uint[] grid = GeomVertexIds.Number(positions, normals, 5, out int gridNext);
        uint[] scan = LegacyScan(positions, normals, 5, out int scanNext);

        grid.Should().Equal(scan);
        gridNext.Should().Be(scanNext);
    }
}
