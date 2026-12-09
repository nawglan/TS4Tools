// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it lists the clips of the installed game for the state machine viewer.

using Microsoft.Win32;
using System.Runtime.Versioning;
using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.Services;

/// <summary>Finds the clips of the installed game. It only reads: it never writes to the game folder.</summary>
public static class AsmGameClipScan
{
    private static readonly Lock SharedLock = new();
    private static Task<IReadOnlyDictionary<ulong, string>?>? s_shared;

    /// <summary>
    /// The package files of the game: all *.package files below the game folder. The game folder is the folder of the
    /// settings when it is set and exists, else the folder that <see cref="FindGameFolder()"/> finds. No game folder
    /// gives no package.
    /// </summary>
    /// <remarks>
    /// On macOS the packs are not in the game folder <c>&lt;dir&gt;/The Sims 4.app/Contents</c>, but in
    /// <c>&lt;dir&gt;/The Sims 4 Packs</c>. When that folder exists, its packages are in the list too.
    /// </remarks>
    public static IReadOnlyList<(string Path, string Pack)> GamePackages(AppSettings settings) =>
        GamePackages(settings, FindGameFolder);

    /// <summary>
    /// Like <see cref="GamePackages(AppSettings)"/>, with the lookup of the game replaced (tests pass one, so that
    /// they do not read the registry or a real install). A lookup that throws gives no package.
    /// </summary>
    internal static IReadOnlyList<(string Path, string Pack)> GamePackages(AppSettings settings, Func<string?> findGame)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(findGame);

        string? folder = settings.GameInstallFolder;
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            try
            {
                folder = findGame();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                folder = null;
            }
        }
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            return [];

        string game = Path.GetFullPath(folder);
        var packages = FromFolder(game);
        if (MacPacksFolder(game) is { } packs)
            packages.AddRange(FromFolder(packs));
        return packages;
    }

    /// <summary>
    /// Looks for The Sims 4 in the usual places of this system. Gives the first folder that exists and holds
    /// <c>Data/Client</c>, or null. A game in another place (for example a Steam library on another disk) needs the
    /// setting <see cref="AppSettings.GameInstallFolder"/>.
    /// </summary>
    /// <remarks>
    /// Windows: the value <c>Install Dir</c> of the registry key <c>HKLM\SOFTWARE\Maxis\The Sims 4</c>, then of
    /// <c>HKLM\SOFTWARE\WOW6432Node\Maxis\The Sims 4</c>, then <c>%ProgramFiles%\EA Games\The Sims 4</c>,
    /// <c>%ProgramFiles(x86)%\Origin Games\The Sims 4</c> and
    /// <c>%ProgramFiles(x86)%\Steam\steamapps\common\The Sims 4</c>. macOS:
    /// <c>/Applications/EA Games/The Sims 4.app/Contents</c>. Linux: <c>~/.steam/steam/steamapps/common/The Sims 4</c>,
    /// then <c>~/.local/share/Steam/steamapps/common/The Sims 4</c>.
    /// </remarks>
    public static string? FindGameFolder() => FindGameFolder(Candidates, Directory.Exists);

    /// <summary>
    /// <see cref="FindGameFolder()"/> with the candidate folders and the test "folder exists" replaced (for tests).
    /// A lookup that throws gives null (not found).
    /// </summary>
    internal static string? FindGameFolder(Func<IEnumerable<string?>> candidates, Func<string, bool> folderExists)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(folderExists);
        try
        {
            foreach (string? candidate in candidates())
            {
                if (!string.IsNullOrWhiteSpace(candidate)
                    && folderExists(candidate)
                    && folderExists(Path.Combine(candidate, "Data", "Client")))
                {
                    return candidate;
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No access to the registry or to a folder: the game was not found.
        }
        return null;
    }

    /// <summary>
    /// Reads the index of each package and gives clip instance to pack label. A package that cannot be read is
    /// skipped. Null when the list is empty (the game was not found).
    /// </summary>
    public static async Task<IReadOnlyDictionary<ulong, string>?> ScanAsync(
        IReadOnlyList<(string Path, string Pack)> packages, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(packages);
        if (packages.Count == 0) return null;

        var clips = new Dictionary<ulong, string>();
        foreach (var (path, pack) in packages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var package = await DbpfPackage.OpenAsync(path, readWrite: false, cancellationToken).ConfigureAwait(false);
                foreach (ulong instance in AsmClipIndex.ClipInstances(package.Resources.Select(r => r.Key)))
                    clips.TryAdd(instance, pack);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                          or PackageFormatException or NotSupportedException)
            {
                // Not a readable package: skip it.
            }
        }
        return clips;
    }

    /// <summary>
    /// The shared scan: the first call starts it on a thread pool thread, later calls get the same task. A result
    /// is kept until <see cref="ResetShared"/>. A null result (the game was not found, or the scan failed) is not
    /// kept, so that the next call scans again.
    /// </summary>
    public static Task<IReadOnlyDictionary<ulong, string>?> Shared(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Shared(() => GamePackages(settings));
    }

    /// <summary><see cref="Shared(AppSettings)"/> with the package list replaced (for tests).</summary>
    internal static Task<IReadOnlyDictionary<ulong, string>?> Shared(Func<IReadOnlyList<(string Path, string Pack)>> packages)
    {
        lock (SharedLock)
        {
            if (s_shared is { } running)
                return running;

            Task<IReadOnlyDictionary<ulong, string>?>? scan = null;
            var start = new Task<Task<IReadOnlyDictionary<ulong, string>?>>(async () =>
            {
                IReadOnlyDictionary<ulong, string>? result;
                try
                {
                    result = await ScanAsync(packages(), CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    result = null;
                }
                // Forget a null result, but only if the cache still holds this scan (a reset may have started another).
                if (result is null)
                    _ = Interlocked.CompareExchange(ref s_shared, null, scan);
                return result;
            });
            scan = start.Unwrap();
            s_shared = scan;
            start.Start(TaskScheduler.Default);
            return scan;
        }
    }

    /// <summary>
    /// Forgets the shared scan, so that the next call of <see cref="Shared(AppSettings)"/> scans again. The settings
    /// dialog calls it when it saves a changed game folder. A viewer that is open keeps its result.
    /// </summary>
    public static void ResetShared()
    {
        lock (SharedLock) s_shared = null;
    }

    private static IEnumerable<string?> Candidates()
    {
        if (OperatingSystem.IsWindows())
        {
            yield return RegistryInstallDir(@"SOFTWARE\Maxis\The Sims 4");
            yield return RegistryInstallDir(@"SOFTWARE\WOW6432Node\Maxis\The Sims 4");
            yield return Below(Environment.SpecialFolder.ProgramFiles, "EA Games", "The Sims 4");
            yield return Below(Environment.SpecialFolder.ProgramFilesX86, "Origin Games", "The Sims 4");
            yield return Below(Environment.SpecialFolder.ProgramFilesX86, "Steam", "steamapps", "common", "The Sims 4");
        }
        else if (OperatingSystem.IsMacOS())
        {
            yield return "/Applications/EA Games/The Sims 4.app/Contents";
        }
        else if (OperatingSystem.IsLinux())
        {
            yield return Below(Environment.SpecialFolder.UserProfile, ".steam", "steam", "steamapps", "common", "The Sims 4");
            yield return Below(Environment.SpecialFolder.UserProfile, ".local", "share", "Steam", "steamapps", "common", "The Sims 4");
        }
    }

    [SupportedOSPlatform("windows")]
    private static string? RegistryInstallDir(string keyPath)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(keyPath);
            return key?.GetValue("Install Dir") as string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static string? Below(Environment.SpecialFolder root, params string[] parts)
    {
        string folder = Environment.GetFolderPath(root);
        return string.IsNullOrEmpty(folder) ? null : Path.Combine([folder, .. parts]);
    }

    /// <summary>
    /// The packs folder of a macOS install: <c>&lt;dir&gt;/The Sims 4 Packs</c> for the game folder
    /// <c>&lt;dir&gt;/The Sims 4.app/Contents</c>, when it exists. The same rule as "Game folders" in
    /// <c>docs/agent-guide.md</c>.
    /// </summary>
    private static string? MacPacksFolder(string game)
    {
        string contents = Path.TrimEndingDirectorySeparator(game);
        if (!Path.GetFileName(contents).Equals("Contents", StringComparison.Ordinal)) return null;
        string? app = Path.GetDirectoryName(contents);
        if (app is null || !app.EndsWith(".app", StringComparison.Ordinal)) return null;
        string? parent = Path.GetDirectoryName(app);
        if (parent is null) return null;
        string packs = Path.Combine(parent, Path.GetFileNameWithoutExtension(app) + " Packs");
        return Directory.Exists(packs) ? packs : null;
    }

    private static List<(string Path, string Pack)> FromFolder(string root)
    {
        var result = new List<(string, string)>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (string file in Directory.EnumerateFiles(root, "*.package", options).Order(StringComparer.Ordinal))
            result.Add((file, PackLabel(root, file)));
        return result;
    }

    /// <summary>
    /// The first folder below the root, or the file name of a package directly in it. Below <c>Delta/&lt;pack&gt;/</c>
    /// the label is the pack, so that a clip of a pack has the name of the pack in both places.
    /// </summary>
    private static string PackLabel(string root, string file)
    {
        string[] parts = Path.GetRelativePath(root, file)
            .Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3 && parts[0].Equals("Delta", StringComparison.OrdinalIgnoreCase))
            return parts[1];
        return parts[0];
    }
}
