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
    private readonly FakeClipboardService _clipboard;
    private readonly bool _promptDbcAutosave = SettingsService.Instance.Settings.PromptDbcAutosave;

    public BusyImportTests()
    {
        // One list of calls for the dialogs and the clipboard: a refused command must make no call of either.
        _clipboard = new FakeClipboardService(_ops.Calls);
        Directory.CreateDirectory(_tempDir);
    }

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
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops, Clipboard = _clipboard };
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
        var calls = _ops.Calls.Count;

        vm.IsBusy.Should().BeTrue();
        vm.PasteResourceCommand.CanExecute(null).Should().BeFalse();
        vm.ImportFromPackageCommand.CanExecute(null).Should().BeFalse();
        vm.ImportDbcCommand.CanExecute(null).Should().BeFalse();
        vm.CleanUpDbcCommand.CanExecute(null).Should().BeFalse();
        vm.MergePackagesCommand.CanExecute(null).Should().BeFalse();
        vm.ReplaceFromPackagesCommand.CanExecute(null).Should().BeFalse();
        vm.SaveCommand.CanExecute(null).Should().BeFalse();
        vm.SaveAsCommand.CanExecute(null).Should().BeFalse();
        vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();
        vm.ExportToFolderCommand.CanExecute(null).Should().BeFalse();

        // Execute does not check CanExecute: this is the second line of defense.
        // The pickers have answers queued, so that a command that got past its check would import something.
        _clipboard.Files = [otherPath];
        _ops.Packages.Enqueue([otherPath]);
        _ops.ImportFiles.Enqueue([otherPath]);
        _ops.ThumbnailFiles = [("other.png", new byte[] { 1 })];
        await vm.PasteResourceCommand.ExecuteAsync(null);
        await vm.ImportFromPackageCommand.ExecuteAsync(null);
        await vm.MergePackagesCommand.ExecuteAsync(null);
        await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);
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

        _ops.Calls.Skip(calls).Should().BeEmpty("no command showed a picker or a dialog, or read the clipboard");
        _ops.Packages.Should().ContainSingle("the picker of Import Packages was not shown");
        _ops.Packages.Clear();
        _ops.ImportFiles.Clear();
        _ops.ThumbnailFiles = [];
        _clipboard.Files = [];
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
    public async Task ImportPackages_ALargeSource_YieldsToTheWindowWhileItIsAdded_AndAStopThereEndsAfterTheSource()
    {
        // Issue #173 point 2: the resources of one source are added with no await, so the window did not repaint
        // until the source was done. The add now yields from time to time, with no stop check inside one source.
        var big = Path.Combine(_tempDir, "big.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            for (var n = 0; n < 5; n++) package.AddResource(new ResourceKey(DataType, 0, (ulong)(0x3000 + n)), new[] { (byte)n });
            await package.SaveAsAsync(big);
        }
        var sources = await CreateSourcesAsync(1);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue([big, .. sources]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        vm.BusyYieldInterval = TimeSpan.Zero;
        var rowsAtYields = new List<int>();
        vm.YieldForTesting = _ =>
        {
            rowsAtYields.Add(vm.Resources.Count);
            if (rowsAtYields.Count == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        rowsAtYields.Should().Contain(rows => rows > 1 && rows < 6, "the window gets turns while the source is added");
        vm.Resources.Should().HaveCount(6, "the source of the stop is added as a whole, the next one is not");
        vm.Resources.Select(r => r.Key).Should().NotContain(SourceKey(1));
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 1 of 2 source packages imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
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
            // Stop is not offered while the question waits for an answer (issue #319). The holder is stopped directly:
            // the rule under test is that a stop before the first source package ends the import there.
            vm.CanStopBusy.Should().BeFalse();
            vm.BusyStateForTesting.Holder!.RequestStop();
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
    public async Task ImportPackages_AutoSave_OnAPackageWithNoFile_SavesAsOnce_AndImportsTheOtherSourcesIntoTheSavedPackage()
    {
        // The first auto-save of a package with no file is a Save As inside the busy state: the package is saved to
        // the chosen file and opened again from it, in the middle of the import. The sources after it must go into
        // the package that was opened again, and each later auto-save must write the chosen file.
        var sources = await CreateSourcesAsync(3);
        var saved = Path.Combine(_tempDir, "saved.package");
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops, Clipboard = _clipboard };
        await vm.NewPackageCommand.ExecuteAsync(null);
        _dialogs.SavePaths.Enqueue(saved);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        _dialogs.SavePathRequests.Should().ContainSingle("only the first auto-save asks for a file");
        _ops.Messages.Should().BeEmpty("the import was not stopped and no save failed");
        vm.PackagePath.Should().Be(saved);
        vm.IsPackageDirty.Should().BeFalse();
        vm.Resources.Select(r => r.Key).Should().BeEquivalentTo([SourceKey(1), SourceKey(2), SourceKey(3)]);
        (await KeysOnDiskAsync(saved)).Should().BeEquivalentTo([SourceKey(1), SourceKey(2), SourceKey(3)]);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportDbc_AutoSave_OnAPackageWithNoFile_TheCleanUpRunsOnTheSavedPackage()
    {
        var sources = await CreateDbcSourcesAsync(3);
        var saved = Path.Combine(_tempDir, "saved.package");
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops, Clipboard = _clipboard };
        await vm.NewPackageCommand.ExecuteAsync(null);
        SettingsService.Instance.Settings.PromptDbcAutosave = false;
        _dialogs.SavePaths.Enqueue(saved);
        _ops.Packages.Enqueue(sources);

        await vm.ImportDbcCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        _dialogs.SavePathRequests.Should().ContainSingle("only the first auto-save asks for a file");
        _ops.Messages.Should().BeEmpty("the import was not stopped and no save failed");
        vm.PackagePath.Should().Be(saved);
        LiveStringTables(vm).Should().Be(1, "the clean up merged the tables of the three sources in the saved package");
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
            _ops.Calls.Should().NotContain([
                nameof(_ops.PickExportFolderAsync), nameof(_ops.PickExportPackageAsync), nameof(_ops.PickExportFileAsync)],
                "neither export showed its picker");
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

        status.Should().Be("Importing. Answer the open dialog first.", "the import waits in its dialog (issue #319)");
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


    [Fact]
    public async Task MergePackages_HoldsTheState_AndDisabledCommandsDoNothing()
    {
        var sources = await CreateSourcesAsync(2);
        var path = await CreateTargetAsync(1);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.No;
        var checkedOnce = false;
        vm.BetweenItemsForTesting = async _ =>
        {
            checkedOnce = true;
            vm.ProgressText.Should().Be("Importing: 1 of 2 packages");
            await CheckDisabledCommandsDoNothingAsync(vm, "Importing 1 of 2. Wait, or press Stop.", otherPath);
        };

        await vm.MergePackagesCommand.ExecuteAsync(null);

        checkedOnce.Should().BeTrue();
        vm.StatusMessage.Should().Be("Imported 2 resource(s)");
        vm.Resources.Select(r => r.Key).Should().Contain([SourceKey(1), SourceKey(2)]);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ReplaceFromPackages_HoldsTheState_AndDisabledCommandsDoNothing()
    {
        var path = await CreateTargetAsync(0);
        await using (var target = DbpfPackage.CreateNew())
        {
            target.AddResource(SourceKey(1), new byte[] { 0 });
            target.AddResource(SourceKey(2), new byte[] { 0 });
            await target.SaveAsAsync(path);
        }
        var sources = await CreateSourcesAsync(2);
        var otherPath = await CreateTargetAsync(1, "other.package");
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        _ops.Packages.Enqueue(sources);
        var checkedOnce = false;
        vm.BetweenItemsForTesting = async _ =>
        {
            checkedOnce = true;
            await CheckDisabledCommandsDoNothingAsync(vm, "Importing 1 of 2. Wait, or press Stop.", otherPath);
        };

        await vm.ReplaceFromPackagesCommand.ExecuteAsync(null);

        checkedOnce.Should().BeTrue();
        vm.Resources.Count(r => r.IsDeleted).Should().Be(2, "each source replaced its resource");
        _ops.Messages.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData("ImportPackages", false)]
    [InlineData("ImportPackages", true)]
    [InlineData("Dbc", false)]
    [InlineData("Dbc", true)]
    public async Task Import_PackageGoneWhileThePackagePickerIsShown_Stops(string command, bool closeOnly)
    {
        // The file picker does not block the window on every platform. The import takes the busy state after it,
        // and does not start if its package was closed, or another one opened, while the picker was shown.
        var sources = await CreateSourcesAsync(1);
        var path = await CreateTargetAsync(1);
        var otherPath = await CreateTargetAsync(2, "other.package");
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.WhilePackagesPickerIsShown = closeOnly
            ? () => vm.ClosePackageCommand.ExecuteAsync(null)
            : () => vm.OpenRecentFileCommand.ExecuteAsync(otherPath);

        await (command == "Dbc" ? vm.ImportDbcCommand : vm.ImportFromPackageCommand).ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Import stopped: the package is no longer open");
        vm.IsBusy.Should().BeFalse();
        vm.IsPackageDirty.Should().BeFalse();
        _ops.Calls.Should().NotContain([nameof(_ops.ShowImportBatchAsync), nameof(_ops.AskYesNoCancelAsync)]);
        if (closeOnly)
        {
            vm.HasOpenPackage.Should().BeFalse();
        }
        else
        {
            vm.PackagePath.Should().Be(otherPath);
            vm.Resources.Should().HaveCount(2, "nothing was imported into the other package");
        }
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_AutoSave_TheSecondSaveFails_SaysWhatWasSavedAndKeepsTheError()
    {
        // Before the fix the import ended with "Imported 2 resource(s)" over the save error, showed no dialog and
        // did not say that the other source packages were not imported.
        var sources = await CreateSourcesAsync(4);
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        var saves = 0;
        vm.SaveStartingForTesting = _ =>
        {
            saves++;
            if (saves == 2) throw new IOException("disk full");
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        saves.Should().Be(2, "the import ends after the save that failed");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Save error: disk full");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Import ended: the auto-save did not save the package. 2 of 4 source packages imported.\n\n" +
            "1 of 4 source packages were imported and saved to the file. " +
            "The resources of the 2nd package are in the package but are not saved. " +
            "The other 2 source packages were not imported.\n\n" +
            "Save error: disk full");
        _ops.MessageTitles.Should().Equal("Import Packages");
        vm.Resources.Select(r => r.Key).Should().Contain([SourceKey(1), SourceKey(2)]);
        vm.Resources.Select(r => r.Key).Should().NotContain([SourceKey(3), SourceKey(4)]);
        vm.IsPackageDirty.Should().BeTrue();
        var onDisk = await KeysOnDiskAsync(path);
        onDisk.Should().Contain(SourceKey(1));
        onDisk.Should().NotContain(SourceKey(2));
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_AutoSave_StopDuringTheSaveOfASourceThatAddedNothing_TheMessageIsTrue()
    {
        // The second source holds the same key as the first, and the duplicate is rejected: it adds nothing. The
        // message counts it as imported (it was read), does not count it as saved (its save was stopped), and does
        // not say that resources of it are unsaved (it has none).
        var sources = await CreateSourcesAsync(3);
        await using (var second = DbpfPackage.CreateNew())
        {
            second.AddResource(SourceKey(1), new byte[] { 7 });
            await second.SaveAsAsync(sources[1]);
        }
        var path = await CreateTargetAsync(1);
        var vm = await OpenAsync(path);
        _ops.Packages.Enqueue(sources);
        _ops.OnImportBatch = b => { b.Settings.Reject = true; return true; };
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        var saves = 0;
        vm.SaveStartingForTesting = _ =>
        {
            if (++saves == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 2 of 3 source packages imported.\n\n1 of 3 source packages were imported and saved to the file.");
        vm.IsPackageDirty.Should().BeFalse("the second source changed nothing after the first save");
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
        _ops.Choices.Should().ContainSingle("the clean up asked before it started");
        _ops.Messages.Should().HaveCount(2).And.Subject.Last().Should().Be(
            "Stopped. 1 of 2 duplicate string tables merged.\n\n" +
            "The package has unsaved changes. Nothing was written to the file. " +
            "The other duplicate string tables are not merged.");
        await vm.DisposeAsync();
    }


    [Fact]
    public async Task ImportDbc_AutoSaveFails_TheCleanUpDoesNotRun_AndTheMessageSaysSo()
    {
        // Legacy (Import.cs lines 485-488, MainForm.cs FileSave lines 841-865): the save exception escapes
        // ImportPackagesCommon and ResourceImportAsDbc, so the clean up does not run.
        var sources = await CreateDbcSourcesAsync(3);
        var path = await CreateTargetAsync(0);
        var vm = await OpenAsync(path);
        SettingsService.Instance.Settings.PromptDbcAutosave = false;
        _ops.Packages.Enqueue(sources);
        var saves = 0;
        vm.SaveStartingForTesting = _ =>
        {
            if (++saves == 2) throw new IOException("disk full");
            return Task.CompletedTask;
        };

        await vm.ImportDbcCommand.ExecuteAsync(null);

        saves.Should().Be(2);
        LiveStringTables(vm).Should().Be(2, "the clean up did not run, so the two tables are not merged");
        vm.StatusMessage.Should().Be("Save error: disk full");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Import ended: the auto-save did not save the package. 2 of 3 source packages imported.\n\n" +
            "1 of 3 source packages were imported and saved to the file. " +
            "The resources of the 2nd package are in the package but are not saved. " +
            "The other source package was not imported.\n\n" +
            "The DBC clean up did not run: duplicate string tables are not merged. " +
            "To merge them, use Resource > Clean Up DBC Import.\n\n" +
            "Save error: disk full");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportDbc_AutoSaveFileNotChosen_TheCleanUpRuns_AndTheMessageSaysSo()
    {
        // Legacy: FileSaveAs returns false when no file is chosen, ImportPackagesCommon breaks its loop, and
        // ResourceImportAsDbc goes on with the clean up.
        var sources = await CreateDbcSourcesAsync(3);
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null) { ResourceOpsDialogs = _ops, Clipboard = _clipboard };
        await vm.NewPackageCommand.ExecuteAsync(null);
        SettingsService.Instance.Settings.PromptDbcAutosave = false;
        _ops.Packages.Enqueue(sources);

        await vm.ImportDbcCommand.ExecuteAsync(null);

        _dialogs.SavePathRequests.Should().ContainSingle("the first auto-save asked for a file and got none");
        LiveStringTables(vm).Should().Be(1);
        vm.StatusMessage.Should().Be("Import ended: the auto-save did not save the package. 1 of 3 source packages imported.");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Import ended: the auto-save did not save the package. 1 of 3 source packages imported.\n\n" +
            "No source package was saved to the file. " +
            "The resources of the 1st package are in the package but are not saved. " +
            "The other 2 source packages were not imported.\n\n" +
            "The DBC clean up ran. Its changes are not saved.\n\n" +
            "No file was chosen for the save.");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CleanUpDbc_MarksThePackageDirty_OnlyIfItChangedSomething(bool withManifest)
    {
        var path = await CreateTargetAsync(1);
        if (withManifest)
        {
            await using var target = await DbpfPackage.OpenAsync(path, readWrite: true);
            target.AddResource(new ResourceKey(0x73E93EEB, 0, 1), new byte[] { 1 });
            await target.SaveAsync();
        }
        var vm = await OpenAsync(path);
        vm.IsPackageDirty.Should().BeFalse();

        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        vm.IsPackageDirty.Should().Be(withManifest, "only a deleted manifest changed the package");
        vm.StatusMessage.Should().Be("DBC clean up finished");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CleanUpDbc_AsksFirst_AndCancelChangesNothing()
    {
        var sources = await CreateDbcSourcesAsync(2);
        var path = await CreateTargetAsync(0);
        await using (var target = await DbpfPackage.OpenAsync(path, readWrite: true))
        {
            foreach (var source in sources)
            {
                await using var src = await DbpfPackage.OpenAsync(source);
                target.AddResource(src.Resources[0].Key, await src.GetResourceDataAsync(src.Resources[0]), rejectDuplicates: false);
            }
            await target.SaveAsync();
        }
        var vm = await OpenAsync(path);
        vm.StatusMessage = "before";
        _ops.ChoiceAnswer = 1;

        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        var (message, title, options) = _ops.Choices.Should().ContainSingle().Subject;
        title.Should().Be("Clean Up DBC Import");
        options.Should().Equal("_Clean Up", "Cancel");
        message.Should().Be(
            "Clean Up DBC Import changes the open package:\n\n" +
            "- String tables that have the same key are merged into one string table. " +
            "If the same string key is in more than one of them, the first value is kept.\n" +
            "- Every Sims3Pack manifest (resource type 0x73E93EEB) is deleted.\n\n" +
            "Use it only on a package that you made with Import DBC. Nothing is written to the file until you save.");
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("before");
        LiveStringTables(vm).Should().Be(2);
        vm.IsPackageDirty.Should().BeFalse();

        _ops.ChoiceAnswer = 0;
        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        _ops.Choices.Should().HaveCount(2);
        LiveStringTables(vm).Should().Be(1);
        vm.IsPackageDirty.Should().BeTrue();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task CleanUpDbc_ManyKeys_RefreshesTheRowsOnce_AndMergesInTheOrderOfTheDuplicates()
    {
        // Issue #173 point 3: each old table refreshed the rows with a pass over the whole list, which also
        // announced the state of the selection. The clean up now refreshes the rows once after its loop. The result
        // (the merged tables, their order, the deleted entries) is the same.
        var path = await CreateTargetAsync(0);
        const int keys = 50;
        await using (var target = await DbpfPackage.OpenAsync(path, readWrite: true))
        {
            // Key k is in the index at k and at keys + (keys - 1 - k): the second occurrences come in reverse order.
            for (var pass = 0; pass < 2; pass++)
            {
                for (var n = 0; n < keys; n++)
                {
                    var k = pass == 0 ? n : keys - 1 - n;
                    var key = new ResourceKey(StblType, 0, (ulong)(0x5000 + k));
                    var stbl = new StblResource(key, ReadOnlyMemory<byte>.Empty);
                    stbl.Add(1, $"pass {pass} key {k}");
                    target.AddResource(key, stbl.Data, rejectDuplicates: false);
                }
            }
            target.AddResource(new ResourceKey(0x73E93EEB, 0, 1), new byte[] { 1 });
            await target.SaveAsync();
        }
        var vm = await OpenAsync(path);
        var oldRows = vm.Resources.Where(r => r.Key.ResourceType == StblType).ToList();
        var selectionAnnouncements = 0;
        PropertyChangedEventHandler count = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SelectionDeletedState)) selectionAnnouncements++;
        };
        vm.PropertyChanged += count;
        try
        {
            await vm.CleanUpDbcCommand.ExecuteAsync(null);
        }
        finally
        {
            vm.PropertyChanged -= count;
        }

        vm.StatusMessage.Should().Be("DBC clean up finished");
        oldRows.Should().OnlyContain(r => r.IsDeleted);
        vm.Resources.Single(r => r.Key.ResourceType == 0x73E93EEB).IsDeleted.Should().BeTrue();
        var merged = vm.Resources.Where(r => r.Key.ResourceType == StblType && !r.IsDeleted).ToList();
        merged.Select(r => r.Key.Instance).Should().Equal(
            Enumerable.Range(0, keys).Select(n => (ulong)(0x5000 + keys - 1 - n)),
            "a key is merged when it occurs for the second time, as legacy DupsOnly orders them");
        selectionAnnouncements.Should().BeLessThanOrEqualTo(4,
            $"one refresh after the loop and one for the manifests, not one for each of the {2 * keys} old tables");
        await vm.DisposeAsync();
    }

    /// <summary>An index entry that counts the reads of its key.</summary>
    private sealed class CountingEntry(ResourceKey key, int[] reads) : IResourceIndexEntry
    {
        public ResourceKey Key
        {
            get
            {
                reads[0]++;
                return key;
            }
        }

        public uint ChunkOffset => 0;
        public uint FileSize => 0;
        public uint MemorySize => 0;
        public bool IsCompressed => false;
        public ushort CompressionType => 0;
        public bool IsDeleted => false;
    }

    [Fact]
    public void DuplicateGroups_ReadsEachEntryOnce_AndKeepsTheOrderOfLegacy()
    {
        // Issue #173 point 3: the clean up scanned the index once for each duplicate key. One pass now gives the keys
        // and their entries.
        var reads = new int[1];
        var a = new ResourceKey(StblType, 0, 1);
        var b = new ResourceKey(StblType, 0, 2);
        var c = new ResourceKey(StblType, 0, 3);
        var entries = new[] { a, b, c, b, a, b }.Select(k => (IResourceIndexEntry)new CountingEntry(k, reads)).ToList();

        var groups = MainWindowViewModel.DuplicateGroups(entries);

        reads[0].Should().Be(entries.Count);
        groups.Select(g => g.Key).Should().Equal(b, a);
        groups[0].Entries.Should().Equal(entries[1], entries[3], entries[5]);
        groups[1].Entries.Should().Equal(entries[0], entries[4]);
    }

    [Fact]
    public async Task CleanUpDbc_Error_SaysSoInTheStatusBar_WithTheTitleOfTheCommand()
    {
        var path = await CreateTargetAsync(0);
        await using (var target = await DbpfPackage.OpenAsync(path, readWrite: true))
        {
            var key = new ResourceKey(StblType, 0, 0x5000);
            target.AddResource(key, new byte[] { 1, 2, 3 }, rejectDuplicates: false);
            target.AddResource(key, new byte[] { 4, 5, 6 }, rejectDuplicates: false);
            await target.SaveAsync();
        }
        var vm = await OpenAsync(path);

        await vm.CleanUpDbcCommand.ExecuteAsync(null);

        _ops.Messages.Should().HaveCount(2);
        _ops.Messages[1].Should().StartWith("Could not clean up the DBC import.\n");
        _ops.MessageTitles.Should().Equal("Clean Up DBC Import");
        vm.StatusMessage.Should().Be("DBC clean up failed");
        vm.IsBusy.Should().BeFalse();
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
    public async Task PasteSeveral_StopPressedDuringAYieldToTheWindow_StopsBeforeTheNextResource()
    {
        // The resources of a paste are in memory, so no item awaits. Before the fix the whole paste ran as one block
        // on the UI thread and Stop could not be pressed. The batch now yields to the window between two items when
        // the yield interval passed, and a stop pressed there takes effect before the next item.
        var path = await CreateTargetAsync(4);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.BusyYieldInterval = TimeSpan.Zero;
        var yields = 0;
        vm.YieldForTesting = busy =>
        {
            yields++;
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.PasteResourceCommand.ExecuteAsync(null);

        yields.Should().Be(2, "one yield before the second resource and one before the third");
        vm.Resources.Should().HaveCount(6, "two copies were pasted before the stop");
        _ops.Messages.Should().ContainSingle().Which.Should().Be(
            "Stopped. 2 of 4 resources pasted.\n\nThe package has unsaved changes. Nothing was written to the file.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task PasteSeveral_BeforeTheYieldIntervalPassed_DoesNotYield()
    {
        var path = await CreateTargetAsync(4);
        var vm = await OpenAsync(path);
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        vm.BusyYieldInterval = TimeSpan.FromHours(1);
        var yields = 0;
        vm.YieldForTesting = _ =>
        {
            yields++;
            return Task.CompletedTask;
        };

        await vm.PasteResourceCommand.ExecuteAsync(null);

        yields.Should().Be(0, "a yield for each of many small items would make the batch slow");
        vm.Resources.Should().HaveCount(8);
        await vm.DisposeAsync();
    }

    /// <summary>A list that counts how often it is enumerated.</summary>
    private sealed class CountingList<T>(IReadOnlyList<T> items) : IReadOnlyList<T>
    {
        public int Enumerations { get; private set; }

        public T this[int index] => items[index];

        public int Count => items.Count;

        public IEnumerator<T> GetEnumerator()
        {
            Enumerations++;
            return items.GetEnumerator();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [Fact]
    public async Task ImportThumbnails_ManyThumbnails_FindsTheDataOfAllRowsInOnePass()
    {
        // Issue #173 point 4: the data of each row of the dialog was found with FirstOrDefault over the whole list.
        var path = await CreateTargetAsync(0);
        var vm = await OpenAsync(path);
        var converted = new CountingList<(string FileName, byte[] Data)>(
            [.. Enumerable.Range(0, 50).Select(n => ($"t{n}.png", new byte[] { (byte)n }))]);
        _ops.OnImportBatch = b => { b.Settings.UseName = false; return true; };

        await vm.ImportThumbnailsAsync(converted);

        vm.StatusMessage.Should().Be("Imported 50 thumbnails");
        converted.Enumerations.Should().Be(2, "once for the rows of the dialog and once for their data");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Paste_ManyResources_FindsTheDataOfAllRowsInOnePass()
    {
        // Issue #173 point 4: the data of each row of the dialog was found with FirstOrDefault over the whole list.
        var path = await CreateTargetAsync(0);
        var vm = await OpenAsync(path);
        var copied = new CountingList<CopiedResource>(
            [.. Enumerable.Range(0, 50).Select(n => new CopiedResource(Tgin.From(SourceKey(n)), [(byte)n]))]);

        await vm.ImportBatchAsync(copied);

        vm.StatusMessage.Should().Be("Pasted 50 resource(s)");
        vm.Resources.Select(r => r.Key).Should().Equal(Enumerable.Range(0, 50).Select(SourceKey));
        copied.Enumerations.Should().Be(2, "once for the rows of the dialog and once for their data");
        await vm.DisposeAsync();
    }

    /// <summary>Opens a package of <paramref name="resources"/> resources, selects and copies them all.</summary>
    private async Task<MainWindowViewModel> OpenAndCopyAllAsync(int resources)
    {
        var vm = await OpenAsync(await CreateTargetAsync(resources));
        foreach (var row in vm.Resources.ToList()) vm.SelectedResources.Add(row);
        await vm.CopyResourceCommand.ExecuteAsync(null);
        _ops.OnImportBatch = b => { b.Settings.Replace = true; return true; };
        return vm;
    }

    [Fact]
    public async Task PasteReplace_TenThousandResources_RefreshesEachReplacedRowOnce_AndAnnouncesTheSelectionStateOnce()
    {
        // Issue #173: each replaced resource refreshed its rows with a pass over all rows and announced the selection
        // state (a pass over the selection for each bound property). The rows are refreshed at the yields and at the
        // end of the batch now; no yield is due in this test.
        var vm = await OpenAndCopyAllAsync(10_000);
        vm.BusyYieldInterval = TimeSpan.FromHours(1);
        var oldRows = vm.Resources.ToList();
        var refreshes = 0;
        var refreshedBeforeTheLastAdd = 0;
        PropertyChangedEventHandler onRow = (_, e) =>
        {
            if (e.PropertyName != nameof(ResourceItemViewModel.IsDeleted)) return;
            refreshes++;
            if (vm.Resources.Count < 20_000) refreshedBeforeTheLastAdd++;
        };
        var announcements = 0;
        PropertyChangedEventHandler onState = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SelectionDeletedState)) announcements++;
        };
        foreach (var row in oldRows) row.PropertyChanged += onRow;
        vm.PropertyChanged += onState;
        try
        {
            await vm.PasteResourceCommand.ExecuteAsync(null);
        }
        finally
        {
            foreach (var row in oldRows) row.PropertyChanged -= onRow;
            vm.PropertyChanged -= onState;
        }

        vm.StatusMessage.Should().Be("Pasted 10000 resource(s)");
        vm.Resources.Should().HaveCount(20_000);
        oldRows.Should().OnlyContain(r => r.IsDeleted, "each pasted resource replaced its old one");
        refreshes.Should().Be(10_000, "each replaced row is refreshed once");
        refreshedBeforeTheLastAdd.Should().Be(0,
            "the replaced rows are refreshed in one pass over the rows at the end, not with a pass for each add");
        announcements.Should().BeLessThanOrEqualTo(3, "before, each of the 10,000 replaced rows announced it");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PasteReplace_AtATurnOfTheWindow_TheRowsReplacedSoFarShowThatTheyAreDeleted(bool atAYield)
    {
        // The window gets a turn at a yield (and at the seam that stands for one). The rows that the batch replaced so
        // far must show it there, with the change announced, not only at the end of the batch.
        const int K = 7;
        var vm = await OpenAndCopyAllAsync(20);
        var oldRows = vm.Resources.ToList();
        var announced = new HashSet<ResourceItemViewModel>(ReferenceEqualityComparer.Instance);
        PropertyChangedEventHandler onRow = (sender, e) =>
        {
            if (e.PropertyName == nameof(ResourceItemViewModel.IsDeleted)) announced.Add((ResourceItemViewModel)sender!);
        };
        var stateAnnounced = 0;
        PropertyChangedEventHandler onState = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SelectionDeletedState)) stateAnnounced++;
        };
        List<ResourceItemViewModel>? deletedAtTheTurn = null;
        List<ResourceItemViewModel>? announcedAtTheTurn = null;
        var stateAnnouncedAtTheTurn = 0;
        var turns = 0;
        Func<MainWindowViewModel.BusyOperation, Task> atTheTurn = _ =>
        {
            // The turn before item K, so after K items.
            if (++turns != K) return Task.CompletedTask;
            deletedAtTheTurn = oldRows.Where(r => r.IsDeleted).ToList();
            announcedAtTheTurn = [.. announced];
            stateAnnouncedAtTheTurn = stateAnnounced;
            return Task.CompletedTask;
        };
        if (atAYield)
        {
            vm.BusyYieldInterval = TimeSpan.Zero;
            vm.YieldForTesting = atTheTurn;
        }
        else
        {
            vm.BusyYieldInterval = TimeSpan.FromHours(1);
            vm.BetweenItemsForTesting = atTheTurn;
        }
        foreach (var row in oldRows) row.PropertyChanged += onRow;
        vm.PropertyChanged += onState;
        try
        {
            await vm.PasteResourceCommand.ExecuteAsync(null);
        }
        finally
        {
            foreach (var row in oldRows) row.PropertyChanged -= onRow;
            vm.PropertyChanged -= onState;
        }

        vm.StatusMessage.Should().Be("Pasted 20 resource(s)");
        deletedAtTheTurn.Should().NotBeNull("the batch had a turn of the window after item " + K);
        deletedAtTheTurn.Should().Equal(oldRows.Take(K), "the first K pasted resources replaced these rows");
        announcedAtTheTurn.Should().BeEquivalentTo(oldRows.Take(K), "each of them announced the change");
        stateAnnouncedAtTheTurn.Should().BeGreaterThan(0, "the selected rows changed, so the selection state is new");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task PasteReplace_FindsTheExistingResourcesInAnIndexBuiltOnce()
    {
        // Issue #173: each resource of a Replace paste searched the whole index for the resource that it replaces.
        var vm = await OpenAndCopyAllAsync(1_000);
        MainWindowViewModel.BusyOperation? holder = null;
        vm.BetweenItemsForTesting = busy =>
        {
            holder ??= busy;
            return Task.CompletedTask;
        };

        await vm.PasteResourceCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Pasted 1000 resource(s)");
        vm.Resources.Count(r => r.IsDeleted).Should().Be(1_000);
        holder.Should().NotBeNull();
        var index = holder!.LiveEntriesIfBuilt;
        index.Should().NotBeNull("the paste finds the existing resources in the index of its operation");
        index!.Builds.Should().Be(1, "one pass over the index for the batch");
        index.Finds.Should().Be(1_000);
        await vm.DisposeAsync();
    }

    /// <summary>A package in the temp folder with one resource of type 0x00B2D882 for each (instance, value).</summary>
    private async Task<string> PackageWithAsync(string name, params (ulong Instance, byte Value)[] items)
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        foreach (var (instance, value) in items) package.AddResource(new ResourceKey(DataType, 0, instance), new[] { value });
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []);
        return path;
    }

    [Fact]
    public async Task ImportPackages_ReplaceAfterAnAutoSave_TheSavedFileHoldsOneLiveEntryOfTheKey()
    {
        // The auto-save after the first source reads the index again, and every entry is a new object; the save drops
        // no entry, so the count does not change. The index of the live entries of the import kept the old objects,
        // and the Replace of the second source marked the old, unsaved object deleted: the file held two entries of
        // the key, with no message.
        var target = await PackageWithAsync("target.package", (0x2002, 0));
        var s1 = await PackageWithAsync("s1.package", (0x2001, 1));
        var s2 = await PackageWithAsync("s2.package", (0x2002, 2));
        var vm = await OpenAsync(target);
        _ops.Packages.Enqueue([s1, s2]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _ops.OnImportBatch = b => { b.Settings.Replace = true; return true; };

        await vm.ImportFromPackageCommand.ExecuteAsync(null);

        var onDisk = new List<(ResourceKey Key, byte Value)>();
        await using (var saved = await DbpfPackage.OpenAsync(target))
        {
            foreach (var e in saved.Resources) onDisk.Add((e.Key, (await saved.GetResourceDataAsync(e)).Span[0]));
        }
        onDisk.Should().Equal([(new ResourceKey(DataType, 0, 0x2001), (byte)1), (new ResourceKey(DataType, 0, 0x2002), (byte)2)],
            "Replace leaves one entry of a key: the one of the source");
        vm.Resources.Count(r => !r.IsDeleted).Should().Be(2);
        _ops.Messages.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ImportPackages_ReplaceWithAnAutoSave_TheReplacedRowShowsThatItIsDeletedBeforeTheSave()
    {
        // The rows that the import replaced are refreshed at the yields and at the end of the batch. The auto-save
        // runs inside the batch: the replaced row must show its state before the save, not only after it.
        var target = await PackageWithAsync("target.package", (0x2001, 0), (0x2002, 0));
        var s1 = await PackageWithAsync("s1.package", (0x2002, 2));
        var vm = await OpenAsync(target);
        vm.BusyYieldInterval = TimeSpan.FromHours(1);
        var old = vm.Resources.Single(r => r.Key.Instance == 0x2002);
        var deletedAnnounced = false;
        bool? announcedBeforeTheSave = null;
        PropertyChangedEventHandler onRow = (_, e) =>
        {
            if (e.PropertyName == nameof(ResourceItemViewModel.IsDeleted)) deletedAnnounced = true;
        };
        PropertyChangedEventHandler onVm = (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsPackageDirty) && !vm.IsPackageDirty)
            {
                announcedBeforeTheSave ??= deletedAnnounced;
            }
        };
        _ops.Packages.Enqueue([s1]);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _ops.OnImportBatch = b => { b.Settings.Replace = true; return true; };
        old.PropertyChanged += onRow;
        vm.PropertyChanged += onVm;
        try
        {
            await vm.ImportFromPackageCommand.ExecuteAsync(null);
        }
        finally
        {
            old.PropertyChanged -= onRow;
            vm.PropertyChanged -= onVm;
        }

        announcedBeforeTheSave.Should().BeTrue("the save ran, and the replaced row showed its state before it");
        _ops.Messages.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task BatchImport_PackagesWithAnAutoSaveThenAFileWithReplace_LeavesOneLiveEntryOfTheKey()
    {
        // Batch Import imports the packages of its list first (with their auto-save), then the files, in one busy
        // state: the files must find the entries that the save read, not the ones from before it.
        var target = await PackageWithAsync("target.package", (0x2002, 0));
        var s1 = await PackageWithAsync("s1.package", (0x2001, 1));
        var key = new ResourceKey(DataType, 0, 0x2002);
        var file = Path.Combine(_tempDir, Tgin.From(key).ToFileName());
        await File.WriteAllBytesAsync(file, [2]);
        _fileSystem.SetupFile(file, [2]);
        var vm = await OpenAsync(target);
        _ops.YesNoCancelAnswer = YesNoCancelResult.Yes;
        _ops.OnImportBatch = b => { b.Settings.Replace = true; b.Settings.UseName = false; return true; };

        await vm.ImportBatchFilesAsync([s1, file], "Batch Import");

        vm.StatusMessage.Should().Be("Imported 1 of 1 file(s)");
        vm.Resources.Where(r => !r.IsDeleted).Select(r => r.Key).Should().BeEquivalentTo(
            [new ResourceKey(DataType, 0, 0x2001), key], "Replace leaves one live entry of a key");
        _ops.Messages.Should().BeEmpty();
        await vm.DisposeAsync();
    }

    [Fact]
    public void MatchByName_GivesTheFirstItemOfEachName_InTheOrderOfTheNames_AndBuildsEachNameOnce()
    {
        var builds = 0;
        var items = new[] { ("a", 1), ("b", 2), ("a", 3), ("c", 4) };

        var result = MainWindowViewModel.MatchByName(["c", "x", "a", "b", "a"], items, i =>
        {
            builds++;
            return i.Item1;
        });

        result.Should().Equal(("c", 4), ("a", 1), ("b", 2), ("a", 1));
        builds.Should().Be(items.Length, "the name of each item is built once, not once for each comparison");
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
        vm.SelectedResource!.Key.Should().Be(SourceKey(1), "the import selects the resource it added (legacy ImportSingle)");
        await vm.DisposeAsync();
    }
}
