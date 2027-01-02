// Source: legacy has no counterpart. TS4 MorphMaker (legacy_references/TS4MorphMaker/src) reports a bad value in a
// WinForms dialog with no bound on the text. Planned difference from legacy: a message quotes at most MaxQuotedLength
// characters of a text that comes from a file or a caller (a field, a group name, a rig bone name), so that a text
// of any length gives a message of a few hundred characters. A cut keeps the head and the tail of the text, so that
// names that differ only in their suffix (TS4Head_lod0, TS4Head_lod1) stay apart, and each message that names a group
// of a list or a rig bone also gives its number, so that two names that agree in the quoted part still give two
// messages.
// Planned difference from legacy: MorphMaker formats the numbers of its dialogs in the culture of the system. Every
// number in a message of this library is in the invariant culture, so that it has the same digits and signs on every
// system (with the current culture, sv-SE writes U+2212 for a minus sign and ar-SA can write other digits). A message
// with a value goes through InvariantText, except one sentence of TS4Tools.Wrappers that formats its numbers in the
// invariant culture itself; the remarks of MessageText give the three kinds of message.

namespace TS4Tools.Morphs.Meshes;

/// <summary>The one way the mesh code puts a text from a file or a caller, or a number, into an error message.</summary>
/// <remarks>
/// <para>The numbers in the messages of the library follow the rule in the remarks of <see cref="MeshFileException"/>.</para>
/// <para>A message of the library is one of three kinds. (1) An interpolated string that goes to a parameter of type
/// <see cref="InvariantText"/>: the error factories of the readers, writers, the import and the export take a message
/// only as that type, and <see cref="Format"/> and <see cref="ArgumentError"/> serve the other places. (2) A constant
/// text with no value, which an argument check throws as it is (a stream that cannot be read or written, a group with
/// no GEOM, a NUL char in an MS3D text). (3) The sentence of <c>GeomBlock.DescribeVertexIdState</c>
/// (TS4Tools.Wrappers), which <see cref="GeomVertexIds.AddIdNumbers"/> throws as it is; that method formats its numbers
/// with <c>string.Create</c> and the invariant culture. Besides these, a null argument gives the
/// <see cref="ArgumentNullException"/> of <c>ThrowIfNull</c>, whose message .NET writes with no number. A hole of a
/// string of the first kind takes only a text or an <see cref="IFormattable"/> value, which gets the invariant culture
/// (the remarks of <see cref="InvariantText"/> give the limit of that), and a message is built only where it is
/// thrown. A message of a factory with no number is still written as <c>$"..."</c>, so that a factory has one
/// parameter type and no plain <c>string</c> overload that a culture-dependent interpolation could reach. A test in the
/// test project reads the source of the library and refuses an interpolated string that does not go to such a
/// parameter.</para>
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

    /// <summary>The filter of <see cref="UseQuoteFilter"/> for the current run, or null.</summary>
    private static readonly AsyncLocal<Func<string, string>?> QuoteFilter = new();

    /// <summary>
    /// Sets a filter that <see cref="Quote"/> applies to each text before it cuts the text, for the code that runs in
    /// the current async flow until the result is disposed. The command-line tool sets its path redactor here: a
    /// redactor finds a folder only as a whole, so it must see a name from a file before the cut, which can leave a
    /// part of a path that no later step can hide. Without a filter, the library quotes a text as it is.
    /// </summary>
    /// <param name="filter">The filter. It gets the whole text and returns the text to quote.</param>
    /// <returns>An object that puts the filter back that was in use before.</returns>
    internal static IDisposable UseQuoteFilter(Func<string, string> filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var scope = new QuoteFilterScope(QuoteFilter.Value);
        QuoteFilter.Value = filter;
        return scope;
    }

    private sealed class QuoteFilterScope(Func<string, string>? before) : IDisposable
    {
        public void Dispose() => QuoteFilter.Value = before;
    }

    /// <summary>
    /// The text, or for a text of more than <see cref="MaxQuotedLength"/> characters its first
    /// <see cref="HeadLength"/> and last <see cref="TailLength"/> characters around "...". A null text gives an empty
    /// string. Neither cut splits a surrogate pair: the head or the tail is one character shorter then. A filter of
    /// <see cref="UseQuoteFilter"/> gets the text first.
    /// </summary>
    internal static string Quote(string? text)
    {
        if (text is null)
            return string.Empty;
        if (QuoteFilter.Value is { } filter)
            text = filter(text);
        if (text.Length <= MaxQuotedLength)
            return text;
        int head = char.IsHighSurrogate(text[HeadLength - 1]) ? HeadLength - 1 : HeadLength;
        int tail = char.IsLowSurrogate(text[^TailLength]) ? TailLength - 1 : TailLength;
        return string.Concat(text.AsSpan(0, head), Ellipsis, text.AsSpan(text.Length - tail));
    }

    /// <summary>A group for a message: <c>group 2 ('TS4Head_lod1')</c>.</summary>
    /// <param name="number">The number of the group, counted from 1.</param>
    /// <param name="name">The name of the group.</param>
    internal static string Group(int number, string? name) => Format($"group {number} ('{Quote(name)}')");

    /// <summary>A count with its noun: <c>1 joint</c>, <c>3 joints</c>.</summary>
    /// <param name="count">The count.</param>
    /// <param name="one">The noun for 1.</param>
    /// <param name="many">The noun for another count.</param>
    internal static string Count(long count, string one, string many) => Format($"{count} {(count == 1 ? one : many)}");

    /// <summary>The text of an interpolated string, with every value formatted in the invariant culture.</summary>
    /// <param name="text">The interpolated string.</param>
    internal static string Format(ref InvariantText text) => text.ToStringAndClear();

    /// <summary>An <see cref="ArgumentException"/> with a message formatted in the invariant culture.</summary>
    /// <param name="message">The message, an interpolated string.</param>
    /// <param name="paramName">The name of the parameter, or null.</param>
    internal static ArgumentException ArgumentError(ref InvariantText message, string? paramName) =>
        new(message.ToStringAndClear(), paramName);

    /// <summary>
    /// The position of the first char of the text that is half of a surrogate pair with no other half, which
    /// UTF-8 cannot store, or -1 when there is none. The OBJ writer, the exports and the MS3D text fields use it to
    /// refuse a name that UTF-8 would store as U+FFFD.
    /// </summary>
    internal static int LoneSurrogateIndex(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                i++;
            else if (char.IsSurrogate(value[i]))
                return i;
        }

        return -1;
    }
}

/// <summary>
/// An interpolated string handler that formats its values in the invariant culture. A parameter of this type
/// takes only an interpolated string (<c>$"..."</c>, also several joined with <c>+</c>), never a plain
/// <c>string</c>. A hole takes a <c>string</c>, a span of chars or an <see cref="IFormattable"/> value (a number, a
/// <c>char</c>, an enum), and the handler passes the invariant culture to that value. Any other value does not
/// compile, because its <c>ToString()</c> could format a number in the current culture. The type cannot see what an
/// <see cref="IFormattable"/> type of the library does with the provider: such a type must format its numbers in the
/// invariant culture itself.
/// </summary>
[InterpolatedStringHandler]
internal ref struct InvariantText
{
    private DefaultInterpolatedStringHandler _inner;

    /// <summary>Starts the text; the compiler calls it.</summary>
    /// <param name="literalLength">The number of literal characters.</param>
    /// <param name="formattedCount">The number of values.</param>
    public InvariantText(int literalLength, int formattedCount) =>
        _inner = new DefaultInterpolatedStringHandler(literalLength, formattedCount, CultureInfo.InvariantCulture);

    /// <summary>Appends literal text.</summary>
    /// <param name="value">The text.</param>
    public void AppendLiteral(string value) => _inner.AppendLiteral(value);

    /// <summary>Appends a value in the invariant culture.</summary>
    /// <typeparam name="T">The type of the value; only an <see cref="IFormattable"/> type gets the provider.</typeparam>
    /// <param name="value">The value.</param>
    public void AppendFormatted<T>(T value)
        where T : IFormattable => _inner.AppendFormatted(value);

    /// <summary>Appends a value with a format in the invariant culture.</summary>
    /// <typeparam name="T">The type of the value; only an <see cref="IFormattable"/> type gets the provider.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="format">The format, for example <c>X8</c>.</param>
    public void AppendFormatted<T>(T value, string? format)
        where T : IFormattable => _inner.AppendFormatted(value, format);

    /// <summary>Appends a text.</summary>
    /// <param name="value">The text.</param>
    public void AppendFormatted(string? value) => _inner.AppendFormatted(value);

    /// <summary>Appends a text.</summary>
    /// <param name="value">The text.</param>
    public void AppendFormatted(ReadOnlySpan<char> value) => _inner.AppendFormatted(value);

    /// <summary>The text, after which the handler is empty.</summary>
    public string ToStringAndClear() => _inner.ToStringAndClear();
}
