// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs line 174 and
// legacy_references/Sims4Tools/s4pi/Interfaces/DependentList.cs lines 677-685 (s4pi checks the TGI offset);
// legacy_references/TS4MorphMaker/src/GEOM.cs lines 1405-1414 (the offset that TS4 MorphMaker writes).

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Checks that the acceptance of the TGI offset that TS4 MorphMaker writes changes nothing for the GEOMs of the game
/// install and of the mods folder: each one stores the real offset, so none is read as a MorphMaker offset, and the
/// GEOM TGI offset rule of <see cref="LegacyNormalization"/> changes none of them. Skipped when neither folder exists.
/// </summary>
[Trait("Category", "RealData")]
public class GeomTgiOffsetRealDataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryGeom_StoresTheRealTgiOffset()
    {
        var roots = RealDataCorpus.GameRoots.Append(RealDataCorpus.ModsDir).Where(Directory.Exists).Distinct().ToList();
        Assert.SkipWhen(roots.Count == 0, "neither the game nor the mods folder is there");
        var files = roots
            .SelectMany(d => Directory.EnumerateFiles(d, "*.package", SearchOption.AllDirectories))
            .Distinct()
            .ToList();

        long resources = 0, morphMakerOffsets = 0, geomRuleChanges = 0, failed = 0;
        var failures = new ConcurrentQueue<string>();
        var factory = new GeomResourceFactory();
        await Parallel.ForEachAsync(files, TestContext.Current.CancellationToken, async (file, ct) =>
        {
            await using var package = await DbpfPackage.OpenAsync(file, cancellationToken: ct);
            foreach (var entry in package.FindAll(e => e.Key.ResourceType == GeomBlock.TypeId).ToList())
            {
                var data = await package.GetResourceDataAsync(entry, ct);
                if (data.Length == 0)
                    continue;
                Interlocked.Increment(ref resources);
                try
                {
                    using var resource = (RcolResource)factory.Create(entry.Key, data);
                    if (((GeomBlock)resource.Chunks[0].Block).StoredTgiOffsetIsMorphMakerValue)
                    {
                        Interlocked.Increment(ref morphMakerOffsets);
                        Note(failures, file, entry.Key, "stores the TGI offset of TS4 MorphMaker");
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or ResourceFormatException)
                {
                    Interlocked.Increment(ref failed);
                    Note(failures, file, entry.Key, $"{ex.GetType().Name}: {ex.Message}");
                }

                if (LegacyNormalization.TryPredict(typeof(GeomResourceFactory), data.Span, out _, out var field)
                    && field.Contains("GEOM", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref geomRuleChanges);
                    Note(failures, file, entry.Key, $"the normalization changes the {field}");
                }
            }
        });

        output.WriteLine($"{files.Count:N0} packages, {resources:N0} non-empty GEOMs, {morphMakerOffsets} with the " +
            $"offset of TS4 MorphMaker, {geomRuleChanges} changed by the GEOM TGI offset rule, {failed} not read");
        foreach (var f in failures)
            output.WriteLine(f);

        resources.Should().BeGreaterThan(0);
        morphMakerOffsets.Should().Be(0, string.Join(Environment.NewLine, failures));
        geomRuleChanges.Should().Be(0, string.Join(Environment.NewLine, failures));
        failed.Should().Be(0, string.Join(Environment.NewLine, failures));
    }

    // The test reports at most 10 resources, by the display form of the path (no install location, no mod name in
    // the repository: the output stays in the test log).
    private static void Note(ConcurrentQueue<string> failures, string file, ResourceKey key, string text)
    {
        if (failures.Count < 10)
            failures.Enqueue($"{RealDataCorpus.Display(file)} {key}: {text}");
    }
}
