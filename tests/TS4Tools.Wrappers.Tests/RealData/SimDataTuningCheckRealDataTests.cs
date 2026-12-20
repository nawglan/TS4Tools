// Source: legacy s4pi and s4pe have no counterpart: legacy does not compare a tuning with its SimData (GitHub issue
// 295). The game itself is the oracle: the SimData that the game ships was built from its own tuning, so the check
// must find no difference in it.

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Runs <see cref="SimDataCheckInput"/> on each Simulation*.package of the game install, one package as one input.
/// Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class SimDataTuningCheckRealDataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task GameSimData_AgreesWithItsTuning()
    {
        Assert.SkipUnless(Directory.Exists(RealDataCorpus.GameDir), "Sims 4 install not found");

        var problems = new List<string>();
        var cells = new SimDataCellCounts();
        int packages = 0, pairs = 0, noTuning = 0, empty = 0, warnings = 0;
        foreach (var path in RealDataCorpus.GameRoots
                     .SelectMany(root => Directory.EnumerateFiles(root, "Simulation*.package", SearchOption.AllDirectories))
                     .Order(StringComparer.Ordinal))
        {
            await using var package = await DbpfPackage.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken);
            var input = new SimDataCheckInput();
            foreach (var entry in package.Resources.Where(r => !r.IsDeleted))
            {
                var e = entry;
                input.Add(e.Key, $"{RealDataCorpus.Display(path)} {e.Key}", e.MemorySize,
                    async ct => await package.GetResourceDataAsync(e, ct));
            }

            packages++;
            await foreach (var result in input.CheckAsync(cancellationToken: TestContext.Current.CancellationToken))
            {
                warnings += result.Warnings.Count;
                foreach (var warning in result.Warnings)
                    problems.Add($"warning: {result.SimDataSource}: {warning}");
                switch (result.Outcome)
                {
                    case SimDataPairOutcome.Compared:
                        pairs++;
                        cells.Add(result.Counts);
                        foreach (var f in result.Findings.Where(f => f.Status == SimDataCellStatus.Differ))
                            problems.Add($"differ: {result.SimDataSource} {f.TuningName} {f.Path} tuning={f.TuningValue} simdata={f.SimDataValue}");
                        break;
                    case SimDataPairOutcome.NoTuning:
                        noTuning++;
                        break;
                    case SimDataPairOutcome.Empty:
                        empty++;
                        break;
                    default:
                        problems.Add($"error: {result.SimDataSource}: {result.Error}");
                        break;
                }
            }
        }

        Assert.SkipWhen(packages == 0, "No Simulation*.package in the game install");
        output.WriteLine($"{packages} packages, {pairs} pairs, {noTuning} without tuning, {empty} empty, {warnings} warnings");
        output.WriteLine($"cells: {cells.Compared} compared ({cells.Agree} agree, {cells.Differ} differ), " +
            $"{cells.OrderOnly} lists in another order only, {cells.NotJudged} not judged");
        foreach (var reason in Enum.GetValues<SimDataNotJudgedReason>().Where(r => cells.NotJudgedFor(r) > 0))
            output.WriteLine($"  not judged ({reason}): {cells.NotJudgedFor(reason)}");
        foreach (var problem in problems.Take(50))
            output.WriteLine(problem);

        problems.Should().BeEmpty("the SimData of the game agrees with the tuning of the game");
        // Game data of December 2026 gives about 1.6 million agreeing cells. A rule that stops comparing a common
        // cell type shows here as a large drop, also when it finds no false difference.
        cells.Agree.Should().BeGreaterThan(1_000_000);
        pairs.Should().BeGreaterThan(100_000);
        noTuning.Should().BeLessThan(10);
    }
}
