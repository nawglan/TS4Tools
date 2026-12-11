using Avalonia.Input.Platform;

namespace TS4Tools.UI.Services;

/// <summary>
/// The shared handling of a call of the system clipboard that cannot run (issue #257): there is no clipboard, or the
/// clipboard throws. <see cref="IClipboardService"/> states the contract; this type holds the parts that the service
/// and its callers share.
/// </summary>
/// <remarks>
/// Planned difference from legacy: s4pe calls the WinForms clipboard with no catch (EditCopy, ResourceCopy,
/// ResourceCopyRk and FilterPaste in legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092, 1484-1538,
/// 1624-1632 and 2593-2601, ResourcePaste in legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559), so a
/// failure reaches the default handler of WinForms. Here every caller gets the failure back and tells the user, and
/// no status says that a copy or a paste worked. See the remarks of <see cref="IClipboardService"/> for the contract
/// of each call.
/// </remarks>
public static class ClipboardCall
{
    /// <summary>The message of the <see cref="InvalidOperationException"/> that <see cref="IClipboardService"/> throws with no clipboard.</summary>
    public const string NotAvailable = "The clipboard is not available";

    /// <summary>
    /// Returns <paramref name="clipboard"/>, or throws <see cref="InvalidOperationException"/> with
    /// <see cref="NotAvailable"/> when it is null (no main window, or a window with no clipboard).
    /// </summary>
    /// <remarks>Internal: only <see cref="AvaloniaClipboardService"/> takes a clipboard of the platform (issue #260).</remarks>
    internal static IClipboard Require(IClipboard? clipboard) =>
        clipboard ?? throw new InvalidOperationException(NotAvailable);

    /// <summary>Runs a clipboard call. Returns null when it ran, else what it threw.</summary>
    public static async Task<Exception?> TryAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        // Broad on purpose: what the clipboard throws depends on the platform (on Windows a TimeoutException when
        // another program holds it, or a COM error), and a clipboard call must not crash the command that made it.
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ex;
        }
    }

    /// <summary>
    /// Runs a read of one kind of data from the clipboard. Returns <paramref name="noData"/> when the platform cannot
    /// hold that kind of data (<see cref="NotSupportedException"/>), and passes on every other exception.
    /// </summary>
    /// <remarks>
    /// The first port caught <see cref="InvalidOperationException"/>, <see cref="NotSupportedException"/> and a COM
    /// error here, with no stated reason, and answered "no data". So a clipboard that another program held on Windows
    /// made Paste Resource paste the older copy of the session with no message (issue #257). Only
    /// <see cref="NotSupportedException"/> stays: a platform whose clipboard cannot hold that kind of data has none of
    /// it. Without this catch, Paste Resource would fail on such a platform each time the clipboard holds no
    /// resources. Legacy has no counterpart: ResourcePaste
    /// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559) calls the clipboard with no catch.
    /// </remarks>
    internal static async Task<T> ReadOrNoDataAsync<T>(Func<Task<T>> read, T noData)
    {
        try
        {
            return await read();
        }
        catch (NotSupportedException)
        {
            return noData;
        }
    }

    /// <summary>The text that says that <paramref name="what"/> was not copied, with no cause: for a status line.</summary>
    /// <param name="what">What was copied, as the subject of a sentence ("The resource key").</param>
    public static string NotCopied(string what) => $"{what} could not be copied to the clipboard";

    /// <summary>The text that says that <paramref name="what"/> was not copied, and why.</summary>
    /// <param name="what">What was copied, as the subject of a sentence ("The resource key").</param>
    /// <param name="failure">What the clipboard call threw.</param>
    public static string CopyFailed(string what, Exception failure) => $"{NotCopied(what)}: {ErrorText.Of(failure)}";

    /// <summary>The text that says that the clipboard could not be read, and why.</summary>
    /// <param name="failure">What the clipboard call threw.</param>
    public static string ReadFailed(Exception failure) => $"The clipboard could not be read: {ErrorText.Of(failure)}";
}
