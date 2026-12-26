using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// unpack -> pack round trips on synthetic packages.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 96-147 (SaveAs: header written verbatim, index
///   rebuilt; dirty resources compressed only when Compressed != 0 and labelled 0x5A42 only if smaller)
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 649-673 (GetResource: decompressed bytes exported)
/// - Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1866-1880 (ExportFile writes the decompressed stream)
/// </summary>
public class UnpackPackTests
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0x80000000, 0x0123456789ABCDEF);
    private static readonly ResourceKey DupKey = new(0x12345678, 0, 0xAA);
    private static readonly ResourceKey PlainKey = new(0x0333406C, 0x00000001, 0xFEDCBA9876543210);
    private static readonly ResourceKey DeletedKey = new(0x81CA1A10, 0, 0x99);

    private static List<TestResource> SampleResources() =>
    [
        new(StblKey, TestPackages.Compressible(4000)),                                // compressed (0x5A42)
        new(DupKey, TestPackages.Compressible(3000, 5)),                              // duplicate #1
        new(PlainKey, TestPackages.Random(500, 1), Compression: 0x0000),              // stored
        new(DupKey, TestPackages.Random(200, 2), Compression: 0x0000, Unknown2: 3),   // duplicate #2
        new(DeletedKey, [], Compression: 0xFFE0),                                     // deletion record
        new(DupKey, TestPackages.Compressible(100, 3)),                               // duplicate #3
    ];

    private static void SampleHeader(DbpfPackage p)
    {
        p.UserVersionMinor = 12000;
        p.CreationTime = 42;
        p.UpdatedTime = 43;
        var unused5 = new byte[DbpfPackage.Unused5Length];
        unused5[12] = 0xFF;
        unused5[13] = 0xFF;
        p.Unused5 = unused5;
    }

    private static async Task<(string Original, string Dir)> UnpackSampleAsync(Scratch scratch)
    {
        string original = await TestPackages.CreateAsync(scratch.PathOf("original.package"), SampleResources(), SampleHeader);
        string dir = scratch.PathOf("unpacked");
        var run = await CliRunner.RunAsync("unpack", original, dir);
        run.ExitCode.Should().Be(0, run.Err);
        return (original, dir);
    }

    [Fact]
    public async Task Unpack_WritesManifestAndFileNames()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackSampleAsync(scratch);

        var files = Directory.GetFiles(Path.Combine(dir, "resources")).Select(Path.GetFileName).Order(StringComparer.Ordinal);
        files.Should().Equal(
            "0333406C_00000001_FEDCBA9876543210.bnry".Replace(".bnry", Extensions.ExtList.GetExtension(0x0333406C), StringComparison.Ordinal),
            "12345678_00000000_00000000000000AA.1.bnry",
            "12345678_00000000_00000000000000AA.2.bnry",
            "12345678_00000000_00000000000000AA.bnry",
            "220557DA_80000000_0123456789ABCDEF.stbl",
            "81CA1A10_00000000_0000000000000099.mtbl");

        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir, "manifest.json")));
        var root = doc.RootElement;
        root.GetProperty("formatVersion").GetInt32().Should().Be(1);
        root.GetProperty("source").GetString().Should().Be("original.package");
        var header = root.GetProperty("header");
        header.GetProperty("major").GetInt32().Should().Be(2);
        header.GetProperty("minor").GetInt32().Should().Be(1);
        header.GetProperty("userVersionMinor").GetInt32().Should().Be(12000);
        header.GetProperty("creationTime").GetInt32().Should().Be(42);
        header.GetProperty("unused5").GetString().Should().Be("000000000000000000000000FFFF0000000000000000000000000000");

        var resources = root.GetProperty("resources").EnumerateArray().ToList();
        resources.Should().HaveCount(6);
        resources[0].GetProperty("type").GetString().Should().Be("0x220557DA");
        resources[0].GetProperty("group").GetString().Should().Be("0x80000000");
        resources[0].GetProperty("instance").GetString().Should().Be("0x0123456789ABCDEF");
        resources[0].GetProperty("file").GetString().Should().Be("resources/220557DA_80000000_0123456789ABCDEF.stbl");
        resources[0].GetProperty("compressionType").GetString().Should().Be("0x5A42");
        resources[0].GetProperty("sha256").GetString().Should()
            .Be(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(TestPackages.Compressible(4000))));
        resources[2].GetProperty("compressionType").GetString().Should().Be("0x0000");
        resources[3].GetProperty("unknown2").GetInt32().Should().Be(3);
        resources[3].GetProperty("file").GetString().Should().Be("resources/12345678_00000000_00000000000000AA.1.bnry");
        resources[4].GetProperty("compressionType").GetString().Should().Be("0xFFE0");

        // The written file holds the decompressed bytes.
        (await File.ReadAllBytesAsync(Path.Combine(dir, "resources", "220557DA_80000000_0123456789ABCDEF.stbl")))
            .Should().Equal(TestPackages.Compressible(4000));
    }

    [Fact]
    public async Task UnpackThenPack_Unedited_IsResourceForResourceIdentical()
    {
        using var scratch = new Scratch();
        var (original, dir) = await UnpackSampleAsync(scratch);
        string rebuilt = scratch.PathOf("rebuilt.package");

        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("0 edited, 0 added, 0 dropped");

        await using var a = await DbpfPackage.OpenAsync(original);
        await using var b = await DbpfPackage.OpenAsync(rebuilt);
        TestPackages.HeaderFields(b).Should().Be(TestPackages.HeaderFields(a));
        b.ResourceCount.Should().Be(a.ResourceCount);
        for (int i = 0; i < a.ResourceCount; i++)
        {
            var x = a.Resources[i];
            var y = b.Resources[i];
            y.Key.Should().Be(x.Key);
            y.CompressionType.Should().Be(x.CompressionType);
            DbpfPackage.GetUnknown2(y).Should().Be(DbpfPackage.GetUnknown2(x));
            (await b.GetResourceDataAsync(y)).ToArray().Should().Equal((await a.GetResourceDataAsync(x)).ToArray());
        }

        var compare = await CliRunner.RunAsync("compare", original, rebuilt);
        compare.ExitCode.Should().Be(0, compare.Out);
        compare.Out.Should().Contain("IDENTICAL");
    }

    [Fact]
    public async Task Pack_PicksUpEditedAddedAndDeletedFiles()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackSampleAsync(scratch);
        string res = Path.Combine(dir, "resources");

        byte[] edited = Encoding.UTF8.GetBytes("edited content, edited content, edited content");
        await File.WriteAllBytesAsync(Path.Combine(res, "0333406C_00000001_FEDCBA9876543210" + Extensions.ExtList.GetExtension(0x0333406C)), edited);
        File.Delete(Path.Combine(res, "12345678_00000000_00000000000000AA.1.bnry"));
        var addedKey = new ResourceKey(0x545AC67A, 0x00ABCDEF, 0x1122334455667788);
        byte[] added = TestPackages.Compressible(2048);
        await File.WriteAllBytesAsync(Path.Combine(res, "545AC67A_00ABCDEF_1122334455667788.data"), added);
        await File.WriteAllTextAsync(Path.Combine(res, "notes.txt"), "not a resource");

        string rebuilt = scratch.PathOf("rebuilt.package");
        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("1 edited, 1 added, 1 dropped");
        run.Err.Should().Contain("dropped").And.Contain("notes.txt");

        await using var p = await DbpfPackage.OpenAsync(rebuilt);
        p.Resources.Select(e => e.Key).Should().Equal(StblKey, DupKey, PlainKey, DeletedKey, DupKey, addedKey);
        (await p.GetResourceDataAsync(p.Resources[2])).ToArray().Should().Equal(edited);
        p.Resources[2].CompressionType.Should().Be(0x0000, "the manifest label is kept for edited files");
        (await p.GetResourceDataAsync(p.Resources[4])).ToArray().Should().Equal(TestPackages.Compressible(100, 3));
        (await p.GetResourceDataAsync(p.Resources[5])).ToArray().Should().Equal(added);
        p.Resources[5].CompressionType.Should().Be(0x5A42, "new files are compressed by default");
    }

    [Theory]
    // LRLE (0x2BC04EDF) used to fall back to ".bnry" and is now ".lrle" (TS4Tools additions to the legacy ExtList).
    [InlineData(0x2BC04EDFu, ".bnry", ".lrle")]
    // Issue #327: a thumbnail type with no legacy entry used to fall back to ".bnry" and now has the ".png" of the
    // legacy THUM types (TS4ToolsExtensions.txt).
    [InlineData(0x8E71065Du, ".bnry", ".png")]
    // Issue #327: the legacy ".xml" of 0x6DFF1A66 is now ".bnry", because the data is never XML
    // (TS4ToolsExtensionCorrections.txt).
    [InlineData(0x6DFF1A66u, ".xml", ".bnry")]
    public async Task Pack_UnpackFromBeforeAnExtensionChange_StillPacks(uint type, string oldExtension, string newExtension)
    {
        // A directory unpacked before the change names the file with the old extension in its manifest; pack follows
        // the manifest.
        using var scratch = new Scratch();
        var changedKey = new ResourceKey(type, 0, 0xCC4F406CB33CB2C9);
        string original = await TestPackages.CreateAsync(scratch.PathOf("original.package"),
            [new(changedKey, TestPackages.Compressible(1000)), new(StblKey, TestPackages.Compressible(500))]);
        string dir = scratch.PathOf("unpacked");
        (await CliRunner.RunAsync("unpack", original, dir)).ExitCode.Should().Be(0);
        string res = Path.Combine(dir, "resources");
        string current = $"{type:X8}_00000000_CC4F406CB33CB2C9{newExtension}";
        string old = $"{type:X8}_00000000_CC4F406CB33CB2C9{oldExtension}";
        File.Exists(Path.Combine(res, current)).Should().BeTrue();

        File.Move(Path.Combine(res, current), Path.Combine(res, old));
        string manifestPath = Path.Combine(dir, "manifest.json");
        string manifest = await File.ReadAllTextAsync(manifestPath);
        manifest.Should().Contain("resources/" + current);
        await File.WriteAllTextAsync(manifestPath, manifest.Replace("resources/" + current, "resources/" + old, StringComparison.Ordinal));

        string rebuilt = scratch.PathOf("rebuilt.package");
        var run = await CliRunner.RunAsync("pack", dir, rebuilt);
        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("0 edited, 0 added, 0 dropped");
        var compare = await CliRunner.RunAsync("compare", original, rebuilt);
        compare.ExitCode.Should().Be(0, compare.Out);
        compare.Out.Should().Contain("IDENTICAL");
    }

    [Fact]
    public async Task Unpack_And_List_XmlRootType_UseXmlTagAndExtension()
    {
        // 0x053A3E7B (LocomotionBuilder XML) is wrapped by TextResource, but legacy names no tag for it. The TS4Tools
        // additions give it _XML and .xml, so unpack writes a .xml file and list shows _XML.
        using var scratch = new Scratch();
        var key = new ResourceKey(0x053A3E7B, 0, 0x1234);
        string package = await TestPackages.CreateAsync(scratch.PathOf("xml.package"),
            [new(key, Encoding.UTF8.GetBytes("<LocomotionBuilder />"))]);
        string dir = scratch.PathOf("unpacked");

        var unpack = await CliRunner.RunAsync("unpack", package, dir);
        unpack.ExitCode.Should().Be(0, unpack.Err);
        File.Exists(Path.Combine(dir, "resources", "053A3E7B_00000000_0000000000001234.xml")).Should().BeTrue();

        var list = await CliRunner.RunAsync("list", package);
        list.ExitCode.Should().Be(0, list.Err);
        list.Out.Should().Contain("053A3E7B 00000000 0000000000001234 _XML");
    }

    [Fact]
    public async Task UnpackListPackScan_JsonType_UseJsonTagAndExtension_AndKeepTheBytes()
    {
        // 0x6BF15BBE holds JSON text in mods (GitHub issue 185). TextResource wraps it, and the TS4Tools additions
        // give it JSON and .json: unpack writes a .json file, list shows JSON, pack gives the same package back,
        // and scan counts the resource as ok (exit 0), not as unwrapped.
        using var scratch = new Scratch();
        var key = new ResourceKey(0x6BF15BBE, 0, 0x1234);
        string package = await TestPackages.CreateAsync(scratch.PathOf("json.package"),
            [new(key, Encoding.UTF8.GetBytes("{\r\n  \"Records\": [],\r\n  \"Version\": 2\r\n}"))]);
        string dir = scratch.PathOf("unpacked");

        var unpack = await CliRunner.RunAsync("unpack", package, dir);
        unpack.ExitCode.Should().Be(0, unpack.Err);
        File.Exists(Path.Combine(dir, "resources", "6BF15BBE_00000000_0000000000001234.json")).Should().BeTrue();

        var list = await CliRunner.RunAsync("list", package);
        list.ExitCode.Should().Be(0, list.Err);
        list.Out.Should().Contain("6BF15BBE 00000000 0000000000001234 JSON");

        string rebuilt = scratch.PathOf("rebuilt.package");
        var pack = await CliRunner.RunAsync("pack", dir, rebuilt);
        pack.ExitCode.Should().Be(0, pack.Err);
        var compare = await CliRunner.RunAsync("compare", package, rebuilt);
        compare.ExitCode.Should().Be(0, compare.Out + compare.Err);

        var scan = await CliRunner.RunAsync("scan", package, "--roundtrip", "--quiet");
        scan.ExitCode.Should().Be(0, scan.Out + scan.Err);
    }

    [Fact]
    public async Task Pack_NoCompressNew_StoresAddedFilesUncompressed()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackSampleAsync(scratch);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", "545AC67A_00000000_0000000000000001.data"), TestPackages.Compressible(2048));

        string rebuilt = scratch.PathOf("rebuilt.package");
        (await CliRunner.RunAsync("pack", dir, rebuilt, "--no-compress-new")).ExitCode.Should().Be(0);

        await using var p = await DbpfPackage.OpenAsync(rebuilt);
        p.Resources[^1].CompressionType.Should().Be(0x0000);
        p.Resources[^1].FileSize.Should().Be(2048);
    }

    [Fact]
    public async Task Pack_WithoutManifest_PacksFilesByName()
    {
        using var scratch = new Scratch();
        string dir = scratch.PathOf("loose");
        Directory.CreateDirectory(Path.Combine(dir, "resources"));
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", "220557DA_00000000_0000000000000002.stbl"), [1, 2, 3]);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", "220557DA_00000000_0000000000000001.stbl"), [4, 5, 6]);
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", "220557DA_00000000_0000000000000001.1.stbl"), [7]);

        string output = scratch.PathOf("out.package");
        var run = await CliRunner.RunAsync("pack", dir, output);
        run.ExitCode.Should().Be(0, run.Err);

        await using var p = await DbpfPackage.OpenAsync(output);
        p.Resources.Select(e => e.Key.Instance).Should().Equal(1UL, 1UL, 2UL);
        (await p.GetResourceDataAsync(p.Resources[1])).ToArray().Should().Equal(7);
        p.UserVersionMinor.Should().Be(0);
    }

    [Fact]
    public async Task Unpack_ForceWithInvalidPackage_KeepsPreviousUnpack()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackSampleAsync(scratch);
        string bad = scratch.PathOf("bad.package");
        await File.WriteAllTextAsync(bad, "not a package");

        var run = await CliRunner.RunAsync("unpack", bad, dir, "--force");

        run.ExitCode.Should().Be(1);
        File.Exists(Path.Combine(dir, "manifest.json")).Should().BeTrue("a bad input must not delete the previous unpack");
        Directory.EnumerateFiles(Path.Combine(dir, "resources")).Should().NotBeEmpty();
    }

    [Fact]
    public async Task Unpack_NonEmptyOutDir_RefusedUnlessForce()
    {
        using var scratch = new Scratch();
        var (original, dir) = await UnpackSampleAsync(scratch);
        string keep = Path.Combine(dir, "keep.txt");
        await File.WriteAllTextAsync(keep, "user file");
        await File.WriteAllTextAsync(Path.Combine(dir, "resources", "stale.bnry"), "stale");

        var refused = await CliRunner.RunAsync("unpack", original, dir);
        refused.ExitCode.Should().Be(1);
        refused.Err.Should().Contain("--force");

        var forced = await CliRunner.RunAsync("unpack", original, dir, "--force");
        forced.ExitCode.Should().Be(0, forced.Err);
        File.Exists(keep).Should().BeTrue("only manifest.json and resources/ are replaced");
        File.Exists(Path.Combine(dir, "resources", "stale.bnry")).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_ExistingOutput_RefusedUnlessForce()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackSampleAsync(scratch);
        string output = scratch.PathOf("out.package");
        await File.WriteAllTextAsync(output, "existing");

        (await CliRunner.RunAsync("pack", dir, output)).ExitCode.Should().Be(1);
        (await File.ReadAllTextAsync(output)).Should().Be("existing");
        (await CliRunner.RunAsync("pack", dir, output, "--force")).ExitCode.Should().Be(0);
        await using var p = await DbpfPackage.OpenAsync(output);
        p.ResourceCount.Should().Be(6);
    }

    [Fact]
    public async Task Pack_ManifestPathOutsideDirectory_Fails()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackSampleAsync(scratch);
        string manifestPath = Path.Combine(dir, "manifest.json");
        string json = await File.ReadAllTextAsync(manifestPath);
        await File.WriteAllTextAsync(manifestPath,
            json.Replace("resources/220557DA_80000000_0123456789ABCDEF.stbl", "../original.package", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("out.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("outside");
    }

    [Fact]
    public async Task Pack_UnsupportedManifestVersion_Fails()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackSampleAsync(scratch);
        string manifestPath = Path.Combine(dir, "manifest.json");
        string json = await File.ReadAllTextAsync(manifestPath);
        await File.WriteAllTextAsync(manifestPath, json.Replace("\"formatVersion\": 1", "\"formatVersion\": 9", StringComparison.Ordinal));

        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("out.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("formatVersion");
    }

    [Fact]
    public async Task ExtractAndReplace_RoundTrip()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources(), SampleHeader);
        string extracted = scratch.PathOf("stbl.bin");

        var ex = await CliRunner.RunAsync("extract", original, "220557DA:80000000:0123456789ABCDEF", extracted);
        ex.ExitCode.Should().Be(0, ex.Err);
        (await File.ReadAllBytesAsync(extracted)).Should().Equal(TestPackages.Compressible(4000));

        byte[] replacement = TestPackages.Compressible(999, 11);
        await File.WriteAllBytesAsync(extracted, replacement);
        string copy = scratch.PathOf("copy.package");
        var rep = await CliRunner.RunAsync("replace", original, "0x220557DA-0x80000000-0x0123456789ABCDEF", extracted, "--output", copy);
        rep.ExitCode.Should().Be(0, rep.Err);

        await using (var p = await DbpfPackage.OpenAsync(copy))
        {
            (await p.GetResourceDataAsync(p.Find(StblKey)!)).ToArray().Should().Equal(replacement);
            p.Find(StblKey)!.CompressionType.Should().Be(0x5A42);
            p.UserVersionMinor.Should().Be(12000);
        }
        await using (var untouched = await DbpfPackage.OpenAsync(original))
            (await untouched.GetResourceDataAsync(untouched.Find(StblKey)!)).ToArray().Should().Equal(TestPackages.Compressible(4000));

        // In place.
        var inPlace = await CliRunner.RunAsync("replace", original, "T:0x220557DA G:0x80000000 I:0x0123456789ABCDEF", extracted);
        inPlace.ExitCode.Should().Be(0, inPlace.Err);
        await using (var p = await DbpfPackage.OpenAsync(original))
            (await p.GetResourceDataAsync(p.Find(StblKey)!)).ToArray().Should().Equal(replacement);
    }

    [Fact]
    public async Task Extract_MissingKey_Fails()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        var run = await CliRunner.RunAsync("extract", original, "00000001:00000002:0000000000000003", scratch.PathOf("x"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("not found");
    }

    [Fact]
    public async Task InfoAndList_Json()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources(), SampleHeader);

        var info = await CliRunner.RunAsync("info", original, "--json");
        info.ExitCode.Should().Be(0);
        using (var doc = JsonDocument.Parse(info.Out))
        {
            doc.RootElement.GetProperty("resourceCount").GetInt32().Should().Be(6);
            doc.RootElement.GetProperty("userVersionMinor").GetInt32().Should().Be(12000);
        }

        var list = await CliRunner.RunAsync("list", original, "--type", "0x12345678", "--json");
        list.ExitCode.Should().Be(0);
        using (var doc = JsonDocument.Parse(list.Out))
        {
            var items = doc.RootElement.EnumerateArray().ToList();
            items.Should().HaveCount(3);
            items[0].GetProperty("instance").GetString().Should().Be("0x00000000000000AA");
            items[0].GetProperty("memSize").GetInt64().Should().Be(3000);
            items[0].GetProperty("compressionType").GetString().Should().Be("0x5A42");
            items[0].GetProperty("tag").GetString().Should().NotBeNullOrEmpty();
            items[0].TryGetProperty("fileSize", out _).Should().BeTrue();
            items[0].TryGetProperty("group", out _).Should().BeTrue();
        }

        var text = await CliRunner.RunAsync("list", original);
        var lines = text.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Should().HaveCount(6);
        lines[0].Should().StartWith("220557DA 80000000 0123456789ABCDEF STBL 4000 0x5A42");
    }

    private static string[] TempFilesIn(string dir) => Directory.GetFiles(dir, "*.tmp-*");

    [Fact]
    public async Task Replace_Output_Force_OverwritesExistingOutput_AndLeavesNoTempFile()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        string output = scratch.PathOf("out.package");
        await File.WriteAllBytesAsync(output, [1, 2, 3]);
        byte[] replacement = TestPackages.Compressible(777, 13);
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, replacement);

        var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", file,
            "--output", output, "--force");

        run.ExitCode.Should().Be(0, run.Err);
        await using (var p = await DbpfPackage.OpenAsync(output))
            (await p.GetResourceDataAsync(p.Find(StblKey)!)).ToArray().Should().Equal(replacement);
        TempFilesIn(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task Replace_Output_MissingKey_LeavesExistingOutputUnchanged()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        string output = scratch.PathOf("out.package");
        await File.WriteAllBytesAsync(output, [1, 2, 3]);
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, [9]);

        var run = await CliRunner.RunAsync("replace", original, "00000001:00000002:0000000000000003", file,
            "--output", output, "--force");

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("not found");
        (await File.ReadAllBytesAsync(output)).Should().Equal(1, 2, 3);
        TempFilesIn(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task Replace_Output_FailureMovingIntoPlace_LeavesTargetAndNoTempFile()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        // A directory where the output file should go: the edited copy cannot be moved over it.
        string output = scratch.PathOf("out.package");
        Directory.CreateDirectory(output);
        string marker = Path.Combine(output, "keep.txt");
        await File.WriteAllTextAsync(marker, "keep");
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, [9]);

        var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", file,
            "--output", output, "--force");

        run.ExitCode.Should().NotBe(0);
        Directory.Exists(output).Should().BeTrue();
        (await File.ReadAllTextAsync(marker)).Should().Be("keep");
        TempFilesIn(scratch.Root).Should().BeEmpty();
    }

    /// <summary>
    /// The edited copy inherits a read-only source's permissions; it must still be writable, or the replace fails
    /// after the output was already overwritten with an unedited copy.
    /// </summary>
    [Fact]
    public async Task Replace_Output_ReadOnlySource_Succeeds()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        string output = scratch.PathOf("out.package");
        await File.WriteAllBytesAsync(output, [1, 2, 3]);
        byte[] replacement = TestPackages.Compressible(555, 17);
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, replacement);
        byte[] sourceBytes = await File.ReadAllBytesAsync(original);
        MakeReadOnly(original);
        try
        {
            var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", file,
                "--output", output, "--force");

            run.ExitCode.Should().Be(0, run.Err);
            await using (var p = await DbpfPackage.OpenAsync(output))
                (await p.GetResourceDataAsync(p.Find(StblKey)!)).ToArray().Should().Equal(replacement);
            (await File.ReadAllBytesAsync(original)).Should().Equal(sourceBytes);
            TempFilesIn(scratch.Root).Should().BeEmpty();
        }
        finally
        {
            MakeWritable(original);
            if (File.Exists(output))
                MakeWritable(output);
        }
    }

    [Fact]
    public async Task Replace_Output_SameFileAsSource_IsRefused()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        byte[] sourceBytes = await File.ReadAllBytesAsync(original);
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, [9]);

        var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", file,
            "--output", original, "--force");

        run.ExitCode.Should().Be(2);
        run.Err.Should().Contain("--output is the same file as <package>; omit --output to replace in place");
        run.Err.Should().NotContain("cannot tell");
        (await File.ReadAllBytesAsync(original)).Should().Equal(sourceBytes);
    }

    [Fact]
    public async Task Replace_Output_SameFileThroughLinkedFolder_IsRefused()
    {
        // GitHub issue 208: a symbolic link in a parent folder reaches the source file.
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        byte[] sourceBytes = await File.ReadAllBytesAsync(original);
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, [9]);
        string linkedFolder = scratch.PathOf("linked");
        FileSystemTestSetups.CreateFolderLinkOrSkip(linkedFolder, scratch.Root);

        var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", file,
            "--output", Path.Combine(linkedFolder, "p.package"), "--force");

        run.ExitCode.Should().Be(2, run.Err);
        run.Err.Should().Contain("--output is the same file as <package>; omit --output to replace in place");
        run.Err.Should().NotContain("cannot tell");
        (await File.ReadAllBytesAsync(original)).Should().Equal(sourceBytes);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Replace_Output_CannotTellIfSameFile_IsRefusedWithItsOwnText()
    {
        // GitHub issue 212: Unknown is not Same, so the text must not claim that the files are the same.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        using var scratch = new Scratch();
        string folder = scratch.PathOf("locked");
        Directory.CreateDirectory(folder);
        string upper = await TestPackages.CreateAsync(Path.Combine(folder, "A.package"), SampleResources());
        string lower = Path.Combine(folder, "a.package");
        await File.WriteAllBytesAsync(lower, [1, 2, 3]);
        byte[] upperBytes = await File.ReadAllBytesAsync(upper);
        Assert.SkipWhen(upperBytes.Length == 3, "temp directory is on a case-insensitive file system");
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, [9]);

        // Search (execute) but no read permission: the folder that decides the two spellings cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            var run = await CliRunner.RunAsync("replace", upper, "220557DA:80000000:0123456789ABCDEF", file,
                "--output", lower, "--force");

            run.ExitCode.Should().Be(2, run.Err);
            run.Err.Should().Contain("cannot tell whether --output is the same file as <package>; choose another output file");
            run.Err.Should().NotContain("omit --output");
            (await File.ReadAllBytesAsync(upper)).Should().Equal(upperBytes);
            (await File.ReadAllBytesAsync(lower)).Should().Equal(1, 2, 3);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // No output or temporary file is written.
        Directory.GetFiles(folder).Should().BeEquivalentTo([upper, lower]);
    }

    [Fact]
    public async Task Replace_Output_PathOverTheLinkLimit_IsRefusedWithItsOwnText()
    {
        // GitHub issue 212: this cause of Unknown does not depend on the operating system, so the branch also runs on
        // Windows and macOS.
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources());
        byte[] sourceBytes = await File.ReadAllBytesAsync(original);
        string file = scratch.PathOf("r.bin");
        await File.WriteAllBytesAsync(file, [9]);
        FileSystemTestSetups.CreateFolderLinkOrSkip(scratch.PathOf("L"), scratch.Root);

        string over = FileSystemTestSetups.PathOverLinkLimit(scratch.Root, "L", "out.package");

        var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", file,
            "--output", over, "--force");

        run.ExitCode.Should().Be(2, run.Err);
        run.Err.Should().Contain("cannot tell whether --output is the same file as <package>; choose another output file");
        run.Err.Should().NotContain("omit --output");
        (await File.ReadAllBytesAsync(original)).Should().Equal(sourceBytes);
        // "L" is a folder link, so it is not in GetFiles.
        Directory.GetFiles(scratch.Root).Should().BeEquivalentTo([original, file]);
        File.Exists(scratch.PathOf("out.package")).Should().BeFalse();
    }

    private static void MakeReadOnly(string path)
    {
        if (OperatingSystem.IsWindows())
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        else
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    private static void MakeWritable(string path)
    {
        if (OperatingSystem.IsWindows())
            File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
        else
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    [Fact]
    public async Task Replace_ToAnOutputNameOf255Bytes_Works()
    {
        // 0.5.0 wrote the copy under "<output>.tmp-xxxxxxxx" and saved it under a second such name, 26 bytes longer,
        // which failed from 230 bytes. The temporary name is now cut to fit.
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources(), SampleHeader);
        string replacement = scratch.PathOf("new.bin");
        await File.WriteAllBytesAsync(replacement, [7, 8, 9], TestContext.Current.CancellationToken);
        string output = FileSystemTestSetups.LongNameOrSkip(scratch.Root, new string('o', 247) + ".package");

        var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", replacement, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        await using (var p = await DbpfPackage.OpenAsync(output, cancellationToken: TestContext.Current.CancellationToken))
            (await p.GetResourceDataAsync(p.Find(StblKey)!, TestContext.Current.CancellationToken)).ToArray().Should().Equal(7, 8, 9);
        TempFilesIn(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task WriteEditedCopy_FailedEdit_LeavesNoTemporaryFileAndNoOutput()
    {
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources(), SampleHeader);
        string output = scratch.PathOf("out.package");

        var write = () => TS4Tools.Cli.Commands.PackageFiles.WriteEditedCopyAsync(original, output,
            (_, _) => throw new IOException("simulated failure"), TestContext.Current.CancellationToken);

        await write.Should().ThrowAsync<IOException>().WithMessage("simulated failure");
        TempFilesIn(scratch.Root).Should().BeEmpty();
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Replace_Output_FromAReadOnlySource_IsWritable()
    {
        // File.Copy gives the copy the mode of the source, and the copy is then made writable: an output of a source
        // of mode 0444 can be written and replaced again.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a Unix mode");
        using var scratch = new Scratch();
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources(), SampleHeader);
        File.SetUnixFileMode(original, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        string replacement = scratch.PathOf("new.bin");
        await File.WriteAllBytesAsync(replacement, [7], TestContext.Current.CancellationToken);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", replacement, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        File.GetUnixFileMode(output).HasFlag(UnixFileMode.UserWrite).Should().BeTrue();
        (await CliRunner.RunAsync("replace", output, "220557DA:80000000:0123456789ABCDEF", replacement)).ExitCode.Should().Be(0);
        TempFilesIn(scratch.Root).Should().BeEmpty();
        File.SetUnixFileMode(original, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Theory]
    [InlineData("o")]
    [InlineData("\u00E9")]
    public async Task Pack_ReplaceInPlace_AndReplaceOutput_WorkWithANameOf255Bytes(string letter)
    {
        // 0.5.0 failed from 243 bytes (pack, a replace in place) and from 230 bytes (replace --output, two temporary
        // names). The temporary name is now cut to fit. 'é' has 2 bytes, so the name has 254 or 255 bytes.
        using var scratch = new Scratch();
        string stem = letter == "o" ? new string('o', 247) : new string('\u00E9', 123) + "x";
        string original = await TestPackages.CreateAsync(scratch.PathOf("p.package"), SampleResources(), SampleHeader);
        string dir = scratch.PathOf("work");
        (await CliRunner.RunAsync("unpack", original, dir)).ExitCode.Should().Be(0);
        string packed = FileSystemTestSetups.LongNameOrSkip(scratch.Root, stem + ".package");
        Encoding.UTF8.GetByteCount(Path.GetFileName(packed)).Should().BeInRange(254, 255);
        string replacement = scratch.PathOf("new.bin");
        await File.WriteAllBytesAsync(replacement, [7, 8], TestContext.Current.CancellationToken);

        var pack = await CliRunner.RunAsync("pack", dir, packed);
        var inPlace = await CliRunner.RunAsync("replace", packed, "220557DA:80000000:0123456789ABCDEF", replacement);
        File.Move(packed, original, overwrite: true);
        var output = await CliRunner.RunAsync("replace", original, "220557DA:80000000:0123456789ABCDEF", replacement, "--output", packed);

        pack.ExitCode.Should().Be(0, pack.Err);
        inPlace.ExitCode.Should().Be(0, inPlace.Err);
        output.ExitCode.Should().Be(0, output.Err);
        await using (var p = await DbpfPackage.OpenAsync(packed, cancellationToken: TestContext.Current.CancellationToken))
            (await p.GetResourceDataAsync(p.Find(StblKey)!, TestContext.Current.CancellationToken)).ToArray().Should().Equal(7, 8);
        TempFilesIn(scratch.Root).Should().BeEmpty();
    }
}
