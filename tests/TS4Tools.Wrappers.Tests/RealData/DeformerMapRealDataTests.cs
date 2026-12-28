// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 218-246 (scan-line
// reader, flag read with ReadBoolean) and lines 340-344 and 405-409 (robe pixels of a dropped robe channel), and
// legacy_references/TS4MorphMaker/src/DMAP.cs lines 344-349 (flag 2 is NoData) and 504-508 (0x80 for a dropped robe).

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Reads every deformer map (DMAP, <c>0xDB43E069</c>) of the game install: each one must give back its bytes, and
/// the robe image of each line with a dropped robe channel must hold 0x80 (no delta). Skipped when the game is not
/// installed.
/// </summary>
[Trait("Category", "RealData")]
public class DeformerMapRealDataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryGameMap_GivesBackItsBytes_AndADroppedRobeGivesNoDeltaPixels()
    {
        var dirs = new[] { RealDataCorpus.GameDir, RealDataCorpus.PacksDir }.Where(Directory.Exists).Distinct().ToList();
        Assert.SkipWhen(dirs.Count == 0, "game not installed");
        var files = dirs.SelectMany(d => Directory.EnumerateFiles(d, "*.package", SearchOption.AllDirectories))
            .Distinct().ToList();

        int maps = 0, emptyResources = 0, imaged = 0;
        var perVersion = new SortedDictionary<uint, int>();
        var emptyLinesPerVersion = new SortedDictionary<uint, int>();
        long droppedLines = 0;
        var failures = new List<string>();
        foreach (var file in files)
        {
            await using var package = await DbpfPackage.OpenAsync(file);
            foreach (var entry in package.FindAll(e => e.Key.ResourceType == DeformerMapResource.TypeId).ToList())
            {
                var data = (await package.GetResourceDataAsync(entry)).ToArray();
                if (data.Length == 0)
                {
                    emptyResources++;
                    continue;
                }

                maps++;
                try
                {
                    var map = new DeformerMapResource(entry.Key, data);
                    perVersion[map.Version] = perVersion.GetValueOrDefault(map.Version) + 1;
                    int empty = map.ScanLines.Count(l => l.IsEmpty);
                    if (empty > 0)
                        emptyLinesPerVersion[map.Version] = emptyLinesPerVersion.GetValueOrDefault(map.Version) + empty;

                    // A version 5 line with a flag of 2 and the size of a compressed line would be written back with
                    // the flag 1, and this comparison would show it.
                    if (!map.Data.Span.SequenceEqual(data))
                    {
                        if (failures.Count < 5)
                            failures.Add($"{Path.GetFileName(file)} {entry.Key}: the written data differs");
                        continue;
                    }

                    if (map.MaxCol == 0 || map.BytesPerLayer != 3 || map.ScanLines.Count == 0)
                        continue;
                    var robe = DeformerMapImageConverter.ToImage(map, DeformerMapImageType.Robe)!;
                    imaged++;
                    int rowBytes = robe.Width * 3;
                    for (int row = 0; row < robe.Height; row++)
                    {
                        var line = map.ScanLines[row];
                        if (line.IsEmpty || line.RobeChannel != RobeChannel.Dropped)
                            continue;
                        droppedLines++;
                        if (robe.Pixels.AsSpan(row * rowBytes, rowBytes).ContainsAnyExcept((byte)0x80) && failures.Count < 5)
                            failures.Add($"{Path.GetFileName(file)} {entry.Key} row {row}: a dropped robe row holds a value other than 0x80");
                    }
                }
                catch (Exception ex)
                {
                    // The run goes on, so that one map that throws does not hide the others. The names are of game
                    // packages only.
                    if (failures.Count < 5)
                        failures.Add($"{Path.GetFileName(file)} {entry.Key}: {ex.GetType().Name}: {ex.Message}");
                }
            }
        }

        Assert.SkipWhen(maps == 0, "no DMAP resource found in the game folders");
        output.WriteLine($"{files.Count} packages, {maps} maps, {emptyResources} empty resources; versions: " +
            string.Join(", ", perVersion.Select(p => $"{p.Key}: {p.Value}")) + "; empty scan lines: " +
            string.Join(", ", emptyLinesPerVersion.Select(p => $"version {p.Key}: {p.Value}")) +
            $"; {imaged} robe images, {droppedLines} rows with a dropped robe channel");
        failures.Should().BeEmpty("every game map must give back its bytes, and the list shows at most 5 failures");
    }
}
