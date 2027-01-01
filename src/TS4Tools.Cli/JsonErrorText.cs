// No legacy equivalent: s4pi and TS4 MorphMaker read no JSON file. This is the text of a JSON syntax error in a file
// that a user writes or edits by hand: the manifest of 'pack' (Manifest.cs) and the bone file of 'morph bonedelta'
// (MorphBoneFile.cs).

using TS4Tools.Privacy;

namespace TS4Tools.Cli;

/// <summary>
/// The text of a <see cref="JsonException"/> for a user of the tool. The message of System.Text.Json ends with its own
/// place, <c>LineNumber: 3 | BytePositionInLine: 51.</c>, counted from 0, so that an editor shows the fault one line
/// later. Some messages tell the reader of the message to change the reader options, which a user of a command cannot
/// do, and a message about a bad literal (<c>nan</c>) quotes the file from that literal to its end.
/// </summary>
internal static class JsonErrorText
{
    /// <summary>The most chars of the message of the reader that a line shows.</summary>
    internal const int MaxTextChars = 200;

    private const string Advice = " Change the reader options.";

    /// <summary>
    /// The place of the error as a user counts it: <c> (line N, byte M)</c>, both from 1, with a space in front. Empty
    /// when the exception has no place.
    /// </summary>
    public static string Place(JsonException ex) => ex.LineNumber is long line && ex.BytePositionInLine is long at
        ? string.Create(CultureInfo.InvariantCulture, $" (line {line + 1}, byte {at + 1})")
        : "";

    /// <summary>
    /// The message of <paramref name="ex"/> after <paramref name="redactor"/>, without the place that the reader adds
    /// at its end (<see cref="Place"/> gives the place), without the advice to change the reader options, and with at
    /// most its first <see cref="MaxTextChars"/> chars, then <c>...</c>.
    /// </summary>
    /// <remarks>
    /// The redactor runs here, before the cut, and no caller passes the message: a message about a bad literal quotes
    /// the file, which can hold a path of the profile folder (the source path in a manifest of <c>unpack --type</c>),
    /// and a redactor that runs after the cut does not find a path that the cut left in part. The redactor finds a path
    /// in its plain form only. A JSON file holds a backslash as <c>\\</c> and, with the default encoder, a letter outside
    /// ASCII as <c>\uXXXX</c>, and the quote of the reader shows that form as it is in the file, as 0.7.0 did (AGENTS.md
    /// lists the forms that stay as they are). Only the end that the
    /// reader added is removed, and only when it is there exactly, so a text of the file inside the message is never
    /// taken for it.
    /// </remarks>
    public static string Text(JsonException ex, PathRedactor redactor)
    {
        string text = redactor.Redact(ex.Message);
        if (ex.LineNumber is long line && ex.BytePositionInLine is long at)
        {
            // Source of the form: System.Text.Json adds " LineNumber: {n} | BytePositionInLine: {m}." to a message of
            // the reader, and " Path: {path} | LineNumber: {n} | BytePositionInLine: {m}." to one of the serializer.
            text = WithoutEnd(text, string.Create(CultureInfo.InvariantCulture,
                $" LineNumber: {line} | BytePositionInLine: {at}."));
            // The path holds property names of the file, so it can be a text that the redactor changed.
            if (ex.Path is not null)
                text = WithoutEnd(WithoutEnd(text, $" Path: {ex.Path} |"), $" Path: {redactor.Redact(ex.Path)} |");
        }
        text = WithoutEnd(text.TrimEnd(), Advice);
        if (text.Length <= MaxTextChars)
            return text;
        // Not between the two halves of a surrogate pair.
        int cut = char.IsHighSurrogate(text[MaxTextChars - 1]) ? MaxTextChars - 1 : MaxTextChars;
        return text[..cut] + "...";
    }

    private static string WithoutEnd(string text, string end) =>
        text.EndsWith(end, StringComparison.Ordinal) ? text[..^end.Length] : text;
}
