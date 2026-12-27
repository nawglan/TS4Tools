// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72 (the DATA header).
// Legacy has no XML form of SimData, so it has no counterpart for these checks. The game data of December 2026 and
// the XML that Sims 4 Studio exported from it are the oracle.

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// The conversion of SimData between the binary form and the XML form of Sims 4 Studio, on the SimData of the game.
/// </summary>
[Trait("Category", "RealData")]
public class SimDataXmlRealDataTests(ITestOutputHelper output)
{
    private const uint SimDataType = 0x545AC67A;

    /// <summary>
    /// Each SimData of the package gives XML that gives back the same bytes. The conversions run in parallel, as
    /// <c>unpack</c> runs them.
    /// </summary>
    [Theory]
    [InlineData("Data/Simulation/SimulationDeltaBuild0.package")]
    [InlineData("Data/Simulation/SimulationFullBuild0.package")]
    [InlineData("Data/Client/ClientFullBuild0.package")]
    public async Task EveryGameSimData_ComesBackExactly(string relativePath)
    {
        var path = RealDataCorpus.GamePath(relativePath);
        Assert.SkipUnless(File.Exists(path), $"{relativePath} not found");

        var resources = await ReadSimData(path);
        var failures = new ConcurrentBag<string>();
        long xmlBytes = 0;
        var watch = Stopwatch.StartNew();
        Parallel.ForEach(resources, new ParallelOptions { MaxDegreeOfParallelism = 16 }, resource =>
        {
            if (SimDataXml.TryToExactXml(resource.Data, out var xml))
            {
                // TryToExactXml skips the check of the structure, but pack runs FromXml with it on this text.
                if (!SimDataXml.FromXml(xml).AsSpan().SequenceEqual(resource.Data))
                    failures.Add($"{resource.Key}: FromXml of the exact XML gives other bytes");
                Interlocked.Add(ref xmlBytes, xml.Length);
                return;
            }

            string reason;
            try
            {
                SimDataXml.ToXml(resource.Data);
                reason = "the XML gives other bytes";
            }
            catch (ResourceFormatException ex)
            {
                reason = ex.Message;
            }

            failures.Add($"{resource.Key}: {reason}");
        });

        output.WriteLine($"{relativePath}: {resources.Count} SimData, {failures.Count} not exact, "
            + $"{xmlBytes:N0} bytes of XML, {watch.Elapsed.TotalSeconds:F1} s");
        foreach (var failure in failures.Take(20))
            output.WriteLine(failure);
        failures.Should().BeEmpty();
        resources.Should().NotBeEmpty();
    }

    /// <summary>
    /// The two SimData of the game that have no exact XML form (issue #343, <c>DECISIONS.md</c> D-0018). The offset of
    /// their list <c>tests</c> points one row too early, so the XML holds the values that the offsets give, and not
    /// the values that the game meant. Each gives its known reason, and the XML is stable: a second conversion gives
    /// the same XML.
    /// </summary>
    [Theory]
    [InlineData("EP06/SimulationFullBuild0.package", 0x009BC58Eu, 0x000000000002DF45ul,
        "The SimData holds 264 bytes of rows that no value points at, the first at 0x360. ")]
    [InlineData("EP14/SimulationFullBuild0.package", 0x00224F51u, 0x00000000000528ADul,
        "The variant value at 0x4B0 holds bytes that another value of the SimData holds too. ")]
    public async Task TwoKnownFiles_GiveTheKnownReason_AndStableXml(string relativePath, uint group, ulong instance, string reasonStart)
    {
        var path = RealDataCorpus.GamePath(relativePath);
        Assert.SkipUnless(File.Exists(path), $"{relativePath} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var entry = package.Find(SimDataType, group, instance);
        entry.Should().NotBeNull();
        var data = (await package.GetResourceDataAsync(entry!)).ToArray();

        SimDataXml.TryToExactXmlWithReason(data, out _, out var reason).Should().BeFalse();
        reason.Should().StartWith(reasonStart);
        var xml = SimDataXml.ToXml(data);
        SimDataXml.ToXml(SimDataXml.FromXml(xml)).Should().Equal(xml);
    }

    /// <summary>
    /// The XML that Sims 4 Studio exported gives the bytes of the game. Sims 4 Studio rounds some decimals, so a
    /// difference is accepted in a 4-byte float, by 8 units in the last place at most. The largest difference of the
    /// 267 files that differ is 6 units.
    /// </summary>
    [Fact]
    public async Task S4sExport_GivesTheGameBytes()
    {
        const string RelativePath = "Data/Simulation/SimulationDeltaBuild0.package";
        var folder = Environment.GetEnvironmentVariable("TS4TOOLS_S4S_TUNING");
        Assert.SkipUnless(Directory.Exists(folder), "TS4TOOLS_S4S_TUNING is not a folder");
        var path = RealDataCorpus.GamePath(RelativePath);
        Assert.SkipUnless(File.Exists(path), $"{RelativePath} not found");

        // Sims 4 Studio names a file <type>!<group>!<instance>.<name>.SimData.xml.
        var files = new Dictionary<(uint Group, ulong Instance), string>();
        foreach (var file in Directory.EnumerateFiles(folder!, "*.SimData.xml", SearchOption.AllDirectories))
        {
            var parts = Path.GetFileName(file).Split('.')[0].Split('!');
            if (parts.Length == 3
                && uint.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var g)
                && ulong.TryParse(parts[2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var i))
            {
                files[(g, i)] = file;
            }
        }

        var resources = await ReadSimData(path);
        int exact = 0, rounded = 0;
        var failures = new List<string>();
        foreach (var resource in resources)
        {
            if (!files.TryGetValue((resource.Key.ResourceGroup, resource.Key.Instance), out var file))
                continue;

            byte[] converted;
            try
            {
                converted = SimDataXml.FromXml(await File.ReadAllBytesAsync(file));
            }
            catch (ResourceFormatException ex)
            {
                failures.Add($"{resource.Key}: {ex.Message}");
                continue;
            }

            if (converted.AsSpan().SequenceEqual(resource.Data))
                exact++;
            else if (DifferOnlyInRoundedFloats(converted, resource.Data))
                rounded++;
            else
                failures.Add($"{resource.Key}: first difference at 0x{converted.AsSpan().CommonPrefixLength(resource.Data):X}");
        }

        output.WriteLine($"{RelativePath}: {files.Count} files of Sims 4 Studio, {exact} exact, {rounded} with "
            + $"rounded decimals, {failures.Count} failures");
        foreach (var failure in failures.Take(20))
            output.WriteLine(failure);
        failures.Should().BeEmpty();
        exact.Should().BePositive();
    }

    /// <summary>
    /// True when the two have the same length, and they differ only in 4-byte words that are floats of the same sign
    /// at most 8 units in the last place apart, and only where the XML of the game has a decimal.
    /// </summary>
    private static bool DifferOnlyInRoundedFloats(byte[] converted, byte[] game)
    {
        if (converted.Length != game.Length)
            return false;

        for (var position = 0; position + 4 <= game.Length; position += 4)
        {
            var a = BinaryPrimitives.ReadInt32LittleEndian(converted.AsSpan(position));
            var b = BinaryPrimitives.ReadInt32LittleEndian(game.AsSpan(position));
            if (a != b && !CloseFloats(a, b))
                return false;
        }

        // The words passed the test. Now make sure that each of them is a decimal: the XML of both must differ only
        // in the values of decimal columns. The bytes after the last whole word must be equal.
        if (!converted.AsSpan(game.Length & ~3).SequenceEqual(game.AsSpan(game.Length & ~3)))
            return false;

        var left = XDocument.Parse(Encoding.UTF8.GetString(SimDataXml.ToXml(converted)));
        var right = XDocument.Parse(Encoding.UTF8.GetString(SimDataXml.ToXml(game)));
        var columnTypes = left.Root!.Element("Schemas")!.Elements("Schema").ToDictionary(
            schema => schema.Attribute("name")!.Value,
            schema => schema.Element("Columns")!.Elements().ToDictionary(
                column => column.Attribute("name")!.Value, column => column.Attribute("type")!.Value));

        var leftElements = left.Descendants().ToList();
        var rightElements = right.Descendants().ToList();
        if (leftElements.Count != rightElements.Count)
            return false;

        for (var i = 0; i < leftElements.Count; i++)
        {
            XElement x = leftElements[i], y = rightElements[i];
            if (x.Name != y.Name
                || !x.Attributes().Select(a => (a.Name, a.Value)).SequenceEqual(y.Attributes().Select(a => (a.Name, a.Value))))
            {
                return false;
            }

            if (x.HasElements || x.Value == y.Value)
                continue;

            var type = x.Attribute("type")?.Value
                ?? (x.Parent?.Attribute("schema")?.Value is { } schema
                    && columnTypes.TryGetValue(schema, out var columns)
                    && columns.TryGetValue(x.Attribute("name")!.Value, out var columnType)
                        ? columnType
                        : null);
            if (type is not ("Single" or "Float2" or "Float3" or "Float4"))
                return false;
        }

        return true;
    }

    private static bool CloseFloats(int a, int b)
    {
        float x = BitConverter.Int32BitsToSingle(a), y = BitConverter.Int32BitsToSingle(b);
        return float.IsFinite(x) && float.IsFinite(y) && (a < 0) == (b < 0) && Math.Abs((long)a - b) <= 8;
    }

    private static async Task<List<(ResourceKey Key, byte[] Data)>> ReadSimData(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        var resources = new List<(ResourceKey Key, byte[] Data)>();
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == SimDataType).ToList())
        {
            var data = (await package.GetResourceDataAsync(entry)).ToArray();
            if (data.Length > 0)
                resources.Add((entry.Key, data));
        }

        return resources;
    }
}
