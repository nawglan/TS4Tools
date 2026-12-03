// How `ts4tools scan` names its roots and packages without the user's account name (GitHub issues 176 and 188).
// No legacy equivalent: s4pe has no scan command.

using TS4Tools.Privacy;

namespace TS4Tools.Cli.Scan;

internal static class ScanPaths
{
    /// <summary>Between a root name and the number that makes it distinct (<c>Mods#2</c>).</summary>
    private const string NumberSeparator = "#";

    /// <summary>
    /// The name a root has in the report: the token of a hidden folder when the root is that folder (<c>~</c> for the
    /// profile, <c>%USERPROFILE%</c> under the Windows rules), else its last folder name or file name, else (a file
    /// system root) the root itself.
    /// </summary>
    public static string RootDisplayName(PathRedactor redactor, string fullPath)
    {
        foreach (var hidden in redactor.Replacements)
            if (redactor.Rules.TryGetRelativePath(fullPath, hidden.Path, out string rest) && rest.Length == 0)
                return hidden.Replacement;
        // Split by the redactor's rules rather than Path.GetFileName, so the Windows rules can be tested on any system.
        var rules = redactor.Rules;
        if (rules.IsRootOrEmpty(fullPath)) return fullPath;
        string trimmed = rules.TrimSeparators(fullPath);
        int last = trimmed.Length - 1;
        while (last >= 0 && !rules.IsSeparator(trimmed[last])) last--;
        return trimmed[(last + 1)..];
    }

    /// <summary>
    /// The roots of a scan, each with the name it has in the report, in command-line order. This is the one place that
    /// names the roots: <c>roots</c> in the report, the package paths and the messages all use it (GitHub issue 188).
    /// </summary>
    /// <remarks>
    /// A root is dropped only when its full path is the same text as the full path of an earlier root, apart from
    /// separators at the end. Every other root is kept, also when <see cref="PathRedactor.Rules"/> ignore case: a folder
    /// on a case-sensitive volume can differ from another one only in case. The first root with a name keeps it
    /// (<see cref="RootDisplayName"/>). A later root with the same name gets <c>name#2</c>, <c>name#3</c> and so on,
    /// with the next number that no other root uses as its name. Names are compared without case on every system, so
    /// the report is the same everywhere and no two roots differ only in case.
    /// </remarks>
    /// <param name="redactor">The redactor that hides folders in the report.</param>
    /// <param name="roots">Each root as given on the command line and as a full path.</param>
    public static List<ScanRoot> NameRoots(PathRedactor redactor, IEnumerable<(string Given, string FullPath)> roots)
    {
        var rules = redactor.Rules;
        var paths = new HashSet<string>(StringComparer.Ordinal);
        var unique = new List<(string Given, string FullPath, string Name)>();
        foreach (var (given, full) in roots)
            if (paths.Add(rules.TrimSeparators(full)))
                unique.Add((given, full, RootDisplayName(redactor, full)));

        // The names of the roots are reserved first, so a generated name never takes the name of a later root.
        var used = new HashSet<string>(unique.Select(u => u.Name), StringComparer.OrdinalIgnoreCase);
        // The next number to try for each name that a root already has.
        var next = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ScanRoot>(unique.Count);
        foreach (var (given, full, name) in unique)
        {
            string distinct = name;
            if (!next.TryAdd(name, 2))
            {
                int n = next[name];
                do distinct = name + NumberSeparator + (n++).ToString(CultureInfo.InvariantCulture);
                while (!used.Add(distinct));
                next[name] = n;
            }
            result.Add(new ScanRoot(given, full, distinct));
        }
        return result;
    }

    /// <summary>The prefix of package paths when several roots are scanned: <paramref name="rootName"/> plus <c>/</c>.</summary>
    public static string Prefix(PathRedactor redactor, string rootName) =>
        redactor.Rules.TrimSeparators(rootName) + "/";

    /// <summary>
    /// The path a package has in the report: <paramref name="prefix"/> plus its path relative to the root, with
    /// <c>/</c> separators. When the root is above a hidden folder (for example <c>/home</c> or <c>C:\Users</c> above
    /// the profile) and the package is in that folder, the path starts with the folder's token instead
    /// (<c>~/Mods/a.package</c>, or <c>%USERPROFILE%/Mods/a.package</c> under the Windows rules), so the folder's own
    /// name does not show.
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
/// A root of a scan. <see cref="ScanPaths.NameRoots"/> drops a root whose full path is the same text as the full path
/// of an earlier root, apart from separators at the end. Two spellings of one folder that differ in another way are two
/// roots.
/// </summary>
/// <param name="Given">The path as given on the command line.</param>
/// <param name="FullPath">The full path (<see cref="Path.GetFullPath(string)"/>).</param>
/// <param name="Name">The name of the root in the report, distinct from the names of the other roots.</param>
internal readonly record struct ScanRoot(string Given, string FullPath, string Name);
