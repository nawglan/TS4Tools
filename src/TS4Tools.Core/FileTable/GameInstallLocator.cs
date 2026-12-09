namespace TS4Tools.FileTable;

// Source: none. Legacy has no counterpart for The Sims 4: legacy_references/Sims4Tools/s4pi Extras/Filetable/GameFolders.cs
// finds Sims 3 folders through GameFolders.xml. The registry code follows GameFolders.ReadWindowsRegistry.
// The nearest legacy code is that class; this one is new because the Blender commands need the game install as a default.
//
// Only the Steam search on Linux has been tested on a real install. The Windows and macOS locations
// (registry, default folders, Steam roots, The Sims 4 Packs folder) are not tested on a real install.

/// <summary>A found game install.</summary>
/// <param name="Path">The folder that holds Data/Client.</param>
/// <param name="Roots">Path and, on macOS, the separate packs folder.</param>
/// <param name="Source">"TS4TOOLS_GAME_DIR", "Steam", "EA app" or "default folder".</param>
public sealed record GameInstall(string Path, IReadOnlyList<string> Roots, string Source);

/// <summary>Finds the Sims 4 game install.</summary>
public static class GameInstallLocator
{
    /// <summary>The environment variable that names the game folder.</summary>
    public const string EnvironmentVariable = "TS4TOOLS_GAME_DIR";

    /// <summary>The Steam app id of The Sims 4.</summary>
    public const string SteamAppId = "1222670";

    private const long MaxVdfBytes = 1024 * 1024;
    private const string BasePackage = "ClientFullBuild0.package";

    // A .vdf file is untrusted input: this expression reads only "path" lines.
    private static readonly Regex s_pathLine = new("\"path\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));

    /// <summary>
    /// Searches in this order, and the first valid folder wins: the environment variable, Steam, the EA app
    /// registry entry (Windows), the default folders. A variable that names no game folder gives null.
    /// </summary>
    public static GameInstall? Find()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        List<string> steamRoots = [];
        List<string> defaults = [];
        if (OperatingSystem.IsWindows())
        {
            steamRoots.Add(@"C:\Program Files (x86)\Steam");
            defaults.Add(@"C:\Program Files\EA Games\The Sims 4");
            defaults.Add(@"C:\Program Files (x86)\Origin Games\The Sims 4");
        }
        else if (OperatingSystem.IsMacOS())
        {
            steamRoots.Add(Path.Combine(home, "Library", "Application Support", "Steam"));
            defaults.Add("/Applications/The Sims 4.app/Contents");
            defaults.Add(Path.Combine(home, "Applications", "The Sims 4.app", "Contents"));
        }
        else
        {
            steamRoots.Add(Path.Combine(home, ".steam", "steam"));
            steamRoots.Add(Path.Combine(home, ".local", "share", "Steam"));
        }
        return Find(Environment.GetEnvironmentVariable, steamRoots, defaults, DefaultRegistryInstallDir);
    }

    /// <summary>For tests: every outside fact comes through the arguments.</summary>
    internal static GameInstall? Find(Func<string, string?> environment, IReadOnlyList<string> steamRoots,
        IReadOnlyList<string> defaultFolders, Func<string?> registryInstallDir)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(steamRoots);
        ArgumentNullException.ThrowIfNull(defaultFolders);
        ArgumentNullException.ThrowIfNull(registryInstallDir);

        var named = environment(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(named))
        {
            // The user named a folder: do not use another one in silence.
            return IsGameFolder(named) ? Make(named, "TS4TOOLS_GAME_DIR") : null;
        }

        foreach (var root in steamRoots)
        {
            List<string> libraries = [.. ReadSteamLibraries(Path.Combine(root, "steamapps", "libraryfolders.vdf"))];
            libraries.Add(root);
            foreach (var library in libraries)
            {
                var candidate = Path.Combine(library, "steamapps", "common", "The Sims 4");
                if (IsGameFolder(candidate)) return Make(candidate, "Steam");
            }
        }

        var ea = registryInstallDir();
        if (!string.IsNullOrWhiteSpace(ea) && IsGameFolder(ea)) return Make(ea, "EA app");

        foreach (var folder in defaultFolders)
        {
            if (IsGameFolder(folder)) return Make(folder, "default folder");
        }
        return null;
    }

    /// <summary>The "path" values of a Steam libraryfolders.vdf, with the backslash escapes undone. No values if the file is missing or over 1 MB.</summary>
    internal static IReadOnlyList<string> ReadSteamLibraries(string libraryFoldersVdf)
    {
        string text;
        try
        {
            var info = new FileInfo(libraryFoldersVdf);
            if (!info.Exists || info.Length > MaxVdfBytes) return [];
            text = File.ReadAllText(libraryFoldersVdf);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }

        List<string> result = [];
        try
        {
            foreach (Match m in s_pathLine.Matches(text))
            {
                var value = Unescape(m.Groups[1].Value);
                if (value.Length > 0) result.Add(value);
            }
        }
        catch (RegexMatchTimeoutException)
        {
            return [];
        }
        return result;
    }

    private static string Unescape(string value) => value.Replace(@"\\", @"\").Replace(@"\""", "\"");

    private static bool IsGameFolder(string folder)
    {
        try
        {
            return File.Exists(Path.Combine(folder, "Data", "Client", BasePackage));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static GameInstall Make(string folder, string source)
    {
        var packs = MacPacksFolder(folder);
        return new GameInstall(folder, packs is null ? [folder] : [folder, packs], source);
    }

    // The macOS EA app keeps the packs in "The Sims 4 Packs" next to "The Sims 4.app"
    // (see "Game folders" in docs/agent-guide.md).
    private static string? MacPacksFolder(string folder)
    {
        var contents = Path.TrimEndingDirectorySeparator(folder);
        if (!Path.GetFileName(contents).Equals("Contents", StringComparison.Ordinal)) return null;
        var app = Path.GetDirectoryName(contents);
        if (app is null || !app.EndsWith(".app", StringComparison.Ordinal)) return null;
        var parent = Path.GetDirectoryName(app);
        if (parent is null) return null;
        var packs = Path.Combine(parent, Path.GetFileNameWithoutExtension(app) + " Packs");
        return Directory.Exists(packs) ? packs : null;
    }

    private static string? DefaultRegistryInstallDir() =>
        OperatingSystem.IsWindows() ? ReadWindowsRegistry() : null;

    [SupportedOSPlatform("windows")]
    private static string? ReadWindowsRegistry()
    {
        foreach (var key in new[] { @"SOFTWARE\Maxis\The Sims 4", @"SOFTWARE\WOW6432Node\Maxis\The Sims 4" })
        {
            try
            {
                using var rk = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key);
                if (rk?.GetValue("Install Dir") is string dir && dir.Length > 0) return dir;
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // Try the next key.
            }
        }
        return null;
    }
}
