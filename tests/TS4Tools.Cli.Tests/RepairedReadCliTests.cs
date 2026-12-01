using AwesomeAssertions;
using TS4Tools.Cli.Scan;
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
    private const uint StblType = 0x220557DA;
    private static readonly ResourceKey Key = new(StblType, 0, 0x149);

    /// <summary>
    /// Writes a package with one valid, ZLIB-compressed STBL, then flips bits in the last byte of its stored chunk
    /// (the Adler-32 trailer). The library never writes such a stream, so the file is patched.
    /// </summary>
    private static async Task<string> CreateAsync(Scratch scratch)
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

        var report = await ScanEngine.ScanAsync([path], new ScanOptions(true, 1, null), ScanEngine.CreateRegistry(), null, CancellationToken.None);

        var stats = report.Types[StblType];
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

        var report = await ScanEngine.ScanAsync([path], new ScanOptions(false, 1, null), ScanEngine.CreateRegistry(), null, CancellationToken.None);

        var stats = report.Types[StblType];
        stats.Counts[(int)ScanClass.ParseError].Should().Be(1);
        stats.Counts[(int)ScanClass.RepairedRead].Should().Be(0);
        report.HasProblems.Should().BeTrue();
        stats.Samples[(int)ScanClass.ParseError].Single().Detail.Should().EndWith("; read: zlib checksum ignored");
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
