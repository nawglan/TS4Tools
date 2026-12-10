// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it lists the clips of the installed game for the state machine viewer.

using TS4Tools.FileTable;
using TS4Tools.Package;

namespace TS4Tools.UI.Services;

/// <summary>How a scan of the game clips ended.</summary>
public enum AsmGameScanStatus
{
    /// <summary>
    /// The game was found and clips were read. <see cref="AsmGameScan.Skipped"/> tells how many package files were
    /// not readable: when it is above 0, the clips are not complete.
    /// </summary>
    Found,

    /// <summary>No game folder is named and the tool found no game.</summary>
    NotFound,

    /// <summary>
    /// The folder that the user named (in the settings, or in the variable TS4TOOLS_GAME_DIR) does not hold the base
    /// package of the game, so it is not the game.
    /// </summary>
    NotAGameFolder,

    /// <summary>The game folder was found, but its clips were not read.</summary>
    Failed,
}

/// <summary>
/// The outcome of a scan of the game clips. Each outcome is made by one of the four members
/// <see cref="Found"/>, <see cref="NotFound"/>, <see cref="NotAGameFolder"/> and <see cref="Failed"/>, so that an
/// outcome always has what its status needs.
/// </summary>
public sealed class AsmGameScan
{
    private static readonly IReadOnlyDictionary<ulong, string> NoClips = ReadOnlyDictionary<ulong, string>.Empty;

    private AsmGameScan(AsmGameScanStatus status, IReadOnlyDictionary<ulong, string> clips, string? folder, int packages,
        int skipped, string? detail, bool fromVariable, bool notFullPath = false)
    {
        NotFullPath = notFullPath;
        Status = status;
        Clips = clips;
        Folder = folder;
        Packages = packages;
        Skipped = skipped;
        Detail = detail;
        FromVariable = fromVariable;
    }

    /// <summary>How the scan ended.</summary>
    public AsmGameScanStatus Status { get; }

    /// <summary>Clip instance to pack label. Empty unless the status is <see cref="AsmGameScanStatus.Found"/>.</summary>
    public IReadOnlyDictionary<ulong, string> Clips { get; }

    /// <summary>The game folder that was used or refused, or null when none is known.</summary>
    public string? Folder { get; }

    /// <summary>The number of package files below the game folder.</summary>
    public int Packages { get; }

    /// <summary>
    /// The number of package files that were not readable, plus the folders of the game that went away during the
    /// scan or could not be read. Above 0, the clips of a found game are not complete.
    /// </summary>
    public int Skipped { get; }

    /// <summary>Why a scan failed, without the profile folder of the user. Null for the other states.</summary>
    public string? Detail { get; }

    /// <summary>
    /// For <see cref="AsmGameScanStatus.NotAGameFolder"/>: true when the folder comes from the variable
    /// TS4TOOLS_GAME_DIR, false when it comes from the settings.
    /// </summary>
    public bool FromVariable { get; }

    /// <summary>
    /// For <see cref="AsmGameScanStatus.NotAGameFolder"/>: true when the folder of the settings was refused because
    /// it is not a full path. The scan did not look into it then.
    /// </summary>
    public bool NotFullPath { get; }

    /// <summary>No game folder is named, and the tool found no game.</summary>
    public static AsmGameScan NotFound { get; } = new(AsmGameScanStatus.NotFound, NoClips, null, 0, 0, null, false);

    /// <summary>The game was found and clips were read.</summary>
    /// <exception cref="ArgumentException">
    /// There is no clip. The game has clips, so a scan that read none is <see cref="Failed"/>, not a check.
    /// </exception>
    public static AsmGameScan Found(IReadOnlyDictionary<ulong, string> clips, string? folder = null, int packages = 0, int skipped = 0)
    {
        ArgumentNullException.ThrowIfNull(clips);
        if (clips.Count == 0)
            throw new ArgumentException("A scan that found the game has clips.", nameof(clips));
        return new(AsmGameScanStatus.Found, clips, folder, packages, skipped, null, false);
    }

    /// <summary>The folder that the user named is not the game.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="fromVariable">True when the variable TS4TOOLS_GAME_DIR named it, false for the settings.</param>
    public static AsmGameScan NotAGameFolder(string folder, bool fromVariable = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        return new(AsmGameScanStatus.NotAGameFolder, NoClips, folder, 0, 0, null, fromVariable);
    }

    /// <summary>The folder of the settings is not a full path, so the scan did not use it.</summary>
    /// <param name="folder">The text of the settings.</param>
    public static AsmGameScan NotAFullPath(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        return new(AsmGameScanStatus.NotAGameFolder, NoClips, folder, 0, 0, null, false, notFullPath: true);
    }

    /// <summary>
    /// The clips of the game were not read because of an error. It never throws: an error without a message gives
    /// the name of its type as the detail, so that a failure path cannot fail again.
    /// </summary>
    public static AsmGameScan FailedBy(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        string detail = ErrorText.Of(error);
        return Failed(string.IsNullOrWhiteSpace(detail) ? error.GetType().Name : detail);
    }

    /// <summary>The clips of the game were not read.</summary>
    /// <param name="detail">Why, without the profile folder of the user.</param>
    /// <param name="folder">The game folder, when one was found.</param>
    /// <param name="packages">The number of package files below it.</param>
    /// <param name="skipped">The number of package files and folders that were not readable.</param>
    public static AsmGameScan Failed(string detail, string? folder = null, int packages = 0, int skipped = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(detail);
        return new(AsmGameScanStatus.Failed, NoClips, folder, packages, skipped, detail, false);
    }
}

/// <summary>Finds the clips of the installed game. It only reads: it never writes to the game folder.</summary>
public static class AsmGameClipScan
{
    /// <summary>
    /// The file that makes a folder the game folder, below the folder. This is a copy of a private rule of
    /// <see cref="GameInstallLocator"/> (<c>IsGameFolder</c>), so that the settings and TS4TOOLS_GAME_DIR have the
    /// same test for the base package. Two rules apply to the settings only, and the locator does not have them:
    /// a folder that ends in <c>.app</c> stands for its <c>Contents</c>, and a path that is not full is refused.
    /// The variable must name the folder that holds <c>Data</c>. Replace this copy when the locator has a public
    /// entry for a named folder.
    /// </summary>
    internal static readonly string BasePackage = Path.Combine("Data", "Client", "ClientFullBuild0.package");

    /// <summary>
    /// Compares the names in a path: without letter case, except on Linux, whose file systems tell the case.
    /// </summary>
    internal static readonly StringComparer PathNames = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    private static readonly Lock SharedLock = new();
    private static Task<AsmGameScan>? s_shared;

    /// <summary>
    /// Scans the game: all *.package files below the game folder. The game folder is the folder of the settings
    /// when one is set, else the folder that <see cref="GameInstallLocator.Find()"/> finds.
    /// </summary>
    /// <remarks>
    /// <para>A folder of the settings must be a full path and must hold
    /// <c>Data/Client/ClientFullBuild0.package</c>. When it does not, the tool does not use another folder in
    /// silence: the scan ends as <see cref="AsmGameScanStatus.NotAGameFolder"/>. A folder that ends in <c>.app</c>
    /// (macOS, in any letter case, with or without a separator at its end) stands for its <c>Contents</c> folder.
    /// On macOS the packs are in <c>&lt;dir&gt;/The Sims 4 Packs</c> beside <c>&lt;dir&gt;/The Sims 4.app</c>, and
    /// the scan reads them too.</para>
    /// <para>The locator gives no game when the variable TS4TOOLS_GAME_DIR names a folder that is not the game. The
    /// scan then ends as <see cref="AsmGameScanStatus.NotAGameFolder"/> for that folder, so that the user learns
    /// which name was refused.</para>
    /// <para>The scan follows a link to a folder, because a user can move a pack to another disk and link it. It
    /// reads each folder one time, by the place that the folder really is, so a link back into the game folder (a
    /// circle) and two links to one folder do not repeat files. A package file that is a link is read too.</para>
    /// <para>The method lists the folder before its first await. Call it from a thread pool thread, as
    /// <see cref="Shared(AppSettings)"/> does.</para>
    /// </remarks>
    internal static Task<AsmGameScan> ScanAsync(AppSettings settings, CancellationToken cancellationToken) =>
        ScanAsync(settings, GameInstallLocator.Find, Environment.GetEnvironmentVariable, cancellationToken);

    /// <summary>
    /// Like <see cref="ScanAsync(AppSettings, CancellationToken)"/>, with the lookup of the game and the read of an
    /// environment variable replaced (tests pass them, so that they do not read the registry, a real install or the
    /// variables of the machine).
    /// </summary>
    internal static async Task<AsmGameScan> ScanAsync(AppSettings settings, Func<GameInstall?> findGame,
        Func<string, string?> environment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(findGame);
        ArgumentNullException.ThrowIfNull(environment);

        string folder;
        IReadOnlyList<string> roots;
        if (!string.IsNullOrWhiteSpace(settings.GameInstallFolder))
        {
            // A path that is not full depends on the folder that the application was started in.
            if (!Path.IsPathFullyQualified(settings.GameInstallFolder))
                return AsmGameScan.NotAFullPath(settings.GameInstallFolder);
            folder = SettingsGameFolder(settings.GameInstallFolder);
            if (!File.Exists(Path.Combine(folder, BasePackage)))
                return AsmGameScan.NotAGameFolder(folder);
            roots = MacPacksFolder(folder) is { } packs ? [folder, packs] : [folder];
        }
        else
        {
            if (findGame() is not { } install)
            {
                // The locator refuses a variable that names a folder that is not the game, and gives null.
                string? named = environment(GameInstallLocator.EnvironmentVariable);
                return string.IsNullOrWhiteSpace(named) ? AsmGameScan.NotFound : AsmGameScan.NotAGameFolder(named, fromVariable: true);
            }
            folder = install.Path;
            roots = install.Roots;
        }

        // A folder that went away during the walk, or that cannot be read, counts as not readable, so that such a
        // scan is not kept as complete. The other folders and roots are still read. When no package file is left,
        // the scan fails with the reason of the first such folder: "no package file" alone would hide it.
        int skipped = 0;
        string? firstError = null;
        var packages = new List<(string Path, string Pack)>();
        foreach (string root in roots)
            packages.AddRange(FromFolder(root, ref skipped, ref firstError));
        if (packages.Count == 0)
        {
            return firstError is null
                ? AsmGameScan.Failed("no package file was found below the game folder", folder)
                : AsmGameScan.Failed($"the game folder could not be read: {firstError}", folder, 0, skipped);
        }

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
                // Not a readable package: count it and go on.
                skipped++;
            }
        }

        // The game has clips. A scan that read none did not check the game, so it must not count as a check.
        if (clips.Count == 0)
        {
            string detail = string.Create(CultureInfo.InvariantCulture,
                $"no clip was read from {Count(packages.Count, "package file")}; {Count(skipped, "item")} could not be read");
            return AsmGameScan.Failed(detail, folder, packages.Count, skipped);
        }
        return AsmGameScan.Found(clips, folder, packages.Count, skipped);
    }

    /// <summary>A number with its noun, for a message: "1 package file", "2 package files".</summary>
    internal static string Count(int number, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{number} {noun}{(number == 1 ? "" : "s")}");

    /// <summary>
    /// The shared scan: the first call starts it on a thread pool thread, later calls get the same task. A scan
    /// that found the game and read each package is kept until <see cref="ResetShared"/>. Each other outcome is not
    /// kept, so that the next call scans again: also a scan that found the game and could not read some packages
    /// (a drive that went away in the middle), because its clips are not complete. A package file that is never
    /// readable makes each call scan again; the outcome gives the number of such files. The task never fails: an
    /// error gives <see cref="AsmGameScanStatus.Failed"/> and one entry in the crash log.
    /// </summary>
    public static Task<AsmGameScan> Shared(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return Shared(() => ScanAsync(settings, CancellationToken.None),
            ex => CrashLog.Write("AsmGameClipScan", ex, terminating: false));
    }

    /// <summary>
    /// <see cref="Shared(AppSettings)"/> with the scan and the log of an error replaced (for tests, which must not
    /// write to the crash log of the user).
    /// </summary>
    internal static Task<AsmGameScan> Shared(Func<Task<AsmGameScan>> scanGame, Action<Exception>? logError = null)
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
                    // Nothing in this block can throw: a second failure here would leave a failed task in the cache.
                    try
                    {
                        logError?.Invoke(ex);
                    }
                    catch (Exception logFailure) when (logFailure is not OutOfMemoryException)
                    {
                        // The log is not the result. The scan still reports the first error.
                    }
                    result = AsmGameScan.FailedBy(ex);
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
    /// The game folder that a full path of the settings names: the path without a separator at its end, and for a
    /// folder that ends in <c>.app</c> (in any letter case), its <c>Contents</c> folder.
    /// </summary>
    internal static string SettingsGameFolder(string fullPath)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        return folder.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? Path.Combine(folder, "Contents") : folder;
    }

    /// <summary>
    /// The packs folder of a macOS install: <c>&lt;dir&gt;/The Sims 4 Packs</c> for the game folder
    /// <c>&lt;dir&gt;/The Sims 4.app/Contents</c>, when it exists. The names are compared without letter case, as
    /// the test for <c>.app</c> is, because the folder of the settings is text that a user types. This is a copy of
    /// a private rule of <see cref="GameInstallLocator"/> (<c>MacPacksFolder</c>), for the folder of the settings.
    /// Replace it when the locator has a public entry for a named folder.
    /// </summary>
    internal static string? MacPacksFolder(string game)
    {
        string contents = Path.TrimEndingDirectorySeparator(game);
        if (!Path.GetFileName(contents).Equals("Contents", StringComparison.OrdinalIgnoreCase)) return null;
        string? app = Path.GetDirectoryName(contents);
        if (app is null || !app.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) return null;
        string? parent = Path.GetDirectoryName(app);
        if (parent is null) return null;
        string packs = Path.Combine(parent, Path.GetFileNameWithoutExtension(app) + " Packs");
        return Directory.Exists(packs) ? packs : null;
    }

    /// <summary>The most links that the scan follows to find the real place of one folder.</summary>
    private const int MaxLinkHops = 40;

    /// <summary>
    /// The package files below a folder. <paramref name="gone"/> counts the folders (the root too) that went away
    /// during the walk or cannot be read, and <paramref name="firstError"/> gets the reason of the first one.
    /// </summary>
    private static List<(string Path, string Pack)> FromFolder(string root, ref int gone, ref string? firstError)
    {
        // The walk is by hand, so that it can follow a link to a folder and still read each folder one time. Each
        // folder goes with its real place: the place that it is in when every link on the way to it is followed.
        var here = new EnumerationOptions { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        var seen = new HashSet<string>(PathNames);
        var pending = new Stack<(string Walked, string Real)>();
        pending.Push((root, RealPlace(null, Path.GetFullPath(root))));
        var files = new List<string>();
        while (pending.TryPop(out var folder))
        {
            // A link back into the game folder, or a second way to a folder, leads to a place that was read.
            if (!seen.Add(folder.Real))
                continue;
            string[] below;
            try
            {
                files.AddRange(Directory.EnumerateFiles(folder.Walked, "*.package", here));
                below = Directory.GetDirectories(folder.Walked, "*", here);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The folder went away during the scan (an update of the game, a drive that is gone), or cannot be
                // read (a link that leads to itself, an error of the drive): count it, keep the first reason, and
                // go on with the others. One such folder must not take the clips of the whole game away. A folder
                // with no permission does not come here: the walk leaves it out with no error.
                // A link that leads nowhere is left out and not counted. Linux and macOS do not list such a link as
                // a folder at all; Windows lists it, and the read of it fails. The result is the same on each.
                if (IsLinkToNowhere(folder.Walked))
                    continue;
                firstError ??= ErrorText.Of(ex);
                gone++;
                continue;
            }
            // The folders are taken in the order of their names, so that the same input gives the same result:
            // of two ways to one folder, the way that comes first in that order is the one that is read.
            Array.Sort(below, StringComparer.Ordinal);
            for (int i = below.Length - 1; i >= 0; i--)
                pending.Push((below[i], RealPlace(folder.Real, Path.GetFileName(Path.TrimEndingDirectorySeparator(below[i])))));
        }
        files.Sort(StringComparer.Ordinal);
        return [.. files.Select(file => (file, PackLabel(root, file)))];
    }

    /// <summary>
    /// True for a link that leads to no folder: to itself (two links that lead to each other), or to a folder that
    /// is gone. False for a folder that is not a link, and for a link to a folder that exists.
    /// </summary>
    internal static bool IsLinkToNowhere(string folder)
    {
        DirectoryInfo info;
        try
        {
            info = new DirectoryInfo(folder);
            if (info.LinkTarget is null)
                return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not known to be a link: the caller counts the folder as not readable.
            return false;
        }

        try
        {
            return info.ResolveLinkTarget(returnFinalTarget: true) is not { Exists: true };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The system cannot follow the link to an end: too many links, which is a link that leads to itself.
            return true;
        }
    }

    /// <summary>
    /// The real place of a path: the path that is left when each link in it is replaced by its target, part by
    /// part from the start, as the system does when it opens a path. So two ways to one folder have one real
    /// place, also when a link target passes through another link or holds <c>..</c>.
    /// </summary>
    /// <param name="realStart">A real place to start from, or null to start at the root of the path.</param>
    /// <param name="path">The rest of the path: a full path when <paramref name="realStart"/> is null.</param>
    /// <remarks>
    /// The scan follows at most <see cref="MaxLinkHops"/> links for one path. Past that, and for a link that cannot
    /// be read, the rest of the path counts as it is written. The walk still ends then: the system refuses a
    /// path with too many links, so such a folder is not listed.
    /// </remarks>
    internal static string RealPlace(string? realStart, string path)
    {
        char[] separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
        string real = realStart ?? Path.GetPathRoot(path) ?? string.Empty;
        string rest = realStart is null ? path[real.Length..] : path;
        // The parts that are still to come, the next one on top.
        var parts = new Stack<string>(rest.Split(separators, StringSplitOptions.RemoveEmptyEntries).Reverse());
        int hops = 0;
        while (parts.TryPop(out string? part))
        {
            if (part == ".")
                continue;
            if (part == "..")
            {
                // "real" has no link in it, so its parent is the folder above it.
                real = Path.GetDirectoryName(real) ?? real;
                continue;
            }

            string next = Path.Combine(real, part);
            string? target = null;
            if (hops < MaxLinkHops)
            {
                try
                {
                    target = new DirectoryInfo(next).LinkTarget;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // A link that cannot be read: the part counts as it is written.
                }
            }
            if (target is null)
            {
                real = next;
                continue;
            }

            // The target takes the place of the link. A full path starts again at its root. Another target counts
            // from the real folder that holds the link. Its parts can be links too, so they go through this loop.
            hops++;
            if (Path.IsPathFullyQualified(target))
            {
                real = Path.GetPathRoot(target) ?? string.Empty;
                target = target[real.Length..];
            }
            foreach (string targetPart in target.Split(separators, StringSplitOptions.RemoveEmptyEntries).Reverse())
                parts.Push(targetPart);
        }
        return Path.TrimEndingDirectorySeparator(real);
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
