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

    /// <summary>
    /// The name a root has in the report: the token of a hidden folder when the root is that folder (<c>~</c> for the
    /// profile, <c>%USERPROFILE%</c> under the Windows rules), else its last folder name or file name, else (a file
    /// system root) the root itself.
    /// </summary>
    public static string RootDisplayName(PathRedactor redactor, string fullPath) =>
        HiddenFolderToken(redactor, fullPath) ?? LastName(redactor.Rules, fullPath);

    /// <summary>The token of the hidden folder that <paramref name="fullPath"/> is, or null when it is no hidden folder.</summary>
    private static string? HiddenFolderToken(PathRedactor redactor, string fullPath)
    {
        foreach (var hidden in redactor.Replacements)
            if (redactor.Rules.TryGetRelativePath(fullPath, hidden.Path, out string rest) && rest.Length == 0)
                return hidden.Replacement;
        return null;
    }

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
    /// The file system decides the key (<see cref="FileIdentity.CanonicalPath"/>): a symbolic link, the letter case on a
    /// file system that ignores case, <c>Mods</c> and <c>./Mods</c> give one key. Limits: a Windows short name such as
    /// <c>C:\Users\JOHNSM~1</c> and a hard link still count as another folder or file.
    /// </summary>
    public static string Identity(string fullPath) => FileIdentity.CanonicalPath(fullPath);

    /// <summary>
    /// The roots of a scan, each with the name it has in the report, in command-line order. This is the one place that
    /// names the roots: <c>roots</c> in the report, the package paths and the messages all use it (GitHub issues 188,
    /// 193 and 195).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A root is dropped when its <c>Identity</c> is the same key (ordinal) as the identity of an earlier root. The
    /// first spelling is kept, also when it is a symbolic link: the root name, the package paths and the messages use
    /// the link's own name. <see cref="ScanRoot.Arguments"/> of the kept root holds the positions of both.
    /// </para>
    /// <para>
    /// A token of the redactor (<c>~</c>, <c>%USERPROFILE%</c>, <c>{Documents}</c>) always stands for its hidden folder
    /// and for nothing else. A root that is a hidden folder takes the token as its name, in any command-line order. A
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
    public static List<ScanRoot> NameRoots(
        PathRedactor redactor, IEnumerable<(string Given, string FullPath, string Identity)> roots)
    {
        var identities = new Dictionary<string, int>(StringComparer.Ordinal);
        var unique = new List<(string Given, string FullPath, string Identity, string Name, bool Hidden, List<int> Arguments)>();
        int argument = 0;
        foreach (var (given, full, identity) in roots)
        {
            argument++;
            if (identities.TryGetValue(identity, out int at))
            {
                unique[at].Arguments.Add(argument);
                continue;
            }
            identities.Add(identity, unique.Count);
            string? token = HiddenFolderToken(redactor, full);
            unique.Add((given, full, identity, token ?? LastName(redactor.Rules, full), token is not null, [argument]));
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
            var (given, full, identity, name, _, arguments) = unique[i];
            bool generated = !(owners.TryGetValue(name, out int owner) && owner == i);
            string distinct = name;
            if (generated)
            {
                int n = next.GetValueOrDefault(name, 2);
                do distinct = Numbered(name, n++);
                while (!used.Add(distinct));
                next[name] = n;
            }
            result.Add(new ScanRoot(given, full, identity, distinct, generated, arguments));
        }
        return result;
    }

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
            if (rules.TryGetRelativePath(hidden.Path, fullRoot, out string below) && below.Length > 0
                && rules.TryGetRelativePath(fullFile, hidden.Path, out string relative))
                return hidden.Replacement + "/" + relative.Replace('\\', '/');
        }
        string fromRoot = rules.TryGetRelativePath(fullFile, fullRoot, out string rest) ? rest : Path.GetRelativePath(fullRoot, fullFile);
        return prefix + fromRoot.Replace('\\', '/');
    }

    /// <summary><paramref name="redactor"/> plus each root, replaced with its name.</summary>
    public static PathRedactor WithRoots(PathRedactor redactor, IEnumerable<ScanRoot> roots) =>
        redactor.With(roots.Select(r => new PathReplacement(r.FullPath, r.Name)));
}

/// <summary>
/// A root of a scan. <see cref="ScanPaths.NameRoots"/> drops a root whose <paramref name="Identity"/> is the same key as
/// the key of an earlier root. <paramref name="FullPath"/> stays as given, so a symbolic link keeps its own name.
/// </summary>
/// <param name="Given">The path as given on the command line (the first spelling when the root was given more than once).</param>
/// <param name="FullPath">The full path of <paramref name="Given"/> (<see cref="Path.GetFullPath(string)"/>).</param>
/// <param name="Identity">The key that the file system gives to the folder or file of the root (<see cref="ScanPaths.Identity"/>).</param>
/// <param name="Name">The name of the root in the report, distinct from the names of the other roots.</param>
/// <param name="GeneratedName">
/// True when <paramref name="Name"/> has a number (<c>Mods#2</c>), so it is neither the token of a hidden folder nor the
/// real last name of the root.
/// </param>
/// <param name="Arguments">The 1-based positions of the path arguments that name this root, in command-line order.</param>
internal sealed record ScanRoot(
    string Given, string FullPath, string Identity, string Name, bool GeneratedName, IReadOnlyList<int> Arguments);
