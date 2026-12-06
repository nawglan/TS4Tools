using Avalonia.Input.Platform;

namespace TS4Tools.UI.Services;

/// <summary>
/// The shared handling of a call of the system clipboard that cannot run (issue #257): there is no clipboard, or the
/// clipboard throws.
/// </summary>
/// <remarks>
/// Planned difference from legacy: s4pe calls the WinForms clipboard with no catch (EditCopy, ResourceCopy,
/// ResourceCopyRk and FilterPaste in legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1052-1092, 1484-1538,
/// 1624-1632 and 2593-2601, ResourcePaste in legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 512-559), so a
/// failure reaches the default handler of WinForms. Here every caller gets the failure back and tells the user, and
/// no status says that a copy or a paste worked.
/// </remarks>
public static class ClipboardCall
{
    /// <summary>The message of the <see cref="InvalidOperationException"/> that a clipboard seam throws with no clipboard.</summary>
    public const string NotAvailable = "The clipboard is not available";

    /// <summary>
    /// Returns <paramref name="clipboard"/>, or throws <see cref="InvalidOperationException"/> with
    /// <see cref="NotAvailable"/> when it is null (no main window, or a window with no clipboard).
    /// </summary>
    public static IClipboard Require(IClipboard? clipboard) =>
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
}
