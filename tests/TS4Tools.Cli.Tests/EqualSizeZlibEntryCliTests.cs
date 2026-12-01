using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// CLI commands on an entry whose FileSize equals MemorySize, labelled ZLIB (0x5A42), whose stored bytes are a zlib
/// stream exactly as long as its data (seen in mods, GitHub issue 149).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 659-666: legacy returns the stored bytes for
///   every equal-size entry. The game reads these resources, so the port inflates them (see DbpfPackage
///   ReadResourceDataAsync). extract, unpack and compare must all see the inflated data.
/// </summary>
public class EqualSizeZlibEntryCliTests
{
    private static readonly ResourceKey Key = new(0x220557DA, 0, 0x149);

    // 18 bytes and their 18-byte zlib stream; see TS4Tools.Core.Tests EqualSizeZlibEntryTests for how they were made.
    private static readonly byte[] Plain = Convert.FromHexString("243280C147451C0B41414141414141414141");
    private static readonly byte[] SameLengthZlib = Convert.FromHexString("78DA53316A38E8EE2AC3ED080700305E04D5");

    /// <summary>
    /// Writes a package whose single entry stores <see cref="SameLengthZlib"/> with equal sizes and label 0x5A42.
    /// The library never writes such an entry, so it is saved stored (0x0000) and the label is patched in the index.
    /// </summary>
    private static async Task<string> CreateAsync(Scratch scratch)
    {
        string path = scratch.PathOf("equal-size.package");
        await TestPackages.CreateAsync(path, [new TestResource(Key, SameLengthZlib, Compression: 0x0000)]);

        byte[] bytes = await File.ReadAllBytesAsync(path);
        // Index entry tail: FileSize | 0x80000000, MemSize, label 0x0000, Unknown2 1.
        byte[] tail = [0x12, 0, 0, 0x80, 0x12, 0, 0, 0, 0, 0, 1, 0];
        int at = bytes.AsSpan().IndexOf(tail);
        at.Should().BeGreaterThan(0);
        bytes.AsSpan().LastIndexOf(tail).Should().Be(at);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at + 8), 0x5A42);
        await File.WriteAllBytesAsync(path, bytes);

        await using var check = await DbpfPackage.OpenAsync(path);
        var entry = check.Find(Key)!;
        entry.CompressionType.Should().Be(0x5A42);
        entry.FileSize.Should().Be(entry.MemorySize);
        return path;
    }

    [Fact]
    public async Task Extract_WritesInflatedData()
    {
        using var scratch = new Scratch();
        string package = await CreateAsync(scratch);
        string outFile = scratch.PathOf("out.bin");

        var run = await CliRunner.RunAsync("extract", package, "220557DA:00000000:0000000000000149", outFile);

        run.ExitCode.Should().Be(0, run.Err);
        (await File.ReadAllBytesAsync(outFile)).Should().Equal(Plain);
    }

    [Fact]
    public async Task UnpackPackCompare_SeesInflatedData()
    {
        using var scratch = new Scratch();
        string package = await CreateAsync(scratch);
        string dir = scratch.PathOf("unpacked");

        var unpack = await CliRunner.RunAsync("unpack", package, dir);
        unpack.ExitCode.Should().Be(0, unpack.Err);
        var file = Directory.GetFiles(Path.Combine(dir, "resources")).Single();
        (await File.ReadAllBytesAsync(file)).Should().Equal(Plain);

        string rebuilt = scratch.PathOf("rebuilt.package");
        var pack = await CliRunner.RunAsync("pack", dir, rebuilt);
        pack.ExitCode.Should().Be(0, pack.Err);

        await using (var p = await DbpfPackage.OpenAsync(rebuilt))
            (await p.GetResourceDataAsync(p.Find(Key)!)).ToArray().Should().Equal(Plain);

        // The data is the same. Only the label can change: the writer keeps zlib data only when it is smaller.
        var compare = await CliRunner.RunAsync("compare", package, rebuilt);
        compare.Out.Should().NotContain("data differs");
    }
}
