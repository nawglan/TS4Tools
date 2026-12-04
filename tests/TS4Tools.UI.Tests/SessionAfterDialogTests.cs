using System.Reflection;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the package session after a dialog (issue #229, points 3 and 5): Resource Details and Add Resource keep
/// a dialog open while a save runs or another package is opened, and the name map merge waits for the busy state.
/// </summary>
/// <remarks>
/// No legacy counterpart: the legacy dialogs block the window, so nothing can happen to the package while they are
/// open (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1454-1482 and 1584-1617).
/// </remarks>
public sealed class SessionAfterDialogTests : IAsyncDisposable
{
    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);
    private const uint NameMapType = 0x0166038C;

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-session-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly GatedDetailsDialogs _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    public SessionAfterDialogTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>
    /// Forwards to <see cref="FakeResourceOpsDialogService"/>, but keeps the Resource Details dialog open until
    /// <see cref="DetailsGate"/> completes, so that a test can run commands while the dialog is shown.
    /// </summary>
    private sealed class GatedDetailsDialogs : IResourceOpsDialogService
    {
        public FakeResourceOpsDialogService Inner { get; } = new();

        public Task? DetailsGate { get; set; }

        public async Task<bool> ShowResourceDetailsAsync(ResourceDetailsViewModel details)
        {
            if (DetailsGate is { } gate) await gate;
            return await Inner.ShowResourceDetailsAsync(details);
        }

        public Task<bool> ShowImportBatchAsync(ImportBatchViewModel batch) => Inner.ShowImportBatchAsync(batch);
        public Task<IReadOnlyList<string>> PickImportFilesAsync(string title, bool allowMultiple) => Inner.PickImportFilesAsync(title, allowMultiple);
        public Task<IReadOnlyList<string>> PickPackagesAsync(string title) => Inner.PickPackagesAsync(title);
        public Task<string?> PickReplaceFileAsync(string title, uint resourceType) => Inner.PickReplaceFileAsync(title, resourceType);
        public Task<string?> PickExportFileAsync(string suggestedFileName, string? startFolder = null) => Inner.PickExportFileAsync(suggestedFileName, startFolder);
        public Task<string?> PickExportFolderAsync(string? startFolder = null) => Inner.PickExportFolderAsync(startFolder);
        public Task<string?> PickExportPackageAsync() => Inner.PickExportPackageAsync();
        public Task<OverwritePromptResult> AskOverwriteAsync(string path) => Inner.AskOverwriteAsync(path);
        public Task<YesNoCancelResult> AskYesNoCancelAsync(string message, string title) => Inner.AskYesNoCancelAsync(message, title);
        public Task<ExportDuplicatesPromptResult> AskExportDuplicatesAsync() => Inner.AskExportDuplicatesAsync();
        public Task<int> AskChoiceAsync(string message, string title, IReadOnlyList<string> options, int defaultIndex, int cancelIndex) =>
            Inner.AskChoiceAsync(message, title, options, defaultIndex, cancelIndex);
        public Task<bool> ConfirmDbcWarningAsync() => Inner.ConfirmDbcWarningAsync();
        public Task<IReadOnlyList<(string FileName, byte[] Data)>> ConvertThumbnailImagesAsync() => Inner.ConvertThumbnailImagesAsync();
        public Task ShowMessageAsync(string message, string title) => Inner.ShowMessageAsync(message, title);
        public Task SetClipboardTextAsync(string text) => Inner.SetClipboardTextAsync(text);
        public Task SetClipboardResourcesAsync(byte[] payload, string keysText) => Inner.SetClipboardResourcesAsync(payload, keysText);
        public Task<byte[]?> GetClipboardResourcesAsync() => Inner.GetClipboardResourcesAsync();
        public Task<IReadOnlyList<string>> GetClipboardFilesAsync() => Inner.GetClipboardFilesAsync();
    }

    private async Task<string> CreatePackageFileAsync(string name)
    {
        var path = Path.Combine(_tempDir, name);
        await using var package = DbpfPackage.CreateNew();
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x00000001, "Hello");
        package.AddResource(StblKey, stbl.Data);
        var text = new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"original\"/>" };
        package.AddResource(TextKey, text.Data);
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, _ => null)
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
        };
        _viewModels.Add(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        return vm;
    }

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;
    }

    private static async Task<List<ResourceKey>> KeysInFileAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path);
        return package.Resources.Select(e => e.Key).ToList();
    }

    /// <summary>The package session of the view model (private: the tests compare it with the session of a caller).</summary>
    private static int SessionOf(MainWindowViewModel vm) =>
        (int)typeof(MainWindowViewModel).GetField("_packageSession", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(vm)!;

    // Point 3: Resource Details uses the entry from before its dialog.

    [Fact]
    public async Task ResourceDetails_SaveAsRanWhileTheDialogWasOpen_TheChangeReachesTheNewFile()
    {
        var path = await CreatePackageFileAsync("test.package");
        var newPath = Path.Combine(_tempDir, "new.package");
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, TextKey);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.Inner.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            return true;
        };
        _dialogs.SavePaths.Enqueue(newPath);

        var details = vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.PackagePath.Should().Be(newPath);
        dialog.SetResult();
        await details;

        vm.StatusMessage.Should().Be("Resource details updated");
        vm.IsPackageDirty.Should().BeTrue();
        await vm.SaveCommand.ExecuteAsync(null);
        var keys = await KeysInFileAsync(newPath);
        keys.Should().Contain(newKey, "the change went to the entry that the open package holds");
        keys.Should().NotContain(TextKey);
    }

    [Fact]
    public async Task ResourceDetails_AnotherPackageWasOpenedWhileTheDialogWasOpen_NothingChanges()
    {
        var path = await CreatePackageFileAsync("test.package");
        var otherPath = await CreatePackageFileAsync("other.package");
        var newKey = new ResourceKey(0x03B33DDF, 0, 0x7777);
        var vm = await OpenAsync(path);
        await SelectAsync(vm, TextKey);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.Inner.OnResourceDetails = d =>
        {
            d.SetKey(newKey);
            d.Settings.UseName = true;
            d.ResourceName = "renamed";
            return true;
        };

        var details = vm.ResourceDetailsCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        vm.PackagePath.Should().Be(otherPath);
        dialog.SetResult();
        await details;

        vm.StatusMessage.Should().Be("Resource details not changed: it is no longer in the open package");
        vm.IsPackageDirty.Should().BeFalse("the other package was not changed");
        vm.Resources.Select(r => r.Key).Should().BeEquivalentTo([StblKey, TextKey]);
    }

    // Point 5: the merge of names must compare the session after its wait. Add Resource has the same problem one
    // step earlier: it adds the resource to whichever package is open after its dialog.

    [Fact]
    public async Task AddResource_AnotherPackageWasOpenedWhileTheDialogWasOpen_NothingIsAddedToIt()
    {
        var path = await CreatePackageFileAsync("test.package");
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        var dialog = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ops.DetailsGate = dialog.Task;
        _ops.Inner.OnResourceDetails = d =>
        {
            d.SetKey(new ResourceKey(0x03B33DDF, 0, 0x7777));
            d.Settings.UseName = true;
            d.ResourceName = "added";
            return true;
        };

        var add = vm.AddResourceCommand.ExecuteAsync(null);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        dialog.SetResult();
        await add;

        vm.StatusMessage.Should().Be("Resource not added: it is no longer in the open package");
        vm.Resources.Select(r => r.Key).Should().BeEquivalentTo([StblKey, TextKey]);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task MergeNameMap_AnotherPackageIsOpenAfterTheWait_WritesNothing()
    {
        var path = await CreatePackageFileAsync("test.package");
        var otherPath = await CreatePackageFileAsync("other.package");
        var vm = await OpenAsync(path);
        var session = SessionOf(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(otherPath);
        SessionOf(vm).Should().NotBe(session);

        var merged = await vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true,
            replace: true, packageSession: session);

        merged.Should().BeFalse();
        vm.Resources.Should().HaveCount(2, "no name map was added to the other package");
        vm.Resources.Should().NotContain(r => r.Key.ResourceType == NameMapType);
        vm.IsPackageDirty.Should().BeFalse();
    }

    [Fact]
    public async Task MergeNameMap_TheSameSessionAfterTheWait_WritesTheNames()
    {
        var path = await CreatePackageFileAsync("test.package");
        var vm = await OpenAsync(path);

        var merged = await vm.MergeNameMapAsync([new KeyValuePair<ulong, string>(0x42, "name")], create: true,
            replace: true, packageSession: SessionOf(vm));

        merged.Should().BeTrue();
        vm.Resources.Should().Contain(r => r.Key.ResourceType == NameMapType);
        vm.IsPackageDirty.Should().BeTrue();
    }
}
