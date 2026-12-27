namespace TS4Tools.UI.Services;

/// <summary>
/// Opens a folder, a file or a URL with the program that the system gives for it (the file manager, the web browser),
/// and says if that failed. Every open of the main window goes through it: Help > Contents, the link of the licence,
/// the link of an update and Tools > Open Kept Edits Folder.
/// </summary>
/// <remarks>
/// <para>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs line 2469 (HelpContents) and line 2560 (HelpLicence):
/// each gives the file or the URL to <c>Help.ShowHelp</c> of Windows Forms and does not look at a result.
/// legacy_references/Sims4Tools/s4pe/Settings/UpdateChecker.cs lines 117-127 (GetUpdate): <c>Process.Start</c> with
/// the download page at line 124, outside the <c>try</c> block of the method, so a start that throws leaves
/// GetUpdate as an exception.
/// </para>
/// <para>
/// Planned difference from legacy: legacy shows no message of its own for an open that fails, and it cannot see an
/// open that fails after its start. This code before issue #377 saw only a start that throws. On
/// Linux and macOS, .NET does not open the target itself. With <c>UseShellExecute</c>, a target that is not an
/// executable file goes to an opener program as its argument: on Linux the first of <c>xdg-open</c>,
/// <c>gnome-open</c> and <c>kfmclient</c> that is on the PATH, on macOS <c>/usr/bin/open</c>
/// (dotnet/runtime release/10.0, Process.Unix.cs <c>StartCore</c> and <c>ResolveExecutableForShellExecute</c>,
/// Process.Linux.cs and Process.OSX.cs <c>GetPathToOpenFile</c>). The process that <c>Process.Start</c> returns is
/// that opener. It starts also when it then finds no program for the target, and it reports that with an exit code
/// that is not 0. So this class waits <see cref="ExitWait"/> for the end of the opener, and an exit code that is not
/// 0 in that time is a failure. An opener that still runs after that time, or that ends with 0, is a success: some
/// openers wait for the program that they start. Without the wait, the status said "Opened" when nothing opened.
/// </para>
/// <para>
/// On Windows the exit code is not judged. There .NET calls <c>ShellExecuteEx</c>, which reports a failure itself, as
/// an exception of the start (Process.Win32.cs <c>StartWithShellExecuteEx</c>). The process that it returns is the
/// program that opens the target, not an opener, and often there is none: for a folder or a URL the system mostly
/// gives the target to a program that runs already, and <c>Process.Start</c> returns null then (its documentation).
/// <c>explorer.exe</c> can also end with code 1 after it opened a folder. A start that gives no process is a success
/// on every system.
/// </para>
/// <para>
/// Not tested on a real machine: the exit codes of <c>xdg-open</c> (it gives 3 when no tool is found and 4 when the
/// action failed, by its manual page), of <c>gnome-open</c> and <c>kfmclient</c>, and of <c>/usr/bin/open</c> on
/// macOS; the null start and the code of <c>explorer.exe</c> on Windows. The unit tests give this class a fake start
/// and a fake wait.
/// </para>
/// </remarks>
internal sealed class SystemOpener
{
    /// <summary>How long the open waits for the end of the opener program before it counts the open as a success.</summary>
    internal static readonly TimeSpan ExitWait = TimeSpan.FromSeconds(2);

    private readonly Func<string, IStartedProcess?> _start;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly bool _judgeExitCode;

    /// <summary>The opener of the system: the real start, the real time, and the exit code judged except on Windows.</summary>
    public static SystemOpener Instance { get; } = new(StartWithShell, Task.Delay, !OperatingSystem.IsWindows());

    /// <param name="start">Starts the program that opens the target; null when the start gives no process. It throws
    /// when the start fails.</param>
    /// <param name="delay">Waits the given time, or ends early with a cancel.</param>
    /// <param name="judgeExitCode">True where the started process is the opener program (see the remarks of the class).</param>
    internal SystemOpener(Func<string, IStartedProcess?> start, Func<TimeSpan, CancellationToken, Task> delay,
        bool judgeExitCode)
    {
        _start = start;
        _delay = delay;
        _judgeExitCode = judgeExitCode;
    }

    /// <summary>
    /// Opens <paramref name="target"/> off the calling thread. Returns null when it opened (as far as the system tells),
    /// else the cause as a sentence (redacted for a start that throws: its message can hold a path).
    /// </summary>
    public async Task<string?> OpenAsync(string target)
    {
        IStartedProcess? process;
        try
        {
            // ShellExecuteEx can take a moment, and .NET runs it on a thread of its own when it needs one.
            process = await Task.Run(() => _start(target)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return ErrorText.Of(ex);
        }

        using (process)
        {
            if (process == null || !_judgeExitCode) return null;

            using var cancel = new CancellationTokenSource();
            Task exit;
            try
            {
                exit = process.WaitForExitAsync(cancel.Token);
            }
            catch (InvalidOperationException)
            {
                // The process cannot be watched: nothing says that the open failed.
                return null;
            }
            var first = await Task.WhenAny(exit, _delay(ExitWait, cancel.Token)).ConfigureAwait(false);
            await cancel.CancelAsync().ConfigureAwait(false);
            if (first != exit) return null;
            if (!exit.IsCompletedSuccessfully)
            {
                // A wait that failed says nothing about the open. Reading the exception marks it as seen.
                _ = exit.Exception;
                return null;
            }

            int code;
            try
            {
                code = process.ExitCode;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
            return code == 0 ? null : $"The program that opens it ended with code {code}";
        }
    }

    /// <summary>Starts the program of the system for <paramref name="target"/> (<c>UseShellExecute</c>).</summary>
    private static StartedProcess? StartWithShell(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }) is { } process
            ? new StartedProcess(process)
            : null;

    /// <summary>A started process, as <see cref="SystemOpener"/> needs it (replaceable for tests).</summary>
    internal interface IStartedProcess : IDisposable
    {
        /// <summary>Completes when the process ended; a cancel ends the wait.</summary>
        Task WaitForExitAsync(CancellationToken cancellationToken);

        /// <summary>The exit code, after the end.</summary>
        int ExitCode { get; }
    }

    private sealed class StartedProcess(Process process) : IStartedProcess
    {
        public Task WaitForExitAsync(CancellationToken cancellationToken) => process.WaitForExitAsync(cancellationToken);

        public int ExitCode => process.ExitCode;

        public void Dispose() => process.Dispose();
    }
}
