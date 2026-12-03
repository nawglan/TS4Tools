// No legacy equivalent: s4pe compared paths as strings (legacy_references/Sims4Tools/s4pe/MainForm.cs FileSaveAs).
// Saving "as" the open file must be detected reliably, because writing a new file over the open one either truncates
// the file being read or, on Linux/macOS, leaves the package attached to the replaced (unlinked) file.
// CanonicalPath gives one spelling per existing path. In production, scan uses one PathCanonicalizer for all its roots,
// so that roots given under two spellings are scanned once. CanonicalPath is the call for a single path (GitHub
// issue 194).

namespace TS4Tools.Package;

/// <summary>The result of comparing two paths with <see cref="FileIdentity.Compare"/>.</summary>
public enum FileMatch
{
    /// <summary>The paths name different files (or at least one of them does not exist).</summary>
    Different,

    /// <summary>The paths name the same file.</summary>
    Same,

    /// <summary>
    /// The paths differ only in letter case and a folder that would decide it could not be listed. Callers about to
    /// write should refuse rather than guess.
    /// </summary>
    Unknown,
}

/// <summary>
/// Decides whether two paths name the same file.
/// </summary>
/// <remarks>
/// <para>The class has two rules for "the same file". <see cref="Compare"/> guards a write, such as save-as. It does
/// not follow links in parent folders. It returns <see cref="FileMatch.Unknown"/> when a folder that decides the result
/// cannot be listed. <see cref="CanonicalPath"/> and <see cref="PathCanonicalizer"/> group paths, as <c>scan</c> does
/// for its roots. They follow links in parent folders. They keep a name as given when its folder cannot be
/// listed.</para>
/// <para>For a link in a parent folder the two rules give different results: <see cref="Compare"/> can return
/// <see cref="FileMatch.Different"/> for two paths that have the same canonical path.</para>
/// </remarks>
public static class FileIdentity
{
    /// <summary>
    /// Compares <paramref name="first"/> and <paramref name="second"/>.
    /// </summary>
    /// <remarks>
    /// <para>Symbolic links to files are followed. Paths that differ only in letter case (in the file name or in any
    /// folder name) name the same file when the file system folds case: both spellings exist, but the folder lists
    /// only one of them. This is decided per path component, whatever the operating system, so case-sensitive
    /// macOS/Windows folders and case-insensitive Linux mounts are both handled.</para>
    /// <para>Hard links and symbolic links in parent folders are not detected.</para>
    /// </remarks>
    public static FileMatch Compare(string first, string second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        string a = Resolve(first);
        string b = Resolve(second);
        if (string.Equals(a, b, StringComparison.Ordinal))
            return FileMatch.Same;
        if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return FileMatch.Different;

        // Only the letter case differs. On a case-sensitive file system at most one of the two may exist, or the
        // differing names are separate entries of their folder.
        if (!File.Exists(a) || !File.Exists(b))
            return FileMatch.Different;
        return CompareIgnoringCase(a, b);
    }

    /// <summary>
    /// For two existing paths equal except for letter case, decides from the folder listings whether every component
    /// that differs in case names the same entry (the file system folds case) or two separate entries.
    /// </summary>
    private static FileMatch CompareIgnoringCase(string a, string b)
    {
        while (!string.Equals(a, b, StringComparison.Ordinal))
        {
            string? parentA = Path.GetDirectoryName(a);
            string? parentB = Path.GetDirectoryName(b);
            string nameA = Path.GetFileName(a);
            string nameB = Path.GetFileName(b);

            // Roots (e.g. "C:\" vs "c:\") differing only in case are the same volume.
            if (parentA is null || parentB is null || nameA.Length == 0)
                return FileMatch.Same;

            if (!string.Equals(nameA, nameB, StringComparison.Ordinal))
            {
                bool? both = BothNamesListed(parentA, nameA, nameB);
                if (both is null)
                    return FileMatch.Unknown;
                if (both.Value)
                    return FileMatch.Different;
            }

            a = parentA;
            b = parentB;
        }
        return FileMatch.Same;
    }

    /// <summary>
    /// Whether <paramref name="folder"/> lists both spellings as separate entries; null when it cannot be listed.
    /// </summary>
    private static bool? BothNamesListed(string folder, string nameA, string nameB)
    {
        bool sawA = false, sawB = false;
        try
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(folder))
            {
                string name = Path.GetFileName(entry);
                if (string.Equals(name, nameA, StringComparison.Ordinal)) sawA = true;
                if (string.Equals(name, nameB, StringComparison.Ordinal)) sawB = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        return sawA && sawB;
    }

    /// <summary>
    /// Returns one fixed spelling of <paramref name="path"/>. The file system decides it, not the text, so two
    /// spellings of one existing file or folder give the same string (compared ordinal).
    /// </summary>
    /// <remarks>
    /// The method calls <see cref="PathCanonicalizer.Resolve"/> on a new <see cref="PathCanonicalizer"/>, which
    /// describes the rules. For a batch of paths, use one <see cref="PathCanonicalizer"/>: it lists each folder one
    /// time. The limits of <see cref="PathCanonicalizer.Resolve"/> apply.
    /// </remarks>
    /// <param name="path">The path to resolve. It may be relative, and it need not exist.</param>
    /// <returns>The absolute path in its one fixed spelling.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is not a valid path, for example an empty string or
    /// a string with a null character.</exception>
    public static string CanonicalPath(string path) => new PathCanonicalizer().Resolve(path);

    private static string Resolve(string path)
    {
        string full = Path.GetFullPath(path);
        try
        {
            var info = new FileInfo(full);
            if (info.LinkTarget != null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
                return Path.GetFullPath(target.FullName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Broken or unreadable link: compare the link path itself.
        }
        return full;
    }
}

/// <summary>
/// Gives one fixed spelling for each path of a batch. The file system decides it, not the text, so two spellings of
/// one existing file or folder give the same string (compared ordinal).
/// </summary>
/// <remarks>
/// An instance is for one batch of paths. It keeps the listing of each folder and the target of each link that it
/// reads, so it lists a folder that many paths share one time. It assumes that the file system does not change during
/// the batch. An instance is not thread-safe.
/// </remarks>
public sealed class PathCanonicalizer
{
    /// <summary>The most symbolic links that <see cref="Resolve"/> follows for one path, like ELOOP on Linux.</summary>
    private const int MaxLinks = 40;

    /// <summary>The listing of each folder (canonical text), or null when the folder cannot be listed.</summary>
    private readonly Dictionary<string, FolderListing?> _listings = new(StringComparer.Ordinal);

    /// <summary>The absolute target of each candidate path, or null when the walk does not follow it.</summary>
    private readonly Dictionary<string, string?> _links = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns one fixed spelling of <paramref name="path"/>. The file system decides it, not the text, so two
    /// spellings of one existing file or folder give the same string (compared ordinal).
    /// </summary>
    /// <remarks>
    /// <para>The method makes the path absolute and removes a separator at the end. On Windows it writes the root in
    /// upper case. It then walks the components from the root down. It follows a symbolic link or junction only when
    /// the whole chain of links ends at an existing entry. It follows one link at a time and then walks the target
    /// from its root, so it also follows links in the folders of the target. For each other component it takes the
    /// spelling that the parent folder lists, when the file system folds case. A component that does not exist and
    /// all later components stay as given.</para>
    /// <para>A broken link and a link in a loop are not followed. Such a component stays as given, and the walk goes
    /// on with the next component. When the path holds more than 40 links to follow, the method returns the absolute
    /// path as given, without a separator at the end. It never returns a path that is resolved only in part.</para>
    /// <para>The method never throws for a file-system error. When a folder cannot be listed, a name in it stays as
    /// given if the path exists. It throws <see cref="ArgumentException"/> for a path that
    /// <see cref="Path.GetFullPath(string)"/> rejects.</para>
    /// <para>Limits: A Windows 8.3 short name (<c>JOHNSM~1</c>) of an existing path gives the long name, because
    /// <see cref="Path.GetFullPath(string)"/> expands it. For a path that does not exist, Windows expands the short names in the longest part that exists, so
    /// <c>C:\Users\JOHNSM~1\missing\x</c> gives <c>C:\Users\John Smith\missing\x</c>. A short name stays as given
    /// only when no folder at or above it exists, or when the volume has no short names. A link target that holds
    /// <c>..</c> after a folder that is itself a link is resolved as text, and the operating system resolves it another
    /// way. The method computes <c>Path.GetFullPath(target, folder)</c> and follows the link only when that path
    /// exists. So it does not follow such a link when the path as text does not exist (GitHub issue 209). Hard links are not detected. Another
    /// Unicode form of a name on macOS (NFC or NFD) is not matched. <c>subst</c> drives and mount points are not
    /// resolved, so a folder where a volume is mounted keeps its own name. When a parent folder cannot be listed,
    /// another letter case of a name is not matched, so two spellings stay two paths.</para>
    /// </remarks>
    /// <param name="path">The path to resolve. It may be relative, and it need not exist.</param>
    /// <returns>The absolute path in its one fixed spelling.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is not a valid path, for example an empty string or
    /// a string with a null character.</exception>
    public string Resolve(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string full = Path.GetFullPath(path);
        var pending = new Stack<string>();
        string current = StartWalk(full, pending);
        int links = 0;
        while (pending.TryPop(out string? name))
        {
            string candidate = Path.Join(current, name);
            if (LinkTarget(current, candidate) is { } target)
            {
                // Too many links: give the path as given, never a path that is resolved only in part.
                if (links == MaxLinks)
                    return Path.TrimEndingDirectorySeparator(full);

                // Walk the target from its root, then the components after the link.
                links++;
                current = StartWalk(target, pending);
                continue;
            }

            string? listed = ListedName(current, name, candidate);
            if (listed is null)
            {
                // The component does not exist: keep it and the rest as given.
                current = candidate;
                while (pending.TryPop(out string? rest))
                    current = Path.Join(current, rest);
                break;
            }
            current = Path.Join(current, listed);
        }
        return current;
    }

    /// <summary>
    /// Pushes the components of the absolute path <paramref name="full"/> on <paramref name="pending"/>, the first
    /// component on top, and returns the root to start from.
    /// </summary>
    private static string StartWalk(string full, Stack<string> pending)
    {
        full = Path.TrimEndingDirectorySeparator(full);
        string root = Path.GetPathRoot(full) ?? string.Empty;
        string[] names = full[root.Length..].Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        for (int i = names.Length - 1; i >= 0; i--)
            pending.Push(names[i]);
        return OperatingSystem.IsWindows() ? root.ToUpperInvariant() : root;
    }

    /// <summary>The result of <see cref="FollowLink"/> for <paramref name="candidate"/>, read one time per batch.</summary>
    private string? LinkTarget(string folder, string candidate)
    {
        if (!_links.TryGetValue(candidate, out string? target))
        {
            target = FollowLink(folder, candidate);
            _links[candidate] = target;
        }
        return target;
    }

    /// <summary>
    /// The absolute direct target of <paramref name="candidate"/> when it is a link whose whole chain ends at an
    /// existing entry. Null when it is no link, or a broken, looping or unreadable one. Also null when the direct
    /// target path does not exist, as for a folder where a Windows volume is mounted. Such a link stays as given,
    /// like a broken link.
    /// </summary>
    private static string? FollowLink(string folder, string candidate)
    {
        try
        {
            // LinkTarget does not depend on the info type: a FileInfo also reads a link to a folder.
            var info = new FileInfo(candidate);
            string? target = info.LinkTarget;
            if (target is null)
                return null;

            // The whole chain must end at an existing entry that is no link. A loop throws IOException. A broken
            // chain gives an entry that does not exist.
            FileSystemInfo? final = info.ResolveLinkTarget(returnFinalTarget: true);
            if (final is null || final.LinkTarget is not null || !Path.Exists(final.FullName))
                return null;

            // Follow one step only. A relative target is relative to the folder that holds the link.
            string direct = Path.GetFullPath(target, folder);

            // On Windows a mounted volume reports a target such as Volume{GUID}\ that is no path. Do not follow it.
            return Path.Exists(direct) ? direct : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// The spelling of <paramref name="name"/> that <paramref name="folder"/> lists. It is <paramref name="name"/>
    /// when the folder lists it, when no single other spelling matches, or when the folder cannot be listed. It is
    /// null when <paramref name="candidate"/> does not exist.
    /// </summary>
    private string? ListedName(string folder, string name, string candidate)
    {
        FolderListing? listing = Listing(folder);
        if (listing is null)
            return Path.Exists(candidate) ? name : null;
        if (listing.Names.Contains(name))
            return name;
        if (!Path.Exists(candidate))
            return null;

        // The path exists under a spelling the folder does not list: the file system folds case.
        return listing.Folded.TryGetValue(name, out string? single) && single is not null ? single : name;
    }

    /// <summary>The listing of <paramref name="folder"/>, read one time per batch. Null when it cannot be listed.</summary>
    private FolderListing? Listing(string folder)
    {
        if (!_listings.TryGetValue(folder, out FolderListing? listing))
        {
            listing = FolderListing.Read(folder);
            _listings[folder] = listing;
        }
        return listing;
    }

    /// <summary>The names that one folder lists.</summary>
    private sealed class FolderListing
    {
        /// <summary>The listed names, compared ordinal.</summary>
        public HashSet<string> Names { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// For each name without letter case, the single listed spelling. Null when more than one listed name is
        /// equal to it without letter case.
        /// </summary>
        public Dictionary<string, string?> Folded { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Lists <paramref name="folder"/>. Returns null when the folder cannot be listed.</summary>
        public static FolderListing? Read(string folder)
        {
            var listing = new FolderListing();
            try
            {
                // Compare listed names: a Unix name can hold '*' and '?', so a name is never a search pattern.
                foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
                {
                    string name = Path.GetFileName(entry);
                    if (!listing.Names.Add(name))
                        continue;
                    // A second spelling that differs only in letter case makes the name ambiguous.
                    listing.Folded[name] = listing.Folded.ContainsKey(name) ? null : name;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
                or NotSupportedException)
            {
                return null;
            }
            return listing;
        }
    }
}
