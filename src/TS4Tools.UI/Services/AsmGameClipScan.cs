// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it lists the clips of the installed game for the state machine viewer.

using TS4Tools.FileTable;
using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.Services;

/// <summary>Finds the clips of the installed game. It only reads: it never writes to the game folder.</summary>
public static class AsmGameClipScan
{
    private static readonly Lock SharedLock = new();
    private static Task<IReadOnlyDictionary<ulong, string>?>? s_shared;

    /// <summary>
    /// The package files of the game: all *.package files below the game folder of the settings when it is set and
    /// exists; else the packages of the game file table; else none.
    /// </summary>
    public static IReadOnlyList<(string Path, string Pack)> GamePackages(AppSettings settings) =>
        GamePackages(settings, ReadFileTable);

    /// <summary>
    /// Like <see cref="GamePackages(AppSettings)"/>, with the file table source replaced (tests pass one, so that
    /// they do not read the registry or a real install). The source gives the install folders of the games and the
    /// package paths.
    /// </summary>
    internal static IReadOnlyList<(string Path, string Pack)> GamePackages(
        AppSettings settings, Func<(IReadOnlyList<string> Installs, IReadOnlyList<string> Paths)> fileTable)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(fileTable);

        string? folder = settings.GameInstallFolder;
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
            return FromFolder(Path.GetFullPath(folder));
        return FromFileTable(fileTable);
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
    /// One scan for each run of the application: the first call starts it on a thread pool thread, later calls get
    /// the same task.
    /// </summary>
    public static Task<IReadOnlyDictionary<ulong, string>?> Shared(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Shared(() => GamePackages(settings));
    }

    /// <summary>
    /// <see cref="Shared(AppSettings)"/> with the package list replaced. A scan that fails gives null (the game was
    /// not found) and is not kept, so that a later call tries again.
    /// </summary>
    internal static Task<IReadOnlyDictionary<ulong, string>?> Shared(Func<IReadOnlyList<(string Path, string Pack)>> packages)
    {
        lock (SharedLock)
        {
            return s_shared ??= Task.Run(async () =>
            {
                try
                {
                    return await ScanAsync(packages(), CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    ResetShared();
                    return null;
                }
            });
        }
    }

    internal static void ResetShared()
    {
        lock (SharedLock) s_shared = null;
    }

    private static List<(string Path, string Pack)> FromFolder(string root)
    {
        var result = new List<(string, string)>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (string file in Directory.EnumerateFiles(root, "*.package", options).Order(StringComparer.Ordinal))
            result.Add((file, PackLabel(root, file)));
        return result;
    }

    private static List<(string Path, string Pack)> FromFileTable(
        Func<(IReadOnlyList<string> Installs, IReadOnlyList<string> Paths)> fileTable)
    {
        try
        {
            var (installs, paths) = fileTable();
            var result = new List<(string, string)>();
            foreach (string path in paths)
            {
                // The shortest install folder that holds the package is the game folder.
                string? root = installs.Where(d => IsBelow(d, path)).OrderBy(d => d.Length).FirstOrDefault();
                result.Add((path, root is null
                    ? Path.GetFileName(Path.GetDirectoryName(path)) ?? path
                    : PackLabel(root, path)));
            }
            return result;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No registry key, no folder, or a damaged definition: the game was not found.
            return [];
        }
    }

    private static (IReadOnlyList<string> Installs, IReadOnlyList<string> Paths) ReadFileTable()
    {
        var folders = new GameFolders();
        var table = new GameFileTable(folders) { FileTableEnabled = true };
        var installs = folders.Games.Select(SafeInstallDir).OfType<string>().ToList();
        return (installs, table.GameContent.Select(p => p.Path).ToList());
    }

    private static string? SafeInstallDir(Game game)
    {
        try { return game.UserInstallDir; }
        catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException) { return null; }
    }

    private static bool IsBelow(string folder, string path) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>The first folder below the game folder, or the file name of a package directly in it.</summary>
    private static string PackLabel(string root, string file)
    {
        string relative = Path.GetRelativePath(root, file);
        int cut = relative.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
        return cut < 0 ? relative : relative[..cut];
    }
}
