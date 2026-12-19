using Avalonia.Media.Imaging;
using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// The one scripted <see cref="IClipboardService"/> of the tests (issue #260): a clipboard in memory. A write
/// replaces what the clipboard holds, as a real clipboard does. <see cref="FailNext"/> makes a call fail.
/// </summary>
/// <param name="calls">
/// The list that takes the name of each call, in order. Give the <see cref="FakeResourceOpsDialogService.Calls"/> of
/// the dialog fake for one list of every dialog, picker and clipboard call; null for a list of its own.
/// </param>
public class FakeClipboardService(List<string>? calls = null) : IClipboardService
{
    private readonly Dictionary<string, Queue<Exception?>> _errors = [];

    /// <summary>The name of every clipboard call, in order (for example <c>nameof(IClipboardService.SetTextAsync)</c>).</summary>
    public List<string> Calls { get; } = calls ?? [];

    /// <summary>The text that the clipboard holds, or null.</summary>
    public string? Text { get; set; }

    /// <summary>The copied resources (serialized) that the clipboard holds, or null.</summary>
    public byte[]? Resources { get; set; }

    /// <summary>The file paths that the clipboard holds.</summary>
    public IReadOnlyList<string> Files { get; set; } = [];

    /// <summary>The image that the clipboard holds, or null.</summary>
    public Bitmap? Bitmap { get; private set; }

    /// <summary>Each text that a call of SetTextAsync put on the clipboard, in order.</summary>
    public List<string> TextsSet { get; } = [];

    /// <summary>Each image that a call of SetBitmapAsync was given, in order: also by a call that failed.</summary>
    public List<Bitmap> BitmapsOffered { get; } = [];

    /// <summary>The data that the last call of SetHelperDataAsync handed to the helper, or null.</summary>
    public byte[]? HelperDataSet { get; private set; }

    /// <summary>The data that the helper leaves on the clipboard: what GetHelperDataAsync returns.</summary>
    public byte[]? HelperResult { get; set; }

    /// <summary>The number of calls of GetHelperDataAsync, also of a call that failed.</summary>
    public int HelperDataReads { get; private set; }

    /// <summary>Awaited by SetHelperDataAsync after it took the data: what happens while the helper has the resource.</summary>
    /// <remarks>
    /// An assertion that fails inside it, or inside <see cref="OnGetHelperData"/>, fails the test also when the
    /// caller catches the exception: see <see cref="FakeFailures"/>.
    /// </remarks>
    public Func<byte[], Task>? OnSetHelperData { get; set; }

    /// <summary>If set, GetHelperDataAsync returns its result in place of <see cref="HelperResult"/>.</summary>
    public Func<Task<byte[]?>>? OnGetHelperData { get; set; }

    /// <summary>
    /// Makes the next calls of one method fail, in order: the first call of <paramref name="call"/> throws the first
    /// error, the next call the next one. A null lets that call run. A failed write leaves the content of the
    /// clipboard as it is. An <see cref="InvalidOperationException"/> with <see cref="ClipboardCall.NotAvailable"/>
    /// is what the real service throws when there is no clipboard.
    /// </summary>
    /// <param name="call">The name of the method, for example <c>nameof(IClipboardService.GetFilesAsync)</c>.</param>
    /// <param name="errors">What the next calls throw.</param>
    public void FailNext(string call, params Exception?[] errors)
    {
        if (!_errors.TryGetValue(call, out var queue)) _errors[call] = queue = new Queue<Exception?>();
        foreach (var error in errors) queue.Enqueue(error);
    }

    public Task SetTextAsync(string text)
    {
        if (Begin(nameof(SetTextAsync)) is { } error) return Task.FromException(error);
        Clear();
        Text = text;
        TextsSet.Add(text);
        return Task.CompletedTask;
    }

    public Task<string?> GetTextAsync() =>
        Begin(nameof(GetTextAsync)) is { } error ? Task.FromException<string?>(error) : Task.FromResult(Text);

    public Task SetBitmapAsync(Bitmap bitmap)
    {
        BitmapsOffered.Add(bitmap);
        if (Begin(nameof(SetBitmapAsync)) is { } error) return Task.FromException(error);
        Clear();
        Bitmap = bitmap;
        return Task.CompletedTask;
    }

    public Task SetResourcesAsync(byte[] payload, string keysText)
    {
        if (Begin(nameof(SetResourcesAsync)) is { } error) return Task.FromException(error);
        Clear();
        Resources = payload;
        Text = keysText;
        return Task.CompletedTask;
    }

    public Task<byte[]?> GetResourcesAsync() =>
        Begin(nameof(GetResourcesAsync)) is { } error ? Task.FromException<byte[]?>(error) : Task.FromResult(Resources);

    public Task<IReadOnlyList<string>> GetFilesAsync() =>
        Begin(nameof(GetFilesAsync)) is { } error ? Task.FromException<IReadOnlyList<string>>(error) : Task.FromResult(Files);

    public async Task SetHelperDataAsync(byte[] data)
    {
        if (Begin(nameof(SetHelperDataAsync)) is { } error) throw error;
        Clear();
        HelperDataSet = data;
        if (OnSetHelperData is { } action) await FakeFailures.RunAsync(nameof(OnSetHelperData), () => action(data), FakeFailureScope.AssertionsOnly);
    }

    public Task<byte[]?> GetHelperDataAsync()
    {
        HelperDataReads++;
        if (Begin(nameof(GetHelperDataAsync)) is { } error) return Task.FromException<byte[]?>(error);
        return OnGetHelperData is { } read
            ? FakeFailures.RunAsync(nameof(OnGetHelperData), read, FakeFailureScope.AssertionsOnly)
            : Task.FromResult(HelperResult);
    }

    /// <summary>Records the call. Returns what it must throw, or null when it runs.</summary>
    private Exception? Begin(string call)
    {
        Calls.Add(call);
        return _errors.TryGetValue(call, out var queue) && queue.Count > 0 ? queue.Dequeue() : null;
    }

    private void Clear()
    {
        Text = null;
        Resources = null;
        Files = [];
        Bitmap = null;
    }
}
