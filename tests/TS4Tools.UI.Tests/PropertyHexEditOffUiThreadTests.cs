using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views.Controls;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests that the Edit command of a binary row of the property grid does every call on its file off the UI thread
/// (GitHub issue 374): the file is in the folder of kept edits below Documents, which can be a network share.
/// </summary>
/// <remarks>
/// Legacy s4pe has no counterpart: it calls System.IO on the UI thread (legacy_references/Sims4Tools/s4pi
/// Extras/Helpers/Helpers.cs lines 207-249). A <see cref="SingleThreadSynchronizationContext"/> stands in for the UI
/// thread. A real <see cref="FileSystemService"/> with a test seam runs real files in a temporary folder, and the seam
/// blocks one call on the thread that does the work, through a <see cref="CallGate"/>, as a dropped network share
/// does. The test then runs a callback on the "UI thread" and expects it to run while the call is blocked. Before the
/// change, <c>File.WriteAllBytesAsync</c>, <c>File.ReadAllBytesAsync</c>, <c>File.Exists</c> and <c>File.Delete</c>
/// ran on the "UI thread" and the callback timed out. The same style as <see cref="FileSystemOffUiThreadTests"/>.
/// </remarks>
public sealed class PropertyHexEditOffUiThreadTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-hexoffui-" + Guid.NewGuid().ToString("N"));
    private readonly SingleThreadSynchronizationContext _ui = new();
    private readonly CallGate _gate = new(Timeout);
    private readonly List<PropertyNotice> _notices = [];
    private readonly Holder _holder = new();

    public PropertyHexEditOffUiThreadTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        _gate.Dispose();
        _ui.Dispose();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private sealed class Holder
    {
        public byte[] Payload { get; set; } = [0, 0];
    }

    /// <summary>A record of an external program that logs what the row tells it.</summary>
    private sealed class Record(List<string> log) : IExternalProgramRecord
    {
        public void ProgramStarted() => log.Add("started");

        public void ProgramExited() => log.Add("exited");

        public void Dispose() => log.Add("disposed");
    }

    private PropertyItem Row() =>
        new(_holder, typeof(Holder).GetProperty(nameof(Holder.Payload))!, _notices.Add);

    /// <summary>A real file system whose seam blocks the call <paramref name="call"/> on a path that <paramref name="isPath"/> accepts.</summary>
    private FileSystemService BlockingFileSystem(string call, Func<string, bool> isPath) =>
        new((name, path) =>
        {
            if (name == call && isPath(path)) _gate.Block();
        });

    private static bool InEdits(string path) =>
        string.Equals(Path.GetDirectoryName(path), TestAssemblySetup.EditsFolder, StringComparison.Ordinal);

    private static async Task Within(Task task, string what)
    {
        if (await Task.WhenAny(task, Task.Delay(Timeout)) != task)
        {
            Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
        }
        await task;
    }

    /// <summary>
    /// Starts <paramref name="command"/> on the "UI thread", waits until the gate blocks a call, checks that the "UI
    /// thread" runs a posted callback meanwhile and that the blocked call is not on it, then releases the gate and
    /// waits for the command.
    /// </summary>
    private async Task RunWithBlockedCallAsync(string call, Func<Task> command, Action? whileBlocked = null)
    {
        var run = _ui.RunAsync(command);
        try
        {
            await _gate.WaitEnteredAsync($"the command calls {call}");

            var ranOnUi = false;
            await Within(_ui.RunAsync(() =>
            {
                ranOnUi = _ui.IsCurrent;
                whileBlocked?.Invoke();
                return Task.CompletedTask;
            }), $"the UI thread runs a posted callback while {call} is blocked (it must not block the UI thread)");
            ranOnUi.Should().BeTrue();
            _gate.Thread.Should().NotBe(_ui.ThreadId, $"{call} must not be called on the UI thread");
        }
        finally
        {
            _gate.Release();
        }
        await Within(run, "the command ends after the gate was released");
    }

    private async Task<string> NewFileAsync(byte[] content)
    {
        var file = Path.Combine(_tempDir, $"edit_{Guid.NewGuid():N}.bin");
        await File.WriteAllBytesAsync(file, content, TestContext.Current.CancellationToken);
        return file;
    }

    [Fact]
    public async Task RunHexEdit_WritesTheFileOffTheUiThread()
    {
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.WriteAllBytesAsync), InEdits);

        await RunWithBlockedCallAsync("WriteAllBytesAsync", () => BinaryPropertyEditorControl.RunHexEditAsync(
            Row(), [0, 0], _ => Task.FromResult(true), fileSystem: fileSystem));

        _notices.Should().BeEmpty();
    }

    [Fact]
    public async Task RunHexEdit_DeletesThePartAfterAFailedWriteOffTheUiThread()
    {
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.DeleteFileAsync), InEdits);
        var writes = 0;

        await RunWithBlockedCallAsync("DeleteFileAsync", () => BinaryPropertyEditorControl.RunHexEditAsync(
            Row(), [0, 0], _ => Task.FromResult(true),
            (path, bytes) => ++writes == 1
                ? throw new IOException("the share is full")
                : fileSystem.WriteAllBytesAsync(path, bytes),
            fileSystem));

        writes.Should().Be(2, "the second write goes to the temporary folder");
        _notices.Should().BeEmpty();
    }

    [Fact]
    public async Task RunHexEdit_DeletesTheFileAfterAFailedStartOffTheUiThread_AndTheNoticeDoesNotWaitForTheDelete()
    {
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.DeleteFileAsync), InEdits);
        var failed = new PropertyNotice("Hex edit of Payload failed: no such program");
        var records = new List<string>();
        var row = new PropertyItem(_holder, typeof(Holder).GetProperty(nameof(Holder.Payload))!, _notices.Add,
            _ => new Record(records));

        await RunWithBlockedCallAsync("DeleteFileAsync", () => BinaryPropertyEditorControl.RunHexEditAsync(
            row, [0, 0], _ => throw new InvalidOperationException("no such program"), fileSystem: fileSystem),
            () =>
            {
                // The delete can wait for a share: the user sees the failure before it ends, and the record of the
                // program is over, so a close of the window asks nothing about a hex editor.
                _notices.Should().ContainSingle().Which.Should().Be(failed);
                records.Should().Equal("started", "disposed");
            });

        _notices.Should().ContainSingle().Which.Should().Be(failed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunHexEdit_TheRecordOfTheEditorEndsBeforeTheDeleteOfAFileWithNothingToKeep(bool editorSaves)
    {
        // The delete can wait for a share. The row has the data, or the file holds no change, so the host must not
        // count the edit as pending meanwhile (issue #374).
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.DeleteFileAsync), InEdits);
        var records = new List<string>();
        var row = new PropertyItem(_holder, typeof(Holder).GetProperty(nameof(Holder.Payload))!, _notices.Add,
            _ => new Record(records));

        await RunWithBlockedCallAsync("DeleteFileAsync", () => BinaryPropertyEditorControl.RunHexEditAsync(
            row, [0, 0], async file =>
            {
                if (editorSaves) await File.WriteAllBytesAsync(file, [7, 8]);
                return true;
            }, fileSystem: fileSystem),
            () => records.Should().Equal("started", "exited", "disposed"));

        _holder.Payload.Should().Equal(editorSaves ? [7, 8] : [0, 0]);
        records.Should().Equal("started", "exited", "disposed");
        _notices.Should().BeEmpty();
    }

    [Fact]
    public async Task RunHexEdit_ReadsTheFileAfterTheEditorEndedOffTheUiThread()
    {
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.ReadAllBytesAsync), InEdits);

        await RunWithBlockedCallAsync("ReadAllBytesAsync", () => BinaryPropertyEditorControl.RunHexEditAsync(
            Row(), [0, 0], _ => Task.FromResult(true), fileSystem: fileSystem));

        _notices.Should().BeEmpty();
    }

    [Fact]
    public async Task CompleteHexEdit_ChecksTheFileAfterAFailedReadOffTheUiThread()
    {
        var missing = Path.Combine(_tempDir, "no-such-folder", "edit.bin");
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.FileExistsAsync), p => p == missing);

        var ended = 0;

        await RunWithBlockedCallAsync("FileExistsAsync", () => BinaryPropertyEditorControl.CompleteHexEditAsync(
            Row(), missing, [0, 0], fileSystem, path =>
            {
                ended++;
                return fileSystem.DeleteFileAsync(path);
            }));

        _notices.Should().ContainSingle().Which.KeptFile.Should().BeNull();
        ended.Should().Be(0, "the record ends early only before the delete of a file with nothing to keep");
    }

    [Fact]
    public async Task CompleteHexEdit_DeletesTheFileAfterNoChangeOffTheUiThread()
    {
        var file = await NewFileAsync([0, 0]);
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.DeleteFileAsync), p => p == file);

        var ended = 0;

        await RunWithBlockedCallAsync("DeleteFileAsync", () => BinaryPropertyEditorControl.CompleteHexEditAsync(
            Row(), file, [0, 0], fileSystem, path =>
            {
                ended++;
                return fileSystem.DeleteFileAsync(path);
            }),
            () => ended.Should().Be(1, "the record of the editor ends before the delete, which can wait for a share"));

        File.Exists(file).Should().BeFalse();
    }

    [Fact]
    public async Task CompleteHexEdit_DeletesTheFileAfterTheDataWasAppliedOffTheUiThread()
    {
        var file = await NewFileAsync([7, 8]);
        var fileSystem = BlockingFileSystem(nameof(IFileSystemService.DeleteFileAsync), p => p == file);

        var ended = 0;

        await RunWithBlockedCallAsync("DeleteFileAsync", () => BinaryPropertyEditorControl.CompleteHexEditAsync(
            Row(), file, [0, 0], fileSystem, path =>
            {
                ended++;
                return fileSystem.DeleteFileAsync(path);
            }),
            () =>
            {
                _holder.Payload.Should().Equal(7, 8);
                ended.Should().Be(1, "the row has the data, so the record ends before the delete");
            });

        _holder.Payload.Should().Equal(7, 8);
        File.Exists(file).Should().BeFalse();
    }
}
