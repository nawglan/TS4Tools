using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MeshChunks;

/// <summary>
/// Tests of <see cref="GeomBlock.AddVertexIds"/>. The expected place of the entry comes from TS4 MorphMaker
/// (legacy_references/TS4MorphMaker/src/GEOM.cs lines 1989-2014: right after the weights entry, else at the end) and
/// from the game data: in 31,728 GEOM resources of six game packages (December 2026), the 382 that have a VertexID
/// entry have it right after the weights entry. The bytes are written by hand, never by the class under test.
/// </summary>
public class GeomBlockAddVertexIdsTests
{
    private const uint Weights = (uint)GeomUsageType.Weights;
    private const uint VertexId = (uint)GeomUsageType.VertexID;

    // The order of most game GEOM resources: position, normal, two UV sets, color, bone assignment, weights, tangent
    private static readonly uint[] GameOrder = [1, 2, 3, 3, 7, 4, 5, 6];
    private static readonly uint[] GameOrderWithIds = [1, 2, 3, 3, 7, 4, 5, 10, 6];

    private static readonly ResourceKey GeomKey = new(0x015A1849, 0, 0x99);

    public static TheoryData<uint> Versions =>
        [GeomBlock.Version5, GeomBlock.Version12, GeomBlock.Version13, GeomBlock.Version14, GeomBlock.Version15];

    /// <summary>
    /// Builds a chunk with three vertices of the given formats (or <paramref name="vertexCount"/> = 0 vertices and no
    /// face index), one face, one bone hash, one TGI entry and the empty lists of the version. A VertexID element of
    /// vertex i holds <paramref name="ids"/>[i] (0 when no IDs are given).
    /// </summary>
    private static byte[] Build(uint version, uint[] usages, uint[]? ids = null, int vertexCount = 3)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);

        w.Write("GEOM"u8.ToArray());
        w.Write(version);
        long tgiOffsetPos = ms.Position;
        w.Write(0u);
        w.Write(0u);
        w.Write(0u);         // shader
        w.Write(0x11u);      // merge group
        w.Write(0x22u);      // sort order
        w.Write(vertexCount);

        w.Write(usages.Length);
        foreach (uint usage in usages)
        {
            // Data type and size of each usage (s4pi GEOM.cs lines 256-311; weights are 4 floats in version 5)
            (uint type, byte size) = usage switch
            {
                1 or 2 => (1u, (byte)12),
                3 => (1u, (byte)8),
                4 => (2u, (byte)4),
                5 => version == GeomBlock.Version5 ? (1u, (byte)16) : (2u, (byte)4),
                6 => (1u, (byte)12),
                7 => (3u, (byte)4),
                10 => (4u, (byte)4),
                _ => throw new ArgumentOutOfRangeException(nameof(usages)),
            };
            w.Write(usage); w.Write(type); w.Write(size);
        }

        for (int i = 0; i < vertexCount; i++)
        {
            // j counts the formats without the VertexID entry, so that the other elements have the same values with
            // and without it
            int j = -1;
            foreach (uint usage in usages)
            {
                if (usage != VertexId)
                    j++;
                switch (usage)
                {
                    case 1: case 2: case 6: w.Write(i + 1f); w.Write(j * 0.5f); w.Write(-i - j - 0.25f); break;
                    case 3: w.Write(i * 0.125f); w.Write(j * 0.0625f); break;
                    case 4: w.Write((byte)i); w.Write((byte)1); w.Write((byte)2); w.Write((byte)3); break;
                    case 5 when version == GeomBlock.Version5:
                        w.Write(0.5f); w.Write(0.25f); w.Write(0.125f); w.Write(0.125f); break;
                    case 5: w.Write((byte)128); w.Write((byte)64); w.Write((byte)(32 + i)); w.Write((byte)(32 - i)); break;
                    case 7: w.Write(0x11223344 + i + j); break;
                    case 10: w.Write(ids?[i] ?? 0u); break;
                }
            }
        }

        w.Write(1); w.Write((byte)2);           // one face index size: 2 bytes
        if (vertexCount == 0)
        {
            w.Write(0);
        }
        else
        {
            w.Write(3); w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)2);
        }

        if (version == GeomBlock.Version5)
        {
            w.Write(7);                          // skin index
        }
        else
        {
            w.Write(0);                          // UV stitches
            if (version >= GeomBlock.Version13)
                w.Write(0);                      // seam stitches
            w.Write(0);                          // slot rays
        }

        w.Write(1); w.Write(0x6FAF7238u);        // bone hashes
        if (version >= GeomBlock.Version15)
            w.Write(0);                          // geometry states

        long tgiStart = ms.Position;
        w.Write(1);
        w.Write(0x00B2D882u); w.Write(0u); w.Write(0x44197BC66DBFC80DUL);
        long end = ms.Position;

        ms.Position = tgiOffsetPos;
        w.Write((uint)(tgiStart - (tgiOffsetPos + 4)));
        w.Write((uint)(end - tgiStart));
        return ms.ToArray();
    }

    // A GEOM resource as the game stores it: RCOL version 3, one public chunk, no external key, the chunk key, the
    // index entry and the chunk at 0x2C (GenericRCOLResource.cs lines 104-140).
    private static byte[] GeomRcol(byte[] chunk)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(3u); w.Write(1u); w.Write(0u); w.Write(0u); w.Write(1u);
        w.Write(0x99UL); w.Write(0x015A1849u); w.Write(0u);
        w.Write(0x2Cu); w.Write(chunk.Length);
        w.Write(chunk);
        return ms.ToArray();
    }

    private static uint[] Usages(GeomBlock block) => [.. block.VertexFormats!.Formats.Select(f => (uint)f.Usage)];

    private static void SetIds(GeomBlock block, uint[] ids)
    {
        for (int i = 0; i < ids.Length; i++)
            ((VertexIDElement)block.Vertices![i].GetElement(GeomUsageType.VertexID)!).Id = ids[i];
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void WithWeights_AddsTheEntryRightAfterTheWeights_AndAnIdOf0ToEveryVertex(uint version)
    {
        var original = new GeomBlock(Build(version, GameOrder));
        var block = new GeomBlock(Build(version, GameOrder));
        int sizeBefore = block.VertexFormats!.CalculateVertexSize();

        block.AddVertexIds();

        Usages(block).Should().Equal(GameOrderWithIds);
        block.VertexFormats.CalculateVertexSize().Should().Be(sizeBefore + 4);
        block.Vertices!.FormatList.Should().BeSameAs(block.VertexFormats);
        for (int i = 0; i < block.VertexCount; i++)
        {
            var elements = block.Vertices[i].Elements;
            elements.Select(e => (uint)e.Usage).Should().Equal(GameOrderWithIds);
            elements[7].Should().BeOfType<VertexIDElement>().Which.Id.Should().Be(0);
            elements.Where(e => e.Usage != GeomUsageType.VertexID).Should().Equal(original.Vertices![i].Elements);
        }

        block.Serialize().ToArray().Should().Equal(Build(version, GameOrderWithIds));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void WithoutWeights_AddsTheEntryAtTheEnd(uint version)
    {
        uint[] usages = [1, 2, 3, 7];
        var block = new GeomBlock(Build(version, usages));

        block.AddVertexIds();

        Usages(block).Should().Equal(1u, 2u, 3u, 7u, VertexId);
        block.Vertices!.Vertices.Should().AllSatisfy(v => v.Elements[^1].Should().Be(new VertexIDElement(0)));
        block.Serialize().ToArray().Should().Equal(Build(version, [1, 2, 3, 7, VertexId]));
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void IdsSet_SerializeAndReadAgain_GivesTheIds_AndEveryOtherFieldUnchanged(uint version)
    {
        uint[] ids = [5, 0xFFFFFFFE, 5];
        var block = new GeomBlock(Build(version, GameOrder));
        block.AddVertexIds();
        SetIds(block, ids);

        var written = block.Serialize().ToArray();
        var again = new GeomBlock(written);

        written.Should().Equal(Build(version, GameOrderWithIds, ids));
        again.Version.Should().Be(version);
        Usages(again).Should().Equal(GameOrderWithIds);
        again.Vertices!.Vertices.Select(v => ((VertexIDElement)v.GetElement(GeomUsageType.VertexID)!).Id).Should().Equal(ids);
        again.Faces!.Faces.Should().Equal(new GeomFace(0, 1, 2));
        again.BoneHashes!.Hashes.Should().Equal(0x6FAF7238u);
        again.TgiBlocks.Should().Equal(new RcolTgiBlock(0x44197BC66DBFC80DUL, 0x00B2D882, 0));
        again.Serialize().ToArray().Should().Equal(written);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void ThroughTheGeomResource_TheEditShowsInData(uint version)
    {
        uint[] ids = [1, 2, 1];
        var resource = (RcolResource)new GeomResourceFactory().Create(GeomKey, GeomRcol(Build(version, GameOrder)));
        var block = (GeomBlock)resource.Chunks[0].Block;

        block.AddVertexIds();
        SetIds(block, ids);

        // The RCOL writer serializes the chunk at each read of Data and stores the new chunk length in its index
        resource.Data.ToArray().Should().Equal(GeomRcol(Build(version, GameOrderWithIds, ids)));
        var reloaded = (RcolResource)new GeomResourceFactory().Create(GeomKey, resource.Data);
        var again = (GeomBlock)reloaded.Chunks[0].Block;
        again.Vertices!.Vertices.Select(v => ((VertexIDElement)v.GetElement(GeomUsageType.VertexID)!).Id).Should().Equal(ids);
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void AGeomThatHasIds_IsRefused_AndNotChanged(uint version)
    {
        var data = Build(version, GameOrderWithIds, [3, 4, 5]);
        var block = new GeomBlock(data);

        var action = block.AddVertexIds;

        action.Should().Throw<InvalidOperationException>().WithMessage(
            "GEOM: VertexFormats already has a VertexID entry (entry 7). AddVertexIds adds the entry only to a GEOM " +
            "that has none. Set the IDs with VertexIDElement.Id.");
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void ANewBlock_IsRefused_AndNotChanged()
    {
        // D-0026: a format list with the VertexID entry alone is a form that neither the game nor TS4 MorphMaker
        // makes (AddIDNumbers refuses a mesh that is not a base mesh before it inserts the entry, GEOM.cs line 1962).
        var block = new GeomBlock();

        var action = block.AddVertexIds;

        block.GetVertexIdRefusal().Should().StartWith("The GEOM has no vertex formats");
        action.Should().Throw<InvalidOperationException>().WithMessage(
            "AddVertexIds adds no VertexID entry. The GEOM has no vertex formats (a new GeomBlock has none). A format " +
            "list with the VertexID entry alone is a form that neither the game nor TS4 MorphMaker makes: MorphMaker " +
            "numbers only a base mesh read from a file, with more than 3 vertex formats. Load a base mesh GEOM.");
        block.VertexFormats.Should().BeNull();
        block.Vertices.Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void AGeomWithThreeFormatsOrFewer_IsRefused_AndNotChanged(uint version)
    {
        // isBase is Fcount > 3 (GEOM.cs lines 246-249), and AddIDNumbers checks it first (line 1962).
        foreach (uint[] usages in new uint[][] { [1, 2, 5], [1, 2], [1] })
        {
            var data = Build(version, usages);
            var block = new GeomBlock(data);

            var action = block.AddVertexIds;

            action.Should().Throw<InvalidOperationException>().WithMessage(
                $"AddVertexIds adds no VertexID entry. The GEOM is not a base mesh: it has {usages.Length} vertex " +
                "formats, and a base mesh has more than 3. The vertex-ID tool of TS4 MorphMaker numbers only a base " +
                "mesh, and a morph mesh (position, normal and vertex ID) gets no new IDs.");
            block.Serialize().ToArray().Should().Equal(data);
        }
    }

    [Theory]
    [MemberData(nameof(Versions))]
    public void AGeomWithTwoWeightsEntries_IsRefused_AndNotChanged(uint version)
    {
        // insertVertexIDinFormatList (GEOM.cs lines 1989-2014) inserts an entry after each weights entry into an
        // array with room for one, so MorphMaker throws for this list and makes no form of it.
        uint[] usages = [1, 2, 3, 4, 5, 4, 5, 6];
        var data = Build(version, usages);
        var block = new GeomBlock(data);

        var action = block.AddVertexIds;

        action.Should().Throw<InvalidOperationException>().WithMessage(
            "AddVertexIds adds no VertexID entry. The GEOM has 2 weights entries in its vertex formats. The VertexID " +
            "entry goes right after the weights entry, and the vertex-ID tool of TS4 MorphMaker fails for a GEOM with " +
            "more than one; no game GEOM has such a list either.");
        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void EveryFormatList_OfUpTo6Entries_GetsTheEntryExactlyWhereLegacyPutsIt()
    {
        // Every sequence of 0 to 6 usages over the 8 values of GeomUsageType (299,593 lists), as a version 0x0E GEOM
        // with no vertex. The oracle is a port of the legacy lines on an int array; AddVertexIds must take exactly the
        // lists for which the oracle gives a list and that have no VertexID entry (it does not renumber), and give
        // that list. GetVertexIdRefusal must be null exactly where the oracle gives a list.
        uint[] values = [.. Enum.GetValues<GeomUsageType>().Select(u => (uint)u)];
        values.Should().HaveCount(8);
        int cases = 0, taken = 0, disagreements = 0;
        var examples = new List<string>();

        foreach (uint[] usages in AllLists(values, 6))
        {
            cases++;
            var data = Build(GeomBlock.Version14, usages, vertexCount: 0);
            var block = new GeomBlock(data);
            int[]? legacy = LegacyAddIdNumbersFormats([.. usages.Select(u => (int)u)]);
            int[]? expected = usages.Contains(VertexId) ? null : legacy;

            bool refusalAgrees = (block.GetVertexIdRefusal() is null) == (legacy is not null);
            int[]? actual;
            try
            {
                block.AddVertexIds();
                actual = [.. Usages(block).Select(u => (int)u)];
                taken++;
                // The new form must also serialize and read back as the same list
                var again = new GeomBlock(block.Serialize().Span);
                if (!Usages(again).SequenceEqual(Usages(block)))
                    actual = null;
            }
            catch (InvalidOperationException)
            {
                actual = block.Serialize().ToArray().AsSpan().SequenceEqual(data) ? null : [-1];
            }

            bool same = actual is null ? expected is null : expected is not null && actual.SequenceEqual(expected);
            if (!same || !refusalAgrees)
            {
                disagreements++;
                if (examples.Count < 10)
                    examples.Add($"[{string.Join(",", usages)}]: expected [{string.Join(",", expected ?? [])}], " +
                        $"got [{string.Join(",", actual ?? [])}], refusal agrees: {refusalAgrees}");
            }
        }

        cases.Should().Be(299_593);
        taken.Should().Be(109_728);
        disagreements.Should().Be(0, string.Join("; ", examples));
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

    /// <summary>
    /// The format list after AddIDNumbers of TS4 MorphMaker for a GEOM with no vertex, or null where it throws. A
    /// direct port of legacy_references/TS4MorphMaker/src/GEOM.cs on an array of usages: isBase (lines 246-249),
    /// AddIDNumbers (lines 1962-1963), hasVertexIDs (lines 265-271: false here, because the ID array of a GEOM with no
    /// vertex is empty) and insertVertexIDinFormatList (lines 1989-2014).
    /// </summary>
    private static int[]? LegacyAddIdNumbersFormats(int[] vertexFormatList)
    {
        if (!(vertexFormatList.Length > 3))
            return null;                                       // line 1962: MeshException
        if (Array.IndexOf(vertexFormatList, 10) >= 0)
            return vertexFormatList;                           // line 1991
        var newFormat = new int[vertexFormatList.Length + 1];
        if (Array.IndexOf(vertexFormatList, 5) >= 0)
        {
            int ind = 0;
            for (int i = 0; i < vertexFormatList.Length; i++)
            {
                if (ind >= newFormat.Length)
                    return null;                               // line 1998: IndexOutOfRangeException
                newFormat[ind] = vertexFormatList[i];
                ind += 1;
                if (vertexFormatList[i] == 5)
                {
                    if (ind >= newFormat.Length)
                        return null;                           // line 2002: IndexOutOfRangeException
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

        return newFormat;
    }
}
