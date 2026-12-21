using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Privacy;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <c>unpack --type</c> and the <c>pack</c> of its directory (GitHub issue 154): only the files of the selected types are
/// written, and <c>pack</c> copies the other resources from the source package as they are.
///
/// LEGACY ANALYSIS:
/// - Legacy has no type filter for an export: s4pe exports the resources that the user selects
///   (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1796-1880).
/// - Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 418-424: s4pe imports a resource of another package
///   as its decompressed data. The copy here keeps the stored chunk (see DbpfPackage.AddStoredCopy).
/// </summary>
public class UnpackTypeFilterTests
{
    private static readonly ResourceKey StblKey = new(TestPackages.StblType, 0x80000000, 0x0123456789ABCDEF);
    private static readonly ResourceKey DupKey = new(0x12345678, 0, 0xAA);
    private static readonly ResourceKey PlainKey = new(0x0333406C, 0x00000001, 0xFEDCBA9876543210);
    private static readonly ResourceKey DeletedKey = new(0x81CA1A10, 0, 0x99);
    private static readonly ResourceKey TuningKey = new(0x03B33DDF, 0, 0x2027);
    private static readonly ResourceKey RefPackKey = new(0x00B2D882, 0, 0x77);

    // RefPack chunk: type byte 0x10, marker 0xFB, 3-byte BE size (8), plain-text run 0xE1 (8 literals), end marker 0xFC.
    private static readonly byte[] RefPackPlain = "REFPACK!"u8.ToArray();
    private static readonly byte[] RefPackStored = [0x10, 0xFB, 0x00, 0x00, 0x08, 0xE1, .. RefPackPlain, 0xFC];

    private static readonly byte[] TuningXml = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"my_buff\" s=\"8231\">\r\n</I>\r\n"u8.ToArray();

    private static List<TestResource> SampleResources() =>
    [
        new(StblKey, TestPackages.Compressible(4000)),
        new(DupKey, TestPackages.Compressible(3000, 5)),
        new(PlainKey, TestPackages.Random(500, 1), Compression: 0x0000),
        new(DupKey, TestPackages.Random(200, 2), Compression: 0x0000, Unknown2: 3),
        new(DeletedKey, [], Compression: 0xFFE0),
        new(TuningKey, TuningXml),
        new(DupKey, TestPackages.Compressible(100, 3)),
    ];

    private static void SampleHeader(DbpfPackage p)
    {
        p.UserVersionMinor = 12000;
        p.CreationTime = 42;
    }

    private static Task<string> CreateSampleAsync(Scratch scratch, string name = "original.package") =>
        TestPackages.CreateAsync(scratch.PathOf(name), SampleResources(), SampleHeader);

    private static async Task<string> UnpackAsync(string package, string dir, params string[] extra)
    {
        var run = await CliRunner.RunAsync(["unpack", package, dir, .. extra]);
        run.ExitCode.Should().Be(0, run.Err);
        return dir;
    }

    private static async Task<CliRun> CompareAsync(string a, string b) => await CliRunner.RunAsync("compare", a, b);

    private static string[] FileNames(string dir) =>
        Directory.GetFiles(Path.Combine(dir, "resources")).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToArray();

    private static JsonElement Manifest(string dir, out JsonDocument doc)
    {
        doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "manifest.json")));
        return doc.RootElement;
    }

    [Fact]
    public async Task Unpack_Type_WritesOnlyThoseFiles_AndAManifestOfEveryEntry()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = scratch.PathOf("work");
        var run = await CliRunner.RunAsync("unpack", original, dir, "--type", "0x12345678");
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("Unpacked 3 of 7 resources").And.Contain("copies the other 4 from");

        // The duplicate suffixes are those of a full unpack.
        FileNames(dir).Should().Equal(
            "12345678_00000000_00000000000000AA.1.bnry",
            "12345678_00000000_00000000000000AA.2.bnry",
            "12345678_00000000_00000000000000AA.bnry");

        var root = Manifest(dir, out var doc);
        using (doc)
        {
            root.GetProperty("formatVersion").GetInt32().Should().Be(3);
            var filter = root.GetProperty("filter");
            filter.GetProperty("types").EnumerateArray().Select(t => t.GetString()).Should().Equal("0x12345678");
            filter.GetProperty("sourcePath").GetString().Should().Be(original);
            filter.GetProperty("sourceFullPath").GetString().Should().Be(Path.GetFullPath(original));
            filter.GetProperty("sourceSize").GetInt64().Should().Be(new FileInfo(original).Length);
            filter.GetProperty("sourceSha256").GetString().Should()
                .Be(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original))));

            var resources = root.GetProperty("resources").EnumerateArray().ToList();
            resources.Should().HaveCount(7);
            resources[0].GetProperty("type").GetString().Should().Be("0x220557DA");
            resources[0].GetProperty("unpacked").GetBoolean().Should().BeFalse();
            resources[0].GetProperty("sourceIndex").GetInt32().Should().Be(0);
            resources[0].TryGetProperty("file", out _).Should().BeFalse();
            resources[0].GetProperty("compressionType").GetString().Should().Be("0x5A42");
            resources[1].TryGetProperty("unpacked", out _).Should().BeFalse();
            resources[1].TryGetProperty("sourceIndex", out _).Should().BeFalse();
            resources[1].GetProperty("file").GetString().Should().Be("resources/12345678_00000000_00000000000000AA.bnry");
            resources[5].GetProperty("sourceIndex").GetInt32().Should().Be(5);
        }
    }

    [Fact]
    public async Task UnpackTypeThenPack_Unedited_IsIdentical_AndCopiesTheStoredBytes()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", TestPackages.StblType.ToString("X8", CultureInfo.InvariantCulture));
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("Packed 7 resources").And.Contain("(1 from manifest, 0 edited, 0 added, 0 dropped, 6 copied from the source package)");
        run.Err.Should().NotContain("warning");

        var compare = await CompareAsync(original, rebuilt);
        compare.ExitCode.Should().Be(0, compare.Out);
        compare.Out.Should().Contain("IDENTICAL");

        await using var a = await DbpfPackage.OpenAsync(original);
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        TestPackages.HeaderFields(b).Should().Be(TestPackages.HeaderFields(a));
        byte[] aBytes = await File.ReadAllBytesAsync(original);
        byte[] bBytes = await File.ReadAllBytesAsync(rebuilt);
        for (int i = 0; i < a.ResourceCount; i++)
        {
            var x = a.Resources[i];
            var y = b.Resources[i];
            y.Key.Should().Be(x.Key);
            y.CompressionType.Should().Be(x.CompressionType);
            DbpfPackage.GetUnknown2(y).Should().Be(DbpfPackage.GetUnknown2(x));
            y.FileSize.Should().Be(x.FileSize);
            bBytes.AsSpan((int)y.ChunkOffset, (int)y.FileSize).ToArray()
                .Should().Equal(aBytes.AsSpan((int)x.ChunkOffset, (int)x.FileSize).ToArray());
        }
    }

    [Fact]
    public async Task UnpackTypeThenPack_KeepsARefPackChunk()
    {
        // A full unpack -> pack re-encodes RefPack as ZLIB. A resource that was not unpacked is copied as it is.
        using var scratch = new Scratch();
        string original = scratch.PathOf("refpack.package");
        await File.WriteAllBytesAsync(original, RawPackage(
        [
            (StblKey, TestPackages.ValidStbl(), (uint)TestPackages.ValidStbl().Length, 0x0000),
            (RefPackKey, RefPackStored, (uint)RefPackPlain.Length, 0xFFFF),
        ]));
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().NotContain("RefPack");

        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.Resources[1].CompressionType.Should().Be(0xFFFF);
        (await b.GetResourceDataAsync(b.Resources[1])).ToArray().Should().Equal(RefPackPlain);
        var compare = await CompareAsync(original, rebuilt);
        compare.ExitCode.Should().Be(0, compare.Out);
    }

    [Fact]
    public async Task UnpackTypeThenPack_EditedFile_IsTheOnlyDifference()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        string file = Path.Combine(dir, "resources", "03B33DDF_00000000_0000000000002027.xml");
        await File.WriteAllTextAsync(file, Encoding.UTF8.GetString(TuningXml).Replace("my_buff", "my_buff_edited", StringComparison.Ordinal));
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("(1 from manifest, 1 edited, 0 added, 0 dropped, 6 copied from the source package)");

        await using var a = await DbpfPackage.OpenAsync(original);
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.Resources.Select(e => e.Key).Should().Equal(a.Resources.Select(e => e.Key));
        for (int i = 0; i < a.ResourceCount; i++)
        {
            byte[] x = (await a.GetResourceDataAsync(a.Resources[i])).ToArray();
            byte[] y = (await b.GetResourceDataAsync(b.Resources[i])).ToArray();
            if (a.Resources[i].Key == TuningKey)
                Encoding.UTF8.GetString(y).Should().Contain("my_buff_edited");
            else
                y.Should().Equal(x);
        }
        (await CompareAsync(original, rebuilt)).ExitCode.Should().Be(1);
    }

    [Fact]
    public async Task UnpackTypeThenPack_AddedFile_IsAdded()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        // A type that was not unpacked, and a key that is new.
        var newKey = new ResourceKey(0x0333406C, 0, 0x1234);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(newKey, 0)), [5, 6, 7]);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("Packed 8 resources").And.Contain("1 added");

        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.Resources[^1].Key.Should().Be(newKey);
        (await b.GetResourceDataAsync(b.Resources[^1])).ToArray().Should().Equal(5, 6, 7);
    }

    [Fact]
    public async Task UnpackTypeThenPack_FileOfAResourceThatWasNotUnpacked_ReplacesItInPlace()
    {
        // The user extracts one resource, edits it and puts it in resources/: it takes the place of the copy.
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(PlainKey, 0)), [1, 2, 3]);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("replaced: resources/" + KeyFormat.FileName(PlainKey, 0)).And.NotContain("duplicate");
        run.Out.Should().Contain("Packed 7 resources").And.Contain("(2 from manifest, 1 edited, 0 added, 0 dropped, 5 copied from the source package)");

        await using var a = await DbpfPackage.OpenAsync(original);
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.Resources.Select(e => e.Key).Should().Equal(a.Resources.Select(e => e.Key));
        var replaced = b.Resources[2];
        replaced.Key.Should().Be(PlainKey);
        replaced.CompressionType.Should().Be(0x0000);
        (await b.GetResourceDataAsync(replaced)).ToArray().Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task UnpackTypeThenPack_ReplacementKeepsUnknown2_AndTwoFilesKeepTheDuplicateRule()
    {
        using var scratch = new Scratch();
        var key = new ResourceKey(0x0333406C, 0, 0x55);
        string original = await TestPackages.CreateAsync(scratch.PathOf("u2.package"),
        [
            new(StblKey, TestPackages.ValidStbl()),
            new(key, TestPackages.Compressible(300), Unknown2: 7),
        ]);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string name = KeyFormat.FileName(key, 0);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", name), [9]);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", name + ".bak"), [8]);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("replaced: resources/" + name + " ")
            .And.Contain(name + ".bak: key").And.Contain("already in the package, added as a duplicate");

        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.ResourceCount.Should().Be(3);
        DbpfPackage.GetUnknown2(b.Resources[1]).Should().Be(7);
        (await b.GetResourceDataAsync(b.Resources[1])).ToArray().Should().Equal(9);
        (await b.GetResourceDataAsync(b.Resources[2])).ToArray().Should().Equal(8);
    }

    [Fact]
    public async Task UnpackTypeThenPack_ReplacementOfARefPackCopy_IsStoredAsZlib()
    {
        using var scratch = new Scratch();
        string original = scratch.PathOf("refpack.package");
        await File.WriteAllBytesAsync(original, RawPackage(
        [
            (StblKey, TestPackages.ValidStbl(), (uint)TestPackages.ValidStbl().Length, 0x0000),
            (RefPackKey, RefPackStored, (uint)RefPackPlain.Length, 0xFFFF),
        ]));
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(RefPackKey, 0)), TestPackages.Compressible(2000));
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("1 RefPack (0xFFFF) resource(s) re-encoded as ZLIB");
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.Resources[1].CompressionType.Should().Be(0x5A42);
        (await b.GetResourceDataAsync(b.Resources[1])).ToArray().Should().Equal(TestPackages.Compressible(2000));
    }

    [Fact]
    public async Task UnpackTypeThenPack_SuffixOfAKeyThatIsThereOnce_AddsADuplicate_AndKeepsTheOriginal()
    {
        // .1 is the name of a second entry with the key; the source holds one, so the file is a wanted duplicate.
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(PlainKey, 1)), [1, 2, 3]);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().NotContain("replaced:").And.Contain("added as a duplicate");
        await using var a = await DbpfPackage.OpenAsync(original);
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.ResourceCount.Should().Be(8);
        (await b.GetResourceDataAsync(b.Resources[2])).ToArray().Should().Equal((await a.GetResourceDataAsync(a.Resources[2])).ToArray());
        b.Resources[^1].Key.Should().Be(PlainKey);
        (await b.GetResourceDataAsync(b.Resources[^1])).ToArray().Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task UnpackTypeThenPack_SuffixesPickTheEntryOfTheKey_AndBeyondTheCountAdds()
    {
        // DupKey is at index 1 (no suffix), 3 (.1) and 6 (.2), as a full unpack names them.
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(DupKey, 0)), [10]);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(DupKey, 2)), [12]);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(DupKey, 3)), [13]);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("Packed 8 resources").And.Contain("2 edited, 1 added");
        await using var a = await DbpfPackage.OpenAsync(original);
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        (await b.GetResourceDataAsync(b.Resources[1])).ToArray().Should().Equal(10);
        (await b.GetResourceDataAsync(b.Resources[3])).ToArray().Should().Equal((await a.GetResourceDataAsync(a.Resources[3])).ToArray());
        DbpfPackage.GetUnknown2(b.Resources[3]).Should().Be(3);
        (await b.GetResourceDataAsync(b.Resources[6])).ToArray().Should().Equal(12);
        b.Resources[^1].Key.Should().Be(DupKey);
        (await b.GetResourceDataAsync(b.Resources[^1])).ToArray().Should().Equal(13);
    }

    [Fact]
    public async Task UnpackTypeThenPack_FileForTheSecondEntryOnly_ReplacesThatOne()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", KeyFormat.FileName(DupKey, 1)), [11]);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("Packed 7 resources").And.Contain("1 edited, 0 added");
        await using var a = await DbpfPackage.OpenAsync(original);
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        for (int i = 0; i < a.ResourceCount; i++)
        {
            byte[] y = (await b.GetResourceDataAsync(b.Resources[i])).ToArray();
            if (i == 3)
                y.Should().Equal(11);
            else
                y.Should().Equal((await a.GetResourceDataAsync(a.Resources[i])).ToArray());
        }
        DbpfPackage.GetUnknown2(b.Resources[3]).Should().Be(3);
    }

    [Fact]
    public async Task UnpackTypeThenPack_MissingFileOfAnUnpackedEntry_IsDropped()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        File.Delete(Path.Combine(dir, "resources", "03B33DDF_00000000_0000000000002027.xml"));
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("file missing, entry").And.Contain("dropped");
        run.Out.Should().Contain("Packed 6 resources").And.Contain("1 dropped");

        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        b.Find(TuningKey).Should().BeNull();
    }

    [Fact]
    public async Task Pack_SourceMissing_FailsBeforeWriting_AndNamesTheFileAndSource()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        File.Move(original, scratch.PathOf("moved.package"));
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("source package not found").And.Contain(Path.GetFullPath(original)).And.Contain("--source");
        File.Exists(rebuilt).Should().BeFalse();
        Directory.GetFiles(scratch.Root).Should().NotContain(f => f.Contains("rebuilt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pack_SourceChanged_FailsBeforeWriting()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string rebuilt = scratch.PathOf("rebuilt.package");

        // The same size, other bytes: the hash finds it.
        byte[] bytes = await File.ReadAllBytesAsync(original);
        bytes[200] ^= 0xFF;
        await File.WriteAllBytesAsync(original, bytes);
        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("is not the package that was unpacked").And.Contain("SHA-256").And.Contain("--source");
        File.Exists(rebuilt).Should().BeFalse();

        // Another size.
        await File.WriteAllBytesAsync(original, [.. bytes, 0]);
        run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("is not the package that was unpacked").And.Contain("size").And.Contain(original);
        File.Exists(rebuilt).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_Source_FindsAPackageThatMoved()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string moved = scratch.PathOf("elsewhere", "moved.package");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.Move(original, moved);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt, "--source", moved);
        run.ExitCode.Should().Be(0, run.Err);
        var compare = await CompareAsync(moved, rebuilt);
        compare.ExitCode.Should().Be(0, compare.Out);

        // --source must still be the same file.
        string other = await TestPackages.CreateAsync(scratch.PathOf("other.package"), [new(StblKey, [1, 2, 3])]);
        run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt2.package"), "--source", other);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("is not the package that was unpacked").And.Contain(other);
        File.Exists(scratch.PathOf("rebuilt2.package")).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_OutputIsTheSource_IsRefused()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        byte[] before = await File.ReadAllBytesAsync(original);

        var run = await CliRunner.RunAsync("pack", dir, original, "--force");
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("is the source package");
        (await File.ReadAllBytesAsync(original)).Should().Equal(before);
    }

    [Fact]
    public async Task Pack_OldManifest_PacksAsBefore_AndRefusesSource()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"));
        var root = Manifest(dir, out var doc);
        using (doc)
        {
            root.GetProperty("formatVersion").GetInt32().Should().Be(1);
            root.TryGetProperty("filter", out _).Should().BeFalse();
            foreach (var r in root.GetProperty("resources").EnumerateArray())
                r.TryGetProperty("unpacked", out _).Should().BeFalse();
        }

        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt.package"));
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().NotContain("copied");
        (await CompareAsync(original, scratch.PathOf("rebuilt.package"))).ExitCode.Should().Be(0);

        run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt2.package"), "--source", original);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("--source is only for");
    }

    [Fact]
    public async Task Pack_EntryNotUnpacked_WithoutFilter_IsRefused()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string path = Path.Combine(dir, "manifest.json");
        var node = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        node.Remove("filter");
        await File.WriteAllTextAsync(path, node.ToJsonString());

        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("was not unpacked").And.Contain("filter");
    }

    [Theory]
    [InlineData("xyz")]
    [InlineData("")]
    [InlineData(",")]
    [InlineData("0x1G")]
    [InlineData("0x123456789")]
    public async Task Unpack_BadType_IsAUsageError_AndKeepsAPreviousUnpack(string value)
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"));
        int files = FileNames(dir).Length;

        var run = await CliRunner.RunAsync("unpack", original, dir, "--force", "--type", value);
        run.ExitCode.Should().Be(2, run.Err);
        FileNames(dir).Should().HaveCount(files);
        File.Exists(Path.Combine(dir, "manifest.json")).Should().BeTrue();
    }

    [Fact]
    public async Task Unpack_TypeWithNoResource_GivesANote_AndPacksBackIdentical()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = scratch.PathOf("work");
        var run = await CliRunner.RunAsync("unpack", original, dir, "--type", "0x0000BEEF,0x03B33DDF");
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("note: the package holds no resource of type 0x0000BEEF");
        run.Err.Should().NotContain("0x03B33DDF");
        FileNames(dir).Should().HaveCount(1);

        string empty = scratch.PathOf("none");
        run = await CliRunner.RunAsync("unpack", original, empty, "--type", "0x0000BEEF");
        run.ExitCode.Should().Be(0, run.Err);
        FileNames(empty).Should().BeEmpty();

        string rebuilt = scratch.PathOf("rebuilt.package");
        run = await CliRunner.RunAsync("pack", empty, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("7 copied from the source package");
        (await CompareAsync(original, rebuilt)).ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task Unpack_TypeWithS4sNamesAndParallel_RoundTrips()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF,0x12345678",
            "--use-s4s-filenames", "--parallel", "1");
        FileNames(dir).Should().Contain("03B33DDF!00000000!0000000000002027.my_buff.Tuning.xml");
        FileNames(dir).Should().HaveCount(4);
        File.Exists(Path.Combine(dir, "binary-simdata.txt")).Should().BeFalse();
        File.Exists(Path.Combine(dir, "repaired-reads.txt")).Should().BeFalse();

        string rebuilt = scratch.PathOf("rebuilt.package");
        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        (await CompareAsync(original, rebuilt)).ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task UnpackHelp_AndPackHelp_DescribeTheOptions()
    {
        var unpack = await CliRunner.RunAsync("unpack", "--help");
        unpack.Out.Should().Contain("--type 0xT").And.Contain("\"unpacked\": false").And.Contain("pack --source");
        var pack = await CliRunner.RunAsync("pack", "--help");
        pack.Out.Should().Contain("--source <package>").And.Contain("unpack its type too").And.Contain("place of the copy");
        unpack.Out.Should().Contain("absolute path");
    }

    // ---- Review round 1 ----

    [Fact]
    public async Task Pack_ChunkBeyondTheEndOfTheSource_NamesTheSource_AndWritesNothing()
    {
        // The index of the source points past the end of the file for the resource that is copied.
        using var scratch = new Scratch();
        string original = scratch.PathOf("cut.package");
        await File.WriteAllBytesAsync(original, RawPackage(
        [
            (StblKey, TestPackages.ValidStbl(), (uint)TestPackages.ValidStbl().Length, 0x0000),
            (PlainKey, [1, 2, 3, 4], 4, 0x0000),
        ], (i, offset) => i == 1 ? 0x7FFF0000u : offset));
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("cannot copy resource " + KeyFormat.Compact(PlainKey)).And.Contain(Path.GetFullPath(original))
            .And.Contain("Nothing was written");
        File.Exists(rebuilt).Should().BeFalse();
        Directory.GetFiles(scratch.Root).Should().NotContain(f => f.Contains("rebuilt", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pack_ErrorOfTheOutput_IsNotBlamedOnTheSource()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("read-only modes are those of Unix");
            return;
        }
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string outDir = scratch.PathOf("locked");
        Directory.CreateDirectory(outDir);
        File.SetUnixFileMode(outDir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var run = await CliRunner.RunAsync("pack", dir, Path.Combine(outDir, "out.package"));
            if (Environment.UserName == "root") return; // root writes anyway
            run.ExitCode.Should().Be(1);
            run.Err.Should().NotContain("source package").And.Contain("does not allow new files");
        }
        finally
        {
            File.SetUnixFileMode(outDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task UnpackTypeThenPack_EntryWithNoChunkOffset_GivesTheResultOfAFullRoundTrip()
    {
        using var scratch = new Scratch();
        string original = scratch.PathOf("nooffset.package");
        await File.WriteAllBytesAsync(original, RawPackage(
        [
            (PlainKey, [1, 2, 3, 4], 4, 0x5A42),
            (StblKey, TestPackages.ValidStbl(), (uint)TestPackages.ValidStbl().Length, 0x0000),
        ], (i, offset) => i == 0 ? 0xFFFFFFFFu : offset));

        string full = await UnpackAsync(original, scratch.PathOf("full"));
        var run = await CliRunner.RunAsync("pack", full, scratch.PathOf("full.package"));
        run.ExitCode.Should().Be(0, run.Err);

        string filtered = await UnpackAsync(original, scratch.PathOf("filtered"), "--type", "0x220557DA");
        run = await CliRunner.RunAsync("pack", filtered, scratch.PathOf("filtered.package"));
        run.ExitCode.Should().Be(0, run.Err);

        var compare = await CompareAsync(scratch.PathOf("full.package"), scratch.PathOf("filtered.package"));
        compare.ExitCode.Should().Be(0, compare.Out);
        await using var b = await DbpfPackage.OpenAsync(scratch.PathOf("filtered.package"));
        (await b.GetResourceDataAsync(b.Resources[0])).Length.Should().Be(0);
    }

    [Theory]
    [InlineData(@"\\server\share\in.package")]
    [InlineData("//server/share/in.package")]
    [InlineData(@"\\?\C:\in.package")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"/\server\in.package")]
    [InlineData(@"\??\UNC\server\share\in.package")]
    [InlineData(@"\??\C:\in.package")]
    [InlineData("/??/x")]
    public async Task Pack_ManifestWithANetworkOrDevicePath_IsRefused_AndSourceWorks(string sourcePath)
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        await EditManifestAsync(dir, m => m["filter"]!["sourceFullPath"] = sourcePath);

        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("a network or device path").And.Contain("--source");

        run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt.package"), "--source", original);
        run.ExitCode.Should().Be(0, run.Err);
    }

    [Fact]
    public async Task Pack_ManifestWithARelativeSourcePath_IsRefused()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        await EditManifestAsync(dir, m => m["filter"]!["sourceFullPath"] = "original.package");

        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("not an absolute path on this system").And.Contain("--source");
    }

    public static TheoryData<string, string> InvalidManifests() => new()
    {
        // An entry that was not unpacked (index 0, the string table is the only type that was unpacked: index 0 is not).
        { "file-on-not-unpacked", "must not have \"file\", \"form\" or \"sha256\"" },
        { "sha256-on-not-unpacked", "must not have \"file\", \"form\" or \"sha256\"" },
        { "form-on-not-unpacked", "must not have \"file\", \"form\" or \"sha256\"" },
        { "sourceIndex-on-unpacked", "only a resource with \"unpacked\": false has one" },
        { "same-sourceIndex", "which another resource has too" },
        { "no-file-v3", "was unpacked, but it has no \"file\"" },
        { "no-sourceIndex", "has no valid \"sourceIndex\"" },
        { "negative-sourceIndex", "has no valid \"sourceIndex\"" },
        { "sourceIndex-other-key", "there" },
        { "sourceIndex-beyond", "has 7 resource(s)" },
        { "negative-size", "filter.sourceSize must not be negative" },
        { "bad-sha", "filter.sourceSha256 must be 64 hex digits" },
        { "empty-path", "filter.sourceFullPath must not be empty" },
        { "no-filter", "has no \"filter\"" },
        // The fields of 'unpack --type' under an older version number: 0.6.2 would read such a manifest and drop
        // each resource that was not unpacked.
        { "version-1", "has a \"filter\", which needs formatVersion 3, but its formatVersion is 1" },
        { "version-2-no-filter", "has \"unpacked\" or \"sourceIndex\", which need formatVersion 3" },
        { "version-1-sourceIndex-only", "has \"unpacked\" or \"sourceIndex\", which need formatVersion 3" },
        { "version-1-unpacked-true", "has \"unpacked\" or \"sourceIndex\", which need formatVersion 3" },
    };

    [Theory]
    [MemberData(nameof(InvalidManifests))]
    public async Task Pack_InvalidManifestState_IsRefused(string change, string message)
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        // The tuning (index 5) is unpacked; the others are not.
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x03B33DDF");
        await EditManifestAsync(dir, m =>
        {
            var r = m["resources"]!.AsArray();
            var filter = m["filter"]!;
            switch (change)
            {
                case "file-on-not-unpacked": r[0]!["file"] = "resources/x.bnry"; break;
                case "sha256-on-not-unpacked": r[0]!["sha256"] = new string('0', 64); break;
                case "form-on-not-unpacked": r[0]!["form"] = "simdata-xml"; break;
                case "sourceIndex-on-unpacked": r[5]!["sourceIndex"] = 5; break;
                case "same-sourceIndex": r[1]!["sourceIndex"] = 0; break;
                case "no-file-v3": r[5]!.AsObject().Remove("file"); break;
                case "no-sourceIndex": r[0]!.AsObject().Remove("sourceIndex"); break;
                case "negative-sourceIndex": r[0]!["sourceIndex"] = -1; break;
                case "sourceIndex-other-key": r[0]!["sourceIndex"] = 1; r[1]!["sourceIndex"] = 0; break;
                case "sourceIndex-beyond": r[0]!["sourceIndex"] = 999; break;
                case "negative-size": filter["sourceSize"] = -1; break;
                case "bad-sha": filter["sourceSha256"] = "xyz"; break;
                case "empty-path": filter["sourceFullPath"] = ""; break;
                case "no-filter": m.Remove("filter"); break;
                case "version-1": m["formatVersion"] = 1; break;
                case "version-2-no-filter": m["formatVersion"] = 2; m.Remove("filter"); break;
                case "version-1-sourceIndex-only":
                    m["formatVersion"] = 1;
                    m.Remove("filter");
                    foreach (var entry in r) entry!.AsObject().Remove("unpacked");
                    break;
                case "version-1-unpacked-true":
                    m["formatVersion"] = 1;
                    m.Remove("filter");
                    foreach (var entry in r)
                    {
                        entry!.AsObject().Remove("unpacked");
                        entry.AsObject().Remove("sourceIndex");
                    }
                    r[5]!["unpacked"] = true;
                    break;
            }
        });

        string rebuilt = scratch.PathOf("rebuilt.package");
        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(1, run.Out);
        run.Err.Should().Contain(message);
        // The message names the entry.
        if (change is "sourceIndex-other-key" or "sourceIndex-beyond" or "no-sourceIndex" or "file-on-not-unpacked")
            run.Err.Should().Contain("0123456789ABCDEF");
        File.Exists(rebuilt).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_OldManifestEntryWithAnEmptyFile_NamesTheEntry()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"));
        await EditManifestAsync(dir, m => m["resources"]![0]!["file"] = "");

        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("rebuilt.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("manifest resource 0x220557DA/0x80000000/0x0123456789ABCDEF has no file");
    }

    [Fact]
    public async Task SourcePackage_ChangedSinceOpen_SeesAWriteOfAnotherProgram()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        await using var source = await SourcePackage.OpenAsync(original, checkSize: null, PathRedactor.None, CancellationToken.None);
        source.Sha256.Should().Be(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(original))));
        source.Size.Should().Be(new FileInfo(original).Length);
        source.Package.ResourceCount.Should().Be(7);
        source.ChangedSinceOpen().Should().BeFalse();

        if (OperatingSystem.IsWindows())
        {
            // Windows enforces FileShare.Read: no other program can open the file for writing.
            var act = () => File.AppendAllText(original, "x");
            act.Should().Throw<IOException>();
            return;
        }
        // Linux and macOS do not enforce it, so the length and write time must tell.
        await File.AppendAllTextAsync(original, "x");
        source.ChangedSinceOpen().Should().BeTrue();
    }

    [Fact]
    public async Task SourcePackage_StampCannotBeReadAtTheOpen_IsRefused()
    {
        // Two stamps that cannot be read compare as equal, so the check for a change would say "unchanged".
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);

        var act = async () => await SourcePackage.OpenAsync(original, checkSize: null, PathRedactor.None,
            CancellationToken.None, readStamp: _ => null);

        (await act.Should().ThrowAsync<CliException>()).Which.Message.Should()
            .Contain("the length and the write time of the open file cannot be read");
        // The handle is closed: the file can be opened for writing again (Windows refuses that for an open source).
        await File.AppendAllTextAsync(original, "x");
    }

    [Fact]
    public async Task SourcePackage_StampCannotBeReadLater_CountsAsChanged()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        bool fail = false;
        await using var source = await SourcePackage.OpenAsync(original, checkSize: null, PathRedactor.None,
            CancellationToken.None, readStamp: handle => fail ? null : FileStamp.Of(handle));
        source.ChangedSinceOpen().Should().BeFalse();

        fail = true;

        source.ChangedSinceOpen().Should().BeTrue("a file that cannot be watched counts as changed");
    }

    [Fact]
    public async Task SourcePackage_CheckSize_StopsBeforeTheHash()
    {
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        long seen = -1;
        var act = async () => await SourcePackage.OpenAsync(original, size =>
        {
            seen = size;
            throw new CliException("size refused");
        }, PathRedactor.None, CancellationToken.None);
        (await act.Should().ThrowAsync<CliException>()).WithMessage("size refused");
        seen.Should().Be(new FileInfo(original).Length);
        // The handle is closed again: the file can be deleted.
        File.Delete(original);
    }

    [Fact]
    public async Task Pack_SourceChangedDuringTheSave_WritesNothing()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows does not let another program write the open source package");
            return;
        }
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = await UnpackAsync(original, scratch.PathOf("work"), "--type", "0x220557DA");
        string rebuilt = scratch.PathOf("rebuilt.package");
        string? checkedPath = null;

        var run = await CliRunner.RunWithSourceCheckAsync(path =>
        {
            checkedPath = path;
            File.AppendAllText(path, "x");
        }, "pack", dir, rebuilt);
        run.ExitCode.Should().Be(1);
        checkedPath.Should().Be(Path.GetFullPath(original));
        run.Err.Should().Contain("changed while 'pack' read it. Nothing was written.")
            .And.Contain("If the package did not change, run 'pack' again. If it was edited, run 'unpack' again.");
        File.Exists(rebuilt).Should().BeFalse();
        Directory.GetFiles(scratch.Root).Should().NotContain(f => f.Contains(".tmp-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnpackType_SourceChangedDuringTheUnpack_WritesNoManifest()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows does not let another program write the open source package");
            return;
        }
        using var scratch = new Scratch();
        string original = await CreateSampleAsync(scratch);
        string dir = scratch.PathOf("work");

        var run = await CliRunner.RunWithSourceCheckAsync(path => File.AppendAllText(path, "x"),
            "unpack", original, dir, "--type", "0x220557DA");
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("changed during the unpack")
            .And.Contain("holds files of this run and no manifest.json. Run 'unpack' again with --force.");
        File.Exists(Path.Combine(dir, "manifest.json")).Should().BeFalse();

        // The advice works: with --force, a second unpack (of the changed file) succeeds.
        run = await CliRunner.RunAsync("unpack", original, dir, "--type", "0x220557DA", "--force");
        run.ExitCode.Should().Be(0, run.Err);
    }

    private static async Task EditManifestAsync(string dir, Action<System.Text.Json.Nodes.JsonObject> edit)
    {
        string path = Path.Combine(dir, "manifest.json");
        var node = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path))!.AsObject();
        edit(node);
        await File.WriteAllTextAsync(path, node.ToJsonString());
    }

    /// <summary>A DBPF 2.1 package with full index entries and the stored chunks as given.</summary>
    private static byte[] RawPackage(IReadOnlyList<(ResourceKey Key, byte[] Stored, uint MemSize, ushort Compression)> entries,
        Func<int, uint, uint>? offsetOf = null)
    {
        using var ms = new MemoryStream();
        ms.Write(new byte[PackageLimits.HeaderSize]);
        var offsets = new List<uint>();
        foreach (var e in entries)
        {
            offsets.Add((uint)ms.Position);
            ms.Write(e.Stored);
        }
        long indexPos = ms.Position;
        var buf = new byte[4];
        void W32(uint v) { BinaryPrimitives.WriteUInt32LittleEndian(buf, v); ms.Write(buf); }
        W32(0);
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            W32(e.Key.ResourceType);
            W32(e.Key.ResourceGroup);
            W32((uint)(e.Key.Instance >> 32));
            W32((uint)e.Key.Instance);
            W32(offsetOf?.Invoke(i, offsets[i]) ?? offsets[i]);
            W32((uint)e.Stored.Length | 0x80000000);
            W32(e.MemSize);
            BinaryPrimitives.WriteUInt16LittleEndian(buf, e.Compression);
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(2), 1);
            ms.Write(buf);
        }
        int indexSize = (int)(ms.Position - indexPos);
        var bytes = ms.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, PackageLimits.Magic);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(36), entries.Count);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(44), indexSize);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(60), 3);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(64), (int)indexPos);
        return bytes;
    }
}
