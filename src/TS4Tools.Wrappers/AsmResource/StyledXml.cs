// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs lines 46-77
// Legacy has no counterpart for this file. Legacy shows an XML resource as text (TextResource keeps the stream and
// decodes it on demand) and has no XML model. This file keeps the legacy rule that bytes which the user did not
// change are written back as they were read, and applies it to each node of the XML tree.

namespace TS4Tools.Wrappers;

/// <summary>
/// An XML resource as an <see cref="XDocument"/> that is written back in the style it was read in.
/// </summary>
/// <remarks>
/// <para>
/// The game's XML resources (tuning, animation state machines) come in more than one style: with or without a byte
/// order mark, CRLF or LF line ends, <c>&lt;X/&gt;</c> or <c>&lt;X /&gt;</c>, and different XML declarations. A plain
/// <see cref="XDocument.Save(Stream)"/> rewrites all of that, so a small edit gives a large difference.
/// </para>
/// <para>
/// This class records the source text of each node. <see cref="ToBytes"/> writes the recorded text for each node
/// that was not changed, and new text only for a changed or added node. A document with no change is written as the
/// bytes that were read.
/// </para>
/// </remarks>
public sealed class StyledXml
{
    /// <summary>The largest XML resource that <see cref="Parse"/> accepts, in bytes.</summary>
    public const int MaxLength = 64 * 1024 * 1024;

    /// <summary>The deepest element nesting that <see cref="Parse"/> accepts.</summary>
    public const int MaxDepth = 256;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly byte[] _original;
    private readonly bool _hasBom;
    private readonly string _prefix;
    private readonly string _suffix;
    private readonly string _newLine;
    private readonly bool _spaceBeforeSlash;
    private bool _modified;

    private StyledXml(XDocument document, byte[] original, bool hasBom, string prefix, string suffix, string newLine,
        bool spaceBeforeSlash)
    {
        Document = document;
        _original = original;
        _hasBom = hasBom;
        _prefix = prefix;
        _suffix = suffix;
        _newLine = newLine;
        _spaceBeforeSlash = spaceBeforeSlash;
    }

    /// <summary>The parsed document. Change it with the LINQ to XML API.</summary>
    public XDocument Document { get; }

    /// <summary>The root element.</summary>
    public XElement Root => Document.Root!;

    /// <summary>True when the document was changed after <see cref="Parse"/>.</summary>
    public bool IsModified => _modified;

    /// <summary>
    /// True when the writer reproduces the source text of the unchanged document. When false, a changed document is
    /// still written as correct XML, but parts that were not changed can differ in style from the source.
    /// </summary>
    public bool IsExact { get; private set; }

    /// <summary>Parses an XML resource.</summary>
    /// <param name="data">The resource bytes: UTF-8, with or without a byte order mark.</param>
    /// <exception cref="ResourceFormatException">
    /// The data is too large, is not UTF-8, is not well-formed XML, has a document type declaration or nests deeper
    /// than <see cref="MaxDepth"/>.
    /// </exception>
    public static StyledXml Parse(ReadOnlyMemory<byte> data)
    {
        if (data.Length > MaxLength)
            throw new ResourceFormatException($"XML resource is too large: {data.Length} bytes (limit {MaxLength})");
        var bytes = data.ToArray();
        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF)))
            throw new ResourceFormatException("XML resource is UTF-16; only UTF-8 is supported");
        bool hasBom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

        string text;
        try
        {
            text = StrictUtf8.GetString(bytes, hasBom ? 3 : 0, bytes.Length - (hasBom ? 3 : 0));
        }
        catch (DecoderFallbackException ex)
        {
            throw new ResourceFormatException("XML resource is not valid UTF-8", ex);
        }

        XDocument document;
        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreWhitespace = false,
            };
            using var reader = XmlReader.Create(new StringReader(text), settings);
            document = XDocument.Load(reader, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
        }
        catch (XmlException ex)
        {
            throw new ResourceFormatException(
                string.Create(CultureInfo.InvariantCulture, $"not well-formed XML (line {ex.LineNumber}, column {ex.LinePosition}): {ex.Message}"), ex);
        }
        if (document.Root is null)
            throw new ResourceFormatException("XML resource has no root element");

        var tokens = Tokenize(text);
        int first = tokens.FindIndex(t => t.Kind == TokenKind.StartTag);
        if (first < 0)
            throw new ResourceFormatException("XML resource has no root element");
        int last = RootEndToken(tokens, first);
        int rootStart = tokens[first].Start;
        int rootEnd = tokens[last].End;

        int spaced = 0, tight = 0;
        for (int i = first; i <= last; i++)
        {
            var t = tokens[i];
            if (t.Kind == TokenKind.StartTag && t.SelfClosing)
            {
                if (text[t.End - 3] is ' ' or '\t' or '\r' or '\n') spaced++;
                else tight++;
            }
        }

        var result = new StyledXml(document, bytes, hasBom, text[..rootStart], text[rootEnd..],
            text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n", spaced > tight);
        result.Annotate(text, tokens, first, last);
        result.IsExact = string.Equals(result.Serialize(), text, StringComparison.Ordinal);
        document.Changed += result.OnChanged;
        return result;
    }

    /// <summary>The line and column of a node in the source text (1-based), or (0, 0) for a node added later.</summary>
    public static (int Line, int Column) PositionOf(XObject node)
    {
        ArgumentNullException.ThrowIfNull(node);
        IXmlLineInfo info = node;
        return info.HasLineInfo() ? (info.LineNumber, info.LinePosition) : (0, 0);
    }

    /// <summary>
    /// The resource bytes. An unchanged document gives the bytes that were parsed. A changed document keeps the byte
    /// order mark, the text before and after the root, and the source text of each unchanged node.
    /// </summary>
    public byte[] ToBytes()
    {
        if (!_modified)
            return (byte[])_original.Clone();
        string text = Serialize();
        int offset = _hasBom ? 3 : 0;
        var bytes = new byte[offset + StrictUtf8.GetByteCount(text)];
        if (_hasBom)
        {
            bytes[0] = 0xEF;
            bytes[1] = 0xBB;
            bytes[2] = 0xBF;
        }
        StrictUtf8.GetBytes(text, 0, text.Length, bytes, offset);
        return bytes;
    }

    /// <summary>The white space that follows a line end in the source: <c>"\r\n"</c> or <c>"\n"</c>.</summary>
    public string NewLine => _newLine;

    private void OnChanged(object? sender, XObjectChangeEventArgs e) => _modified = true;

    private string Serialize()
    {
        var sb = new StringBuilder(_original.Length + 64);
        sb.Append(_prefix);
        WriteElement(sb, Root);
        sb.Append(_suffix);
        return sb.ToString();
    }

    // ---- writer ----

    private sealed record Source(string Raw, string Snapshot);

    private void WriteElement(StringBuilder sb, XElement element)
    {
        var source = element.Annotation<Source>();
        bool rawSelfClosing = source is not null && source.Raw.EndsWith("/>", StringComparison.Ordinal);
        if (source is not null && rawSelfClosing == element.IsEmpty
            && string.Equals(source.Snapshot, Signature(element), StringComparison.Ordinal))
        {
            sb.Append(source.Raw);
        }
        else if (source is not null && rawSelfClosing == element.IsEmpty && TryPatchStartTag(source, element) is { } patched)
        {
            sb.Append(patched);
        }
        else
        {
            sb.Append('<').Append(QualifiedName(element, element.Name));
            foreach (var attribute in element.Attributes())
            {
                sb.Append(' ').Append(AttributeName(element, attribute)).Append("=\"");
                AppendEscaped(sb, attribute.Value, attribute: true);
                sb.Append('"');
            }
            if (element.IsEmpty)
            {
                bool space = source is not null && rawSelfClosing
                    ? source.Raw.Length >= 3 && char.IsWhiteSpace(source.Raw[^3])
                    : _spaceBeforeSlash;
                sb.Append(space ? " />" : "/>");
            }
            else
            {
                sb.Append('>');
            }
        }

        if (element.IsEmpty)
            return;
        foreach (var node in element.Nodes())
            WriteNode(sb, node);
        sb.Append("</").Append(QualifiedName(element, element.Name)).Append('>');
    }

    private void WriteNode(StringBuilder sb, XNode node)
    {
        if (node is XElement element)
        {
            WriteElement(sb, element);
            return;
        }

        var source = node.Annotation<Source>();
        switch (node)
        {
            case XCData cdata:
                if (source is not null && source.Snapshot == cdata.Value) sb.Append(source.Raw);
                else sb.Append("<![CDATA[").Append(WithNewLines(cdata.Value)).Append("]]>");
                break;
            case XText text:
                if (source is not null && source.Snapshot == text.Value) sb.Append(source.Raw);
                else AppendEscaped(sb, text.Value, attribute: false);
                break;
            case XComment comment:
                if (source is not null && source.Snapshot == comment.Value) sb.Append(source.Raw);
                else sb.Append("<!--").Append(WithNewLines(comment.Value)).Append("-->");
                break;
            case XProcessingInstruction pi:
                if (source is not null && source.Snapshot == pi.Target + " " + pi.Data) sb.Append(source.Raw);
                else sb.Append("<?").Append(pi.Target).Append(pi.Data.Length > 0 ? " " : "").Append(pi.Data).Append("?>");
                break;
            default:
                throw new InvalidOperationException($"XML node type {node.NodeType} cannot be written here");
        }
    }

    /// <summary>
    /// The source start tag with new attribute values, when the element has the same name and the same attributes in
    /// the same order as in the source. All other characters of the tag (spaces, quotes, values that did not change)
    /// stay as they were. Null when the names changed: then the tag is written new.
    /// </summary>
    private string? TryPatchStartTag(Source source, XElement element)
    {
        var old = source.Snapshot.Split('\0');
        var attributes = element.Attributes().ToList();
        if (old[0] != element.Name.ToString() || old.Length - 1 != attributes.Count)
            return null;

        string raw = source.Raw;
        var sb = new StringBuilder(raw.Length + 16);
        int pos = 1;
        while (pos < raw.Length && !char.IsWhiteSpace(raw[pos]) && raw[pos] is not ('/' or '>'))
            pos++;
        sb.Append(raw, 0, pos);
        for (int i = 0; i < attributes.Count; i++)
        {
            string name = attributes[i].Name.ToString();
            if (!old[i + 1].StartsWith(name + "=", StringComparison.Ordinal))
                return null;
            int eq = raw.IndexOf('=', pos);
            if (eq < 0)
                return null;
            int open = eq + 1;
            while (open < raw.Length && char.IsWhiteSpace(raw[open]))
                open++;
            if (open >= raw.Length || raw[open] is not ('"' or '\''))
                return null;
            char quote = raw[open];
            int close = raw.IndexOf(quote, open + 1);
            if (close < 0)
                return null;
            sb.Append(raw, pos, open + 1 - pos);
            if (old[i + 1].AsSpan(name.Length + 1).SequenceEqual(attributes[i].Value))
            {
                sb.Append(raw, open + 1, close - open - 1);
            }
            else
            {
                int before = sb.Length;
                AppendEscaped(sb, attributes[i].Value, attribute: true);
                if (quote == '\'')
                    sb.Replace("&quot;", "\"", before, sb.Length - before).Replace("'", "&apos;", before, sb.Length - before);
            }
            sb.Append(quote);
            pos = close + 1;
        }
        sb.Append(raw, pos, raw.Length - pos);
        return sb.ToString();
    }

    private string WithNewLines(string value) =>
        _newLine == "\n" ? value : value.Replace("\n", _newLine, StringComparison.Ordinal);

    private void AppendEscaped(StringBuilder sb, string value, bool attribute)
    {
        foreach (char c in value)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>' when !attribute: sb.Append("&gt;"); break;
                case '"' when attribute: sb.Append("&quot;"); break;
                case '\n' when attribute: sb.Append("&#xA;"); break;
                case '\r': sb.Append("&#xD;"); break;
                case '\t' when attribute: sb.Append("&#x9;"); break;
                case '\n': sb.Append(_newLine); break;
                default: sb.Append(c); break;
            }
        }
    }

    private static string QualifiedName(XElement scope, XName name)
    {
        if (name.Namespace == XNamespace.None)
            return name.LocalName;
        string? prefix = scope.GetPrefixOfNamespace(name.Namespace);
        return string.IsNullOrEmpty(prefix) ? name.LocalName : prefix + ":" + name.LocalName;
    }

    private static string AttributeName(XElement scope, XAttribute attribute)
    {
        if (attribute.IsNamespaceDeclaration)
            return attribute.Name.Namespace == XNamespace.None ? "xmlns" : "xmlns:" + attribute.Name.LocalName;
        if (attribute.Name.Namespace == XNamespace.Xml)
            return "xml:" + attribute.Name.LocalName;
        return QualifiedName(scope, attribute.Name);
    }

    /// <summary>The name and the attributes of an element as one string, to see if its start tag changed.</summary>
    private static string Signature(XElement element)
    {
        var sb = new StringBuilder(element.Name.ToString());
        foreach (var attribute in element.Attributes())
            sb.Append('\0').Append(attribute.Name).Append('=').Append(attribute.Value);
        return sb.ToString();
    }

    // ---- source text of each node ----

    private enum TokenKind { Text, StartTag, EndTag, Comment, CData, Instruction }

    private readonly record struct Token(TokenKind Kind, int Start, int End, bool SelfClosing);

    private void Annotate(string text, List<Token> tokens, int first, int last)
    {
        var sources = new List<(XNode Node, Source Source)>();
        int i = first;
        foreach (var node in Root.DescendantNodesAndSelf())
        {
            while (i <= last && tokens[i].Kind == TokenKind.EndTag)
                i++;
            if (i > last)
                return;
            var token = tokens[i++];
            string raw = text[token.Start..token.End];
            string snapshot;
            switch (node)
            {
                case XElement element when token.Kind == TokenKind.StartTag: snapshot = Signature(element); break;
                case XCData cdata when token.Kind == TokenKind.CData: snapshot = cdata.Value; break;
                case XText t when node is not XCData && token.Kind == TokenKind.Text: snapshot = t.Value; break;
                case XComment comment when token.Kind == TokenKind.Comment: snapshot = comment.Value; break;
                case XProcessingInstruction pi when token.Kind == TokenKind.Instruction: snapshot = pi.Target + " " + pi.Data; break;
                default: return; // The tokens and the tree disagree: keep no source text (IsExact tells the caller).
            }
            sources.Add((node, new Source(raw, snapshot)));
        }
        while (i <= last && tokens[i].Kind == TokenKind.EndTag)
            i++;
        if (i != last + 1)
            return;
        foreach (var (node, source) in sources)
            node.AddAnnotation(source);
    }

    private static int RootEndToken(List<Token> tokens, int first)
    {
        int depth = 0;
        for (int i = first; i < tokens.Count; i++)
        {
            var t = tokens[i];
            if (t.Kind == TokenKind.StartTag && !t.SelfClosing)
            {
                if (++depth > MaxDepth)
                    throw new ResourceFormatException($"XML resource nests deeper than {MaxDepth} elements");
            }
            else if (t.Kind == TokenKind.EndTag)
            {
                depth--;
            }
            if (depth == 0 && t.Kind is TokenKind.StartTag or TokenKind.EndTag)
                return i;
        }
        // XmlReader accepted the text, so this is not reached for well-formed input.
        throw new ResourceFormatException("XML resource has no end of the root element");
    }

    /// <summary>
    /// Splits well-formed XML text into its markup and text parts. The text was already accepted by XmlReader, so
    /// each search for an end marker finds one; a missing marker ends the token at the end of the text.
    /// </summary>
    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        int pos = 0;
        while (pos < text.Length)
        {
            if (text[pos] != '<')
            {
                int next = text.IndexOf('<', pos);
                if (next < 0) next = text.Length;
                tokens.Add(new Token(TokenKind.Text, pos, next, false));
                pos = next;
                continue;
            }

            if (StartsWith(text, pos, "<!--"))
            {
                int end = EndAfter(text, pos + 4, "-->");
                tokens.Add(new Token(TokenKind.Comment, pos, end, false));
                pos = end;
            }
            else if (StartsWith(text, pos, "<![CDATA["))
            {
                int end = EndAfter(text, pos + 9, "]]>");
                tokens.Add(new Token(TokenKind.CData, pos, end, false));
                pos = end;
            }
            else if (StartsWith(text, pos, "<?"))
            {
                int end = EndAfter(text, pos + 2, "?>");
                tokens.Add(new Token(TokenKind.Instruction, pos, end, false));
                pos = end;
            }
            else if (StartsWith(text, pos, "</"))
            {
                int end = EndAfter(text, pos + 2, ">");
                tokens.Add(new Token(TokenKind.EndTag, pos, end, false));
                pos = end;
            }
            else
            {
                // A start tag: '>' inside a quoted attribute value does not end it.
                int i = pos + 1;
                char quote = '\0';
                while (i < text.Length)
                {
                    char c = text[i];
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
                        break;
                    }
                    i++;
                }
                int end = Math.Min(i + 1, text.Length);
                tokens.Add(new Token(TokenKind.StartTag, pos, end, end - pos >= 3 && text[end - 2] == '/'));
                pos = end;
            }
        }
        return tokens;
    }

    private static bool StartsWith(string text, int pos, string marker) =>
        string.CompareOrdinal(text, pos, marker, 0, marker.Length) == 0;

    private static int EndAfter(string text, int from, string marker)
    {
        int at = from <= text.Length ? text.IndexOf(marker, from, StringComparison.Ordinal) : -1;
        return at < 0 ? text.Length : at + marker.Length;
    }
}
