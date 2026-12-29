// Source: legacy has no counterpart. TS4 MorphMaker (legacy_references/TS4MorphMaker/src) reports a bad value in a
// WinForms dialog with no bound on the text. Planned difference from legacy: a message quotes at most MaxQuotedLength
// characters of a text that comes from a file or a caller (a field, a group name, a rig bone name), so that a text
// of any length gives a message of a few hundred characters.

namespace TS4Tools.Morphs.Meshes;

/// <summary>The one way the mesh code puts a text from a file or a caller into an error message.</summary>
internal static class MessageText
{
    /// <summary>The number of characters of a text that an error message quotes.</summary>
    internal const int MaxQuotedLength = 40;

    /// <summary>
    /// The text, cut to <see cref="MaxQuotedLength"/> characters with "..." at the end when it is longer. A null
    /// text gives an empty string. A cut does not split a surrogate pair.
    /// </summary>
    internal static string Quote(string? text)
    {
        if (text is null)
            return string.Empty;
        if (text.Length <= MaxQuotedLength)
            return text;
        int length = char.IsHighSurrogate(text[MaxQuotedLength - 1]) ? MaxQuotedLength - 1 : MaxQuotedLength;
        return string.Concat(text.AsSpan(0, length), "...");
    }
}
