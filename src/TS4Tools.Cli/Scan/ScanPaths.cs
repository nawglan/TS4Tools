// How `ts4tools scan` names its roots and packages without the user's account name (GitHub issue 176).
// No legacy equivalent: s4pe has no scan command.

using TS4Tools.Privacy;

namespace TS4Tools.Cli.Scan;

internal static class ScanPaths
{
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
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(fullPath));
        return string.IsNullOrEmpty(name) ? fullPath : name;
    }

    /// <summary>The prefix of package paths when several roots are scanned.</summary>
    public static string Prefix(PathRedactor redactor, string fullRoot) =>
        redactor.Rules.TrimSeparators(RootDisplayName(redactor, fullRoot)) + "/";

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

    /// <summary><paramref name="redactor"/> plus each root, replaced with its display name.</summary>
    public static PathRedactor WithRoots(PathRedactor redactor, IEnumerable<string> fullRoots) =>
        redactor.With(fullRoots.Select(r => new PathReplacement(r, RootDisplayName(redactor, r))));
}
