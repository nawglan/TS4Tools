namespace TS4Tools.UI.ViewModels;

/// <summary>The outcome of <see cref="AbandonableWait.WaitAsync{T}"/>.</summary>
/// <param name="Stopped">Whether the user stopped the wait before the work ended: <paramref name="Value"/> is then the
/// default, and the work goes on with no one to wait for it.</param>
/// <param name="Value">The result of the work.</param>
internal readonly record struct WaitOutcome<T>(bool Stopped, T Value);

/// <summary>
/// A wait for file-system work off the UI thread that the user can end at once, also when the work is blocked in a
/// call that never returns (a hard-mounted share that is gone). The main window (Stop of the busy state) and the Import
/// Batch dialog (Stop of the walk of a folder) use it.
/// </summary>
/// <remarks>
/// Legacy has no counterpart: s4pe makes these calls on the UI thread and cannot stop them
/// (legacy_references/Sims4Tools/s4pe/MainForm.cs, Import/Import.cs).
/// <para>
/// The abandoned work is not ended: a blocked file-system call cannot be cut off. It is left to end by itself on its
/// thread-pool thread. Each wait abandons at most its one work item, so at most one thread per wait is left behind, and
/// a thread that never returns stays in the pool, which adds threads as it needs them. When the result arrives later,
/// it is ignored: no one waits for it any more. <see cref="ObserveLateAsync{T}"/> frees what such a result holds, and
/// it catches an exception of the abandoned work and only writes it to the debug output, because the user already
/// stopped the wait. So the late exception is observed and never reaches the handler of unobserved task exceptions.
/// </para>
/// </remarks>
internal static class AbandonableWait
{
    /// <summary>
    /// Awaits <paramref name="work"/> until it ends or <paramref name="stop"/> is cancelled. A cancel ends the wait at
    /// once and gives <c>Stopped</c>, and <paramref name="abandon"/> gets the work, to wait for it with
    /// <see cref="ObserveLateAsync{T}"/>. No one waits for the task that <paramref name="abandon"/> returns. An
    /// exception of the work before a cancel is thrown to the caller.
    /// </summary>
    /// <param name="work">The work, started off the calling thread.</param>
    /// <param name="abandon">Takes the work that the wait gave up.</param>
    /// <param name="stop">The token that ends the wait.</param>
    internal static async Task<WaitOutcome<T>> WaitAsync<T>(Task<T> work, Func<Task<T>, Task> abandon,
        CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(abandon);
        try
        {
            return new WaitOutcome<T>(false, await work.WaitAsync(stop));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            _ = abandon(work);
            return new WaitOutcome<T>(true, default!);
        }
    }

    /// <summary>
    /// Waits for work that <see cref="WaitAsync{T}"/> abandoned, off the calling thread, and frees its result with
    /// <paramref name="discardLate"/>. It never throws.
    /// </summary>
    /// <param name="work">The abandoned work.</param>
    /// <param name="discardLate">Frees a result that arrives after the stop; null when the result holds nothing.</param>
    /// <returns>The late result, or the exception of the work (or of <paramref name="discardLate"/>).</returns>
    internal static async Task<object?> ObserveLateAsync<T>(Task<T> work, Func<T, ValueTask>? discardLate)
    {
        try
        {
            var late = await work.ConfigureAwait(false);
            if (discardLate != null) await discardLate(late).ConfigureAwait(false);
            return late;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] Work that the user stopped waiting for failed later: {ErrorText.Full(ex)}");
            return ex;
        }
    }
}
