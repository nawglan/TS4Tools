using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Tests for <c>ts4tools hash</c>. The expected values come from a separate Python version of the legacy routine
/// (FNV-1 over the lower-case ASCII text, legacy_references/Sims4Tools/CS System Classes/FNVHash.cs lines 48-69).
/// </summary>
public class HashCommandTests
{
    private static string[] Lines(string text) =>
        text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task Default_PrintsEachHashInHexAndDecimal()
    {
        var run = await CliRunner.RunAsync("hash", "abc");

        run.ExitCode.Should().Be(0);
        run.Err.Should().BeEmpty();
        Lines(run.Out).Should().Equal(
            "abc",
            "  FNV-32            0x439C2F4B          1134309195",
            "  FNV-32, high bit  0xC39C2F4B          3281792843",
            "  FNV-64            0xD8DCCA186BAFADCB  15626587013303479755",
            "  FNV-64, high bit  0xD8DCCA186BAFADCB  15626587013303479755",
            "  FNV-24            0x9C2F08            10235656");
    }

    [Fact]
    public async Task Default_SeveralTexts_KeepsTheOrder()
    {
        var run = await CliRunner.RunAsync("hash", "hello", "abc");

        run.ExitCode.Should().Be(0);
        Lines(run.Out).Where(l => !l.StartsWith(' ')).Should().Equal("hello", "abc");
    }

    [Theory]
    [InlineData("0x439C2F4B", "fnv32")]
    [InlineData("0xC39C2F4B", "fnv32", "--high-bit")]
    [InlineData("3281792843", "fnv32", "--high-bit", "--decimal")]
    [InlineData("0xD8DCCA186BAFADCB", "fnv64")]
    [InlineData("15626587013303479755", "fnv64", "--decimal")]
    [InlineData("0x9C2F08", "fnv24")]
    [InlineData("10235656", "fnv24", "--decimal")]
    public async Task Algorithm_PrintsOnlyTheValue(string expected, string algorithm, params string[] options)
    {
        var run = await CliRunner.RunAsync(["hash", "abc", "--algorithm", algorithm, .. options]);

        run.ExitCode.Should().Be(0);
        run.Err.Should().BeEmpty();
        run.Out.Should().Be(expected + Environment.NewLine);
    }

    [Fact]
    public async Task HighBit_SetsTheTopBitOfA64BitHash()
    {
        var run = await CliRunner.RunAsync("hash", "hello", "my_mod", "--algorithm", "fnv64", "--high-bit");

        Lines(run.Out).Should().Equal("0xFB495389BDBDD4C7", "0xAAB1C925B4441CFE");
    }

    [Fact]
    public async Task LetterCaseDoesNotMatter()
    {
        var run = await CliRunner.RunAsync("hash", "My_Mod", "my_mod", "--algorithm", "fnv64");

        Lines(run.Out).Should().Equal("0x2AB1C925B4441CFE", "0x2AB1C925B4441CFE");
    }

    [Fact]
    public async Task Json_WritesOneObjectForEachText()
    {
        var run = await CliRunner.RunAsync("hash", "abc", "hello", "--json");

        run.ExitCode.Should().Be(0);
        using var json = JsonDocument.Parse(run.Out);
        json.RootElement.GetArrayLength().Should().Be(2);
        json.RootElement[0].EnumerateObject().Select(p => (p.Name, p.Value.GetString())).Should().Equal(
            ("text", "abc"),
            ("fnv32", "0x439C2F4B"),
            ("fnv32Decimal", "1134309195"),
            ("fnv32HighBit", "0xC39C2F4B"),
            ("fnv32HighBitDecimal", "3281792843"),
            ("fnv64", "0xD8DCCA186BAFADCB"),
            ("fnv64Decimal", "15626587013303479755"),
            ("fnv64HighBit", "0xD8DCCA186BAFADCB"),
            ("fnv64HighBitDecimal", "15626587013303479755"),
            ("fnv24", "0x9C2F08"),
            ("fnv24Decimal", "10235656"));
        json.RootElement[1].GetProperty("text").GetString().Should().Be("hello");
    }

    [Fact]
    public async Task NonAsciiText_WarnsAndStillHashes()
    {
        var run = await CliRunner.RunAsync("hash", "café", "caf?", "--algorithm", "fnv64");

        run.ExitCode.Should().Be(0);
        Lines(run.Err).Should().ContainSingle().Which.Should().StartWith("warning: ").And.Contain("café");
        var values = Lines(run.Out);
        values.Should().HaveCount(2);
        values[0].Should().Be(values[1], "the hash replaces a non-ASCII character with '?'");
    }

    [Fact]
    public async Task NonAsciiCharacterWithAnAsciiLowerCase_GivesNoWarning()
    {
        // The lower case of the Kelvin sign is the ASCII letter k, and the hash uses the lower-case text.
        var run = await CliRunner.RunAsync("hash", "\u212A", "k", "--algorithm", "fnv32");

        run.ExitCode.Should().Be(0);
        run.Err.Should().BeEmpty();
        Lines(run.Out).Distinct().Should().ContainSingle();
    }

    [Theory]
    [InlineData("abc ", "'abc ' has a space at its start or end")]
    [InlineData(" abc", "' abc' has a space at its start or end")]
    [InlineData("abc\r", @"'abc\r' has a line end")]
    [InlineData("abc\nabc", @"'abc\nabc' has a line end")]
    [InlineData("a\tbc", @"'a\tbc' has a line end")]
    [InlineData("abc\u001B", @"'abc\u001B' has a line end")]
    public async Task SpaceAtTheStartOrEndOrControlCharacter_WarnsAndIsPartOfTheHash(string text, string warning)
    {
        var run = await CliRunner.RunAsync("hash", text, "--algorithm", "fnv32");

        run.ExitCode.Should().Be(0);
        Lines(run.Err).Should().ContainSingle().Which.Should().StartWith("warning: " + warning);
        run.Out.Trim().Should().NotBe("0x439C2F4B", "that is the hash of the text without the space");
    }

    [Fact]
    public async Task NonAsciiWarning_ShowsAControlCharacterAsText()
    {
        // A raw carriage return lets the rest of the line overwrite its start on a terminal.
        var run = await CliRunner.RunAsync("hash", "caf\u00E9\r", "--algorithm", "fnv32");

        Lines(run.Err).Should().HaveCount(2).And.OnlyContain(l => l.StartsWith("warning: 'caf\u00E9\\r' has "));
    }

    [Theory]
    [InlineData("a\\b\r", @"'a\\b\r' has a line end")]
    [InlineData("a\u202Eb", @"'a\u202Eb' has characters that are not ASCII")]
    [InlineData("a\u2028b", @"'a\u2028b' has characters that are not ASCII")]
    public async Task Warning_ShowsABackslashAndAFormatCharacterAsAnEscape(string text, string warning)
    {
        // The rule of the SimData messages: a backslash doubles, so that the text a\n differs from a line end, and a
        // bidirectional control cannot turn the rest of the line around.
        var run = await CliRunner.RunAsync("hash", text, "--algorithm", "fnv32");

        Lines(run.Err).Should().Contain(l => l.StartsWith("warning: " + warning, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OptionAfterTheDoubleDash_IsAText()
    {
        var run = await CliRunner.RunAsync("hash", "--algorithm", "fnv32", "--", "-x", "--decimal");

        run.ExitCode.Should().Be(0);
        Lines(run.Out).Should().HaveCount(2).And.OnlyContain(l => l.StartsWith("0x"));
    }

    [Fact]
    public async Task Help_SaysWhichHashToUse()
    {
        var run = await CliRunner.RunAsync("hash", "--help");

        run.ExitCode.Should().Be(0);
        var rows = Lines(run.Out).SkipWhile(l => l != "Which hash to use:").ToList();
        string Row(string start) => rows.Should().ContainSingle(l => l.StartsWith("  " + start)).Subject;
        Row("Interaction, buff, aspiration of a Sim").Should().Contain("fnv64");
        Row("Other tuning (trait, relationship bit, ...)").Should().Contain("fnv32");
        Row("Key of a string").Should().Contain("fnv32");
        Row("Animation clip").Should().Contain("fnv64").And.Contain("as printed, without --high-bit");
        Row("CAS part").Should().Contain("fnv64").And.Contain("with the high bit");
        Row("String table (STBL), its instance").Should().Contain("fnv64");
        Row("SimData").Should().Contain("the instance of its tuning");
        rows.Where(l => l.Contains(", with the high bit")).Should().ContainSingle("only a CAS part needs the high bit");
    }

    [Fact]
    public async Task TextThatStartsWithADash_GoesAfterTheDoubleDash()
    {
        var run = await CliRunner.RunAsync("hash", "--", "--json");

        run.ExitCode.Should().Be(0);
        Lines(run.Out)[0].Should().Be("--json");
    }

    [Theory]
    [InlineData("argument", "hash")]
    [InlineData("empty", "hash", "")]
    [InlineData("empty", "hash", "abc", "  ")]
    [InlineData("empty", "hash", "\r\n")]
    [InlineData("md5", "hash", "abc", "--algorithm", "md5")]
    [InlineData("--algorithm", "hash", "abc", "--high-bit")]
    [InlineData("--algorithm", "hash", "abc", "--decimal")]
    [InlineData("--json", "hash", "abc", "--json", "--algorithm", "fnv64")]
    [InlineData("fnv24", "hash", "abc", "--algorithm", "fnv24", "--high-bit")]
    public async Task WrongUsage_ExitsWith2AndPrintsNoHash(string inMessage, params string[] args)
    {
        var run = await CliRunner.RunAsync(args);

        run.ExitCode.Should().Be(2);
        run.Out.Should().BeEmpty();
        run.Err.Should().StartWith("error: ").And.Contain(inMessage);
    }
}
