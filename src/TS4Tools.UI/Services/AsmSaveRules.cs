// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it decides where the state machine editor saves an edited state machine.

using TS4Tools.FileTable;

namespace TS4Tools.UI.Services;

/// <summary>The kind of the package that holds a state machine. It decides where a save goes.</summary>
public enum AsmPackageKind
{
    /// <summary>A package of the user: Save writes into it.</summary>
    Mod,

    /// <summary>A package of the game, or a package open read-only: only "Save as override" writes.</summary>
    Game,
}

/// <summary>
/// The rules for where an edited state machine is saved (spec section "Where a save goes"). When in doubt, a package
/// counts as a game package, so that the editor never writes into the game folder.
/// </summary>
public static class AsmSaveRules
{
    /// <summary>The macOS folder of the packs, beside <c>The Sims 4.app</c>.</summary>
    private const string MacPacksName = "The Sims 4 Packs";

    /// <summary>The kind of the package that holds the state machine (spec section "Where a save goes").</summary>
    /// <param name="packagePath">The file of the package; null or empty for a package that was never saved.</param>
    /// <param name="readOnly">True when the package is open read-only.</param>
    /// <param name="settings">The settings, for the game folder that the user named.</param>
    public static AsmPackageKind KindOf(string? packagePath, bool readOnly, AppSettings settings) =>
        KindOf(packagePath, readOnly, settings, GameInstallLocator.Find);

    /// <summary>
    /// Like <see cref="KindOf(string?, bool, AppSettings)"/>, with the lookup of the game replaced (tests pass it, so
    /// that they do not read the registry or a real install). A lookup that throws counts as "no game found".
    /// </summary>
    internal static AsmPackageKind KindOf(string? packagePath, bool readOnly, AppSettings settings, Func<GameInstall?> findGame)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(findGame);
        if (readOnly)
            return AsmPackageKind.Game;
        // A package that was never saved has no file, so it is not in the game folder.
        if (string.IsNullOrEmpty(packagePath))
            return AsmPackageKind.Mod;
        return IsInGameFolder(packagePath, settings, findGame) ? AsmPackageKind.Game : AsmPackageKind.Mod;
    }

    /// <summary>
    /// True when the path is inside a game folder: below the folder of the settings or of the found game (with the
    /// macOS packs folder), or below a folder that holds Data/Client/ClientFullBuild0.package, or below a folder
    /// named "The Sims 4 Packs".
    /// </summary>
    /// <remarks>
    /// The path is tested as it is written and at its real place (each link followed), and so is each game folder.
    /// A folder that ends in <c>.app</c> and holds the base package below <c>Contents</c> counts as a game folder too.
    /// A path that cannot be tested (a name that the system refuses, a folder that cannot be read) counts as inside.
    /// </remarks>
    internal static bool IsInGameFolder(string path, AppSettings settings, Func<GameInstall?> findGame)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(findGame);
        try
        {
            string full = Path.GetFullPath(path);
            string[] places = [full, AsmGameClipScan.RealPlace(null, full)];
            List<string> folders = [];
            foreach (string folder in GameFolders(settings, findGame))
                folders.AddRange([folder, AsmGameClipScan.RealPlace(null, folder)]);
            return places.Any(place => folders.Any(folder => IsBelow(place, folder)) || HasGameLayoutAbove(place));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // When in doubt, the path is in the game folder.
            return true;
        }
    }

    /// <summary>
    /// The full game folders that the settings name and that the lookup finds, with the macOS packs folder. A folder
    /// of the settings that is not a full path is left out: it has no place without the folder the tool started in.
    /// </summary>
    private static List<string> GameFolders(AppSettings settings, Func<GameInstall?> findGame)
    {
        List<string> folders = [];
        string? named = settings.GameInstallFolder;
        if (!string.IsNullOrWhiteSpace(named) && Path.IsPathFullyQualified(named))
        {
            // The folder as it is written holds the Contents folder that a .app stands for.
            folders.Add(Path.TrimEndingDirectorySeparator(Path.GetFullPath(named)));
            if (AsmGameClipScan.MacPacksFolder(AsmGameClipScan.SettingsGameFolder(named)) is { } packs)
                folders.Add(packs);
        }

        GameInstall? install;
        try
        {
            install = findGame();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A lookup that fails found no game. The test for the base package still applies.
            install = null;
        }
        if (install is not null)
        {
            folders.Add(Path.GetFullPath(install.Path));
            folders.AddRange(install.Roots.Select(Path.GetFullPath));
        }
        return folders;
    }

    /// <summary>
    /// True when the path or a folder above it holds the base package of the game (also below <c>Contents</c> for a
    /// folder that ends in <c>.app</c>), or is named "The Sims 4 Packs".
    /// </summary>
    private static bool HasGameLayoutAbove(string path)
    {
        for (string? folder = path; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            if (name.Equals(MacPacksName, StringComparison.OrdinalIgnoreCase)
                || File.Exists(Path.Combine(folder, AsmGameClipScan.BasePackage))
                || (name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(Path.Combine(folder, "Contents", AsmGameClipScan.BasePackage))))
                return true;
        }
        return false;
    }

    /// <summary>
    /// True when the full path is the folder or below it. The paths are compared name by name, so that
    /// <c>/games/Sims4Mods</c> is not below <c>/games/Sims4</c>, with the letter case rule of the scan.
    /// </summary>
    private static bool IsBelow(string path, string folder)
    {
        char[] separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];
        string[] pathParts = path.Split(separators, StringSplitOptions.RemoveEmptyEntries);
        string[] folderParts = folder.Split(separators, StringSplitOptions.RemoveEmptyEntries);
        if (folderParts.Length > pathParts.Length)
            return false;
        if (!AsmGameClipScan.PathNames.Equals(Path.GetPathRoot(path), Path.GetPathRoot(folder)))
            return false;
        for (int i = 0; i < folderParts.Length; i++)
        {
            if (!AsmGameClipScan.PathNames.Equals(pathParts[i], folderParts[i]))
                return false;
        }
        return true;
    }
}
