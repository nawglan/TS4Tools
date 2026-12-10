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
        // A request to stop that is not Ctrl+C (the 'timeout' and 'kill' commands, a service manager, a terminal that
        // closes) must cancel the run too: 'blender' starts Blender, and only a cancelled run stops that process. With
        // no handler the runtime ends this process at once and Blender goes on with no time limit. The run then ends
        // as a cancelled run, "error: cancelled" and exit code 1. SIGKILL cannot be handled.
        void Stop(PosixSignalContext signal)
        {
            signal.Cancel = true;
            cts.Cancel();
        }
        // Declared after the source, so they are disposed before it: no signal reaches a disposed source.
        using var onTerminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Stop);
        using var onHangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, Stop);
        using var onQuit = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, Stop);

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
