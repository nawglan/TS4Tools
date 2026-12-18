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
    /// Lines that the test flags but that show no exception text as it is: file (from the repo root, with <c>/</c>),
    /// the whole line (trimmed, without a trailing comment), how many times that line is in the file, and the reason.
    /// Each entry must match exactly that many lines: a new line with the same text is not allowed by accident.
    /// </summary>
    private static readonly (string File, string Line, int Count, string Reason)[] AllowList =
    [
        ("src/TS4Tools.UI/ViewModels/Editors/TextEditorViewModel.cs",
            "PrettyPrintUnavailableReason = $\"Not pretty-printed: {problem.Message}.\";", 1,
            "XmlLayoutProblem text, not exception text; XmlLayout redacts the XmlException message that it holds"),
        ("src/TS4Tools.UI/ViewModels/Editors/TextEditorViewModel.cs",
            "? $\"This edit cannot be written back in single-line form: {problem.Message}. \"", 1,
            "XmlLayoutProblem text, not exception text; XmlLayout redacts the XmlException message that it holds"),
        ("src/TS4Tools.UI/Services/ResourceViewerFactory.cs",
            "notLaidOut = XmlLayout.TryPrettyPrint(xml, out shown, out var problem) ? null : problem.Message;", 1,
            "XmlLayoutProblem text, not exception text; XmlLayout redacts the XmlException message that it holds"),
        ("src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.cs",
            "problems.Add(new AsmProblemViewModel(issue.Severity, issue.Rule, issue.Message, issue.States));", 1,
            "AsmIssue text of the state machine checker, built from names in the document, not exception text"),
        ("src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.cs",
            "toolTip.Append('\\n').Append(problem.Severity.ToString().ToLowerInvariant()).Append(' ').Append(problem.Rule).Append(\": \").Append(problem.Message);", 1,
            "AsmProblemViewModel text of the state machine checker, not exception text"),
        ("src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.Editing.cs",
            "StatusText = outcome.Message;", 1,
            "AsmEditOutcome text: the status text of an edit, or the refusal that AsmEditSession redacts with ErrorText.Of"),
        ("src/TS4Tools.UI/ViewModels/Editors/AsmViewer/AsmViewerViewModel.Editing.cs",
            "await Dialogs.ShowMessageAsync(outcome.Message);", 1,
            "AsmEditOutcome text of a refused edit, which AsmEditSession redacts with ErrorText.Of"),
        ("src/TS4Tools.Cli/Scan/ScanOutput.cs", "o.WriteLine($\"  {f.Package}: {f.Message}\");", 1,
            "FailedPackage.Message, which ScanEngine builds with the redactor"),
        ("src/TS4Tools.Cli/Scan/ScanOutput.cs", "w.WriteString(\"message\", f.Message);", 1,
            "FailedPackage.Message, which ScanEngine builds with the redactor"),
        ("src/TS4Tools.Cli/Scan/ScanOutput.cs",
            "sb.AppendLine(CultureInfo.InvariantCulture, $\"- `{Md(f.Package)}`: {MdText(f.Message)}\");", 1,
            "FailedPackage.Message, which ScanEngine builds with the redactor"),
        ("src/TS4Tools.Cli/Manifest.cs", "throw new CliException($\"{path}: invalid manifest JSON: {ex.Message}\");", 1,
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
        ("src/TS4Tools.Cli/Commands/ResourceCommands.cs",
            "throw new CliException($\"{path}: not a valid package: {ex.Message}\");", 1,
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
        ("src/TS4Tools.Cli/Commands/PackCommand.cs", "throw new CliException($\"{file}: {ex.Message}\");", 1,
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
        ("src/TS4Tools.Cli/Commands/InfoCommand.cs",
            "throw new CliException($\"{path}: not a valid package: {ex.Message}\");", 1,
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
        ("src/TS4Tools.Cli/Commands/InfoCommand.cs",
            "throw new CliException($\"{source}: not a valid package: {ex.Message}\");", 1,
            "wrapped in a CliException; CliApp redacts its whole message with context.Redactor"),
    ];

    /// <summary>A read of the text of an exception: its message or its stack trace.</summary>
    [GeneratedRegex(@"\.(?:Message|StackTrace)\b")]
    private static partial Regex TextAccess();

    /// <summary>
    /// <c>Redact(x.Message)</c> or <c>Redact(x.StackTrace)</c> on a known redactor: the text is redacted where it is
    /// read. Any other method named <c>Redact</c> (for example <c>PathRedactor.None.Redact</c>) does not count.
    /// </summary>
    [GeneratedRegex(@"(?<![\w.])(?:ErrorText|redactor|Redactor|context\.Redactor|PathRedactor\.Default)\.Redact\(\s*[\w?.]+\.(?:Message|StackTrace)\s*\)")]
    private static partial Regex RedactedText();

    [GeneratedRegex(@"\bcatch\s*\(\s*[\w.<>]+\s+(\w+)\s*\)")]
    private static partial Regex CatchVariable();

    /// <summary>A parameter, local or pattern variable of a type whose name ends in <c>Exception</c>: <c>IOException? error =</c>.</summary>
    [GeneratedRegex(@"\b\w*Exception\??\s+(\w+)\s*[,)=;]")]
    private static partial Regex ExceptionVariable();

    /// <summary>A call that writes its arguments as text; <c>CrashLog.Write</c> redacts its exception itself.</summary>
    [GeneratedRegex(@"(?:(?<!CrashLog)\.(?:Append|AppendLine|Write|WriteLine|WriteAsync|WriteLineAsync|Trace\w*)|\b[Ss]tring\.Format)\(")]
    private static partial Regex TextSinkCall();

    /// <summary>An exception that is the member of another object: <c>e.Exception</c>, <c>task.Exception</c>, <c>ex.InnerException</c>.</summary>
    private const string ExceptionMember = @"(?:\w+\??\.)+(?:Inner)?Exception";

    [Fact]
    public void UiAndCli_ShowExceptionTextOnlyThroughTheRedactor()
    {
        var root = FindSourceRoot();

        var violations = new List<string>();
        var allowUsed = new int[AllowList.Length];
        int scanned = 0;
        foreach (var (project, fix) in new[] { ("src/TS4Tools.UI", UiFix), ("src/TS4Tools.Cli", CliFix) })
        {
            foreach (var file in SourceFiles(Path.Combine(root, project)))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (HelperFiles.Contains(relative)) continue;
                scanned++;
                var lines = File.ReadAllLines(file);
                var exceptionNames = ExceptionNames(lines.Select(Code));
                for (int i = 0; i < lines.Length; i++)
                {
                    var code = Code(lines[i]).Trim();
                    if (code.Length == 0) continue;
                    var problem = Problem(code, exceptionNames);
                    if (problem is null) continue;
                    int allowed = Array.FindIndex(AllowList, a => a.File == relative && a.Line == code);
                    if (allowed >= 0 && allowUsed[allowed] < AllowList[allowed].Count)
                    {
                        allowUsed[allowed]++;
                        continue;
                    }
                    violations.Add($"{relative}:{i + 1}: {problem}; {fix}: {code}");
                }
            }
        }

        scanned.Should().BeGreaterThan(100, "the test must read the UI and CLI sources");
        violations.Should().BeEmpty(
            "exception text can hold the user's profile path (GitHub issue 176); route it through the redactor, " +
            "or add an entry with a reason to AllowList in this test when the text is not exception text");
        AllowList.Where((a, i) => allowUsed[i] != a.Count).Select(a => $"{a.File}: {a.Line}").Should().BeEmpty(
            "an AllowList entry must match as many lines as its count; remove or correct an entry that matches fewer");
    }

    [Theory]
    // .Message and .StackTrace reads
    [InlineData("StatusMessage = $\"Error: {ex.Message}\";", true)]
    [InlineData("x = ex.InnerException?.Message ?? ex.Message;", true)]
    [InlineData("sb.Append(inner.StackTrace);", true)]
    [InlineData("var t = PathRedactor.None.Redact(ex.Message);", true)]
    [InlineData("var t = Scrub.Redact(ex.Message);", true)]
    [InlineData("StatusMessage = $\"Error: {ErrorText.Of(ex)}\";", false)]
    [InlineData("stderr.WriteLine(\"error: \" + redactor.Redact(ex.Message));", false)]
    [InlineData("stderr.WriteLine(\"error: \" + context.Redactor.Redact(ex.Message));", false)]
    [InlineData("var t = PathRedactor.Default.Redact(ex.Message);", false)]
    [InlineData("sb.Append(ErrorText.Redact(inner.StackTrace));", false)]
    // a catch variable, formatted or turned into text
    [InlineData("Debug.WriteLine($\"failed: {ex}\");", true)]
    [InlineData("Debug.WriteLine($\"failed: {ex:G}\");", true)]
    [InlineData("Debug.WriteLine($\"failed: {ex,-10}\");", true)]
    [InlineData("var s = ex.ToString();", true)]
    [InlineData("var s = \"failed: \" + ex;", true)]
    [InlineData("var s = ex + \" failed\";", true)]
    // an exception that is not a catch variable
    [InlineData("Trace.TraceError(\"Unhandled exception: {0}\", e.Exception);", true)]
    [InlineData("Debug.WriteLine($\"unobserved: {task.Exception}\");", true)]
    [InlineData("sb.AppendLine(error);", true)]
    [InlineData("Console.Error.WriteLine(error);", true)]
    [InlineData("var s = string.Format(\"{0}\", error);", true)]
    [InlineData("var s = $\"failed: {error,-10:G}\";", true)]
    [InlineData("var s = \"failed: \" + ex.InnerException;", true)]
    [InlineData("Trace.TraceError(\"Unhandled exception: {0}\", ErrorText.Full(e.Exception));", false)]
    [InlineData("CrashLog.Write(\"Dispatcher.UnhandledException\", e.Exception, terminating: false);", false)]
    [InlineData("ReportError(e.Exception);", false)]
    [InlineData("var name = error.GetType().Name + \": \" + ErrorText.Of(error);", false)]
    [InlineData("sb.Append(errorCount);", false)]
    // not code, or not exception text
    [InlineData("StatusMessage = \"Saved\"; // ex.Message", false)]
    [InlineData("await MessageBox.ShowAsync(this, text);", false)]
    [InlineData("var n = count.ToString();", false)]
    public void Problem_FindsDirectReadsOfExceptionText(string line, bool found)
    {
        var names = new HashSet<string>(StringComparer.Ordinal) { "ex", "error" };
        (Problem(Code(line).Trim(), names) is not null).Should().Be(found);
    }

    [Theory]
    [InlineData("catch (IOException ex)", "ex")]
    [InlineData("private void OnSaveFailed(object? sender, Exception e) =>", "e")]
    [InlineData("IOException? stdoutError = null;", "stdoutError")]
    [InlineData("if (x is InvalidDataException bad)", "bad")]
    [InlineData("catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)", "ex")]
    public void ExceptionNames_FindsCatchVariablesParametersAndLocals(string line, string name) =>
        ExceptionNames([line]).Should().Equal(name);

    /// <summary>The names of catch variables, and of parameters and locals of an exception type, in a file.</summary>
    private static HashSet<string> ExceptionNames(IEnumerable<string> codeLines)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var code in codeLines)
        {
            foreach (Match m in CatchVariable().Matches(code)) names.Add(m.Groups[1].Value);
            foreach (Match m in ExceptionVariable().Matches(code)) names.Add(m.Groups[1].Value);
        }
        return names;
    }

    /// <summary>What is wrong with a line of code, or null.</summary>
    private static string? Problem(string code, IReadOnlySet<string> exceptionNames)
    {
        if (TextAccess().IsMatch(RedactedText().Replace(code, "Redact(_)")))
            return "reads .Message or .StackTrace";

        var expressions = exceptionNames.Select(Regex.Escape).Append(ExceptionMember).ToList();
        foreach (var e in expressions)
        {
            // {ex}, {ex:G}, {ex,-10}, {ex,-10:G}
            if (Regex.IsMatch(code, $@"\{{\s*{e}\s*(,[^}}:]*)?(:[^}}]*)?\}}"))
                return "formats an exception (its ToString holds the message and the stack trace)";
            if (Regex.IsMatch(code, $@"(?<![\w.]){e}\s*\.ToString\(\s*\)"))
                return "calls ToString on an exception";
            if (Regex.IsMatch(code, $@"""\s*\+\s*{e}(?![\w.?(\[])") || Regex.IsMatch(code, $@"(?<![\w.]){e}\s*\+\s*\$?@?"""))
                return "concatenates an exception with text";
        }

        foreach (Match call in TextSinkCall().Matches(code))
        {
            foreach (var argument in Arguments(code, call.Index + call.Length))
            {
                if (expressions.Any(e => Regex.IsMatch(argument, $@"^{e}!?$")))
                    return "passes an exception to a call that writes it as text";
            }
        }
        return null;
    }

    /// <summary>The top-level arguments of the call whose argument list starts at <paramref name="start"/>, trimmed.</summary>
    private static List<string> Arguments(string code, int start)
    {
        var arguments = new List<string>();
        int depth = 0, from = start;
        bool inString = false;
        for (int i = start; i < code.Length; i++)
        {
            char c = code[i];
            if (c == '"' && (i == 0 || code[i - 1] != '\\')) inString = !inString;
            if (inString) continue;
            if (c is '(' or '[' or '{') depth++;
            else if (c is ')' or ']' or '}')
            {
                if (depth == 0)
                {
                    arguments.Add(code[from..i].Trim());
                    break;
                }
                depth--;
            }
            else if (c == ',' && depth == 0)
            {
                arguments.Add(code[from..i].Trim());
                from = i + 1;
            }
        }
        return arguments;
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

    /// <summary>
    /// The folder above the test binaries that holds the sources this test reads. Tests always run from a checkout
    /// (CI and the release workflow run <c>dotnet test</c> in one), so a missing folder fails the test: a skip would
    /// turn the privacy check off without anything turning red.
    /// </summary>
    private static string FindSourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "TS4Tools.UI"))
                && Directory.Exists(Path.Combine(dir.FullName, "src", "TS4Tools.Cli")))
                return dir.FullName;
        }
        Assert.Fail($"no folder above {AppContext.BaseDirectory} holds src/TS4Tools.UI and src/TS4Tools.Cli; " +
            "this test reads those sources and must run from a checkout");
        return string.Empty;
    }
}
