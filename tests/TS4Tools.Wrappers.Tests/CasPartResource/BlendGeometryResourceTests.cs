using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="BlendGeometryResource"/>.
///
/// LEGACY ANALYSIS:
/// - legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 40: 0x067CAA11 = BGEO (.blendgeom); no legacy wrapper
/// - Outer header = ContexData (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 89-143)
/// - Body layout verified against all 2,388 BGEO resources of four game packages (see the class remarks). The blend map
///   rule is checked against all 4,776 BGEO resources of all packages of the same install (BlendGeometryRealDataTests).
/// - Blend map bits and index rule: legacy_references/TS4MorphMaker/src/BGEO.cs lines 126-140 and 196-206, confirmed by
///   game data (BlendGeometryRealDataTests).
/// Fixtures are synthetic and built with the same shape as game data (ContexData v3, one self key, one object, BGEO v0x600).
/// </summary>
public class BlendGeometryResourceTests
{
    private static readonly ResourceKey TestKey = new(BlendGeometryResource.TypeId, 0, 0x00141DAE149A7E57);

    private sealed record Lod(uint First, ushort[] Map, (ushort X, ushort Y, ushort Z)[] Vectors);

    /// <summary>Builds a resource the way game files are laid out.</summary>
    private static byte[] Build(
        Lod[] lods,
        uint contextVersion = 3,
        uint version = 0x600,
        uint objectCount = 1,
        int positionAdjust = 0,
        int lengthAdjust = 0,
        uint? totalVertexOverride = null,
        uint? totalVectorOverride = null,
        uint magic = BlendGeometryResource.Magic)
    {
        var body = new MemoryStream();
        var bw = new BinaryWriter(body);
        bw.Write(magic);
        bw.Write(version);
        bw.Write(lods.Length);
        bw.Write(totalVertexOverride ?? (uint)lods.Sum(l => l.Map.Length));
        bw.Write(totalVectorOverride ?? (uint)lods.Sum(l => l.Vectors.Length));
        foreach (var l in lods)
        {
            bw.Write(l.First);
            bw.Write(l.Map.Length);
            bw.Write(l.Vectors.Length);
        }
        foreach (var l in lods)
            foreach (var m in l.Map) bw.Write(m);
        foreach (var l in lods)
            foreach (var v in l.Vectors) { bw.Write(v.X); bw.Write(v.Y); bw.Write(v.Z); }
        bw.Flush();

        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(contextVersion);
        w.Write(1u); // public keys
        w.Write(0u); // external
        w.Write(0u); // delay load
        w.Write(objectCount);
        w.Write(TestKey.Instance);
        w.Write(TestKey.ResourceType);
        w.Write(TestKey.ResourceGroup);
        for (uint i = 0; i < objectCount; i++)
        {
            w.Write((uint)(20 + 16 + 8 * objectCount + positionAdjust));
            w.Write((uint)(body.Length + lengthAdjust));
        }
        w.Write(body.ToArray());
        return ms.ToArray();
    }

    private static Lod[] SampleLods() =>
    [
        new(0, [0x0E49, 0x0019, 0xFFF9, 0x0000], [(0x8000, 0x8001, 0x7FFF), (0x8002, 0x8000, 0x8000), (0x8000, 0x8000, 0x8004)]),
        new(2986, [0x042D, 0x0045], [(0x8010, 0x8000, 0x7FF0)]),
        new(3616, [0x0387], []),
        new(3976, [], [(0x8000, 0x8000, 0x8000)]),
    ];

    [Fact]
    public void TypeId_IsCorrect()
    {
        BlendGeometryResource.TypeId.Should().Be(0x067CAA11);
    }

    [Fact]
    public void Factory_IsDiscoveredForType()
    {
        var registry = new ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(BlendGeometryResourceFactory).Assembly);
        registry.GetFactory(0x067CAA11).Should().BeOfType<BlendGeometryResourceFactory>();
    }

    [Fact]
    public void Parse_ReadsAllSections()
    {
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));

        r.ContextData.Version.Should().Be(3);
        r.ContextData.PublicKeys.Should().Equal(TestKey);
        r.ContextData.ExternalKeys.Should().BeEmpty();
        r.ContextData.DelayLoadKeys.Should().BeEmpty();
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 112));
        r.Version.Should().Be(0x600);
        r.Lods.Should().Equal(
            new BlendGeometryLod(0, 4, 3), new BlendGeometryLod(2986, 2, 1),
            new BlendGeometryLod(3616, 1, 0), new BlendGeometryLod(3976, 0, 1));
        r.BlendMap.Should().HaveCount(7);
        r.BlendMap[0].Value.Should().Be(0x0E49);
        r.Vectors.Should().HaveCount(5);
        r.Vectors[0].Should().Be(new BlendVector(0x8000, 0x8001, 0x7FFF));
        r.GetLodBlendMap(1).Select(e => e.Value).Should().Equal(0x042D, 0x0045);
        r.GetLodVectors(1).Should().Equal(new BlendVector(0x8010, 0x8000, 0x7FF0));
        r.GetLodVectors(2).Should().BeEmpty();
        r.GetLodVectors(3).Should().Equal(new BlendVector(0x8000, 0x8000, 0x8000));
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = Build(SampleLods());
        var r = new BlendGeometryResource(TestKey, data);
        r.Data.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// Two LODs built with the rule of legacy_references/TS4MorphMaker/src/BGEO.cs lines 126-140 (the reader) and
    /// MakeBGEO.cs lines 299-305 (the writer), which game data confirms (see <see cref="BlendMapEntry"/>). Each value
    /// is <c>(offset &lt;&lt; 2) | flags</c>:
    /// LOD 0 has 3 vertices and 4 vectors (the last one not referenced, as in game files):
    ///   0x0003 = offset 0, position and normal: running 0, position at 0, normal at 1.
    ///   0x0000 = no flag: running stays 0.
    ///   0x000A = offset +2, normal only: running 2, normal at 2.
    /// LOD 1 has 2 vertices and 2 vectors (indexes 4 and 5). At the boundary the running index gets the 4 vectors of
    /// LOD 0: 2 + 4 = 6.
    ///   0xFFF9 = offset -2, position only: running 4.
    ///   0x0005 = offset +1, position only: running 5.
    /// With one running index and no step at the boundary, the first entry of LOD 1 would point at 0, inside LOD 0.
    /// </summary>
    private static Lod[] RuleLods() =>
    [
        new(0, [0x0003, 0x0000, 0x000A], [(0x8001, 0x8000, 0x8000), (0x8000, 0x8002, 0x8000), (0x8000, 0x8000, 0x8003), (0x8000, 0x8000, 0x8000)]),
        new(2986, [0xFFF9, 0x0005], [(0x8004, 0x8000, 0x8000), (0x8005, 0x8000, 0x8000)]),
    ];

    [Fact]
    public void BlendMapEntry_DecodesFlagsAndOffset_ByTheVerifiedRule()
    {
        var r = new BlendGeometryResource(TestKey, Build(RuleLods()));

        r.BlendMap.Select(e => (e.HasPositionDelta, e.HasNormalDelta, e.IndexOffset)).Should().Equal(
            (true, true, 0), (false, false, 0), (false, true, 2), (true, false, -2), (true, false, 1));
        r.ResolveVectorIndexes().Should().Equal(0, -1, 2, 4, 5);
    }

    [Fact]
    public void ResolveVectorIndexes_PointsAtTheVectorsOfTheOwnLod()
    {
        var r = new BlendGeometryResource(TestKey, Build(RuleLods()));
        var indexes = r.ResolveVectorIndexes();

        // LOD 1, first entry: the position delta is the first vector of LOD 1.
        r.Vectors[indexes[3]].Should().Be(r.GetLodVectors(1)[0]);
        // LOD 0, first entry: position at the index, normal at the index + 1.
        r.Vectors[indexes[0]].Should().Be(new BlendVector(0x8001, 0x8000, 0x8000));
        r.Vectors[indexes[0] + 1].Should().Be(new BlendVector(0x8000, 0x8002, 0x8000));
        // A normal-only entry has its normal delta at the index itself.
        r.Vectors[indexes[2]].Should().Be(new BlendVector(0x8000, 0x8000, 0x8003));
    }

    [Fact]
    public void ResolveVectorIndexes_LodCountsDoNotMatchBlendMap_Throws()
    {
        var r = new BlendGeometryResource(TestKey, Build(RuleLods()));
        r.BlendMap.RemoveAt(4);

        var act = () => r.ResolveVectorIndexes();
        act.Should().Throw<InvalidOperationException>().WithMessage("*vertex counts (5)*blend map count (4)*");
    }

    [Fact]
    public void ResolveVectorIndexes_LodVectorCountsDoNotMatchVectors_Throws()
    {
        // Without the check, the indexes lie inside the list but point at vectors of another LOD: 0, -1, 2, 4.
        var r = new BlendGeometryResource(TestKey, Build(RuleLods()));
        r.Vectors.RemoveAt(5);
        r.BlendMap.RemoveAt(4);
        r.Lods[1] = r.Lods[1] with { VertexCount = 1 };

        var act = () => r.ResolveVectorIndexes();
        act.Should().Throw<InvalidOperationException>().WithMessage("*vector counts (6)*vector count (5)*");
    }

    [Fact]
    public void ResolveVectorIndexes_NegativeIndex_TheMessageUsesTheInvariantCulture()
    {
        // A culture that writes another minus sign (U+2212) must not change the message.
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "\u2212";
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            var r = new BlendGeometryResource(TestKey, Build([new(0, [0xFFFD], [(0x8000, 0x8000, 0x8000)])]));

            var act = () => r.ResolveVectorIndexes();
            act.Should().Throw<ResourceFormatException>().WithMessage("*vector index -1,*");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void ResolveVectorIndexes_EntryWithNoFlag_IndexOutsideVectors_IsMinusOneAndDoesNotThrow()
    {
        // 0x0014: no flag, offset +5, so the running index is 5 and the list has 1 vector. The entry uses no vector,
        // so it is not damaged data. 0xFFED: position only, offset -5, back at index 0.
        var r = new BlendGeometryResource(TestKey, Build([new(0, [0x0014, 0xFFED], [(0x8000, 0x8000, 0x8000)])]));

        r.ResolveVectorIndexes().Should().Equal(-1, 0);
    }

    /// <summary>Flagged entries whose vectors do not lie inside <see cref="BlendGeometryResource.Vectors"/>.</summary>
    public static TheoryData<ushort[], int> DamagedMaps => new()
    {
        // One vertex, position only, offset -1: index -1 (the value that means "no flag" for other entries).
        { [0xFFFD], 0 },
        // Second entry, position only, offset +2: index 2, past the end of the 2 vectors.
        { [0x0001, 0x0009], 1 },
        // Second entry, position and normal, offset +1: index 1, its normal at 2 is past the end.
        { [0x0001, 0x0007], 1 },
    };

    [Theory]
    [MemberData(nameof(DamagedMaps))]
    public void ResolveVectorIndexes_IndexOutsideVectors_ThrowsFormatException(ushort[] map, int badEntry)
    {
        var r = new BlendGeometryResource(TestKey, Build([new(0, map, [(0x8000, 0x8000, 0x8000), (0x8000, 0x8000, 0x8000)])]));

        var act = () => r.ResolveVectorIndexes();
        act.Should().Throw<ResourceFormatException>().WithMessage($"*entry {badEntry} *");
    }

    // The two cases of the planned difference from MorphMaker (BGEO.cs lines 129-137). No game resource has them,
    // so only these tests keep the rule: the vectors of each LOD follow the vectors of the LOD before it.
    [Fact]
    public void ResolveVectorIndexes_LodWithNoVertex_StillStepsOverItsVectors()
    {
        var one = ((ushort)1, (ushort)2, (ushort)3);
        var r = new BlendGeometryResource(TestKey, Build(
        [
            new Lod(0, [0x0001], [one]),
            new Lod(0, [], [one, one]),
            new Lod(0, [0x0001], [one]),
        ]));

        r.ResolveVectorIndexes().Should().Equal(0, 3);
    }

    [Fact]
    public void ResolveVectorIndexes_FifthLodLargerThanTheFourth_KeepsItsOwnBoundary()
    {
        // MorphMaker caps its LOD counter at 3, so in a fifth LOD it tests for a boundary with the vertex count of
        // the fourth. The fifth LOD here has 2 vertices and the fourth has 1: MorphMaker steps once more at the
        // second vertex and gives 6, which is outside the 6 vectors. Five LODs of one size give the same indexes
        // both ways, so they do not show the difference.
        var one = ((ushort)1, (ushort)2, (ushort)3);
        Lod[] lods =
        [
            .. Enumerable.Range(0, 4).Select(_ => new Lod(0, [0x0001], [one])),
            new Lod(0, [0x0001, 0x0005], [one, one]),
        ];
        var r = new BlendGeometryResource(TestKey, Build(lods));

        r.ResolveVectorIndexes().Should().Equal(0, 1, 2, 3, 4, 5);
    }

    [Fact]
    public void ResolveVectorIndexes_EntryWithNoFlag_IsMinusOneEvenWithAnOffset()
    {
        // 0x0004: no flag, offset +1. The offset still moves the running index (BGEO.cs line 139).
        var r = new BlendGeometryResource(TestKey, Build([new(0, [0x0004, 0x0001], [(0x8000, 0x8000, 0x8000), (0x8001, 0x8000, 0x8000)])]));

        r.ResolveVectorIndexes().Should().Equal(-1, 1);
    }

    [Fact]
    public void ToString_ShowsRawValuesInHex()
    {
        new BlendMapEntry(0x0E49).ToString().Should().Be("0x0E49 (position, offset +914)");
        new BlendMapEntry(0xFFFB).ToString().Should().Be("0xFFFB (position, normal, offset -2)");
        new BlendMapEntry(0x000A).ToString().Should().Be("0x000A (normal, offset +2)");
        new BlendMapEntry(0x0000).ToString().Should().Be("0x0000 (no delta, offset 0)");
        new BlendVector(0x8000, 0x8001, 0x7FFF).ToString().Should().Be("(0x8000, 0x8001, 0x7FFF)");
    }

    [Fact]
    public void CreateEmpty_SerializesToParsableResource()
    {
        var r = (BlendGeometryResource)new BlendGeometryResourceFactory().CreateEmpty(TestKey);
        r.ContextData.Version.Should().Be(BlendGeometryResource.SupportedContextVersion);
        r.ContextData.PublicKeys.Should().Equal(TestKey);
        r.Lods.Should().BeEmpty();

        var bytes = r.Data.ToArray();
        bytes.Should().HaveCount(20 + 16 + 8 + 20);
        var again = new BlendGeometryResource(TestKey, bytes);
        again.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Edit_AddVectorToLod_RoundTripsThroughParse()
    {
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        r.Vectors.Insert(4, new BlendVector(1, 2, 3)); // after LOD 1's only vector (LOD 0 owns 0-2)
        r.Lods[1] = r.Lods[1] with { VectorCount = 2 };

        var again = new BlendGeometryResource(TestKey, r.Data);
        again.Vectors.Should().HaveCount(6);
        again.GetLodVectors(1).Should().Equal(new BlendVector(0x8010, 0x8000, 0x7FF0), new BlendVector(1, 2, 3));
    }

    [Fact]
    public void Serialize_ReplacesObjectDataWithTheWrittenEntry()
    {
        // The object entry is derived from the content, so a hand edit to it must not linger as if it were written.
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        r.ContextData.ObjectData[0] = new ContextObjectEntry(1, 2);
        r.ContextData.ObjectData.Add(new ContextObjectEntry(3, 4));
        r.Vectors.Add(new BlendVector(1, 2, 3)); // LOD 3 owns the last vector range
        r.Lods[3] = r.Lods[3] with { VectorCount = 2 };

        var bytes = r.Data.ToArray();

        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 118));
        new BlendGeometryResource(TestKey, bytes).ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 118));
    }

    [Fact]
    public void Data_OfUnchangedResource_LeavesObjectDataAlone()
    {
        // Reading the data must not disturb state that already matches what is written.
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        var before = r.ContextData.ObjectData;

        _ = r.Data;

        r.ContextData.ObjectData.Should().BeSameAs(before);
    }

    [Theory]
    [InlineData(4u, 0x600u)]
    [InlineData(3u, 0x700u)]
    public void Serialize_RefusesVersionsParseWouldRefuse(uint contextVersion, uint version)
    {
        // Only one layout is known: writing it under another version number would not read back.
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        r.ContextData.Version = contextVersion;
        r.Version = version;

        var act = () => r.Data;
        act.Should().Throw<InvalidOperationException>().WithMessage("*version*");
    }

    [Fact]
    public void RoundTrip_KeepsEachKeyInItsOwnList()
    {
        // Source: SimModifierResource.cs lines 114-122 and 131-139: public, then external, then delay-load keys,
        // each in ITG order.
        var public2 = new ResourceKey(0x11111111, 0x22222222, 0x3333333333333333);
        var external = new ResourceKey(0x44444444, 0x55555555, 0x6666666666666666);
        var delayLoad = new ResourceKey(0x77777777, 0x88888888, 0x9999999999999999);
        var r = (BlendGeometryResource)new BlendGeometryResourceFactory().CreateEmpty(TestKey);
        r.ContextData.PublicKeys.Add(public2);
        r.ContextData.ExternalKeys.Add(external);
        r.ContextData.DelayLoadKeys.Add(delayLoad);

        var bytes = r.Data.ToArray();

        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)).Should().Be(2);
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8)).Should().Be(1);
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12)).Should().Be(1);
        BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(20)).Should().Be(TestKey.Instance);
        BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(36)).Should().Be(public2.Instance);
        BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(52)).Should().Be(external.Instance);
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(60)).Should().Be(external.ResourceType);
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(64)).Should().Be(external.ResourceGroup);
        BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(68)).Should().Be(delayLoad.Instance);

        var again = new BlendGeometryResource(TestKey, bytes);
        again.ContextData.PublicKeys.Should().Equal(TestKey, public2);
        again.ContextData.ExternalKeys.Should().Equal(external);
        again.ContextData.DelayLoadKeys.Should().Equal(delayLoad);
        again.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void GetLodVectors_ReturnsACopyTakenAtTheCall()
    {
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        var lod0 = r.GetLodVectors(0);

        r.Vectors.Insert(0, new BlendVector(9, 9, 9));

        lod0.Should().Equal(
            new BlendVector(0x8000, 0x8001, 0x7FFF), new BlendVector(0x8002, 0x8000, 0x8000), new BlendVector(0x8000, 0x8000, 0x8004));
    }

    [Fact]
    public void GetLodBlendMap_ClampsToTheEntriesThatExist()
    {
        // LOD counts can be edited apart from the lists; the per-LOD view must not throw on the mismatch.
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        r.Lods[1] = r.Lods[1] with { VertexCount = 100 };

        r.GetLodBlendMap(1).Select(e => e.Value).Should().Equal(0x042D, 0x0045, 0x0387);
        r.GetLodBlendMap(3).Should().BeEmpty();
    }

    [Fact]
    public void CreateEmpty_ObjectDataMatchesTheWrittenEntry()
    {
        var r = (BlendGeometryResource)new BlendGeometryResourceFactory().CreateEmpty(TestKey);
        _ = r.Data;
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 20));
    }

    [Fact]
    public void Serialize_RejectsLodCountsThatDoNotMatchLists()
    {
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        r.BlendMap.Add(new BlendMapEntry(0));

        var act = () => r.Data;
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void GetLodBlendMap_RejectsBadIndex()
    {
        var r = new BlendGeometryResource(TestKey, Build(SampleLods()));
        var act = () => r.GetLodBlendMap(4);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(2u, 0x600u)]
    [InlineData(4u, 0x600u)]
    [InlineData(3u, 0x300u)]
    [InlineData(3u, 0x700u)]
    public void Parse_RefusesUnverifiedVersions(uint contextVersion, uint version)
    {
        var data = Build(SampleLods(), contextVersion: contextVersion, version: version);
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_RejectsTruncatedHeader()
    {
        var act = () => new BlendGeometryResource(TestKey, new byte[] { 3, 0, 0, 0, 1, 0 });
        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_RejectsHugeKeyCount()
    {
        var data = Build(SampleLods());
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 0xFFFFFFFF);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), 0xFFFFFFFF);
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Parse_RejectsUnexpectedObjectCount(uint objectCount)
    {
        var data = Build(SampleLods(), objectCount: objectCount);
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(-4, 0)]
    [InlineData(0, -2)]
    [InlineData(0, 100)]
    [InlineData(0, int.MaxValue)]
    public void Parse_RejectsObjectEntryNotCoveringBody(int positionAdjust, int lengthAdjust)
    {
        var data = Build(SampleLods(), positionAdjust: positionAdjust, lengthAdjust: lengthAdjust);
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_RejectsBadMagic()
    {
        var data = Build(SampleLods(), magic: 0x4D4F4547); // "GEOM"
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(8u, 5u)]           // header totals larger than the data
    [InlineData(0xFFFFFFFFu, 5u)]  // overflow-sized vertex count
    [InlineData(7u, 0xFFFFFFFFu)]  // overflow-sized vector count
    public void Parse_RejectsTotalsThatDoNotMatchSize(uint vertices, uint vectors)
    {
        var data = Build(SampleLods(), totalVertexOverride: vertices, totalVectorOverride: vectors);
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_RejectsLodCountsThatDoNotSumToTotals()
    {
        // Keep the body size but move bytes between the totals: 3 more vertices (6 bytes) == 1 fewer vector (6 bytes).
        var data = Build(SampleLods(), totalVertexOverride: 10, totalVectorOverride: 4);
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*LOD counts*");
    }

    [Fact]
    public void Parse_RejectsTruncatedBody()
    {
        // The object entry agrees with the truncated length, so the body size check is what rejects it.
        var full = Build(SampleLods(), lengthAdjust: -1);
        var data = full.AsSpan(0, full.Length - 1).ToArray();
        var act = () => new BlendGeometryResource(TestKey, data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*describes*");
    }

    /// <summary>
    /// The shape that MakeBGEO writes (legacy_references/TS4MorphMaker/src/MakeBGEO.cs): 4 LODs, the two LODs without
    /// vertices written as (0, 0, 0) (BGEO.cs line 184). The map is worked out by hand from BGEO.cs lines 126-140 and
    /// 326-330:
    ///   LOD 0 (3 vertices, 3 vectors): 0x0003 = offset 0, position and normal: vectors 0 and 1.
    ///   0x0000 = no flag. 0x0009 = offset +2, position: running 2, vector 2.
    ///   LOD 1 (2 vertices, 3 vectors): the running index gets the 3 vectors of LOD 0: 2 + 3 = 5.
    ///   0xFFFA = -6 >> 2 = offset -2, normal only: running 3, vector 3.
    ///   0x0007 = offset +1, position and normal: running 4, vectors 4 and 5.
    /// </summary>
    private static Lod[] MakeBgeoLods() =>
    [
        new(0, [0x0003, 0x0000, 0x0009], [(0x8001, 0x8000, 0x8000), (0x8000, 0x8001, 0x8000), (0x8002, 0x8000, 0x8000)]),
        new(100, [0xFFFA, 0x0007], [(0x8000, 0x8003, 0x8000), (0x8004, 0x8000, 0x8000), (0x8000, 0x8005, 0x8000)]),
        new(0, [], []),
        new(0, [], []),
    ];

    [Fact]
    public void MakeBgeoShape_ResolvesTheIndexesOfMorphMaker_AndRoundTrips()
    {
        var data = Build(MakeBgeoLods());

        var r = new BlendGeometryResource(TestKey, data);

        r.ContextData.PublicKeys.Should().Equal(TestKey);
        // Header 20 + 16 (key) + 8 (object entry) = 44. Body 20 + 4 * 12 + 5 * 2 + 6 * 6 = 114.
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 114));
        r.Lods.Should().Equal(
            new BlendGeometryLod(0, 3, 3), new BlendGeometryLod(100, 2, 3),
            new BlendGeometryLod(0, 0, 0), new BlendGeometryLod(0, 0, 0));
        r.ResolveVectorIndexes().Should().Equal(0, -1, 2, 3, 4);
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    // BGEO.cs lines 326-330: offset = (short)(value >> 2), position flag bit 0, normal flag bit 1.
    [InlineData((ushort)0x8003, -8192, true, true)]
    [InlineData((ushort)0x7FFD, 8191, true, false)]
    [InlineData((ushort)0xFFFC, -1, false, false)]
    public void BlendMapEntry_Limits_FollowMorphMaker(ushort value, int offset, bool position, bool normal)
    {
        var entry = new BlendMapEntry(value);

        entry.IndexOffset.Should().Be(offset);
        entry.HasPositionDelta.Should().Be(position);
        entry.HasNormalDelta.Should().Be(normal);
    }

    [Theory]
    // BGEO.cs lines 394-402: Convert.ToInt32(v * 8000f) ^ 0x8000, low 16 bits. A value times 8000 is rounded half to
    // even. 1/128 * 8000 = 62.5 -> 62 (0x3E), 3/128 * 8000 = 187.5 -> 188 (0xBC), -1/128 * 8000 = -62.5 -> -62, whose
    // low 16 bits are 0xFFC2 and give 0x7FC2 after the sign bit flips.
    [InlineData(0f, (ushort)0x8000)]
    [InlineData(0.0078125f, (ushort)0x803E)]
    [InlineData(0.0234375f, (ushort)0x80BC)]
    [InlineData(-0.0078125f, (ushort)0x7FC2)]
    [InlineData(0.125f, (ushort)0x83E8)]
    [InlineData(-0.125f, (ushort)0x7C18)]
    [InlineData(4.0959f, (ushort)0xFFFF)]
    [InlineData(-4.096f, (ushort)0x0000)]
    public void BlendVector_TryFromDelta_FollowsMorphMaker(float delta, ushort raw)
    {
        BlendVector.TryFromDelta(delta, 0f, delta, out var v).Should().BeTrue();

        v.Should().Be(new BlendVector(raw, 0x8000, raw));
    }

    [Theory]
    [InlineData(4.096f)]
    [InlineData(-4.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(1e30f)]
    public void BlendVector_TryFromDelta_RefusesWhatMorphMakerWrapsOrThrowsOn(float delta)
    {
        // MorphMaker wraps 4.096 (32768) to 0x0000 and throws OverflowException for NaN and 1e30.
        BlendVector.TryFromDelta(0f, delta, 0f, out var v).Should().BeFalse();

        v.Should().Be(default(BlendVector));
    }

    [Fact]
    public void BlendVector_ToDelta_DividesTheSignedValueByTheScale()
    {
        // BGEO.cs lines 351-365: (raw ^ 0x8000) as signed 16 bit, divided by 8000.
        var (x, y, z) = new BlendVector(0x83E8, 0x7C18, 0x8000).ToDelta();

        x.Should().Be(0.125f);
        y.Should().Be(-0.125f);
        z.Should().Be(0f);
        new BlendVector(0xFFFF, 0x0000, 0x8001).ToDelta().Should().Be((32767 / 8000f, -32768 / 8000f, 1 / 8000f));
    }

    [Fact]
    public void BlendVector_ToDelta_IsTheInverseForEveryRawValue()
    {
        for (int raw = 0; raw <= ushort.MaxValue; raw++)
        {
            var (x, _, _) = new BlendVector((ushort)raw, 0x8000, 0x8000).ToDelta();
            BlendVector.TryFromDelta(x, 0f, 0f, out var v).Should().BeTrue();
            v.X.Should().Be((ushort)raw);
        }
    }
}
