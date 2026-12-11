// Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container that the Blender
// exchange carries). This file runs the embedded script Scripts/ts4tools_blender.py inside Blender.

namespace TS4Tools.Blender;

/// <summary>Runs the TS4Tools script (<c>Scripts/ts4tools_blender.py</c>) in a Blender install, in the background.</summary>
public sealed class BlenderRunner(BlenderInstall install)
{
    /// <summary>The seconds of <see cref="DefaultTimeout"/>. A constant, so that a text that names the limit (the help
    /// of the command) does not depend on the order in which static fields get their values. Not public: a constant
    /// is copied into the code that reads it, and the command is in the same build.</summary>
    internal const int DefaultTimeoutSeconds = 600;

    /// <summary>The time limit of a run when the caller has no other.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(DefaultTimeoutSeconds);

    private const string ScriptResource = "TS4Tools.Blender.Scripts.ts4tools_blender.py";
    private const string ScriptFileName = "ts4tools_blender.py";
    private const string ErrorPrefix = "TS4TOOLS-ERROR: ";
    private const int LinesOnFailure = 20;

    private readonly BlenderInstall _install = install ?? throw new ArgumentNullException(nameof(install));

    /// <summary>
    /// Runs <c>&lt;blender&gt; --background --factory-startup --disable-autoexec --python-exit-code 1 [blendFile]
    /// --python &lt;temp&gt;/ts4tools_blender.py -- &lt;mode&gt; &lt;scriptArgs...&gt;</c> and returns its output (stdout
    /// and stderr, one line per <c>\n</c>). The first two options keep the user's Blender settings and add-ons out of
    /// the run; <c>--disable-autoexec</c> stops scripts that a <c>.blend</c> carries. Not public: the modes are names
    /// inside the script, and <see cref="BlenderClipExchange"/> is the entry point for a caller.
    /// </summary>
    /// <exception cref="BlenderScriptException">Blender exited with a code other than 0, or did not finish within
    /// <paramref name="timeout"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled; Blender is
    /// stopped.</exception>
    internal async Task<string> RunAsync(string mode, string? blendFile, IReadOnlyList<string> scriptArgs,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mode);
        ArgumentNullException.ThrowIfNull(scriptArgs);
        if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(timeout), timeout, "The time limit must be positive.");

        var folder = Directory.CreateTempSubdirectory("ts4tools-blender-");
        try
        {
            var script = Path.Combine(folder.FullName, ScriptFileName);
            await WriteScriptAsync(script, cancellationToken).ConfigureAwait(false);

            List<string> arguments =
                ["--background", "--factory-startup", "--disable-autoexec", "--python-exit-code", "1"];
            if (blendFile is not null)
                arguments.Add(blendFile);
            arguments.AddRange(["--python", script, "--", mode, .. scriptArgs]);

            var result = await RunProcessAsync(_install.Path, arguments, timeout, cancellationToken).ConfigureAwait(false);
            if (result.ExitCode is null)
                throw new BlenderScriptException(TimeoutMessage(mode, timeout, result.Lines)) { TimedOut = true };
            if (result.ExitCode != 0)
                throw new BlenderScriptException(FailureMessage(result.Lines, result.ExitCode.Value));
            return string.Join('\n', result.Lines);
        }
        finally
        {
            try
            {
                folder.Delete(recursive: true);
            }
            catch (IOException)
            {
                // Best effort: the folder is in the temporary folder of the system.
            }
            catch (UnauthorizedAccessException)
            {
                // Same.
            }
        }
    }

    /// <summary>
    /// The text of a failure: each line that starts with <c>TS4TOOLS-ERROR: </c> (without the prefix), or, when the
    /// script printed none (for example a Python error), the last <see cref="LinesOnFailure"/> lines of the output.
    /// </summary>
    internal static string FailureMessage(IReadOnlyList<string> lines, int exitCode)
    {
        var errors = lines.Where(l => l.StartsWith(ErrorPrefix, StringComparison.Ordinal))
            .Select(l => l[ErrorPrefix.Length..]).ToList();
        if (errors.Count > 0)
            return string.Join('\n', errors);
        if (lines.Count == 0)
            return $"Blender exited with code {exitCode} and printed nothing.";
        return string.Join('\n', lines.Skip(Math.Max(0, lines.Count - LinesOnFailure)));
    }

    /// <summary>The text of a timeout: one line that says so, then the last <see cref="LinesOnFailure"/> lines that
    /// Blender printed before it was stopped, which show where it was.</summary>
    internal static string TimeoutMessage(string mode, TimeSpan timeout, IReadOnlyList<string> lines)
    {
        string first = string.Create(CultureInfo.InvariantCulture,
            $"Blender did not finish within {timeout.TotalSeconds:0.###} seconds (mode '{mode}') and was stopped.");
        if (lines.Count == 0)
            return first;
        return first + "\n" + string.Join('\n', lines.Skip(Math.Max(0, lines.Count - LinesOnFailure)));
    }

    private static async Task WriteScriptAsync(string path, CancellationToken cancellationToken)
    {
        await using var source = typeof(BlenderRunner).Assembly.GetManifestResourceStream(ScriptResource)
            ?? throw new InvalidOperationException($"The embedded resource {ScriptResource} is missing.");
        await using var target = File.Create(path);
        await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The result of a process run.</summary>
    /// <param name="ExitCode">The exit code, or null when the process did not finish within the time limit.</param>
    /// <param name="Lines">The lines of stdout and stderr, in the order in which they arrived.</param>
    /// <param name="StdoutLines">The lines of stdout only.</param>
    internal sealed record ProcessResult(int? ExitCode, IReadOnlyList<string> Lines, IReadOnlyList<string> StdoutLines);

    /// <summary>
    /// Starts <paramref name="fileName"/> with <paramref name="arguments"/> (no shell: each argument arrives as it is),
    /// reads its output as UTF-8 and waits for its end. On a timeout or a cancel it stops the process and the processes
    /// that it started.
    /// </summary>
    /// <exception cref="Win32Exception">The file cannot be started.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal static async Task<ProcessResult> RunProcessAsync(string fileName, IReadOnlyList<string> arguments,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        // Made before the start, so that nothing that can throw lies between the start and the try below.
        using var timeoutSource = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        process.Start();
        try
        {
            return await WaitForProcessAsync(process, linked.Token, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A failure after the start must not leave Blender running.
            KillTree(process);
            throw;
        }
    }

    private static async Task<ProcessResult> WaitForProcessAsync(Process process, CancellationToken stop,
        CancellationToken cancellationToken)
    {
        // Blender reads nothing from stdin; a closed stdin makes sure that it never waits for input.
        process.StandardInput.Close();

        var lines = new List<string>();
        var stdoutLines = new List<string>();
        var stdout = ReadLinesAsync(process.StandardOutput, lines, stdoutLines);
        var stderr = ReadLinesAsync(process.StandardError, lines, null);

        bool finished;
        try
        {
            await process.WaitForExitAsync(stop).ConfigureAwait(false);
            finished = true;
        }
        catch (OperationCanceledException)
        {
            finished = false;
            KillTree(process);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        lock (lines)
            return new ProcessResult(finished ? process.ExitCode : null, [.. lines], [.. stdoutLines]);
    }

    private static void KillTree(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // The process ended in the meantime.
        }
        catch (Win32Exception)
        {
            // The process cannot be stopped (it is ending); nothing more to do.
        }
    }

    private static async Task ReadLinesAsync(StreamReader reader, List<string> lines, List<string>? ownLines)
    {
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            lock (lines)
            {
                lines.Add(line);
                ownLines?.Add(line);
            }
        }
    }
}
