// Source: legacy s4pi and s4pe have no counterpart: legacy does not write a SimData value from its tuning (GitHub issue
// 295, step 3). The game itself is the oracle: its SimData agrees with its tuning, so when one value of a game SimData
// is changed and the check finds exactly that cell different, the update must give back the bytes of the game.

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Plants a change of one scalar value into a sample of the game SimData of each Simulation*.package, runs
/// <see cref="SimDataTuningUpdate"/> with the tuning that the pairing of <see cref="SimDataCheckInput"/> gives, and
/// requires the original bytes back. Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class SimDataTuningUpdateRealDataTests(ITestOutputHelper output)
{
    // The most planted cells that the check finds different, and the most tries, for each kind of cell.
    private const int PlantsPerKind = 300;
    private const int TriesPerKind = 20_000;

    private static readonly SimDataCheckOptions KeepAll = new() { KeepAll = true };

    private sealed class Kind
    {
        public int Candidates;
        public int Tries;
        public int NotCompared;
        public int OtherEffect;
        public int Planted;
        public int Restored;
        public int RestoredNames;
        public readonly Dictionary<string, int> Refused = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// The SimData of the game that have no exact XML form (issue #343, <c>DECISIONS.md</c> D-0018):
    /// <c>rankedStatistic_Fame</c> and <c>lifeMilestone_Life_AdoptedHorse</c>. An offset of the game data is wrong in
    /// both. The test knows them by key and not by the text of the reason, so that each other SimData that it reads
    /// (one of a <c>Simulation*.package</c> file that has a tuning) fails the test when it is not exact, whatever
    /// its reason. <c>SimDataXmlRealDataTests</c> makes sure of the reason of each.
    /// Add a key only when the bytes show that the data of the game is at fault. In each other case the decoder or
    /// the encoder has a defect, or the SimData passes a limit of the XML form.
    /// </summary>
    /// <remarks>
    /// A new key also goes into <c>SimDataXmlRealDataTests.TwoKnownFiles_GiveTheKnownReason_AndStableXml</c>, with
    /// its reason. The texts that give the known SimData and their number then change too: <c>AGENTS.md</c> and
    /// <c>docs/agent-guide.md</c> ("simdata update"), <c>RealDataHarness.Report</c> (which writes
    /// <c>docs/real-data-validation.md</c>) and the remark of <c>SimDataDecoder.DecodeExact</c>. An accepted entry of
    /// <c>DECISIONS.md</c> does not change, so the new SimData gets a new entry that names D-0018.
    /// </remarks>
    private static readonly HashSet<ResourceKey> KnownNotExact =
    [
        new ResourceKey(0x545AC67A, 0x009BC58E, 0x000000000002DF45),
        new ResourceKey(0x545AC67A, 0x00224F51, 0x00000000000528AD),
    ];

    [Fact]
    public async Task PlantedDifference_IsWrittenBack_ToTheBytesOfTheGame()
    {
        Assert.SkipUnless(Directory.Exists(RealDataCorpus.GameDir), "Sims 4 install not found");
        var ct = TestContext.Current.CancellationToken;

        var kinds = new SortedDictionary<string, Kind>(StringComparer.Ordinal);
        var problems = new List<string>();
        var random = new Random(295);
        int packages = 0, pairs = 0, notExact = 0, noDifference = 0;
        var notExactReasons = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var path in RealDataCorpus.GameRoots
                     .SelectMany(root => Directory.EnumerateFiles(root, "Simulation*.package", SearchOption.AllDirectories))
                     .Order(StringComparer.Ordinal))
        {
            await using var package = await DbpfPackage.OpenAsync(path, cancellationToken: ct);
            var input = new SimDataCheckInput();
            foreach (var entry in package.Resources.Where(r => !r.IsDeleted))
            {
                var e = entry;
                input.Add(e.Key, $"{RealDataCorpus.Display(path)} {e.Key}", e.MemorySize,
                    async token => await package.GetResourceDataAsync(e, token));
            }

            packages++;
            await foreach (var (done, pair) in input.PairAsync(keepElements: true, ct))
            {
                if (done is not null || pair!.Tuning.Count == 0)
                    continue;

                // The update of the game SimData itself finds nothing to write.
                var original = pair.Binary.ToArray();
                var plain = SimDataTuningUpdate.Update(pair.Tuning, original, pair.Source, pair.Key, cancellationToken: ct);
                if (plain.Outcome == SimDataUpdateOutcome.NoTuning)
                    continue;
                pairs++;
                if (plain.Outcome != SimDataUpdateOutcome.NoDifference)
                {
                    problems.Add($"game data: {pair.Source}: {plain.Outcome} {plain.Error}");
                    continue;
                }

                noDifference++;
                if (!SimDataTuningUpdate.TryExact(pair.Tree.Document!, original, out var exactReason))
                {
                    notExact++;

                    // Only the two SimData of issue #343 are known in the game data of December 2026. Any other one
                    // is new and must be looked at, so it fails the test.
                    if (!KnownNotExact.Contains(pair.Key))
                        problems.Add($"game data: {pair.Source}: a SimData with no exact XML form that is not known. Find the cause in "
                            + "its bytes. If the data of the game is at fault, as in DECISIONS.md D-0018, add its key to KnownNotExact. "
                            + "If not, the decoder or the encoder has a defect, or the SimData passes a limit of the XML form. "
                            + $"The reason: {exactReason}");
                    output.WriteLine($"not exact: {pair.Source}: {exactReason}");
                    string reason = exactReason.Length > 60 ? exactReason[..60] : exactReason;
                    notExactReasons[reason] = notExactReasons.GetValueOrDefault(reason) + 1;
                    continue;
                }

                var check = plain.Check!;
                foreach (var candidate in Candidates(pair, kinds, random))
                    Plant(pair, original, check, candidate, kinds[candidate.Kind], problems, ct);
            }
        }

        Assert.SkipWhen(packages == 0, "No Simulation*.package in the game install");
        output.WriteLine($"{packages} packages, {pairs} pairs, {noDifference} with no difference, {notExact} fail the exactness guard");
        foreach (var (reason, count) in notExactReasons.OrderByDescending(r => r.Value))
            output.WriteLine($"  not exact ({count}): {reason}");
        int planted = 0, restored = 0, names = 0;
        foreach (var (name, kind) in kinds)
        {
            planted += kind.Planted;
            restored += kind.Restored;
            names += kind.RestoredNames;
            output.WriteLine($"{name}: {kind.Candidates} candidates, {kind.Tries} tried, {kind.NotCompared} not compared, "
                + $"{kind.OtherEffect} other effect, {kind.Planted} planted, {kind.Restored} restored exactly"
                + (kind.RestoredNames > 0 ? $" ({kind.RestoredNames} given as a name in the tuning)" : string.Empty));
            foreach (var (reason, count) in kind.Refused)
                output.WriteLine($"  refused ({count}): {reason}");
        }

        output.WriteLine($"total: {planted} planted, {restored} restored exactly, {names} of them given as a name in the tuning");
        foreach (var problem in problems.Take(50))
            output.WriteLine(problem);

        problems.Should().BeEmpty();
        pairs.Should().BeGreaterThan(100_000);
        restored.Should().BeGreaterThan(1000);
    }

    private sealed record Candidate(string Kind, SimDataInstanceValue Instance, SimDataValue? Value, string NewText);

    /// <summary>
    /// Up to two values of the pair whose kind (column type, and whether the value is in a list item) has room left, and
    /// one instance name, each with a new value of its type.
    /// </summary>
    private static List<Candidate> Candidates(SimDataCheckInput.Pairing pair, SortedDictionary<string, Kind> kinds, Random random)
    {
        var all = new List<Candidate>();
        foreach (var instance in pair.Tree.Instances)
        {
            foreach (var (_, value) in instance.Columns)
                Collect(instance, value, inList: false, all);
        }

        if (pair.Tree.Instances.Count == 1 && pair.Tuning.Count(t => !t.IsModuleClass) == 1)
        {
            var instance = pair.Tree.Instances[0];
            all.Add(new Candidate("instance name", instance, null, instance.Name + "_planted"));
        }

        foreach (var c in all)
            Get(kinds, c.Kind).Candidates++;

        var chosen = new List<Candidate>();
        foreach (var c in all.Where(c => Room(Get(kinds, c.Kind))).OrderBy(_ => random.Next()))
        {
            if (chosen.Count == 2)
                break;
            if (chosen.Any(x => x.Kind == c.Kind))
                continue;
            chosen.Add(c);
        }

        return chosen;
    }

    private static Kind Get(SortedDictionary<string, Kind> kinds, string name)
    {
        if (!kinds.TryGetValue(name, out var kind))
            kinds.Add(name, kind = new Kind());
        return kind;
    }

    private static bool Room(Kind kind) => kind.Planted < PlantsPerKind && kind.Tries < TriesPerKind;

    private static void Collect(SimDataInstanceValue instance, SimDataValue value, bool inList, List<Candidate> all)
    {
        switch (value.Kind)
        {
            case SimDataValueKind.Text:
                if (value.Type is { } type && NewText(type, value.Text) is { } newText)
                    all.Add(new Candidate(type + (inList ? " in a list item" : ""), instance, value, newText));
                break;
            case SimDataValueKind.Object:
                foreach (var (_, column) in value.Columns)
                    Collect(instance, column, inList, all);
                break;
            case SimDataValueKind.Vector:
                foreach (var item in value.Items)
                    Collect(instance, item, inList: true, all);
                break;
            default:
                foreach (var (_, column) in value.Columns)
                    Collect(instance, column, inList, all);
                if (value.Value is { } inner)
                    Collect(instance, inner, inList, all);
                break;
        }
    }

    /// <summary>Another valid value of the type, or null for a type that the update does not write.</summary>
    private static string? NewText(SimDataType type, string text)
    {
        var inv = CultureInfo.InvariantCulture;
        switch (type)
        {
            case SimDataType.Boolean:
                return text == "1" ? "0" : "1";
            case SimDataType.Int8 or SimDataType.UInt8 or SimDataType.Int16 or SimDataType.UInt16 or SimDataType.Int32
                or SimDataType.UInt32 or SimDataType.Int64 or SimDataType.UInt64 or SimDataType.TableSetReference:
            {
                if (!Int128.TryParse(text, NumberStyles.AllowLeadingSign, inv, out var v))
                    return null;
                int bits = SimDataTypes.Size(type) * 8;
                bool signed = type is SimDataType.Int8 or SimDataType.Int16 or SimDataType.Int32 or SimDataType.Int64;
                Int128 max = signed ? (Int128.One << (bits - 1)) - 1 : (Int128.One << bits) - 1;
                return (v < max ? v + 1 : v - 1).ToString(inv);
            }

            case SimDataType.LocalizationKey:
                return uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, inv, out var key)
                    ? "0x" + (key ^ 1).ToString("X8", inv)
                    : null;
            case SimDataType.Single:
            {
                if (!float.TryParse(text, NumberStyles.Float, inv, out var f) || !float.IsFinite(f))
                    return null;
                float g = f + 1;
                if (g == f || !float.IsFinite(g))
                    g = f / 2;
                return g.ToString("R", inv);
            }

            case SimDataType.String or SimDataType.HashedString:
                return text + "_planted";
            default:
                return null;
        }
    }

    private static void Plant(SimDataCheckInput.Pairing pair, byte[] original, SimDataPairResult check, Candidate candidate,
        Kind kind, List<string> problems, CancellationToken ct)
    {
        kind.Tries++;

        // A fresh tree for each plant: the update changes the document of its tree.
        SimDataTuningCheck.TryReadTree(original, keepElements: true, out var tree, out _, out _).Should().BeTrue();
        var (instanceIndex, value) = Locate(pair.Tree, tree!, candidate);
        if (value is not null)
            value.Element!.Value = candidate.NewText;
        else
            tree!.Instances[instanceIndex].Element!.SetAttributeValue("name", candidate.NewText);
        byte[] planted;
        try
        {
            planted = SimDataXml.FromXml(SimDataTuningUpdate.Serialize(tree!.Document!));
        }
        catch (ResourceFormatException ex)
        {
            problems.Add($"plant: {pair.Source} {candidate.Kind}: {ex.Message}");
            return;
        }

        var after = SimDataTuningCheck.Compare(pair.Tuning, planted, pair.Source, pair.Key, KeepAll, ct);
        if (after.Counts.Differ == 0)
        {
            kind.NotCompared++;
            return;
        }

        bool onlyThatCell = after.Counts.Differ == 1 && after.Counts.Agree == check.Counts.Agree - 1
            && after.Counts.OrderOnly == check.Counts.OrderOnly && after.Counts.NotJudged == check.Counts.NotJudged
            && after.Findings.Single(f => f.Status == SimDataCellStatus.Differ).SimDataValue == candidate.NewText;
        if (!onlyThatCell)
        {
            kind.OtherEffect++;
            return;
        }

        kind.Planted++;
        var update = SimDataTuningUpdate.Update(pair.Tuning, planted, pair.Source, pair.Key, cancellationToken: ct);
        switch (update.Outcome)
        {
            case SimDataUpdateOutcome.Updated when update.NewData.AsSpan().SequenceEqual(original):
                kind.Restored++;
                // The check shows a name that differs as '<name> (FNV-64 <hash>)'.
                if (update.Updated.Single().Finding.TuningValue?.Contains(" (FNV-64 ", StringComparison.Ordinal) == true)
                    kind.RestoredNames++;
                break;
            case SimDataUpdateOutcome.Updated:
                problems.Add($"not restored: {pair.Source} {candidate.Kind} {update.Updated.Single().Finding.Path}");
                break;
            case SimDataUpdateOutcome.Refused:
            {
                string reason = update.Refused.Single().Reason;
                int colon = reason.IndexOf(':', StringComparison.Ordinal);
                reason = colon > 0 ? reason[..colon] : reason;
                kind.Refused[reason] = kind.Refused.GetValueOrDefault(reason) + 1;

                // The planted value has the type of its column and the tuning value agreed before, so the update must
                // give the bytes of the game back. A reference that the tuning gives as a name is written as its plain
                // FNV-64 hash, the form that the game data holds, so no refusal is allowed.
                problems.Add($"refused: {pair.Source} {candidate.Kind} {update.Refused.Single().Finding.Path}: {update.Refused.Single().Reason}");
                break;
            }

            default:
                problems.Add($"update: {pair.Source} {candidate.Kind}: {update.Outcome} {update.Error}");
                break;
        }
    }

    /// <summary>The place of the candidate in another tree of the same data: the instance index and the value.</summary>
    private static (int Instance, SimDataValue? Value) Locate(SimDataValueTree from, SimDataValueTree to, Candidate candidate)
    {
        int index = from.Instances.IndexOf(candidate.Instance);
        if (candidate.Value is null)
            return (index, null);
        var a = Flatten(from.Instances[index]);
        var b = Flatten(to.Instances[index]);
        return (index, b[a.IndexOf(candidate.Value)]);
    }

    private static List<SimDataValue> Flatten(SimDataInstanceValue instance)
    {
        var list = new List<SimDataValue>();
        var stack = new Stack<SimDataValue>(instance.Columns.Select(c => c.Value).Reverse());
        while (stack.Count > 0)
        {
            var v = stack.Pop();
            list.Add(v);
            var children = v.Columns.Select(c => c.Value).Concat(v.Items);
            if (v.Value is not null)
                children = children.Append(v.Value);
            foreach (var child in children.Reverse())
                stack.Push(child);
        }

        return list;
    }
}
