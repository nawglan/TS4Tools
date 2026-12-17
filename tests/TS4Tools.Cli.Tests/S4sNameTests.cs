using TS4Tools.Wrappers;
using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Sims 4 Studio export file names (unpack --use-s4s-filenames, pack, extract).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/TGIN.cs lines 105-186 (export names with a name part)
/// - No legacy counterpart for the "T!G!I[.n][.Name].Factory.xml" form; the expected names follow the files of an S4S
///   base-game tuning export (see S4sFactoryNames), e.g. "6017E896!00000000!0000000000002027.buff_Object_Bathtub-Play.BuffTuning.xml".
/// </summary>
public class S4sNameTests
{
    private static readonly ResourceKey Key = new(0x6017E896, 0, 0x2027);

    [Fact]
    public void Format_FullName_MatchesS4sExport() =>
        S4sName.Format(Key, 0, "BuffTuning", "buff_Object_Bathtub-Play")
            .Should().Be("6017E896!00000000!0000000000002027.buff_Object_Bathtub-Play.BuffTuning.xml");

    [Fact]
    public void Format_Duplicate_GetsIndexAfterInstance() =>
        S4sName.Format(Key, 2, "Tuning", "x")
            .Should().Be("6017E896!00000000!0000000000002027.2.x.Tuning.xml");

    [Fact]
    public void Format_WithoutName_OmitsThePart() =>
        S4sName.Format(Key, 0, "Tuning", null).Should().Be("6017E896!00000000!0000000000002027.Tuning.xml");

    [Theory]
    [InlineData("A", 1)]
    [InlineData("\u00E9", 2)]
    [InlineData("\U0001F600", 4)]
    public void Format_LongName_IsCutToAFileNameOf255Bytes(string character, int bytes)
    {
        string fileName = S4sName.Format(Key, 2, "BuffTuning", string.Concat(Enumerable.Repeat(character, 300)));

        Encoding.UTF8.GetByteCount(fileName).Should().BeInRange(S4sName.MaxFileNameBytes - bytes + 1, S4sName.MaxFileNameBytes);
        fileName.Should().StartWith("6017E896!00000000!0000000000002027.2." + character).And.EndWith(character + ".BuffTuning.xml");
        S4sName.TryParse(fileName, out var key, out int dup).Should().BeTrue();
        key.Should().Be(Key);
        dup.Should().Be(2);
    }

    [Theory]
    [InlineData("6017E896!00000000!0000000000002027.buff_Object_Bathtub-Play.BuffTuning.xml", 0)]
    [InlineData("6017E896!00000000!0000000000002027.2.buff.BuffTuning.xml", 2)]
    [InlineData("6017E896!00000000!0000000000002027.Tuning.xml", 0)]
    [InlineData("6017E896!00000000!0000000000002027.xml", 0)]
    public void TryParse_S4sName_KeysRoundTrip(string fileName, int dup)
    {
        S4sName.TryParse(fileName, out var key, out var index).Should().BeTrue();
        key.Should().Be(Key);
        index.Should().Be(dup);
    }

    [Theory]
    [InlineData("6017E896_00000000_0000000000002027.xml")]          // underscore form, not S4S
    [InlineData("6017E896!00000000!000000000000202.xml")]          // 15 instance digits
    [InlineData("6017E896!00000000!00000000000020270.xml")]        // 17 instance digits
    [InlineData("2027!00000000!0000000000002027.xml")]             // short type
    public void TryParse_NonS4sName_Fails(string fileName) =>
        S4sName.TryParse(fileName, out _, out _).Should().BeFalse();

    [Fact]
    public void Format_TunesWithDotsInName_ParsesBackToKey()
    {
        string fileName = S4sName.Format(new ResourceKey(0x03B33DDF, 0, 0x864260FF048E2F08), 0, "Tuning", "objects.game_object_properties");
        fileName.Should().Be("03B33DDF!00000000!864260FF048E2F08.objects.game_object_properties.Tuning.xml");
        S4sName.TryParse(fileName, out var key, out _).Should().BeTrue();
        key.Should().Be(new ResourceKey(0x03B33DDF, 0, 0x864260FF048E2F08));
    }

    [Fact]
    public void Sanitize_ReplacesWindowsInvalidCharacters()
    {
        S4sName.Sanitize("plain-name_1.2").Should().Be("plain-name_1.2");
        S4sName.Sanitize(@"a\b/c:d*e?f""g<h>i|j").Should().Be("a%5Cb%2Fc%3Ad%2Ae%3Ff%22g%3Ch%3Ei%7Cj");
    }

    [Fact]
    public void ExtractName_TuningRootNAttribute()
    {
        var data = Encoding.UTF8.GetBytes("""<?xml version="1.0" encoding="utf-8"?>\n<M n="objects.game_object_properties" s="1">\n""");
        S4sName.ExtractName(data).Should().Be("objects.game_object_properties");
    }

    [Fact]
    public void ExtractName_INameAttribute()
    {
        var data = Encoding.UTF8.GetBytes("""<?xml version="1.0" encoding="utf-8"?>\n<SimData version="0x1" u="0x2">\n  <I name="loot_x" schema="Loot">\n""");
        S4sName.ExtractName(data).Should().Be("loot_x");
    }

    [Fact]
    public void ExtractName_AttributeEndingInN_DoesNotCount()
    {
        var data = Encoding.UTF8.GetBytes("""<SimData version="0x1" icon="not_the_name"><I name="real" /></SimData>""");
        S4sName.ExtractName(data).Should().Be("real");
    }

    [Fact]
    public void ExtractName_DecodesEntities()
    {
        var data = Encoding.UTF8.GetBytes("""<I n="a &amp; b &lt;c&gt;" x="1" />""");
        S4sName.ExtractName(data).Should().Be("a & b <c>");
        S4sName.ExtractName("<I n=\"a&amp;lt;b&#39;\" />"u8).Should().Be("a&lt;b'", "each entity is decoded one time");
    }

    [Fact]
    public void ExtractName_NoAttribute_Null()
    {
        S4sName.ExtractName(Encoding.UTF8.GetBytes("<SimData><Instances /></SimData>")).Should().BeNull();
        S4sName.ExtractName(Encoding.UTF8.GetBytes("<I n=\"\" />")).Should().BeNull();
    }

    // ---- unpack and pack ----

    private const uint BuffType = 0x6017E896; // BuffTuning

    private static readonly ResourceKey BuffKey = new(BuffType, 0, 0x2027);

    private static byte[] BuffXml(string name) => Encoding.UTF8.GetBytes(
        $"""""
         <I n="{name}" s="8232">
           <T n="duration">2</T>
         </I>
         """"");

    private static async Task<(string Package, string Dir)> UnpackWithS4sNamesAsync(Scratch scratch, string tag)
    {
        string package = await TestPackages.CreateAsync(
            scratch.PathOf(tag + ".package"), [new TestResource(BuffKey, BuffXml("buff_Object_Bathtub-Play"))]);
        string dir = scratch.PathOf(tag + "/unpacked");
        var run = await CliRunner.RunAsync("unpack", package, dir, "--use-s4s-filenames");
        run.ExitCode.Should().Be(0, run.Err);
        return (package, dir);
    }

    [Fact]
    public async Task Unpack_S4sNames_GivesXmlResourcesTheirFactoryAndName()
    {
        using var scratch = new Scratch();
        var (_, dir) = await UnpackWithS4sNamesAsync(scratch, "s4s");

        var files = Directory.GetFiles(Path.Combine(dir, "resources")).Select(Path.GetFileName).Order(StringComparer.Ordinal);
        files.Should().Equal("6017E896!00000000!0000000000002027.buff_Object_Bathtub-Play.BuffTuning.xml");
    }

    [Fact]
    public async Task Unpack_S4sNames_PackGivesBackTheSameKeys()
    {
        using var scratch = new Scratch();
        var (package, dir) = await UnpackWithS4sNamesAsync(scratch, "s4s");

        string repacked = scratch.PathOf("repacked.package");
        var pack = await CliRunner.RunAsync("pack", dir, repacked);
        pack.ExitCode.Should().Be(0, pack.Err);

        var compare = await CliRunner.RunAsync("compare", package, repacked);
        compare.ExitCode.Should().Be(0, compare.Err);
    }

    [Fact]
    public async Task Pack_BareResourcesFolder_S4sNamesKeyByTheirNames()
    {
        using var scratch = new Scratch();
        var (package, dir) = await UnpackWithS4sNamesAsync(scratch, "s4s");

        // a bare resources/ folder (no manifest): the S4S names must still key the package
        string bare = scratch.PathOf("bare");
        Directory.CreateDirectory(Path.Combine(bare, "resources"));
        foreach (var file in Directory.GetFiles(Path.Combine(dir, "resources")))
            File.Copy(file, Path.Combine(bare, "resources", Path.GetFileName(file)));

        string repacked = scratch.PathOf("bare.package");
        var pack = await CliRunner.RunAsync("pack", bare, repacked);
        pack.ExitCode.Should().Be(0, pack.Err);

        var compare = await CliRunner.RunAsync("compare", package, repacked);
        compare.ExitCode.Should().Be(0, compare.Err + "\n" + compare.Out);
    }

    [Fact]
    public async Task Extract_S4sNames_WritesTheResourceUnderItsS4sName_AndKeepsAnExistingFile()
    {
        using var scratch = new Scratch();
        // The output goes to the working directory, which belongs to the process, and the tests run in parallel. So
        // this test runs the real program in its own process.
        var tool = Path.Combine(AppContext.BaseDirectory, "ts4tools.dll");
        var host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..",
            OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
        Assert.SkipUnless(File.Exists(host), $"the dotnet host is not at {host}");
        string package = await TestPackages.CreateAsync(
            scratch.PathOf("in.package"), [new TestResource(BuffKey, BuffXml("buff_Object_Bathtub-Play"))]);

        string outDir = scratch.PathOf("out");
        Directory.CreateDirectory(outDir);

        async Task<(int ExitCode, string Err)> ExtractAsync()
        {
            var start = new ProcessStartInfo(host)
            {
                WorkingDirectory = outDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var argument in (string[])[tool, "extract", package, "6017E896!00000000!0000000000002027", "--use-s4s-filenames"])
                start.ArgumentList.Add(argument);
            using var run = Process.Start(start)!;
            var stdout = run.StandardOutput.ReadToEndAsync();
            var stderr = run.StandardError.ReadToEndAsync();
            await run.WaitForExitAsync();
            await stdout;
            return (run.ExitCode, await stderr);
        }

        var first = await ExtractAsync();
        first.ExitCode.Should().Be(0, first.Err);
        string file = Directory.GetFiles(outDir).Should().ContainSingle().Subject;
        Path.GetFileName(file).Should().Be("6017E896!00000000!0000000000002027.buff_Object_Bathtub-Play.BuffTuning.xml");

        await File.WriteAllTextAsync(file, "my edit");
        var second = await ExtractAsync();
        second.ExitCode.Should().Be(1);
        second.Err.Should().Contain("output file exists");
        (await File.ReadAllTextAsync(file)).Should().Be("my edit");
    }

    // ---- names of each kind of resource ----

    private static readonly ResourceKey SimDataKey = new(0x545AC67A, 0x005FDD0C, 0x3518A);
    private static readonly ResourceKey StblKey = new(TestPackages.StblType, 0x80000000, 0x1);

    [Fact]
    public async Task Unpack_S4sNames_NamesEachKindOfResource_AndPacksBack()
    {
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"),
        [
            new TestResource(BuffKey, BuffXml("first")),
            new TestResource(BuffKey, BuffXml("second")),
            new TestResource(new ResourceKey(BuffType, 0, 0x2), "<I s=\"2\" />"u8.ToArray()),
            new TestResource(new ResourceKey(BuffType, 0, 0x3), BuffXml(new string('A', 300))),
            new TestResource(SimDataKey, NamedSimData()),
            new TestResource(StblKey, TestPackages.ValidStbl()),
        ]);
        string dir = scratch.PathOf("out");
        var run = await CliRunner.RunAsync("unpack", package, dir, "--use-s4s-filenames");
        run.ExitCode.Should().Be(0, run.Err);

        var files = Directory.GetFiles(Path.Combine(dir, "resources")).Select(f => Path.GetFileName(f)!).ToList();
        files.Should().HaveCount(6).And.Contain(
        [
            "6017E896!00000000!0000000000002027.first.BuffTuning.xml",
            "6017E896!00000000!0000000000002027.1.second.BuffTuning.xml",
            "6017E896!00000000!0000000000000002.BuffTuning.xml",
            "545AC67A!005FDD0C!000000000003518A.Buff_Jealousy.SimData" + Path.GetExtension(KeyFormat.FileName(SimDataKey, 0)),
            KeyFormat.FileName(StblKey, 0),
        ]);
        files.Should().NotContain(f => f.EndsWith(".SimData.xml"), "the XML of this SimData would not give back the same bytes");
        run.Err.Should().Contain("note: 1 SimData");

        string repacked = scratch.PathOf("repacked.package");
        (await CliRunner.RunAsync("pack", dir, repacked)).ExitCode.Should().Be(0);
        (await CliRunner.RunAsync("compare", package, repacked)).ExitCode.Should().Be(0);
    }

    [Fact]
    public void ToFile_TypeWithoutAFactory_IsThePlainName()
    {
        var data = TestPackages.ValidStbl();
        var file = S4sName.ToFile(StblKey, 1, data);
        file.Name.Should().Be(KeyFormat.FileName(StblKey, 1));
        file.Content.ToArray().Should().Equal(data);
        file.Converted.Should().BeFalse();
    }

    [Fact]
    public async Task Extract_NoFileAndNoFlag_IsAUsageError()
    {
        using var scratch = new Scratch();
        // The package does not exist: the usage error comes before any read.
        var run = await CliRunner.RunAsync("extract", scratch.PathOf("none.package"), "220557DA:00000000:0000000000000001");
        run.ExitCode.Should().Be(2);
        run.Err.Should().Contain("--use-s4s-filenames");
    }

    // ---- SimData XML of an S4S export ----

    private const string S4sSimDataName = "545AC67A!005FDD0C!000000000003518A.trait_x.SimData.xml";

    /// <summary>SimData XML with no content: the converter refuses it, because it has no &lt;Instances&gt;.</summary>
    private static readonly byte[] S4sSimDataXml = Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<SimData version=\"0x00000101\" u=\"0x00000000\" />");

    [Theory]
    [InlineData("<SimData />", true)]
    [InlineData("\uFEFF\r\n <SimData />", true)]
    [InlineData("DATA<", false)]
    [InlineData("", false)]
    public void IsSimDataXml_ReadsTheStartOfTheData(string text, bool expected)
    {
        S4sName.IsSimDataXml(SimDataKey, Encoding.UTF8.GetBytes(text)).Should().Be(expected);
        S4sName.IsSimDataXml(BuffKey, Encoding.UTF8.GetBytes(text)).Should().BeFalse("only SimData must be binary");
    }

    [Theory]
    [InlineData("utf-16", true)]
    [InlineData("utf-16", false)]
    [InlineData("utf-16BE", true)]
    [InlineData("utf-16BE", false)]
    public void IsSimDataXml_Utf16_IsFound(string encodingName, bool withBom)
    {
        var encoding = Encoding.GetEncoding(encodingName);
        byte[] data = [.. withBom ? encoding.GetPreamble() : [], .. encoding.GetBytes("<SimData />")];
        S4sName.IsSimDataXml(SimDataKey, data).Should().BeTrue();
    }

    [Fact]
    public async Task Pack_ManifestWithoutAHash_ConvertsSimDataXml()
    {
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"), [new TestResource(SimDataKey, S4sSimDataXml)]);
        string dir = scratch.PathOf("out");
        (await CliRunner.RunAsync("unpack", package, dir)).ExitCode.Should().Be(0);
        string manifest = Path.Combine(dir, "manifest.json");
        string text = await File.ReadAllTextAsync(manifest);
        string without = Regex.Replace(text, "\"sha256\": \"[0-9a-f]{64}\"", "\"sha256\": \"\"");
        without.Should().NotBe(text);
        await File.WriteAllTextAsync(manifest, without);

        // Nothing says that the file is unchanged, so it is converted, and this XML has no content to convert.
        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("out.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("on line");
    }

    [Fact]
    public async Task Pack_FileAndItsBackupCopy_WarnsAboutTheSameKey()
    {
        using var scratch = new Scratch();
        string resources = scratch.PathOf("work", "resources");
        Directory.CreateDirectory(resources);
        foreach (var name in new[] { "x.BuffTuning.xml", "x.BuffTuning.xml.bak", "1.x.BuffTuning.xml" })
            await File.WriteAllBytesAsync(Path.Combine(resources, "6017E896!00000000!0000000000002027." + name), BuffXml("x"));

        var run = await CliRunner.RunAsync("pack", scratch.PathOf("work"), scratch.PathOf("out.package"));
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Split('\n').Where(l => l.Contains("same key as")).Should().ContainSingle("a .1 suffix is a wanted duplicate")
            .Which.Should().Contain("xml.bak");
    }

    [Theory]
    [InlineData(S4sSimDataName)]
    [InlineData("545AC67A_005FDD0C_000000000003518A.xml")]
    public async Task Pack_AddedSimDataXmlWithNoContent_IsRefused(string fileName)
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("work", "resources"));
        await File.WriteAllBytesAsync(scratch.PathOf("work", "resources", fileName), S4sSimDataXml);

        string output = scratch.PathOf("out.package");
        var run = await CliRunner.RunAsync("pack", scratch.PathOf("work"), output);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain(fileName + ": ").And.Contain("on line");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_SimDataOfTheManifest_ConvertsXmlOnlyAfterAnEdit()
    {
        using var scratch = new Scratch();
        // A package that holds XML text already must still unpack and pack unchanged.
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"), [new TestResource(SimDataKey, S4sSimDataXml)]);
        string dir = scratch.PathOf("out");
        (await CliRunner.RunAsync("unpack", package, dir)).ExitCode.Should().Be(0);
        (await CliRunner.RunAsync("pack", dir, scratch.PathOf("same.package"))).ExitCode.Should().Be(0);

        await File.AppendAllTextAsync(Directory.GetFiles(Path.Combine(dir, "resources")).Single(), "\n");
        var run = await CliRunner.RunAsync("pack", dir, scratch.PathOf("edited.package"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("on line");
    }

    [Fact]
    public async Task Replace_TakesAnS4sKey_AndRefusesSimDataXmlWithNoContent()
    {
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"), [new TestResource(SimDataKey, NamedSimData())]);
        byte[] before = await File.ReadAllBytesAsync(package);
        string xml = scratch.PathOf(S4sSimDataName), binary = scratch.PathOf("new.simdata");
        await File.WriteAllBytesAsync(xml, S4sSimDataXml);
        await File.WriteAllBytesAsync(binary, [.. NamedSimData(), 0]);

        var refused = await CliRunner.RunAsync("replace", package, S4sSimDataName, xml);
        refused.ExitCode.Should().Be(1);
        refused.Err.Should().Contain("on line");
        (await File.ReadAllBytesAsync(package)).Should().Equal(before);

        (await CliRunner.RunAsync("replace", package, S4sSimDataName, binary)).ExitCode.Should().Be(0);
        (await File.ReadAllBytesAsync(package)).Should().NotEqual(before);
    }

    /// <summary>Binary SimData ("DATA" magic) with two tables: the first has an empty name, the second is "Buff_Jealousy".</summary>
    private static byte[] NamedSimData()
    {
        var data = new byte[125];
        // Header @0: magic, version, data table rel, data count, structure table rel, structure count
        "DATA"u8.CopyTo(data.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4..), 0x100);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8..), 16);      // data table: rel 16 -> abs 24
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12..), 2);      // two data entries
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16..), 64);     // structure table: rel 64 -> abs 80
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20..), 1);
        // Data entry 0 @24 (28 bytes): name rel -> "" at abs 104, struct rel -> abs 80, field NullOffset
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24..), 80);     // name: rel 80 -> abs 104 (empty string)
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28..), 0x1111); // name hash
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(32..), 48);     // structure: rel 48 -> abs 80
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(44..), 0x80000000); // field position: null
        // Data entry 1 @52 (28 bytes): name rel -> "Buff_Jealousy" at abs 105, struct rel -> abs 80
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(52..), 53);     // name: rel 53 -> abs 105
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(56..), 0x2222);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(60..), 20);     // structure: rel 20 -> abs 80
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(72..), 0x80000000); // field position: null
        // Structure entry @80 (24 bytes): name rel -> "Test" at abs 120, no fields
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(80..), 40);     // name: rel 40 -> abs 120
        // Strings: @104 "" , @105 "Buff_Jealousy\0", @120 "Test\0"
        "Buff_Jealousy"u8.CopyTo(data.AsSpan(105, 14));
        data[119] = 0;
        "Test\0"u8.CopyTo(data.AsSpan(120..));
        return data;
    }

    [Fact]
    public void ExtractName_SimDataBinary_TakesFirstNamedTable()
    {
        var data = NamedSimData();
        var resource = new SimDataResource(default, data);
        resource.IsValid.Should().BeTrue();
        resource.Tables.Select(t => t.Name).Should().Equal("", "Buff_Jealousy");

        S4sName.ExtractName(data).Should().Be("Buff_Jealousy");
    }
}
