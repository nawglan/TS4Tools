// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only. Release 0.5.0 opened the path
// /dev/stdout again; this writes to handle 1 of the process (see ResourceCommands.ExtractAsync).

namespace TS4Tools.Cli;

/// <summary>
/// Writes bytes to handle 1 (the standard output) on Linux and macOS with the <c>write</c> call of the C library, for a
/// standard output that cannot seek: a pipe, a FIFO, a socket or a terminal.
/// </summary>
/// <remarks>
/// A parent can give the tool a non-blocking standard output (Node.js and other programs on libuv do). A write to a
/// full pipe or socket then fails with EAGAIN, and a write can take only a part of the bytes. A stream of .NET throws on
/// EAGAIN and does not say how many bytes went out before, and the console stream of .NET ignores EPIPE, so a reader
/// that closed the pipe gave no error. <c>write</c> returns the count of each call and the exact error: this writer
/// goes on after the count, waits a short time on EAGAIN (1 ms, doubled up to 50 ms) and writes again, and stops with
/// an error on any other error, for example EPIPE. libc is part of the system, so the tool stays one file.
/// </remarks>
internal static partial class StandardOutputWriter
{
    /// <summary>The most bytes of one call: a call returns after a part of a large buffer anyway, and this keeps a
    /// cancellation check between calls.</summary>
    private const int MaxBytesPerCall = 1 << 20;

    private const int MaxWaitMilliseconds = 50;

    private const int EINTR = 4;
    private const int EBADF = 9;

    /// <summary>EAGAIN (the same value as EWOULDBLOCK): 11 on Linux, 35 on macOS.</summary>
    private static int EAGAIN => OperatingSystem.IsMacOS() ? 35 : 11;

    /// <summary>Writes every byte of <paramref name="data"/> to handle 1, in order.</summary>
    /// <exception cref="IOException">A write failed, for example because the reader closed the pipe.</exception>
    [UnsupportedOSPlatform("windows")]
    public static void Write(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        int wait = 1;
        while (!data.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(data.Length, MaxBytesPerCall);
            nint written = NativeWrite(1, data, count);
            if (written > 0)
            {
                data = data[(int)written..];
                wait = 1;
                continue;
            }
            int errno = written == 0 ? EAGAIN : Marshal.GetLastPInvokeError();
            if (errno == EINTR)
                continue;
            if (errno == EAGAIN)
            {
                // The reader did not take the bytes yet: the same bytes go out again after a short wait.
                Thread.Sleep(wait);
                wait = Math.Min(wait * 2, MaxWaitMilliseconds);
                continue;
            }
            if (errno == EBADF)
                throw new IOException("the standard output is closed");
            throw new IOException(Marshal.GetPInvokeErrorMessage(errno));
        }
    }

    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    private static partial nint NativeWrite(int handle, ReadOnlySpan<byte> buffer, nint count);
}
