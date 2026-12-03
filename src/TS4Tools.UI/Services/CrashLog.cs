// Source: no s4pi/s4pe equivalent. Legacy s4pe (legacy_references/Sims4Tools/s4pe/Program.cs) relied on the WinForms
//         ThreadException dialog and kept no record; this file records the exception so a crash can be diagnosed later.

namespace TS4Tools.UI.Services;

/// <summary>
/// Appends unhandled exceptions to a crash log in the user's application-data folder (next to the settings file).
/// </summary>
/// <remarks>
/// Writing never throws: a failure to log must not replace the error being logged. Each entry records the memory
/// in use, because memory exhaustion is one of the failures this log is meant to tell apart from the others.
/// A native crash or a stack overflow ends the process before managed code runs, so those leave no entry here.
/// </remarks>
public static class CrashLog
{
    /// <summary>The log is started afresh (the old one kept as <c>.old</c>) once it grows past this size.</summary>
    internal const long MaxLogBytes = 1024 * 1024;

    private static readonly Lock Gate = new();

    /// <summary>The crash log of the current user.</summary>
    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TS4Tools", "crash.log");

    /// <summary>
    /// Records <paramref name="exception"/> in the user's crash log.
    /// </summary>
    /// <param name="source">Which handler caught it (for example "Dispatcher.UnhandledException").</param>
    /// <param name="exception">The exception, or null when the runtime reported a non-exception object.</param>
    /// <param name="terminating">Whether the process is about to end because of it.</param>
    public static void Write(string source, Exception? exception, bool terminating) =>
        Write(DefaultPath, source, exception, terminating);

    /// <summary>Records an exception in the log at <paramref name="path"/>.</summary>
    /// <returns>True when the entry was written.</returns>
    internal static bool Write(string path, string source, Exception? exception, bool terminating)
    {
        try
        {
            var entry = Format(source, exception, terminating);
            lock (Gate)
            {
                if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
                    Directory.CreateDirectory(directory);

                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxLogBytes)
                    File.Move(path, path + ".old", overwrite: true);

                File.AppendAllText(path, entry);
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or System.Security.SecurityException or OutOfMemoryException)
        {
            // Nowhere else to report it; the caller is already handling a failure.
            return false;
        }
    }

    internal static string Format(string source, Exception? exception, bool terminating)
    {
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"=== {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z {source}");
        sb.AppendLine(terminating ? " (terminating)" : " (handled, application continued)");
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"Version: {typeof(CrashLog).Assembly.GetName().Version}; {RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})");

        var gc = GC.GetGCMemoryInfo();
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"Memory: working set {ToMb(Environment.WorkingSet)} MB; managed heap {ToMb(GC.GetTotalMemory(false))} MB; " +
            $"available to process {ToMb(gc.TotalAvailableMemoryBytes)} MB; system load {ToMb(gc.MemoryLoadBytes)} MB");

        sb.AppendLine(exception is null ? "(no exception object)" : ErrorText.Full(exception));
        sb.AppendLine();
        return sb.ToString();
    }

    private static long ToMb(long bytes) => bytes / (1024 * 1024);
}
