// No legacy equivalent: legacy_references/Sims4Tools/s4pi Extras/Filetable/GameFolders.cs lists Sims 3 packages from
// GameFolders.xml and has no priority between them. The nearest legacy code is that class. This one is new because a
// command that looks for one clip or rig in a game folder must take the copy that the game uses.
// It is internal: its order is right for the packages of clips, clip headers and rigs only (see InGameOrder), so it is
// no rule for a library user. It was in the command-line tool; it moved here so that the rig lookup of TS4Tools.Morphs
// (MorphRigs) takes the same copy as 'blender' without a second copy of the rule. TS4Tools.Morphs compiles this file
// into its own assembly (a Compile item with a Link in its project file), so this file uses public members of
// TS4Tools.Core only. That copy has a namespace of its own: a project that sees the internals of Core and of Morphs
// would find two types with one full name (CS0433), as the comment of IO/TemporaryFile.cs says for its copies.

using TS4Tools.Package;

#if TS4TOOLS_GAMEPACKAGES_MORPHS
namespace TS4Tools.Morphs.FileTable;
#else
namespace TS4Tools.FileTable;
#endif

/// <summary>
/// The package files of a game folder, and the order in which the game reads the packages that hold clips, clip headers
/// and rigs. Not public: the order is right for those packages only (see <see cref="InGameOrder"/>), so it is no
/// general rule for a library user. The <c>blender</c> command of the CLI and the rig lookup of TS4Tools.Morphs use it.
/// </summary>
internal static class GamePackages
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
    /// <see cref="Directory.EnumerateFiles(string, string, SearchOption)"/> does, but each folder is read one time: a
    /// link that leads back into the walk (to a parent folder, or to a folder that another link leads to) is not
    /// entered again. The plain recursive enumeration has no such guard. With one link to a parent folder it lists
    /// each package about 40 times, and with two it does not end.
    /// </summary>
    public static IReadOnlyList<string> Below(string folder, Action<string, Exception>? onUnreadable = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        var files = new List<string>();
        // Each folder goes with its real place: the path that it has when every link on the way to it is followed.
        var places = new PathCanonicalizer();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<(string Walked, string Real)>();
        pending.Push((folder, places.Resolve(folder)));
        while (pending.TryPop(out var current))
        {
            if (!seen.Add(current.Real))
                continue;
            try
            {
                // Both lists are complete before one of them is used, so a folder that fails gives nothing.
                var packages = Directory.GetFiles(current.Walked, "*.package", s_oneFolder);
                var below = Directory.GetDirectories(current.Walked, "*", s_oneFolder);
                files.AddRange(packages);
                // In the order of the names, so that the same tree gives the same list: of two ways to one folder,
                // the way that comes first in that order is the one that is read.
                Array.Sort(below, StringComparer.Ordinal);
                for (int i = below.Length - 1; i >= 0; i--)
                    pending.Push((below[i], RealPlace(places, current.Real, below[i])));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                onUnreadable?.Invoke(current.Walked, ex);
            }
        }
        return files;
    }

    /// <summary>The real place of a folder below a folder whose real place is known. Only a link needs a question to
    /// the file system; any other folder is its name below the real place of its parent.</summary>
    private static string RealPlace(PathCanonicalizer places, string parentReal, string folder)
    {
        bool link;
        try
        {
            link = File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The read of the folder itself reports the error.
            link = false;
        }
        return link ? places.Resolve(folder) : Path.Combine(parentReal, Path.GetFileName(folder));
    }

    /// <summary>
    /// Package files in the order in which the game looks for a clip, a clip header or a rig: a resource of an earlier
    /// package wins over a copy in a later one. The order comes from the game's own priority files,
    /// Data/Client/Resource.cfg and the ResourceClient.cfg of each pack: ClipHeader.package has priority -15,
    /// ClientDeltaBuild*.package -20 and ClientFullBuild*.package -30. A delta build holds the current copy of a
    /// resource whose old copy is still in the full build (all clips of ClientFullBuild0 have a newer copy in
    /// ClientDeltaBuild0-8), so the full build must come after it. Within one priority the order is the ordinal order
    /// of the path. The same rule is in "Game folders" of docs/agent-guide.md.
    /// The other packages come last, in the ordinal order of the path, which is not the order of the game: Resource.cfg
    /// gives them priorities of their own (thumbnails2.package -30, thumbnails.package -40, for example). They hold no
    /// clip, clip header or rig, so the order between them does not change a result here.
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
