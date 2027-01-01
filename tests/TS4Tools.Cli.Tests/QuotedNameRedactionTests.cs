using AwesomeAssertions;
using TS4Tools.Privacy;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// A message of <c>morph</c> quotes at most 40 chars of a name from a file or the command line: its first 20 and its
/// last 17. The path redactor finds a folder only as a whole, so it has to see the name before that cut
/// (<c>MessageText.UseQuoteFilter</c> in TS4Tools.Morphs). Each case gives a name that starts with the profile folder
/// and is long enough for the cut after the redaction too, so that the first 20 chars hold the start of the folder
/// name. (<c>MessageTextTests</c> of the library covers the quote of a group name, which uses the same function.)
/// </summary>
public class QuotedNameRedactionTests
{
    private const string FolderName = "profile-of-a-user-with-a-long-name";

    public static TheoryData<string> Cases => ["bone-property", "bone-twice", "obj-number", "names"];

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task ANameThatHoldsTheProfileFolder_IsRedactedBeforeItIsCut(string kind)
    {
        using var scratch = new Scratch();
        // The folder does not have to exist: the redactor takes the text.
        string profile = Path.Combine(Path.GetPathRoot(scratch.Root)!, FolderName);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        string name = profile + Path.DirectorySeparatorChar + "Mods" + Path.DirectorySeparatorChar + new string('a', 60);
        string json = System.Text.Json.JsonSerializer.Serialize(name);
        string output = scratch.PathOf("o.package");
        string[] args;
        switch (kind)
        {
            case "bone-property":
                args = ["bonedelta", MorphCommandTests.WriteJson(scratch, $$"""{ "bones": [ { "bone": "a", {{json}}: 1 } ] }"""),
                    "--name", "n", "--space", "local", "--output", output];
                break;
            case "bone-twice":
                args = ["bonedelta", MorphCommandTests.WriteJson(scratch, $$"""{ "bones": [ { "bone": {{json}} }, { "bone": {{json}} } ] }"""),
                    "--name", "n", "--space", "local", "--output", output];
                break;
            case "obj-number":
                File.WriteAllText(scratch.PathOf("m.obj"), $"v {name} 0 0\n");
                args = ["dmap", scratch.PathOf("m.obj"), scratch.PathOf("m.obj"), "--name", "n", "--output", output];
                break;
            default:
                // A space is not allowed in an OBJ group name, so the message quotes the name.
                args = ["export-mesh", scratch.PathOf("none.package"), scratch.PathOf("o.obj"),
                    "015A1849:00000000:000000000000000A", "--names", "a " + name];
                break;
        }

        var run = await CliRunner.RunAsync(redactor, ["morph", .. args]);

        run.ExitCode.Should().NotBe(ExitCodes.Success, run.Err);
        run.Err.Should().StartWith("error: ");
        // The quote holds the cut ("..."), so the name was long enough, and the folder shows as its token.
        run.Err.Should().Contain("...").And.Contain(redactor.Redact(profile));
        run.Err.Should().NotContain(FolderName[..6]);
    }
}
