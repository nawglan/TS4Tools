// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it lists the clips of the installed game for the state machine viewer.

using TS4Tools.FileTable;
using TS4Tools.Package;

namespace TS4Tools.UI.Services;

/// <summary>How a scan of the game clips ended.</summary>
public enum AsmGameScanStatus
{
    /// <summary>The game was found and its clips were read.</summary>
    Found,

    /// <summary>No game folder is set and the tool found no game.</summary>
    NotFound,

    /// <summary>The game folder of the settings does not hold the base package of the game, so it is not the game.</summary>
    NotAGameFolder,

    /// <summary>The game folder was found, but its clips were not read.</summary>
    Failed,
}

/// <summary>The outcome of a scan of the game clips.</summary>
/// <param name="Status">How the scan ended.</param>
/// <param name="Clips">Clip instance to pack label. Null unless the status is <see cref="AsmGameScanStatus.Found"/>.</param>
/// <param name="Folder">The game folder that was used, or null when none was found.</param>
/// <param name="Packages">The number of package files below the game folder.</param>
/// <param name="Skipped">The number of package files that were not readable.</param>
/// <param name="Detail">Why a scan failed, without the profile folder of the user. Null for the other states.</param>
public sealed record AsmGameScan(AsmGameScanStatus Status, IReadOnlyDictionary<ulong, string>? Clips, string? Folder,
    int Packages, int Skipped, string? Detail)
{
    /// <summary>A scan that found the game, for a caller that has the clips already (tests).</summary>
    public static AsmGameScan Of(IReadOnlyDictionary<ulong, string> clips)
    {
        ArgumentNullException.ThrowIfNull(clips);
        return new(AsmGameScanStatus.Found, clips, null, 0, 0, null);
    }

    /// <summary>No game folder is set, and the tool found no game.</summary>
    public static AsmGameScan NotFound { get; } = new(AsmGameScanStatus.NotFound, null, null, 0, 0, null);
}

/// <summary>Finds the clips of the installed game. It only reads: it never writes to the game folder.</summary>
public static class AsmGameClipScan
{
    /// <summary>
    /// The file that makes a folder the game folder, below the folder. <see cref="GameInstallLocator"/> has the
    /// same test for a game that it finds (its <c>IsGameFolder</c> is private). Keep the two the same, so that a
    /// folder gets one answer in the settings and in TS4TOOLS_GAME_DIR.
    /// </summary>
    private static readonly string BasePackage = Path.Combine("Data", "Client", "ClientFullBuild0.package");

    private static readonly Lock SharedLock = new();
    private static Task<AsmGameScan>? s_shared;

    /// <summary>
    /// Scans the game: all *.package files below the game folder. The game folder is the folder of the settings
    /// when one is set, else the folder that <see cref="GameInstallLocator.Find()"/> finds.
    /// </summary>
    /// <remarks>
    /// A folder of the settings must hold <c>Data/Client/ClientFullBuild0.package</c>. When it does not, the tool
    /// does not use another folder in silence: the scan ends as <see cref="AsmGameScanStatus.NotAGameFolder"/>. A
    /// folder that ends in <c>.app</c> (macOS, in any letter case, with or without a separator at its end) stands
    /// for its <c>Contents</c> folder. On macOS the packs are in
    /// <c>&lt;dir&gt;/The Sims 4 Packs</c> beside <c>&lt;dir&gt;/The Sims 4.app</c>, and the scan reads them too.
    /// </remarks>
    public static Task<AsmGameScan> ScanAsync(AppSettings settings, CancellationToken cancellationToken) =>
        ScanAsync(settings, GameInstallLocator.Find, cancellationToken);

    /// <summary>
    /// Like <see cref="ScanAsync(AppSettings, CancellationToken)"/>, with the lookup of the game replaced (tests pass
    /// one, so that they do not read the registry or a real install).
    /// </summary>
    internal static async Task<AsmGameScan> ScanAsync(AppSettings settings, Func<GameInstall?> findGame, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(findGame);

        string? folder;
        IReadOnlyList<string> roots;
        if (!string.IsNullOrWhiteSpace(settings.GameInstallFolder))
        {
            folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(settings.GameInstallFolder));
            if (folder.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                folder = Path.Combine(folder, "Contents");
            if (!File.Exists(Path.Combine(folder, BasePackage)))
                return new AsmGameScan(AsmGameScanStatus.NotAGameFolder, null, folder, 0, 0, null);
            roots = MacPacksFolder(folder) is { } packs ? [folder, packs] : [folder];
        }
        else
        {
            if (findGame() is not { } install)
                return AsmGameScan.NotFound;
            folder = install.Path;
            roots = install.Roots;
        }

        var packages = roots.SelectMany(FromFolder).ToList();
        var clips = new Dictionary<ulong, string>();
        int skipped = 0;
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
                // Not a readable package: count it and go on.
                skipped++;
            }
        }

        // The game has clips. A scan that read none did not check the game, so it must not count as a check.
        if (clips.Count == 0)
        {
            string detail = string.Create(CultureInfo.InvariantCulture,
                $"no clip was read from {packages.Count} package file(s), of which {skipped} could not be read");
            return new AsmGameScan(AsmGameScanStatus.Failed, null, folder, packages.Count, skipped, detail);
        }
        return new AsmGameScan(AsmGameScanStatus.Found, clips, folder, packages.Count, skipped, null);
    }

    /// <summary>
    /// The shared scan: the first call starts it on a thread pool thread, later calls get the same task. A scan
    /// that found the game and read each package is kept until <see cref="ResetShared"/>. Each other outcome is not
    /// kept, so that the next call scans again: also a scan that found the game and could not read some packages
    /// (a drive that went away in the middle), because its clips are not complete. The task never fails: an error
    /// gives <see cref="AsmGameScanStatus.Failed"/>.
    /// </summary>
    public static Task<AsmGameScan> Shared(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Shared(() => ScanAsync(settings, CancellationToken.None));
    }

    /// <summary><see cref="Shared(AppSettings)"/> with the scan replaced (for tests).</summary>
    internal static Task<AsmGameScan> Shared(Func<Task<AsmGameScan>> scanGame)
    {
        ArgumentNullException.ThrowIfNull(scanGame);
        lock (SharedLock)
        {
            if (s_shared is { } running)
                return running;

            Task<AsmGameScan>? scan = null;
            var start = new Task<Task<AsmGameScan>>(async () =>
            {
                AsmGameScan result;
                try
                {
                    result = await scanGame().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Debug.WriteLine($"[TS4Tools] The scan of the game clips failed: {ErrorText.Full(ex)}");
                    result = new AsmGameScan(AsmGameScanStatus.Failed, null, null, 0, 0, ErrorText.Of(ex));
                }
                // Keep only a complete scan of the game. Forget another outcome, but only if the cache still holds
                // this scan (a reset may have started another).
                if (result.Status != AsmGameScanStatus.Found || result.Skipped > 0)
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

    /// <summary>
    /// The packs folder of a macOS install: <c>&lt;dir&gt;/The Sims 4 Packs</c> for the game folder
    /// <c>&lt;dir&gt;/The Sims 4.app/Contents</c>, when it exists. <see cref="GameInstallLocator"/> has the same rule
    /// for a game that it finds; this one is for the folder of the settings.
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
