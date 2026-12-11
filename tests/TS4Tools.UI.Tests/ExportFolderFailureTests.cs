using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the files that Export to Folder cannot write (GitHub issue 169): the dialog that names them and their
/// cause, the stop after several failures in a row with the same cause, and the removal of a partial file.
/// </summary>
/// <remarks>
/// Legacy s4pe has no error handling in ExportBatch/ExportFile (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 1796-1880): the first exception ends the batch. This behaviour is new in TS4Tools.
/// </remarks>
public sealed class ExportFolderFailureTests : IDisposable
{
    private const uint ResourceType = 0x00B2D882;
    private const int DiskFull = unchecked((int)0x80070070);
    private const int NetworkGone = unchecked((int)0x80070040);
    private const int SharingViolation = unchecked((int)0x80070020);

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-exportfail-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly FakeClipboardService _clipboard = new();
    private readonly string? _savedExportPath = SettingsService.Instance.Settings.LastExportPath;

    public ExportFolderFailureTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        SettingsService.Instance.Settings.LastExportPath = _savedExportPath;
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ResourceKey KeyOf(int index) => new(ResourceType, 0, (ulong)(0x1000 + index));

    /// <summary>The folder that the tests export to. The mock file system never touches it.</summary>
    private const string OutDir = "/out";

    /// <summary>
    /// The export path of resource <paramref name="index"/> in <paramref name="folder"/> (default <see cref="OutDir"/>),
    /// built as the product builds it: with <see cref="Path.Combine(string, string)"/>, which gives <c>/out\name</c>
    /// on Windows.
    /// </summary>
    private static string OutFile(int index, string folder = OutDir) =>
        Path.Combine(folder, Tgin.From(KeyOf(index)).ToFileName());

    /// <summary>True when <paramref name="path"/> is a file directly in <see cref="OutDir"/>, with either separator.</summary>
    private static bool InOutDir(string path) =>
        Path.GetDirectoryName(path) == Path.GetDirectoryName(OutFile(0));

    /// <summary>
    /// A package with <paramref name="resources"/> resources; those in <paramref name="damaged"/> have a stored
    /// compressed chunk whose header is unknown, so reading their data throws a <see cref="PackageFormatException"/>.
    /// </summary>
    private async Task<string> CreatePackageFileAsync(int resources, params int[] damaged)
    {
        var path = Path.Combine(_tempDir, "test.package");
        var offsets = new List<uint>();
        await using (var package = DbpfPackage.CreateNew())
        {
            for (var i = 0; i < resources; i++)
            {
                var data = Enumerable.Repeat((byte)i, 400).ToArray();
                var entry = package.AddResource(KeyOf(i), data)!;
                if (damaged.Contains(i)) package.SetCompression(entry, 0x5A42);
            }
            await package.SaveAsAsync(path);
        }
        if (damaged.Length > 0)
        {
            await using (var check = await DbpfPackage.OpenAsync(path))
            {
                foreach (var i in damaged)
                {
                    var entry = check.Find(KeyOf(i))!;
                    entry.FileSize.Should().BeLessThan(entry.MemorySize, "the fixture must be stored compressed");
                    offsets.Add(entry.ChunkOffset);
                }
            }
            var bytes = await File.ReadAllBytesAsync(path);
            foreach (var offset in offsets)
            {
                bytes[offset] = 0;     // neither the ZLIB nor the RefPack header
                bytes[offset + 1] = 0;
            }
            await File.WriteAllBytesAsync(path, bytes);
        }
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenSelectedAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops, Clipboard = _clipboard };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        return vm;
    }

    /// <summary>The paths that the export tried to write in <see cref="OutDir"/>, in order.</summary>
    private List<string> WriteAttempts()
    {
        const string prefix = "WriteAllBytesAsync: ";
        return _fileSystem.OperationLog.Where(o => o.StartsWith(prefix, StringComparison.Ordinal))
            .Select(o => o[prefix.Length..]).Where(InOutDir).ToList();
    }

    /// <summary>The files in <see cref="OutDir"/>: those set up by the test and those the export wrote.</summary>
    private Dictionary<string, byte[]> Exported() =>
        _fileSystem.WrittenFiles.Where(f => InOutDir(f.Key)).ToDictionary(f => f.Key, f => f.Value);

    private static IOException DiskFullAt(string path) => new($"There is not enough space on the disk: '{path}'", DiskFull);

    private static IOException NetworkGoneAt(string path) => new($"The network name is no longer available: '{path}'", NetworkGone);

    [Fact]
    public async Task ExportToFolder_EveryWriteRefused_TheDialogNamesAFileAndTheCause()
    {
        var path = await CreatePackageFileAsync(3);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.WriteBytesError = p => new UnauthorizedAccessException($"Access to the path '{p}' is denied.");

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        Exported().Should().BeEmpty();
        WriteAttempts().Should().HaveCount(3, "three failures in a row do not stop the export");
        _ops.Messages.Should().ContainSingle();
        _ops.MessageTitles.Should().Equal("Export");
        var message = _ops.Messages[0];
        message.Should().StartWith($"3 of 3 files could not be written to {OutDir}.");
        var name = Path.GetFileName(OutFile(0));
        message.Should().Contain($"{name}: Access to the path '{OutFile(0)}' is denied.");
        message.Should().NotContain("stopped");
        vm.StatusMessage.Should().Be("Exported 0 resources (3 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_FiveFailuresInARowWithTheSameCause_StopsTheExport_AndSaysSo()
    {
        var path = await CreatePackageFileAsync(8);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        // The message of each failure names its file, so the messages differ; the cause (type and HResult) does not.
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        WriteAttempts().Should().Equal(Enumerable.Range(0, 5).Select(i => OutFile(i)), "the last three files are not tried");
        _ops.Messages.Should().ContainSingle();
        var message = _ops.Messages[0];
        message.Should().StartWith($"5 of 8 files could not be written to {OutDir}.");
        message.Should().Contain("The export stopped after 5 failures in a row with the same cause. 3 files were not tried.");
        message.Should().Contain($"{Path.GetFileName(OutFile(4))}: There is not enough space on the disk");
        vm.StatusMessage.Should().Be(
            "Export stopped after 5 failures in a row with the same cause. 0 of 8 files written; 3 not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_FailuresWithDifferentCauses_DoNotStopTheExport()
    {
        var path = await CreatePackageFileAsync(8);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        var writes = 0;
        _fileSystem.WriteBytesError = p => writes++ % 2 == 0 ? DiskFullAt(p) : NetworkGoneAt(p);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(8);
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("8 of 8 files could not be written")
            .And.NotContain("stopped");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_ASuccessBetweenFailures_ResetsTheCount()
    {
        var path = await CreatePackageFileAsync(9);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        var writes = 0;
        _fileSystem.WriteBytesError = p => writes++ == 4 ? null : DiskFullAt(p);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(9, "four failures, one file written, four failures");
        Exported().Keys.Should().Equal(OutFile(4));
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("8 of 9 files could not be written")
            .And.NotContain("stopped");
        vm.StatusMessage.Should().Be("Exported 1 resources (8 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_DamagedResources_AreReported_AndDoNotStopTheExport()
    {
        var path = await CreatePackageFileAsync(7, 0, 1, 2, 3, 4, 5);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        Exported().Keys.Should().Equal(OutFile(6));
        var message = _ops.Messages.Should().ContainSingle().Which;
        message.Should().StartWith($"6 of 7 files could not be written to {OutDir}.");
        message.Should().Contain($"{Path.GetFileName(OutFile(0))}: Unknown compression format");
        message.Should().NotContain("stopped");
        vm.StatusMessage.Should().Be("Exported 1 resources (6 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_ADamagedResourceBetweenWriteFailures_DoesNotResetTheCount()
    {
        // The damaged resource is never written, so it says nothing about the folder: the disk is still full.
        var path = await CreatePackageFileAsync(8, 2);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().Equal(OutFile(0), OutFile(1), OutFile(3), OutFile(4), OutFile(5));
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("6 of 8 files could not be written")
            .And.Contain("The export stopped after 5 failures in a row with the same cause. 2 files were not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_AFailedWriteThatCreatedTheFile_DeletesIt()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = p => p == OutFile(0) ? DiskFullAt(p) : null;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        Exported().Keys.Should().Equal([OutFile(1)], "the partial file of the failed write was deleted");
        _fileSystem.OperationLog.Should().Contain($"DeleteFile: {OutFile(0)}");
        _ops.Messages.Should().ContainSingle().Which.Should().NotContain("was there before").And.NotContain("still in the folder");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_AFailedOverwriteOfAFileThatWasThere_KeepsTheFile_AndTheDialogSaysItMayBePartial()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.SetupFile(OutFile(0), [1, 2, 3]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.Yes);
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = p => p == OutFile(0) ? DiskFullAt(p) : null;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        _ops.Calls.Should().Contain(nameof(_ops.AskOverwriteAsync));
        Exported().Should().ContainKey(OutFile(0), "a file that was there before the export is never deleted");
        _fileSystem.OperationLog.Should().NotContain($"DeleteFile: {OutFile(0)}");
        _ops.Messages.Should().ContainSingle().Which.Should().Contain(
            $"{Path.GetFileName(OutFile(0))}: There is not enough space on the disk: '{OutFile(0)}' " +
            "The file was there before and may now hold part of the new data.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_APartialFileThatCannotBeDeleted_TheDialogSaysItIsStillInTheFolder()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = p => p == OutFile(0) ? DiskFullAt(p) : null;
        _fileSystem.FailDelete = p => p == OutFile(0);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        _fileSystem.OperationLog.Should().Contain($"DeleteFile: {OutFile(0)}");
        Exported().Should().ContainKey(OutFile(0), "the delete failed");
        var message = _ops.Messages.Should().ContainSingle().Which;
        message.Should().Contain(
            $"{Path.GetFileName(OutFile(0))}: There is not enough space on the disk: '{OutFile(0)}' " +
            "A file with part of the data is still in the folder.");
        message.Should().NotContain("was there before");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_FiveFailedOverwritesOfReadOnlyFilesInARow_DoNotStopTheExport()
    {
        // A read-only or locked file fails on its own: the files after it can still be written.
        var path = await CreatePackageFileAsync(7);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        for (var i = 0; i < 6; i++) _fileSystem.SetupFile(OutFile(i), [1]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.YesToAll);
        var existing = Enumerable.Range(0, 6).Select(i => OutFile(i)).ToHashSet();
        _fileSystem.WriteBytesError = p => existing.Contains(p) ? new UnauthorizedAccessException($"Access to the path '{p}' is denied.") : null;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(7);
        Exported()[OutFile(6)].Should().HaveCount(400, "the new file after the failed overwrites is written");
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("6 of 7 files could not be written")
            .And.NotContain("stopped");
        vm.StatusMessage.Should().Be("Exported 1 resources (6 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_AFailedOverwriteBetweenWriteFailures_DoesNotResetTheCount()
    {
        var path = await CreatePackageFileAsync(7);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.SetupFile(OutFile(2), [1]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.Yes);
        _fileSystem.WriteBytesError = p => p == OutFile(2) ? new UnauthorizedAccessException($"Access to the path '{p}' is denied.") : DiskFullAt(p);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().Equal(Enumerable.Range(0, 6).Select(i => OutFile(i)),
            "files 0, 1, 3, 4 and 5 count; the refused overwrite of file 2 neither counts nor resets the count");
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("6 of 7 files could not be written")
            .And.Contain("The export stopped after 5 failures in a row with the same cause. 1 file was not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_YesToAll_FiveOverwritesInARowOnAFullDisk_StopTheExport()
    {
        // Each overwrite empties the old file and then fails: the cause is the folder, not the file.
        var path = await CreatePackageFileAsync(8);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        for (var i = 0; i < 8; i++) _fileSystem.SetupFile(OutFile(i), [1]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.YesToAll);
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().Equal(Enumerable.Range(0, 5).Select(i => OutFile(i)));
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("5 of 8 files could not be written")
            .And.Contain("The export stopped after 5 failures in a row with the same cause. 3 files were not tried.");
        vm.StatusMessage.Should().Be(
            "Export stopped after 5 failures in a row with the same cause. 0 of 8 files written; 3 not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_YesToAll_FiveSharingViolationsOnFilesThatWereThere_DoNotStopTheExport()
    {
        // A file that another program holds open fails on its own (Windows sharing violation 0x80070020).
        var path = await CreatePackageFileAsync(7);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        for (var i = 0; i < 6; i++) _fileSystem.SetupFile(OutFile(i), [1]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.YesToAll);
        var existing = Enumerable.Range(0, 6).Select(i => OutFile(i)).ToHashSet();
        _fileSystem.WriteBytesError = p => existing.Contains(p)
            ? new IOException($"The process cannot access the file '{p}' because it is being used by another process.", SharingViolation)
            : null;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(7);
        Exported()[OutFile(6)].Should().HaveCount(400);
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("6 of 7 files could not be written")
            .And.NotContain("stopped");
        vm.StatusMessage.Should().Be("Exported 1 resources (6 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_TheFifthFailureInARowIsTheLastFile_TheExportCompletes()
    {
        // Every file was tried, so the export did not stop.
        var path = await CreatePackageFileAsync(5);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(5);
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith($"5 of 5 files could not be written to {OutDir}.")
            .And.NotContain("stopped").And.NotContain("not tried");
        vm.StatusMessage.Should().Be("Exported 0 resources (5 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_ADamagedResourceWhoseFileWasThere_HasNoNoteAboutTheFile()
    {
        // The read fails before the write, so the file that was there is not touched.
        var path = await CreatePackageFileAsync(2, 0);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.SetupFile(OutFile(0), [1, 2, 3]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.Yes);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        _ops.Calls.Should().Contain(nameof(_ops.AskOverwriteAsync));
        Exported()[OutFile(0)].Should().Equal([1, 2, 3]);
        var message = _ops.Messages.Should().ContainSingle().Which;
        message.Should().Contain($"{Path.GetFileName(OutFile(0))}: Unknown compression format");
        message.Should().NotContain("was there before").And.NotContain("part of the data");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_FailuresInAFolderBelowTheProfile_DialogAndStoppedStatusHideTheProfile()
    {
        var marker = "ts4t-profile-" + Guid.NewGuid().ToString("N")[..12];
        var profile = Path.Combine(_tempDir, marker);
        Directory.CreateDirectory(profile);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        var folder = Path.Combine(profile, "Documents", "out");
        var shown = redactor.Redact(profile) + Path.DirectorySeparatorChar + "Documents" + Path.DirectorySeparatorChar + "out";

        var path = await CreatePackageFileAsync(4);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(folder);
        _fileSystem.WriteBytesError = DiskFullAt;
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        using (ErrorText.UseRedactor(redactor))
        {
            await vm.ExportToFolderCommand.ExecuteAsync(null);
        }

        _fileSystem.OperationLog.Should().Contain($"WriteAllBytesAsync: {OutFile(0, folder)}", "the export used the folder");
        var message = _ops.Messages.Should().ContainSingle().Which;
        message.Should().StartWith($"2 of 4 files could not be written to {shown}.");
        message.Should().Contain($"'{shown}{Path.DirectorySeparatorChar}{Path.GetFileName(OutFile(0))}'", "the cause is redacted too");
        message.Should().NotContain(marker);
        vm.StatusMessage.Should().Be($"Stopped. 0 of 4 files written to {shown} (2 errors).");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportResource_Single_AFailedWriteThatCreatedTheFile_DeletesIt()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(vm.Resources[0]);
        _ops.ExportFiles.Enqueue("/out/one.bin");
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportResourceCommand.ExecuteAsync(null);

        _fileSystem.WrittenFiles.Should().NotContainKey("/out/one.bin");
        vm.StatusMessage.Should().Be("Export error: There is not enough space on the disk: '/out/one.bin'");
        _ops.Messages.Should().BeEmpty("the single export keeps its status message");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportResource_Single_AFailedOverwriteOfAFileThatWasThere_KeepsTheFile()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(vm.Resources[0]);
        _fileSystem.SetupFile("/out/one.bin", [1, 2, 3]);
        _ops.ExportFiles.Enqueue("/out/one.bin");
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportResourceCommand.ExecuteAsync(null);

        _fileSystem.WrittenFiles.Should().ContainKey("/out/one.bin");
        _fileSystem.OperationLog.Should().NotContain("DeleteFile: /out/one.bin");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_FailuresAndStop_ShowTheFailuresInOneDialog()
    {
        var path = await CreatePackageFileAsync(4);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.WriteBytesError = DiskFullAt;
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        WriteAttempts().Should().HaveCount(2);
        vm.StatusMessage.Should().Be($"Stopped. 0 of 4 files written to {OutDir} (2 errors).");
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith($"2 of 4 files could not be written to {OutDir}.")
            .And.Contain("The export was stopped. 2 files were not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_FailuresAndAbandon_ShowTheFailuresInOneDialog()
    {
        var path = await CreatePackageFileAsync(4);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        _fileSystem.SetupFile(OutFile(1), [1]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.Abandon);
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        WriteAttempts().Should().Equal(OutFile(0));
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith($"1 of 4 files could not be written to {OutDir}.")
            .And.Contain("The export was stopped. 3 files were not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_TwelveFailedOverwritesOfFilesThatWereThere_TheUserCanCopyAllTwelve()
    {
        // GitHub issue 198: the dialog lists 10 files; the other 2 also may now hold part of the new data.
        var path = await CreatePackageFileAsync(12);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        for (var i = 0; i < 12; i++) _fileSystem.SetupFile(OutFile(i), [1]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.YesToAll);
        _fileSystem.WriteBytesError = p => new UnauthorizedAccessException($"Access to the path '{p}' is denied.");
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(12, "failed overwrites of read-only files do not stop the export");
        _ops.Calls.Should().NotContain(nameof(_ops.ShowMessageAsync));
        var (message, title, options) = _ops.Choices.Should().ContainSingle().Which;
        title.Should().Be("Export");
        options.Should().Equal("_Copy List", "Close");
        message.Should().StartWith($"12 of 12 files could not be written to {OutDir}.");
        message.Should().Contain(
            "\n...and 2 more. 2 of them can have left a file with part of the data in the folder.\n\n" +
            "Copy List puts the name and the cause of each failed file on the clipboard.");
        message.Should().NotContain(Path.GetFileName(OutFile(10)), "the dialog lists the first 10 files only");

        var clipboard = _clipboard.Text;
        clipboard.Should().NotBeNull();
        clipboard.Should().StartWith($"12 of 12 files could not be written to {OutDir}.");
        for (var i = 0; i < 12; i++)
        {
            clipboard.Should().Contain(
                $"{Path.GetFileName(OutFile(i))}: Access to the path '{OutFile(i)}' is denied. " +
                "The file was there before and may now hold part of the new data.");
        }
        clipboard.Should().NotContain("more.");
        vm.StatusMessage.Should().Be("Copied the list of 12 failed files to the clipboard. Exported 0 resources (12 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_TwelveFailures_TheUserCloses_NothingGoesToTheClipboard()
    {
        var path = await CreatePackageFileAsync(12);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        var writes = 0;
        _fileSystem.WriteBytesError = p => writes++ % 2 == 0 ? DiskFullAt(p) : NetworkGoneAt(p);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        _ops.Choices.Should().ContainSingle();
        _clipboard.Calls.Should().BeEmpty();
        _clipboard.Text.Should().BeNull();
        vm.StatusMessage.Should().Be("Exported 0 resources (12 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_PartialFilesPastTheTenth_AreCountedAndListedOnTheClipboard()
    {
        // The check for a partial file that could not be deleted is made for every failure, not only the listed ones.
        var path = await CreatePackageFileAsync(12);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        var writes = 0;
        _fileSystem.WriteBytesError = p => writes++ % 2 == 0 ? DiskFullAt(p) : NetworkGoneAt(p);
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.FailDelete = p => p == OutFile(11);
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        var message = _ops.Choices.Should().ContainSingle().Which.Message;
        message.Should().Contain("...and 2 more. 1 of them can have left a file with part of the data in the folder.");
        _clipboard.Text.Should().Contain(
            $"{Path.GetFileName(OutFile(11))}: The network name is no longer available: '{OutFile(11)}' " +
            "A file with part of the data is still in the folder.");
        _clipboard.Text.Should().NotContain($"'{OutFile(10)}' A file with part of the data", "the partial file was deleted");
        await vm.DisposeAsync();
    }

    /// <summary>Makes every write fail, with two causes in turn, so that the export does not stop.</summary>
    private void FailEveryWriteWithTwoCauses()
    {
        var writes = 0;
        _fileSystem.WriteBytesError = p => writes++ % 2 == 0 ? DiskFullAt(p) : NetworkGoneAt(p);
    }

    [Fact]
    public async Task ExportToFolder_CopyListFails_TheDialogComesBackWithTheCause_AndASecondCopyWorks()
    {
        var path = await CreatePackageFileAsync(12);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        FailEveryWriteWithTwoCauses();
        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), new TimeoutException("The clipboard is busy."));
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        _ops.Choices.Should().HaveCount(2);
        _ops.Choices[1].Message.Should().Be(
            "The list could not be copied to the clipboard: The clipboard is busy.\n\n" + _ops.Choices[0].Message);
        _ops.Choices[1].Options.Should().Equal("_Copy List", "Close");
        _clipboard.Text.Should().StartWith($"12 of 12 files could not be written to {OutDir}.")
            .And.Contain(Path.GetFileName(OutFile(11)));
        vm.StatusMessage.Should().Be("Copied the list of 12 failed files to the clipboard. Exported 0 resources (12 errors)");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportToFolder_CopyListFails_ThenClose_TheStatusSaysTheListWasNotCopied(bool noClipboard)
    {
        var path = await CreatePackageFileAsync(12);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        FailEveryWriteWithTwoCauses();
        // No clipboard: what the clipboard service throws then (issue #257).
        _clipboard.FailNext(nameof(IClipboardService.SetTextAsync), noClipboard
            ? new InvalidOperationException(ClipboardCall.NotAvailable)
            : new TimeoutException("The clipboard is busy."));
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        _ops.Choices.Should().HaveCount(2);
        _clipboard.Text.Should().BeNull();
        vm.StatusMessage.Should().Be(
            "The list of failed files could not be copied to the clipboard. Exported 0 resources (12 errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_CopyListAfterTheStopAfterFailures_KeepsTheStopInTheStatus()
    {
        var path = await CreatePackageFileAsync(20);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        // Two causes in turn for files 0 to 11 (file 11 fails on the network), then a full disk: files 12 to 16 make
        // 5 failures in a row with the same cause, and the export stops after file 16.
        var writes = 0;
        _fileSystem.WriteBytesError = p =>
        {
            var n = writes++;
            return n < 12 && n % 2 == 1 ? NetworkGoneAt(p) : DiskFullAt(p);
        };
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(17);
        _ops.Choices.Should().ContainSingle();
        _clipboard.Text.Should().NotBeNull();
        vm.StatusMessage.Should().Be(
            "Copied the list of 17 failed files to the clipboard. " +
            "Export stopped after 5 failures in a row with the same cause. 0 of 20 files written; 3 not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_CopyListAfterAUserStop_KeepsTheStopInTheStatus()
    {
        var path = await CreatePackageFileAsync(14);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        FailEveryWriteWithTwoCauses();
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 12) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(12);
        _ops.Choices.Should().ContainSingle();
        _clipboard.Text.Should().NotBeNull();
        vm.StatusMessage.Should().Be(
            $"Copied the list of 12 failed files to the clipboard. Stopped. 0 of 14 files written to {OutDir} (12 errors).");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_MoreFailuresThanKept_CopiesTheFirst_AndCountsAPartialFilePastThem()
    {
        var kept = ExportFailureReport.ExportFailuresKept;
        var count = kept + 2;
        var path = await CreatePackageFileAsync(count);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        FailEveryWriteWithTwoCauses();
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.FailDelete = p => p == OutFile(count - 1);
        _ops.ChoiceAnswers.Enqueue(0);
        _ops.ChoiceAnswer = 1;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        WriteAttempts().Should().HaveCount(count);
        var message = _ops.Choices.Should().ContainSingle().Which.Message;
        message.Should().Contain(
            $"...and {count - ExportFailureReport.ExportFailuresListed:N0} more. " +
            "1 of them can have left a file with part of the data in the folder.");
        _clipboard.Text!.TrimEnd().Should().EndWith("...and 2 more.");
        vm.StatusMessage.Should().Be(
            $"Copied the list of the first {kept:N0} of {count:N0} failed files to the clipboard. " +
            $"Exported 0 resources ({count:N0} errors)");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_TenFailures_ShowsAMessage_WithoutCopyList()
    {
        var path = await CreatePackageFileAsync(10);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue(OutDir);
        var writes = 0;
        _fileSystem.WriteBytesError = p => writes++ % 2 == 0 ? DiskFullAt(p) : NetworkGoneAt(p);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        _ops.Choices.Should().BeEmpty();
        _clipboard.Calls.Should().BeEmpty();
        _ops.Messages.Should().ContainSingle().Which.Should().NotContain("more").And.NotContain("Copy List");
        vm.StatusMessage.Should().Be("Exported 0 resources (10 errors)");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A log of <paramref name="count"/> failures of <c>f{i}.bin</c> with the cause <c>cause {i}</c>; failure
    /// <c>i</c> left <paramref name="leftover"/>(i), or nothing.
    /// </summary>
    private static ExportFailureReport.ExportFailureLog LogOf(int count, Func<int, ExportFailureReport.ExportLeftover>? leftover = null)
    {
        var log = new ExportFailureReport.ExportFailureLog();
        for (var i = 0; i < count; i++)
        {
            log.Record(new PackageFormatException($"cause {i}"), $"f{i}.bin", leftover?.Invoke(i) ?? ExportFailureReport.ExportLeftover.None);
        }
        return log;
    }

    /// <summary>
    /// The outcome of an export of <paramref name="total"/> files into <paramref name="folder"/> that ended as
    /// <paramref name="end"/> with the failures in <paramref name="log"/>: <paramref name="exported"/> of the files
    /// were written and <paramref name="notTried"/> were not tried. Only the status text reads the count of written
    /// files; the texts of the failure dialog and of its list do not, so those tests leave it at 0.
    /// </summary>
    private static ExportFailureReport.ExportOutcome OutcomeOf(
        string folder, int total, ExportFailureReport.ExportFailureLog log, ExportFailureReport.ExportEnd end, int notTried,
        int exported = 0) =>
        new(folder, total, exported, end, notTried, log);

    [Fact]
    public void ExportFailuresMessage_ListsTenFiles_ThenSaysHowManyMore()
    {
        var message = ExportFailureReport.ExportFailuresMessage(OutcomeOf(
            "/out", 20, LogOf(13), ExportFailureReport.ExportEnd.Completed, 0));

        message.Should().Be(
            "13 of 20 files could not be written to /out.\n\n" +
            string.Join("\n", Enumerable.Range(0, 10).Select(i => $"f{i}.bin: cause {i}")) +
            "\n...and 3 more.\n\nCopy List puts the name and the cause of each failed file on the clipboard.");
    }

    [Fact]
    public void ExportFailuresMessage_EveryFailureListed_SaysNoMore()
    {
        ExportFailureReport.ExportFailuresMessage(OutcomeOf("/out", 20, LogOf(3), ExportFailureReport.ExportEnd.Completed, 0))
            .Should().NotContain("more").And.NotContain("Copy List");
    }

    [Fact]
    public void ExportFailuresMessage_OneFileNotTried_IsSingular()
    {
        ExportFailureReport.ExportFailuresMessage(OutcomeOf("/out", 2, LogOf(1), ExportFailureReport.ExportEnd.Stopped, 1))
            .Should().Be("1 of 2 files could not be written to /out.\n\nThe export was stopped. 1 file was not tried.\n\nf0.bin: cause 0");
    }

    [Fact]
    public void ExportFailuresMessage_SeveralLeftoversPastTheList_ArePlural()
    {
        var log = LogOf(14, i => i switch
        {
            10 => ExportFailureReport.ExportLeftover.ExistedBefore,
            12 => ExportFailureReport.ExportLeftover.PartialFile,
            _ => ExportFailureReport.ExportLeftover.None,
        });

        ExportFailureReport.ExportFailuresMessage(OutcomeOf("/out", 20, log, ExportFailureReport.ExportEnd.Completed, 0))
            .Should().Contain("\n...and 4 more. 2 of them can have left a file with part of the data in the folder.\n\n");
    }

    [Fact]
    public void ExportFailuresMessage_OneLeftoverPastTheList_IsSingular()
    {
        var log = LogOf(13, i => i == 11 ? ExportFailureReport.ExportLeftover.ExistedBefore : ExportFailureReport.ExportLeftover.None);

        ExportFailureReport.ExportFailuresMessage(OutcomeOf("/out", 20, log, ExportFailureReport.ExportEnd.Completed, 0))
            .Should().Contain("\n...and 3 more. 1 of them can have left a file with part of the data in the folder.\n\n");
    }

    [Fact]
    public void ExportFailuresMessage_OneMoreFailure_WithALeftover_SaysIt()
    {
        var log = LogOf(11, i => i == 10 ? ExportFailureReport.ExportLeftover.ExistedBefore : ExportFailureReport.ExportLeftover.None);

        ExportFailureReport.ExportFailuresMessage(OutcomeOf("/out", 20, log, ExportFailureReport.ExportEnd.Completed, 0))
            .Should().Contain("\n...and 1 more. It can have left a file with part of the data in the folder.\n\n");
    }

    [Fact]
    public void ExportFailuresMessage_NoLeftoverPastTheList_HasNoSentenceAboutIt()
    {
        // The listed failures carry their own note; only those past the list are counted.
        var log = LogOf(12, i => i < 10 ? ExportFailureReport.ExportLeftover.ExistedBefore : ExportFailureReport.ExportLeftover.None);

        ExportFailureReport.ExportFailuresMessage(OutcomeOf("/out", 20, log, ExportFailureReport.ExportEnd.Completed, 0))
            .Should().Contain("\n...and 2 more.\n\nCopy List").And.NotContain("of them").And.NotContain("It can have");
    }

    [Fact]
    public void ExportFailuresMessage_MoreFailuresThanKept_SaysThatTheListHoldsTheFirst()
    {
        var kept = ExportFailureReport.ExportFailuresKept;

        ExportFailureReport.ExportFailuresMessage(OutcomeOf("/out", 5000, LogOf(kept + 1), ExportFailureReport.ExportEnd.Completed, 0))
            .Should().EndWith($"Copy List puts the name and the cause of the first {kept:N0} failed files on the clipboard.");
    }

    [Fact]
    public void ExportFailuresListText_ListsEveryKeptFailure_WithTheSummaryOfTheDialog()
    {
        var log = LogOf(12, i => i == 11 ? ExportFailureReport.ExportLeftover.PartialFile : ExportFailureReport.ExportLeftover.None);

        ExportFailureReport.ExportFailuresListText(OutcomeOf("/out", 20, log, ExportFailureReport.ExportEnd.StoppedAfterFailures, 8))
            .Should().Be(
                "12 of 20 files could not be written to /out.\n\n" +
                "The export stopped after 5 failures in a row with the same cause. 8 files were not tried.\n\n" +
                string.Join("\n", Enumerable.Range(0, 11).Select(i => $"f{i}.bin: cause {i}")) +
                "\nf11.bin: cause 11 A file with part of the data is still in the folder.");
    }

    [Fact]
    public void ExportFailuresListText_MoreFailuresThanKept_EndsWithHowManyMore()
    {
        var kept = ExportFailureReport.ExportFailuresKept;

        var text = ExportFailureReport.ExportFailuresListText(OutcomeOf(
            "/out", 5000, LogOf(kept + 3), ExportFailureReport.ExportEnd.Completed, 0));

        text.Should().EndWith($"\nf{kept - 1}.bin: cause {kept - 1}\n...and 3 more.");
        text.Should().StartWith($"{kept + 3:N0} of {5000:N0} files could not be written to /out.\n\nf0.bin: cause 0\n");
    }

    [Fact]
    public void ExportStatusText_Completed_SaysHowManyWereExported()
    {
        // 3 of 10 written, the others skipped with No: the count of written files is not derived from the others.
        ExportFailureReport.ExportStatusText(OutcomeOf("/out", 10, LogOf(0), ExportFailureReport.ExportEnd.Completed, 0, exported: 3))
            .Should().Be("Exported 3 resources to folder");
    }

    [Fact]
    public void ExportStatusText_CompletedWithFailures_SaysHowManyErrors()
    {
        ExportFailureReport.ExportStatusText(OutcomeOf("/out", 10, LogOf(2), ExportFailureReport.ExportEnd.Completed, 0, exported: 1234))
            .Should().Be($"Exported {1234:N0} resources (2 errors)");
    }

    [Fact]
    public void ExportStatusText_Abandoned_IsTheTextOfACompletedExport()
    {
        ExportFailureReport.ExportStatusText(OutcomeOf("/out", 10, LogOf(0), ExportFailureReport.ExportEnd.Abandoned, 6, exported: 4))
            .Should().Be("Exported 4 resources to folder");
        ExportFailureReport.ExportStatusText(OutcomeOf("/out", 10, LogOf(1), ExportFailureReport.ExportEnd.Abandoned, 6, exported: 3))
            .Should().Be("Exported 3 resources (1 errors)");
    }

    [Fact]
    public void ExportStatusText_Stopped_SaysHowManyOfHowManyWereWrittenToTheFolder()
    {
        ExportFailureReport.ExportStatusText(OutcomeOf("/out", 4, LogOf(0), ExportFailureReport.ExportEnd.Stopped, 2, exported: 2))
            .Should().Be("Stopped. 2 of 4 files written to /out.");
    }

    [Fact]
    public void ExportStatusText_StoppedWithFailures_SaysHowManyErrors_AndHidesTheProfile()
    {
        var marker = "ts4t-profile-" + Guid.NewGuid().ToString("N")[..12];
        var profile = Path.Combine(_tempDir, marker);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        var folder = Path.Combine(profile, "out");
        var shown = redactor.Redact(profile) + Path.DirectorySeparatorChar + "out";

        string text;
        using (ErrorText.UseRedactor(redactor))
        {
            text = ExportFailureReport.ExportStatusText(OutcomeOf(folder, 4, LogOf(2), ExportFailureReport.ExportEnd.Stopped, 1, exported: 1));
        }

        text.Should().Be($"Stopped. 1 of 4 files written to {shown} (2 errors).");
    }

    [Fact]
    public void ExportStatusText_StoppedAfterFailures_SaysWhyAndHowManyWereNotTried()
    {
        ExportFailureReport.ExportStatusText(OutcomeOf("/out", 20, LogOf(5), ExportFailureReport.ExportEnd.StoppedAfterFailures, 8, exported: 7))
            .Should().Be("Export stopped after 5 failures in a row with the same cause. 7 of 20 files written; 8 not tried.");
    }
}
