using System.Text;
using TS4Tools.Wrappers;
using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Sims 4 Studio export file names (unpack --use-s4s-filenames, pack, extract).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/TGIN.cs lines 105-186 (export names with a name part)
/// - No legacy counterpart for the "T!G!I[.n][.Name][.Factory].xml" form; validated against the S4S base-game
///   tuning export folder (see S4sFactoryNames), e.g. "6017E896!00000000!0000000000002027.buff_Object_Bathtub-Play.BuffTuning.xml".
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
    public void Format_WithoutNameOrFactory_OmitsParts()
    {
        S4sName.Format(Key, 0, null, null).Should().Be("6017E896!00000000!0000000000002027.xml");
        S4sName.Format(Key, 0, "Tuning", null).Should().Be("6017E896!00000000!0000000000002027.Tuning.xml");
        S4sName.Format(Key, 0, null, "buff").Should().Be("6017E896!00000000!0000000000002027.buff.xml");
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
    public async Task Extract_S4sNames_WritesTheResourceUnderItsS4sName()
    {
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(
            scratch.PathOf("in.package"), [new TestResource(BuffKey, BuffXml("buff_Object_Bathtub-Play"))]);

        string outDir = scratch.PathOf("out");
        Directory.CreateDirectory(outDir);
        var cwd = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(outDir);
        try
        {
            var run = await CliRunner.RunAsync("extract", package, "6017E896!00000000!0000000000002027", "--use-s4s-filenames");
            run.ExitCode.Should().Be(0, run.Err);
            Directory.GetFiles(scratch.PathOf("out")).Select(Path.GetFileName).Order(StringComparer.Ordinal)
                .Should().Equal("6017E896!00000000!0000000000002027.buff_Object_Bathtub-Play.BuffTuning.xml");
        }
        finally
        {
            Directory.SetCurrentDirectory(cwd);
        }
    }

    [Fact]
    public void ExtractName_SimDataBinary_TakesFirstNamedTable()
    {
        // Binary SimData ("DATA" magic): two tables, the first with an empty name, the second named.
        // S4S names such resources by the first table name, not by an XML attribute.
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

        var resource = new SimDataResource(default, data);
        resource.IsValid.Should().BeTrue();
        resource.Tables.Select(t => t.Name).Should().Equal("", "Buff_Jealousy");

        S4sName.ExtractName(data).Should().Be("Buff_Jealousy");
    }
}
