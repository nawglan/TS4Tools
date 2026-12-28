// No legacy equivalent: s4pi/s4pe show exception text as it is. Added for GitHub issue 176: users paste error text
// into issues, and .NET puts full paths, with the account name, into the messages of file exceptions. GitHub issue 189
// added the form of the profile and Documents folders that the file system gives through a link.

using TS4Tools.Package;

namespace TS4Tools.Privacy;

/// <summary>How paths compare on one operating system, and how the user profile folder is shown there.</summary>
/// <remarks>Only the presets exist. A later version can add a rule to them without a breaking change.</remarks>
public sealed class PathRules
{
    private readonly string _name;

    private PathRules(string name, bool ignoreCase, bool backslashIsSeparator, string profileToken)
    {
        _name = name;
        IgnoreCase = ignoreCase;
        BackslashIsSeparator = backslashIsSeparator;
        ProfileToken = profileToken;
    }

    /// <summary>
    /// Windows: no case, both separators. The profile folder is shown as <c>%USERPROFILE%</c>, which Explorer, the
    /// file dialogs and <c>cmd</c> expand, so a path in error text still opens.
    /// </summary>
    public static PathRules Windows { get; } = new("Windows", ignoreCase: true, backslashIsSeparator: true, "%USERPROFILE%");

    /// <summary>macOS: no case (the default file systems ignore case), <c>/</c> only. The profile folder is shown as <c>~</c>.</summary>
    public static PathRules MacOS { get; } = new("MacOS", ignoreCase: true, backslashIsSeparator: false, "~");

    /// <summary>Linux and other Unix systems: with case, <c>/</c> only. The profile folder is shown as <c>~</c>.</summary>
    public static PathRules Unix { get; } = new("Unix", ignoreCase: false, backslashIsSeparator: false, "~");

    /// <summary>The rules of the operating system this process runs on.</summary>
    public static PathRules Current =>
        OperatingSystem.IsWindows() ? Windows : OperatingSystem.IsMacOS() ? MacOS : Unix;

    /// <summary>True when paths compare without case (Windows, macOS).</summary>
    public bool IgnoreCase { get; }

    /// <summary>True when <c>\</c> is a path separator as well as <c>/</c> (Windows).</summary>
    public bool BackslashIsSeparator { get; }

    /// <summary>The text shown in place of the user profile folder.</summary>
    internal string ProfileToken { get; }

    /// <inheritdoc/>
    public override string ToString() => _name;

    /// <summary>True when <paramref name="c"/> is a path separator under these rules.</summary>
    internal bool IsSeparator(char c) => c == '/' || (BackslashIsSeparator && c == '\\');

    /// <summary>
    /// <paramref name="c"/> in a form where two characters are the same under these rules (<see cref="CharEquals"/>)
    /// exactly when their forms are equal: a separator is <c>/</c>, and without case a letter is upper case.
    /// </summary>
    internal char Fold(char c) => IsSeparator(c) ? '/' : IgnoreCase ? char.ToUpperInvariant(c) : c;

    /// <summary>True when two path characters are the same under these rules (all separators are the same).</summary>
    internal bool CharEquals(char a, char b)
    {
        if (a == b) return true;
        if (IsSeparator(a) && IsSeparator(b)) return true;
        return IgnoreCase && char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
    }

    /// <summary>True when two paths are the same text under these rules, without the separators at their ends.</summary>
    internal bool PathEquals(string a, string b)
    {
        string x = TrimSeparators(a), y = TrimSeparators(b);
        return x.Length == y.Length && RegionEquals(x, 0, y);
    }

    /// <summary>
    /// True when <paramref name="path"/> is <paramref name="folder"/> or is below it. <paramref name="relative"/> is
    /// then the rest of the path without a leading separator (empty when they are the same). The paths are compared as
    /// text: they must both be full paths.
    /// </summary>
    internal bool TryGetRelativePath(string path, string folder, out string relative)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(folder);
        relative = string.Empty;
        string trimmed = TrimSeparators(folder);
        if (trimmed.Length == 0 && (folder.Length == 0 || path.Length == 0 || !IsSeparator(path[0])))
            return false;
        if (!RegionEquals(path, 0, trimmed)) return false;
        if (path.Length > trimmed.Length && !IsSeparator(path[trimmed.Length])) return false;
        int start = trimmed.Length;
        while (start < path.Length && IsSeparator(path[start])) start++;
        relative = path[start..];
        return true;
    }

    /// <summary>
    /// True when <paramref name="part"/> occurs in <paramref name="text"/> at <paramref name="at"/>, character by
    /// character under these rules (<see cref="CharEquals"/>). False when it does not fit in the text at that place.
    /// </summary>
    internal bool RegionEquals(string text, int at, string part)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(part);
        if (at < 0 || at > text.Length - part.Length) return false;
        for (int k = 0; k < part.Length; k++)
            if (!CharEquals(text[at + k], part[k])) return false;
        return true;
    }

    /// <summary><paramref name="path"/> without the separators at its end.</summary>
    internal string TrimSeparators(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int end = path.Length;
        while (end > 0 && IsSeparator(path[end - 1])) end--;
        return path[..end];
    }

    /// <summary>True for an empty path or a file system root (<c>/</c>, <c>C:\</c>, <c>\</c>): nothing to hide in it.</summary>
    internal bool IsRootOrEmpty([NotNullWhen(false)] string? path)
    {
        if (string.IsNullOrEmpty(path)) return true;
        string trimmed = TrimSeparators(path);
        return trimmed.Length == 0 || (BackslashIsSeparator && trimmed.Length == 2 && trimmed[1] == ':');
    }
}

/// <summary>How much of its work <see cref="PathRedactor.Default"/> lost, because a builder failed.</summary>
internal enum PathRedactorFallback
{
    /// <summary>The full redactor of <see cref="PathRedactor.ForCurrentUser"/>.</summary>
    None,

    /// <summary>The profile folder only: no Documents folder outside the profile, no Windows short forms.</summary>
    ProfileOnly,

    /// <summary>A redactor that hides nothing.</summary>
    HidesNothing,
}

/// <summary>A folder to hide and the text shown in its place.</summary>
/// <param name="Path">The full path of the folder.</param>
/// <param name="Replacement">The text shown in place of the folder path.</param>
/// <param name="IsProfileAlias">
/// True for a second name of the profile folder that the redactor could not prove to be the profile: a Windows short
/// form from an environment variable (<see cref="PathRedactor.ProfileAliases"/>). Such a name can be the short form
/// of the folder of another account. Hiding its text is safe. Code that resolves the path through the file system
/// must make sure that it leads to the profile folder before it gives that folder the token (GitHub issue 221).
/// The rule is wider than the profile: each new source of a name that the redactor has only as text, with no
/// proof of the folder that it leads to, must set this flag. The default, false, lets the scan resolve the path
/// through the file system and give the token to the folder that it finds. The form of the profile or the Documents
/// folder that the file system gives through a link (<see cref="PathRedactor.ForCurrentUser"/>) is false: the file
/// system proved that it is the folder.
/// </param>
internal readonly record struct PathReplacement(string Path, string Replacement, bool IsProfileAlias = false);

/// <summary>
/// Replaces the user's profile folder (and a redirected Documents folder) in text that users can paste into an issue,
/// such as the message of an exception, so that the text does not show the account name. The profile folder is shown
/// as <c>~</c>, and on Windows as <c>%USERPROFILE%</c>. A Documents folder that is not below the profile folder is
/// shown as <c>{Documents}</c>.
/// </summary>
/// <remarks>
/// <para>A folder matches only at a path boundary: <c>/home/al</c> does not match in <c>/home/alice</c>,
/// <c>/home/al.bak</c>, <c>/mnt/home/al</c> or <c>/home/al\u0301</c> (a combining mark is part of a name, so that is
/// the folder of another account in decomposed form). The longest folder wins. Empty folders and file system roots
/// are ignored. The redactor is immutable and thread-safe.</para>
/// <para>The redactor compares text. It hides only the forms of a folder that it knows: the text of the folder and,
/// for <see cref="ForCurrentUser"/>, the forms that <see cref="ForCurrentUser"/> lists. These forms stay not hidden:
/// a path that reaches the profile through a symbolic link that is not in the path of the profile itself (with
/// <c>/tmp/alias</c> a link to <c>/home</c>, the text <c>/tmp/alias/al</c>; <c>ts4tools scan</c> resolves its own
/// roots), another Unicode form of a name on macOS (NFC or NFD), a percent-encoded file URI, a relative path, the
/// account name as a folder name outside the profile and Documents folders (<c>D:\al\Mods</c>), the folder of another
/// account, and the macOS form <c>/System/Volumes/Data/Users/al</c>.</para>
/// </remarks>
public sealed class PathRedactor
{
    /// <summary>
    /// The text shown in place of the Documents folder when it is not below the profile folder (a redirected Documents
    /// folder). It has no meaning in Markdown or HTML.
    /// </summary>
    internal const string DocumentsToken = "{Documents}";

    /// <summary>The end of the Windows temp folder below a profile folder.</summary>
    private const string WindowsTempBelowProfile = @"\AppData\Local\Temp";

    /// <summary>
    /// <see cref="Default"/> and its level. Each builder stands next to its level, so the two cannot drift apart.
    /// </summary>
    private static readonly Lazy<(PathRedactor Redactor, PathRedactorFallback Fallback)> CurrentUser =
        new(() => CreateWithFallback(
                (ForCurrentUser, PathRedactorFallback.None),
                (CurrentProfileOnly, PathRedactorFallback.ProfileOnly)),
            LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly PathReplacement[] _replacements;

    /// <summary>The first character of each replacement path, folded by <see cref="PathRules.Fold"/>.</summary>
    private readonly char[] _firstChars;

    /// <summary>True when every replacement path holds a separator: text without one then has nothing to hide.</summary>
    private readonly bool _allHaveSeparator;

    /// <summary>
    /// Hides <paramref name="profileFolder"/> (as <c>~</c>, or <c>%USERPROFILE%</c> under <see cref="PathRules.Windows"/>),
    /// and <paramref name="documentsFolder"/> as <c>{Documents}</c> when it is not below the profile folder.
    /// </summary>
    /// <param name="profileFolder">The user profile folder; null, empty or a file system root hides nothing.</param>
    /// <param name="documentsFolder">The Documents folder; null, empty or a file system root hides nothing.</param>
    /// <param name="rules">How paths compare and how the profile is shown (<see cref="PathRules.Current"/> for this system).</param>
    public PathRedactor(string? profileFolder, string? documentsFolder, PathRules rules)
        : this(Folders(profileFolder, null, [], documentsFolder, null, rules), rules)
    {
    }

    /// <summary>Hides each <see cref="PathReplacement.Path"/> as its <see cref="PathReplacement.Replacement"/>.</summary>
    /// <param name="replacements">The folders to hide. Empty paths and file system roots are ignored.</param>
    /// <param name="rules">How paths compare.</param>
    internal PathRedactor(IEnumerable<PathReplacement> replacements, PathRules rules)
    {
        ArgumentNullException.ThrowIfNull(replacements);
        ArgumentNullException.ThrowIfNull(rules);
        Rules = rules;
        _replacements = replacements
            .Where(r => !rules.IsRootOrEmpty(r.Path))
            .Select(r => r with { Path = rules.TrimSeparators(r.Path), Replacement = r.Replacement ?? string.Empty })
            .OrderByDescending(r => r.Path.Length)
            .ToArray();
        _firstChars = Array.ConvertAll(_replacements, r => rules.Fold(r.Path[0]));
        _allHaveSeparator = Array.TrueForAll(_replacements, r => r.Path.Any(rules.IsSeparator));
        Replacements = Array.AsReadOnly(_replacements);
    }

    /// <summary>A redactor that hides nothing.</summary>
    public static PathRedactor None { get; } = new([], PathRules.Current);

    /// <summary>
    /// The redactor for the user that runs this process, built once by <see cref="ForCurrentUser"/>. It never throws:
    /// when that fails, it hides the profile folder only, and when that fails too, it hides nothing. Each failure writes
    /// a trace warning, which reaches only a trace listener or an attached debugger. The shipped tools register no
    /// listener. The command-line tool writes a warning line to stderr when it falls back (see
    /// <see cref="DefaultFallback"/>). The application shows no sign.
    /// </summary>
    public static PathRedactor Default => CurrentUser.Value.Redactor;

    /// <summary>How <see cref="Default"/> was built. Reading it never throws, like <see cref="Default"/>.</summary>
    internal static PathRedactorFallback DefaultFallback => CurrentUser.Value.Fallback;

    /// <summary>The folders this redactor hides (trimmed of separators at the end), longest first. Read-only.</summary>
    internal IReadOnlyList<PathReplacement> Replacements { get; }

    /// <summary>How paths compare.</summary>
    internal PathRules Rules { get; }

    /// <summary>
    /// A redactor for the user profile and Documents folders of the user that runs this process, from
    /// <see cref="Environment.GetFolderPath(Environment.SpecialFolder)"/>. A folder that the system does not have (an
    /// empty string, for example in a container) is ignored. On Windows it also hides the 8.3 short forms of the
    /// profile folder that the <c>TEMP</c>, <c>TMP</c> and <c>USERPROFILE</c> variables can hold, for example
    /// <c>C:\Users\JOHNSM~1</c> for <c>C:\Users\John Smith</c> (<see cref="ProfileAliases"/>).
    /// </summary>
    /// <remarks>
    /// On every system it also hides the path that the profile folder and the Documents folder lead to through
    /// symbolic links or junctions, when that path differs from the folder under the rules, with the token of the
    /// folder. Examples: the profile <c>/home/al</c> where <c>/home</c> is a link to <c>/var/home</c> (Fedora
    /// Silverblue) also hides <c>/var/home/al</c>, and on macOS a folder below <c>/var</c> also hides its
    /// <c>/private/var</c> form. Each form of the Documents folder (its path, and the path that it leads to) is
    /// judged on its own: a form below one of the forms of the profile gets no token of its own, and a form below
    /// none of them shows as <c>{Documents}</c>. So with <c>/home/al/Documents</c> a link to <c>/data/docs</c>, the
    /// first shows as <c>~/Documents</c> and the second as <c>{Documents}</c>. The method reads the file system for
    /// these two folders only. It does not read it for a folder whose path text is not fully qualified on this
    /// system, or is a network or device path (<see cref="FileIdentity.IsNetworkOrDevicePath"/>). The test is on the
    /// text of the folder only. A folder on a mounted network share with a plain path (<c>/home/al</c> on NFS, a
    /// mapped drive) is read, and so is a link whose target is a share, so a share that does not answer can delay
    /// the first use of the redactor. When the file system gives no path (a link that cannot be read, no permission),
    /// the folder gets no second form, and nothing reports it: <see cref="DefaultFallback"/> does not change.
    /// </remarks>
    public static PathRedactor ForCurrentUser() => ForUser(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetEnvironmentVariable("USERPROFILE"),
        [Environment.GetEnvironmentVariable("TEMP"), Environment.GetEnvironmentVariable("TMP"), Path.GetTempPath()],
        PathRules.Current,
        FileSystemResolver());

    /// <summary>
    /// The resolver that <see cref="ForCurrentUser"/> gives to <see cref="ForUser"/>: <see cref="ResolvedFolder"/>
    /// with one canonicalizer for all folders of one redactor. A test with a real link uses it too, so that it runs
    /// the resolver of the product.
    /// </summary>
    internal static Func<string, string?> FileSystemResolver()
    {
        // One canonicalizer for both folders. The links-only mode follows links and lists no folder. A listing would
        // only change the letter case of a name: the Windows and macOS rules ignore case in the comparison, and the
        // file systems of the Unix rules keep case apart, so a listing adds nothing and costs a read at each start.
        var canonicalizer = new PathCanonicalizer(decideCase: false);
        return path => ResolvedFolder(canonicalizer, path);
    }

    /// <summary>
    /// The redactor that <see cref="ForCurrentUser"/> builds, from the given folders and variables: the profile and the
    /// path that it leads to, its other names (<see cref="ProfileAliases"/>), and the Documents folder and the path
    /// that it leads to, each when it is below none of the forms of the profile.
    /// </summary>
    /// <param name="profile">The user profile folder.</param>
    /// <param name="documents">The Documents folder.</param>
    /// <param name="profileVariable">The raw <c>USERPROFILE</c> variable.</param>
    /// <param name="tempFolders">The temp folders that can hold a short form of the profile.</param>
    /// <param name="rules">How paths compare.</param>
    /// <param name="resolve">
    /// Gives the path that a folder leads to through the file system (<see cref="ResolvedFolder"/>), or null. It is
    /// called for the profile and the Documents folder only. When it throws, the folder gets no second form.
    /// </param>
    internal static PathRedactor ForUser(string? profile, string? documents, string? profileVariable,
        IEnumerable<string?> tempFolders, PathRules rules, Func<string, string?> resolve)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(resolve);
        return new(Folders(profile, ResolvedForm(profile, resolve, rules),
            ProfileAliases(profile, profileVariable, tempFolders, rules),
            documents, ResolvedForm(documents, resolve, rules), rules), rules);
    }

    /// <summary>
    /// The path that <paramref name="folder"/> leads to through symbolic links and junctions, or null when the method
    /// does not read the file system for it: a path that is not fully qualified on this system, or a network or device
    /// path (<see cref="FileIdentity.IsNetworkOrDevicePath"/>).
    /// </summary>
    /// <exception cref="ArgumentException">The canonicalizer rejects the path text.</exception>
    internal static string? ResolvedFolder(PathCanonicalizer canonicalizer, string folder)
    {
        ArgumentNullException.ThrowIfNull(canonicalizer);
        ArgumentNullException.ThrowIfNull(folder);
        if (!Path.IsPathFullyQualified(folder) || FileIdentity.IsNetworkOrDevicePath(folder)) return null;
        return canonicalizer.Resolve(folder);
    }

    /// <summary>
    /// The second form of <paramref name="folder"/> that <paramref name="resolve"/> gives, or null when it adds
    /// nothing: the folder or the result is empty or a root, the result is the folder under the rules, or
    /// <paramref name="resolve"/> throws.
    /// </summary>
    private static string? ResolvedForm(string? folder, Func<string, string?> resolve, PathRules rules)
    {
        if (rules.IsRootOrEmpty(folder)) return null;
        string? resolved;
        try
        {
            resolved = resolve(folder);
        }
        // Any failure: the default redactor is used by every error handler, and a link that cannot be read must not
        // make it fall back.
        catch (Exception)
        {
            return null;
        }
        return rules.IsRootOrEmpty(resolved) || rules.PathEquals(resolved, folder) ? null : resolved;
    }

    /// <summary>The fallback of <see cref="Default"/> when <see cref="ForCurrentUser"/> throws: the profile folder only.</summary>
    private static PathRedactor CurrentProfileOnly() =>
        new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), null, PathRules.Current);

    /// <summary>
    /// The redactor of the first of <paramref name="builders"/> that works, and the level of that builder. Each builder
    /// comes with its level. A builder that throws or gives null fails, and the next one is tried. When all of them
    /// fail, the result is <see cref="None"/> with <see cref="PathRedactorFallback.HidesNothing"/>. A builder with a
    /// level other than <see cref="PathRedactorFallback.None"/> that gives a redactor with no folder to hide also gives
    /// <see cref="PathRedactorFallback.HidesNothing"/>: the text of its own level is then false. Each builder that
    /// throws writes one trace warning with the type of the exception (not its message, which can hold a path). A
    /// builder that gives null writes none. The default redactor is used by every error handler, so it must not
    /// replace the error it reports with an error of its own, and a failure in one part must not turn off all
    /// redaction. The command-line tool writes a warning line when <see cref="Default"/> falls back. The application
    /// shows no sign.
    /// </summary>
    internal static (PathRedactor Redactor, PathRedactorFallback Fallback) CreateWithFallback(
        params (Func<PathRedactor> Build, PathRedactorFallback Level)[] builders)
    {
        ArgumentNullException.ThrowIfNull(builders);
        for (int i = 0; i < builders.Length; i++)
        {
            try
            {
                var (build, level) = builders[i];
                var redactor = build();
                if (redactor is null) continue;
                bool fallbackHidesNothing = level != PathRedactorFallback.None && redactor.Replacements.Count == 0;
                return (redactor, fallbackHidesNothing ? PathRedactorFallback.HidesNothing : level);
            }
            // Any failure: the redactor must never throw in an error handler.
            catch (Exception ex)
            {
                TraceFailure(i, builders.Length, ex);
            }
        }
        return (None, PathRedactorFallback.HidesNothing);
    }

    /// <summary>
    /// Writes the trace warning of a failed level. <see cref="Trace"/> output reaches only a trace listener or an
    /// attached debugger, and the shipped tools register no listener. The command-line tool warns on stderr from
    /// <see cref="DefaultFallback"/>. The application shows no sign. The trace warning is for a developer who
    /// attaches a listener.
    /// </summary>
    private static void TraceFailure(int level, int levels, Exception ex)
    {
        try
        {
            Trace.TraceWarning(
                $"TS4Tools.Privacy.PathRedactor: building the redactor (level {level + 1} of {levels}) failed with {ex.GetType().Name}; "
                + (level + 1 < levels ? "trying a simpler one." : "error text is not redacted."));
        }
        // A trace listener that fails must not make the redactor throw.
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// Other text forms of <paramref name="profile"/> that Windows can put into paths, without P/Invoke: the raw
    /// <c>USERPROFILE</c> variable, and the folder above <c>\AppData\Local\Temp</c> in each temp folder (Windows
    /// writes the temp folder in 8.3 short form when the account name has a space, for example
    /// <c>C:\Users\JOHNSM~1\AppData\Local\Temp</c>, or with a subfolder such as <c>...\Temp\2</c> in a Remote
    /// Desktop session). A form is kept only when it is an 8.3 short form of the profile folder, judged segment by
    /// segment: it has as many segments as the profile, the same first segment (drive or root part), each later
    /// segment is the same or holds <c>~</c> (the mark of a Windows short name), and at least one segment differs. So
    /// <c>E:\USERDA~1\JOHNSM~1</c> is kept for <c>E:\User Data\John Smith</c>, while another drive, a folder above
    /// or below the profile, the profile itself, duplicates, and another account's folder without a short name
    /// (<c>C:\Users\al</c> for the profile <c>C:\Users\bob</c>, as after <c>runas /env</c>) are left out. Limit: a short
    /// name cannot be told from the short name of another account without the file system, so <c>C:\Users\AL~1</c> is
    /// kept for <c>C:\Users\bob</c>. Under other rules than <see cref="PathRules.Windows"/>, or for a root or empty
    /// profile, the list is empty.
    /// </summary>
    internal static IReadOnlyList<string> ProfileAliases(
        string? profile, string? profileVariable, IEnumerable<string?> tempFolders, PathRules rules)
    {
        ArgumentNullException.ThrowIfNull(tempFolders);
        ArgumentNullException.ThrowIfNull(rules);
        if (rules != PathRules.Windows || rules.IsRootOrEmpty(profile)) return [];
        string[] profileSegments = rules.TrimSeparators(profile).Split('/', '\\');

        var aliases = new List<string>();
        void AddAlias(string? candidate)
        {
            if (rules.IsRootOrEmpty(candidate)) return;
            string trimmed = rules.TrimSeparators(candidate);
            if (!IsShortFormOf(trimmed.Split('/', '\\'), profileSegments, rules)) return;
            if (aliases.Exists(a => rules.PathEquals(a, trimmed))) return;
            aliases.Add(trimmed);
        }

        AddAlias(profileVariable);
        foreach (string? temp in tempFolders)
        {
            if (rules.IsRootOrEmpty(temp)) continue;
            string trimmed = rules.TrimSeparators(temp);
            // \AppData\Local\Temp at the end, or followed by a subfolder (\Temp\2, \Temp\Low).
            for (int at = 1; at + WindowsTempBelowProfile.Length <= trimmed.Length; at++)
            {
                int end = at + WindowsTempBelowProfile.Length;
                if ((end == trimmed.Length || rules.IsSeparator(trimmed[end]))
                    && rules.RegionEquals(trimmed, at, WindowsTempBelowProfile))
                    AddAlias(trimmed[..at]);
            }
        }
        return aliases;
    }

    /// <summary>
    /// True when <paramref name="candidate"/> is an 8.3 short form of <paramref name="profile"/>, segment by segment:
    /// the same number of segments, the same first segment (drive or root part), each later segment the same or a
    /// short name (it holds <c>~</c>), and at least one segment that differs.
    /// </summary>
    private static bool IsShortFormOf(string[] candidate, string[] profile, PathRules rules)
    {
        if (candidate.Length != profile.Length || candidate.Length < 2
            || !rules.PathEquals(candidate[0], profile[0])) return false;
        bool differs = false;
        for (int i = 1; i < candidate.Length; i++)
        {
            if (rules.PathEquals(candidate[i], profile[i])) continue;
            if (!candidate[i].Contains('~')) return false;
            differs = true;
        }
        return differs;
    }

    /// <summary>
    /// A redactor that also hides <paramref name="extra"/>, with the same rules. The longest path still wins. When an
    /// entry of <paramref name="extra"/> is the same path as a folder that this redactor hides, the entry of
    /// <paramref name="extra"/> wins. A second spelling of the profile folder is the same root, so this only shows a
    /// different folder under its own name (<c>~#2</c>). Its path text is equal to a hidden folder under the rules of
    /// this redactor. An example is <c>/Users/AL</c> next to the profile <c>/Users/al</c> on a case-sensitive volume
    /// under the macOS rules.
    /// </summary>
    internal PathRedactor With(IEnumerable<PathReplacement> extra)
    {
        ArgumentNullException.ThrowIfNull(extra);
        // The constructor sorts by path length with a stable sort, so of two entries for one path the first one wins.
        return new PathRedactor(extra.Concat(_replacements), Rules);
    }

    /// <summary><paramref name="text"/> with every hidden folder replaced. Null gives an empty string.</summary>
    /// <remarks>
    /// Text that was redacted before can go through Redact again, for example through the stderr writer of the CLI.
    /// The second pass changes the text in one case only: a hidden path that comes right after another hidden path
    /// (<c>/home/al/home/al/x</c>). The first pass gives <c>~/home/al/x</c>, and the second pass gives <c>~~/x</c>.
    /// A second pass can hide more text. It never shows text that the first pass hid.
    /// </remarks>
    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text) || _replacements.Length == 0) return text ?? string.Empty;
        // Most text that reaches here (status lines, messages without a path) has no separator: return it at once.
        // The first-character test below skips positions cheaply, but scan roots mostly share their first character,
        // so it saves little when many replacements exist.
        if (_allHaveSeparator && !HasSeparator(text)) return text;
        StringBuilder? sb = null;
        int copied = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (i > 0 && IsNameCharBefore(text, i - 1)) continue;
            char first = Rules.Fold(text[i]);
            for (int j = 0; j < _replacements.Length; j++)
            {
                if (_firstChars[j] != first) continue;
                var r = _replacements[j];
                if (!MatchesAt(text, i, r.Path)) continue;
                sb ??= new StringBuilder(text.Length);
                sb.Append(text, copied, i - copied).Append(r.Replacement);
                copied = i + r.Path.Length;
                i = copied - 1;
                break;
            }
        }
        return sb is null ? text : sb.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>The message of <paramref name="exception"/>, redacted.</summary>
    public string RedactMessage(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return Redact(exception.Message);
    }

    /// <summary><c>TypeName: message</c> of <paramref name="exception"/>, with the message redacted.</summary>
    public string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.GetType().Name + ": " + Redact(exception.Message);
    }

    /// <summary>
    /// <c>TypeName: message</c> on one line, with the message redacted and then cut to <paramref name="maxLength"/>
    /// characters (the redaction comes first, so a cut path cannot escape it).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxLength"/> is negative.</exception>
    internal string DescribeShort(Exception exception, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentOutOfRangeException.ThrowIfNegative(maxLength);
        string message = Redact(exception.Message).ReplaceLineEndings(" ");
        if (message.Length > maxLength) message = message[..maxLength] + "...";
        return exception.GetType().Name + ": " + message;
    }

    /// <summary>
    /// True when <paramref name="path"/> is at <paramref name="at"/> and ends at a boundary: the next character is not
    /// a name character, and a <c>.</c> counts as a boundary unless a name character follows it (so <c>/home/al</c>
    /// does not match in <c>/home/al.bak</c>, but does in <c>/home/al.</c> at the end of a sentence).
    /// </summary>
    private bool MatchesAt(string text, int at, string path)
    {
        if (!Rules.RegionEquals(text, at, path)) return false;
        int end = at + path.Length;
        if (end == text.Length) return true;
        char next = text[end];
        if (next == '.') return end + 1 == text.Length || !IsNameCharAt(text, end + 1);
        return !IsNameCharAt(text, end);
    }

    private bool HasSeparator(string text) =>
        Rules.BackslashIsSeparator ? text.AsSpan().IndexOfAny('/', '\\') >= 0 : text.Contains('/');

    /// <summary>
    /// A character that can be part of a folder name: a letter, a digit, <c>_</c>, <c>-</c> or a combining mark
    /// (Unicode categories Mn, Mc and Me). A combining mark belongs to the letter before it, so <c>/home/jose</c>
    /// does not match in <c>/home/jose\u0301</c>, the folder <c>josé</c> in decomposed form. The test is on the
    /// code point, so a letter or a mark above U+FFFF (two <see cref="char"/> values in the text) counts too.
    /// </summary>
    private static bool IsNameChar(Rune c) =>
        Rune.IsLetterOrDigit(c) || c.Value is '_' or '-'
        || Rune.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark
            or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>
    /// True when the code point that starts at <paramref name="at"/> is a name character (<see cref="IsNameChar"/>).
    /// A surrogate without its pair is no name character.
    /// </summary>
    private static bool IsNameCharAt(string text, int at) => Rune.TryGetRuneAt(text, at, out Rune c) && IsNameChar(c);

    /// <summary>
    /// True when the code point that ends at <paramref name="last"/> can sit right before a folder name, so a match
    /// after it would be inside a name: a name character (<see cref="IsNameChar"/>) or <c>.</c>.
    /// </summary>
    private static bool IsNameCharBefore(string text, int last)
    {
        if (text[last] == '.') return true;
        int start = last > 0 && char.IsLowSurrogate(text[last]) && char.IsHighSurrogate(text[last - 1]) ? last - 1 : last;
        return IsNameCharAt(text, start);
    }

    /// <summary>
    /// The folders to hide: the profile and the path that it leads to (<paramref name="resolvedProfile"/>), its other
    /// names, and the Documents folder and the path that it leads to, each when it is below none of the forms of the
    /// profile. A null or empty folder, or a root, gives nothing.
    /// </summary>
    private static IEnumerable<PathReplacement> Folders(string? profile, string? resolvedProfile,
        IReadOnlyList<string> profileAliases, string? documents, string? resolvedDocuments, PathRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var profileForms = new List<string>();
        foreach (string? form in new[] { profile, resolvedProfile })
        {
            if (rules.IsRootOrEmpty(form)) continue;
            profileForms.Add(form);
            yield return new PathReplacement(form, rules.ProfileToken);
        }
        foreach (string alias in profileAliases)
            yield return new PathReplacement(alias, rules.ProfileToken, IsProfileAlias: true);
        foreach (string? form in new[] { documents, resolvedDocuments })
        {
            if (rules.IsRootOrEmpty(form)) continue;
            bool belowProfile = profileForms.Concat(profileAliases).Any(p => rules.TryGetRelativePath(form, p, out _));
            if (!belowProfile) yield return new PathReplacement(form, DocumentsToken);
        }
    }
}
