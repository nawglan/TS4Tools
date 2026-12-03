using AwesomeAssertions;
using TS4Tools.Cli.Commands;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// CLI commands on an entry whose zlib stream has a wrong Adler-32 (seen in mods, GitHub issue 149).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Compression/Inflater.cs lines 771-773: legacy returns once
///   its buffer is full and never reads the trailer, so it returns this data too. The port does the same
///   (Decompressor.InflateLenient) but .NET's ZLibStream rejects the trailer first.
/// - The data then looks like clean data. Legacy has no report for it; scan, unpack and extract add one so that the
///   damage stays visible.
/// </summary>
public class RepairedReadCliTests
{
    private static readonly ResourceKey Key = new(TestPackages.StblType, 0, 0x149);

    /// <summary>
    /// Writes a package with one valid, ZLIB-compressed STBL, then flips bits in the last byte of its stored chunk
    /// (the Adler-32 trailer). The library never writes such a stream, so the file is patched.
    /// </summary>
    internal static async Task<string> CreateAsync(Scratch scratch)
    {
        var stbl = new StblResource(Key, ReadOnlyMemory<byte>.Empty);
        stbl.Add(1, new string('A', 400));

        string path = scratch.PathOf("bad-adler.package");
        await TestPackages.CreateAsync(path, [new TestResource(Key, stbl.Data.ToArray())]);

        uint offset, fileSize;
        await using (var package = await DbpfPackage.OpenAsync(path))
        {
            var entry = package.Find(Key)!;
            entry.FileSize.Should().BeLessThan(entry.MemorySize, "the fixture must be stored compressed");
            (offset, fileSize) = (entry.ChunkOffset, entry.FileSize);
        }

        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[offset + fileSize - 1] ^= 0x5A;
        await File.WriteAllBytesAsync(path, bytes);
        return path;
    }

    [Fact]
    public async Task Scan_ReportsRepairedRead_NotOkAndNotAProblem()
    {
        using var scratch = new Scratch();
        string path = await CreateAsync(scratch);

        var report = await ScanEngine.ScanAsync([path], new ScanOptions(true, 1, null), ScanEngine.CreateRegistry(), PathRedactor.None, null, null, CancellationToken.None);

        var stats = report.Types[TestPackages.StblType];
        stats.Counts[(int)ScanClass.RepairedRead].Should().Be(1);
        stats.Counts[(int)ScanClass.Ok].Should().Be(0);
        stats.Problems.Should().Be(0);
        report.HasProblems.Should().BeFalse();
        stats.Samples[(int)ScanClass.RepairedRead].Single().Detail.Should().Be("read: zlib checksum ignored");
    }

    [Fact]
    public async Task ScanCommand_WritesRepairedReadToEveryReport()
    {
        using var scratch = new Scratch();
        string path = await CreateAsync(scratch);
        string json = scratch.PathOf("out", "report.json");
        string md = scratch.PathOf("out", "report.md");

        // Without --roundtrip: the repair happens on the read, so the class does not depend on the option.
        var run = await CliRunner.RunAsync("scan", path, "--quiet", "--json", json, "--markdown", md);

        run.ExitCode.Should().Be(0, run.Out);
        run.Out.Should().Contain("repaired-read 1").And.Contain("ok 0").And.Contain("repaired-read: the stored zlib stream");
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        doc.RootElement.GetProperty("totals").GetProperty("repaired-read").GetInt64().Should().Be(1);
        var type = doc.RootElement.GetProperty("types").EnumerateArray().Single();
        type.GetProperty("samples").GetProperty("repaired-read").EnumerateArray().Single()
            .GetProperty("detail").GetString().Should().Be("read: zlib checksum ignored");

        string markdown = await File.ReadAllTextAsync(md);
        markdown.Should().Contain("**repaired-read**").And.Contain("| repaired-read | 1 |").And.Contain("## Repaired reads");
        markdown.Should().Contain("`220557DA:00000000:0000000000000149`").And.Contain("read: zlib checksum ignored");
        doc.RootElement.GetProperty("hasProblems").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Scan_ProblemResourceWithRepairedRead_KeepsItsClassAndGetsTheNote()
    {
        using var scratch = new Scratch();
        string path = scratch.PathOf("bad-adler-not-stbl.package");
        // Compressible bytes that are not a string table: the wrapper throws, and the read was repaired.
        await TestPackages.CreateAsync(path, [new TestResource(Key, TestPackages.Compressible(400))]);
        uint end;
        await using (var package = await DbpfPackage.OpenAsync(path))
        {
            var entry = package.Find(Key)!;
            end = entry.ChunkOffset + entry.FileSize;
        }
        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[end - 1] ^= 0x5A;
        await File.WriteAllBytesAsync(path, bytes);

        var report = await ScanEngine.ScanAsync([path], new ScanOptions(false, 1, null), ScanEngine.CreateRegistry(), PathRedactor.None, null, null, CancellationToken.None);

        var stats = report.Types[TestPackages.StblType];
        stats.Counts[(int)ScanClass.ParseError].Should().Be(1);
        stats.Counts[(int)ScanClass.RepairedRead].Should().Be(0);
        report.HasProblems.Should().BeTrue();
        stats.Samples[(int)ScanClass.ParseError].Single().Detail.Should().EndWith("; read: zlib checksum ignored");
    }

    [Fact]
    public async Task ScanCommand_ProblemAndRepairedReadInOneType_MarkdownTableShowsBoth()
    {
        // One parse error and one repaired read of the same type: the row must account for both resources.
        using var scratch = new Scratch();
        string dir = scratch.PathOf("corpus");
        Directory.CreateDirectory(dir);
        File.Move(await CreateAsync(scratch), Path.Combine(dir, "bad-adler.package"));
        await TestPackages.CreateAsync(Path.Combine(dir, "broken.package"),
            [new TestResource(new ResourceKey(TestPackages.StblType, 0, 2), Encoding.ASCII.GetBytes("XXXXnot a string table at all"))]);
        string json = scratch.PathOf("out", "report.json");
        string md = scratch.PathOf("out", "report.md");

        var run = await CliRunner.RunAsync("scan", dir, "--quiet", "--json", json, "--markdown", md);

        run.ExitCode.Should().Be(1, run.Out);
        string markdown = await File.ReadAllTextAsync(md);
        markdown.Should().Contain("| roundtrip-mismatch | empty | legacy-normalized | repaired-read |");
        markdown.Should().Contain("| `0x220557DA` | STBL | ").And.Contain("| 2 | 0 | 0 | 1 | 0 | 0 | 0 | 1 |");
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        doc.RootElement.GetProperty("hasProblems").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("problemResources").GetInt64().Should().Be(1);
        doc.RootElement.GetProperty("types").EnumerateArray().Single().GetProperty("problemResources").GetInt64().Should().Be(1);
        markdown.Should().Contain("a save that does not touch the resource keeps the damaged stream");
    }

    [Fact]
    public async Task Compare_DamagedStreamAgainstItsRepack_IsIdenticalButNamesTheDamagedPackage()
    {
        // unpack then pack stores the repaired data with a correct checksum. The data is equal, so compare finds
        // no difference; the note is then the only sign that the stored stream changed.
        using var scratch = new Scratch();
        string package = await CreateAsync(scratch);
        string dir = scratch.PathOf("unpacked");
        string rebuilt = scratch.PathOf("rebuilt.package");
        (await CliRunner.RunAsync("unpack", package, dir)).ExitCode.Should().Be(0);
        (await CliRunner.RunAsync("pack", dir, rebuilt)).ExitCode.Should().Be(0);

        var run = await CliRunner.RunAsync("compare", package, rebuilt);

        run.ExitCode.Should().Be(0, run.Out);
        run.Out.Should().Contain("IDENTICAL");
        run.Out.Should().Contain("note: #0 220557DA:00000000:0000000000000149: damaged zlib stream in package a, zlib checksum ignored");
        run.Out.Should().NotContain("in package b");
    }

    [Fact]
    public async Task Compare_CleanPackages_PrintNoNote()
    {
        using var scratch = new Scratch();
        string path = scratch.PathOf("clean.package");
        await TestPackages.CreateAsync(path, [new TestResource(Key, TestPackages.Compressible(400))]);

        var run = await CliRunner.RunAsync("compare", path, path);

        run.ExitCode.Should().Be(0, run.Out);
        run.Out.Should().NotContain("note:");
    }

    [Fact]
    public async Task Unpack_ManyDamagedStreams_NamesTheFirstOnesAndCountsTheRest()
    {
        using var scratch = new Scratch();
        string path = scratch.PathOf("many.package");
        int total = UnpackCommand.MaxRepairWarnings + 3;
        var stbl = new StblResource(Key, ReadOnlyMemory<byte>.Empty);
        stbl.Add(1, new string('A', 400));
        byte[] data = stbl.Data.ToArray();
        await TestPackages.CreateAsync(path,
            Enumerable.Range(1, total).Select(i => new TestResource(new ResourceKey(TestPackages.StblType, 0, (ulong)i), data)));
        var ends = new List<uint>();
        await using (var package = await DbpfPackage.OpenAsync(path))
            ends.AddRange(package.Resources.Select(e => e.ChunkOffset + e.FileSize));
        byte[] bytes = await File.ReadAllBytesAsync(path);
        foreach (uint end in ends) bytes[end - 1] ^= 0x5A;
        await File.WriteAllBytesAsync(path, bytes);

        var run = await CliRunner.RunAsync("unpack", path, scratch.PathOf("unpacked"));

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Split('\n').Count(l => l.Contains("damaged zlib stream, zlib checksum ignored", StringComparison.Ordinal))
            .Should().Be(UnpackCommand.MaxRepairWarnings);
        // The names past the cap are in a file: no other command can list them (scan skips unwrapped types).
        string listPath = scratch.PathOf("unpacked", UnpackCommand.RepairedReadsFileName);
        run.Err.Should().Contain($"warning: 3 more resource(s) with a damaged zlib stream; {listPath} lists all {total}");
        var listed = await File.ReadAllLinesAsync(listPath);
        listed.Should().HaveCount(total).And.OnlyContain(l => l.StartsWith("resources/", StringComparison.Ordinal));

        // 'pack' ignores the list file, and a clean unpack over the directory removes it.
        var pack = await CliRunner.RunAsync("pack", scratch.PathOf("unpacked"), scratch.PathOf("rebuilt.package"));
        pack.ExitCode.Should().Be(0, pack.Err);
        string clean = scratch.PathOf("clean.package");
        await TestPackages.CreateAsync(clean, [new TestResource(Key, TestPackages.Compressible(400))]);
        (await CliRunner.RunAsync("unpack", clean, scratch.PathOf("unpacked"), "--force")).ExitCode.Should().Be(0);
        File.Exists(listPath).Should().BeFalse();
    }

    [Fact]
    public async Task Unpack_StopsOnALaterBrokenEntry_StillWarnsAboutTheRepairedFileItWrote()
    {
        // Entry 1 has a wrong checksum (repaired and written). Entry 2 has deflate data that cannot be decoded,
        // so the unpack fails there. The file of entry 1 looks clean, so its warning must not be lost.
        using var scratch = new Scratch();
        string path = scratch.PathOf("partial.package");
        var stbl = new StblResource(Key, ReadOnlyMemory<byte>.Empty);
        stbl.Add(1, new string('A', 400));
        byte[] data = stbl.Data.ToArray();
        await TestPackages.CreateAsync(path,
        [
            new TestResource(new ResourceKey(TestPackages.StblType, 0, 1), data),
            new TestResource(new ResourceKey(TestPackages.StblType, 0, 2), data),
        ]);
        (uint Offset, uint Size)[] chunks;
        await using (var package = await DbpfPackage.OpenAsync(path))
            chunks = [.. package.Resources.Select(e => (e.ChunkOffset, e.FileSize))];
        byte[] bytes = await File.ReadAllBytesAsync(path);
        bytes[chunks[0].Offset + chunks[0].Size - 1] ^= 0x5A;                  // entry 1: Adler-32 trailer
        bytes.AsSpan((int)chunks[1].Offset + 2, (int)chunks[1].Size - 6).Fill(0xFF);   // entry 2: deflate data
        await File.WriteAllBytesAsync(path, bytes);
        string dir = scratch.PathOf("unpacked");

        var run = await CliRunner.RunAsync("unpack", path, dir, "--parallel", "1");

        run.ExitCode.Should().NotBe(0, "entry 2 cannot be read");
        run.Err.Should().Contain("warning: resources/220557DA_00000000_0000000000000001")
            .And.Contain("damaged zlib stream, zlib checksum ignored");
        File.Exists(Path.Combine(dir, UnpackCommand.RepairedReadsFileName)).Should().BeTrue();
    }

    [Fact]
    public async Task Compare_ManyDamagedStreams_NotesAreInIndexOrderAndCounted()
    {
        using var scratch = new Scratch();
        string path = scratch.PathOf("many.package");
        const int Total = 60;
        var stbl = new StblResource(Key, ReadOnlyMemory<byte>.Empty);
        stbl.Add(1, new string('A', 400));
        byte[] data = stbl.Data.ToArray();
        await TestPackages.CreateAsync(path,
            Enumerable.Range(1, Total).Select(i => new TestResource(new ResourceKey(TestPackages.StblType, 0, (ulong)i), data)));
        var ends = new List<uint>();
        await using (var package = await DbpfPackage.OpenAsync(path))
            ends.AddRange(package.Resources.Select(e => e.ChunkOffset + e.FileSize));
        byte[] bytes = await File.ReadAllBytesAsync(path);
        foreach (uint end in ends) bytes[end - 1] ^= 0x5A;
        await File.WriteAllBytesAsync(path, bytes);

        // The same package on both sides: every resource has a note for package a and one for package b.
        var result = await CompareCommand.CompareAsync(path, path, 4, CancellationToken.None);

        result.Identical.Should().BeTrue();
        result.RepairNoteCount.Should().Be(2 * Total);
        result.RepairNotes.Should().HaveCount(50);
        result.RepairNotes.Select(n => int.Parse(n[1..n.IndexOf(' ', StringComparison.Ordinal)], System.Globalization.CultureInfo.InvariantCulture))
            .Should().BeInAscendingOrder().And.StartWith([0, 0, 1, 1, 2, 2]);
        result.RepairNotes[0].Should().Contain("in package a");
        result.RepairNotes[1].Should().Contain("in package b");

        var run = await CliRunner.RunAsync("compare", path, path);
        run.Out.Should().Contain($"note: ... {(2 * Total) - 50} more note(s) about a damaged zlib stream");
    }

    [Fact]
    public async Task Extract_WarnsAndWritesTheData()
    {
        using var scratch = new Scratch();
        string package = await CreateAsync(scratch);
        string outFile = scratch.PathOf("out.bin");

        var run = await CliRunner.RunAsync("extract", package, "220557DA:00000000:0000000000000149", outFile);

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("warning: 220557DA:00000000:0000000000000149: damaged zlib stream, zlib checksum ignored");
        BinaryPrimitives.ReadUInt32LittleEndian(await File.ReadAllBytesAsync(outFile)).Should().Be(StblResource.Magic);
    }

    [Fact]
    public async Task Unpack_WarnsWithTheFileName()
    {
        using var scratch = new Scratch();
        string package = await CreateAsync(scratch);
        string dir = scratch.PathOf("unpacked");

        var run = await CliRunner.RunAsync("unpack", package, dir);

        run.ExitCode.Should().Be(0, run.Err);
        string name = Path.GetFileName(Directory.GetFiles(Path.Combine(dir, "resources")).Single());
        run.Err.Should().Contain($"warning: resources/{name}: damaged zlib stream, zlib checksum ignored");
    }

    [Fact]
    public async Task Unpack_CleanPackage_DoesNotWarn()
    {
        using var scratch = new Scratch();
        string path = scratch.PathOf("clean.package");
        await TestPackages.CreateAsync(path, [new TestResource(Key, TestPackages.Compressible(400))]);

        var run = await CliRunner.RunAsync("unpack", path, scratch.PathOf("unpacked"));

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().NotContain("warning");
    }
}
