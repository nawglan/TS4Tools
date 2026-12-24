using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the exports as holders of the busy state (issue #159): Export to Folder, Export Resource with a
/// multi-selection, Export to Package and the single Export Resource.
/// </summary>
/// <remarks>
/// Legacy s4pe runs an export on the UI thread (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1758-2091), so
/// nothing else can run until it ends and it cannot be stopped. TS4Tools exports asynchronously; these tests check
/// the same exclusion and that Stop ends an export between two items.
/// </remarks>
public sealed class BusyExportTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-ui-busyexport-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly string? _savedExportPath = SettingsService.Instance.Settings.LastExportPath;

    public BusyExportTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        SettingsService.Instance.Settings.LastExportPath = _savedExportPath;
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task<string> CreatePackageFileAsync(int resources, string name = "test.package")
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        for (var i = 0; i < resources; i++)
        {
            package.AddResource(new ResourceKey(0x00B2D882, 0, (ulong)(0x1000 + i)), new[] { (byte)i, (byte)(i + 1) });
        }
        await package.SaveAsAsync(path);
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

    /// <summary>The files that an export wrote to the folder "/out" of the mock file system.</summary>
    private Dictionary<string, byte[]> Exported() =>
        _fileSystem.WrittenFiles.Where(f => f.Key.StartsWith("/out", StringComparison.Ordinal))
            .ToDictionary(f => f.Key, f => f.Value);

    /// <summary>Runs every command that must not start during an export and checks that none of them did anything.</summary>
    private async Task TryEveryCommandAsync(MainWindowViewModel vm, string otherPath)
    {
        var package = vm.PackagePath;
        var resources = vm.Resources.Count;
        vm.SaveStartingForTesting = _ => throw new InvalidOperationException("no save may start");

        vm.SaveCommand.CanExecute(null).Should().BeFalse();
        vm.SaveAsCommand.CanExecute(null).Should().BeFalse();
        vm.SaveCopyAsCommand.CanExecute(null).Should().BeFalse();
        vm.NewPackageCommand.CanExecute(null).Should().BeFalse();
        vm.OpenPackageCommand.CanExecute(null).Should().BeFalse();
        vm.OpenRecentFileCommand.CanExecute(otherPath).Should().BeFalse();
        vm.ClosePackageCommand.CanExecute(null).Should().BeFalse();

        // Execute does not check CanExecute: this is the second line of defense.
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        await vm.SaveCopyAsCommand.ExecuteAsync(null);
        await vm.NewPackageCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        await vm.ClosePackageCommand.ExecuteAsync(null);
        await vm.ExportToFolderCommand.ExecuteAsync(null);
        (await vm.ConfirmClosePackageAsync()).Should().BeFalse();

        vm.PackagePath.Should().Be(package);
        vm.HasOpenPackage.Should().BeTrue();
        vm.Resources.Should().HaveCount(resources);
        vm.IsSaving.Should().BeFalse();
        _dialogs.SavePathRequests.Should().BeEmpty();
        vm.SaveStartingForTesting = null;
    }

    private static async Task AssertWorksAgainAsync(MainWindowViewModel vm, string otherPath)
    {
        vm.IsBusy.Should().BeFalse();
        vm.SaveCommand.CanExecute(null).Should().BeTrue();
        vm.ClosePackageCommand.CanExecute(null).Should().BeTrue();
        await vm.SaveCommand.ExecuteAsync(null);
        vm.StatusMessage.Should().Be("Package saved");
        await vm.ClosePackageCommand.ExecuteAsync(null);
        vm.HasOpenPackage.Should().BeFalse();
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackagePath.Should().Be(otherPath);
        await vm.NewPackageCommand.ExecuteAsync(null);
        vm.PackagePath.Should().BeNullOrEmpty("New replaced the package");
        vm.IsPackageDirty.Should().BeTrue();
    }

    [Fact]
    public async Task ExportToFolder_ShowsProgress_AndNoPackageCommandRunsDuringIt_AndAllWorkAfterIt()
    {
        var path = await CreatePackageFileAsync(3);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");

        var texts = new List<string>();
        var checkedDuring = false;
        vm.BetweenItemsForTesting = async busy =>
        {
            texts.Add(vm.ProgressText);
            vm.IsBusy.Should().BeTrue();
            vm.StopBusyCommand.CanExecute(null).Should().BeTrue();
            if (!checkedDuring)
            {
                checkedDuring = true;
                await TryEveryCommandAsync(vm, otherPath);
                vm.StatusMessage.Should().Be($"Exporting {busy.Completed} of 3. Wait, or press Stop.");
            }
        };

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        texts.Should().Equal("Exporting: 1 of 3 files", "Exporting: 2 of 3 files");
        checkedDuring.Should().BeTrue();
        Exported().Should().HaveCount(3);
        vm.StatusMessage.Should().Be("Exported 3 resources to folder");
        await AssertWorksAgainAsync(vm, otherPath);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_StopBetweenTwoFiles_KeepsTheFilesBefore_AndTheMessageStatesTheCounts()
    {
        var path = await CreatePackageFileAsync(4);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        Exported().Should().HaveCount(2, "the two files before the stop are kept, none is half written");
        Exported().Values.Select(b => b.Length).Should().AllBeEquivalentTo(2);
        vm.StatusMessage.Should().Be("Stopped. 2 of 4 files written to /out.");
        _ops.Messages.Should().BeEmpty("a stopped export shows no dialog: the package is unchanged");
        vm.IsPackageDirty.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportResource_MultiSelection_IsTheSameBatch()
    {
        var path = await CreatePackageFileAsync(3);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 1) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ExportResourceCommand.ExecuteAsync(null);

        Exported().Should().HaveCount(1);
        vm.StatusMessage.Should().Be("Stopped. 1 of 3 files written to /out.");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_AfterAFailure_TheBusyStateClears()
    {
        var path = await CreatePackageFileAsync(3);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");
        vm.BetweenItemsForTesting = _ => throw new InvalidOperationException("boom");

        var act = () => vm.ExportToFolderCommand.ExecuteAsync(null);
        await act.Should().ThrowAsync<InvalidOperationException>();

        vm.BetweenItemsForTesting = null;
        await AssertWorksAgainAsync(vm, otherPath);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_PackageClosedWhileThePickerIsOpen_DoesNotExport()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportFolders.Enqueue("/out");
        _ops.WhileExportFolderPickerIsShown = () => vm.ClosePackageCommand.ExecuteAsync(null);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        Exported().Should().BeEmpty();
        vm.StatusMessage.Should().Be("Export stopped: the package is no longer open");
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToFolder_SaveAsWhileThePickerIsOpen_ExportsTheResourcesOfTheSavedPackage()
    {
        // Save As replaces every entry and rebuilds the list, so the export finds each row again in the package
        // (issue #161 point 6: through an index of the package, built once). Two entries with one key cannot be told
        // apart after the save, so their rows are left out, as before.
        var path = Path.Combine(_tempDir, "dups.package");
        await using (var package = DbpfPackage.CreateNew())
        {
            for (var i = 0; i < 3; i++)
            {
                package.AddResource(new ResourceKey(0x00B2D882, 0, (ulong)(0x1000 + i)), new[] { (byte)i, (byte)(i + 1) });
            }
            package.AddResource(new ResourceKey(0x00B2D882, 0, 0x2000), new byte[] { 7 }, rejectDuplicates: false);
            package.AddResource(new ResourceKey(0x00B2D882, 0, 0x2000), new byte[] { 8 }, rejectDuplicates: false);
            await package.SaveAsAsync(path);
        }
        _fileSystem.SetupFile(path, []);
        var vm = await OpenSelectedAsync(path);
        vm.SelectedResources.Should().HaveCount(5);
        var saved = Path.Combine(_tempDir, "saved.package");
        _dialogs.SavePaths.Enqueue(saved);
        _ops.ExportFolders.Enqueue("/out");
        _ops.WhileExportFolderPickerIsShown = () => vm.SaveAsCommand.ExecuteAsync(null);

        await vm.ExportToFolderCommand.ExecuteAsync(null);

        vm.PackagePath.Should().Be(saved);
        Exported().Values.Select(b => b[0]).Should().BeEquivalentTo(new byte[] { 0, 1, 2 });
        vm.StatusMessage.Should().Be("Exported 3 resources to folder");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToPackage_ShowsProgress_AndNoPackageCommandRunsDuringIt_AndAllWorkAfterIt()
    {
        var path = await CreatePackageFileAsync(3);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        var target = Path.Combine(_tempDir, "target.package");
        var vm = await OpenSelectedAsync(path);
        _ops.ExportPackages.Enqueue(target);

        var texts = new List<string>();
        var checkedDuring = false;
        vm.BetweenItemsForTesting = async busy =>
        {
            texts.Add(vm.ProgressText);
            if (!checkedDuring)
            {
                checkedDuring = true;
                await TryEveryCommandAsync(vm, otherPath);
            }
        };

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        texts.Should().Equal("Exporting: 1 of 3 resources", "Exporting: 2 of 3 resources");
        checkedDuring.Should().BeTrue();
        vm.StatusMessage.Should().Be("Exported 3 resources");
        await using (var written = await DbpfPackage.OpenAsync(target))
        {
            written.Resources.Should().HaveCount(3);
        }
        await AssertWorksAgainAsync(vm, otherPath);
        await vm.DisposeAsync();
    }

    /// <summary>
    /// Export to an existing package saves that package in place. If the write over the file fails, the user gets the
    /// dialog with the recovery file: the target is closed after the export, so nothing else can show the path again
    /// (issue #157). The open package is not the damaged one, so its title stays as it is.
    /// </summary>
    [Fact]
    public async Task ExportToPackage_SaveOfExistingTargetFailsWhileOverwriting_ShowsDialogWithRecoveryPath()
    {
        var path = await CreatePackageFileAsync(3);
        var target = await CreatePackageFileAsync(1, "target.package");
        var vm = await OpenSelectedAsync(path);
        var title = vm.Title;
        _ops.ExportPackages.Enqueue(target);
        _ops.ExportDuplicatesAnswer = ExportDuplicatesPromptResult.Replace;
        vm.ExportTargetOpenedForTesting = OverwriteFailure.Arm;

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        var recovery = Directory.GetFiles(_tempDir, "target.package.tmp-*").Should().ContainSingle().Subject;
        vm.StatusMessage.Should().StartWith("Export error: ").And.Contain(ErrorText.Redact(recovery));
        _ops.MessageTitles.Should().Equal(MainWindowViewModel.SaveDamagedDialogTitle);
        _ops.Messages.Should().ContainSingle().Which.Should().Contain(ErrorText.Redact(recovery))
            .And.NotContain("Close the package");
        vm.Title.Should().Be(title);
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    /// <summary>
    /// After a failed save of the open package, an export fails on the read of that package with the same exception
    /// type. The dialog then speaks about the open package, which the user must close, and not about the target.
    /// </summary>
    [Fact]
    public async Task ExportToPackage_FromAPackageWithADamagedFile_ShowsTheDialogForTheOpenPackage()
    {
        var path = await CreatePackageFileAsync(3);
        var vm = await OpenSelectedAsync(path);
        OverwriteFailure.Arm(vm.CurrentPackageForTesting!);
        await vm.SaveCommand.ExecuteAsync(null);
        _ops.Messages.Should().ContainSingle();
        _ops.ExportPackages.Enqueue(Path.Combine(_tempDir, "target.package"));

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        _ops.Messages.Should().HaveCount(2);
        _ops.Messages[1].Should().StartWith("An earlier save failed while it wrote over ").And.Contain("Close the package");
        vm.StatusMessage.Should().StartWith("Export error: ");
        vm.IsBusy.Should().BeFalse();
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToPackage_StopBetweenTwoResources_WritesTheTargetWithTheResourcesBefore()
    {
        // The target is built in memory and written after the loop, so a stop writes a target that holds the
        // resources copied before it, and the message says so.
        var path = await CreatePackageFileAsync(4);
        var target = Path.Combine(_tempDir, "target.package");
        var vm = await OpenSelectedAsync(path);
        _ops.ExportPackages.Enqueue(target);
        vm.BetweenItemsForTesting = busy =>
        {
            if (busy.Completed == 2) vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Stopped. 2 of 4 resources written to target.package.");
        _ops.Messages.Should().BeEmpty("the open package is unchanged, so there is no dialog");
        vm.IsPackageDirty.Should().BeFalse();
        await using var written = await DbpfPackage.OpenAsync(target);
        written.Resources.Select(r => r.Key.Instance).Should().Equal(0x1000UL, 0x1001UL);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToPackage_StopBeforeAnyResourceWasCopied_WritesNoFile()
    {
        // A stop between two items with nothing copied: every resource before it was skipped (the target holds them
        // and Reject keeps its own).
        var path = await CreatePackageFileAsync(3);
        var target = Path.Combine(_tempDir, "target.package");
        await using (var existing = DbpfPackage.CreateNew())
        {
            for (var i = 0; i < 3; i++)
            {
                existing.AddResource(new ResourceKey(0x00B2D882, 0, (ulong)(0x1000 + i)), new byte[] { 9 });
            }
            await existing.SaveAsAsync(target);
        }
        _fileSystem.SetupFile(target, []);
        var before = await File.ReadAllBytesAsync(target);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportPackages.Enqueue(target);
        _ops.ExportDuplicatesAnswer = ExportDuplicatesPromptResult.Reject;
        vm.BetweenItemsForTesting = busy =>
        {
            vm.StopBusyCommand.Execute(null);
            return Task.CompletedTask;
        };

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        vm.LastStopReport.Should().Be(new StopReport(0, 3, StopUnit.ResourcesWrittenToPackage, new StopPackageState.NotChanged()) { Target = "target.package" });
        (await File.ReadAllBytesAsync(target)).Should().Equal(before, "the target file was not rewritten");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToPackage_StopAtTheDuplicatesPrompt_CopiesNothing_AndTheTargetIsNotRewritten()
    {
        // The busy state is held while the target opens and the duplicates prompt is shown. Stop is enabled while the
        // target opens, and not while the prompt waits for an answer (issue #319): the test stops the holder in the
        // prompt, which stands for a Stop that the user pressed while the target opened. Before the fix the loop
        // checked Stop only between two items, so the first resource was copied after the stop and the existing target
        // file was rewritten.
        var path = await CreatePackageFileAsync(3);
        var target = Path.Combine(_tempDir, "target.package");
        await using (var existing = DbpfPackage.CreateNew())
        {
            existing.AddResource(new ResourceKey(0x00B2D882, 0, 0x1000UL), new byte[] { 9 });
            await existing.SaveAsAsync(target);
        }
        _fileSystem.SetupFile(target, []);
        var before = await File.ReadAllBytesAsync(target);
        var vm = await OpenSelectedAsync(path);
        _ops.ExportPackages.Enqueue(target);
        _ops.ExportDuplicatesAnswer = ExportDuplicatesPromptResult.Replace;
        _ops.WhileExportDuplicatesIsShown = () =>
        {
            vm.CanStopBusy.Should().BeFalse("no Stop while the prompt waits for an answer");
            vm.StopBusyCommand.CanExecute(null).Should().BeFalse();
            vm.BusyStateForTesting.Holder!.RequestStop();
            return Task.CompletedTask;
        };

        await vm.ExportToPackageCommand.ExecuteAsync(null);

        vm.IsBusy.Should().BeFalse();
        vm.LastStopReport.Should().Be(new StopReport(0, 3, StopUnit.ResourcesWrittenToPackage, new StopPackageState.NotChanged()) { Target = "target.package" });
        (await File.ReadAllBytesAsync(target)).Should().Equal(before, "the target file was not rewritten");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportToPackage_AfterAFailure_TheBusyStateClears()
    {
        var path = await CreatePackageFileAsync(3);
        var otherPath = await CreatePackageFileAsync(1, "other.package");
        var vm = await OpenSelectedAsync(path);
        _ops.ExportPackages.Enqueue(Path.Combine(_tempDir, "target.package"));
        vm.BetweenItemsForTesting = _ => throw new InvalidOperationException("boom");

        var act = () => vm.ExportToPackageCommand.ExecuteAsync(null);
        await act.Should().ThrowAsync<InvalidOperationException>();

        vm.BetweenItemsForTesting = null;
        await AssertWorksAgainAsync(vm, otherPath);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task ExportSingleResource_HoldsTheBusyStateWhileItReads_AndReleasesIt()
    {
        var path = await CreatePackageFileAsync(2);
        var vm = await OpenSelectedAsync(path);
        vm.SelectedResources.Clear();
        vm.SelectedResources.Add(vm.Resources[0]);
        _ops.ExportFiles.Enqueue("/out/one.bin");
        var busyAtPicker = true;
        _ops.WhileExportFilePickerIsShown = () =>
        {
            busyAtPicker = vm.IsBusy; // the picker does not hold the state
            return Task.CompletedTask;
        };

        await vm.ExportResourceCommand.ExecuteAsync(null);

        busyAtPicker.Should().BeFalse();
        vm.IsBusy.Should().BeFalse();
        vm.StatusMessage.Should().Be("Exported 2 bytes");
        _fileSystem.WrittenFiles.Should().ContainKey("/out/one.bin");
        await vm.DisposeAsync();
    }
}
