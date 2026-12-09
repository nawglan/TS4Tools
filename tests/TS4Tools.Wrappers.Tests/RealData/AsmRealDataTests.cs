// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning").
// Legacy shows a state machine as text and has no model or check for it, so the game data is the oracle here.

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Real-data checks for the animation state machines of the game, in the XML form and in the binary (packed XML) form:
/// each one parses, is written back byte for byte, has no error of <see cref="AsmValidator"/> (the rules that are
/// errors must hold for all game files), and an edit of an XML one changes only the bytes of the value that it names.
/// Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class AsmRealDataTests(ITestOutputHelper output)
{
    /// <summary>Packages with state machines, relative to the game folder or the packs folder.</summary>
    public static TheoryData<string> Packages => new()
    {
        "Data/Simulation/SimulationFullBuild0.package",   // base game: XML
        "EP01/SimulationFullBuild0.package",              // XML, some with editor data (SwingPrivate)
        "GP01/SimulationFullBuild0.package",              // XML
        "EP02/SimulationFullBuild0.package",              // binary form, some with text in a description
        "EP19/SimulationFullBuild0.package",              // binary form, a recent pack
        "Data/Simulation/SimulationDeltaBuild0.package",  // binary form of the base game, and deletion records
    };

    [Theory]
    [MemberData(nameof(Packages))]
    public async Task XmlStateMachines_RoundTrip_HaveNoError_AndTakeAnExactEdit(string relative)
    {
        var path = RealDataCorpus.GamePath(relative);
        Assert.SkipUnless(File.Exists(path), $"{relative} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var entries = package.FindAll(e => e.Key.ResourceType == AsmDocument.TypeId).ToList();
        Assert.SkipWhen(entries.Count == 0, $"no state machine in {relative}");

        int xml = 0, binary = 0, empty = 0, edited = 0;
        var failures = new List<string>();
        foreach (var entry in entries)
        {
            var data = (await package.GetResourceDataAsync(entry)).ToArray();
            if (data.Length == 0)
            {
                empty++;   // a deletion record of a delta build
                continue;
            }
            var form = AsmDocument.DetectForm(data);
            if (form == AsmForm.Unknown)
            {
                failures.Add($"{entry.Key}: neither XML nor the binary DATA form");
                continue;
            }
            if (form == AsmForm.BinaryData) binary++;
            else xml++;

            AsmDocument document;
            try
            {
                document = AsmDocument.Parse(data);
            }
            catch (ResourceFormatException ex)
            {
                failures.Add($"{entry.Key}: {ex.Message}");
                continue;
            }
            if (!document.Xml.IsExact)
                failures.Add($"{entry.Key}: the writer does not reproduce the source text");
            if (!document.ToBytes().AsSpan().SequenceEqual(data))
                failures.Add($"{entry.Key}: round-trip mismatch");
            foreach (var issue in AsmValidator.Validate(document).Where(i => i.Severity == AsmSeverity.Error))
                failures.Add($"{entry.Key}: {issue.Rule} {issue.Message} (line {issue.Line})");

            // Rename the first state and rename it back through the text: only the name may differ.
            if (document.States.Count > 0 && document.Xml.IsExact && form == AsmForm.Xml)
            {
                string name = document.States[0].Name;
                const string renamed = "ZZ_TS4Tools_Renamed";
                document.RenameState(name, renamed);
                var back = AsmDocument.Parse(document.ToBytes());
                back.RenameState(renamed, name);
                if (!back.ToBytes().AsSpan().SequenceEqual(data))
                    failures.Add($"{entry.Key}: renaming state '{name}' and back changed other bytes");
                if (document.ToBytes().Length != data.Length + (renamed.Length - name.Length) * Occurrences(document, renamed))
                    failures.Add($"{entry.Key}: renaming state '{name}' changed the length of other text");
                edited++;
            }
        }

        output.WriteLine($"{relative}: {entries.Count} state machines, {xml} XML, {binary} binary, {empty} empty, {edited} edit checks, failures {failures.Count}");
        failures.Should().BeEmpty();
        (xml + binary + empty).Should().Be(entries.Count);
    }

    /// <summary>The number of attributes that hold the state name: its <c>State</c> elements and connection ends.</summary>
    private static int Occurrences(AsmDocument document, string state) =>
        document.Root.Elements("State").Count(s => (string?)s.Attribute("name") == state)
        + document.Connections.Count(c => c.From == state)
        + document.Connections.Count(c => c.To == state);
}
