// ts4tools console entry point. No legacy equivalent (s4pe is GUI-only, legacy_references/Sims4Tools/s4pe/Program.cs).

using TS4Tools.Privacy;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        using var cts = new CancellationTokenSource();
        // 'blender' starts Blender, and only a cancelled run stops that process. So for this command every request
        // to stop cancels the run: Ctrl+C and Ctrl+\ (which both arrive as CancelKeyPress), and SIGTERM and SIGHUP
        // (the 'timeout' and 'kill' commands, a service manager, a terminal that closes). With no handler for the last
        // two, the runtime ends this process at once and Blender goes on with no time limit. The run then ends as a
        // cancelled run: "error: cancelled" and exit code 1. A second request ends the tool at once, also when a step
        // does not look at the cancel request or Blender does not end. SIGKILL cannot be handled.
        // Every other command starts no process and keeps the behavior of the released versions: Ctrl+C and Ctrl+\
        // cancel the run each time, and SIGTERM and SIGHUP end the tool by the signal.
        bool startsAProcess = args.Length > 0 && args[0] == "blender";
        Console.CancelKeyPress += (_, e) => e.Cancel = StopRequests.Handle(cts, endOnSecond: startsAProcess);

        using var runEnded = new ManualResetEventSlim();
        void Stop(PosixSignalContext signal)
        {
            // With endOnSecond, Handle is true for the first request only.
            bool first = StopRequests.Handle(cts, endOnSecond: true);
            signal.Cancel = first;
            // Windows ends the process when the handler of a console close or a shutdown returns, so the handler
            // waits a short time for the run to stop Blender (Windows gives such a handler about 5 seconds). Not
            // tested on Windows.
            if (first && OperatingSystem.IsWindows())
            {
                try
                {
                    runEnded.Wait(TimeSpan.FromSeconds(4));
                }
                catch (ObjectDisposedException)
                {
                    // The run ended.
                }
            }
        }
        // Declared after the source, so they are disposed before it. A handler that already runs can still meet a
        // disposed source; StopRequests expects that.
        using var onTerminate = startsAProcess ? StopRequests.Register(PosixSignal.SIGTERM, Stop) : null;
        using var onHangUp = startsAProcess ? StopRequests.Register(PosixSignal.SIGHUP, Stop) : null;

        // Buffered stdout: list/scan can print hundreds of thousands of lines.
        var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16) { AutoFlush = false };
        // One redactor for all error text of this run (GitHub issue 176). Every line on stderr goes through it (GitHub
        // issue 191); CliApp.RunAsync uses this writer as it is. The writer owns the stream writer and disposes it.
        var redactor = PathRedactor.Default;
        var stderr = new RedactingTextWriter(
            new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true }, redactor, ownsInner: true);
        // A redactor that lost part of its work shows the account name in some paths. Say so once (issue 218).
        CliApp.WriteRedactorFallbackWarning(stderr, PathRedactor.DefaultFallback);
        IOException? stdoutError = null;
        int exitCode;
        try
        {
            // The tuning cache of 'asm' is in the cache folder of the user (TS4TOOLS_CACHE_DIR names another one).
            exitCode = await CliApp.RunAsync(args, stdout, stderr, redactor,
                new AsmTuningCache(AsmTuningCache.DefaultFolder()), AsmTuningCache.FolderVariableProblem(),
                stdout.BaseStream, cts.Token).ConfigureAwait(false);
        }
        finally
        {
            runEnded.Set();
            // Output that fits the buffer is only written here. A write failure (disk full, I/O error) must not be
            // reported as success, and must not crash with a stack trace either: report it and exit 1.
            try
            {
                await stdout.FlushAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (IOException ex)
            {
                stdoutError = ex;
            }
        }

        if (stdoutError != null)
        {
            try { await stderr.WriteLineAsync("error: writing output: " + redactor.RedactMessage(stdoutError)).ConfigureAwait(false); }
            catch (IOException) { /* nowhere left to report it */ }
            exitCode = ExitCodes.Failure;
        }

        try
        {
            await stdout.DisposeAsync().ConfigureAwait(false);
        }
        catch (IOException)
        {
            // Already reported (or nothing left to flush).
        }
        try
        {
            await stderr.DisposeAsync().ConfigureAwait(false);
        }
        catch (IOException)
        {
        }
        return exitCode;
    }
}

/// <summary>The rule for a request to stop the run (Ctrl+C, Ctrl+\, SIGTERM, SIGHUP).</summary>
internal static class StopRequests
{
    /// <summary>
    /// Cancels the run for the first request and tells whether the request is handled now. True: the request is used
    /// up and the process goes on to its cancelled end. False: the request is left to the runtime, which ends the
    /// process. With <paramref name="endOnSecond"/>, only the first request is handled, so a second one ends the tool.
    /// Without it every request is handled, as the released versions do for Ctrl+C. A source that is disposed belongs
    /// to a run that ended: nothing is cancelled then.
    /// </summary>
    internal static bool Handle(CancellationTokenSource source, bool endOnSecond)
    {
        bool first;
        try
        {
            first = !source.IsCancellationRequested;
            if (first)
                source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            first = false;
        }
        return first || !endOnSecond;
    }

    /// <summary>A handler for the signal, or null on a system that has no such signal: the tool then runs without it.</summary>
    internal static PosixSignalRegistration? Register(PosixSignal signal, Action<PosixSignalContext> handler)
    {
        try
        {
            return PosixSignalRegistration.Create(signal, handler);
        }
        catch (PlatformNotSupportedException)
        {
            return null;
        }
    }
}
