// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning").
// Legacy shows a state machine as text and has no viewer for it, so the game data is the oracle here.

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Tests.RealData;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Real-data check of <see cref="AsmViewerViewModel"/>: each state machine of the game opens, each box can be
/// selected, and the end of a game scan without a game is handled. Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class AsmViewerRealDataTests(ITestOutputHelper output)
{
    /// <summary>The packages of <c>AsmRealDataTests</c>: XML and binary forms, base game and packs.</summary>
    public static TheoryData<string> Packages => new()
    {
        "Data/Simulation/SimulationFullBuild0.package",
        "EP01/SimulationFullBuild0.package",
        "GP01/SimulationFullBuild0.package",
        "EP02/SimulationFullBuild0.package",
        "EP19/SimulationFullBuild0.package",
        "Data/Simulation/SimulationDeltaBuild0.package",
    };

    [Theory]
    [MemberData(nameof(Packages))]
    public async Task EachStateMachine_Opens_AndEachStateCanBeSelected(string relative)
    {
        var path = RealDataCorpus.GamePath(relative);
        Assert.SkipUnless(File.Exists(path), $"{relative} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var entries = package.FindAll(e => e.Key.ResourceType == AsmDocument.TypeId).ToList();
        Assert.SkipWhen(entries.Count == 0, $"no state machine in {relative}");

        int opened = 0;
        var failures = new List<string>();
        foreach (var entry in entries)
        {
            var data = (await package.GetResourceDataAsync(entry)).ToArray();
            if (data.Length == 0 || AsmDocument.DetectForm(data) == AsmForm.Unknown)
                continue;   // a deletion record of a delta build, or data that AsmRealDataTests reports
            try
            {
                var vm = new AsmViewerViewModel(AsmDocument.Parse(data), entry.Key.ToString(), new AsmClipIndex([]));
                foreach (var node in vm.Nodes)
                    vm.SelectStateCommand.Execute(node.Name);
                vm.SetGameScan(AsmGameScan.NotFound);
                if (vm.Nodes.Count < 2)
                    failures.Add($"{entry.Key}: {vm.Nodes.Count} boxes");
                opened++;
            }
            catch (Exception ex)
            {
                failures.Add($"{entry.Key}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        output.WriteLine($"{relative}: {opened} state machines opened");
        failures.Should().BeEmpty();
    }
}
