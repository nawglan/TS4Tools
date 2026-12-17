using System.Text.Json;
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
            ("fnv32HighBit", "0xC39C2F4B"),
            ("fnv64", "0xD8DCCA186BAFADCB"),
            ("fnv64HighBit", "0xD8DCCA186BAFADCB"),
            ("fnv24", "0x9C2F08"));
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
    public async Task TextThatStartsWithADash_GoesAfterTheDoubleDash()
    {
        var run = await CliRunner.RunAsync("hash", "--", "--json");

        run.ExitCode.Should().Be(0);
        Lines(run.Out)[0].Should().Be("--json");
    }

    [Theory]
    [InlineData("argument", "hash")]
    [InlineData("empty", "hash", "")]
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
