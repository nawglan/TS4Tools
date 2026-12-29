// Source: legacy_references/Sims4Tools/s4pi.Resource.Commons/CatalogTags/CatalogTagRegistry.cs lines 29-70.
// Legacy reads the tag tuning XML (03B33DDF) from a file beside the program. The game of December 2026 has no such
// tuning any more: it holds the tags as the SimData 545AC67A:006CA304:D89CB9186B79ACB7 in
// Data/Simulation/SimulationPreload.package (issue #399). That SimData is the oracle of this test.

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Compares <see cref="CatalogTagRegistry"/> with the tag tuning of the game. The test fails after a game patch that
/// adds a tag or renames one, and its message gives the command that makes the table again. Skipped when the game is
/// not installed.
/// </summary>
[Trait("Category", "RealData")]
public class CatalogTagRealDataTests
{
    private const string Regenerate = "python3 scripts/catalog_tag_table.py --game-dir \"<game folder>\"";

    [Fact]
    public async Task TheTable_HoldsEveryTagAndCategoryOfTheGame_WithTheNameOfTheGame()
    {
        var path = RealDataCorpus.GamePath("Data/Simulation/SimulationPreload.package");
        Assert.SkipUnless(File.Exists(path), "Data/Simulation/SimulationPreload.package not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var entry = package.Find(0x545AC67A, 0x006CA304, 0xD89CB9186B79ACB7);
        Assert.SkipWhen(entry is null, "The tag SimData is not in SimulationPreload.package");
        var xml = XDocument.Parse(Encoding.UTF8.GetString(SimDataXml.ToXml(await package.GetResourceDataAsync(entry!))));

        var problems = new List<string>();
        int checkedCount = 0;
        foreach (var (instanceName, lookup) in new (string, Func<uint, string?>)[]
                 {
                     ("tag.TagCategory", CatalogTagRegistry.GetCategoryName),
                     ("tag.Tag", CatalogTagRegistry.GetTagName),
                 })
        {
            var instance = xml.Descendants("I").Single(i => (string?)i.Attribute("name") == instanceName);
            var pairs = instance.Elements("L").Single(l => (string?)l.Attribute("name") == "EnumNameValuePairs").Elements("U");
            foreach (var pair in pairs)
            {
                string name = pair.Elements("T").Single(t => (string?)t.Attribute("name") == "Name").Value;
                ulong value = ulong.Parse(pair.Elements("T").Single(t => (string?)t.Attribute("name") == "Value").Value,
                    CultureInfo.InvariantCulture);
                if (value == 0)
                    continue;

                checkedCount++;
                string? known = value <= uint.MaxValue ? lookup((uint)value) : null;
                if (known is null)
                    problems.Add($"{instanceName} 0x{value:X}: {name} is not in the table");
                else if (!known.Equals(name, StringComparison.Ordinal))
                    problems.Add($"{instanceName} 0x{value:X}: the game says {name}, the table says {known}");
            }
        }

        checkedCount.Should().BeGreaterThan(5000, "the tag SimData of the game holds more than 5,000 entries");
        problems.Should().BeEmpty(
            $"the table CatalogTagData.cs is out of date with the game. Make it again with: {Regenerate}. " +
            $"First problems: {string.Join("; ", problems.Take(5))}");
    }
}
