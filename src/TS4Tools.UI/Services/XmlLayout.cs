namespace TS4Tools.UI.Services;

/// <summary>
/// Pretty-prints XML for display and collapses text edited in that view back to the single-line form, changing
/// nothing but layout whitespace next to markup.
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe shows a text resource verbatim in a read-only RichTextBox
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl) and edits it in an external
/// text editor (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1167-1230); the s4pi TextResource only parses
/// its XML (legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs lines 107-126, Xml). Formatting
/// is a TS4Tools addition (issue #125).</para>
/// <para>The text is split into tokens (tags, comments, CDATA sections, processing instructions, the XML declaration,
/// a DOCTYPE, text), and every token is copied verbatim; the document is never re-serialised, so quoting, entity
/// references, attribute order and empty-element forms stay as written.</para>
/// <para><see cref="TryPrettyPrint(string, out string)"/> inserts a line break and indentation between two adjacent markup tokens
/// outside the root element or inside an element whose content is element-only (at least one child element, comment
/// or processing instruction, no other text, no CDATA, no <c>xml:space</c> attribute on it or an ancestor). It only
/// formats a document that has (1) no whitespace-only text between markup in those places (it is not laid out
/// already) and (2) no text with a leading or trailing whitespace run that contains a line break (so that
/// <see cref="TryCollapse(string, out string)"/> can treat every such run in edited text as layout), and whose formatted form differs
/// from it and stays within <see cref="MaxInputLength"/> and <see cref="MaxPrettyLength"/>.</para>
/// <para><see cref="TryCollapse(string, out string)"/> is for text edited in the pretty view. Outside <c>xml:space</c> subtrees, a
/// whitespace-only text node is removed when it contains a line break or lies outside the root element or in
/// element-only content (the indentation left when two lines of the pretty view are joined, which would otherwise
/// be stored and make the document read as laid out already), and a leading or trailing whitespace run of a text
/// node (next to a tag, comment, PI or CDATA section) is removed when it contains a line break. Other whitespace
/// without a line break, line breaks inside text and the whitespace at the very start or end of the document are
/// kept. Given (1) and (2), <c>collapse(pretty(x)) == x</c>; <see cref="TryPrettyPrint(string, out string)"/> also checks it.</para>
/// <para>Both refuse (return false) text that is not well-formed XML (checked with <see cref="XmlReader"/>, which
/// only reads), that the tokenizer does not fully understand, or that nests deeper than <see cref="MaxDepth"/>.
/// The overloads with an <see cref="XmlLayoutProblem"/> say why, so the editor can tell the user.</para>
/// </remarks>
public static class XmlLayout
{
    /// <summary>Deepest element nesting that is formatted.</summary>
    public const int MaxDepth = 256;

    /// <summary>Longest text that is pretty-printed (characters). The longest single-line XML seen in game and mod
    /// data is about 260,000 characters.</summary>
    public const int MaxInputLength = 2_000_000;

    /// <summary>Longest pretty-printed text that is produced (characters); a document whose pretty form would be
    /// longer is shown as stored. The longest pretty form seen in real data is under 1,000,000 characters.</summary>
    public const int MaxPrettyLength = 4_000_000;

    private const string Indent = "  ";

    private enum Kind
    {
        Text,
        StartTag,
        EmptyTag,
        EndTag,
        Comment,
        CData,
        ProcessingInstruction,
        Doctype,
    }

    /// <param name="Parent">Index of the start tag of the enclosing element, -1 outside the root.</param>
    /// <param name="Preserve">Whether the token is inside an element with (or below one with) <c>xml:space</c>.</param>
    private readonly record struct Token(Kind Kind, int Start, int Length, int Parent, bool Preserve);

    private sealed class Document(List<Token> tokens, bool[] layoutContainer, int[] depth)
    {
        public List<Token> Tokens { get; } = tokens;

        /// <summary>Per token index of a start tag: whether the element's content is element-only.</summary>
        public bool[] LayoutContainer { get; } = layoutContainer;

        /// <summary>Per token index of a start tag: the number of enclosing elements.</summary>
        public int[] Depth { get; } = depth;

        public bool IsLayoutContext(int parent) => parent < 0 || LayoutContainer[parent];

        /// <summary>Text before the first or after the last markup of the document, which is never changed.</summary>
        public bool IsDocumentEdge(int index) => index == 0 || index == Tokens.Count - 1;
    }

    /// <summary>
    /// Formats <paramref name="text"/> with one element per line, if it is well-formed XML in single-line form (see
    /// the remarks of <see cref="XmlLayout"/>).
    /// </summary>
    /// <returns>False when the document cannot be pretty-printed or its pretty form would equal it;
    /// <paramref name="pretty"/> is then <paramref name="text"/> unchanged.</returns>
    public static bool TryPrettyPrint(string text, out string pretty) => TryPrettyPrint(text, out pretty, out _);

    /// <inheritdoc cref="TryPrettyPrint(string, out string)"/>
    /// <param name="text">The text to format.</param>
    /// <param name="pretty">The formatted text, or <paramref name="text"/> when it is refused.</param>
    /// <param name="problem">Why the text is not pretty-printed; null when it is.</param>
    public static bool TryPrettyPrint(string text, out string pretty, [NotNullWhen(false)] out XmlLayoutProblem? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        pretty = text;
        if (text.Length > MaxInputLength)
        {
            problem = Problem(XmlLayoutRefusal.TooLong);
            return false;
        }
        if (Parse(text, validate: true, out problem) is not { } doc)
        {
            problem ??= Problem(XmlLayoutRefusal.Unsupported);
            return false;
        }

        var tokens = doc.Tokens;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Kind != Kind.Text || token.Preserve || doc.IsDocumentEdge(i)) continue;
            var span = text.AsSpan(token.Start, token.Length);
            // (1) already laid out, (2) text whose edge whitespace would read as layout after an edit.
            if (IsWhitespace(span))
            {
                if (!doc.IsLayoutContext(token.Parent)) continue;
                problem = Problem(XmlLayoutRefusal.AlreadyLaidOut);
                return false;
            }
            if (HasLineBreakAtEdge(span))
            {
                problem = Problem(XmlLayoutRefusal.LineBreakAtTextEdge);
                return false;
            }
        }

        // Size the result first, so an oversized pretty form is refused without being built.
        long length = text.Length;
        var insertions = 0;
        for (var i = 1; i < tokens.Count; i++)
        {
            if (InsertionLevel(doc, i) is { } level)
            {
                length += 1 + (long)level * Indent.Length;
                insertions++;
                if (length > MaxPrettyLength)
                {
                    problem = Problem(XmlLayoutRefusal.PrettyTooLong);
                    return false;
                }
            }
        }
        if (insertions == 0)
        {
            problem = Problem(XmlLayoutRefusal.NothingToIndent);
            return false;
        }

        var sb = new StringBuilder((int)length);
        for (var i = 0; i < tokens.Count; i++)
        {
            if (i > 0 && InsertionLevel(doc, i) is { } level)
            {
                sb.Append('\n');
                for (var l = 0; l < level; l++) sb.Append(Indent);
            }
            var token = tokens[i];
            sb.Append(text, token.Start, token.Length);
        }

        var result = sb.ToString();
        // The round trip holds by construction; check it anyway rather than ever show a view that would not
        // collapse back to the stored text. Inserting whitespace between markup keeps the text well-formed, so the
        // check need not read it with XmlReader again.
        if (!string.Equals(Collapse(result, validate: false, out _), text, StringComparison.Ordinal))
        {
            problem = Problem(XmlLayoutRefusal.NotReversible);
            return false;
        }

        pretty = result;
        return true;
    }

    /// <summary>
    /// The indentation level of the line break inserted before token <paramref name="index"/>, or null for none.
    /// </summary>
    private static int? InsertionLevel(Document doc, int index)
    {
        var tokens = doc.Tokens;
        var token = tokens[index];
        var previous = tokens[index - 1];
        if (token.Kind == Kind.Text || previous.Kind == Kind.Text) return null;
        var container = previous.Kind == Kind.StartTag ? index - 1 : previous.Parent;
        if (!doc.IsLayoutContext(container)) return null;
        // A closing tag lines up with its start tag; anything else is one level deeper.
        return container < 0 ? 0
            : token.Kind == Kind.EndTag ? doc.Depth[container]
            : doc.Depth[container] + 1;
    }

    /// <summary>
    /// Removes the layout whitespace from text edited in the pretty view (see the remarks of <see cref="XmlLayout"/>).
    /// </summary>
    /// <returns>False when the text is not well-formed XML or nests too deeply; <paramref name="collapsed"/> is then
    /// <paramref name="text"/> unchanged.</returns>
    public static bool TryCollapse(string text, out string collapsed) => TryCollapse(text, out collapsed, out _);

    /// <inheritdoc cref="TryCollapse(string, out string)"/>
    /// <param name="text">The text edited in the pretty view.</param>
    /// <param name="collapsed">The collapsed text, or <paramref name="text"/> when it is refused.</param>
    /// <param name="problem">Why the text cannot be collapsed; null when it can.</param>
    public static bool TryCollapse(string text, out string collapsed, [NotNullWhen(false)] out XmlLayoutProblem? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = Collapse(text, validate: true, out problem);
        collapsed = result ?? text;
        return result != null;
    }

    /// <summary>
    /// Whether <see cref="TryCollapse(string, out string)"/> would accept <paramref name="text"/>, without building
    /// the collapsed text: the check the editor runs while the pretty view is being edited.
    /// </summary>
    /// <param name="text">The text edited in the pretty view.</param>
    /// <param name="problem">Why the text cannot be collapsed; null when it can.</param>
    public static bool CanCollapse(string text, [NotNullWhen(false)] out XmlLayoutProblem? problem)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Parse(text, validate: true, out problem) != null;
    }

    private static string? Collapse(string text, bool validate, out XmlLayoutProblem? problem)
    {
        if (Parse(text, validate, out problem) is not { } doc) return null;

        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < doc.Tokens.Count; i++)
        {
            var token = doc.Tokens[i];
            var span = text.AsSpan(token.Start, token.Length);
            if (token.Kind == Kind.Text && !token.Preserve && !doc.IsDocumentEdge(i))
            {
                if (IsWhitespace(span))
                {
                    // Layout, or what is left of it after two lines of the pretty view were joined.
                    if (HasLineBreak(span) || doc.IsLayoutContext(token.Parent)) continue;
                }
                else
                {
                    var lead = span.Length - span.TrimStart(" \t\r\n").Length;
                    if (HasLineBreak(span[..lead])) span = span[lead..];
                    var trail = span.Length - span.TrimEnd(" \t\r\n").Length;
                    if (HasLineBreak(span[^trail..])) span = span[..^trail];
                }
            }
            sb.Append(span);
        }
        return sb.ToString();
    }

    private static bool HasLineBreak(ReadOnlySpan<char> span) => span.IndexOfAny('\r', '\n') >= 0;

    /// <summary>Whether a leading or trailing whitespace run of text contains a line break.</summary>
    private static bool HasLineBreakAtEdge(ReadOnlySpan<char> span)
    {
        var lead = span.Length - span.TrimStart(" \t\r\n").Length;
        var trail = span.Length - span.TrimEnd(" \t\r\n").Length;
        return HasLineBreak(span[..lead]) || HasLineBreak(span[^trail..]);
    }

    private static bool IsWhitespace(ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (c is not (' ' or '\t' or '\r' or '\n')) return false;
        }
        return true;
    }

    /// <summary>The parser's message for the first well-formedness error in <paramref name="text"/>; null if none.</summary>
    private static string? WellFormedError(string text)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreComments = false,
            IgnoreProcessingInstructions = false,
            IgnoreWhitespace = false,
            CheckCharacters = true,
            MaxCharactersFromEntities = 1024,
        };
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings);
            while (reader.Read())
            {
            }
            return null;
        }
        catch (XmlException ex)
        {
            return ErrorText.Of(ex);
        }
    }

    private static XmlLayoutProblem Problem(XmlLayoutRefusal reason, string? detail = null) => new(reason, reason switch
    {
        XmlLayoutRefusal.TooLong =>
            string.Create(CultureInfo.CurrentCulture, $"the text is longer than {MaxInputLength:N0} characters"),
        XmlLayoutRefusal.NotWellFormed => $"the XML is not well-formed ({detail?.TrimEnd('.')})",
        XmlLayoutRefusal.TooDeep =>
            string.Create(CultureInfo.CurrentCulture, $"elements are nested more than {MaxDepth:N0} deep"),
        XmlLayoutRefusal.AlreadyLaidOut => "it already has whitespace between elements",
        XmlLayoutRefusal.LineBreakAtTextEdge => "a text value starts or ends with a line break",
        XmlLayoutRefusal.NothingToIndent => "it has nothing to indent",
        XmlLayoutRefusal.PrettyTooLong =>
            string.Create(CultureInfo.CurrentCulture, $"the indented text would be longer than {MaxPrettyLength:N0} characters"),
        XmlLayoutRefusal.NotReversible => "the indented text would not collapse back to the stored text",
        _ => "it uses markup the formatter does not handle",
    });

    /// <summary>Splits <paramref name="text"/> into tokens and classifies its elements; null if it cannot.</summary>
    /// <param name="text">The text to split.</param>
    /// <param name="validate">Whether to check well-formedness first (not needed for text this class produced).</param>
    /// <param name="problem">Why the text is refused; null when a document is returned.</param>
    private static Document? Parse(string text, bool validate, out XmlLayoutProblem? problem)
    {
        if (validate && WellFormedError(text) is { } error)
        {
            problem = Problem(XmlLayoutRefusal.NotWellFormed, error);
            return null;
        }
        // Every other early return is markup the tokenizer does not understand, except the depth limit.
        problem = Problem(XmlLayoutRefusal.Unsupported);

        var tokens = new List<Token>();
        // Per open element: start-tag index, whether xml:space applies, has a markup child, has other content.
        var stack = new List<(int Start, bool Preserve, bool HasMarkupChild, bool HasOtherContent)>();
        var layoutContainer = new Dictionary<int, bool>();
        var depth = new Dictionary<int, int>();

        var i = 0;
        while (i < text.Length)
        {
            var parent = stack.Count > 0 ? stack[^1].Start : -1;
            var inPreserve = stack.Count > 0 && stack[^1].Preserve;
            int end;
            Kind kind;
            if (text[i] != '<')
            {
                end = text.IndexOf('<', i);
                if (end < 0) end = text.Length;
                kind = Kind.Text;
            }
            else if (string.CompareOrdinal(text, i, "<!--", 0, 4) == 0)
            {
                end = EndAfter(text, i + 4, "-->");
                kind = Kind.Comment;
            }
            else if (string.CompareOrdinal(text, i, "<![CDATA[", 0, 9) == 0)
            {
                end = EndAfter(text, i + 9, "]]>");
                kind = Kind.CData;
            }
            else if (string.CompareOrdinal(text, i, "<!DOCTYPE", 0, 9) == 0)
            {
                end = DoctypeEnd(text, i + 9);
                kind = Kind.Doctype;
            }
            else if (string.CompareOrdinal(text, i, "<?", 0, 2) == 0)
            {
                end = EndAfter(text, i + 2, "?>");
                kind = Kind.ProcessingInstruction;
            }
            else if (string.CompareOrdinal(text, i, "</", 0, 2) == 0)
            {
                end = text.IndexOf('>', i + 2);
                if (end < 0) return null;
                end++;
                kind = Kind.EndTag;
            }
            else if (i + 1 < text.Length && IsNameStart(text[i + 1]))
            {
                end = TagEnd(text, i + 1);
                if (end < 0) return null;
                kind = text[end - 2] == '/' ? Kind.EmptyTag : Kind.StartTag;
            }
            else
            {
                return null;
            }
            if (end < 0) return null;

            var length = end - i;
            switch (kind)
            {
                case Kind.StartTag:
                case Kind.EmptyTag:
                {
                    MarkChild(stack, markup: true);
                    var index = tokens.Count;
                    tokens.Add(new Token(kind, i, length, parent, inPreserve));
                    if (kind == Kind.StartTag)
                    {
                        if (stack.Count >= MaxDepth)
                        {
                            problem = Problem(XmlLayoutRefusal.TooDeep);
                            return null;
                        }
                        var preserve = (stack.Count > 0 && stack[^1].Preserve)
                            || text.AsSpan(i, length).Contains("xml:space", StringComparison.Ordinal);
                        depth[index] = stack.Count;
                        stack.Add((index, preserve, false, false));
                    }
                    break;
                }
                case Kind.EndTag:
                {
                    if (stack.Count == 0) return null;
                    var open = stack[^1];
                    if (!NameOf(text, tokens[open.Start].Start + 1).SequenceEqual(NameOf(text, i + 2))) return null;
                    stack.RemoveAt(stack.Count - 1);
                    layoutContainer[open.Start] = open.HasMarkupChild && !open.HasOtherContent && !open.Preserve;
                    tokens.Add(new Token(kind, i, length, tokens[open.Start].Parent, tokens[open.Start].Preserve));
                    break;
                }
                case Kind.Comment:
                case Kind.ProcessingInstruction:
                    MarkChild(stack, markup: true);
                    tokens.Add(new Token(kind, i, length, parent, inPreserve));
                    break;
                case Kind.Doctype:
                    if (stack.Count > 0) return null;
                    tokens.Add(new Token(kind, i, length, parent, inPreserve));
                    break;
                case Kind.CData:
                    MarkChild(stack, markup: false);
                    tokens.Add(new Token(kind, i, length, parent, inPreserve));
                    break;
                default:
                    if (!IsWhitespace(text.AsSpan(i, length))) MarkChild(stack, markup: false);
                    tokens.Add(new Token(kind, i, length, parent, inPreserve));
                    break;
            }
            i = end;
        }

        if (stack.Count != 0) return null;

        var containers = new bool[tokens.Count];
        var depths = new int[tokens.Count];
        foreach (var (index, value) in layoutContainer) containers[index] = value;
        foreach (var (index, value) in depth) depths[index] = value;
        problem = null;
        return new Document(tokens, containers, depths);
    }

    private static void MarkChild(List<(int Start, bool Preserve, bool HasMarkupChild, bool HasOtherContent)> stack, bool markup)
    {
        if (stack.Count == 0) return;
        var top = stack[^1];
        stack[^1] = markup ? top with { HasMarkupChild = true } : top with { HasOtherContent = true };
    }

    /// <summary>The index after <paramref name="terminator"/>, searching from <paramref name="from"/>; -1 if absent.</summary>
    private static int EndAfter(string text, int from, string terminator)
    {
        var at = text.IndexOf(terminator, from, StringComparison.Ordinal);
        return at < 0 ? -1 : at + terminator.Length;
    }

    /// <summary>The index after the '&gt;' that ends a start tag, skipping quoted attribute values; -1 if absent.</summary>
    private static int TagEnd(string text, int from)
    {
        var quote = '\0';
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '>')
            {
                return i + 1;
            }
            else if (c == '<')
            {
                return -1;
            }
        }
        return -1;
    }

    /// <summary>The index after a DOCTYPE, skipping quoted literals, comments and the internal subset; -1 if absent.</summary>
    private static int DoctypeEnd(string text, int from)
    {
        var quote = '\0';
        var bracket = 0;
        for (var i = from; i < text.Length; i++)
        {
            var c = text[i];
            if (quote != '\0')
            {
                if (c == quote) quote = '\0';
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (c == '<' && string.CompareOrdinal(text, i, "<!--", 0, 4) == 0)
            {
                var end = EndAfter(text, i + 4, "-->");
                if (end < 0) return -1;
                i = end - 1;
            }
            else if (c == '[')
            {
                bracket++;
            }
            else if (c == ']')
            {
                bracket--;
            }
            else if (c == '>' && bracket == 0)
            {
                return i + 1;
            }
        }
        return -1;
    }

    private static bool IsNameStart(char c) => char.IsLetter(c) || c is '_' or ':' || c > 0x7F;

    private static ReadOnlySpan<char> NameOf(string text, int from)
    {
        var end = from;
        while (end < text.Length && text[end] is not (' ' or '\t' or '\r' or '\n' or '/' or '>')) end++;
        return text.AsSpan(from, end - from);
    }
}

/// <summary>Why <see cref="XmlLayout"/> refused a text.</summary>
public enum XmlLayoutRefusal
{
    /// <summary>The text is longer than <see cref="XmlLayout.MaxInputLength"/>.</summary>
    TooLong,

    /// <summary>The text is not well-formed XML.</summary>
    NotWellFormed,

    /// <summary>The text is well-formed, but has markup the tokenizer does not understand.</summary>
    Unsupported,

    /// <summary>Elements nest deeper than <see cref="XmlLayout.MaxDepth"/>.</summary>
    TooDeep,

    /// <summary>There is whitespace between markup already, so the text is laid out as stored.</summary>
    AlreadyLaidOut,

    /// <summary>A text value starts or ends with a line break, which an edit could not be told apart from layout.</summary>
    LineBreakAtTextEdge,

    /// <summary>The pretty form would equal the text.</summary>
    NothingToIndent,

    /// <summary>The pretty form would be longer than <see cref="XmlLayout.MaxPrettyLength"/>.</summary>
    PrettyTooLong,

    /// <summary>The pretty form would not collapse back to the text.</summary>
    NotReversible,
}

/// <summary>Why <see cref="XmlLayout"/> refused a text, with a message for the user.</summary>
/// <param name="Reason">The kind of refusal.</param>
/// <param name="Message">A clause that completes "not pretty-printed because ...", without a full stop.</param>
public sealed record XmlLayoutProblem(XmlLayoutRefusal Reason, string Message);
