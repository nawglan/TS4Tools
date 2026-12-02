using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the busy state of the imports (issue #159): Import Packages (with and without auto-save), Import DBC and
/// its clean up, Batch Import of files, Paste of several resources and Import Thumbnails.
/// </summary>
/// <remarks>
/// Legacy s4pe runs its imports on the UI thread (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 104-826),
/// so nothing else can run during them and they cannot be stopped. These tests check that an import holds the busy
/// state (the commands that change, save, close or replace the package do nothing during it), that Stop ends it
/// between two items and keeps what it did, and that the message after a stop states the counts and the state of the
/// file. A batch is held between two items with the <see cref="MainWindowViewModel.BetweenItemsForTesting"/> seam.
/// </remarks>
public sealed class BusyImportTests : IDisposable
{
    private const uint StblType = 0x220557DA;
    private const uint ThumbType = 0x3C2A8647;
    private const uint DataType = 0x00B2D882;

    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-busyimport-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly bool _promptDbcAutosave = SettingsService.Instance.Settings.PromptDbcAutosave;

    public BusyImportTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        SettingsService.Instance.Settings.PromptDbcAutosave = _promptDbcAutosave;
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>The target package: <paramref name="resources"/> resources of type 0x00B2D882, instances 0x1000+.</summary>
    private async Task<string> CreateTargetAsync(int resources, string name = "test.package")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        for (var i = 0; i < resources; i++)
        {
            package.AddResource(new ResourceKey(DataType, 0, (ulong)(0x1000 + i)), new[] { (byte)i });
        }
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    /// <summary>Source packages for an import: source n holds one resource with instance 0x2000 + n.</summary>
    private async Task<List<string>> CreateSourcesAsync(int count)
    {
        var paths = new List<string>();
        for (var n = 1; n <= count; n++)
        {
            var path = Path.Combine(_tempDir, $"source{n}.package");
            await using var package = DbpfPackage.CreateNew();
            package.AddResource(SourceKey(n), new[] { (byte)n });
            await package.SaveAsAsync(path);
            paths.Add(path);
        }
        return paths;
    }

    private static ResourceKey SourceKey(int n) => new(DataType, 0, (ulong)(0x2000 + n));

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops };
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private static async Task<List<ResourceKey>> KeysOnDiskAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return [.. package.Resources.Select(e => e.Key)];
    }

    /// <summary>
    /// Runs the commands that must do nothing while an import holds the busy state, and checks that they are greyed
    /// out, refuse with <paramref name="refused"/> and change nothing.
    /// </summary>
    private async Task CheckDisabledCommandsDoNothingAsync(MainWindowViewModel vm, string refused, string otherPath)
    {
        var path = vm.PackagePath;
        var rows = vm.Resources.Count;
        var dirty = vm.IsPackageDirty;
        var batches = _ops.BatchesShown.Count;
        var details = _ops.DetailsShown.Count;
        var savePickers = _dialogs.SavePathRequests.Count;
        var dbcWarnings = _ops.DbcWarningsShown;

        vm.IsBusy.Should().BeTrue();
        vm.PasteResourceCommand.CanExecute(null).Should().BeFalse();
        vm.ImportFromPackageCommand.CanExecute(null).Should().BeFalse();
        vm.ImportDbcCommand.CanExecute(null).Should().BeFalse();
        vm.CleanUpDbcCommand.CanExecute(null).Should().BeFalse();
        vm.SaveCommand.CanExecute(null).Should().BeFalse();
        vm.SaveAsCommand.CanExecute(null).Should().BeFalse();
        vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();
        vm.ExportToFolderCommand.CanExecute(null).Should().BeFalse();

        // Execute does not check CanExecute: this is the second line of defense.
        _ops.ClipboardFiles = [otherPath];
        _ops.Packages.Enqueue([otherPath]);
        await vm.PasteResourceCommand.ExecuteAsync(null);
        await vm.ImportFromPackageCommand.ExecuteAsync(null);
        await vm.ImportResourceCommand.ExecuteAsync(null);
        await vm.ImportDbcCommand.ExecuteAsync(null);
        await vm.CleanUpDbcCommand.ExecuteAsync(null);
        await vm.ImportThumbnailCommand.ExecuteAsync(null);
        await vm.ImportDroppedFilesAsync([otherPath]);
        await vm.DuplicateResourceCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        (await vm.PrepareWindowCloseAsync()).Should().BeFalse();
        vm.StatusMessage.Should().EndWith("Close the window after it ends, or press Stop.");
        await vm.ExportToFolderCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be(refused);

        _ops.Packages.Should().ContainSingle("the picker of Import Packages was not shown");
        _ops.Packages.Clear();
        _ops.ClipboardFiles = [];
        _ops.DbcWarningsShown.Should().Be(dbcWarnings);
        _ops.BatchesShown.Should().HaveCount(batches);
        _ops.DetailsShown.Should().HaveCount(details);
        _dialogs.SavePathRequests.Should().HaveCount(savePickers, "Save As did not show its picker");
        vm.PackagePath.Should().Be(path);
        vm.Resources.Should().HaveCount(rows);
        vm.IsPackageDirty.Should().Be(dirty);
    }

    #region Import Packages

    [Fact]
    public async Task ImportPackages_HoldsTheState_ReportsProgress_AndDisabledCommandsDoNothing()
    {
        var sources = await CreateSourcesAsync(3);
        var path = await CreateTargetAsync(1);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        vm.SelectedResources.Add(vm.Resources[0]);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;

        var checkedOnce = false;
        vm.BetweenItemsForTesting = async busy =>
        {
            if (checkedOnce) return;
            checkedOnce = true;
            busy.Completed.Should().Be(1);
            vm.ProgressText.Should().Be("Importing: 1 of 3 packages");
            vm.CanStopBusy.Should().BeTrue();
            vm.Resources.Should().HaveCount(2, "the first source package only");
            await CheckDisabledCommandsDoNothingAsync(vm, "Importing 1 of 3. Wait, or press Stop.", otherPath);
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        checkedOnce.Should().BeTrue();
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Imported 3 resource(s)");
        vm.Resources.Select(r => r.Key).Should().Contain([SourceKey(1), SourceKey(2), SourceKey(3)]);
        _ops.Messages.Should().BeEmpty("an import that was not stopped shows no dialog");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_StopBetweenTwoSources_KeepsTheSourcesBefore_AndTheMessageStatesTheCounts()
    {
        var sources = await CreateSourcesAsync(4);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.Resources.Select(r => r.Key).Should().Contain([SourceKey(1), SourceKey(2)]);
        vm.Resources.Select(r => r.Key).Should().NotContain([SourceKey(3), SourceKey(4)]);
        vm.IsPackageDirty.Should().BeTrue();
        vm.StatusMessage.Should().Be("Stopped. 2 of 4 source packages imported.");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 2 of 4 source packages imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
        (await KeysOnDiskAsync(path)).Should().ContainSingle("nothing was written to the file");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_StoppedBeforeAnySourceWasImported_SaysSoInTheStatusBarOnly()
    {
        var sources = await CreateSourcesAsync(2);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        _ops.WhileYesNoCancelIsShown = () =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Stopped. 0 of 2 source packages imported.");
        _ops.Messages.Should().BeEmpty("the package did not change, so no dialog is shown");
        vm.Resources.Should().ContainSingle();
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_AutoSave_StopDuringTheSaveOfTheFourth_ReportsWhichSourcesWereSaved()
    {
        var sources = await CreateSourcesAsync(5);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        var saves = 0;
        vm.SaveStartingForTesting = _ =>
        {
            saves++;
            vm.IsSaving.Should().BeTrue();
            if (saves == 4) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        saves.Should().Be(4);
        vm.IsBusy.Should().BeFalse();
        vm.IsSaving.Should().BeFalse();
        vm.StatusMessage.Should().Be("Stopped. 4 of 5 source packages imported.");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 4 of 5 source packages imported.\n\n" +
            "3 of 5 source packages were imported and saved to the file. " +
            "The resources of the 4th package are in the package but are not saved.");
        vm.Resources.Select(r => r.Key).Should().Contain(SourceKey(4));
        vm.Resources.Select(r => r.Key).Should().NotContain(SourceKey(5));
        vm.IsPackageDirty.Should().BeTrue();

        // The file holds the first three source packages: the save of the fourth was stopped.
        var onDisk = await KeysOnDiskAsync(path);
        onDisk.Should().Contain([SourceKey(1), SourceKey(2), SourceKey(3)]);
        onDisk.Should().NotContain(SourceKey(4));
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_AutoSave_StopBetweenTwoSources_AllImportedSourcesAreSaved()
    {
        var sources = await CreateSourcesAsync(5);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        vm.BetweenItemsForTesting = busy =>
        {
            vm.IsSaving.Should().BeFalse("Stop takes effect after the save of a source package");
            if (busy.Completed == 3) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 3 of 5 source packages imported.\n\n3 of 5 source packages were imported and saved to the file.");
        vm.IsPackageDirty.Should().BeFalse();
        (await KeysOnDiskAsync(path)).Should().Contain([SourceKey(1), SourceKey(2), SourceKey(3)]);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_SaveAsCannotStart_AndTheImportImportsEverySource()
    {
        // Before #159 a Save As during the import changed the package session for a moment, and the import stopped by
        // mistake ("the package is no longer open") and dropped the resources it had read.
        var sources = await CreateSourcesAsync(3);
        var path = await CreateTargetAsync(1);
        var newPath = Path.Combine(_tempDir, "new.package");
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        _dialogs.SavePaths.Enqueue(newPath);
        var refusals = new List<string>();
        vm.BetweenItemsForTesting = async _ =>
        {
            vm.SaveAsCommand.CanExecute(null).Should().BeFalse();
            await vm.SaveAsCommand.ExecuteAsync(null);
            refusals.Add(vm.StatusMessage);
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        refusals.Should().Equal("Importing 1 of 3. Wait, or press Stop.", "Importing 2 of 3. Wait, or press Stop.");
        _dialogs.SavePathRequests.Should().BeEmpty("Save As did not show its picker");
        File.Exists(newPath).Should().BeFalse();
        vm.PackagePath.Should().Be(path);
        vm.StatusMessage.Should().Be("Imported 3 resource(s)");
        vm.Resources.Select(r => r.Key).Should().Contain([SourceKey(1), SourceKey(2), SourceKey(3)]);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_AutoSave_ExportCannotStart_AndTheImportImportsAndSavesEverySource()
    {
        // Before #159 an export that ran when the import reached its auto-save refused the save, and the import ended
        // after the current source package with a success message.
        var settings = SettingsService.Instance.Settings;
        var exportPath = settings.LastExportPath;
        try
        {
            var sources = await CreateSourcesAsync(3);
            var path = await CreateTargetAsync(1);
            var vm = await OpenAsync(path);
            vm.SelectedResources.Add(vm.Resources[0]);
            _ops.Packages.Enqueue(sources);
            _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
            _ops.ExportFolders.Enqueue("/out");
            var tries = 0;
            async Task TryExportAsync()
            {
                tries++;
                vm.ExportToFolderCommand.CanExecute(null).Should().BeFalse();
                vm.ExportToPackageCommand.CanExecute(null).Should().BeFalse();
                await vm.ExportToFolderCommand.ExecuteAsync(null);
                await vm.ExportToPackageCommand.ExecuteAsync(null);
            }
            vm.SaveStartingForTesting = _ => TryExportAsync();
            vm.BetweenItemsForTesting = _ => TryExportAsync();

            await vm.ImportFromPackageCommand.ExecuteAsync(null);

            tries.Should().Be(5, "three saves and two points between source packages");
            _ops.ExportFolders.Should().ContainSingle("the export did not show its folder picker");
            _ops.ExportStartFolders.Should().BeEmpty();
            _fileSystem.WrittenFiles.Keys.Should().NotContain(k => k.StartsWith("/out"), "nothing was exported");
            vm.StatusMessage.Should().Be("Imported 3 resource(s)");
            vm.IsPackageDirty.Should().BeFalse("the last source package was saved too");
            (await KeysOnDiskAsync(path)).Should().Contain([SourceKey(1), SourceKey(2), SourceKey(3)]);
            await vm.DisposeAsync();
        }
        finally
        {
            settings.LastExportPath = exportPath;
        }
    }

    [Fact]
    public async Task ImportPackages_CloseDuringTheBatchDialog_IsRefused_AndTheImportGoesOn()
    {
        // The import takes the busy state right after its file picker, before its batch dialog. Before #159 a close
        // while that dialog was shown stopped the import ("the package is no longer open").
        var sources = await CreateSourcesAsync(1);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        string? status = null;
        _ops.WhileImportBatchIsShown = async () =>
        {
            await vm.ClosePackageCommand.ExecuteAsync(null);
            status = vm.StatusMessage;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        status.Should().Be("Importing. Wait, or press Stop.");
        vm.HasOpenPackage.Should().BeTrue();
        vm.StatusMessage.Should().Be("Imported 1 resource(s)");
        vm.Resources.Select(r => r.Key).Should().Contain(SourceKey(1));
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_BatchDialogCancelled_ReleasesTheStateAndKeepsTheStatus()
    {
        var sources = await CreateSourcesAsync(1);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        vm.StatusMessage = "before";
        _ops.Packages.Enqueue(sources);
        _ops.OnImportBatch = _ =>
        {
            vm.IsBusy.Should().BeTrue();
            return false;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("before");
        vm.Resources.Should().ContainSingle();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceFromPackages_StopBetweenTwoSources_KeepsTheReplacementsBefore()
    {
        var path = await CreateTargetAsync(0);
        await using (var target = DbpfPackage.CreateNew())
        {
            target.AddResource(SourceKey(1), new byte[] { 0 });
            target.AddResource(SourceKey(2), new byte[] { 0 });
            await target.SaveAsAsync(path);
        }
        var sources = await CreateSourcesAsync(2);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        _ops.Packages.Enqueue(sources);
        vm.BetweenItemsForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);

        vm.Resources.Count(r => r.Key == SourceKey(1) && r.IsDeleted).Should().Be(1, "the first source replaced its resource");
        vm.Resources.Count(r => r.Key == SourceKey(2)).Should().Be(1, "the second source was not imported");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 1 of 2 source packages imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
        await vm.DisposeAsync();
    }

    #endregion

    #region Import DBC

    /// <summary>A DBC source: one string table with the shared key and the string <paramref name="n"/>.</summary>
    private async Task<List<string>> CreateDbcSourcesAsync(int count, int tables = 1)
    {
        var paths = new List<string>();
        for (var n = 1; n <= count; n++)
        {
            var path = Path.Combine(_tempDir, $"dbc{n}.package");
            await using var package = DbpfPackage.CreateNew();
            for (var t = 0; t < tables; t++)
            {
                var key = new ResourceKey(StblType, 0, (ulong)(0x5000 + t));
                var stbl = new StblResource(key, ReadOnlyMemory<byte>.Empty);
                stbl.Add((uint)n, $"value {n}");
                package.AddResource(key, stbl.Data);
            }
            await package.SaveAsAsync(path);
            paths.Add(path);
        }
        return paths;
    }

    private static int LiveStringTables(MainWindowViewModel vm) =>
        vm.Resources.Count(r => r.Key.ResourceType == StblType && !r.IsDeleted);

    [Fact]
    public async Task ImportDbc_StopBeforeTheCleanUp_SaysTheTablesAreNotMerged_AndTheCleanUpCommandMergesThem()
    {
        var sources = await CreateDbcSourcesAsync(3);
        var path = await CreateTargetAsync(0);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        SettingsService.Instance.Settings.PromptDbcAutosave = true;
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        _ops.Packages.Enqueue(sources);
        vm.BetweenItemsForTesting = async busy =>
        {
            if (busy.Completed != 2) return;
            vm.ProgressText.Should().Be("Importing: 2 of 3 packages");
            await CheckDisabledCommandsDoNothingAsync(vm, "Importing 2 of 3. Wait, or press Stop.", otherPath);
            vm.StopBusyCommand.Execute(null);
        };

        await vm.ImportDbcCommand.ExecuteAsync(null);

        LiveStringTables(vm).Should().Be(2, "two sources were imported and their tables are not merged");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 2 of 3 source packages imported.\n\n" +
            "The package has unsaved changes. Nothing was written to the file.\n\n" +
            "The DBC clean up did not run: duplicate string tables are not merged. " +
            "To merge them, use Resource > Clean Up DBC Import.");

        vm.BetweenItemsForTesting = null;
        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        LiveStringTables(vm).Should().Be(1);
        vm.StatusMessage.Should().Be("DBC clean up finished");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportDbc_StopDuringTheCleanUp_SaysHowManyTablesWereMerged()
    {
        var sources = await CreateDbcSourcesAsync(2, tables: 3);
        var path = await CreateTargetAsync(0);
        var vm = await OpenAsync(path);
        SettingsService.Instance.Settings.PromptDbcAutosave = true;
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        _ops.Packages.Enqueue(sources);
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Unit != "string tables") return Task.CompletedTask;
            vm.ProgressText.Should().Be($"Cleaning up: {busy.Completed} of 3 string tables");
            if (busy.Completed == 1) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportDbcCommand.ExecuteAsync(null);

        LiveStringTables(vm).Should().Be(1 + 2 * 2, "one key is merged, the two others still have two tables each");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 1 of 3 duplicate string tables merged.\n\n" +
            "2 of 2 source packages were imported. The package has unsaved changes. Nothing was written to the file.\n\n" +
            "The DBC clean up did not finish: the other duplicate string tables are not merged. " +
            "To finish it, use Resource > Clean Up DBC Import.");

        vm.BetweenItemsForTesting = null;
        await vm.CleanUpDbcCommand.ExecuteAsync(null);
        LiveStringTables(vm).Should().Be(3);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CleanUpDbc_StopBetweenTwoKeys_KeepsTheKeysBefore_AndStatesTheCounts()
    {
        // Three sources with two tables each; the import is stopped before the third source, so each key has two
        // tables that are not merged.
        var sources = await CreateDbcSourcesAsync(3, tables: 2);
        var path = await CreateTargetAsync(0);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        SettingsService.Instance.Settings.PromptDbcAutosave = true;
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        _ops.Packages.Enqueue(sources);
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };
        await vm.ImportDbcCommand.ExecuteAsync(null);
        LiveStringTables(vm).Should().Be(4);
        _ops.Messages.Clear();

        vm.BetweenItemsForTesting = async busy =>
        {
            vm.ProgressText.Should().Be("Cleaning up: 1 of 2 string tables");
            await CheckDisabledCommandsDoNothingAsync(vm, "Cleaning up 1 of 2. Wait, or press Stop.", otherPath);
            vm.StopBusyCommand.Execute(null);
        };
        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        LiveStringTables(vm).Should().Be(1 + 2, "the first key was merged before the stop");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 1 of 2 duplicate string tables merged.\n\n" +
            "The package has unsaved changes. Nothing was written to the file. " +
            "The other duplicate string tables are not merged.");
        await vm.DisposeAsync();
    }

    #endregion

    #region Files, paste, thumbnails

    [Fact]
    public async Task BatchImportFiles_StopBetweenTwoFiles_KeepsTheFilesBefore_AndDisabledCommandsDoNothing()
    {
        var path = await CreateTargetAsync(1);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        var files = new List<string>();
        for (var n = 1; n <= 4; n++)
        {
            var file = "/batch/" + Tgin.From(SourceKey(n)).ToFileName();
            _fileSystem.SetupFile(file, [(byte)n]);
            files.Add(file);
        }
        _ops.ImportFiles.Enqueue(files);
        vm.BetweenItemsForTesting = async busy =>
        {
            if (busy.Completed == 1)
            {
                vm.ProgressText.Should().Be("Importing: 1 of 4 files");
                await CheckDisabledCommandsDoNothingAsync(vm, "Importing 1 of 4. Wait, or press Stop.", otherPath);
            }
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
        };

        await vm.ImportResourceCommand.ExecuteAsync(null);

        vm.Resources.Select(r => r.Key).Should().Contain([SourceKey(1), SourceKey(2)]);
        vm.Resources.Select(r => r.Key).Should().NotContain([SourceKey(3), SourceKey(4)]);
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 2 of 4 files imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task BatchImportFiles_StopDuringThePackages_ImportsNoOtherFile()
    {
        var sources = await CreateSourcesAsync(2);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        var file = "/batch/" + Tgin.From(SourceKey(9)).ToFileName();
        _fileSystem.SetupFile(file, [9]);
        foreach (var source in sources) _fileSystem.SetupFile(source, []);
        _ops.ImportFiles.Enqueue([.. sources, file]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        vm.BetweenItemsForTesting = _ =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportResourceCommand.ExecuteAsync(null);

        vm.Resources.Select(r => r.Key).Should().Contain(SourceKey(1));
        vm.Resources.Select(r => r.Key).Should().NotContain([SourceKey(2), SourceKey(9)]);
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 1 of 2 source packages imported. The other file was not imported.\n\n" +
            "The package has unsaved changes. Nothing was written to the file.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task PasteSeveral_StopBetweenTwoResources_KeepsTheResourcesBefore_AndDisabledCommandsDoNothing()
    {
        var path = await CreateTargetAsync(4);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.BetweenItemsForTesting = async busy =>
        {
            if (busy.Completed == 1)
            {
                vm.ProgressText.Should().Be("Pasting: 1 of 4 resources");
                await CheckDisabledCommandsDoNothingAsync(vm, "Pasting 1 of 4. Wait, or press Stop.", otherPath);
            }
            if (busy.Completed == 3) vm.StopBusyCommand.Execute(null);
        };

        await vm.PasteResourceCommand.ExecuteAsync(null);

        vm.Resources.Should().HaveCount(7, "three copies were pasted before the stop");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 3 of 4 resources pasted.\n\nThe package has unsaved changes. Nothing was written to the file.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportThumbnails_StopBetweenTwoThumbnails_KeepsTheThumbnailsBefore_AndDisabledCommandsDoNothing()
    {
        var path = await CreateTargetAsync(1);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        _ops.ThumbnailFiles = [("one.png", new byte[] { 1 }), ("two.png", new byte[] { 2 }), ("three.png", new byte[] { 3 })];
        _ops.OnImportBatch = b => { b.Settings.UseName = false; return true; };
        vm.BetweenItemsForTesting = async busy =>
        {
            if (busy.Completed != 1) return;
            vm.ProgressText.Should().Be("Importing: 1 of 3 thumbnails");
            await CheckDisabledCommandsDoNothingAsync(vm, "Importing 1 of 3. Wait, or press Stop.", otherPath);
            vm.StopBusyCommand.Execute(null);
        };

        await vm.ImportThumbnailCommand.ExecuteAsync(null);

        vm.Resources.Count(r => r.Key.ResourceType == ThumbType).Should().Be(1);
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 1 of 3 thumbnails imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
        await vm.DisposeAsync();
    }

    #endregion

    [Fact]
    public async Task ImportHelpers_WhileAnotherOperationHoldsTheState_RefuseInOneWay()
    {
        // Before #159 a nested import helper refused after a dialog (EnsureWritable) or waited (ImportStreamAsync).
        // Now every import entry point refuses at its start with the status of the operation that runs.
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        var file = "/single/" + Tgin.From(SourceKey(1)).ToFileName();
        _fileSystem.SetupFile(file, [1]);
        _fileSystem.SetupFile("/single/image.dds", [1]);

        using (var busy = vm.TryBeginBusy("Duplicating", "resources")!)
        {
            busy.Report(1, 2);
            const string refused = "Duplicating 1 of 2. Wait, or press Stop.";

            await vm.ImportSingleFileAsync(file, "test");
            vm.StatusMessage.Should().Be(refused);
            vm.StatusMessage = string.Empty;
            await vm.ImportBatchFilesAsync([file], "test");
            vm.StatusMessage.Should().Be(refused);
            vm.StatusMessage = string.Empty;
            await vm.ImportDdsAsDstFileAsync("/single/image.dds");
            vm.StatusMessage.Should().Be(refused);
            vm.StatusMessage = string.Empty;
            await vm.ImportThumbnailsAsync([("one.png", new byte[] { 1 })]);
            vm.StatusMessage.Should().Be(refused);
            vm.StatusMessage = string.Empty;
            await vm.ImportFromPackagesAsync("test");
            vm.StatusMessage.Should().Be(refused);
        }

        _ops.DetailsShown.Should().BeEmpty();
        _ops.BatchesShown.Should().BeEmpty();
        vm.Resources.Should().ContainSingle();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportSingleFile_HoldsTheStateWithNoStop_ThenImports()
    {
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        var file = "/single/" + Tgin.From(SourceKey(1)).ToFileName();
        _fileSystem.SetupFile(file, [1, 2, 3]);
        var sawBusy = false;
        _ops.OnResourceDetails = _ =>
        {
            sawBusy = vm.IsBusy && !vm.CanStopBusy && !vm.SaveCommand.CanExecute(null);
            return true;
        };

        await vm.ImportSingleFileAsync(file, "test");

        sawBusy.Should().BeTrue("one item is never cut off, so Stop is not offered");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Imported 3 bytes");
        vm.Resources.Select(r => r.Key).Should().Contain(SourceKey(1));
        await vm.DisposeAsync();
    }
}
