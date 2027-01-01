using AwesomeAssertions;
using TS4Tools.Cli.Commands;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The bone file of <c>morph bonedelta</c> (<see cref="MorphBoneFile"/>) with text that the JSON reader cannot turn
/// into a string: an escape of half a surrogate pair, a byte that is not UTF-8, and an overlong UTF-8 form. Each one,
/// in each place where the file holds a text, gives one <c>error:</c> line that names the file, and no exception type.
/// No legacy equivalent: TS4 MorphMaker has no bone file.
/// </summary>
public class MorphBoneFileTests
{
    /// <summary>The bad texts, as the bytes of the file.</summary>
    private static readonly (string Name, byte[] Bytes)[] BadTexts =
    [
        ("lone high surrogate", "\\ud800"u8.ToArray()),
        ("lone low surrogate", "\\udc00"u8.ToArray()),
        ("invalid UTF-8 byte", [(byte)'x', 0xFF]),
        ("overlong encoding", [0xC0, 0xAF]),
    ];

    /// <summary>The places of a text in the file, with X for the text.</summary>
    private static readonly (string Name, string Template)[] Places =
    [
        ("top-level property name", """{ "X": [] }"""),
        ("bone", """{ "bones": [ { "bone": "X" } ] }"""),
        ("hash as text", """{ "bones": [ { "hash": "X" } ] }"""),
        ("property name in an entry", """{ "bones": [ { "X": 1 } ] }"""),
    ];

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var (text, _) in BadTexts)
        {
            foreach (var (place, _) in Places)
                data.Add(text, place);
        }
        return data;
    }

    [Fact]
    public void TheTable_HasEveryTextInEveryPlace() => Cases().Count.Should().Be(16);

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task BadText_GivesOneErrorLine_ThatNamesTheFile_AndNoExceptionType(string text, string place)
    {
        using var scratch = new Scratch();
        string template = Places.Single(p => p.Name == place).Template;
        byte[] bad = BadTexts.Single(t => t.Name == text).Bytes;
        int at = template.IndexOf('X', StringComparison.Ordinal);
        byte[] file = [.. Encoding.UTF8.GetBytes(template[..at]), .. bad, .. Encoding.UTF8.GetBytes(template[(at + 1)..])];
        string path = scratch.PathOf("edits.json");
        File.WriteAllBytes(path, file);

        var run = await CliRunner.RunAsync("morph", "bonedelta", path, "--name", "n", "--space", "local", "--output", scratch.PathOf("o.package"));

        run.ExitCode.Should().Be(ExitCodes.Failure, run.Err);
        var lines = run.Err.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        lines.Should().ContainSingle(ControlText.Shown(run.Err));
        lines[0].Should().StartWith($"error: {path}: ");
        run.Err.Should().NotContain("Exception");
        ControlText.ShouldHaveNone(run.Err);
        File.Exists(scratch.PathOf("o.package")).Should().BeFalse();
    }

    [Fact]
    public void Parse_OfMutatedFiles_ThrowsOnlyFormatOrJsonException()
    {
        byte[] valid = """
            { "bones": [ { "bone": "b__Head__", "offset": [0, 0.02, 0], "scale": [0.1, 0, 0], "rotation": [0.1, 0, 0] },
                         { "hash": "0x1234ABCD", "offset": [1e3, -2.5, 3] }, { "hash": 17 } ] }
            """u8.ToArray();
        byte[][] inserts = ["\\u"u8.ToArray(), "\\ud800"u8.ToArray(), "\\udc00"u8.ToArray(), "\\u00"u8.ToArray(), [0xFF], [0xC0, 0xAF], [0xED, 0xA0, 0x80], "\""u8.ToArray()];
        var random = new Random(20261231);
        int returned = 0, refused = 0;
        const int Mutations = 5000;
        for (int i = 0; i < Mutations; i++)
        {
            var bytes = valid.ToList();
            int changes = 1 + random.Next(3);
            for (int c = 0; c < changes; c++)
            {
                int position = random.Next(bytes.Count + 1);
                switch (random.Next(3))
                {
                    case 0 when position < bytes.Count:
                        bytes[position] ^= (byte)(1 << random.Next(8));
                        break;
                    case 1 when position < bytes.Count:
                        bytes.RemoveAt(position);
                        break;
                    default:
                        bytes.InsertRange(position, inserts[random.Next(inserts.Length)]);
                        break;
                }
            }
            try
            {
                MorphBoneFile.Parse(bytes.ToArray());
                returned++;
            }
            catch (Exception ex) when (ex is FormatException or JsonException)
            {
                refused++;
            }
        }
        (returned + refused).Should().Be(Mutations);
        refused.Should().BeGreaterThan(Mutations / 2, "most mutations break the file");
    }
}
