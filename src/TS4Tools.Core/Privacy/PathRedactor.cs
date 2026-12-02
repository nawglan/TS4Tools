// No legacy equivalent: s4pi/s4pe show exception text as it is. Added for GitHub issue 176: users paste error text
// into issues, and .NET puts full paths, with the account name, into the messages of file exceptions.

namespace TS4Tools.Privacy;

/// <summary>How paths compare on one operating system.</summary>
/// <param name="IgnoreCase">Compare without case (Windows, macOS).</param>
/// <param name="BackslashIsSeparator">Accept <c>\</c> as well as <c>/</c> as a path separator (Windows).</param>
public readonly record struct PathRules(bool IgnoreCase, bool BackslashIsSeparator)
{
    /// <summary>Windows: no case, both separators.</summary>
    public static PathRules Windows => new(true, true);

    /// <summary>macOS: no case (the default file systems ignore case), <c>/</c> only.</summary>
    public static PathRules MacOS => new(true, false);

    /// <summary>Linux and other Unix systems: with case, <c>/</c> only.</summary>
    public static PathRules Unix => new(false, false);

    /// <summary>The rules of the operating system this process runs on.</summary>
    public static PathRules Current =>
        OperatingSystem.IsWindows() ? Windows : OperatingSystem.IsMacOS() ? MacOS : Unix;

    /// <summary>True when <paramref name="c"/> is a path separator under these rules.</summary>
    public bool IsSeparator(char c) => c == '/' || (BackslashIsSeparator && c == '\\');

    /// <summary>True when two path characters are the same under these rules (all separators are the same).</summary>
    public bool CharEquals(char a, char b)
    {
        if (a == b) return true;
        if (IsSeparator(a) && IsSeparator(b)) return true;
        return IgnoreCase && char.ToUpperInvariant(a) == char.ToUpperInvariant(b);
    }

    /// <summary>
    /// True when <paramref name="path"/> is <paramref name="folder"/> or is below it. <paramref name="relative"/> is
    /// then the rest of the path without a leading separator (empty when they are the same). The paths are compared as
    /// text: they must both be full paths.
    /// </summary>
    public bool TryGetRelativePath(string path, string folder, out string relative)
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
    public string TrimSeparators(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        int end = path.Length;
        while (end > 0 && IsSeparator(path[end - 1])) end--;
        return path[..end];
    }

    /// <summary>True for an empty path or a file system root (<c>/</c>, <c>C:\</c>, <c>\</c>): nothing to hide in it.</summary>
    public bool IsRootOrEmpty(string? path)
    {
        if (string.IsNullOrEmpty(path)) return true;
        string trimmed = TrimSeparators(path);
        return trimmed.Length == 0 || (BackslashIsSeparator && trimmed.Length == 2 && trimmed[1] == ':');
    }
}

/// <summary>A folder to hide and the text shown in its place.</summary>
/// <param name="Path">The full path of the folder.</param>
/// <param name="Replacement">The text shown in place of the folder path.</param>
public readonly record struct PathReplacement(string Path, string Replacement);

/// <summary>
/// Replaces the user's profile folder (and other folders) in text that users can paste into an issue, such as the
/// message of an exception, so that the text does not show the account name.
/// </summary>
/// <remarks>
/// A folder matches only at a path boundary: <c>/home/al</c> does not match in <c>/home/alice</c> or <c>/mnt/home/al</c>.
/// The longest folder wins. Empty folders and file system roots are ignored. The redactor is immutable and thread-safe.
/// </remarks>
public sealed class PathRedactor
{
    /// <summary>The text shown in place of the user profile folder.</summary>
    public const string ProfileToken = "~";

    /// <summary>
    /// The text shown in place of the Documents folder when it is not below the profile folder (a redirected Documents
    /// folder). It has no meaning in Markdown or HTML.
    /// </summary>
    public const string DocumentsToken = "{Documents}";

    private const int MaxMessageLength = 200;

    private static readonly Lazy<PathRedactor> CurrentUser = new(ForCurrentUser, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly PathReplacement[] _replacements;

    /// <summary>Hides <paramref name="profileFolder"/> as <see cref="ProfileToken"/>, and <paramref name="documentsFolder"/>
    /// as <see cref="DocumentsToken"/> when it is not below the profile folder.</summary>
    /// <param name="profileFolder">The user profile folder; null, empty or a file system root hides nothing.</param>
    /// <param name="documentsFolder">The Documents folder; null, empty or a file system root hides nothing.</param>
    /// <param name="rules">How paths compare (<see cref="PathRules.Current"/> for this system).</param>
    public PathRedactor(string? profileFolder, string? documentsFolder, PathRules rules)
        : this(Folders(profileFolder, documentsFolder, rules), rules)
    {
    }

    /// <summary>Hides each <see cref="PathReplacement.Path"/> as its <see cref="PathReplacement.Replacement"/>.</summary>
    /// <param name="replacements">The folders to hide. Empty paths and file system roots are ignored.</param>
    /// <param name="rules">How paths compare.</param>
    public PathRedactor(IEnumerable<PathReplacement> replacements, PathRules rules)
    {
        ArgumentNullException.ThrowIfNull(replacements);
        Rules = rules;
        _replacements = replacements
            .Where(r => !rules.IsRootOrEmpty(r.Path))
            .Select(r => new PathReplacement(rules.TrimSeparators(r.Path), r.Replacement ?? string.Empty))
            .OrderByDescending(r => r.Path.Length)
            .ToArray();
    }

    /// <summary>A redactor that hides nothing.</summary>
    public static PathRedactor None { get; } = new([], PathRules.Current);

    /// <summary>The redactor for the user that runs this process, built once by <see cref="ForCurrentUser"/>.</summary>
    public static PathRedactor Default => CurrentUser.Value;

    /// <summary>The folders this redactor hides (trimmed of separators at the end), longest first.</summary>
    public IReadOnlyList<PathReplacement> Replacements => _replacements;

    /// <summary>How paths compare.</summary>
    public PathRules Rules { get; }

    /// <summary>
    /// A redactor for the user profile and Documents folders of the user that runs this process, from
    /// <see cref="Environment.GetFolderPath(Environment.SpecialFolder)"/>. A folder that the system does not have (an
    /// empty string, for example in a container) is ignored.
    /// </summary>
    public static PathRedactor ForCurrentUser() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        PathRules.Current);

    /// <summary>A redactor that also hides <paramref name="extra"/>, with the same rules.</summary>
    public PathRedactor With(IEnumerable<PathReplacement> extra)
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
            if (i > 0 && IsNameChar(text[i - 1])) continue;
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
    public string DescribeShort(Exception exception, int maxLength = MaxMessageLength)
    {
        ArgumentNullException.ThrowIfNull(exception);
        string message = Redact(exception.Message).ReplaceLineEndings(" ");
        if (maxLength >= 0 && message.Length > maxLength) message = message[..maxLength] + "...";
        return exception.GetType().Name + ": " + message;
    }

    private bool MatchesAt(string text, int at, string path)
    {
        if (text.Length - at < path.Length) return false;
        for (int k = 0; k < path.Length; k++)
            if (!Rules.CharEquals(text[at + k], path[k])) return false;
        int end = at + path.Length;
        if (end == text.Length) return true;
        char next = text[end];
        if (Rules.IsSeparator(next) || char.IsWhiteSpace(next)) return true;
        if (next == '.') return end + 1 == text.Length || char.IsWhiteSpace(text[end + 1]);
        return next is '\'' or '"' or '`' or ',' or ';' or ':' or ')' or ']' or '}' or '>' or '|';
    }

    /// <summary>A character that can sit right before a folder name, so a match after it would be inside a name.</summary>
    private static bool IsNameChar(char c) => char.IsLetterOrDigit(c) || c is '_' or '-' or '.';

    private static IEnumerable<PathReplacement> Folders(string? profile, string? documents, PathRules rules)
    {
        bool hasProfile = !rules.IsRootOrEmpty(profile);
        if (hasProfile) yield return new PathReplacement(profile!, ProfileToken);
        if (!rules.IsRootOrEmpty(documents) && !(hasProfile && rules.TryGetRelativePath(documents!, profile!, out _)))
            yield return new PathReplacement(documents!, DocumentsToken);
    }
}
