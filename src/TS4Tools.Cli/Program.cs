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

        // A closed standard output (">&-") or one open for reading only ("1</dev/null") gets no write: handle 1 can
        // then be a handle of the runtime (StandardOutputWriter.HandleProblem). The output of the run is dropped, and
        // the end of the run reports the problem once.
        string? stdoutProblem = OperatingSystem.IsWindows() ? null : StandardOutputWriter.HandleProblem(1);
        var unwritable = stdoutProblem is null ? null : new UnwritableOutput();
        // Buffered stdout: list/scan can print hundreds of thousands of lines.
        var stdout = new StreamWriter(unwritable ?? Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16) { AutoFlush = false };
        // One redactor for all error text of this run (GitHub issue 176). Every line on stderr goes through it (GitHub
        // issue 191); CliApp.RunAsync uses this writer as it is. The writer owns the stream writer and disposes it.
        var redactor = PathRedactor.Default;
        // A closed error output, or one open for reading only, gets no write either (the same check for handle 2): its
        // lines are dropped, and the exit code alone tells the result. Any other stderr ignores a failed write
        // (ForgivingErrorStream): that is the one place of this rule, so no write to stderr can end the tool.
        bool stderrUnusable = !OperatingSystem.IsWindows() && StandardOutputWriter.HandleProblem(2) is not null;
        var stderr = new RedactingTextWriter(
            new StreamWriter(stderrUnusable ? Stream.Null : new ForgivingErrorStream(Console.OpenStandardError()), new UTF8Encoding(false)) { AutoFlush = true },
            redactor, ownsInner: true);
        // A redactor that lost part of its work shows the account name in some paths. Say so once (issue 218).
        CliApp.WriteRedactorFallbackWarning(stderr, PathRedactor.DefaultFallback);
        Exception? stdoutError = null;
        int exitCode;
        try
        {
            // The tuning cache of 'asm' is in the cache folder of the user (TS4TOOLS_CACHE_DIR names another one).
            exitCode = await CliApp.RunAsync(args, stdout, stderr, redactor,
                new AsmTuningCache(AsmTuningCache.DefaultFolder()), AsmTuningCache.FolderVariableProblem(), cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The last line of defence: CliApp reports the errors of a command (also a failed write to stdout in the
            // middle of a command) and returns 1. An I/O error that leaves it anyway must give exit code 1, not an
            // abort of the runtime.
            stderr.WriteLine("error: " + CliContext.OneLine(redactor.RedactMessage(ex)));
            exitCode = ExitCodes.Failure;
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
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // UnauthorizedAccessException is how .NET reports EBADF; uncaught, it aborted the process.
                stdoutError = ex;
            }
        }

        // The end of the run cannot know what the command did (pack wrote its package), only that its output is lost.
        string? outputProblem = unwritable is { Written: true } ? stdoutProblem + " (the output of the command is lost)"
            : stdoutError is not null ? redactor.RedactMessage(stdoutError) : null;
        if (outputProblem is not null)
        {
            await stderr.WriteLineAsync("error: writing output: " + CliContext.OneLine(outputProblem)).ConfigureAwait(false);
            exitCode = ExitCodes.Failure;
        }

        try
        {
            await stdout.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Already reported (or nothing left to flush).
        }
        await stderr.DisposeAsync().ConfigureAwait(false);
        return exitCode;
    }
}

/// <summary>
/// The error output of the tool: it passes each write to the console stream and ignores one that fails (a full disk
/// with <c>2&gt;/dev/full</c>, a terminal that hung up, EBADF, which .NET reports as UnauthorizedAccessException).
/// There is no place left to report such a failure, and an exception from a write in a catch clause would end the tool
/// with an abort in place of its exit code. Dispose never throws.
/// </summary>
internal sealed class ForgivingErrorStream(Stream inner) : Stream
{
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        try
        {
            inner.Write(buffer);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nowhere left to report it.
        }
    }

    public override void Flush()
    {
        try
        {
            inner.Flush();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nowhere left to report it.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try
            {
                inner.Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Nowhere left to report it.
            }
        }
        base.Dispose(disposing);
    }
}

/// <summary>
/// The standard output when handle 1 cannot take it: it drops every byte and remembers that the run wrote some.
/// </summary>
internal sealed class UnwritableOutput : Stream
{
    /// <summary>True when the run wrote at least one byte.</summary>
    public bool Written { get; private set; }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => Written |= count > 0;
    public override void Write(ReadOnlySpan<byte> buffer) => Written |= !buffer.IsEmpty;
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
