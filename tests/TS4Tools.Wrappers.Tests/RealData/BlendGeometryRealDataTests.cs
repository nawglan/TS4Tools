// Source: legacy s4pi has no BGEO (0x067CAA11) parser. The rule under test is the one of
// legacy_references/TS4MorphMaker/src/BGEO.cs lines 126-140 (the running vector index of the reader) and
// legacy_references/TS4MorphMaker/src/PreviewControl.cs lines 305-316 (which vector each flag uses).

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Checks the blend map rule of <see cref="BlendMapEntry"/> against every BGEO resource of the game install (issue
/// #104). Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class BlendGeometryRealDataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task ResolveVectorIndexes_StaysInsideTheLod_AndSharesNoVector()
    {
        var dirs = new[] { RealDataCorpus.GameDir, RealDataCorpus.PacksDir }.Where(Directory.Exists).Distinct().ToList();
        Assert.SkipWhen(dirs.Count == 0, "game not installed");
        var files = dirs.SelectMany(d => Directory.EnumerateFiles(d, "*.package", SearchOption.AllDirectories))
            .Distinct().ToList();

        int resources = 0, oneRunningIndexFails = 0, threw = 0;
        long flags = 0, vectors = 0, unreferenced = 0;
        var failures = new List<string>();
        foreach (var file in files)
        {
            await using var package = await DbpfPackage.OpenAsync(file);
            foreach (var entry in package.FindAll(e => e.Key.ResourceType == BlendGeometryResource.TypeId).ToList())
            {
                var data = await package.GetResourceDataAsync(entry);
                if (data.Length == 0)
                    continue;
                resources++;
                BlendGeometryResource bgeo;
                int[] indexes;
                try
                {
                    bgeo = new BlendGeometryResource(entry.Key, data);
                    indexes = bgeo.ResolveVectorIndexes();
                }
                catch (Exception ex)
                {
                    // The run goes on, so that one resource that throws does not hide the others, and the failure
                    // names the package and the key. The names are of game packages only.
                    threw++;
                    if (failures.Count < 5)
                        failures.Add($"{Path.GetFileName(file)} {entry.Key}: {ex.GetType().Name}: {ex.Message}");
                    continue;
                }
                vectors += bgeo.Vectors.Count;

                var used = new bool[bgeo.Vectors.Count];
                int i = 0;
                long lodStart = 0;
                for (int l = 0; l < bgeo.Lods.Count; l++)
                {
                    long lodEnd = lodStart + bgeo.Lods[l].VectorCount;
                    for (uint k = 0; k < bgeo.Lods[l].VertexCount; k++, i++)
                    {
                        var b = bgeo.BlendMap[i];
                        int n = (b.HasPositionDelta ? 1 : 0) + (b.HasNormalDelta ? 1 : 0);
                        if (n == 0)
                        {
                            if (indexes[i] != -1 && failures.Count < 5)
                                failures.Add($"{Path.GetFileName(file)} {entry.Key} LOD {l} vertex {k}: no flag, but index {indexes[i]}");
                            continue;
                        }
                        flags += n;
                        if (indexes[i] < lodStart || indexes[i] + n > lodEnd)
                        {
                            if (failures.Count < 5)
                                failures.Add($"{Path.GetFileName(file)} {entry.Key} LOD {l} vertex {k}: index {indexes[i]} outside [{lodStart},{lodEnd})");
                            continue;
                        }
                        for (int m = 0; m < n; m++)
                        {
                            if (used[indexes[i] + m] && failures.Count < 5)
                                failures.Add($"{Path.GetFileName(file)} {entry.Key} LOD {l} vertex {k}: vector {indexes[i] + m} used twice");
                            used[indexes[i] + m] = true;
                        }
                    }
                    lodStart = lodEnd;
                }
                unreferenced += used.Count(u => !u);
                if (!OneRunningIndexStaysInsideEachLod(bgeo))
                    oneRunningIndexFails++;
            }
        }

        Assert.SkipWhen(resources == 0, "no BGEO resource found in the game folders");
        output.WriteLine($"{files.Count} packages, {resources} BGEO resources, {flags} flags, {vectors} vectors, " +
            $"{unreferenced} not referenced; one running index leaves its LOD in {oneRunningIndexFails} resources");
        failures.Should().BeEmpty($"{threw} resources threw, and the list shows at most 5 failures");
        // The other rule that issue #104 compared (one running index over all LODs, no step at a LOD boundary) leaves
        // the range of the LOD in most game resources (4,704 of 4,776 in game version 1.130.60.1030).
        oneRunningIndexFails.Should().BePositive();
    }

    /// <summary>The rule that the old remarks described: one running index over all LODs, no step at a boundary.</summary>
    private static bool OneRunningIndexStaysInsideEachLod(BlendGeometryResource bgeo)
    {
        long running = 0, lodStart = 0;
        int i = 0;
        for (int l = 0; l < bgeo.Lods.Count; l++)
        {
            long lodEnd = lodStart + bgeo.Lods[l].VectorCount;
            for (uint k = 0; k < bgeo.Lods[l].VertexCount; k++, i++)
            {
                var b = bgeo.BlendMap[i];
                running += b.IndexOffset;
                int n = (b.HasPositionDelta ? 1 : 0) + (b.HasNormalDelta ? 1 : 0);
                if (n > 0 && (running < lodStart || running + n > lodEnd))
                    return false;
            }
            lodStart = lodEnd;
        }
        return true;
    }
}
