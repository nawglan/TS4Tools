using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>A helper result that is handed over only when the test releases it: the helper "runs" until then.</summary>
/// <param name="result">The result of the helper; the test completes it.</param>
public sealed class GatedHelperClipboard(Task<byte[]?> result) : IHelperClipboard
{
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Completes when the resource is handed to the helper: the view model then waits for the helper. The
    /// wait is here, before the helper program starts, and not in the read of the result: an edit is pending
    /// from the exit of the program, so a wait after it would not be "the helper still runs".
    /// </summary>
    public Task Reached => _reached.Task;

    public async Task SetResourceAsync(byte[] data)
    {
        _reached.TrySetResult();
        await result;
    }

    public Task<byte[]?> TryGetResourceAsync() => result;

    /// <summary>
    /// Waits until the helper asks for its result. A helper that ended before that (it could not start, or the read
    /// of the resource failed) fails the test at once with the status message, not after the timeout.
    /// </summary>
    /// <param name="helper">The run of the helper.</param>
    /// <param name="status">Gives the status message of the view model for the failure text.</param>
    public async Task WaitUntilTheHelperRunsAsync(Task helper, Func<string> status)
    {
        await Task.WhenAny(Reached, helper).WaitAsync(TimeSpan.FromSeconds(30));
        if (!Reached.IsCompleted)
        {
            throw new InvalidOperationException($"The helper does not run; status: {status()}");
        }
    }
}
