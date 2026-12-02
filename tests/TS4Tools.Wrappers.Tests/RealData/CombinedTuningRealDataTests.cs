// Source: legacy s4pi has no wrapper for combined tuning (0x62E94D38); the type is only named in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 137. The reference for the decoded XML is
// the Sims4Studio export (see the remarks of CombinedTuningResource).

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Decodes every combined tuning resource of the game install with <see cref="CombinedTuningResource.WriteXml"/>.
/// The round-trip harness cannot check this: the wrapper keeps the original bytes, so a resource round-trips even
/// when its packed XML tree does not decode. Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class CombinedTuningRealDataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task EveryGameResource_DecodesToXml()
    {
        Assert.SkipUnless(Directory.Exists(RealDataCorpus.GameDir), "Sims 4 install not found");

        // The game keeps combined tuning in its Simulation*.package files.
        var failures = new List<string>();
        int resources = 0, binary = 0;
        long longest = 0;
        // On macOS the packs' Simulation*.package files are outside the game folder.
        foreach (var path in RealDataCorpus.GameRoots
                     .SelectMany(root => Directory.EnumerateFiles(root, "Simulation*.package", SearchOption.AllDirectories))
                     .Order(StringComparer.Ordinal))
        {
            await using var package = await DbpfPackage.OpenAsync(path);
            foreach (var entry in package.Resources
                         .Where(r => !r.IsDeleted && r.Key.ResourceType == CombinedTuningResource.TypeId).ToList())
            {
                resources++;
                string where = $"{RealDataCorpus.Display(path)} {entry.Key}";
                try
                {
                    var resource = new CombinedTuningResource(entry.Key, await package.GetResourceDataAsync(entry));
                    if (!resource.IsXml && !resource.IsEmpty)
                        binary++;
                    var counter = new CountingWriter();
                    resource.WriteXml(counter);
                    longest = Math.Max(longest, counter.Characters);
                }
                catch (ResourceFormatException ex)
                {
                    failures.Add($"{where}: {ex.Message}");
                }
            }
        }

        Assert.SkipWhen(resources == 0, "No combined tuning resources in the game install");
        output.WriteLine($"{resources} combined tuning resources ({binary} in the DATA form); " +
            $"longest XML {longest} characters; {failures.Count} failures");
        failures.Should().BeEmpty("every game resource must decode to XML");
        // The limit is about 3 times the largest resource. A game update that brings the largest one within a
        // quarter of the limit is the signal to raise MaxXmlChars before real data reaches it.
        longest.Should().BeLessThan(CombinedTuningResource.MaxXmlChars / 4 * 3,
            "the output limit must stay well above the largest game resource");
    }

    /// <summary>Counts the characters written and keeps nothing.</summary>
    private sealed class CountingWriter : TextWriter
    {
        public long Characters { get; private set; }

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => Characters++;

        public override void Write(string? value) => Characters += value?.Length ?? 0;
    }
}
