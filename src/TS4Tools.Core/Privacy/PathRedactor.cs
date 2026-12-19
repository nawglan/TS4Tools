// No legacy equivalent: s4pi/s4pe show exception text as it is. Added for GitHub issue 176: users paste error text
// into issues, and .NET puts full paths, with the account name, into the messages of file exceptions.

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
/// through the file system and give the token to the folder that it finds.
/// </param>
internal readonly record struct PathReplacement(string Path, string Replacement, bool IsProfileAlias = false);

/// <summary>
/// Replaces the user's profile folder (and a redirected Documents folder) in text that users can paste into an issue,
/// such as the message of an exception, so that the text does not show the account name. The profile folder is shown
/// as <c>~</c>, and on Windows as <c>%USERPROFILE%</c>. A Documents folder that is not below the profile folder is
/// shown as <c>{Documents}</c>.
/// </summary>
/// <remarks>
/// A folder matches only at a path boundary: <c>/home/al</c> does not match in <c>/home/alice</c>,
/// <c>/home/al.bak</c> or <c>/mnt/home/al</c>. The longest folder wins. Empty folders and file system roots are
/// ignored. The redactor is immutable and thread-safe.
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
        : this(Folders(profileFolder, [], documentsFolder, rules), rules)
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
    public static PathRedactor ForCurrentUser() => ForUser(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetEnvironmentVariable("USERPROFILE"),
        [Environment.GetEnvironmentVariable("TEMP"), Environment.GetEnvironmentVariable("TMP"), Path.GetTempPath()],
        PathRules.Current);

    /// <summary>
    /// The redactor that <see cref="ForCurrentUser"/> builds, from the given folders and variables: the profile, its
    /// other names (<see cref="ProfileAliases"/>), and a Documents folder that is below none of them.
    /// </summary>
    internal static PathRedactor ForUser(string? profile, string? documents, string? profileVariable,
        IEnumerable<string?> tempFolders, PathRules rules) =>
        new(Folders(profile, ProfileAliases(profile, profileVariable, tempFolders, rules), documents, rules), rules);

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
            if (i > 0 && IsNameCharBefore(text[i - 1])) continue;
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
        if (next == '.') return end + 1 == text.Length || !IsNameChar(text[end + 1]);
        return !IsNameChar(next);
    }

    private bool HasSeparator(string text) =>
        Rules.BackslashIsSeparator ? text.AsSpan().IndexOfAny('/', '\\') >= 0 : text.Contains('/');

    /// <summary>A character that can be part of a folder name: a letter, a digit, <c>_</c> or <c>-</c>.</summary>
    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-';

    /// <summary>A character that can sit right before a folder name, so a match after it would be inside a name.</summary>
    private static bool IsNameCharBefore(char c) => IsNameChar(c) || c == '.';

    private static IEnumerable<PathReplacement> Folders(
        string? profile, IReadOnlyList<string> profileAliases, string? documents, PathRules rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        bool hasProfile = !rules.IsRootOrEmpty(profile);
        if (hasProfile) yield return new PathReplacement(profile!, rules.ProfileToken);
        foreach (string alias in profileAliases)
            yield return new PathReplacement(alias, rules.ProfileToken, IsProfileAlias: true);
        if (rules.IsRootOrEmpty(documents)) yield break;
        bool belowProfile = (hasProfile && rules.TryGetRelativePath(documents, profile!, out _))
            || profileAliases.Any(a => rules.TryGetRelativePath(documents, a, out _));
        if (!belowProfile) yield return new PathReplacement(documents, DocumentsToken);
    }
}
