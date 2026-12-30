// Source: legacy has no counterpart. TS4 MorphMaker (legacy_references/TS4MorphMaker/src) reports a bad value in a
// WinForms dialog with no bound on the text. Planned difference from legacy: a message quotes at most MaxQuotedLength
// characters of a text that comes from a file or a caller (a field, a group name, a rig bone name), so that a text
// of any length gives a message of a few hundred characters. A cut keeps the head and the tail of the text, so that
// names that differ only in their suffix (TS4Head_lod0, TS4Head_lod1) stay apart, and each message that names a group
// or a rig bone also gives its number, so that two names that agree in the quoted part still give two messages.

namespace TS4Tools.Morphs.Meshes;

/// <summary>The one way the mesh code puts a text from a file or a caller into an error message.</summary>
/// <remarks>
/// Numbers in the messages of the library: a group, a GEOM of a group, a triangle, a vertex, a rig bone and an OBJ
/// element are counted from 1, in the order of the caller's list or of the file. A value that the data stores as an
/// index (an MS3D group or triangle index, an OBJ corner index, the vertex index of a GEOM face, a parent bone index), a char index in a text, and a
/// property path such as <c>Triangles[3]</c> keep the base of the data, and the message calls them an index.
/// </remarks>
internal static class MessageText
{
    /// <summary>The most characters of a quoted text (40), the "..." of a cut included.</summary>
    internal const int MaxQuotedLength = HeadLength + 3 + TailLength;

    /// <summary>The characters that a cut keeps from the start of the text.</summary>
    internal const int HeadLength = 20;

    /// <summary>The characters that a cut keeps from the end of the text.</summary>
    internal const int TailLength = 17;

    private const string Ellipsis = "...";

    /// <summary>
    /// The text, or for a text of more than <see cref="MaxQuotedLength"/> characters its first
    /// <see cref="HeadLength"/> and last <see cref="TailLength"/> characters around "...". A null text gives an empty
    /// string. Neither cut splits a surrogate pair: the head or the tail is one character shorter then.
    /// </summary>
    internal static string Quote(string? text)
    {
        if (text is null)
            return string.Empty;
        if (text.Length <= MaxQuotedLength)
            return text;
        int head = char.IsHighSurrogate(text[HeadLength - 1]) ? HeadLength - 1 : HeadLength;
        int tail = char.IsLowSurrogate(text[^TailLength]) ? TailLength - 1 : TailLength;
        return string.Concat(text.AsSpan(0, head), Ellipsis, text.AsSpan(text.Length - tail));
    }

    /// <summary>A group for a message: <c>group 2 ('TS4Head_lod1')</c>.</summary>
    /// <param name="number">The number of the group, counted from 1.</param>
    /// <param name="name">The name of the group.</param>
    internal static string Group(int number, string? name) =>
        $"group {number.ToString(CultureInfo.InvariantCulture)} ('{Quote(name)}')";
}
