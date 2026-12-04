using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the editor area during and after a load or a save: a save that removes the loaded or the selected
/// resource (issue #228 point 1), a close of the package, a load that fails after a newer load started (issue #228
/// point 3) and the editor area during the read of a load (issue #229 point 6).
/// </summary>
/// <remarks>
/// Legacy s4pe reads a resource on the UI thread, so it cannot show the window during a read
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2644-2661). After a save it builds its list again and selects
/// the resource before only if it is still in the package
/// (legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 621-697).
/// </remarks>
public sealed class EditorAreaAfterLoadTests : IAsyncDisposable
{
    private const uint TextType = 0x03B33DDF;
    private static readonly ResourceKey First = new(TextType, 0, 0x1001);
    private static readonly ResourceKey Second = new(TextType, 0, 0x1002);
    private static readonly ResourceKey Third = new(TextType, 0, 0x1003);

    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), "ts4tools-ui-editorarea-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDialogService _dialogs = new();
    private readonly MockFileSystemService _fileSystem = new();
    private readonly FakeResourceOpsDialogService _ops = new();
    private readonly List<MainWindowViewModel> _viewModels = [];

    public EditorAreaAfterLoadTests() => Directory.CreateDirectory(_tempDir);

    public async ValueTask DisposeAsync()
    {
        foreach (var vm in _viewModels) await vm.DisposeAsync();
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>A package in the temp folder with three text resources.</summary>
    private async Task<string> CreatePackageFileAsync()
    {
        var path = Path.Combine(_tempDir, "test.package");
        await using var package = DbpfPackage.CreateNew();
        foreach (var key in new[] { First, Second, Third })
        {
            var text = new TextResource(key, ReadOnlyMemory<byte>.Empty) { Text = $"<I n=\"{key.Instance:X}\"/>" };
            package.AddResource(key, text.Data);
        }
        await package.SaveAsAsync(path);
        _fileSystem.SetupFile(path, []); // the recent-file existence check
        return path;
    }

    /// <summary>
    /// Opens the package with a helper for text resources and the property grid shown, so that a test can see each
    /// part of the editor area.
    /// </summary>
    private async Task<MainWindowViewModel> OpenAsync(string path)
    {
        var vm = new MainWindowViewModel(_fileSystem, _dialogs, model => new Border { DataContext = model })
        {
            ResourceOpsDialogs = _ops,
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ShellSettings = new AppSettings(),
        };
        _viewModels.Add(vm);
        await vm.OpenRecentFileCommand.ExecuteAsync(path);
        vm.HasOpenPackage.Should().BeTrue();
        vm.HelperPrograms = HelperProgramsForText();
        vm.TogglePropertyGridCommand.Execute(null);
        return vm;
    }

    private HelperManager HelperProgramsForText()
    {
        var folder = Path.Combine(_tempDir, "helpers");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "test.helper"),
            $"ResourceType: 0x{TextType:X8}\nLabel: Test helper\nCommand: test-helper\n");
        return new HelperManager(folder);
    }

    private static ResourceItemViewModel Row(MainWindowViewModel vm, ResourceKey key) =>
        vm.Resources.First(r => r.Key == key);

    private static async Task SelectAsync(MainWindowViewModel vm, ResourceKey key)
    {
        vm.SelectedResource = Row(vm, key);
        await vm.PendingSelectionTask;
    }

    private static void EditText(MainWindowViewModel vm, string text)
    {
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Which.Text = text;
        vm.IsResourceDirty.Should().BeTrue();
    }

    private static void ShouldShowTheEditorOf(MainWindowViewModel vm, ResourceKey key)
    {
        vm.EditorContent.Should().NotBeNull();
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>()
            .Which.Text.Should().Be($"<I n=\"{key.Instance:X}\"/>");
        vm.PropertyGridContent.Should().NotBeNull();
        vm.CurrentPropertyGrid.Should().NotBeNull();
        vm.HasHelpers.Should().BeTrue();
        vm.SelectedResourceKey.Should().Be(Row(vm, key).DisplayKey);
        vm.SelectedResourceInfo.Should().Contain($"Instance: 0x{key.Instance:X16}");
    }

    private static void ShouldShowNoEditor(MainWindowViewModel vm)
    {
        vm.EditorContent.Should().BeNull("the view of a disposed editor must not stay on screen");
        vm.CurrentEditorViewModel.Should().BeNull();
        vm.PropertyGridContent.Should().BeNull();
        vm.CurrentPropertyGrid.Should().BeNull();
        vm.HasHelpers.Should().BeFalse("a helper runs on the selected resource");
        vm.AvailableHelpers.Should().BeEmpty();
    }

    private static void ShouldShowNoDetails(MainWindowViewModel vm)
    {
        vm.SelectedResourceInfo.Should().BeEmpty();
        vm.SelectedResourceTypeName.Should().BeEmpty();
        vm.SelectedResourceKey.Should().BeEmpty();
    }

    // Issue #228 point 1: a save drops the rows of deleted resources. The editor area must not keep the editor of a
    // resource that is gone, nor details of it.

    [Fact]
    public async Task Save_TheLoadedResourceWasDeleted_TheEditorAreaAndTheDetailsAreEmpty()
    {
        // Before the fix the editor was disposed, but its view, the property grid, the helpers, the info pane, the
        // type and the key stayed on screen. Text typed into that view did not mark anything changed.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        ShouldShowTheEditorOf(vm, First);
        vm.ToggleDeletedCommand.Execute(null);

        await vm.SaveCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be("Package saved");
        vm.Resources.Should().NotContain(r => r.Key == First);
        vm.SelectedResource.Should().BeNull();
        ShouldShowNoEditor(vm);
        ShouldShowNoDetails(vm);
        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task Save_AnotherResourceWasDeleted_TheEditorStays()
    {
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, Second);
        vm.SelectedResources.Add(Row(vm, Third));
        vm.ToggleDeletedCommand.Execute(null);
        vm.SelectedResources.Clear();
        await SelectAsync(vm, First);

        await vm.SaveCommand.ExecuteAsync(null);

        vm.Resources.Should().HaveCount(2);
        vm.SelectedResource.Should().BeSameAs(Row(vm, First));
        ShouldShowTheEditorOf(vm, First);
    }

    [Fact]
    public async Task Save_WhileThePromptOfASelectionChangeIsOpen_TheLoadedResourceWasDeleted_TheEditorAreaIsEmpty_ThenTheSelectionLoads()
    {
        // The commit prompt of a selection change is open: the next resource is selected and the one before is still
        // loaded. A save from there removes the loaded resource. Its editor and its details go; the selection stays,
        // and the selection change loads it when the prompt is answered.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        vm.ToggleDeletedCommand.Execute(null);
        EditText(vm, "<I n=\"edited\"/>");
        var checkedDuringPrompt = false;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the prompt of the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);  // the prompt of the save
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.SaveCommand.ExecuteAsync(null);

            vm.StatusMessage.Should().Be("Package saved");
            vm.SelectedResource.Should().BeSameAs(Row(vm, Second));
            ShouldShowNoEditor(vm);
            ShouldShowNoDetails(vm);
            checkedDuringPrompt = true;
        };

        await SelectAsync(vm, Second);

        // A failed check in the prompt ends the selection change with an error status, so it is confirmed here.
        checkedDuringPrompt.Should().BeTrue(vm.StatusMessage);
        _dialogs.CommitPrompts.Should().HaveCount(2);
        ShouldShowTheEditorOf(vm, Second);
    }

    [Fact]
    public async Task Save_WhileThePromptOfASelectionChangeIsOpen_TheSelectedResourceWasDeleted_NothingIsSelectedOrShown()
    {
        // The reverse: the selected resource is removed and the resource before is still loaded. With no selection
        // the editor area is empty, as legacy shows it (its list sets the selection to null after a save and selects
        // only a resource that is still in the package).
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, Second);
        vm.ToggleDeletedCommand.Execute(null);
        await SelectAsync(vm, First);
        EditText(vm, "<I n=\"edited\"/>");
        var checkedDuringPrompt = false;
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Discard); // the prompt of the selection change
        _dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);  // the prompt of the save
        _dialogs.WhileCommitPromptIsShown = async () =>
        {
            await vm.SaveCommand.ExecuteAsync(null);

            vm.StatusMessage.Should().Be("Package saved");
            vm.SelectedResource.Should().BeNull();
            ShouldShowNoEditor(vm);
            ShouldShowNoDetails(vm);
            checkedDuringPrompt = true;
        };

        await SelectAsync(vm, Second);

        // A failed check in the prompt ends the selection change with an error status, so it is confirmed here.
        checkedDuringPrompt.Should().BeTrue(vm.StatusMessage);
        vm.StatusMessage.Should().Be("Package saved");
        vm.SelectedResource.Should().BeNull();
        ShouldShowNoEditor(vm);
        ShouldShowNoDetails(vm);
        await using var saved = await DbpfPackage.OpenAsync(path);
        saved.Find(Second).Should().BeNull();
        var data = await saved.GetResourceDataAsync(saved.Find(First)!);
        new TextResource(First, data).Text.Should().Be("<I n=\"edited\"/>", "the prompt of the save committed it");
    }

    [Fact]
    public async Task ClosePackage_TheEditorAreaIsEmpty_AndNoHelperIsOffered()
    {
        // Before the fix the close left the helpers of the loaded resource in the Helpers menu.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        ShouldShowTheEditorOf(vm, First);

        await vm.ClosePackageCommand.ExecuteAsync(null);

        vm.HasOpenPackage.Should().BeFalse();
        ShouldShowNoEditor(vm);
        ShouldShowNoDetails(vm);
    }

    // Issue #228 point 3 and issue #229 point 6: ResourceReadStartingForTesting holds the read of a load.

    /// <summary>
    /// Holds the read of the next load, and lets every later read go on at once. The returned source ends the held
    /// read: a result lets it go on, an exception makes it fail.
    /// </summary>
    private static TaskCompletionSource HoldTheNextRead(MainWindowViewModel vm)
    {
        var gate = new TaskCompletionSource();
        var held = false;
        vm.ResourceReadStartingForTesting = () =>
        {
            if (held) return Task.CompletedTask;
            held = true;
            return gate.Task;
        };
        return gate;
    }

    [Fact]
    public async Task Select_DuringTheRead_TheEditorAreaIsEmpty_ThenItShowsTheNewResource()
    {
        // Before the fix the view, the property grid and the details of the resource before stayed during the read,
        // while its editor was disposed: text typed there was lost.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        ShouldShowTheEditorOf(vm, First);
        var gate = HoldTheNextRead(vm);

        vm.SelectedResource = Row(vm, Second);
        var load = vm.PendingSelectionTask;

        load.IsCompleted.Should().BeFalse("the read is held");
        ShouldShowNoEditor(vm);
        vm.SelectedResourceInfo.Should().BeEmpty("the info pane described the resource before");
        vm.SelectedResourceKey.Should().Be(Row(vm, Second).DisplayKey);

        gate.SetResult();
        await load;

        ShouldShowTheEditorOf(vm, Second);
    }

    [Fact]
    public async Task Select_TheReadOfALoadFailsAfterANewerLoadShowedItsResource_NoErrorIsShown()
    {
        // Before the fix the failure of the older load went to its caller, which set "Error loading resource: ..."
        // while the editor showed the resource of the newer load correctly.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        var status = vm.StatusMessage;
        var gate = HoldTheNextRead(vm);

        vm.SelectedResource = Row(vm, Second);
        var olderLoad = vm.PendingSelectionTask;
        await SelectAsync(vm, Third);
        ShouldShowTheEditorOf(vm, Third);

        gate.SetException(new IOException("the network share went away"));
        await olderLoad;

        vm.StatusMessage.Should().Be(status);
        vm.SelectedResource.Should().BeSameAs(Row(vm, Third));
        ShouldShowTheEditorOf(vm, Third);
    }

    [Fact]
    public async Task Select_TheReadOfTheNewestLoadFails_TheErrorIsShown()
    {
        // The counterpart: a load that no newer load replaced still reports its failure, with an empty editor area.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        var gate = HoldTheNextRead(vm);

        vm.SelectedResource = Row(vm, Second);
        var load = vm.PendingSelectionTask;
        gate.SetException(new IOException("the network share went away"));
        await load;

        vm.StatusMessage.Should().Be("Error loading resource: the network share went away");
        ShouldShowNoEditor(vm);
        vm.SelectedResourceInfo.Should().BeEmpty();
    }

    [Fact]
    public async Task ReplaceResource_ANewerSelectionLoadsDuringTheReload_TheNewerSelectionIsShown()
    {
        // The reload after a replace from outside is a load like any other: if the user selects another resource
        // during its read, the newer load wins, and a failure of the reload is not reported over it.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        var replacement = new TextResource(First, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"replaced\"/>" }.Data;
        _ops.ReplaceFiles.Enqueue("/replacement.xml");
        _fileSystem.SetupFile("/replacement.xml", replacement.ToArray());
        var gate = HoldTheNextRead(vm);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        replace.IsCompleted.Should().BeFalse("the reload is held");
        ShouldShowNoEditor(vm);
        await SelectAsync(vm, Third);
        gate.SetException(new IOException("the network share went away"));
        await replace;

        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        ShouldShowTheEditorOf(vm, Third);
    }

    [Fact]
    public async Task ReplaceResource_ANewerLoadOfTheSameResourceWorks_ThenTheReloadFails_TheStatusOfTheReplaceStays()
    {
        // Issue #228, first comment: the newer load showed the same row, so the reload after the replace found that
        // row loaded and said "The editor shows the new data, but its property grid or helpers could not be loaded"
        // with the error of a read. The reload is out of date, so its failure is dropped.
        var path = await CreatePackageFileAsync();
        var vm = await OpenAsync(path);
        await SelectAsync(vm, First);
        var replacement = new TextResource(First, ReadOnlyMemory<byte>.Empty) { Text = "<I n=\"replaced\"/>" }.Data;
        _ops.ReplaceFiles.Enqueue("/replacement.xml");
        _fileSystem.SetupFile("/replacement.xml", replacement.ToArray());
        var gate = HoldTheNextRead(vm);

        var replace = vm.ReplaceResourceCommand.ExecuteAsync(null);
        replace.IsCompleted.Should().BeFalse("the reload is held");

        // The user selects another resource and the replaced one again. The second load of the replaced resource is
        // newer than the reload, and it reads the new data.
        await SelectAsync(vm, Second);
        await SelectAsync(vm, First);
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Which.Text.Should().Be("<I n=\"replaced\"/>");

        gate.SetException(new IOException("the network share went away"));
        await replace;

        vm.StatusMessage.Should().Be($"Replaced with {replacement.Length:N0} bytes");
        vm.SelectedResource.Should().BeSameAs(Row(vm, First));
        vm.CurrentEditorViewModel.Should().BeOfType<TextEditorViewModel>().Which.Text.Should().Be("<I n=\"replaced\"/>");
        vm.EditorContent.Should().NotBeNull();
        vm.HasHelpers.Should().BeTrue();
    }
}
