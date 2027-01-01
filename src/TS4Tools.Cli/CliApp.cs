// Command dispatcher for the ts4tools CLI. No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only;
// each command documents the legacy code its behaviour follows.

using TS4Tools.Cli.Commands;
using TS4Tools.FileTable;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli;

/// <summary>Output streams, the redactor and cancellation shared by the commands.</summary>
/// <param name="Out">Normal output.</param>
/// <param name="Err">
/// Error, warning and progress output. Every line written to it hides the user profile folder (GitHub issue 191).
/// The type is <see cref="RedactingTextWriter"/>, so the compiler makes sure that no code builds a context on a raw
/// writer. Text of an exception is still redacted where it is read (<c>Redactor.Redact(ex.Message)</c>,
/// <c>Redactor.Describe(ex)</c>), because the guard test ErrorTextConventionTests wants the redaction at each such
/// read. Other text is not redacted by the caller.
/// </param>
/// <param name="CancellationToken">Cancels the command.</param>
internal sealed record CliContext(TextWriter Out, RedactingTextWriter Err, CancellationToken CancellationToken)
{
    /// <summary>
    /// Hides the user profile folder in error and warning text, which users paste into issues (GitHub issue 176).
    /// Normal output (file lists, --json of info/list/compare, manifest.json) is not redacted: scripts read it. Use it
    /// for text that does not go to <see cref="Err"/> (the scan reports), and where an exception's text is read.
    /// </summary>
    public PathRedactor Redactor => Err.Redactor;

    /// <summary>
    /// The cache of the tuning that names state machines, which 'asm' uses (GitHub issue 270). The program gives the
    /// cache in the cache folder of the user; the default is <see cref="AsmTuningCache.None"/>, which holds and
    /// stores nothing, so that a test never reads or writes the cache folder of the user.
    /// </summary>
    public AsmTuningCache TuningCache { get; init; } = AsmTuningCache.None;

    /// <summary>
    /// A sentence for the user about a setting of the cache that the tool ignored
    /// (<see cref="AsmTuningCache.FolderVariableProblem"/>), or null. 'asm' writes it as a warning when it uses the
    /// cache, so that a user who set the variable does not think that the cache is in that folder.
    /// </summary>
    public string? TuningCacheProblem { get; init; }

    /// <summary>
    /// A byte stream for data that is not text, in place of the standard output of the process: <c>extract</c> writes
    /// a resource there when its <c>&lt;file&gt;</c> is the standard output. Null (the program) means the standard
    /// output of the process; a test gives a stream. A writer of it flushes <see cref="Out"/> first and the stream
    /// after, so that text and data keep their order.
    /// </summary>
    public Stream? StandardOutput { get; init; }

    /// <summary>
    /// Test seam: runs with the path of the source package just before <c>unpack --type</c> and <c>pack</c> check that
    /// the source did not change since it was opened, and with the path of each SimData file just before
    /// <c>simdata update</c> checks that the file did not change since it was read. A test writes to the file there.
    /// Null (the program) runs nothing. A field of the context, not a static, because the tests run in parallel.
    /// </summary>
    public Action<string>? BeforeSourceCheck { get; init; }

    /// <summary>
    /// Test seam: runs with the source of each SimData after <c>simdata update</c> computed its result, before any
    /// write. A test cancels the run there. Null (the program) runs nothing.
    /// </summary>
    public Action<string>? AfterSimDataRead { get; init; }

    /// <summary>
    /// Test seam: runs with the path of the output when <c>morph</c> has written all of it under its temporary name,
    /// just before the rename to the output. A test throws or cancels the run there, when the temporary file exists.
    /// Null (the program) runs nothing. A field of the context, not a static, because the tests run in parallel.
    /// </summary>
    public Action<string>? BeforeOutputRename { get; init; }

    /// <summary>
    /// Test seam: finds the game install in place of <see cref="GameInstallLocator.Find()"/> for 'blender' and
    /// 'morph'. Null (the program) uses the locator. A field of the context, not a static, because the tests run in
    /// parallel.
    /// </summary>
    public Func<GameInstall?>? FindGame { get; init; }

    /// <summary>
    /// Writes a <c>warning: </c> line. The message can hold a path or a name from a file or the command line, so each
    /// control or format character of it is written as an escape (<see cref="OneLine"/>).
    /// </summary>
    public void Warn(string message) => Err.WriteLine("warning: " + OneLine(message));

    /// <summary>Writes an <c>error: </c> line for a command that reports an error and goes on, or ends with its own
    /// exit code, with the escapes of <see cref="Warn"/>. An exception that ends a command gets its line in
    /// <c>CliApp</c>, with the same escapes.</summary>
    public void Error(string message) => Err.WriteLine("error: " + OneLine(message));

    /// <summary>Writes a <c>note: </c> line, with the escapes of <see cref="Warn"/>.</summary>
    public void Note(string message) => Err.WriteLine("note: " + OneLine(message));

    /// <summary>
    /// The text of an <c>error:</c>, <c>warning:</c> or <c>note:</c> line: each control character (a line end, ESC),
    /// format character (U+202E, U+200B) and lone surrogate is written as an escape (<see cref="MessageText.Printable"/>),
    /// so that a text from a file or the command line cannot start a line that looks like another message or send a
    /// sequence to the terminal. Two format characters stay as they are: U+200C and U+200D (the zero width non-joiner
    /// and joiner), which cannot turn text around, start a line or drive a terminal, and which a file name can hold (an
    /// emoji sequence, Persian text), so that the name shows as it is on disk. A backslash stays as it is, because it
    /// is the separator of a Windows path. A name that
    /// a message quotes is escaped where it goes into the message, backslash included
    /// (<c>MessageText.Printable(name)</c>), so that the two characters <c>\n</c> of a name differ from a line end;
    /// that text has no character left that this method changes, so no text is escaped twice. Text with no such
    /// character comes back as the same string.
    /// </summary>
    public static string OneLine(string message) =>
        MessageText.Printable(message, escapeBackslash: false, keepJoiners: true);
}

/// <summary>Entry point logic: parses the command name, dispatches and maps errors to exit codes.</summary>
internal static class CliApp
{
    /// <summary>
    /// The text of the warning for a run whose <see cref="PathRedactor.Default"/> lost part of its work (GitHub issue
    /// 218), or null when it lost none. The text holds no folder name, because the output can show it. The caller adds
    /// the <c>warning: </c> prefix. No legacy equivalent (s4pe has no CLI).
    /// </summary>
    internal static string? RedactorFallbackWarning(PathRedactorFallback fallback) => (fallback switch
    {
        PathRedactorFallback.HidesNothing =>
            "this run does not hide the user profile folder in its output, because the tool could not build its list of folders. "
            + "Remove the account name by hand before you paste output into an issue.",
        PathRedactorFallback.ProfileOnly =>
            "this run hides the user profile folder in its output, but not its other forms, such as a Documents folder outside the profile or a Windows short name like JOHNSM~1. "
            + "Look for the account name before you paste output into an issue.",
        PathRedactorFallback.None => null,
        // A level without its own text still warns.
        _ =>
            "this run can show the user profile folder in its output, because the tool cannot build its full list of folders. "
            + "Look for the account name before you paste output into an issue.",
    }) is { } text ? text + ReportThisWarning : null;

    private const string ReportThisWarning =
        " Report this warning in an issue of the project, because it shows a defect in the tool.";

    /// <summary>
    /// Writes the <c>warning: </c> line of <see cref="RedactorFallbackWarning"/> to <paramref name="stderr"/> when the
    /// level has a text. A closed stderr does not stop the tool.
    /// </summary>
    internal static void WriteRedactorFallbackWarning(TextWriter stderr, PathRedactorFallback fallback)
    {
        ArgumentNullException.ThrowIfNull(stderr);
        var text = RedactorFallbackWarning(fallback);
        if (text is null) return;
        try
        {
            stderr.WriteLine("warning: " + text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // stderr is gone: nowhere left to report it. The stderr of the tool ignores a failed write already
            // (ForgivingErrorStream in Program.cs); this catch is for a writer that a caller gives.
        }
    }

    private delegate Task<int> CommandHandler(ParsedArgs args, CliContext context);

    private static readonly (CommandSpec Spec, CommandHandler Handler)[] Commands =
    [
        (InfoCommand.Spec, InfoCommand.RunAsync),
        (ListCommand.Spec, ListCommand.RunAsync),
        (UnpackCommand.Spec, UnpackCommand.RunAsync),
        (PackCommand.Spec, PackCommand.RunAsync),
        (CompareCommand.Spec, CompareCommand.RunAsync),
        (ScanCommand.Spec, ScanCommand.RunAsync),
        (ResourceCommands.ExtractSpec, ResourceCommands.ExtractAsync),
        (ResourceCommands.ReplaceSpec, ResourceCommands.ReplaceAsync),
        (HashCommand.Spec, HashCommand.RunAsync),
        (AsmCommand.Spec, AsmCommand.RunAsync),
        (SimDataCommand.Spec, SimDataCommand.RunAsync),
        (BlenderCommand.Spec, BlenderCommand.RunAsync),
        (MorphCommand.Spec, MorphCommand.RunAsync),
    ];

    /// <summary>The specs of the command table, in its order (for tests that run every command).</summary>
    internal static IEnumerable<CommandSpec> CommandSpecs => Commands.Select(c => c.Spec);

    /// <summary>
    /// Runs a command; <paramref name="redactor"/> hides folders in every line on <paramref name="stderr"/> and in the
    /// scan output. The tool passes <see cref="PathRedactor.Default"/>, the redactor for the user that runs it.
    /// <paramref name="stdout"/> gets the normal output as it is. <paramref name="tuningCache"/> is the cache of
    /// 'asm' (<see cref="CliContext.TuningCache"/>); without it the run has no cache.
    /// <paramref name="tuningCacheProblem"/> is <see cref="CliContext.TuningCacheProblem"/>.
    /// </summary>
    public static Task<int> RunAsync(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr,
        PathRedactor redactor, AsmTuningCache? tuningCache = null, string? tuningCacheProblem = null,
        CancellationToken cancellationToken = default) =>
        RunAsync(args, stdout, stderr, redactor, tuningCache, tuningCacheProblem, null, cancellationToken);

    /// <summary>
    /// <see cref="RunAsync(IReadOnlyList{string}, TextWriter, TextWriter, PathRedactor, AsmTuningCache?, string?, CancellationToken)"/>
    /// with <paramref name="standardOutput"/> as <see cref="CliContext.StandardOutput"/>: a test gives a stream that
    /// takes the bytes that a command writes to its standard output.
    /// </summary>
    internal static async Task<int> RunAsync(IReadOnlyList<string> args, TextWriter stdout, TextWriter stderr,
        PathRedactor redactor, AsmTuningCache? tuningCache, string? tuningCacheProblem, Stream? standardOutput,
        CancellationToken cancellationToken, Action<string>? beforeSourceCheck = null, Action<string>? afterSimDataRead = null)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        var context = CreateContext(stdout, stderr, redactor, cancellationToken) with
        {
            TuningCache = tuningCache ?? AsmTuningCache.None,
            TuningCacheProblem = tuningCacheProblem,
            StandardOutput = standardOutput,
            BeforeSourceCheck = beforeSourceCheck,
            AfterSimDataRead = afterSimDataRead,
        };
        return await RunAsync(args, context).ConfigureAwait(false);
    }

    /// <summary>Runs a command in a context that the caller made (<see cref="CreateContext"/>): a test gives the seams
    /// of the context there, for example <see cref="CliContext.FindGame"/>.</summary>
    internal static async Task<int> RunAsync(IReadOnlyList<string> args, CliContext context)
    {
        try
        {
            return await DispatchAsync(args, context).ConfigureAwait(false);
        }
        finally
        {
            // A partial line (text without a terminator) must not stay in the buffer when the command ends. The stderr
            // of the tool ignores a failed write (ForgivingErrorStream in Program.cs).
            context.Err.Flush();
        }
    }

    /// <summary>
    /// The context of a run: <see cref="CliContext.Err"/> is <paramref name="stderr"/> behind a
    /// <see cref="RedactingTextWriter"/> with <paramref name="redactor"/>. A <paramref name="stderr"/> that is already
    /// such a writer with the same redactor (the one that Program makes) is used as it is. The writer does not own
    /// <paramref name="stderr"/>: tests read their writer after the run.
    /// </summary>
    internal static CliContext CreateContext(TextWriter stdout, TextWriter stderr, PathRedactor redactor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stderr);
        var err = stderr is RedactingTextWriter r && ReferenceEquals(r.Redactor, redactor)
            ? r
            : new RedactingTextWriter(stderr, redactor, ownsInner: false);
        return new CliContext(stdout, err, cancellationToken);
    }

    private static async Task<int> DispatchAsync(IReadOnlyList<string> args, CliContext context)
    {
        var (stdout, stderr, cancellationToken) = context;
        var redactor = context.Redactor;
        if (args.Count == 0)
        {
            stderr.Write(GeneralHelp());
            return ExitCodes.Usage;
        }

        string name = args[0];
        if (name is "-h" or "--help" or "help")
        {
            if (name == "help" && args.Count > 1)
            {
                var target = Find(args[1]);
                if (target is null)
                    return UsageError(stderr, $"unknown command '{args[1]}'");
                stdout.Write(CommandHelp(target.Value.Spec));
                return ExitCodes.Success;
            }
            stdout.Write(GeneralHelp());
            return ExitCodes.Success;
        }
        if (name == "--version")
        {
            stdout.WriteLine("ts4tools " + (typeof(CliApp).Assembly.GetName().Version?.ToString() ?? "0.0.0"));
            return ExitCodes.Success;
        }

        var command = Find(name);
        if (command is null)
            return UsageError(stderr, $"unknown command '{name}'");

        var (spec, handler) = command.Value;
        try
        {
            var parsed = ParsedArgs.Parse(spec, args.Skip(1).ToList());
            if (parsed.HelpRequested)
            {
                stdout.Write(CommandHelp(spec));
                return ExitCodes.Success;
            }
            return await handler(parsed, context).ConfigureAwait(false);
        }
        catch (UsageException ex)
        {
            return UsageError(stderr, redactor.Redact(ex.Message), ex.MoreLines);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The terminal that cancelled the run by its close can be gone: the stderr of the tool ignores the failed
            // write (ForgivingErrorStream in Program.cs), so this line cannot end the tool with a crash report.
            stderr.WriteLine("error: cancelled");
            return ExitCodes.Failure;
        }
        catch (Exception ex) when (ex is CliException or IOException or UnauthorizedAccessException
                                       or PackageFormatException or ResourceFormatException)
        {
            stderr.WriteLine("error: " + CliContext.OneLine(redactor.Redact(ex.Message)));
            return ExitCodes.Failure;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Anything else (e.g. from a wrapper on malformed data) still honours the documented exit codes.
            stderr.WriteLine("error: " + CliContext.OneLine(redactor.Describe(ex)));
            return ExitCodes.Failure;
        }
    }

    private static (CommandSpec Spec, CommandHandler Handler)? Find(string name)
    {
        foreach (var c in Commands)
            if (c.Spec.Name == name)
                return c;
        return null;
    }

    /// <summary>
    /// Writes a usage error to <paramref name="stderr"/>, the redacting writer of the run. The message often repeats an
    /// argument as typed, and that can be a path below the profile (a package dragged onto the executable is the
    /// command name): the writer hides it. <paramref name="moreLines"/> are the lines of the tool that follow the
    /// message (the second line of a usage synopsis of two lines): each one gets a line of its own, so that the line
    /// end between them is not escaped as the line end of a text of the command line is.
    /// </summary>
    private static int UsageError(RedactingTextWriter stderr, string message, IReadOnlyList<string>? moreLines = null)
    {
        stderr.WriteLine("error: " + CliContext.OneLine(message));
        foreach (var line in moreLines ?? [])
            stderr.WriteLine(CliContext.OneLine(line));
        stderr.WriteLine("Run 'ts4tools --help' for usage.");
        return ExitCodes.Usage;
    }

    public static string GeneralHelp()
    {
        var sb = new StringBuilder();
        sb.AppendLine("ts4tools - headless Sims 4 .package tool (TS4Tools)");
        sb.AppendLine();
        sb.AppendLine("Usage: ts4tools <command> [arguments] [options]");
        sb.AppendLine("       ts4tools <command> --help");
        sb.AppendLine();
        sb.AppendLine("Commands:");
        foreach (var (spec, _) in Commands)
            sb.Append("  ").Append(spec.Name.PadRight(9)).Append(' ').AppendLine(spec.Summary);
        sb.AppendLine();
        sb.AppendLine("Resource keys are written TTTTTTTT:GGGGGGGG:IIIIIIIIIIIIIIII (hex); 0xT-0xG-0xI and");
        sb.AppendLine("'T:0x.. G:0x.. I:0x..' are also accepted.");
        sb.AppendLine();
        sb.AppendLine("Exit codes: 0 success, 1 failure (or issues found by scan/compare), 2 usage error.");
        return sb.ToString();
    }

    public static string CommandHelp(CommandSpec spec)
    {
        var sb = new StringBuilder();
        sb.Append("Usage: ").AppendLine(spec.Usage);
        sb.AppendLine();
        sb.AppendLine(spec.Summary);
        if (!string.IsNullOrEmpty(spec.Help))
        {
            sb.AppendLine();
            sb.Append(spec.Help.TrimEnd()).AppendLine();
        }
        return sb.ToString();
    }
}
