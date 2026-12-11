// ts4tools console entry point. No legacy equivalent (s4pe is GUI-only, legacy_references/Sims4Tools/s4pe/Program.cs).

using TS4Tools.Privacy;

namespace TS4Tools.Cli;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        // 'blender' starts Blender, and only a cancelled run stops that process. So for this command a request to stop
        // that is not Ctrl+C (the 'timeout' and 'kill' commands, a service manager, a terminal that closes) cancels the
        // run too; with no handler the runtime ends this process at once and Blender goes on with no time limit. The
        // run then ends as a cancelled run: "error: cancelled" and exit code 1. Every other command starts no
        // process and ends by the signal, as before. A second signal ends the tool at once, also when a step does
        // not look at the cancel request. SIGQUIT (Ctrl+\) is not handled: it stays the key that ends the tool at
        // once. SIGKILL cannot be handled.
        using var runEnded = new ManualResetEventSlim();
        void Stop(PosixSignalContext signal)
        {
            bool first;
            try
            {
                first = !cts.IsCancellationRequested;
                if (first)
                    cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // The run ended at the moment of the signal, and the tool is on its way out.
                return;
            }
            // The first signal is handled here. A second one is left to the runtime, which ends the process.
            signal.Cancel = first;
            // Windows ends the process when the handler of a console close or a shutdown returns, so the handler
            // waits a short time for the run to stop Blender. Not tested on Windows.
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
        // disposed source; Stop expects that.
        bool startsAProcess = args.Length > 0 && args[0] == "blender";
        using var onTerminate = startsAProcess ? PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop) : null;
        using var onHangUp = startsAProcess ? PosixSignalRegistration.Create(PosixSignal.SIGHUP, Stop) : null;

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
            exitCode = await CliApp.RunAsync(args, stdout, stderr, redactor, cts.Token).ConfigureAwait(false);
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
