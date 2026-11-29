namespace TS4Tools.UI.Services;

/// <summary>
/// Pretty-prints XML for display and collapses it back to its single-line form, changing nothing but layout
/// whitespace between markup.
/// </summary>
/// <remarks>
/// <para>No legacy counterpart: s4pe shows a text resource verbatim in a read-only RichTextBox
/// (legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 474-534, TextControl) and edits it in an external
/// text editor (legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1167-1230); the s4pi TextResource only parses
/// its XML (legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs lines 107-126, Xml). Formatting
/// is a TS4Tools addition (issue #125).</para>
/// <para>The text is split into tokens (tags, comments, CDATA sections, processing instructions, the XML declaration,
/// a DOCTYPE, text), and every token is copied verbatim; the document is never re-serialised, so quoting, entity
/// references, attribute order and empty-element forms stay as written. Layout whitespace is a whitespace-only text
/// token between two markup tokens either outside the root element or inside an element whose content is
/// element-only: it has at least one child element, comment or processing instruction, no other text and no CDATA,
/// and neither it nor an ancestor has an <c>xml:space</c> attribute. <see cref="TryCollapse"/> removes exactly the
/// layout whitespace; <see cref="TryPrettyPrint"/> inserts a line break and indentation into exactly those gaps,
/// and only for a document that has no layout whitespace yet, so <c>collapse(pretty(x)) == x</c>. Text content,
/// mixed content and whitespace at the very start or end of the document are never touched.</para>
/// <para>Both refuse (return false) text that is not well-formed XML (checked with <see cref="XmlReader"/>, which
/// only reads), that the tokenizer does not fully understand, or that nests deeper than <see cref="MaxDepth"/>.</para>
/// </remarks>
public static class XmlLayout
{
    /// <summary>Deepest element nesting that is formatted.</summary>
    public const int MaxDepth = 256;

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
    private readonly record struct Token(Kind Kind, int Start, int Length, int Parent);

    private sealed class Document(List<Token> tokens, bool[] layoutContainer, int[] depth)
    {
        public List<Token> Tokens { get; } = tokens;

        /// <summary>Per token index of a start tag: whether the element's content is element-only.</summary>
        public bool[] LayoutContainer { get; } = layoutContainer;

        /// <summary>Per token index of a start tag: the number of enclosing elements.</summary>
        public int[] Depth { get; } = depth;

        public bool IsLayoutContext(int parent) => parent < 0 || LayoutContainer[parent];
    }

    /// <summary>
    /// Formats <paramref name="text"/> with one element per line, if it is well-formed XML in single-line form.
    /// </summary>
    /// <returns>False when the document is not well-formed, already has layout whitespace, or nests too deeply;
    /// <paramref name="pretty"/> is then <paramref name="text"/> unchanged.</returns>
    public static bool TryPrettyPrint(string text, out string pretty)
    {
        ArgumentNullException.ThrowIfNull(text);
        pretty = text;
        if (Parse(text) is not { } doc) return false;

        var tokens = doc.Tokens;
        for (var i = 0; i < tokens.Count; i++)
        {
            if (IsLayoutWhitespace(doc, text, i)) return false;
        }

        var sb = new StringBuilder(text.Length + text.Length / 4);
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (i > 0 && token.Kind != Kind.Text && tokens[i - 1].Kind != Kind.Text)
            {
                var previous = tokens[i - 1];
                var container = previous.Kind == Kind.StartTag ? i - 1 : previous.Parent;
                if (doc.IsLayoutContext(container))
                {
                    // A closing tag lines up with its start tag; anything else is one level deeper.
                    var level = container < 0 ? 0
                        : token.Kind == Kind.EndTag && token.Parent == tokens[container].Parent ? doc.Depth[container]
                        : doc.Depth[container] + 1;
                    sb.Append('\n');
                    for (var l = 0; l < level; l++) sb.Append(Indent);
                }
            }
            sb.Append(text, token.Start, token.Length);
        }

        var result = sb.ToString();
        // The round trip holds by construction; check it anyway rather than ever show a view that would not
        // collapse back to the stored text.
        if (!TryCollapse(result, out var collapsed) || !string.Equals(collapsed, text, StringComparison.Ordinal))
            return false;

        pretty = result;
        return true;
    }

    /// <summary>
    /// Removes the layout whitespace from <paramref name="text"/> (see the remarks of <see cref="XmlLayout"/>).
    /// </summary>
    /// <returns>False when the text is not well-formed XML or nests too deeply; <paramref name="collapsed"/> is then
    /// <paramref name="text"/> unchanged.</returns>
    public static bool TryCollapse(string text, out string collapsed)
    {
        ArgumentNullException.ThrowIfNull(text);
        collapsed = text;
        if (Parse(text) is not { } doc) return false;

        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < doc.Tokens.Count; i++)
        {
            if (IsLayoutWhitespace(doc, text, i)) continue;
            var token = doc.Tokens[i];
            sb.Append(text, token.Start, token.Length);
        }
        collapsed = sb.ToString();
        return true;
    }

    /// <summary>Whether <paramref name="text"/> is well-formed XML without layout whitespace (its single-line form).</summary>
    public static bool IsCollapsed(string text) =>
        TryCollapse(text, out var collapsed) && string.Equals(collapsed, text, StringComparison.Ordinal);

    private static bool IsLayoutWhitespace(Document doc, string text, int index)
    {
        var tokens = doc.Tokens;
        var token = tokens[index];
        if (token.Kind != Kind.Text || index == 0 || index == tokens.Count - 1) return false;
        if (!doc.IsLayoutContext(token.Parent)) return false;
        return IsWhitespace(text.AsSpan(token.Start, token.Length));
    }

    private static bool IsWhitespace(ReadOnlySpan<char> span)
    {
        foreach (var c in span)
        {
            if (c is not (' ' or '\t' or '\r' or '\n')) return false;
        }
        return true;
    }

    private static bool IsWellFormed(string text)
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
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>Splits <paramref name="text"/> into tokens and classifies its elements; null if it cannot.</summary>
    private static Document? Parse(string text)
    {
        if (!IsWellFormed(text)) return null;

        var tokens = new List<Token>();
        // Per open element: start-tag index, whether xml:space applies, has a markup child, has other content.
        var stack = new List<(int Start, bool Preserve, bool HasMarkupChild, bool HasOtherContent)>();
        var layoutContainer = new Dictionary<int, bool>();
        var depth = new Dictionary<int, int>();

        var i = 0;
        while (i < text.Length)
        {
            var parent = stack.Count > 0 ? stack[^1].Start : -1;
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
                    tokens.Add(new Token(kind, i, length, parent));
                    if (kind == Kind.StartTag)
                    {
                        if (stack.Count >= MaxDepth) return null;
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
                    tokens.Add(new Token(kind, i, length, tokens[open.Start].Parent));
                    break;
                }
                case Kind.Comment:
                case Kind.ProcessingInstruction:
                    MarkChild(stack, markup: true);
                    tokens.Add(new Token(kind, i, length, parent));
                    break;
                case Kind.Doctype:
                    if (stack.Count > 0) return null;
                    tokens.Add(new Token(kind, i, length, parent));
                    break;
                case Kind.CData:
                    MarkChild(stack, markup: false);
                    tokens.Add(new Token(kind, i, length, parent));
                    break;
                default:
                    if (!IsWhitespace(text.AsSpan(i, length))) MarkChild(stack, markup: false);
                    tokens.Add(new Token(kind, i, length, parent));
                    break;
            }
            i = end;
        }

        if (stack.Count != 0) return null;

        var containers = new bool[tokens.Count];
        var depths = new int[tokens.Count];
        foreach (var (index, value) in layoutContainer) containers[index] = value;
        foreach (var (index, value) in depth) depths[index] = value;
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
