// How `ts4tools scan` names its roots and packages without the user's account name (GitHub issues 176 and 188).
// No legacy equivalent: s4pe has no scan command.

using TS4Tools.Package;
using TS4Tools.Privacy;

namespace TS4Tools.Cli.Scan;

internal static class ScanPaths
{
    /// <summary>Between a root name and the number that makes it distinct (<c>Mods#2</c>).</summary>
    private const string NumberSeparator = "#";

    /// <summary>The extension that stays at the end of a generated name (<c>x#2.package</c>).</summary>
    private const string PackageExtension = ".package";

    /// <summary>The token of the hidden folder that <paramref name="fullPath"/> is, or null when it is no hidden folder.</summary>
    /// <remarks>
    /// The match is by text, and it includes a second name of the profile
    /// (<see cref="PathReplacement.IsProfileAlias"/>): a root whose text is that name shows as the token, so the
    /// name stays hidden. On Windows the full path of a root that exists never has that text, because
    /// <see cref="Path.GetFullPath(string)"/> expands a short name (the scan builds each root with it). So the
    /// folder of another account does not get the token on this way (GitHub issue 221). A short name that Windows
    /// cannot expand keeps its text and shows as the token: hiding a name is the safe side of that rare case.
    /// </remarks>
    private static string? HiddenFolderToken(PathRedactor redactor, string fullPath)
    {
        foreach (var hidden in redactor.Replacements)
            if (redactor.Rules.TryGetRelativePath(fullPath, hidden.Path, out string rest) && rest.Length == 0)
                return hidden.Replacement;
        return null;
    }

    /// <summary>
    /// True when <paramref name="folder"/> is below <paramref name="fullRoot"/> and is not the root itself. This is the
    /// one test for a root above a hidden folder (<see cref="NameRoots"/> and <see cref="PackageDisplayPath"/>).
    /// </summary>
    private static bool IsBelow(PathRules rules, string folder, string fullRoot) =>
        rules.TryGetRelativePath(folder, fullRoot, out string below) && below.Length > 0;

    /// <summary>True when a hidden folder of <paramref name="redactor"/> is below <paramref name="fullPath"/>.</summary>
    private static bool IsAboveAHiddenFolder(PathRedactor redactor, string fullPath) =>
        redactor.Replacements.Any(hidden => IsBelow(redactor.Rules, hidden.Path, fullPath));

    /// <summary>The last folder name or file name of <paramref name="fullPath"/>, or (a file system root) the path itself.</summary>
    private static string LastName(PathRules rules, string fullPath)
    {
        // Split by the redactor's rules rather than Path.GetFileName, so the Windows rules can be tested on any system.
        if (rules.IsRootOrEmpty(fullPath)) return fullPath;
        string trimmed = rules.TrimSeparators(fullPath);
        int last = trimmed.Length - 1;
        while (last >= 0 && !rules.IsSeparator(trimmed[last])) last--;
        return trimmed[(last + 1)..];
    }

    /// <summary>
    /// The key that tells which folder or file a root is: two roots with the same key (ordinal) are one root, and
    /// <see cref="ScanEngine.FindPackages"/> keys the packages it finds by it. This is the one place that decides it.
    /// The file system decides the key (<see cref="PathCanonicalizer.Resolve"/>): a symbolic link, the letter case on a
    /// file system that ignores case, <c>Mods</c> and <c>./Mods</c> give one key. A Windows short name of an existing
    /// folder (<c>C:\Users\JOHNSM~1</c>) gives the key of its long name. Limits: a hard link to a package file counts
    /// as another file. When the parent folder of a path cannot be listed, another letter case of its name gives another
    /// key.
    /// </summary>
    /// <param name="canonicalizer">
    /// One instance for all roots of a scan. It lists each folder one time, so many roots in one folder
    /// (<c>scan Mods/*.package</c>) do not list that folder once for each root.
    /// </param>
    /// <param name="fullPath">The full path of the root.</param>
    public static string Identity(PathCanonicalizer canonicalizer, string fullPath) => canonicalizer.Resolve(fullPath);

    /// <summary>
    /// The identity (<see cref="Identity"/>) and the token of each hidden folder of <paramref name="redactor"/>, so a
    /// root can match a hidden folder through a symbolic link. <see cref="NameRoots"/> and
    /// <see cref="ScanRootSet.Create"/> use the result. The list has each pair one time, also when two hidden
    /// folders have one identity (two entries with one token that lead to one folder through a link).
    /// </summary>
    /// <remarks>
    /// The method resolves every hidden folder, also when the text of each root is its identity. The text of a hidden
    /// folder can go through a link too: a profile <c>/home/al</c> where <c>/home</c> is a link to <c>/var/home</c>
    /// (as on Fedora Silverblue) is the root <c>/var/home/al</c>. The redactor of
    /// <see cref="PathRedactor.ForCurrentUser"/> also holds <c>/var/home/al</c> as an entry with the same token, so a
    /// root with that text takes the token by its text, and the two entries give one item of the list. The method
    /// still resolves each entry, because a redactor can come from elsewhere (a test, or a redactor with the text of
    /// the folder only). The method skips a hidden folder that is not a full
    /// path on this system, or whose text the canonicalizer rejects.
    /// The method reads the file system for each hidden folder in every scan, also for a scan that names no path near
    /// them. A hidden folder on a network share that is offline can delay the start of the scan.
    /// <para>
    /// A second name of the profile (<see cref="PathReplacement.IsProfileAlias"/>, a Windows short form) gives no
    /// entry. The redactor makes such a name only together with the entry of the profile itself, and a short form of
    /// the profile has the identity of that entry. The redactor cannot tell the short form of the profile from the
    /// short form of the folder of another account (<c>C:\Users\AL~1</c> for the profile <c>C:\Users\bob</c>, after
    /// <c>runas /env</c>). The file system expands a short form, so without this rule the folder of the other account
    /// would get the profile token, and two folders would share one token (GitHub issue 221). The redactor still
    /// hides the text of the short form.
    /// </para>
    /// </remarks>
    /// <param name="redactor">The redactor that hides folders in the report.</param>
    /// <param name="canonicalizer">The instance that gives the identities of the roots.</param>
    /// <param name="cancellationToken">Checked before each hidden folder, because the identity reads the file system.</param>
    public static List<HiddenFolder> HiddenFolders(
        PathRedactor redactor, PathCanonicalizer canonicalizer, CancellationToken cancellationToken)
    {
        var rules = redactor.Rules;
        var result = new List<HiddenFolder>();
        foreach (var hidden in redactor.Replacements)
        {
            // A second name of the profile gives no entry (GitHub issue 221, see the remarks). When it leads to the
            // profile, the entry of the profile has the same identity and token. When it leads to another folder,
            // that folder must not get the token. So the file system is not read for it.
            if (hidden.IsProfileAlias) continue;
            // A path under the rules of another system (a redactor with the Windows rules in a test on Linux).
            if (!Path.IsPathFullyQualified(hidden.Path)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            string identity;
            try
            {
                identity = canonicalizer.Resolve(hidden.Path);
            }
            // Path.GetFullPath rejects the path text, for example a character that the system does not allow.
            catch (ArgumentException)
            {
                continue;
            }
            if (!result.Exists(h => rules.PathEquals(h.Identity, identity) && h.Replacement == hidden.Replacement))
                result.Add(new HiddenFolder(identity, hidden.Replacement));
        }
        return result;
    }

    /// <summary>
    /// The roots of a scan, each with the name it has in the report, in command-line order. This is the one place that
    /// names the roots: <c>roots</c> in the report, the package paths and the messages all use it (GitHub issues 188,
    /// 193 and 195).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Paths with the same <c>Identity</c> (ordinal) are one root. The root keeps one spelling (the kept spelling): the
    /// first one that is a hidden folder, else the first one that is above a hidden folder, else the first one. So a
    /// root that is the profile takes the token in any order, also when another spelling of it comes first. A root
    /// above the profile keeps a spelling that <see cref="PackageDisplayPath"/> can match with the profile, so the
    /// package paths start with the token. A root whose identity is a hidden folder of
    /// <paramref name="hiddenFolders"/> takes the token too, also when no spelling is the hidden folder by its text (a
    /// symbolic link to the profile). The kept spelling can be another symbolic link: the root name, the package paths
    /// and the messages then use the link's own name. <see cref="ScanRoot.PathArguments"/> holds the positions of all
    /// spellings. The roots are in the order of their first spelling.
    /// </para>
    /// <para>
    /// A token of the redactor (<c>~</c> on Linux and macOS, <c>%USERPROFILE%</c> on Windows, <c>{Documents}</c> for a
    /// Documents folder outside the profile) always stands for its hidden folder and for nothing else. A root that is a hidden folder takes the token as its name, in any command-line order. A
    /// root that is not a hidden folder but has a token as its folder name gets a number (<c>~#2</c>), also when it is
    /// the only root. Every other name belongs to the first root with that name. A later root with the same name gets
    /// <c>name#2</c>, <c>name#3</c> and so on, with the next number that no other root uses as its name. A name that
    /// ends in <c>.package</c> keeps its extension at the end (<c>x#2.package</c>). Names are compared without case on
    /// every system, so the report is the same everywhere and no two roots differ only in case.
    /// </para>
    /// </remarks>
    /// <param name="redactor">The redactor that hides folders in the report.</param>
    /// <param name="roots">
    /// Each root in command-line order: as given on the command line, as a full path, and its identity
    /// (<see cref="Identity"/>).
    /// </param>
    /// <param name="hiddenFolders">
    /// The identities of the hidden folders (<see cref="HiddenFolders"/>). An empty list matches the hidden folders by
    /// their text only.
    /// </param>
    public static List<ScanRoot> NameRoots(
        PathRedactor redactor, IEnumerable<(string Given, string FullPath, string Identity)> roots,
        IReadOnlyList<HiddenFolder> hiddenFolders)
    {
        // The spellings of each identity, in the order of their first spelling.
        var identities = new Dictionary<string, int>(StringComparer.Ordinal);
        var groups = new List<(string Identity, List<(string Given, string FullPath, int Position)> Spellings)>();
        int position = 0;
        foreach (var (given, full, identity) in roots)
        {
            position++;
            if (!identities.TryGetValue(identity, out int at))
            {
                at = groups.Count;
                identities.Add(identity, at);
                groups.Add((identity, []));
            }
            groups[at].Spellings.Add((given, full, position));
        }

        var unique = new List<UniqueRoot>();
        foreach (var (identity, spellings) in groups)
        {
            // The kept spelling: the first one that is a hidden folder, else the first one above a hidden folder (so
            // PackageDisplayPath finds the hidden folder below it), else the first one.
            var kept = spellings[0];
            string? token = null;
            bool keptIsAbove = false;
            foreach (var spelling in spellings)
            {
                token = HiddenFolderToken(redactor, spelling.FullPath);
                if (token is not null)
                {
                    kept = spelling;
                    break;
                }
                if (!keptIsAbove && IsAboveAHiddenFolder(redactor, spelling.FullPath))
                {
                    kept = spelling;
                    keptIsAbove = true;
                }
            }
            // No spelling is a hidden folder by its text, but the file system says that the root is one (a link).
            if (token is null)
            {
                foreach (var hidden in hiddenFolders)
                {
                    if (!redactor.Rules.PathEquals(identity, hidden.Identity)) continue;
                    token = hidden.Replacement;
                    break;
                }
            }
            unique.Add(new UniqueRoot(kept.Given, kept.Position, kept.FullPath, identity,
                token ?? LastName(redactor.Rules, kept.FullPath), token is not null, [.. spellings.Select(s => s.Position)]));
        }

        // The tokens and the names of the roots are reserved first, so a generated name never takes a token or the
        // name of a later root.
        var tokens = new HashSet<string>(redactor.Replacements.Select(r => r.Replacement), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(unique.Select(u => u.Name).Concat(tokens), StringComparer.OrdinalIgnoreCase);
        // Which root keeps each name: for a token the first root that is its hidden folder (none when no root is),
        // for every other name the first root with that name.
        var owners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < unique.Count; i++)
            if (unique[i].Hidden || !tokens.Contains(unique[i].Name))
                owners.TryAdd(unique[i].Name, i);
        // The next number to try for each name.
        var next = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ScanRoot>(unique.Count);
        for (int i = 0; i < unique.Count; i++)
        {
            var root = unique[i];
            string name = root.Name;
            bool generated = !(owners.TryGetValue(name, out int owner) && owner == i);
            string distinct = name;
            if (generated)
            {
                int n = next.GetValueOrDefault(name, 2);
                do distinct = Numbered(name, n++);
                while (!used.Add(distinct));
                next[name] = n;
            }
            result.Add(new ScanRoot(root.Given, root.GivenPosition, root.FullPath, root.Identity, distinct, generated,
                root.PathArguments));
        }
        return result;
    }

    /// <summary>One root of <see cref="NameRoots"/> before it gets its distinct name.</summary>
    /// <param name="Given">The kept spelling as given on the command line.</param>
    /// <param name="GivenPosition">The 1-based position of <paramref name="Given"/> among the path arguments.</param>
    /// <param name="FullPath">The full path of <paramref name="Given"/>.</param>
    /// <param name="Identity">The identity of the root (<see cref="Identity"/>).</param>
    /// <param name="Name">The token of the hidden folder that the root is, else the last name of the kept spelling.</param>
    /// <param name="Hidden">True when the root is a hidden folder, so <paramref name="Name"/> is its token.</param>
    /// <param name="PathArguments">The 1-based positions of all spellings of the root.</param>
    private readonly record struct UniqueRoot(
        string Given, int GivenPosition, string FullPath, string Identity, string Name, bool Hidden, int[] PathArguments);

    /// <summary><paramref name="name"/> with the number <paramref name="n"/>, before a <c>.package</c> extension.</summary>
    private static string Numbered(string name, int n)
    {
        string number = NumberSeparator + n.ToString(CultureInfo.InvariantCulture);
        return name.Length > PackageExtension.Length && name.EndsWith(PackageExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^PackageExtension.Length] + number + name[^PackageExtension.Length..]
            : name + number;
    }

    /// <summary>The prefix of package paths when several roots are scanned: <paramref name="rootName"/> plus <c>/</c>.</summary>
    public static string Prefix(PathRedactor redactor, string rootName) =>
        redactor.Rules.TrimSeparators(rootName) + "/";

    /// <summary>
    /// The path a package has in the report: <paramref name="prefix"/> plus its path relative to the root, with
    /// <c>/</c> separators. When the root is above a hidden folder (for example <c>/home</c> or <c>C:\Users</c> above
    /// the profile) and the package is in that folder, the path starts with the folder's token instead
    /// (<c>~/Mods/a.package</c>, or <c>%USERPROFILE%/Mods/a.package</c> under the Windows rules), so the folder's own
    /// name does not show. <see cref="NameRoots"/> gives a token to no other root, so the messages of the package
    /// (<see cref="WithRoots"/>) start with the same name.
    /// </summary>
    public static string PackageDisplayPath(PathRedactor redactor, string fullRoot, string fullFile, string prefix)
    {
        var rules = redactor.Rules;
        foreach (var hidden in redactor.Replacements)
        {
            if (IsBelow(rules, hidden.Path, fullRoot) && rules.TryGetRelativePath(fullFile, hidden.Path, out string relative))
                return hidden.Replacement + "/" + relative.Replace('\\', '/');
        }
        string fromRoot = rules.TryGetRelativePath(fullFile, fullRoot, out string rest) ? rest : Path.GetRelativePath(fullRoot, fullFile);
        return prefix + fromRoot.Replace('\\', '/');
    }

    /// <summary>
    /// The redactor of <paramref name="roots"/> plus each root, replaced with its name. The longest path wins, so a message about a
    /// package shows the deepest root that holds it. <see cref="ScanEngine.FindPackages"/> gives the package to that
    /// root too, so the package path starts with the same name (GitHub issue 206).
    /// </summary>
    /// <remarks>
    /// <see cref="ScanEngine.FindPackages"/> picks the root with the longest identity, and this redactor picks the
    /// longest path text. The two rules pick the same root only because the search does not follow a link below a
    /// root. A change of that search needs a new rule.
    /// </remarks>
    /// <param name="roots">The named roots and their redactor (<see cref="ScanRootSet.Create"/>).</param>
    public static PathRedactor WithRoots(ScanRootSet roots) =>
        roots.Redactor.With(roots.Roots.Select(r => new PathReplacement(r.FullPath, r.Name)));
}

/// <summary>A hidden folder of the redactor as the file system knows it (<see cref="ScanPaths.HiddenFolders"/>).</summary>
/// <param name="Identity">The identity of the folder (<see cref="ScanPaths.Identity"/>).</param>
/// <param name="Replacement">The token that the redactor shows in place of the folder.</param>
internal readonly record struct HiddenFolder(string Identity, string Replacement);

/// <summary>
/// A root of a scan. <see cref="ScanPaths.NameRoots"/> joins the paths with one <paramref name="Identity"/> into one
/// root. The root keeps one spelling: a hidden folder first, then a spelling above a hidden folder, then the first one.
/// <paramref name="FullPath"/> stays as given, so a symbolic link keeps its own name, except a link to a hidden folder,
/// which takes the folder's token. Record equality compares
/// <see cref="PathArguments"/> by reference.
/// </summary>
/// <param name="Given">The kept spelling as given on the command line (see <see cref="ScanPaths.NameRoots"/>).</param>
/// <param name="GivenPosition">The 1-based position of <paramref name="Given"/> among the path arguments.</param>
/// <param name="FullPath">The full path of <paramref name="Given"/> (<see cref="Path.GetFullPath(string)"/>).</param>
/// <param name="Identity">The key that the file system gives to the folder or file of the root (<see cref="ScanPaths.Identity"/>).</param>
/// <param name="Name">The name of the root in the report, distinct from the names of the other roots.</param>
/// <param name="GeneratedName">
/// True when <paramref name="Name"/> has a number (<c>Mods#2</c>), so it is neither the token of a hidden folder nor the
/// real last name of the root.
/// </param>
/// <param name="PathArguments">
/// The 1-based positions among the path arguments of every spelling of this root, in command-line order.
/// </param>
internal sealed record ScanRoot(
    string Given, int GivenPosition, string FullPath, string Identity, string Name, bool GeneratedName,
    IReadOnlyList<int> PathArguments)
{
    /// <summary>An immutable copy of the positions that the constructor got.</summary>
    public IReadOnlyList<int> PathArguments { get; } = [.. PathArguments];
}

/// <summary>
/// The named roots of a scan and the redactor that goes with them. <see cref="Create"/> is the only way to make one,
/// and it makes the redactor from the same roots and hidden folders that it names the roots with. So
/// <see cref="ScanEngine.FindPackages"/> and <see cref="ScanPaths.WithRoots"/> cannot get the roots with a redactor
/// that was made for other roots.
/// </summary>
/// <remarks>
/// The type does not know where the hidden folders come from. The redactor has every alias that the scan needs only
/// when <see cref="Create"/> gets the list of <see cref="ScanPaths.HiddenFolders"/>, as
/// <see cref="ScanEngine.NamedRoots"/> gives it. Without an alias, a package below a root that is a symbolic link
/// above the profile shows the account name. A scan needs an alias when a hidden folder is below a root at a path
/// that the given redactor does not hide by its text. The link can be in the path of the root or in the path of the
/// hidden folder. When there is no such path, <see cref="Redactor"/> is the redactor that <see cref="Create"/> got.
/// </remarks>
internal sealed class ScanRootSet
{
    private ScanRootSet(IReadOnlyList<ScanRoot> roots, PathRedactor redactor)
    {
        Roots = [.. roots];
        Redactor = redactor;
    }

    /// <summary>
    /// The roots in the order of their first spelling (<see cref="ScanPaths.NameRoots"/>), as an immutable copy. A
    /// change of the roots after <see cref="Create"/> made the redactor is then not possible.
    /// </summary>
    public IReadOnlyList<ScanRoot> Roots { get; }

    /// <summary>The redactor that <see cref="Create"/> got, plus each hidden folder as a root reaches it.</summary>
    public PathRedactor Redactor { get; }

    /// <summary>
    /// Names the roots (<see cref="ScanPaths.NameRoots"/>) and adds the aliases of the hidden folders to
    /// <paramref name="redactor"/>. The method does not read the file system. <see cref="ScanEngine.NamedRoots"/>
    /// gives it the identities.
    /// </summary>
    /// <param name="redactor">The redactor that hides folders in the report.</param>
    /// <param name="roots">
    /// Each root in command-line order: as given on the command line, as a full path, and its identity
    /// (<see cref="ScanPaths.Identity"/>).
    /// </param>
    /// <param name="hiddenFolders">
    /// The identities of the hidden folders. A scan must pass the list of <see cref="ScanPaths.HiddenFolders"/>. With
    /// an empty list, a root matches a hidden folder by its path text only, and the redactor gets no alias. That is
    /// correct only for roots with made-up identities, as in the tests that use no file system.
    /// </param>
    public static ScanRootSet Create(
        PathRedactor redactor, IEnumerable<(string Given, string FullPath, string Identity)> roots,
        IReadOnlyList<HiddenFolder> hiddenFolders)
    {
        var named = ScanPaths.NameRoots(redactor, roots, hiddenFolders);
        return new ScanRootSet(named, WithHiddenFolderAliases(redactor, named, hiddenFolders));
    }

    /// <summary>
    /// <paramref name="redactor"/> plus each hidden folder as a root reaches it through its identity. An example is a
    /// root <c>/tmp/alias</c> that is a symbolic link to <c>/home</c>: <c>/tmp/alias/al</c> then shows as <c>~</c>,
    /// as <c>/home/al</c> does. The redactor knows a hidden folder only by its path text, so without this the account
    /// name shows in the package paths and messages below such a root.
    /// </summary>
    /// <remarks>
    /// The method adds a path only for a hidden folder strictly below the identity of a root. A root whose identity is
    /// the hidden folder takes its token as its name (<see cref="ScanPaths.NameRoots"/>), so
    /// <see cref="ScanPaths.WithRoots"/> hides it. The method adds no path that is the same text as a hidden folder,
    /// for example a root <c>/var/x</c> whose identity is <c>/private/var/x</c> on macOS. It adds each path one time.
    /// </remarks>
    /// <param name="redactor">The redactor that hides folders in the report.</param>
    /// <param name="roots">The roots of the scan (<see cref="ScanPaths.NameRoots"/>).</param>
    /// <param name="hiddenFolders">The identities of the hidden folders (<see cref="ScanPaths.HiddenFolders"/>).</param>
    private static PathRedactor WithHiddenFolderAliases(
        PathRedactor redactor, IReadOnlyList<ScanRoot> roots, IReadOnlyList<HiddenFolder> hiddenFolders)
    {
        var rules = redactor.Rules;
        var aliases = new List<PathReplacement>();
        foreach (var hidden in hiddenFolders)
        {
            foreach (var root in roots)
            {
                if (!rules.TryGetRelativePath(hidden.Identity, root.Identity, out string below) || below.Length == 0) continue;
                // '/' is a separator under every PathRules, and the other path operations here go through the rules.
                string alias = rules.TrimSeparators(root.FullPath) + '/' + below;
                if (!redactor.Replacements.Any(r => rules.PathEquals(r.Path, alias))
                    && !aliases.Exists(a => rules.PathEquals(a.Path, alias)))
                    aliases.Add(new PathReplacement(alias, hidden.Replacement));
            }
        }
        return aliases.Count == 0 ? redactor : redactor.With(aliases);
    }
}
