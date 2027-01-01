using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The text of a JSON syntax error (<see cref="JsonErrorText"/>) in the two files that a user edits by hand: the bone
/// file of <c>morph bonedelta</c> and the manifest of <c>pack</c>. The expected places are counted by hand, from 1.
/// </summary>
public class JsonErrorTextTests
{
    private static Task<CliRun> BoneDeltaAsync(Scratch scratch, string json) => CliRunner.RunAsync(
        "morph", "bonedelta", MorphCommandTests.WriteJson(scratch, json), "--name", "n", "--space", "local",
        "--output", scratch.PathOf("o.package"));

    [Fact]
    public async Task BoneFile_BadLiteral_DoesNotCopyTheRestOfTheFileIntoTheLine()
    {
        // The reader quotes the file from a bad literal (nan) to its end. Its place is the first byte that does not fit a
        // literal: the a of nan, byte 32 of line 2.
        using var scratch = new Scratch();
        string rest = string.Concat(Enumerable.Repeat(",\n    { \"bone\": \"b\", \"offset\": [0, 0, 0] }", 500));
        string json = "{ \"bones\": [\n    { \"bone\": \"a\", \"offset\": [nan, 0, 0] }" + rest + "\n] }";

        var run = await BoneDeltaAsync(scratch, json);

        run.ExitCode.Should().Be(ExitCodes.Failure, run.Err);
        string file = scratch.PathOf("edits.json");
        run.Err.Should().StartWith($"error: {file}: not valid JSON (line 2, byte 32): 'nan");
        run.Err.TrimEnd().Should().EndWith("...");
        run.Err.Length.Should().BeLessThan(file.Length + 300);
        run.Err.TrimEnd().Should().NotContain("\n");
    }

    [Fact]
    public async Task BoneFile_TextOfTheFileThatLooksLikeThePlaceOfTheReader_IsNotCut()
    {
        using var scratch = new Scratch();
        // The place is the first byte that does not fit the literal true: the space after tru, byte 43.
        const string Literal = "tru LineNumber: 99 | BytePositionInLine: 5.] } ] }";

        var run = await BoneDeltaAsync(scratch, "{ \"bones\": [ { \"bone\": \"a\", \"offset\": [" + Literal);

        run.ExitCode.Should().Be(ExitCodes.Failure, run.Err);
        run.Err.Should().Contain("not valid JSON (line 1, byte 43): ");
        // The quote of the file is whole, and the place of the reader itself (line 0) is gone.
        run.Err.Should().Contain(Literal);
        run.Err.Should().NotContain("LineNumber: 0");
        run.Err.TrimEnd().Should().EndWith(".");
    }

    [Fact]
    public async Task Pack_ManifestWithASyntaxError_GivesTheLineAsAnEditorCountsIt()
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("dir", "resources"));
        string manifest = scratch.PathOf("dir", "manifest.json");
        // The second comma is the 5th byte of line 5.
        File.WriteAllText(manifest, "{\n  \"formatVersion\": 1,\n  \"header\": {\n    \"majorVersion\": 2\n  },,\n  \"resources\": []\n}");

        var run = await CliRunner.RunAsync("pack", scratch.PathOf("dir"), scratch.PathOf("o.package"));

        run.ExitCode.Should().Be(ExitCodes.Failure, run.Err);
        run.Err.Should().StartWith($"error: {manifest}: invalid manifest JSON (line 5, byte 5): ");
        run.Err.Should().NotContain("LineNumber").And.NotContain("BytePositionInLine").And.NotContain("Path:");
        run.Err.TrimEnd().Should().NotEndWith("|");
        File.Exists(scratch.PathOf("o.package")).Should().BeFalse();
    }

    [Fact]
    public void Text_CutsALongMessage_NotInsideASurrogatePair()
    {
        var ex = new System.Text.Json.JsonException("m");
        string message = new string('a', JsonErrorText.MaxTextChars - 1) + "\U0001F600" + "b";

        string text = JsonErrorText.Text(ex, message);

        text.Should().Be(new string('a', JsonErrorText.MaxTextChars - 1) + "...");
        JsonErrorText.Place(ex).Should().BeEmpty("an exception with no place gives none");
    }
}
