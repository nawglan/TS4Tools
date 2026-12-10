namespace TS4Tools.FileTable;

// Source: none. Legacy has no counterpart for The Sims 4: legacy_references/Sims4Tools/s4pi Extras/Filetable/GameFolders.cs
// lists Sims 3 packages from GameFolders.xml and has no priority between them. The nearest legacy code is that class.
// This one is new because a tool that looks for one resource in a game folder must take the copy that the game uses.

/// <summary>The package files of a game folder and the order in which the game reads them.</summary>
public static class GamePackages
{
    // One folder at a time, so that a folder that cannot be read is reported and the walk goes on. Hidden files are
    // listed, as Directory.EnumerateFiles(path, pattern, SearchOption) does.
    private static readonly EnumerationOptions s_oneFolder = new()
    {
        AttributesToSkip = FileAttributes.None,
        IgnoreInaccessible = false,
        MatchCasing = MatchCasing.CaseInsensitive,
        RecurseSubdirectories = false,
    };

    /// <summary>
    /// Every <c>*.package</c> file below <paramref name="folder"/>, in no stated order. A folder that cannot be read (no
    /// permission, or it went away during the walk) does not stop the walk: <paramref name="onUnreadable"/> gets the
    /// folder and the error, and the walk goes on with the other folders. A link to a folder is followed, as
    /// <see cref="Directory.EnumerateFiles(string, string, SearchOption)"/> does.
    /// </summary>
    public static IReadOnlyList<string> Below(string folder, Action<string, Exception>? onUnreadable = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.TryPop(out var current))
        {
            try
            {
                // Both lists are complete before one of them is used, so a folder that fails gives nothing.
                var packages = Directory.GetFiles(current, "*.package", s_oneFolder);
                var below = Directory.GetDirectories(current, "*", s_oneFolder);
                files.AddRange(packages);
                foreach (var next in below)
                    pending.Push(next);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                onUnreadable?.Invoke(current, ex);
            }
        }
        return files;
    }

    /// <summary>
    /// Package files in the order in which the game looks for a resource: a resource of an earlier package wins over a copy
    /// in a later one. The order comes from the game's own priority files, Data/Client/Resource.cfg and the
    /// ResourceClient.cfg of each pack: ClipHeader.package has priority -15, ClientDeltaBuild*.package -20,
    /// ClientFullBuild*.package -30, and the other client packages (strings, thumbnails, UI) less. A delta build holds the
    /// current copy of a resource whose old copy is still in the full build (all clips of ClientFullBuild0 have a newer
    /// copy in ClientDeltaBuild0-8), so the full build must come after it. Within one priority the order is the ordinal
    /// order of the path. The same rule is in "Game folders" of docs/agent-guide.md.
    /// </summary>
    public static IReadOnlyList<string> InGameOrder(IEnumerable<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return files.OrderBy(PriorityRank).ThenBy(f => f, StringComparer.Ordinal).ToList();
    }

    /// <summary>True for a file with the name <c>ClipHeader.package</c>, in any letter case.</summary>
    public static bool IsClipHeaderPackage(string file) =>
        Path.GetFileName(file).Equals("ClipHeader.package", StringComparison.OrdinalIgnoreCase);

    private static int PriorityRank(string file)
    {
        if (IsClipHeaderPackage(file))
            return 0;
        var name = Path.GetFileName(file);
        if (name.Contains("DeltaBuild", StringComparison.OrdinalIgnoreCase))
            return 1;
        if (name.Contains("FullBuild", StringComparison.OrdinalIgnoreCase))
            return 2;
        return 3;
    }
}
