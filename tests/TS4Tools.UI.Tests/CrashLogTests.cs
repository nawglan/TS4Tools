using AwesomeAssertions;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The crash log written by the application's last-chance exception handlers. No legacy counterpart
/// (legacy_references/Sims4Tools/s4pe/Program.cs keeps no record of an unhandled exception).
/// Uses a temp folder, never the user's crash log.
/// </summary>
public sealed class CrashLogTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ts4tools-crashlog-" + Guid.NewGuid().ToString("N"));
    private string LogPath => Path.Combine(_dir, "nested", "crash.log");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
    }

    private static InvalidOperationException Thrown(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException ex)
        {
            return ex;
        }
    }

    [Fact]
    public void Write_CreatesTheFolder_AndRecordsTheExceptionWithItsStackAndMemory()
    {
        CrashLog.Write(LogPath, "Dispatcher.UnhandledException", Thrown("boom"), terminating: false).Should().BeTrue();

        var text = File.ReadAllText(LogPath);
        text.Should().Contain("Dispatcher.UnhandledException (handled, application continued)");
        text.Should().Contain("System.InvalidOperationException: boom");
        text.Should().Contain(nameof(CrashLogTests), "the stack trace is what makes the crash diagnosable");
        text.Should().Contain("Memory: working set ");
    }

    [Fact]
    public void Write_AppendsEntries_AndMarksATerminatingOne()
    {
        CrashLog.Write(LogPath, "first", Thrown("one"), terminating: false);
        CrashLog.Write(LogPath, "AppDomain.UnhandledException", null, terminating: true);

        var text = File.ReadAllText(LogPath);
        text.Should().Contain("one");
        text.Should().Contain("AppDomain.UnhandledException (terminating)");
        text.Should().Contain("(no exception object)");
    }

    [Fact]
    public void Write_StartsANewLog_WhenTheOldOneIsTooLarge()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        File.WriteAllText(LogPath, new string('x', (int)CrashLog.MaxLogBytes + 1));

        CrashLog.Write(LogPath, "after", Thrown("fresh"), terminating: false).Should().BeTrue();

        new FileInfo(LogPath).Length.Should().BeLessThan(CrashLog.MaxLogBytes);
        File.ReadAllText(LogPath).Should().Contain("fresh");
        File.Exists(LogPath + ".old").Should().BeTrue();
    }

    [Fact]
    public void Write_DoesNotThrow_WhenTheLogCannotBeWritten()
    {
        // A file where the log's folder should be.
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "nested"), "in the way");

        CrashLog.Write(LogPath, "source", Thrown("boom"), terminating: true).Should().BeFalse();
    }
}
