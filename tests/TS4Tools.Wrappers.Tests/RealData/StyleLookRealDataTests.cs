// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/StyleLookResource.cs lines 61-82 (Parse).
// Legacy stops after the flag list. In the game, one byte follows the flag list in every style look (1,204 entries of
// version 0x0A, 562 of 0x0B and 11,970 of 0x0C on the install of December 2026). A flag list that is read with the
// wrong width leaves another number of bytes. The plain round-trip comparison does not see this, because the wrapper
// keeps the bytes that are left in TrailingData and writes them back (issue #325).

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Checks that every style look (STLK) of the game install ends one byte after its flag list. A wrong flag width in
/// any version gives a different number of trailing bytes, and this test fails. Skipped when the game is not
/// installed.
/// </summary>
[Trait("Category", "RealData")]
public class StyleLookRealDataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryGameStyleLook_EndsOneByteAfterItsFlagList()
    {
        Assert.SkipUnless(Directory.Exists(RealDataCorpus.GameDir), "Sims 4 install not found");

        var failures = new List<string>();
        var perVersion = new SortedDictionary<uint, int>();
        int total = 0;
        foreach (var path in RealDataCorpus.GameRoots
                     .SelectMany(root => Directory.EnumerateFiles(root, "*.package", SearchOption.AllDirectories))
                     .Order(StringComparer.Ordinal))
        {
            await using var package = await DbpfPackage.OpenAsync(path);
            foreach (var entry in package.Resources
                         .Where(r => !r.IsDeleted && r.Key.ResourceType == StyleLookResource.TypeId).ToList())
            {
                var bytes = await package.GetResourceDataAsync(entry);
                // The game has entries with no data that mark a deleted resource.
                if (bytes.Length == 0)
                    continue;

                total++;
                string where = $"{RealDataCorpus.Display(path)} {entry.Key}";
                StyleLookResource resource;
                try
                {
                    resource = new StyleLookResource(entry.Key, bytes);
                }
                catch (UnsupportedResourceVersionException ex)
                {
                    // A version that the wrapper does not know (a game update): report it with its place.
                    failures.Add($"{where}: {ex.Message}");
                    continue;
                }

                perVersion[resource.Version] = perVersion.GetValueOrDefault(resource.Version) + 1;

                if (!resource.IsValid)
                    failures.Add($"{where}: not valid (version 0x{resource.Version:X})");
                else if (resource.TrailingData.Length != 1)
                    failures.Add($"{where}: {resource.TrailingData.Length} trailing bytes after the flag list, expected 1 " +
                        $"(version 0x{resource.Version:X})");
                else if (resource.FlagList.Count == 0)
                    failures.Add($"{where}: no flags (version 0x{resource.Version:X})");
                else if (!resource.Data.Span.SequenceEqual(bytes.Span))
                    failures.Add($"{where}: Data differs from the stored bytes (version 0x{resource.Version:X})");
            }
        }

        Assert.SkipWhen(total == 0, "No style looks in the game install");
        output.WriteLine($"{total} style looks: " +
            string.Join(", ", perVersion.Select(p => $"{p.Value} of version 0x{p.Key:X2}")) +
            $"; {failures.Count} failures");
        foreach (var failure in failures.Take(20))
            output.WriteLine(failure);
        failures.Should().BeEmpty("every game style look must end one byte after its flag list");
    }
}
