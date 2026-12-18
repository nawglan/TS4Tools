// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it writes the override package of the state machine editor.

using TS4Tools.FileTable;
using TS4Tools.IO;
using TS4Tools.Package;

namespace TS4Tools.UI.Services;

/// <summary>How a write of an override package ended.</summary>
public enum AsmOverrideOutcome
{
    /// <summary>Each resource is in the package file.</summary>
    Written,

    /// <summary>The file is inside a game folder. Nothing was written.</summary>
    RefusedGameFolder,

    /// <summary>The user did not want to replace a resource that the file holds. Nothing was written.</summary>
    Cancelled,
}

/// <summary>Writes the resources of an edited state machine into an override package.</summary>
public static class AsmOverrideWriter
{
    /// <summary>
    /// Writes the resources into the package file: a new file, or an existing one whose other resources stay.
    /// confirmReplace gets the keys that the file holds already and returns false to cancel. All resources are
    /// written, or none: the write goes to a temporary file beside the target, then a rename.
    /// </summary>
    /// <param name="targetPath">The package file to write.</param>
    /// <param name="resources">The resources to write; a key that the file holds is replaced.</param>
    /// <param name="settings">The settings, for the game folder that the user named.</param>
    /// <param name="confirmReplace">Asked only when the file holds one of the keys.</param>
    /// <param name="cancellationToken">Cancels the write until the rename.</param>
    /// <returns><see cref="AsmOverrideOutcome.RefusedGameFolder"/> for a file inside a game folder.</returns>
    /// <exception cref="IOException">The file could not be read or written. The target is as it was.</exception>
    public static Task<AsmOverrideOutcome> WriteAsync(string targetPath, IReadOnlyList<(ResourceKey Key, byte[] Data)> resources,
        AppSettings settings, Func<IReadOnlyList<ResourceKey>, Task<bool>> confirmReplace, CancellationToken cancellationToken) =>
        WriteAsync(targetPath, resources, settings, GameInstallLocator.Find, confirmReplace, cancellationToken);

    /// <summary>
    /// Like <see cref="WriteAsync(string, IReadOnlyList{ValueTuple{ResourceKey, byte[]}}, AppSettings, Func{IReadOnlyList{ResourceKey}, Task{bool}}, CancellationToken)"/>,
    /// with the lookup of the game replaced (tests pass it, so that they do not read the registry or a real install).
    /// </summary>
    /// <remarks>
    /// <see cref="DbpfPackage.SaveAsAsync(string, CancellationToken)"/> writes a temporary file and moves it, but onto
    /// the file that the package was opened from it saves in place (a copy over the file, not a rename). So this
    /// method writes the temporary file itself, closes the package, and renames the temporary file over the target.
    /// </remarks>
    internal static async Task<AsmOverrideOutcome> WriteAsync(string targetPath, IReadOnlyList<(ResourceKey Key, byte[] Data)> resources,
        AppSettings settings, Func<GameInstall?> findGame, Func<IReadOnlyList<ResourceKey>, Task<bool>> confirmReplace,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(targetPath);
        ArgumentNullException.ThrowIfNull(resources);
        if (resources.Count == 0)
            throw new ArgumentException("An override package needs at least one resource.", nameof(resources));
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(findGame);
        ArgumentNullException.ThrowIfNull(confirmReplace);

        string target = Path.GetFullPath(targetPath);
        if (AsmSaveRules.IsInGameFolder(target, settings, findGame))
            return AsmOverrideOutcome.RefusedGameFolder;

        bool exists = File.Exists(target);
        string? temp = null;
        try
        {
            // The package is open for writing only so that it can be changed in memory: the file is never written
            // through it. It is closed before the rename.
            await using (var package = exists
                             ? await DbpfPackage.OpenAsync(target, readWrite: true, cancellationToken).ConfigureAwait(false)
                             : DbpfPackage.CreateNew())
            {
                List<ResourceKey> held = [.. resources.Select(r => r.Key).Distinct().Where(key => package.Find(key) is not null)];
                if (held.Count > 0 && !await confirmReplace(held).ConfigureAwait(false))
                    return AsmOverrideOutcome.Cancelled;

                foreach (var (key, data) in resources)
                {
                    if (package.Find(key) is { } entry)
                        package.ReplaceResource(entry, data);
                    else
                        package.AddResource(key, data);
                }

                // Made new (never an existing file or link) and written through this one open, so the cleanup deletes
                // only a file of this run. The name is cut when the target name is long (TemporaryFile).
                await using var stream = TemporaryFile.CreateBeside(target, FileAccess.Write, FileOptions.Asynchronous);
                temp = stream.Name;
                await package.SaveToStreamAsync(stream, cancellationToken).ConfigureAwait(false);
                // Private while it is written; the package gets the mode of a plain create, as before.
                TemporaryFile.SetFinalMode(stream);
            }
            // A new file that appeared meanwhile is not replaced: the move then throws.
            File.Move(temp, target, overwrite: exists);
            temp = null;
            return AsmOverrideOutcome.Written;
        }
        finally
        {
            // The temporary file is not the target; a failed delete does not change the outcome.
            TemporaryFile.TryDelete(temp);
        }
    }
}
