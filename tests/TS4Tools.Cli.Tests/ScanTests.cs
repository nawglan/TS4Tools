using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Scan classification on synthetic packages.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/WrapperDealer/WrapperDealer.cs lines 53-67 (wrapper by type, default otherwise)
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPartResource.cs lines 134-186 (newest legacy CASP layout is
///   version 37; TS4Tools supports up to 0x34 and refuses newer versions with UnsupportedResourceVersionException)
/// </summary>
public class ScanTests
{
    private const uint CaspType = 0x034AEECB;
    private const uint UnwrappedType = 0x7E57AB1E;

    private static byte[] CaspWithVersion(uint version)
    {
        var data = new byte[64];
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);
        return data;
    }


    private static async Task<string> CorpusAsync(Scratch scratch)
    {
        string dir = scratch.PathOf("corpus", "sub");
        Directory.CreateDirectory(dir);
        await TestPackages.CreateAsync(Path.Combine(dir, "a.package"),
        [
            new(new ResourceKey(UnwrappedType, 0, 1), TestPackages.Compressible(100)),
            new(new ResourceKey(UnwrappedType, 0, 2), TestPackages.Compressible(100)),
            new(new ResourceKey(CaspType, 0, 1), CaspWithVersion(0x36)),
            new(new ResourceKey(CaspType, 0, 2), CaspWithVersion(0x36)),
            new(new ResourceKey(CaspType, 0, 3), CaspWithVersion(0x35)),
            new(new ResourceKey(TestPackages.StblType, 0, 1), TestPackages.ValidStbl()),
            new(new ResourceKey(TestPackages.StblType, 0, 2), Encoding.ASCII.GetBytes("XXXXnot a string table at all")),
            new(new ResourceKey(TestPackages.StblType, 0, 3), [], Compression: 0xFFE0),
        ]);
        await File.WriteAllTextAsync(Path.Combine(dir, "broken.package"), "not a package");
        return scratch.PathOf("corpus");
    }

    [Fact]
    public async Task Scan_ClassifiesEachResource()
    {
        using var scratch = new Scratch();
        string corpus = await CorpusAsync(scratch);

        var report = await ScanEngine.ScanAsync([corpus], new ScanOptions(Roundtrip: true, Parallelism: 2, Types: null),
            ScanEngine.CreateRegistry(), PathRedactor.None, null, null, CancellationToken.None);

        report.PackagesScanned.Should().Be(2);
        report.FailedPackages.Should().ContainSingle().Which.Package.Should().Be("sub/broken.package");

        var unwrapped = report.Types[UnwrappedType];
        unwrapped.Wrapper.Should().Be("(default)");
        unwrapped.Counts[(int)ScanClass.Unwrapped].Should().Be(2);
        unwrapped.Samples[(int)ScanClass.Unwrapped].Select(s => s.Key.Instance).Should().Equal(1UL, 2UL);
        unwrapped.Samples[(int)ScanClass.Unwrapped][0].Package.Should().Be("sub/a.package");

        var casp = report.Types[CaspType];
        casp.Counts[(int)ScanClass.UnsupportedVersion].Should().Be(3);
        casp.Versions.Should().BeEquivalentTo(new Dictionary<(string, uint, uint), long>
        {
            [("CASP", 0x36u, 52u)] = 2,
            [("CASP", 0x35u, 52u)] = 1,
        });

        var stbl = report.Types[TestPackages.StblType];
        stbl.Wrapper.Should().NotBe("(default)");
        stbl.Counts[(int)ScanClass.Ok].Should().Be(1);
        stbl.Counts[(int)ScanClass.ParseError].Should().Be(1);
        stbl.Counts[(int)ScanClass.Empty].Should().Be(1);
        stbl.Samples[(int)ScanClass.ParseError].Single().Detail.Should().Contain("magic");
        stbl.Messages.Should().ContainSingle();

        report.HasProblems.Should().BeTrue();
        report.Resources.Should().Be(8);
    }

    [Fact]
    public async Task Scan_TypeFilter_OnlyCountsThoseTypes()
    {
        using var scratch = new Scratch();
        string corpus = await CorpusAsync(scratch);

        var report = await ScanEngine.ScanAsync([corpus], new ScanOptions(false, 1, new HashSet<uint> { CaspType }),
            ScanEngine.CreateRegistry(), PathRedactor.None, null, null, CancellationToken.None);

        report.Types.Keys.Should().Equal(CaspType);
    }

    [Fact]
    public async Task Scan_Roundtrip_DetectsMismatch()
    {
        using var scratch = new Scratch();
        string path = await TestPackages.CreateAsync(scratch.PathOf("r.package"),
            [new(new ResourceKey(0x11112222, 0, 1), [1, 2, 3, 4])]);
        var registry = new ResourceHandlerRegistry();
        registry.Register(0x11112222, new AppendingFactory());

        var withRoundtrip = await ScanEngine.ScanAsync([path], new ScanOptions(true, 1, null), registry, PathRedactor.None, null, null, CancellationToken.None);
        var stats = withRoundtrip.Types[0x11112222];
        stats.Counts[(int)ScanClass.RoundtripMismatch].Should().Be(1);
        stats.Samples[(int)ScanClass.RoundtripMismatch].Single().Detail.Should().Contain("first difference at 0x4");
        stats.Wrapper.Should().Be("Appending");

        var without = await ScanEngine.ScanAsync([path], new ScanOptions(false, 1, null), registry, PathRedactor.None, null, null, CancellationToken.None);
        without.Types[0x11112222].Counts[(int)ScanClass.Ok].Should().Be(1);
        without.HasProblems.Should().BeFalse();
    }

    [Fact]
    public async Task ScanCommand_WritesReportsAndExitsOneOnProblems()
    {
        using var scratch = new Scratch();
        string corpus = await CorpusAsync(scratch);
        string json = scratch.PathOf("out", "report.json");
        string md = scratch.PathOf("out", "report.md");

        var run = await CliRunner.RunAsync("scan", corpus, "--json", json, "--markdown", md, "--quiet", "--roundtrip");
        run.ExitCode.Should().Be(1);
        run.Out.Should().Contain("0x034AEECB").And.Contain("CASP version 0x36 (max 0x34): 2");
        run.Out.Should().Contain("sub/broken.package");

        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        var root = doc.RootElement;
        root.GetProperty("packagesScanned").GetInt32().Should().Be(2);
        root.GetProperty("failedPackages").GetArrayLength().Should().Be(1);
        root.GetProperty("totals").GetProperty("unsupported-version").GetInt64().Should().Be(3);
        var casp = root.GetProperty("types").EnumerateArray().Single(t => t.GetProperty("type").GetString() == "0x034AEECB");
        casp.GetProperty("tag").GetString().Should().Be("CASP");
        casp.GetProperty("counts").GetProperty("unsupported-version").GetInt64().Should().Be(3);
        casp.GetProperty("unsupportedVersions").GetArrayLength().Should().Be(2);
        casp.GetProperty("samples").GetProperty("unsupported-version").GetArrayLength().Should().Be(3);
        casp.GetProperty("samples").GetProperty("unsupported-version")[0].GetProperty("key").GetString()
            .Should().Be("034AEECB:00000000:0000000000000001");

        string markdown = await File.ReadAllTextAsync(md);
        markdown.Should().Contain("## Unsupported versions").And.Contain("| `0x034AEECB` | CASP | CASP | 0x36 (54) | 0x34 (52) | 2 |");
        markdown.Should().NotContain(scratch.Root, "paths are shown relative to the scanned folder");
    }

    // The writer step of the round-trip check (issue #264): Data of a text wrapper returns the stored bytes, so the
    // check also runs TryWriteFromState.
    private const uint TextType = 0x03B33DDF;
    private const uint JazzType = 0x02D5DF13;

    private static async Task<(int Exit, string Out, JsonElement Totals, string? Detail)> ScanOneAsync(uint type, byte[] bytes)
    {
        using var scratch = new Scratch();
        string path = await TestPackages.CreateAsync(scratch.PathOf("w.package"), [new(new ResourceKey(type, 0, 1), bytes)]);
        string json = scratch.PathOf("out", "w.json");
        var run = await CliRunner.RunAsync("scan", path, "--quiet", "--roundtrip", "--json", json);
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        var totals = doc.RootElement.GetProperty("totals").Clone();
        string? detail = null;
        var samples = doc.RootElement.GetProperty("types").EnumerateArray().Single().GetProperty("samples");
        if (samples.TryGetProperty("roundtrip-mismatch", out var m))
            detail = m.EnumerateArray().Single().GetProperty("detail").GetString();
        return (run.ExitCode, run.Out, totals, detail);
    }

    [Fact]
    public async Task ScanCommand_Roundtrip_Utf8Text_IsOk()
    {
        var r = await ScanOneAsync(TextType, "<I n=\"a\"/>"u8.ToArray());
        r.Exit.Should().Be(0, r.Out);
        r.Totals.GetProperty("ok").GetInt64().Should().Be(1);
        r.Totals.GetProperty("roundtrip-mismatch").GetInt64().Should().Be(0);
    }

    [Fact]
    public async Task ScanCommand_Roundtrip_Utf16Text_ReportsTheWriter()
    {
        var r = await ScanOneAsync(TextType, [0xFF, 0xFE, 0x61, 0x00, 0x62, 0x00]);
        r.Exit.Should().Be(1, r.Out);
        r.Totals.GetProperty("roundtrip-mismatch").GetInt64().Should().Be(1);
        r.Detail.Should().Contain("out of the writer").And.Contain("Data returns the stored bytes");
    }

    [Fact]
    public async Task ScanCommand_Roundtrip_BinaryStateMachine_IsOk()
    {
        var r = await ScanOneAsync(JazzType,
            [0x44, 0x41, 0x54, 0x41, 0x01, 0x01, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xD9, 0x54, 0xBE, 0xCE, 0xC5, 0x9D, 0x1C, 0x81]);
        r.Exit.Should().Be(0, r.Out);
        r.Totals.GetProperty("roundtrip-mismatch").GetInt64().Should().Be(0);
    }

    [Fact]
    public async Task ScanCommand_AllOk_ExitsZero()
    {
        using var scratch = new Scratch();
        string path = await TestPackages.CreateAsync(scratch.PathOf("ok.package"), [new(new ResourceKey(TestPackages.StblType, 0, 1), TestPackages.ValidStbl())]);
        var run = await CliRunner.RunAsync("scan", path, "--quiet", "--roundtrip", "--all");
        run.ExitCode.Should().Be(0, run.Out);
        run.Out.Should().Contain("0x220557DA");
    }

    /// <summary>A one-entry STBL whose header stores 172 as the string data length (legacy writes the real sum).</summary>
    private static byte[] StblWithWrongLength(bool trailingByte = false)
    {
        var data = TestPackages.ValidStbl();
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(data.AsSpan(0, 0x11));
        w.Write(172u);
        w.Write((uint)1);          // key hash
        w.Write((byte)0);          // flags
        w.Write((ushort)5);
        w.Write("Hello"u8);
        if (trailingByte) w.Write((byte)0xAA);
        var bytes = ms.ToArray();
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(7), 1);  // entry count
        return bytes;
    }

    [Fact]
    public async Task ScanCommand_LegacyNormalized_IsReportedSeparatelyAndExitsZero()
    {
        using var scratch = new Scratch();
        string path = await TestPackages.CreateAsync(scratch.PathOf("legacy.package"),
            [new(new ResourceKey(TestPackages.StblType, 0, 1), StblWithWrongLength())]);
        string json = scratch.PathOf("out", "legacy.json");

        var run = await CliRunner.RunAsync("scan", path, "--quiet", "--roundtrip", "--json", json);

        run.ExitCode.Should().Be(0, run.Out);
        run.Out.Should().Contain("legacy-normalized 1").And.Contain("ok 0");
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        var totals = doc.RootElement.GetProperty("totals");
        totals.GetProperty("legacy-normalized").GetInt64().Should().Be(1);
        totals.GetProperty("ok").GetInt64().Should().Be(0);
        totals.GetProperty("roundtrip-mismatch").GetInt64().Should().Be(0);
        var type = doc.RootElement.GetProperty("types").EnumerateArray().Single();
        var sample = type.GetProperty("samples").GetProperty("legacy-normalized").EnumerateArray().Single();
        sample.GetProperty("detail").GetString().Should().Contain("first difference at 0x11")
            .And.EndWith("only a field the legacy writer recomputes differs (STBL string data length)");

        // The report says itself what counts as a problem: a reader must not work it out from the class names.
        doc.RootElement.GetProperty("hasProblems").GetBoolean().Should().BeFalse();
        doc.RootElement.GetProperty("problemResources").GetInt64().Should().Be(0);
        type.GetProperty("problemResources").GetInt64().Should().Be(0);
    }

    public static TheoryData<string, uint, byte[], string> LegacyNormalizedByFamily
    {
        get
        {
            // One chunk whose index stores a short length (legacy writes the rest of the stream).
            var oneChunk = LegacyNormalizationFixtures.Rcol(0, LegacyNormalizationFixtures.Filled(52, 7));
            BinaryPrimitives.WriteInt32LittleEndian(oneChunk.AsSpan(0x28), 48);
            return new()
            {
                { "RCOL, one chunk (Slot Adjusts)", 0x0355E0A6, oneChunk, "RCOL chunk index" },
                {
                    "RCOL, unaligned chunks (MLOD)", 0x01D10F34,
                    LegacyNormalizationFixtures.Rcol(0, LegacyNormalizationFixtures.Filled(6, 1),
                        LegacyNormalizationFixtures.Filled(8, 2), LegacyNormalizationFixtures.Filled(3, 3)),
                    "RCOL chunk index"
                },
                { "RMAP, wrong object length", 0xAC16FBEC, LegacyNormalizationFixtures.GeomList(239, blocks: 2), "RMAP object position and length" },
                {
                    "GEOM, a file as TS4 MorphMaker writes it (TGI offset and chunk length too small)", 0x015A1849,
                    LegacyNormalizationFixtures.GeomV15FileAsMorphMakerWritesIt(),
                    "RCOL chunk index, GEOM TGI offset"
                },
                {
                    "GEOM, only the TGI offset as TS4 MorphMaker writes it", 0x015A1849,
                    LegacyNormalizationFixtures.Rcol(0, LegacyNormalizationFixtures.GeomV15(LegacyNormalizationFixtures.GeomV15MorphMakerTgiOffset)),
                    "GEOM TGI offset"
                },
            };
        }
    }

    [Theory]
    [MemberData(nameof(LegacyNormalizedByFamily))]
    public async Task Scan_LegacyNormalized_CoversEveryFamilyThroughTheRegistry(string name, uint type, byte[] data, string field)
    {
        // The predictor matches exact factory types. This fails when the registry starts to hand out another
        // factory for one of these types (a subclass, a decorator): the resources would silently go back to
        // roundtrip-mismatch.
        using var scratch = new Scratch();
        string path = await TestPackages.CreateAsync(scratch.PathOf("legacy.package"), [new(new ResourceKey(type, 0, 1), data)]);

        var report = await ScanEngine.ScanAsync([path], new ScanOptions(true, 1, null), ScanEngine.CreateRegistry(), PathRedactor.None, null, null, CancellationToken.None);

        var stats = report.Types[type];
        stats.Counts[(int)ScanClass.LegacyNormalized].Should().Be(1, name);
        stats.Samples[(int)ScanClass.LegacyNormalized].Single().Detail.Should().EndWith($"({field})");
        report.HasProblems.Should().BeFalse();
    }

    [Fact]
    public async Task ScanCommand_OnlyAFailedPackage_JsonSaysProblemsButNoProblemResources()
    {
        // hasProblems is the exit code and also covers packages that failed to open; problemResources counts
        // resources only. A reader that gates on the count alone must not miss a failed package.
        using var scratch = new Scratch();
        string dir = scratch.PathOf("corpus");
        Directory.CreateDirectory(dir);
        await TestPackages.CreateAsync(Path.Combine(dir, "ok.package"), [new(new ResourceKey(TestPackages.StblType, 0, 1), TestPackages.ValidStbl())]);
        await File.WriteAllTextAsync(Path.Combine(dir, "broken.package"), "not a package");
        string json = scratch.PathOf("out", "report.json");

        var run = await CliRunner.RunAsync("scan", dir, "--quiet", "--json", json);

        run.ExitCode.Should().Be(1, run.Out);
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        doc.RootElement.GetProperty("hasProblems").GetBoolean().Should().BeTrue();
        doc.RootElement.GetProperty("problemResources").GetInt64().Should().Be(0);
        doc.RootElement.GetProperty("failedPackages").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public void ClassName_ExistsForEveryClass()
    {
        foreach (ScanClass c in Enum.GetValues<ScanClass>())
            ScanOutput.ClassName(c).Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Scan_LegacyNormalized_DoesNotCountAsProblem()
    {
        using var scratch = new Scratch();
        string path = await TestPackages.CreateAsync(scratch.PathOf("legacy.package"),
            [new(new ResourceKey(TestPackages.StblType, 0, 1), StblWithWrongLength())]);

        var report = await ScanEngine.ScanAsync([path], new ScanOptions(true, 1, null), ScanEngine.CreateRegistry(), PathRedactor.None, null, null, CancellationToken.None);

        var stats = report.Types[TestPackages.StblType];
        stats.Counts[(int)ScanClass.LegacyNormalized].Should().Be(1);
        stats.Problems.Should().Be(0);
        report.HasProblems.Should().BeFalse();
    }

    [Fact]
    public async Task Scan_RealMismatchInTheSameType_IsStillReported()
    {
        // The same wrong length plus a trailing byte the wrapper drops: not only the documented field differs.
        using var scratch = new Scratch();
        string path = await TestPackages.CreateAsync(scratch.PathOf("real.package"),
            [new(new ResourceKey(TestPackages.StblType, 0, 1), StblWithWrongLength(trailingByte: true))]);

        var report = await ScanEngine.ScanAsync([path], new ScanOptions(true, 1, null), ScanEngine.CreateRegistry(), PathRedactor.None, null, null, CancellationToken.None);

        var stats = report.Types[TestPackages.StblType];
        stats.Counts[(int)ScanClass.RoundtripMismatch].Should().Be(1);
        stats.Counts[(int)ScanClass.LegacyNormalized].Should().Be(0);
        report.HasProblems.Should().BeTrue();
    }

    [Fact]
    public async Task ScanCommand_MissingPath_ExitsOne()
    {
        var run = await CliRunner.RunAsync("scan", Path.Combine(AppContext.BaseDirectory, "no-such-dir"), "--quiet");
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("path not found");
    }

    [Fact]
    public void Normalise_GroupsNumbers() =>
        ScanEngine.Normalise("Unexpected end of data at entry 12 (offset 0x1F)").Should().Be("Unexpected end of data at entry # (offset #)");

    private sealed class AppendingFactory : IResourceFactory
    {
        public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new DefaultResource(key, (byte[])[.. data.ToArray(), 0xFF]);

        public IResource CreateEmpty(ResourceKey key) => new DefaultResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
