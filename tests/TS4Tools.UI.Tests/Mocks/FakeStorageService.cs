using Avalonia.Controls;
using Avalonia.Platform.Storage;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// Scripted <see cref="IStorageService"/>: picks are dequeued in order and every request is recorded.
/// There is no main window, as in a test run without a desktop lifetime.
/// </summary>
public sealed class FakeStorageService : IStorageService
{
    /// <summary>
    /// Called at the start of each picker call with its name, before anything else: the guard of BusyAnswerWaitTests
    /// (its Watch, and Storage_EachPickerOfTheHolder_IsShownWithNoStop) checks there what the view model shows while
    /// the picker is open (issue #319).
    /// </summary>
    public Action<string>? OnEachCall { get; set; }

    private void CallHook(string call)
    {
        if (OnEachCall is { } hook) FakeFailures.Run(nameof(OnEachCall), () => hook(call));
    }

    public Queue<IReadOnlyList<string>> OpenFiles { get; } = new();

    public Queue<string?> SaveFiles { get; } = new();

    public Queue<string?> Folders { get; } = new();

    public List<string?> RequestTitles { get; } = [];

    public int CloseRequests { get; private set; }

    public Window? MainWindow => null;

    public Task<IReadOnlyList<string>> PickOpenFilesAsync(FilePickerOpenOptions options)
    {
        CallHook(nameof(PickOpenFilesAsync));
        RequestTitles.Add(options.Title);
        return Task.FromResult(OpenFiles.Count > 0 ? OpenFiles.Dequeue() : (IReadOnlyList<string>)[]);
    }

    public Task<string?> PickSaveFileAsync(FilePickerSaveOptions options, string? startFolder = null)
    {
        CallHook(nameof(PickSaveFileAsync));
        RequestTitles.Add(options.Title);
        return Task.FromResult(SaveFiles.Count > 0 ? SaveFiles.Dequeue() : null);
    }

    public Task<string?> PickFolderAsync(FolderPickerOpenOptions options, string? startFolder = null)
    {
        CallHook(nameof(PickFolderAsync));
        RequestTitles.Add(options.Title);
        return Task.FromResult(Folders.Count > 0 ? Folders.Dequeue() : null);
    }

    public void CloseMainWindow() => CloseRequests++;
}
