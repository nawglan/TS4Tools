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
        if (x.Length != y.Length) return false;
        for (int i = 0; i < x.Length; i++)
            if (!CharEquals(x[i], y[i])) return false;
        return true;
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
        if (path.Length < trimmed.Length) return false;
        for (int i = 0; i < trimmed.Length; i++)
            if (!CharEquals(path[i], trimmed[i])) return false;
        if (path.Length > trimmed.Length && !IsSeparator(path[trimmed.Length])) return false;
        int start = trimmed.Length;
        while (start < path.Length && IsSeparator(path[start])) start++;
        relative = path[start..];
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

/// <summary>A folder to hide and the text shown in its place.</summary>
/// <param name="Path">The full path of the folder.</param>
/// <param name="Replacement">The text shown in place of the folder path.</param>
internal readonly record struct PathReplacement(string Path, string Replacement);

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

    private static readonly Lazy<PathRedactor> CurrentUser =
        new(() => CreateOrNone(ForCurrentUser), LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly PathReplacement[] _replacements;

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
            .Select(r => new PathReplacement(rules.TrimSeparators(r.Path), r.Replacement ?? string.Empty))
            .OrderByDescending(r => r.Path.Length)
            .ToArray();
        Replacements = Array.AsReadOnly(_replacements);
    }

    /// <summary>A redactor that hides nothing.</summary>
    public static PathRedactor None { get; } = new([], PathRules.Current);

    /// <summary>
    /// The redactor for the user that runs this process, built once by <see cref="ForCurrentUser"/>. It never throws:
    /// when the folders of the user cannot be read, it is a redactor that hides nothing.
    /// </summary>
    public static PathRedactor Default => CurrentUser.Value;

    /// <summary>The folders this redactor hides (trimmed of separators at the end), longest first. Read-only.</summary>
    internal IReadOnlyList<PathReplacement> Replacements { get; }

    /// <summary>How paths compare.</summary>
    internal PathRules Rules { get; }

    /// <summary>The text shown in place of the user profile folder.</summary>
    internal string ProfileToken => Rules.ProfileToken;

    /// <summary>
    /// A redactor for the user profile and Documents folders of the user that runs this process, from
    /// <see cref="Environment.GetFolderPath(Environment.SpecialFolder)"/>. A folder that the system does not have (an
    /// empty string, for example in a container) is ignored. On Windows it also hides the other names of the profile
    /// folder that the <c>TEMP</c>, <c>TMP</c> and <c>USERPROFILE</c> variables can hold, for example the short form
    /// <c>C:\Users\JOHNSM~1</c> of <c>C:\Users\John Smith</c>.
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

    /// <summary>
    /// The result of <paramref name="factory"/>, or <see cref="None"/> when it throws. The default redactor is used by
    /// every error handler, so it must not replace the error it reports with an error of its own.
    /// </summary>
    internal static PathRedactor CreateOrNone(Func<PathRedactor> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        try
        {
            return factory() ?? None;
        }
        // Any failure: the redactor must never throw in an error handler.
        catch (Exception)
        {
            return None;
        }
    }

    /// <summary>
    /// Other text forms of <paramref name="profile"/> that Windows can put into paths, without P/Invoke: the raw
    /// <c>USERPROFILE</c> variable, and the folder above <c>\AppData\Local\Temp</c> in each temp folder (Windows
    /// writes the temp folder in 8.3 short form when the account name has a space, for example
    /// <c>C:\Users\JOHNSM~1\AppData\Local\Temp</c>). A form that is the profile text, a duplicate, or a file system
    /// root is left out. Under other rules than <see cref="PathRules.Windows"/> the list is empty.
    /// </summary>
    internal static IReadOnlyList<string> ProfileAliases(
        string? profile, string? profileVariable, IEnumerable<string?> tempFolders, PathRules rules)
    {
        ArgumentNullException.ThrowIfNull(tempFolders);
        ArgumentNullException.ThrowIfNull(rules);
        if (rules != PathRules.Windows || rules.IsRootOrEmpty(profile)) return [];

        var aliases = new List<string>();
        void AddAlias(string? candidate)
        {
            if (rules.IsRootOrEmpty(candidate)) return;
            string trimmed = rules.TrimSeparators(candidate);
            if (rules.PathEquals(trimmed, profile) || aliases.Exists(a => rules.PathEquals(a, trimmed))) return;
            aliases.Add(trimmed);
        }

        AddAlias(profileVariable);
        foreach (string? temp in tempFolders)
        {
            if (rules.IsRootOrEmpty(temp)) continue;
            string trimmed = rules.TrimSeparators(temp);
            int at = trimmed.Length - WindowsTempBelowProfile.Length;
            if (at <= 0) continue;
            bool endsWithTemp = true;
            for (int k = 0; k < WindowsTempBelowProfile.Length && endsWithTemp; k++)
                endsWithTemp = rules.CharEquals(trimmed[at + k], WindowsTempBelowProfile[k]);
            if (endsWithTemp) AddAlias(trimmed[..at]);
        }
        return aliases;
    }

    /// <summary>A redactor that also hides <paramref name="extra"/>, with the same rules.</summary>
    internal PathRedactor With(IEnumerable<PathReplacement> extra)
    {
        ArgumentNullException.ThrowIfNull(extra);
        return new PathRedactor(_replacements.Concat(extra), Rules);
    }

    /// <summary><paramref name="text"/> with every hidden folder replaced. Null gives an empty string.</summary>
    public string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text) || _replacements.Length == 0) return text ?? string.Empty;
        StringBuilder? sb = null;
        int copied = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (i > 0 && IsNameCharBefore(text[i - 1])) continue;
            foreach (var r in _replacements)
            {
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
        if (text.Length - at < path.Length) return false;
        for (int k = 0; k < path.Length; k++)
            if (!Rules.CharEquals(text[at + k], path[k])) return false;
        int end = at + path.Length;
        if (end == text.Length) return true;
        char next = text[end];
        if (next == '.') return end + 1 == text.Length || !IsNameChar(text[end + 1]);
        return !IsNameChar(next);
    }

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
            yield return new PathReplacement(alias, rules.ProfileToken);
        if (rules.IsRootOrEmpty(documents)) yield break;
        bool belowProfile = (hasProfile && rules.TryGetRelativePath(documents, profile!, out _))
            || profileAliases.Any(a => rules.TryGetRelativePath(documents, a, out _));
        if (!belowProfile) yield return new PathReplacement(documents, DocumentsToken);
    }
}
