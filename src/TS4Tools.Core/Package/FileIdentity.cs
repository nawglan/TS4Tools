// No legacy equivalent: s4pe compared paths as strings (legacy_references/Sims4Tools/s4pe/MainForm.cs FileSaveAs).
// Saving "as" the open file must be detected reliably, because writing a new file over the open one either truncates
// the file being read or, on Linux/macOS, leaves the package attached to the replaced (unlinked) file.
// CanonicalPath gives one spelling per existing folder, so that scan roots given under two spellings are scanned once
// (GitHub issue 194).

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

    /// <summary>The most symbolic links that <see cref="CanonicalPath"/> follows, like ELOOP on Linux.</summary>
    private const int MaxLinks = 40;

    /// <summary>
    /// Returns one fixed spelling of <paramref name="path"/>. The file system decides it, not the text, so two
    /// spellings of one existing file or folder give the same string (compared ordinal).
    /// </summary>
    /// <remarks>
    /// <para>The method makes the path absolute and removes a separator at the end. On Windows it writes the root in
    /// upper case. It then walks the components from the root down. It follows symbolic links and junctions (at most
    /// 40). For each other component it takes the spelling that the parent folder lists, when the file system folds
    /// case. A component that does not exist and all later components stay as given.</para>
    /// <para>The method never throws for a file-system error. A component that it cannot read, a broken link and a
    /// link loop stay as given.</para>
    /// <para>Limits: Windows 8.3 short names (<c>JOHNSM~1</c>) are not expanded. Hard links are not detected.
    /// Another Unicode form of a name on macOS (NFC or NFD) is not matched. <c>subst</c> drives and mount points are
    /// not resolved.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    internal static string CanonicalPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        var pending = new Stack<string>();
        string current = StartWalk(Path.GetFullPath(path), pending);
        int links = 0;
        while (pending.TryPop(out string? name))
        {
            string candidate = Path.Combine(current, name);
            if (links < MaxLinks && FollowLink(current, candidate) is { } target)
            {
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
                    current = Path.Combine(current, rest);
                break;
            }
            current = Path.Combine(current, listed);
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

    /// <summary>
    /// The absolute target of <paramref name="candidate"/> when it is a link to an existing entry; null when it is no
    /// link, or a broken, looping or unreadable one.
    /// </summary>
    private static string? FollowLink(string folder, string candidate)
    {
        try
        {
            string? target = new DirectoryInfo(candidate).LinkTarget ?? new FileInfo(candidate).LinkTarget;
            if (target is null)
                return null;
            // A relative target is relative to the folder that holds the link.
            string full = Path.GetFullPath(target, folder);
            return Path.Exists(full) ? full : null;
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
    private static string? ListedName(string folder, string name, string candidate)
    {
        string? folded = null;
        int foldedCount = 0;
        try
        {
            // Compare listed names: a Unix name can hold '*' and '?', so the name is never a search pattern.
            foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
            {
                string listed = Path.GetFileName(entry);
                if (string.Equals(listed, name, StringComparison.Ordinal))
                    return name;
                if (string.Equals(listed, name, StringComparison.OrdinalIgnoreCase))
                {
                    folded = listed;
                    foldedCount++;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Path.Exists(candidate) ? name : null;
        }

        if (!Path.Exists(candidate))
            return null;
        // The path exists under a spelling the folder does not list: the file system folds case.
        return foldedCount == 1 ? folded : name;
    }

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
