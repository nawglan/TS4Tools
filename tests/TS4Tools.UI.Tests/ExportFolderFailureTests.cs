using AwesomeAssertions;
using TS4Tools.Package;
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

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-exportfail-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly string? _savedExportPath = SettingsService.Instance.Settings.LastExportPath;

    public ExportFolderFailureTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        SettingsService.Instance.Settings.LastExportPath = _savedExportPath;
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static ResourceKey KeyOf(int index) => new(ResourceType, 0, (ulong)(0x1000 + index));

    /// <summary>The export file name of resource <paramref name="index"/> in the folder "/out".</summary>
    private static string OutFile(int index) => "/out/" + Tgin.From(KeyOf(index)).ToFileName();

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
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        return vm;
    }

    /// <summary>The paths that the export tried to write in the folder "/out", in order.</summary>
    private List<string> WriteAttempts() =>
        _fileSystem.OperationLog.Where(o => o.StartsWith("WriteAllBytesAsync: /out/", StringComparison.Ordinal))
            .Select(o => o["WriteAllBytesAsync: ".Length..]).ToList();

    private Dictionary<string, byte[]> Exported() =>
        _fileSystem.WrittenFiles.Where(f => f.Key.StartsWith("/out", StringComparison.Ordinal))
            .ToDictionary(f => f.Key, f => f.Value);

    private static IOException DiskFullAt(string path) => new($"There is not enough space on the disk: '{path}'", DiskFull);

    private static IOException NetworkGoneAt(string path) => new($"The network name is no longer available: '{path}'", NetworkGone);

    [Fact]
    public async Task ExportToFolder_EveryWriteRefused_TheDialogNamesAFileAndTheCause()
    {
        var path = await CreatePackageFileAsync(3);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");
        _fileSystem.WriteBytesError = p => new UnauthorizedAccessException($"Access to the path '{p}' is denied.");

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        Exported().Should().BeEmpty();
        WriteAttempts().Should().HaveCount(3, "three failures in a row do not stop the export");
        _ops.Messages.Should().ContainSingle();
        _ops.MessageTitles.Should().Equal("Export");
        var message = _ops.Messages[0];
        message.Should().StartWith("3 of 3 files could not be written to /out.");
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
        _ops.ExportFolders.Enqueue("/out");
        // The message of each failure names its file, so the messages differ; the cause (type and HResult) does not.
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        WriteAttempts().Should().Equal(Enumerable.Range(0, 5).Select(OutFile), "the last three files are not tried");
        _ops.Messages.Should().ContainSingle();
        var message = _ops.Messages[0];
        message.Should().StartWith("5 of 8 files could not be written to /out.");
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
        _ops.ExportFolders.Enqueue("/out");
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
        _ops.ExportFolders.Enqueue("/out");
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
        _ops.ExportFolders.Enqueue("/out");

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        Exported().Keys.Should().Equal(OutFile(6));
        var message = _ops.Messages.Should().ContainSingle().Which;
        message.Should().StartWith("6 of 7 files could not be written to /out.");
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
        _ops.ExportFolders.Enqueue("/out");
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
        _ops.ExportFolders.Enqueue("/out");
        _fileSystem.FailedWriteLeavesPartialFile = true;
        _fileSystem.WriteBytesError = p => p == OutFile(0) ? DiskFullAt(p) : null;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        Exported().Keys.Should().Equal([OutFile(1)], "the partial file of the failed write was deleted");
        _fileSystem.OperationLog.Should().Contain($"DeleteFile: {OutFile(0)}");
        _ops.Messages.Should().ContainSingle().Which.Should().NotContain("was there before");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_AFailedOverwriteOfAFileThatWasThere_KeepsTheFile_AndTheDialogSaysItMayBePartial()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");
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
        _ops.ExportFolders.Enqueue("/out");
        _fileSystem.WriteBytesError = DiskFullAt;
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        WriteAttempts().Should().HaveCount(2);
        vm.StatusMessage.Should().Be("Stopped. 0 of 4 files written to /out (2 errors).");
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("2 of 4 files could not be written to /out.")
            .And.Contain("The export was stopped. 2 files were not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_FailuresAndAbandon_ShowTheFailuresInOneDialog()
    {
        var path = await CreatePackageFileAsync(4);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");
        _fileSystem.SetupFile(OutFile(1), [1]);
        _ops.OverwriteAnswers.Enqueue(OverwritePromptResult.Abandon);
        _fileSystem.WriteBytesError = DiskFullAt;

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        WriteAttempts().Should().Equal(OutFile(0));
        _ops.Messages.Should().ContainSingle().Which.Should().StartWith("1 of 4 files could not be written to /out.")
            .And.Contain("The export was stopped. 3 files were not tried.");
        await vm.DisposeAsync();
    }

    [Fact]
    public void ExportFailuresMessage_ListsTenFiles_ThenSaysHowManyMore()
    {
        var failures = Enumerable.Range(0, 13)
            .Select(i => new MainWindowViewModel.ExportFailure($"f{i}.bin", $"cause {i}", ExistedBefore: false)).ToList();

        var message = MainWindowViewModel.ExportFailuresMessage("/out", 20, failures, MainWindowViewModel.ExportEnd.Completed, 0);

        message.Should().Be(
            "13 of 20 files could not be written to /out.\n\n" +
            string.Join("\n", Enumerable.Range(0, 10).Select(i => $"f{i}.bin: cause {i}")) +
            "\n...and 3 more.");
    }

    [Fact]
    public void ExportFailuresMessage_OneFileNotTried_IsSingular()
    {
        var failures = new[] { new MainWindowViewModel.ExportFailure("a.bin", "cause", ExistedBefore: false) };

        MainWindowViewModel.ExportFailuresMessage("/out", 2, failures, MainWindowViewModel.ExportEnd.Stopped, 1)
            .Should().Be("1 of 2 files could not be written to /out.\n\nThe export was stopped. 1 file was not tried.\n\na.bin: cause");
    }
}
