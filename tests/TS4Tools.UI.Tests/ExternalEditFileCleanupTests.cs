using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests of <see cref="ExternalEditFileCleanup"/> (issue #377): the delete of a file of an external edit that holds
/// nothing to keep, and the second delete when the window closes of a file whose delete failed or had not returned.
/// </summary>
/// <remarks>
/// Source of the behavior: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1263-1276 (CleanUpTemp at the close of
/// the window). The rules that protect an edit (a file whose write time changed or cannot be read stays, a file whose
/// delete returned but whose write time is not recorded yet stays) are new in TS4Tools (issue #179).
/// </remarks>
public sealed class ExternalEditFileCleanupTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private const string EditFile = "/mock/documents/TS4Tools/Edits/S4_03B33DDF_00000000_0000000000003333_x.txt";

    private readonly MockFileSystemService _fileSystem = new();
    private readonly ExternalEditFileCleanup _cleanup = new();
    private readonly CallGate _gate = new(Timeout);

    public void Dispose() => _gate.Dispose();

    private static async Task Within(Task task, string what)
    {
        if (await Task.WhenAny(task, Task.Delay(Timeout)) != task)
        {
            Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
        }
        await task;
    }

    private int Deletes() => _fileSystem.OperationLog.Count(op => op == $"DeleteFile: {EditFile}");

    [Fact]
    public async Task TheDeleteRemovesTheFile_NothingIsLeftForTheClose()
    {
        _fileSystem.SetupFile(EditFile, [1]);

        await _cleanup.DeleteAsync(_fileSystem, EditFile);
        _fileSystem.WrittenFiles.Should().BeEmpty();

        _cleanup.DeleteLeftovers();

        Deletes().Should().Be(1, "the close deletes no file that is gone");
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_TheFileHasTheWriteTimeOfTheRead_IsDeleted()
    {
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);

        await _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);

        _fileSystem.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_TheDeleteFails_TheCloseDeletesTheFile()
    {
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);
        _fileSystem.FailDelete = _ => true;

        await _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);
        _fileSystem.WrittenFiles.Should().ContainKey(EditFile, "the delete failed");
        _fileSystem.FailDelete = null;
        _cleanup.DeleteLeftovers();

        _fileSystem.WrittenFiles.Should().BeEmpty("the failed delete was recorded, as for DeleteAsync");
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_AProgramWroteToTheFileAfterTheRead_TheFileStays_AlsoAtTheClose()
    {
        // The data of the file was read, and the user answered the commit prompt some time later. A program saved
        // into the file meanwhile: it holds data that nothing read, so no delete may run.
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);
        _fileSystem.SetupFile(EditFile, [4, 2]);
        _fileSystem.SetupLastWriteTime(EditFile, readTime.AddSeconds(5));

        await _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);
        _cleanup.DeleteLeftovers();

        _fileSystem.SingleFileWith([4, 2]).Should().Be(EditFile);
        Deletes().Should().Be(0);
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_TheCloseComesWhileTheLookForTheFileWaits_TheCloseDeletesTheFile()
    {
        // The look for the file can wait for a share. The time of the read is known, so the close can delete the
        // file by the same rule, and the file does not stay for good.
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);
        _fileSystem.OnFileExists = _ => _gate.Block();

        var delete = _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);
        try
        {
            await _gate.WaitEnteredAsync("the look for the file waits");

            _cleanup.DeleteLeftovers();

            _fileSystem.WrittenFiles.Should().BeEmpty();
        }
        finally
        {
            _gate.Release();
        }

        await Within(delete, "the delete returns");
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_TheCloseComesWhileTheLookWaits_AndAProgramWroteToTheFile_TheFileStays()
    {
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);
        _fileSystem.OnFileExists = _ => _gate.Block();

        var delete = _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);
        try
        {
            await _gate.WaitEnteredAsync("the look for the file waits");
            _fileSystem.SetupFile(EditFile, [4, 2]);
            _fileSystem.SetupLastWriteTime(EditFile, readTime.AddSeconds(5));

            _cleanup.DeleteLeftovers();
        }
        finally
        {
            _gate.Release();
        }

        await Within(delete, "the delete returns");
        _fileSystem.SingleFileWith([4, 2]).Should().Be(EditFile);
        Deletes().Should().Be(0);
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_AProgramWritesToTheFileDuringADeleteThatFails_TheFileStaysAtTheClose()
    {
        // The file had the time of the read at the look, and the delete failed (the program holds the file). The
        // program saved during that delete: the file has a new write time and holds data that nothing read. The
        // close must not take the new time for the time of a file with nothing to keep.
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);
        _fileSystem.FailDelete = _ =>
        {
            _fileSystem.SetupFile(EditFile, [4, 2]);
            _fileSystem.SetupLastWriteTime(EditFile, readTime.AddSeconds(5));
            return true;
        };

        await _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);
        _fileSystem.FailDelete = null;
        _cleanup.DeleteLeftovers();

        _fileSystem.SingleFileWith([4, 2]).Should().Be(EditFile);
        Deletes().Should().Be(1, "only the delete that failed ran");
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_TheCloseComesWhileTheDeleteWaits_AndAProgramWroteToTheFile_TheFileStays()
    {
        // The close during the delete goes by the time of the read too: it does not repeat the delete with no look.
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);
        _fileSystem.FailDelete = _ => true;
        _fileSystem.OnDeleteFile = _ => _gate.Block();

        var delete = _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);
        try
        {
            await _gate.WaitEnteredAsync("the delete waits");
            _fileSystem.OnDeleteFile = null;
            _fileSystem.SetupFile(EditFile, [4, 2]);
            _fileSystem.SetupLastWriteTime(EditFile, readTime.AddSeconds(5));

            // A delete of the close would work here, so the file itself shows that the close did not delete it.
            _fileSystem.FailDelete = null;
            _cleanup.DeleteLeftovers();
            _fileSystem.SingleFileWith([4, 2]).Should().Be(EditFile);
            _fileSystem.FailDelete = _ => true;
        }
        finally
        {
            _gate.Release();
        }

        await Within(delete, "the delete returns");
        _cleanup.DeleteLeftovers();
        _fileSystem.SingleFileWith([4, 2]).Should().Be(EditFile);
        Deletes().Should().Be(1, "no close repeats the delete of a file that a program wrote to");
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_TheFileIsDeleted_NoRecordOfItIsLeftForTheClose()
    {
        // A new file with the same path and the same write time is not a leftover of the delete that worked.
        _fileSystem.SetupFile(EditFile, [1]);
        var readTime = _fileSystem.GetLastWriteTimeUtc(EditFile);

        await _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, readTime);
        _fileSystem.SetupFile(EditFile, [9]);
        _fileSystem.SetupLastWriteTime(EditFile, readTime);
        _cleanup.DeleteLeftovers();

        _fileSystem.SingleFileWith([9]).Should().Be(EditFile);
    }

    [Fact]
    public async Task DeleteIfNotWrittenSince_TheFileIsGone_OnlyTheLookForTheFileIsCalled()
    {
        await _cleanup.DeleteIfNotWrittenSinceAsync(_fileSystem, EditFile, DateTime.UtcNow);
        _cleanup.DeleteLeftovers();

        _fileSystem.OperationLog.Should().Equal([$"FileExists: {EditFile}"],
            "a file that is gone needs no read of its time and no delete, now or at the close");
    }

    [Fact]
    public async Task TheDeleteFails_TheCloseDeletesTheFile_WhenItsWriteTimeIsTheSame()
    {
        _fileSystem.SetupFile(EditFile, [1]);
        _fileSystem.FailDelete = _ => true;

        await _cleanup.DeleteAsync(_fileSystem, EditFile);
        _fileSystem.WrittenFiles.Should().ContainKey(EditFile, "the delete failed");
        _fileSystem.FailDelete = null;

        _cleanup.DeleteLeftovers();

        _fileSystem.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task TheDeleteFails_AndTheProgramWritesLater_TheCloseKeepsTheFile()
    {
        // Issue #179: a program that still holds the file can save an edit after the run was found to hold none.
        _fileSystem.SetupFile(EditFile, [1]);
        _fileSystem.FailDelete = _ => true;
        await _cleanup.DeleteAsync(_fileSystem, EditFile);
        _fileSystem.FailDelete = null;
        _fileSystem.SetupFile(EditFile, [4, 2]);
        _fileSystem.SetupLastWriteTime(EditFile, _fileSystem.GetLastWriteTimeUtc(EditFile).AddSeconds(5));

        _cleanup.DeleteLeftovers();

        _fileSystem.SingleFileWith([4, 2]).Should().Be(EditFile);
    }

    [Fact]
    public async Task TheDeleteFails_AndTheWriteTimeCannotBeReadAtTheClose_TheCloseEndsAndKeepsTheFile()
    {
        _fileSystem.SetupFile(EditFile, [1]);
        _fileSystem.FailDelete = _ => true;
        await _cleanup.DeleteAsync(_fileSystem, EditFile);
        _fileSystem.FailDelete = null;
        _fileSystem.LastWriteTimeFailure = new UnauthorizedAccessException("no access");

        _cleanup.DeleteLeftovers();

        _fileSystem.WrittenFiles.Should().ContainKey(EditFile, "a file whose write time is not known is not deleted");
    }

    [Fact]
    public async Task TheDeleteFails_AndTheWriteTimeCannotBeReadAfterIt_TheDeleteEndsAndTheCloseKeepsTheFile()
    {
        _fileSystem.SetupFile(EditFile, [1]);
        _fileSystem.FailDelete = _ =>
        {
            _fileSystem.LastWriteTimeFailure = new IOException("the share is gone");
            return true;
        };

        await _cleanup.DeleteAsync(_fileSystem, EditFile);
        _fileSystem.FailDelete = null;
        _fileSystem.LastWriteTimeFailure = null;

        _cleanup.DeleteLeftovers();

        _fileSystem.WrittenFiles.Should().ContainKey(EditFile, "no write time was recorded, so the close does not know the file");
    }

    [Fact]
    public async Task TheCloseComesWhileTheDeleteHasNotReturned_TheCloseDeletesTheFile()
    {
        // The delete waits for a share, and the process can end before it ran.
        _fileSystem.SetupFile(EditFile, [1]);
        var calls = 0;
        _fileSystem.OnDeleteFile = _ =>
        {
            if (Interlocked.Increment(ref calls) == 1) _gate.Block();
        };

        var delete = _cleanup.DeleteAsync(_fileSystem, EditFile);
        try
        {
            await _gate.WaitEnteredAsync("the delete waits");

            _cleanup.DeleteLeftovers();

            _fileSystem.WrittenFiles.Should().BeEmpty("the close did the delete that had not returned");
        }
        finally
        {
            _gate.Release();
        }

        await Within(delete, "the delete returns");
        _fileSystem.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task TheCloseComesWhileTheLookAfterAFailedDeleteWaits_TheCloseKeepsTheFile()
    {
        // The delete failed and returned, and no write time is recorded yet: the program can have saved an edit
        // meanwhile (issue #179).
        _fileSystem.SetupFile(EditFile, [1]);
        _fileSystem.FailDelete = _ =>
        {
            _fileSystem.OnFileExists = _ => _gate.Block();
            return true;
        };

        var delete = _cleanup.DeleteAsync(_fileSystem, EditFile);
        try
        {
            await _gate.WaitEnteredAsync("the look for the file after the delete waits");
            _fileSystem.FailDelete = null;
            _fileSystem.SetupFile(EditFile, [4, 2]);

            _cleanup.DeleteLeftovers();

            _fileSystem.SingleFileWith([4, 2]).Should().Be(EditFile);
        }
        finally
        {
            _gate.Release();
        }

        await Within(delete, "the delete returns");
    }

    [Fact]
    public async Task EachFileIsDeletedAtTheCloseWithTheFileSystemOfItsDelete()
    {
        // A helper has a file system of its own, and so does the row of the property grid.
        var other = new MockFileSystemService { FailDelete = _ => true };
        _fileSystem.FailDelete = _ => true;
        _fileSystem.SetupFile(EditFile, [1]);
        other.SetupFile(EditFile + ".helper", [2]);
        await _cleanup.DeleteAsync(_fileSystem, EditFile);
        await _cleanup.DeleteAsync(other, EditFile + ".helper");
        _fileSystem.FailDelete = null;
        other.FailDelete = null;

        _cleanup.DeleteLeftovers();

        _fileSystem.WrittenFiles.Should().BeEmpty();
        other.WrittenFiles.Should().BeEmpty();
        _fileSystem.OperationLog.Should().NotContain(op => op.Contains(".helper", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DeletesThatFailOnManyThreadsAtOnce_AreAllDeletedAtTheClose()
    {
        // The class can be called from any thread (a helper or a row with no UI thread).
        var files = Enumerable.Range(0, 64).Select(i => $"{EditFile}.{i}").ToArray();
        foreach (var file in files) _fileSystem.SetupFile(file, [1]);
        _fileSystem.FailDelete = _ => true;

        await Task.WhenAll(files.Select(file => Task.Run(() => _cleanup.DeleteAsync(_fileSystem, file),
            TestContext.Current.CancellationToken)));
        _fileSystem.FailDelete = null;
        _fileSystem.WrittenFiles.Should().HaveCount(files.Length);

        _cleanup.DeleteLeftovers();

        _fileSystem.WrittenFiles.Should().BeEmpty();
    }

    [Fact]
    public async Task TheDeleteOfThePartThatAFailedWriteLeftFails_TheCloseDeletesIt()
    {
        // ExternalEditFolder.WriteNewFileAsync: the folder of kept edits takes no new file, the write leaves a part,
        // and the data goes to the temporary folder. The part holds nothing to keep.
        // The path is built as the code under test builds it: on Windows the separators after the Documents folder
        // are "\", and a path with "/" only would match no call.
        var part = Path.Combine(ExternalEditFolder.Of(_fileSystem)!, "part.bin");
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = path => path == part ? new IOException("the share is full") : null;
        _fileSystem.FailDelete = path => path == part;

        var written = await ExternalEditFolder.WriteNewFileAsync(_fileSystem, "part.bin", new byte[] { 1, 2 },
            cleanup: _cleanup);

        written.Should().Be(Path.Combine("/tmp/mock", "part.bin"));
        _fileSystem.WrittenFiles.Should().ContainKey(part, "the delete failed");
        _fileSystem.FailDelete = null;

        _cleanup.DeleteLeftovers();

        _fileSystem.WrittenFiles.Keys.Should().Equal(written);
    }
}
