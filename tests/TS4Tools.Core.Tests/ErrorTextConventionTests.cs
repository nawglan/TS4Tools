using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// The UI and the CLI never show the text of an exception as it is: .NET puts full paths, with the account name, into
/// the messages of file exceptions, and users paste error text into issues (GitHub issue 176). This test reads the
/// source of both projects and fails on a line that reads an exception's text directly. No legacy equivalent: s4pe
/// shows exception text as it is.
/// </summary>
public partial class ErrorTextConventionTests
{
    private const string UiFix = "use ErrorText.Of(ex) (or ErrorText.Redact(text), ErrorText.Full(ex) for a log)";
    private const string CliFix = "use context.Redactor (PathRedactor.RedactMessage/Describe/Redact)";

    /// <summary>The files that are the helpers themselves.</summary>
    private static readonly string[] HelperFiles = ["src/TS4Tools.UI/ErrorText.cs"];

    /// <summary>
    /// Uses of <c>.Message</c> that are not exception text, or that never reach a user as they are: file (from the repo
    /// root, with <c>/</c>), a fragment of the line, and the reason. Each entry must still match a line.
    /// </summary>
    private static readonly (string File, string Fragment, string Reason)[] AllowList =
    [
        ("src/TS4Tools.UI/ViewModels/Editors/TextEditorViewModel.cs", "problem.Message",
            "XmlLayoutProblem text, not exception text; XmlLayout redacts the XmlException message that it holds"),
        ("src/TS4Tools.UI/Services/ResourceViewerFactory.cs", "problem.Message",
            "XmlLayoutProblem text, not exception text; XmlLayout redacts the XmlException message that it holds"),
        ("src/TS4Tools.Cli/Scan/ScanOutput.cs", "f.Message",
            "FailedPackage.Message, which ScanEngine builds with the redactor"),
        ("src/TS4Tools.Cli/Manifest.cs", "invalid manifest JSON: {ex.Message}",
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
        ("src/TS4Tools.Cli/Commands/ResourceCommands.cs", "not a valid package: {ex.Message}",
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
        ("src/TS4Tools.Cli/Commands/InfoCommand.cs", "not a valid package: {ex.Message}",
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
    ];

    [GeneratedRegex(@"\.Message\b")]
    private static partial Regex MessageAccess();

    /// <summary><c>Redact(x.Message)</c>: the text is redacted where it is read.</summary>
    [GeneratedRegex(@"\bRedact\(\s*[\w?.]+\.Message\s*\)")]
    private static partial Regex RedactedMessage();

    [GeneratedRegex(@"\bcatch\s*\(\s*[\w.<>]+\s+(\w+)\s*\)")]
    private static partial Regex CatchVariable();

    [Fact]
    public void UiAndCli_ShowExceptionTextOnlyThroughTheRedactor()
    {
        var root = FindRepoRoot();
        Assert.SkipUnless(Directory.Exists(Path.Combine(root, "src", "TS4Tools.UI")), "source tree not available");

        var violations = new List<string>();
        var allowUsed = new bool[AllowList.Length];
        int scanned = 0;
        foreach (var (project, fix) in new[] { ("src/TS4Tools.UI", UiFix), ("src/TS4Tools.Cli", CliFix) })
        {
            foreach (var file in SourceFiles(Path.Combine(root, project)))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (HelperFiles.Contains(relative)) continue;
                scanned++;
                var lines = File.ReadAllLines(file);
                var catchVariables = lines
                    .SelectMany(l => CatchVariable().Matches(l).Select(m => m.Groups[1].Value))
                    .ToHashSet(StringComparer.Ordinal);
                for (int i = 0; i < lines.Length; i++)
                {
                    var code = Code(lines[i]);
                    if (code.Length == 0) continue;
                    var problem = Problem(code, catchVariables);
                    if (problem is null) continue;
                    int allowed = Array.FindIndex(AllowList, a => a.File == relative && code.Contains(a.Fragment, StringComparison.Ordinal));
                    if (allowed >= 0)
                    {
                        allowUsed[allowed] = true;
                        continue;
                    }
                    violations.Add($"{relative}:{i + 1}: {problem}; {fix}: {lines[i].Trim()}");
                }
            }
        }

        scanned.Should().BeGreaterThan(100, "the test must read the UI and CLI sources");
        violations.Should().BeEmpty(
            "exception text can hold the user's profile path (GitHub issue 176); route it through the redactor, " +
            "or add an entry with a reason to AllowList in this test when the text is not exception text");
        AllowList.Where((_, i) => !allowUsed[i]).Select(a => $"{a.File}: {a.Fragment}").Should().BeEmpty(
            "an AllowList entry that matches no line must be removed");
    }

    [Theory]
    [InlineData("StatusMessage = $\"Error: {ex.Message}\";", true)]
    [InlineData("x = ex.InnerException?.Message ?? ex.Message;", true)]
    [InlineData("Debug.WriteLine($\"failed: {ex}\");", true)]
    [InlineData("var s = ex.ToString();", true)]
    [InlineData("StatusMessage = $\"Error: {ErrorText.Of(ex)}\";", false)]
    [InlineData("stderr.WriteLine(\"error: \" + redactor.Redact(ex.Message));", false)]
    [InlineData("StatusMessage = \"Saved\"; // ex.Message", false)]
    [InlineData("await MessageBox.ShowAsync(this, text);", false)]
    [InlineData("var n = count.ToString();", false)]
    public void Problem_FindsDirectReadsOfExceptionText(string line, bool found)
    {
        (Problem(Code(line), new HashSet<string>(StringComparer.Ordinal) { "ex" }) is not null).Should().Be(found);
    }

    /// <summary>What is wrong with a line of code, or null.</summary>
    private static string? Problem(string code, IReadOnlySet<string> catchVariables)
    {
        if (MessageAccess().IsMatch(RedactedMessage().Replace(code, "Redact(_)")))
            return "reads .Message";
        foreach (var name in catchVariables)
        {
            var escaped = Regex.Escape(name);
            if (Regex.IsMatch(code, $@"\b{escaped}\.ToString\(\s*\)") || Regex.IsMatch(code, $@"\{{{escaped}(:[^}}]*)?\}}"))
                return $"formats the caught exception '{name}' with ToString";
        }
        return null;
    }

    /// <summary>The line without a <c>//</c> comment (a line that is a comment gives an empty string).</summary>
    private static string Code(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith('*'))
            return string.Empty;
        // A trailing comment: cut at " //" outside a string; a URL in a string ("https://") has no space before it.
        int comment = line.IndexOf(" //", StringComparison.Ordinal);
        return comment >= 0 && line.AsSpan(0, comment).Count('"') % 2 == 0 ? line[..comment] : line;
    }

    private static IEnumerable<string> SourceFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(folder, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => part is "bin" or "obj"))
            .Order(StringComparer.Ordinal);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? AppContext.BaseDirectory;
    }
}
