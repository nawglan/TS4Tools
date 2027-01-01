// Source: legacy has no counterpart: s4pi and s4pe put the text of a file into a message as it is. The rule follows
//   the escapes that src/TS4Tools.Cli/Commands/HashCommand.cs first used for the warnings of 'ts4tools hash'.

namespace TS4Tools.Wrappers;

/// <summary>
/// Text from a file or from the command line, made safe for a message, a note or a line of a list file. A terminal
/// acts on a control character (ESC starts a sequence that changes what it shows, CR goes back to the start of the
/// line), a line end starts a line that can look like another message, and a format character (for example U+202E,
/// which turns the text that follows it around) changes the order in which the reader sees the text.
/// </summary>
internal static class MessageText
{
    /// <summary>
    /// <paramref name="text"/> with each character that a reader cannot see as it is written as an escape: <c>\r</c>,
    /// <c>\n</c>, <c>\t</c>, and <c>\uXXXX</c> for another control character (category Cc), a format character
    /// (category Cf, for example U+200B, U+200E, U+202E, U+2066 or U+FEFF), U+2028, U+2029 and a surrogate that is not
    /// part of a pair. A control or format code point above U+FFFF (for example the tag U+E0001) is written as
    /// <c>\UXXXXXXXX</c>. The rule goes by code point, so a valid pair of another category stays as it is. A backslash is written as <c>\\</c>, so that the two characters <c>\n</c> of a name differ from
    /// a line end. Text with no such character comes back as the same string.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="escapeBackslash">
    /// False for a text whose escapes are already written by this method (a message that holds quoted names): its
    /// backslashes then stay as they are.
    /// </param>
    /// <param name="keepJoiners">
    /// True to keep U+200C (zero width non-joiner) and U+200D (zero width joiner) as they are. They are format
    /// characters, but they cannot turn text around, start a line or drive a terminal: U+200D joins the parts of an
    /// emoji sequence (U+1F469 U+200D U+1F4BB) and U+200C is an ordinary character of Persian and Indic text. The lines
    /// of stderr of the CLI keep them (CliContext.OneLine), so that a file name with one of them shows as it is on
    /// disk. The other callers give false, the default, and their text does not change.
    /// </param>
    public static string Printable(string text, bool escapeBackslash = true, bool keepJoiners = false)
    {
        StringBuilder? builder = null;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                // A pair is one code point. A control or format code point above U+FFFF (the tags U+E0001 and
                // U+E0020 to U+E007F, U+1D173 to U+1D17A, U+110BD, U+13430 to U+1343F) is escaped with 8 digits.
                var rune = new Rune(c, text[i + 1]);
                if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format)
                {
                    builder ??= new StringBuilder(text.Length + 16).Append(text, 0, i);
                    builder.Append(CultureInfo.InvariantCulture, $@"\U{rune.Value:X8}");
                }
                else
                {
                    builder?.Append(c).Append(text[i + 1]);
                }

                i++;
                continue;
            }

            if (!NeedsEscape(c, escapeBackslash, keepJoiners))
            {
                builder?.Append(c);
                continue;
            }

            builder ??= new StringBuilder(text.Length + 16).Append(text, 0, i);
            builder.Append(c switch
            {
                '\\' => @"\\",
                '\r' => @"\r",
                '\n' => @"\n",
                '\t' => @"\t",
                _ => string.Create(CultureInfo.InvariantCulture, $@"\u{(int)c:X4}"),
            });
        }

        return builder?.ToString() ?? text;
    }

    private static bool NeedsEscape(char c, bool escapeBackslash, bool keepJoiners) =>
        (c == '\\' && escapeBackslash)
        || char.IsControl(c)
        || char.IsSurrogate(c)
        || c is '\u2028' or '\u2029'
        || (char.GetUnicodeCategory(c) == UnicodeCategory.Format && !(keepJoiners && c is '\u200C' or '\u200D'));
}
