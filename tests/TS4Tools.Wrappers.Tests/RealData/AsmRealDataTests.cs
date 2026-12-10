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

    /// <summary>
    /// The selector edits on the game's state machines: a choice that is added and removed leaves an XML file byte
    /// for byte as it was, and a new clip in each choice, a new choice and a new selector add no error.
    /// </summary>
    [Theory]
    [MemberData(nameof(Packages))]
    public async Task SelectorEdits_AddNoError_AndAddThenRemoveIsExact(string relative)
    {
        var path = RealDataCorpus.GamePath(relative);
        Assert.SkipUnless(File.Exists(path), $"{relative} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var entries = package.FindAll(e => e.Key.ResourceType == AsmDocument.TypeId).ToList();
        Assert.SkipWhen(entries.Count == 0, $"no state machine in {relative}");

        int clipsSet = 0, clipsSkipped = 0, choicesAdded = 0, selectorsAdded = 0, exact = 0;
        var skipReasons = new Dictionary<string, int>(StringComparer.Ordinal);
        var failures = new List<string>();
        foreach (var entry in entries)
        {
            var data = (await package.GetResourceDataAsync(entry)).ToArray();
            if (data.Length == 0)
                continue;
            var document = AsmDocument.Parse(data);
            bool isXml = document.SourceForm == AsmForm.Xml && document.Xml.IsExact;

            foreach (var state in document.States.Where(s => s.Bodies.Count == 1).Take(4).Select(s => s.Name))
            {
                var selectors = document.SelectorsOf(state);
                if (selectors.Count == 0)
                {
                    // A state without a selector: branch it on the first enum parameter.
                    if (document.Parameters.FirstOrDefault(p => p.Type == "enum" && p.Labels is { Count: > 0 } && p.Labels.All(l => l.Length > 0)) is { } parameter
                        && document.Root.Elements("State").Single(e => (string?)e.Attribute("name") == state && e.HasElements)
                            .Elements().Any(e => e.Name != "description" && e.Name != "SwingPrivate"))
                    {
                        document.AddSelector(state, parameter.Name);
                        selectorsAdded++;
                    }
                    continue;
                }

                if (isXml)
                {
                    var fresh = AsmDocument.Parse(data);
                    int added = fresh.AddChoice(state, "#1", "7").Choice;
                    fresh.RemoveChoice(state, "#1", $"#{added}");
                    if (!fresh.ToBytes().AsSpan().SequenceEqual(data))
                        failures.Add($"{entry.Key}: state '{state}': a choice that was added and removed changed the bytes");
                    exact++;
                }

                foreach (var selector in selectors.Take(3))
                {
                    foreach (var choice in selector.Choices.Take(3))
                    {
                        try
                        {
                            document.SetChoiceClip(state, $"#{selector.Index}", $"#{choice.Index}", "zz_ts4tools_clip", choice.Clips.Count > 0 ? choice.Clips[0] : null);
                            clipsSet++;
                        }
                        catch (AsmEditException ex)
                        {
                            // A choice without a clip, with several, or with a reference that the file does not resolve.
                            clipsSkipped++;
                            string reason = ex.Message.Split(' ', 4) is [var a, var b, var c, ..] ? $"{a} {b} {c}" : ex.Message;
                            skipReasons[reason] = skipReasons.GetValueOrDefault(reason) + 1;
                        }
                    }
                }
                document.AddChoice(state, "#1", "7");
                choicesAdded++;
            }

            if (!document.Xml.IsModified)
                continue;
            foreach (var issue in AsmValidator.Validate(document).Where(i => i.Severity == AsmSeverity.Error))
                failures.Add($"{entry.Key}: after the edits: {issue.Rule} {issue.Message} (line {issue.Line})");
            try
            {
                AsmDocument.Parse(document.ToBytes());
            }
            catch (ResourceFormatException ex)
            {
                failures.Add($"{entry.Key}: the edited document does not parse: {ex.Message}");
            }
        }

        output.WriteLine($"{relative}: {clipsSet} clips set, {clipsSkipped} skipped, {choicesAdded} choices added, {selectorsAdded} selectors added, {exact} exact checks, failures {failures.Count}");
        foreach (var (reason, count) in skipReasons.OrderByDescending(r => r.Value))
            output.WriteLine($"  skipped {count}: {reason}...");
        failures.Take(40).Should().BeEmpty();
    }

    /// <summary>
    /// An actor and a parameter that the file does not have are added and removed: the validator has no new error after
    /// the add, and an XML file has its original bytes after the remove.
    /// </summary>
    [Theory]
    [MemberData(nameof(Packages))]
    public async Task ActorAndParameterEdits_AddNoError_AndAddThenRemoveIsExact(string relative)
    {
        var path = RealDataCorpus.GamePath(relative);
        Assert.SkipUnless(File.Exists(path), $"{relative} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var entries = package.FindAll(e => e.Key.ResourceType == AsmDocument.TypeId).ToList();
        Assert.SkipWhen(entries.Count == 0, $"no state machine in {relative}");

        int edited = 0, exact = 0;
        var failures = new List<string>();
        foreach (var entry in entries)
        {
            var data = (await package.GetResourceDataAsync(entry)).ToArray();
            if (data.Length == 0)
                continue;
            var document = AsmDocument.Parse(data);
            bool isXml = document.SourceForm == AsmForm.Xml && document.Xml.IsExact;
            var before = AsmValidator.Validate(document).Where(i => i.Severity == AsmSeverity.Error).Select(i => (i.Rule, i.Message)).ToHashSet();

            document.AddActor("zz_ts4tools_actor", "Sim");
            document.AddParameter("zz_ts4tools_actor:mood", "enum", ["happy", "sad"]);
            document.AddParameter("zz_ts4tools_actor:flag", "bool");
            edited++;
            foreach (var issue in AsmValidator.Validate(document).Where(i => i.Severity == AsmSeverity.Error && !before.Contains((i.Rule, i.Message))))
                failures.Add($"{entry.Key}: after the add: {issue.Rule} {issue.Message} (line {issue.Line})");
            try
            {
                AsmDocument.Parse(document.ToXmlBytes());
            }
            catch (ResourceFormatException ex)
            {
                failures.Add($"{entry.Key}: the edited document does not parse: {ex.Message}");
            }

            document.RemoveParameter("zz_ts4tools_actor:flag");
            document.RemoveParameter("zz_ts4tools_actor:mood");
            document.RemoveActor("zz_ts4tools_actor");
            if (isXml)
            {
                if (!document.ToBytes().AsSpan().SequenceEqual(data))
                    failures.Add($"{entry.Key}: an actor and parameters that were added and removed changed the bytes");
                exact++;
            }
        }

        output.WriteLine($"{relative}: {edited} state machines edited, {exact} exact checks, failures {failures.Count}");
        failures.Take(40).Should().BeEmpty();
        if (entries.Any(e => e.Key.ResourceType == AsmDocument.TypeId) && relative.Contains("Data/Simulation/SimulationFullBuild0", StringComparison.Ordinal))
            exact.Should().BeGreaterThan(0, "the base game has XML state machines");
    }

    /// <summary>The number of attributes that hold the state name: its <c>State</c> elements and connection ends.</summary>
    private static int Occurrences(AsmDocument document, string state) =>
        document.Root.Elements("State").Count(s => (string?)s.Attribute("name") == state)
        + document.Connections.Count(c => c.From == state)
        + document.Connections.Count(c => c.To == state);
}
