// No legacy equivalent: s4pe compared paths as strings (legacy_references/Sims4Tools/s4pe/MainForm.cs FileSaveAs).
// Saving "as" the open file must be detected reliably, because writing a new file over the open one either truncates
// the file being read or, on Linux/macOS, leaves the package attached to the replaced (unlinked) file.
// CanonicalPath gives one spelling per existing path, and Compare is built on it, so the write guards and scan use one
// rule for "the same file" (GitHub issue 208). In production, scan uses one PathCanonicalizer for all its roots, so
// that roots given under two spellings are scanned once. CanonicalPath is the call for a single path (GitHub
// issue 194).

namespace TS4Tools.Package;

/// <summary>The result of comparing two paths with <see cref="FileIdentity.Compare"/>.</summary>
public enum FileMatch
{
    /// <summary>
    /// The paths are not shown to name one file or one place. Most often they name different files. Two missing names
    /// that differ only in letter case also give this result, even on a file system that folds case, where a write to
    /// one path reaches the other.
    /// </summary>
    Different,

    /// <summary>
    /// The paths name the same file, or the same place for a file that does not exist yet. A write to one path
    /// reaches the other.
    /// </summary>
    Same,

    /// <summary>
    /// The method cannot decide. There are three causes. The paths differ only in letter case, and a folder that holds
    /// a name that differs could not be listed. Or the paths differ only in letter case, and the listing of that
    /// folder does not prove the spelling of the name: two listed names fold to it, or none does by the .NET rule. Or
    /// the links that the walk follows on one path add up to more than the limit of
    /// <see cref="PathCanonicalizer.Resolve"/> (40 links, 32 on macOS). On Linux and macOS that needs links in several
    /// names of the path, because a single link whose own chain is longer than the limit is a broken link. On Windows
    /// the walk counts each link of a chain, so one chain of more than 40 links that Windows opens is enough. Callers
    /// about to write should refuse rather than guess.
    /// </summary>
    Unknown,
}

/// <summary>
/// Decides whether two paths name the same file.
/// </summary>
/// <remarks>
/// <see cref="Compare"/> guards a write, such as save-as. It returns <see cref="FileMatch.Same"/> at least when the
/// two paths have the same canonical path (<see cref="CanonicalPath"/>). It returns <see cref="FileMatch.Unknown"/>
/// when it cannot decide.
/// <see cref="CanonicalPath"/> and <see cref="PathCanonicalizer"/> group paths, as <c>scan</c> does for its roots.
/// </remarks>
public static class FileIdentity
{
    /// <summary>
    /// Compares <paramref name="first"/> and <paramref name="second"/>.
    /// </summary>
    /// <remarks>
    /// <para>The method returns <see cref="FileMatch.Same"/> at least when the two paths have the same canonical path
    /// (<see cref="CanonicalPath"/>). So it follows symbolic links and junctions, also in parent folders, and it
    /// matches another letter case of a name when the file system folds case. This is decided per path component,
    /// whatever the operating system, so case-sensitive macOS/Windows folders and case-insensitive Linux mounts are
    /// both handled. Folders compare the same way as files.</para>
    /// <para>When the two full paths are the same text, the method returns <see cref="FileMatch.Same"/> and does not
    /// read the file system. Otherwise it first follows the links of both paths and keeps the names as given. It
    /// lists folders only when the two results then differ only in letter case.</para>
    /// <para>Two spellings of a file that does not exist are the same when their folders are the same and the missing
    /// names are equal. A missing name that differs only in letter case gives <see cref="FileMatch.Different"/>.</para>
    /// <para>When the canonical paths differ only in letter case, the method returns <see cref="FileMatch.Unknown"/>
    /// if a name that differs stayed as given without proof: its folder could not be listed, or the listing showed two
    /// names that fold to it, or none by the .NET rule. A folder that cannot be listed elsewhere in the paths does not
    /// change the result.</para>
    /// <para>When the links that the method follows on one path add up to more than the limit of
    /// <see cref="PathCanonicalizer.Resolve"/> (40 links, 32 on macOS), and the two paths do not resolve to the same
    /// text, the method returns <see cref="FileMatch.Unknown"/>. On Linux and macOS this needs links in several names
    /// of the path, each of which opens on its own. On Windows the method counts each link of a chain, so one chain of
    /// more than 40 links that Windows opens also gives <see cref="FileMatch.Unknown"/>. Microsoft documents a limit
    /// of 63 reparse points on a path, or 31 when the targets are fully qualified paths.</para>
    /// <para>A broken link stays as given, so it gives <see cref="FileMatch.Different"/> against its target. On Linux
    /// and macOS a link whose own chain is longer than the limit is a broken link, and the system cannot open it
    /// either. On Windows a link is broken when <see cref="FileSystemInfo.ResolveLinkTarget(bool)"/> fails for its
    /// chain or gives a final target that does not exist.</para>
    /// <para>Hard links are not detected. The limits of <see cref="PathCanonicalizer.Resolve"/> apply.</para>
    /// </remarks>
    /// <param name="first">The first path. It may be relative, and it need not exist.</param>
    /// <param name="second">The second path. It may be relative, and it need not exist.</param>
    /// <returns>Whether the two paths name the same file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="first"/> or <paramref name="second"/> is
    /// null.</exception>
    /// <exception cref="ArgumentException">A path is not a valid path, for example an empty string or a string with a
    /// null character.</exception>
    public static FileMatch Compare(string first, string second) => CompareCounting(first, second, out _);

    /// <summary>
    /// <see cref="Compare(string, string)"/>, and the number of folders that it tried to list, for tests.
    /// </summary>
    internal static FileMatch CompareCounting(string first, string second, out int listings)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        listings = 0;

        // The same text names the same place.
        if (string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.Ordinal))
            return FileMatch.Same;

        // The first pass follows links but keeps each name as given, so it lists no folder. The second pass runs only
        // for a case-only difference.
        var linksOnly = new PathCanonicalizer(decideCase: false);
        var full = new PathCanonicalizer();
        try
        {
            return CompareInPasses(first, second, linksOnly, full);
        }
        finally
        {
            listings = linksOnly.ListingCount + full.ListingCount;
        }
    }

    /// <summary>The passes of <see cref="Compare"/>.</summary>
    private static FileMatch CompareInPasses(
        string first, string second, PathCanonicalizer linksOnly, PathCanonicalizer full)
    {
        // The walk checks for a link with the name as given, before it decides the spelling, and both spellings of an
        // existing name open the same entry. So both passes follow the same links (also a relative target, which
        // starts in a folder whose text differs only in letter case), and they stop at the same missing name and at
        // the same link limit. The full pass only puts another letter case of the same name in place of a name. So
        // when the results of this pass differ in more than letter case, the results of the full pass differ too.
        FileMatch? match = MatchByText(linksOnly.ResolveNames(first), linksOnly.ResolveNames(second));

        // Only the letter case differs: decide it with the full pass.
        return match ?? CompareCaseOnly(first, second, full);
    }

    /// <summary>
    /// The tests that both passes of <see cref="Compare"/> make first, on the text of the two results. Null when the
    /// texts differ only in letter case.
    /// </summary>
    private static FileMatch? MatchByText(PathCanonicalizer.Resolution first, PathCanonicalizer.Resolution second)
    {
        string a = first.Path.Text;
        string b = second.Path.Text;
        if (string.Equals(a, b, StringComparison.Ordinal))
            return FileMatch.Same;

        // A path with more links than the limit stays as given, so its text tells nothing. Windows opens more links
        // than the limit of the walk. A write guard must not guess. This test comes before the test of letter case:
        // two results that gave up have no names, so the full pass cannot pair their names.
        if (first.GaveUp || second.GaveUp)
            return FileMatch.Unknown;

        if (a.Length != b.Length || !string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            return FileMatch.Different;
        return null;
    }

    /// <summary>
    /// The full pass of <see cref="Compare"/>, for two paths whose links-only results differ only in case. Internal so
    /// that a test can pass a canonicalizer with a given listing.
    /// </summary>
    internal static FileMatch CompareCaseOnly(string first, string second, PathCanonicalizer canonicalizer)
    {
        PathCanonicalizer.Resolution firstResult = canonicalizer.ResolveNames(first);
        PathCanonicalizer.Resolution secondResult = canonicalizer.ResolveNames(second);

        // The first pass returns before this pass when a path has more links than the limit. A caller that calls
        // this pass on its own gets the same answer as from Compare.
        if (MatchByText(firstResult, secondResult) is { } match)
            return match;

        // Only the letter case differs. Each name that differs is either a separate entry of its folder or missing,
        // unless the walk kept it as given without proof. The walk marks such a name in the result itself, so this
        // loop does not depend on the text of the result.
        PathCanonicalizer.ResolvedPath x = firstResult.Path;
        PathCanonicalizer.ResolvedPath y = secondResult.Path;
        while (x.Parent is { } xParent && y.Parent is { } yParent)
        {
            if ((x.Undecided || y.Undecided) && !string.Equals(x.Name, y.Name, StringComparison.Ordinal))
                return FileMatch.Unknown;
            x = xParent;
            y = yParent;
        }

        // Two texts that are equal without letter case hold the same number of names. If they do not, the names
        // cannot be paired, and a write guard must not guess.
        return x.Parent is null && y.Parent is null ? FileMatch.Different : FileMatch.Unknown;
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

    /// <summary>
    /// True when <paramref name="path"/> starts with two separators, or with a separator and <c>?</c>: a network path
    /// (<c>\\server\share</c>, <c>//server/share</c>), a device path (<c>\\.\</c>, <c>\\?\</c>) or an NT object path
    /// (<c>\??\UNC\server\share</c>, which Windows also reads as fully qualified). The test is on the text only, the
    /// same on every system, so a caller can make it before any file system call. A tool must not open such a path
    /// that it did not get from the user: a network path makes it contact a server, which on Windows can send the
    /// credentials of the user and can wait for a share that is offline, and a device path opens a device.
    /// </summary>
    /// <param name="path">The path text.</param>
    internal static bool IsNetworkOrDevicePath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Length >= 2 && path[0] is '\\' or '/' && path[1] is '\\' or '/' or '?';
    }
}

/// <summary>
/// Gives one fixed spelling for each path of a batch. The file system decides it, not the text, so two spellings of
/// one existing file or folder give the same string (compared ordinal).
/// </summary>
/// <remarks>
/// An instance is for one batch of paths. It keeps the listing of each folder, the target of each link and the
/// spelling of each name that it reads. So it lists a folder that many paths share one time, and it asks the file
/// system about a shared name one time. It lists a folder only when the listing can change the
/// spelling of a name (see <see cref="Resolve"/>). It assumes that the file system does not change during the batch.
/// An instance is not thread-safe. Release it when the batch is done, because it keeps the listings in memory.
/// </remarks>
public sealed class PathCanonicalizer
{
    /// <summary>
    /// The most symbolic links that <see cref="Resolve"/> follows for one path: 32 on macOS (MAXSYMLINKS) and 40
    /// elsewhere, as on Linux (ELOOP). Windows has its own limit, see <see cref="Resolve"/>.
    /// </summary>
    private static readonly int MaxLinks = OperatingSystem.IsMacOS() ? 32 : 40;

    /// <summary>
    /// False when the walk follows links but keeps each name as given (see the internal constructor).
    /// </summary>
    private readonly bool _decideCase;

    /// <summary>Creates a canonicalizer for one batch of paths.</summary>
    public PathCanonicalizer()
        : this(decideCase: true)
    {
    }

    /// <summary>
    /// Creates a canonicalizer. When <paramref name="decideCase"/> is false, the walk follows links but keeps each
    /// existing name as given. It then lists no folder and never asks for another letter case of a name.
    /// <see cref="FileIdentity.Compare"/> uses that mode first.
    /// </summary>
    internal PathCanonicalizer(bool decideCase) => _decideCase = decideCase;

    /// <summary>The listing of each folder (canonical text), or null when the folder cannot be listed.</summary>
    private readonly Dictionary<string, FolderListing?> _listings = new(StringComparer.Ordinal);

    /// <summary>The folders that the batch tried to list, for tests.</summary>
    internal int ListingCount { get; private set; }

    /// <summary>
    /// The calls to the file system that the batch made, for tests: each read of a link, each test if a path or a
    /// folder exists, and each listing of a folder. A listing given with <see cref="UseListing"/> is no call.
    /// </summary>
    internal int FileSystemCalls { get; private set; }

    /// <summary>The result of <see cref="ListedName"/> for each candidate path that the walk asked for.</summary>
    private readonly Dictionary<string, Name> _names = new(StringComparer.Ordinal);

    /// <summary>
    /// Gives the batch the listing of <paramref name="folder"/> (canonical text), for tests. A test can then build a
    /// listing that no file system here gives.
    /// </summary>
    internal void UseListing(string folder, FolderListing listing) => _listings[folder] = listing;

    /// <summary>What the walk knows about each candidate path that it checked for a link.</summary>
    private readonly Dictionary<string, Link> _links = new(StringComparer.Ordinal);

    /// <summary>The links whose target the walk resolves now. A link that is in this set again is in a loop.</summary>
    private readonly HashSet<string> _resolving = new(StringComparer.Ordinal);

    /// <summary>
    /// Returns one fixed spelling of <paramref name="path"/>. The file system decides it, not the text, so two
    /// spellings of one existing file or folder give the same string (compared ordinal).
    /// </summary>
    /// <remarks>
    /// <para>The method makes the path absolute and removes a separator at the end. On Windows it writes the root in
    /// upper case. It then walks the components from the root down. It follows a symbolic link or junction only when
    /// the system can open its target. It also follows links in the folders of the target. For each other component
    /// it takes the spelling that the parent folder lists, when the file system folds case. A component that does not
    /// exist and all later components stay as given.</para>
    /// <para>The method lists a parent folder only when the listing can change the spelling. It does not list for a
    /// component that does not exist, or for a name without a cased letter. For a name with an ASCII letter, it first
    /// asks if the name with the case of one ASCII letter changed exists. It lists the folder only when it does, so on
    /// a file system that keeps case apart it lists nothing in most paths. It always lists for a name whose cased
    /// letters are all outside ASCII.</para>
    /// <para>A <c>..</c> in a link target is resolved the way the system resolves it. On Linux and macOS the method
    /// follows a link in the target before it applies a later <c>..</c>, so <c>x/..</c> is the parent of the folder
    /// that <c>x</c> names. A target that names a missing entry before <c>..</c>, or that uses <c>..</c> after a file,
    /// is a broken link. A <c>..</c> at the root stays at the root. On Windows the method removes <c>x\..</c> from the
    /// target as text, as Windows does. A <c>..</c> in <paramref name="path"/> itself is removed as text,
    /// because .NET does the same before it opens a path. A Windows <c>\\?\</c> path is the exception: .NET and
    /// Windows keep its <c>..</c>, so the method keeps it as a plain name.</para>
    /// <para>A broken link and a link in a loop are not followed. Such a component stays as given, and the walk goes
    /// on with the next component. The method follows at most 40 links on one path on Linux and Windows and 32 on
    /// macOS. These are the limits of Linux and macOS. On Linux and macOS a link whose own chain needs more links than
    /// the limit is a broken link and is not followed. On Windows the method does not follow a link when
    /// <see cref="FileSystemInfo.ResolveLinkTarget(bool)"/> fails for its chain or gives a final target that does not
    /// exist, and it counts each link of a chain as one link to follow. When the path holds more links to follow than
    /// the limit, the method returns the absolute path as given, without a separator at the end. It never returns a
    /// path that is resolved only in part.</para>
    /// <para>The method never throws for a file-system error. When a folder cannot be listed, a name in it stays as
    /// given if the path exists. It throws <see cref="ArgumentException"/> for a path that
    /// <see cref="Path.GetFullPath(string)"/> rejects.</para>
    /// <para>Limits: A Windows 8.3 short name (<c>JOHNSM~1</c>) of an existing path gives the long name, because
    /// <see cref="Path.GetFullPath(string)"/> expands it. For a path that does not exist, Windows expands the short
    /// names in the longest part that exists, so <c>C:\Users\JOHNSM~1\missing\x</c> gives
    /// <c>C:\Users\John Smith\missing\x</c>. A short name stays as given only when no folder at or above it exists, or
    /// when the volume has no short names. On Windows a <c>..</c> in a
    /// link target stops at the root of the path text, but Windows fails to open a target that climbs above the root.
    /// So the method can follow a link that Windows cannot open. Windows has its own link limit: Microsoft documents 63
    /// reparse points on one path, or 31 when the targets are fully qualified paths. So on Windows the method can give
    /// up on a path that Windows opens, or follow a path that Windows does not open. Hard links are not detected.
    /// Another Unicode form of a name on macOS (NFC or NFD) is not matched. <c>subst</c> drives and mount points are
    /// not resolved, so a folder where a volume is mounted keeps its own name. When a parent folder cannot be listed,
    /// another letter case of a name is not matched, so two spellings stay two paths. A name that the folder lists
    /// exactly counts as proof of its spelling. A mount that ignores case over a share that keeps case apart can still
    /// map two listed spellings to one entry, and the method does not detect that.</para>
    /// </remarks>
    /// <param name="path">The path to resolve. It may be relative, and it need not exist.</param>
    /// <returns>The absolute path in its one fixed spelling.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is not a valid path, for example an empty string or
    /// a string with a null character.</exception>
    public string Resolve(string path) => ResolveNames(path).Path.Text;

    /// <summary>
    /// <see cref="Resolve"/>, with the names of the result and the mark of each name that stayed as given without
    /// proof. <see cref="FileIdentity.Compare"/> reads the marks from the result, not from the text.
    /// </summary>
    internal Resolution ResolveNames(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string full = Path.GetFullPath(path);
        var pending = new Stack<string>();
        Walk walk = WalkNames(StartWalk(full, pending), pending, depth: 0, count: 0);

        switch (walk.End)
        {
            case WalkEnd.Done:
            case WalkEnd.Missing:
                break;
            case WalkEnd.TooManyLinks:
                // Too many links: give the path as given, never a path that is resolved only in part.
                return new Resolution(ResolvedPath.AsGiven(Path.TrimEndingDirectorySeparator(full)), GaveUp: true);
            default:
                // BrokenLink ends only the walk of a link target (depth more than 0).
                throw new UnreachableException($"Unexpected end of the walk of a path: {walk.End}.");
        }

        // A name does not exist: keep it and the rest as given. Such a name is not undecided.
        ResolvedPath current = walk.Current;
        while (pending.TryPop(out string? rest))
            current = current.Child(rest, undecided: false);
        return new Resolution(current, GaveUp: false);
    }

    /// <summary>The result of <see cref="ResolveNames"/>.</summary>
    /// <param name="Path">The result. Its text is the result of <see cref="Resolve"/>.</param>
    /// <param name="GaveUp">True when the path holds more links to follow than the limit. <paramref name="Path"/> is
    /// then the absolute path as given, without a separator at the end, as one part without names and without
    /// marks.</param>
    internal readonly record struct Resolution(ResolvedPath Path, bool GaveUp);

    /// <summary>
    /// A path that the walk resolved: a root, or a name in a resolved folder (<see cref="Parent"/>). The walk keeps the
    /// mark of each name in the path, so the mark goes with the path also when a link target replaces the folder of
    /// the walk.
    /// </summary>
    internal sealed class ResolvedPath
    {
        private ResolvedPath(string text, string name, ResolvedPath? parent, bool undecided)
        {
            Text = text;
            Name = name;
            Parent = parent;
            Undecided = undecided;
        }

        /// <summary>The whole path.</summary>
        public string Text { get; }

        /// <summary>The last name. Empty for a root.</summary>
        public string Name { get; }

        /// <summary>The folder that holds <see cref="Name"/>. Null for a root.</summary>
        public ResolvedPath? Parent { get; }

        /// <summary>
        /// True when <see cref="Name"/> exists and stayed as given without proof: only a listing could decide its
        /// spelling, and the folder could not be listed or its listing did not prove the spelling.
        /// </summary>
        public bool Undecided { get; }

        /// <summary>The root <paramref name="root"/> of a path.</summary>
        public static ResolvedPath Root(string root) => new(root, string.Empty, null, undecided: false);

        /// <summary>The path <paramref name="text"/>, not resolved. It has no names and no marks.</summary>
        public static ResolvedPath AsGiven(string text) => Root(text);

        /// <summary>The name <paramref name="name"/> in this folder.</summary>
        public ResolvedPath Child(string name, bool undecided) => new(Path.Join(Text, name), name, this, undecided);
    }

    /// <summary>
    /// Pushes the components of the absolute path <paramref name="full"/> on <paramref name="pending"/>, the first
    /// component on top, and returns the root to start from.
    /// </summary>
    private static ResolvedPath StartWalk(string full, Stack<string> pending)
    {
        full = Path.TrimEndingDirectorySeparator(full);
        string root = Path.GetPathRoot(full) ?? string.Empty;
        PushNames(full[root.Length..], pending);
        return ResolvedPath.Root(OperatingSystem.IsWindows() ? root.ToUpperInvariant() : root);
    }

    /// <summary>
    /// Pushes the names of the path text <paramref name="names"/> on <paramref name="pending"/>, the first name on
    /// top. The names stay as written, so <c>.</c> and <c>..</c> stay too.
    /// </summary>
    private static void PushNames(string names, Stack<string> pending)
    {
        string[] parts = names.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        for (int i = parts.Length - 1; i >= 0; i--)
            pending.Push(parts[i]);
    }

    /// <summary>How <see cref="WalkNames"/> stopped.</summary>
    private enum WalkEnd
    {
        /// <summary>The walk resolved all names.</summary>
        Done,

        /// <summary>
        /// A name does not exist, or a <c>.</c> or <c>..</c> follows a file. The name is on top of the stack again.
        /// </summary>
        Missing,

        /// <summary>The links that the walk followed add up to more than the limit.</summary>
        TooManyLinks,

        /// <summary>In a link target only: a link in the target is not followed (<see cref="Walk.Link"/>).</summary>
        BrokenLink,
    }

    /// <summary>Where <see cref="WalkNames"/> stopped.</summary>
    /// <param name="End">Why the walk stopped.</param>
    /// <param name="Current">The resolved part of the path.</param>
    /// <param name="Count">The links that the walk followed, the start count included.</param>
    /// <param name="Link">For <see cref="WalkEnd.BrokenLink"/> only: the kind of the link that the walk did not
    /// follow.</param>
    private readonly record struct Walk(WalkEnd End, ResolvedPath Current, int Count, LinkKind Link = default);

    /// <summary>
    /// The one walk of <see cref="Resolve"/> and of a link target (<see cref="WalkUnixTarget"/>). It resolves the names
    /// on <paramref name="pending"/> from <paramref name="current"/>, follows links, counts them from
    /// <paramref name="count"/> against the limit, and takes the listed spelling of each other name.
    /// </summary>
    /// <remarks>
    /// <para><paramref name="depth"/> is the depth of the links that the walk tests: 0 for the names of the path
    /// itself, more than 0 in a link target. A link that the walk does not follow stays as a plain name of the path at
    /// depth 0, and it ends the walk of a link target (<see cref="WalkEnd.BrokenLink"/>), because then the system
    /// cannot open that target. The callers decide what a missing name and the link limit mean.</para>
    /// <para>In a link target on Linux and macOS (depth more than 0), the walk resolves <c>.</c> and <c>..</c>. A link
    /// in the target is followed before a later <c>..</c>, so <c>..</c> goes to the parent of a resolved folder. At the
    /// root it stays at the root. At depth 0 a <c>.</c> or <c>..</c> can come only from a Windows <c>\\?\</c> path,
    /// because <see cref="Path.GetFullPath(string)"/> removes them from other paths and does not normalize such a
    /// path. Windows does not resolve <c>.</c> or <c>..</c> in such a path, so the walk keeps the name there as a plain
    /// name.</para>
    /// </remarks>
    private Walk WalkNames(ResolvedPath current, Stack<string> pending, int depth, int count)
    {
        while (pending.TryPop(out string? name))
        {
            if (depth > 0 && name is ("." or ".."))
            {
                // Only a folder has the entries "." and "..".
                FileSystemCalls++;
                if (!Directory.Exists(current.Text))
                {
                    pending.Push(name);
                    return new Walk(WalkEnd.Missing, current, count);
                }
                if (name == "..")
                    current = current.Parent ?? current;
                continue;
            }

            string candidate = Path.Join(current.Text, name);
            Link link = LinkTarget(current, candidate, depth);
            if (link.Kind == LinkKind.Followed)
            {
                count += link.Count;
                if (count > MaxLinks)
                    return new Walk(WalkEnd.TooManyLinks, current, count);

                // Windows: walk the target text from its root, then the components after the link. Linux and macOS:
                // the target is resolved already, with its marks, so go on with the components after the link.
                current = link switch
                {
                    { Target: { } target } => StartWalk(target, pending),
                    { Resolved: { } resolved } => resolved,
                    _ => throw new UnreachableException("A followed link carries a target or a resolved path."),
                };
                continue;
            }
            if (link.Kind != LinkKind.NotALink && depth > 0)
                return new Walk(WalkEnd.BrokenLink, current, count, link.Kind);

            Name listed = ListedName(current.Text, name, candidate);
            if (listed.Spelling is null)
            {
                pending.Push(name);
                return new Walk(WalkEnd.Missing, current, count);
            }
            current = current.Child(listed.Spelling, listed.Undecided);
        }
        return new Walk(WalkEnd.Done, current, count);
    }

    /// <summary>What the walk knows about one candidate path.</summary>
    private enum LinkKind
    {
        /// <summary>The candidate is no symbolic link or junction, or it does not exist.</summary>
        NotALink,

        /// <summary>
        /// The candidate is a link, and the walk follows it to <see cref="Link.Target"/> (Windows) or
        /// <see cref="Link.Resolved"/> (Linux and macOS).
        /// </summary>
        Followed,

        /// <summary>
        /// The candidate is a link that the walk does not follow: it is broken, in a loop, unreadable, over the link
        /// limit, or (on Windows) a folder where a volume is mounted.
        /// </summary>
        Broken,

        /// <summary>
        /// Linux and macOS: the candidate is a link at a depth past the link limit, or a link whose target walk met
        /// such a link. The answer depends on the depth of the candidate, so the batch does not keep it. For a name of
        /// the path itself (depth 0) the chain is longer than the limit at every depth, so
        /// <see cref="LinkTarget"/> keeps that link as <see cref="Broken"/>.
        /// </summary>
        TooDeep,
    }

    /// <summary>
    /// What the walk knows about one candidate path.
    /// </summary>
    /// <param name="Kind">The kind of the candidate.</param>
    /// <param name="Target">Windows, <see cref="LinkKind.Followed"/> only: the absolute direct target, where the walk
    /// goes on.</param>
    /// <param name="Resolved">Linux and macOS, <see cref="LinkKind.Followed"/> only: the resolved path of the whole
    /// chain, with the marks of its names, where the walk goes on.</param>
    /// <param name="Count">For <see cref="LinkKind.Followed"/> only: the links that the system follows to reach the
    /// target, this one included.</param>
    private readonly record struct Link(
        LinkKind Kind, string? Target = null, ResolvedPath? Resolved = null, int Count = 0)
    {
        public static Link NotALink => new(LinkKind.NotALink);

        public static Link Broken => new(LinkKind.Broken);

        public static Link TooDeep => new(LinkKind.TooDeep);

        public static Link FollowedTo(string target, int count) => new(LinkKind.Followed, Target: target, Count: count);

        public static Link FollowedTo(ResolvedPath resolved, int count) =>
            new(LinkKind.Followed, Resolved: resolved, Count: count);
    }

    /// <summary>
    /// The <see cref="Link"/> of <paramref name="candidate"/> in <paramref name="folder"/>, read one time per batch.
    /// </summary>
    private Link LinkTarget(ResolvedPath folder, string candidate, int depth)
    {
        if (_links.TryGetValue(candidate, out Link link))
            return link;
        link = OperatingSystem.IsWindows()
            ? FollowWindowsLink(folder.Text, candidate)
            : FollowUnixLink(folder, candidate, depth);
        if (link.Kind == LinkKind.TooDeep)
        {
            // Deep in a chain, the rest of the chain can be short enough from another link. A name of the path itself
            // has the whole chain behind it, so the system cannot open it (ELOOP), whatever the batch did before.
            if (depth > 0)
                return link;
            link = Link.Broken;
        }
        _links[candidate] = link;
        return link;
    }

    /// <summary>
    /// Resolves the link <paramref name="candidate"/> in <paramref name="folder"/> the way Linux and macOS do. The
    /// result is not followed when the system cannot open the target: the link is broken or in a loop, or the
    /// chain holds more links than the limit.
    /// </summary>
    /// <remarks>
    /// <para>The method walks the target text name by name and does not normalize it. Linux and macOS follow a link in
    /// the target before they apply a later <c>..</c>, so <c>x/..</c> is the parent of the folder that <c>x</c> names
    /// (path_resolution(7) on Linux). A relative target starts in <paramref name="folder"/>, an absolute target at the
    /// root. <c>..</c> moves to the <see cref="ResolvedPath.Parent"/> of the resolved chain. That is the real parent,
    /// because each name of the chain is a resolved name that is no link, and the chain keeps the marks. <c>..</c> at
    /// the root stays at the root, as on Linux and macOS.</para>
    /// <para>A name that does not exist, or <c>.</c> or <c>..</c> after a file, makes the link broken, because the
    /// system looks up every name of the target.</para>
    /// <para>.NET does not help here: <see cref="FileSystemInfo.ResolveLinkTarget"/> removes <c>x/..</c> as text,
    /// and <see cref="Path.Exists"/> is true for a broken link or a loop.</para>
    /// </remarks>
    private Link FollowUnixLink(ResolvedPath folder, string candidate, int depth)
    {
        string? text;
        try
        {
            FileSystemCalls++;
            text = new FileInfo(candidate).LinkTarget;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException)
        {
            return Link.Broken;
        }
        if (text is null)
            return Link.NotALink;
        if (text.Length == 0)
            return Link.Broken;

        // A chain this deep holds more links than the limit. The batch does not keep the result: from a link deeper
        // in the chain, the rest of the chain can be short enough.
        if (depth >= MaxLinks)
            return Link.TooDeep;

        // The target needs this link again: a loop, as ELOOP.
        if (!_resolving.Add(candidate))
            return Link.Broken;
        try
        {
            return WalkUnixTarget(folder, text, depth);
        }
        finally
        {
            _resolving.Remove(candidate);
        }
    }

    /// <summary>
    /// Walks the raw link target <paramref name="text"/> with <see cref="WalkNames"/>. See
    /// <see cref="FollowUnixLink"/>. Each way in which the walk stops early makes the link broken.
    /// </summary>
    private Link WalkUnixTarget(ResolvedPath folder, string text, int depth)
    {
        var pending = new Stack<string>();
        string root = Path.GetPathRoot(text) ?? string.Empty;
        PushNames(text[root.Length..], pending);
        Walk walk = WalkNames(root.Length > 0 ? ResolvedPath.Root(root) : folder, pending, depth + 1, count: 1);
        switch (walk.End)
        {
            case WalkEnd.Done:
                break;
            case WalkEnd.BrokenLink:
                return walk.Link == LinkKind.TooDeep ? Link.TooDeep : Link.Broken;
            case WalkEnd.Missing:
            case WalkEnd.TooManyLinks:
                return Link.Broken;
            default:
                throw new UnreachableException($"Unknown end of a walk: {walk.End}.");
        }

        // "dir/" names a folder only.
        if (Path.EndsInDirectorySeparator(text))
        {
            FileSystemCalls++;
            if (!Directory.Exists(walk.Current.Text))
                return Link.Broken;
        }
        return Link.FollowedTo(walk.Current, walk.Count);
    }

    /// <summary>
    /// For Windows: <see cref="LinkKind.Followed"/> with the absolute direct target of <paramref name="candidate"/>
    /// when it is a link whose whole chain ends at an existing entry. <see cref="LinkKind.Broken"/> for a broken,
    /// looping or unreadable link, and for a link whose direct target path does not exist, as for a folder where a
    /// volume is mounted. Such a link stays as given. <see cref="LinkKind.NotALink"/> for an entry that is no link.
    /// </summary>
    /// <remarks>
    /// Windows removes <c>x\..</c> from a relative target as text, before it follows a link in it. Microsoft Learn,
    /// "Creating Symbolic Links" (https://learn.microsoft.com/windows/win32/fileio/creating-symbolic-links): the
    /// target replaces the link in the path, and "any dots (..) in this new path replace components that appear
    /// before the dots". So this method keeps the text rule of <see cref="Path.GetFullPath(string, string)"/>.
    /// </remarks>
    private Link FollowWindowsLink(string folder, string candidate)
    {
        try
        {
            // LinkTarget does not depend on the info type: a FileInfo also reads a link to a folder.
            var info = new FileInfo(candidate);
            FileSystemCalls++;
            string? target = info.LinkTarget;
            if (target is null)
                return Link.NotALink;

            // The whole chain must end at an existing entry that is no link. A loop throws IOException. A broken
            // chain gives an entry that does not exist.
            FileSystemCalls++;
            FileSystemInfo? final = info.ResolveLinkTarget(returnFinalTarget: true);
            if (final is null)
                return Link.Broken;
            FileSystemCalls++;
            if (final.LinkTarget is not null)
                return Link.Broken;
            FileSystemCalls++;
            if (!Path.Exists(final.FullName))
                return Link.Broken;

            // Follow one step only. A relative target is relative to the folder that holds the link.
            string direct = Path.GetFullPath(target, folder);

            // A mounted volume reports a target such as Volume{GUID}\ that is no path. Do not follow it.
            FileSystemCalls++;
            return Path.Exists(direct) ? Link.FollowedTo(direct, 1) : Link.Broken;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException)
        {
            return Link.Broken;
        }
    }

    /// <summary>The result of <see cref="ListedName"/> for one candidate path.</summary>
    /// <param name="Spelling">The spelling of the name, or null when the candidate does not exist.</param>
    /// <param name="Undecided">True when the candidate exists and its name stayed as given without proof from a
    /// listing.</param>
    private readonly record struct Name(string? Spelling, bool Undecided);

    /// <summary>
    /// The spelling of <paramref name="name"/> that <paramref name="folder"/> lists. The spelling is null when
    /// <paramref name="candidate"/> does not exist. For an existing candidate it is <paramref name="name"/> in the
    /// links-only mode (<c>decideCase: false</c>), when no listing can change the spelling, when the folder cannot be
    /// listed, and when the listing does not prove another spelling. Otherwise it is the spelling that the listing
    /// proves. The name is undecided when only a listing can decide its spelling and the listing does not prove it.
    /// </summary>
    /// <remarks>
    /// The method lists the folder only when the listing can change the result (GitHub issue 210). The steps are the
    /// same for every name, whatever the batch has listed before, so the result and the undecided mark do not depend
    /// on the order of the batch. The batch keeps the result of each candidate. In one batch the result depends only
    /// on the candidate, because <paramref name="folder"/> and <paramref name="name"/> make up the candidate and an
    /// instance has one mode. So a kept result and a listing that the batch keeps only save asking the file system
    /// again.
    /// </remarks>
    private Name ListedName(string folder, string name, string candidate)
    {
        if (_names.TryGetValue(candidate, out Name known))
            return known;
        known = ReadListedName(folder, name, candidate);
        _names[candidate] = known;
        return known;
    }

    /// <summary>Asks the file system for <see cref="ListedName"/>.</summary>
    private Name ReadListedName(string folder, string name, string candidate)
    {
        FileSystemCalls++;
        if (!Path.Exists(candidate))
            return new Name(null, Undecided: false);
        if (!_decideCase || !CanHaveOtherCase(folder, name))
            return new Name(name, Undecided: false);

        // An existing name that stays as given without proof from the listing is undecided.
        FolderListing? listing = Listing(folder);
        (string spelling, bool decided) = listing is null ? (name, false) : listing.SpellingOf(name);
        return new Name(spelling, Undecided: !decided);
    }

    /// <summary>
    /// False when the existing entry <paramref name="name"/> of <paramref name="folder"/> is surely listed as given,
    /// so a listing cannot give another spelling. True when only a listing can tell.
    /// </summary>
    /// <remarks>
    /// <para>A name without a cased letter has one spelling. For a name with an ASCII letter, the method changes the
    /// case of the first ASCII letter and asks if that path exists. When it does not, the file system keeps case apart
    /// in this folder, so the name as given is the listed spelling. The question goes to the folder itself, so it
    /// follows a case rule per folder (ext4 casefold on Linux, case sensitivity per folder on Windows).
    /// <see cref="Path.Exists"/> is also true for a broken link or a loop, so such a probe leads to a listing.</para>
    /// <para>A name with cased letters but no ASCII letter is always listed. File systems fold other letters by their
    /// own tables (the NTFS upcase table, APFS, ext4 casefold), and a probe made with .NET casing can miss that fold.
    /// Every file system that folds case folds ASCII letters. A surrogate counts as such a letter.</para>
    /// </remarks>
    private bool CanHaveOtherCase(string folder, string name)
    {
        int ascii = -1;
        bool cased = false;
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (char.IsAsciiLetter(c))
            {
                ascii = i;
                break;
            }
            if (char.IsSurrogate(c) || char.ToUpperInvariant(c) != c || char.ToLowerInvariant(c) != c)
                cased = true;
        }
        if (ascii < 0)
            return cased;

        char[] probe = name.ToCharArray();
        char letter = probe[ascii];
        probe[ascii] = char.IsAsciiLetterUpper(letter) ? char.ToLowerInvariant(letter) : char.ToUpperInvariant(letter);
        FileSystemCalls++;
        return Path.Exists(Path.Join(folder, new string(probe)));
    }

    /// <summary>
    /// The listing of <paramref name="folder"/>, read one time per batch. Null when it cannot be listed.
    /// </summary>
    private FolderListing? Listing(string folder)
    {
        if (!_listings.TryGetValue(folder, out FolderListing? listing))
        {
            ListingCount++;
            FileSystemCalls++;
            listing = FolderListing.Read(folder);
            _listings[folder] = listing;
        }
        return listing;
    }

    /// <summary>The names that one folder lists.</summary>
    internal sealed class FolderListing
    {
        /// <summary>The listed names, compared ordinal.</summary>
        private readonly HashSet<string> _names = new(StringComparer.Ordinal);

        /// <summary>
        /// For each name without letter case, the single listed spelling. Null when more than one listed name is
        /// equal to it without letter case.
        /// </summary>
        private readonly Dictionary<string, string?> _folded = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The spelling of the existing name <paramref name="name"/> in this folder, and whether the listing proves
        /// it. The file system decides nothing here, so the rule can be tested without one.
        /// </summary>
        /// <remarks>
        /// A name that the folder lists exactly is its own proof, also when the folder lists another letter case of
        /// it, as two separate entries. A mount that ignores case over a share that keeps case apart can still map two
        /// listed spellings to one entry. That case is not detected.
        /// </remarks>
        public (string Spelling, bool Decided) SpellingOf(string name)
        {
            if (_names.Contains(name))
                return (name, true);
            // The path exists under a spelling the folder does not list: the file system folds case. One listed name
            // that folds to it is the proof. Two such names, or none (the file system folds by another rule than
            // .NET, for example another Unicode form), prove nothing: the name stays as given, undecided.
            return _folded.TryGetValue(name, out string? single) && single is not null ? (single, true) : (name, false);
        }

        /// <summary>A listing of the names <paramref name="names"/>, as a folder would list them.</summary>
        public static FolderListing FromNames(IEnumerable<string> names)
        {
            var listing = new FolderListing();
            foreach (string name in names)
                listing.Add(name);
            return listing;
        }

        private void Add(string name)
        {
            if (!_names.Add(name))
                return;
            // A second spelling that differs only in letter case makes the name ambiguous.
            _folded[name] = _folded.ContainsKey(name) ? null : name;
        }

        /// <summary>Lists <paramref name="folder"/>. Returns null when the folder cannot be listed.</summary>
        public static FolderListing? Read(string folder)
        {
            var listing = new FolderListing();
            try
            {
                // Compare listed names: a Unix name can hold '*' and '?', so a name is never a search pattern.
                foreach (string entry in Directory.EnumerateFileSystemEntries(folder))
                    listing.Add(Path.GetFileName(entry));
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
