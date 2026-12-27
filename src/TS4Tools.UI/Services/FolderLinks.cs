// Legacy has no counterpart for this file: s4pe walks a folder with Directory.GetDirectories and Directory.GetFiles
// (legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 652-665) and has no rule for links. The rules here serve
// each walk of the application that follows a link to a folder: the scan of the game clips (AsmGameClipScan) and the
// walk of a folder to import (FileSystemService.GetFilesRecursiveAsync). RealPlace and PathNames also serve code that
// compares two paths and walks no folder: the save rules of the state machine editor (AsmSaveRules), and its map of
// written overrides and its test for the open package (MainWindowViewModel.AsmEditor.cs).

namespace TS4Tools.UI.Services;

/// <summary>Where the last link of a chain of links leads (<see cref="FolderLinks.EndOfLink(FileSystemInfo)"/>).</summary>
internal enum LinkEnd
{
    /// <summary>The path is no link, or the system cannot tell whether it is one.</summary>
    NotALink,

    /// <summary>The link leads to a folder that exists.</summary>
    Folder,

    /// <summary>The link leads to a file that exists.</summary>
    File,

    /// <summary>
    /// The link leads to nothing: to a place that is gone, or to itself (two links that lead to each other), so the
    /// system cannot follow it to an end.
    /// </summary>
    Nowhere,

    /// <summary>
    /// The system does not say where the link leads, because a folder on the way to its target gives no access. The
    /// target can exist. A walk that must be complete must not take such a link for <see cref="Nowhere"/>.
    /// </summary>
    Unreachable,
}

/// <summary>
/// The rules for links in a walk of folders: the real place of a folder, so that a walk reads each folder one time,
/// and where a link leads. One copy of these rules serves each walk of the application. <see cref="RealPlace"/> and
/// <see cref="PathNames"/> also serve the code that compares two paths with no walk (<see cref="AsmSaveRules"/> and
/// the state machine editor of the main window), so a change of them changes those answers too.
/// </summary>
internal static class FolderLinks
{
    /// <summary>
    /// Compares the names in a path as most file systems of the system do: without letter case, except on Linux. It
    /// is a guess from the system, not a fact about one folder: macOS can have a volume that tells the case, and so can
    /// one folder of Windows. Use it for paths that a user gives, and for a walk of a folder that is known to hold no
    /// two names that differ only in letter case (the game folder, <see cref="AsmGameClipScan"/>). For the set of
    /// folders that a walk of any other folder read already, use <see cref="RealPlaces"/>.
    /// </summary>
    internal static readonly StringComparer PathNames = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// Compares the real places (<see cref="RealPlace"/>) of the folders that a walk of a folder of the user read
    /// already: ordinal, with letter case, on every system.
    /// </summary>
    /// <remarks>
    /// With <see cref="PathNames"/> such a walk leaves out a real folder with no message, on a file system that tells
    /// the case: <c>Mods/CC</c> and <c>Mods/cc</c> are two folders there, and a set that ignores case takes the second
    /// for the first. The cost of this comparer is on a file system that ignores case. A link whose target is written
    /// in another letter case than the names of the folders gives another real place for the same folder. That folder
    /// and the folders below it are then read one more time, and their files are in the result one more time, under
    /// the path of the link. The walk still ends: a real place has no link in it, so it is no deeper than the real
    /// folder, and each of its names is a name of a listing or a part of a link target. So a folder has a bounded
    /// number of spellings, and each spelling is read one time. A file in the result two times is better than a real
    /// folder that is left out.
    /// </remarks>
    internal static readonly StringComparer RealPlaces = StringComparer.Ordinal;

    /// <summary>The most links that <see cref="RealPlace"/> follows to find the real place of one path.</summary>
    internal const int MaxLinkHops = 40;

    /// <summary>
    /// Where the link <paramref name="info"/> leads, when every link on the way is followed. Give a
    /// <see cref="DirectoryInfo"/> for an entry that the system lists as a folder and a <see cref="FileInfo"/> for an
    /// entry that it lists as a file: Windows reads a link to a folder in another way than a link to a file.
    /// </summary>
    internal static LinkEnd EndOfLink(FileSystemInfo info) => EndOfLink(info, out _);

    /// <summary>
    /// <see cref="EndOfLink(FileSystemInfo)"/>, and for <see cref="LinkEnd.Unreachable"/> the error of the system in
    /// <paramref name="unreachable"/> (null for each other answer).
    /// </summary>
    internal static LinkEnd EndOfLink(FileSystemInfo info, out UnauthorizedAccessException? unreachable)
    {
        ArgumentNullException.ThrowIfNull(info);
        unreachable = null;
        try
        {
            if (info.LinkTarget is null)
                return LinkEnd.NotALink;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not known to be a link: the caller treats the path as it treats any other.
            return LinkEnd.NotALink;
        }

        // The real place of the path, found part by part as the system finds it. ResolveLinkTarget is not used: it
        // joins a target that is not a full path to the folder of the link as that folder is written, so for a link
        // below a folder that is itself reached through a link, a target with ".." gives another place than the
        // system opens, and a link that the system reads would count as a link that leads nowhere.
        string real = RealPlace(null, info.FullName);

        // The attributes of the real place say what it is, and the error of their read tells a place that is gone
        // from a place that the system does not let the application ask about. Directory.Exists and File.Exists
        // cannot do that: both give false for each of the two, and on Linux and macOS File.Exists gives true for a
        // link whose target is gone.
        try
        {
            var attributes = File.GetAttributes(real);

            // A real place holds no link, except when RealPlace stopped: the links lead to each other, and after
            // MaxLinkHops the rest of the path counts as it is written. The path then still ends in a link. The
            // question is the one that RealPlace asks (a link has a target), and not the reparse point attribute:
            // on Windows a compressed file and a file of a cloud folder have that attribute and are no links.
            if (HasLinkTarget(real)) return LinkEnd.Nowhere;
            return attributes.HasFlag(FileAttributes.Directory) ? LinkEnd.Folder : LinkEnd.File;
        }
        catch (UnauthorizedAccessException ex)
        {
            unreachable = ex;
            return LinkEnd.Unreachable;
        }
        catch (IOException)
        {
            // The place is gone (FileNotFoundException and DirectoryNotFoundException are IOException), or the system
            // cannot follow the path to an end: links in the middle of it lead to each other (too many links), or a
            // name is too long. Each one is a link that leads to no place.
            return LinkEnd.Nowhere;
        }
    }

    /// <summary>Whether <paramref name="path"/> is a link, as <see cref="RealPlace"/> asks it. False when the link cannot be read.</summary>
    private static bool HasLinkTarget(string path)
    {
        try
        {
            return new DirectoryInfo(path).LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// True for a link that leads to no folder that can be listed: to itself (two links that lead to each other), to
    /// a folder that is gone, to a file, or to a place that the system cannot ask about
    /// (<see cref="LinkEnd.Unreachable"/>). False for a folder that is not a link, and for a link to a folder that
    /// exists.
    /// </summary>
    internal static bool IsLinkToNowhere(string folder) =>
        EndOfLink(new DirectoryInfo(folder)) is LinkEnd.File or LinkEnd.Nowhere or LinkEnd.Unreachable;

    /// <summary>
    /// The real place of a path: the path that is left when each link in it is replaced by its target, part by
    /// part from the start, as the system does when it opens a path. So two ways to one folder have one real
    /// place, also when a link target passes through another link or holds <c>..</c>.
    /// </summary>
    /// <param name="realStart">A real place to start from, or null to start at the root of the path.</param>
    /// <param name="path">The rest of the path: a full path when <paramref name="realStart"/> is null.</param>
    /// <remarks>
    /// It follows at most <see cref="MaxLinkHops"/> links for one path. Past that, and for a link that cannot be
    /// read, the rest of the path counts as it is written. A walk still ends then: the system refuses a path with
    /// too many links, so such a folder is not listed.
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
}
