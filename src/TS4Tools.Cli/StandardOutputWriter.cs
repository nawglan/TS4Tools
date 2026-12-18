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

    // The values of fcntl are the same on Linux and macOS.
    private const int F_GETFD = 1;
    private const int F_GETFL = 3;
    private const int FD_CLOEXEC = 1;
    private const int O_ACCMODE = 3;
    private const int O_RDONLY = 0;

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
            throw new IOException(Marshal.GetPInvokeErrorMessage(errno));
        }
    }

    /// <summary>
    /// Why handle 1 (the standard output) or handle 2 (the error output) cannot take output, or null when it can:
    /// for example "the standard output is closed" or "the standard output is not open for writing".
    /// </summary>
    /// <remarks>
    /// The number alone says nothing: when the tool starts with a standard handle closed (<c>&gt;&amp;-</c>), the
    /// runtime opens handles of its own (a pipe), and one of them can get that number. With <c>&lt;&amp;- &gt;&amp;-</c>
    /// handle 1 was the write end of such a pipe, and the tool wrote its output into it. A handle that the tool got from
    /// its parent across exec never has FD_CLOEXEC (exec closes those). The handles of the runtime that are open at the
    /// time of this check have it (seen on Linux for the pipes that took handles 0, 1 and 2). So FD_CLOEXEC, or no
    /// handle at all, means that the output is closed.
    /// When the call to libc fails (the library or the function is not found), the answer is null: the tool then
    /// writes as it did before this check, which is the safe direction, and no command fails because of the check.
    /// </remarks>
    [UnsupportedOSPlatform("windows")]
    public static string? HandleProblem(int handle)
    {
        string name = handle == 1 ? "the standard output" : "the error output";
        try
        {
            int descriptorFlags = NativeFcntl(handle, F_GETFD);
            if (descriptorFlags == -1 || (descriptorFlags & FD_CLOEXEC) != 0)
                return name + " is closed";
            int statusFlags = NativeFcntl(handle, F_GETFL);
            if (statusFlags == -1)
                return name + " is closed";
            return (statusFlags & O_ACCMODE) == O_RDONLY ? name + " is not open for writing" : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException
                                       or BadImageFormatException or TypeLoadException)
        {
            return null;
        }
    }

    // fcntl is variadic in C. The calls here pass no third argument, so the declaration has none: a variadic argument
    // goes on the stack on Apple arm64, and a declared third int would go in a register.
    [LibraryImport("libc", EntryPoint = "fcntl", SetLastError = true)]
    private static partial int NativeFcntl(int handle, int command);

    [LibraryImport("libc", EntryPoint = "write", SetLastError = true)]
    private static partial nint NativeWrite(int handle, ReadOnlySpan<byte> buffer, nint count);
}
