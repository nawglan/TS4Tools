// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72, 211-236, 416-427
// and 572-593 for the structures, and game data of December 2026 for the rest.
// Legacy has no XML form, and its writer does not run: UnParse returns the bytes that it read.
// The XML form is the form that Sims 4 Studio exports.

namespace TS4Tools.Wrappers;

/// <summary>
/// Converts SimData between the XML form of Sims 4 Studio and the binary form of the game.
/// </summary>
public static class SimDataXml
{
    /// <summary>The largest XML text, in bytes, that <see cref="TryToExactXml"/> gives for any data.</summary>
    internal const int MaxExactXmlCap = 8 * 1024 * 1024;

    /// <summary>The bytes of XML that <see cref="MaxExactXmlBytes"/> allows for each byte of binary data.</summary>
    internal const int MaxExactXmlRatio = 32;

    /// <summary>The bytes of XML that <see cref="MaxExactXmlBytes"/> allows for any data, also the smallest.</summary>
    internal const int MaxExactXmlBase = 64 * 1024;

    /// <summary>
    /// The largest XML text, in bytes, that <see cref="TryToExactXml"/> gives for binary data of
    /// <paramref name="dataLength"/> bytes: <c>min(8 MiB, 32 × length + 64 KiB)</c>. Larger SimData stays binary.
    /// </summary>
    /// <remarks>
    /// Measured on the game of December 2026 (320,272 SimData that come back exactly, in all packages below the game
    /// folder) and on 10,025 SimData of mods: the largest XML has 3,219,556 bytes (3.9 bytes for each byte of binary),
    /// and the largest ratio is 15.5 bytes of XML for each byte of binary (1,263 bytes of binary). With these values
    /// each of these files keeps at least a factor of 2 below the limit (2.06 for the ratio, 2.61 for the largest).
    /// The limit keeps the cost of a check in proportion to the data: valid SimData of 1 MB (1,000,000 Booleans) gave
    /// 32 MB of XML and took 540 MB to check, because <see cref="FromXml"/> reads the whole XML. A row that many values
    /// share can make the XML much larger than the data; the exact decoder stops at such a row.
    /// <see cref="ToXml"/> keeps the limit of <see cref="PackageLimits.MaxResourceSize"/>.
    /// </remarks>
    internal static int MaxExactXmlBytes(int dataLength) =>
        (int)Math.Min(MaxExactXmlCap, ((long)MaxExactXmlRatio * Math.Max(0, dataLength)) + MaxExactXmlBase);

    /// <summary>
    /// The deepest element of valid SimData XML. An instance <c>&lt;I&gt;</c> is at depth 2 (below
    /// <c>&lt;SimData&gt;</c> and <c>&lt;Instances&gt;</c>) and is a value at depth 0. Each level of values is one level
    /// of elements, and the encoder refuses a value deeper than <see cref="SimDataEncoder.MaxDepth"/>. A
    /// <c>&lt;Column&gt;</c> is at depth 4.
    /// </summary>
    internal const int MaxElementDepth = SimDataEncoder.MaxDepth + 2;

    /// <summary>The most attributes that an element of SimData XML has (<c>&lt;I&gt;</c>, <c>&lt;V&gt;</c>, <c>&lt;Column&gt;</c>).</summary>
    internal const int MaxAttributes = 3;

    /// <summary>
    /// Converts SimData XML to the binary form that the game reads.
    /// </summary>
    /// <param name="xml">The XML text, in any encoding that its byte order mark or declaration names.</param>
    /// <returns>The binary SimData.</returns>
    /// <exception cref="ResourceFormatException">
    /// The text is not XML, or not SimData XML. The message names the line and the reason.
    /// </exception>
    public static byte[] FromXml(ReadOnlyMemory<byte> xml) => Encode(xml, checkStructure: true);

    /// <summary>
    /// Converts SimData XML to binary. <paramref name="checkStructure"/> false skips the check before the tree, for
    /// XML that the decoder wrote: its structure is right, and the check would cost 17% more on game data.
    /// </summary>
    private static byte[] Encode(ReadOnlyMemory<byte> xml, bool checkStructure)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };

        XDocument document;
        try
        {
            var bytes = MemoryMarshal.TryGetArray(xml, out var segment) ? segment : new ArraySegment<byte>(xml.ToArray());
            if (checkStructure)
            {
                CheckStructure(bytes, settings);
            }

            using var stream = new MemoryStream(bytes.Array!, bytes.Offset, bytes.Count, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            document = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            // The text of the exception can repeat a name of any length, or a character that XML cannot hold, and it
            // ends with the line and the position. A cut text loses them, so they are added again.
            var message = SimDataEncoder.Cut(ex.Message, 512);
            if (ex.Message.Length > 512)
            {
                message += string.Create(CultureInfo.InvariantCulture, $" Line {ex.LineNumber}, position {ex.LinePosition}.");
            }

            throw new ResourceFormatException($"The SimData file is not valid XML. {message}", ex);
        }

        return SimDataEncoder.Encode(document);
    }

    private static ResourceFormatException StructureError(FormattableString message) =>
        new(FormattableString.Invariant(message));

    /// <summary>
    /// Reads the document with a reader that builds no tree, and refuses each structure that SimData XML does not
    /// have, before <see cref="XDocument"/> builds the tree. So the tree costs no more than the tree of valid data:
    /// 96 MB of <c>&lt;a/&gt;</c> took 2.4 GB as a tree, and 1,000,000 nested elements took minutes, because
    /// <see cref="XDocument.Load(XmlReader, LoadOptions)"/> takes time that grows with the square of the depth.
    /// </summary>
    /// <remarks>
    /// The rules: the root is <c>&lt;SimData&gt;</c> with one <c>&lt;Instances&gt;</c> and one <c>&lt;Schemas&gt;</c>
    /// and no other element. <c>&lt;Schemas&gt;</c> holds <c>&lt;Schema&gt;</c> elements, each with one
    /// <c>&lt;Columns&gt;</c> of <c>&lt;Column&gt;</c> elements with no children. No element is deeper than
    /// <see cref="MaxElementDepth"/> or has more than <see cref="MaxAttributes"/> attributes. Only a
    /// <c>&lt;T&gt;</c> holds text that is not white space, and a <c>&lt;T&gt;</c> holds no elements. Each element, and each other node that is not white space or text,
    /// counts against <see cref="SimDataEncoder.MaxValues"/>. The 83,399 SimData files that Sims 4 Studio exported
    /// from the game of December 2026 keep these rules: they hold an XML declaration, elements, text and white space.
    /// A comment is allowed.
    /// </remarks>
    /// <exception cref="XmlException">The text is not XML.</exception>
    /// <exception cref="ResourceFormatException">The structure is not the structure of SimData XML.</exception>
    private static void CheckStructure(ArraySegment<byte> xml, XmlReaderSettings settings)
    {
        using var stream = new MemoryStream(xml.Array!, xml.Offset, xml.Count, writable: false);
        using var reader = XmlReader.Create(stream, settings);
        var lineInfo = (IXmlLineInfo)reader;

        // For each open element: its name, whether it has child elements, and the line of its first text (0: none).
        var open = new List<(string Name, int Line, bool HasChildren, int TextLine)>();
        bool instances = false, schemas = false, columns = false;
        var nodes = 0;
        while (reader.Read())
        {
            var line = lineInfo.LineNumber;
            switch (reader.NodeType)
            {
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                case XmlNodeType.EndElement when open.Count > 0:
                    if (reader.NodeType == XmlNodeType.EndElement)
                    {
                        open.RemoveAt(open.Count - 1);
                    }

                    continue;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                {
                    // Text outside the root is an XmlException of the reader. A CDATA section is text, but it is a
                    // node of its own in the tree, so it also counts below. Only a <T> holds text: the encoder would
                    // drop the text of another element. The reader gives a Text node only for text that is not all
                    // white space; a CDATA section can be white space only.
                    var parent = open[^1];
                    if (parent.Name != "T" || parent.HasChildren)
                    {
                        var value = reader.Value;
                        if (!string.IsNullOrWhiteSpace(value))
                        {
                            throw StructureError($"The element <{SimDataEncoder.Cut(parent.Name)}> on line {parent.Line} holds the text that starts on line {line}. Only a <T> element holds text, and a <T> holds no elements.");
                        }
                    }
                    else if (parent.TextLine == 0)
                    {
                        open[^1] = parent with { TextLine = line };
                    }

                    if (reader.NodeType == XmlNodeType.Text)
                    {
                        continue;
                    }

                    break;
                }

                case XmlNodeType.Element:
                {
                    var name = reader.LocalName;
                    if (open.Count > 0)
                    {
                        var parent = open[^1];
                        if (parent.TextLine > 0)
                        {
                            throw StructureError($"The element <{SimDataEncoder.Cut(parent.Name)}> on line {parent.Line} holds text and the element <{SimDataEncoder.Cut(name)}> on line {line}. A <T> holds only text.");
                        }

                        open[^1] = parent with { HasChildren = true };
                    }

                    CheckPlace(open, name, line, ref instances, ref schemas, ref columns);
                    if (reader.Depth > MaxElementDepth)
                    {
                        throw StructureError($"The element <{SimDataEncoder.Cut(name)}> on line {line} is nested more than {SimDataEncoder.MaxDepth} levels deep below its instance.");
                    }

                    if (reader.AttributeCount > MaxAttributes)
                    {
                        throw StructureError($"The element <{SimDataEncoder.Cut(name)}> on line {line} has {reader.AttributeCount} attributes. An element of SimData XML has at most {MaxAttributes}.");
                    }

                    // The encoder checks the attributes of each place. This check knows only the element name, so it
                    // allows the attributes of all places of that element.
                    if (reader.MoveToFirstAttribute())
                    {
                        var allowed = AllowedAttributes(name);
                        do
                        {
                            if (reader.Prefix.Length > 0 || reader.Name == "xmlns" || Array.IndexOf(allowed, reader.LocalName) < 0)
                            {
                                throw StructureError($"The element <{SimDataEncoder.Cut(name)}> on line {line} has the attribute '{SimDataEncoder.Cut(reader.Name)}', which SimData XML does not have there. {SimDataEncoder.AllowedText(allowed)}");
                            }
                        }
                        while (reader.MoveToNextAttribute());

                        reader.MoveToElement();
                    }

                    if (!reader.IsEmptyElement)
                    {
                        open.Add((name, line, false, 0));
                    }

                    break;
                }
            }

            if (++nodes > SimDataEncoder.MaxValues)
            {
                throw StructureError($"The node on line {line} is more than the limit of {SimDataEncoder.MaxValues.ToString("N0", CultureInfo.InvariantCulture)} elements and other nodes, the limit of values.");
            }
        }
    }

    // The attributes of an element at any of its places: the lists of the encoder for each place, together. The
    // encoder is the authority, so that one list says which attributes SimData XML has.
    private static readonly string[] TextAttributes =
        [.. SimDataEncoder.ColumnValueAttributes.Union(SimDataEncoder.ItemAttributes, StringComparer.Ordinal)];

    private static readonly string[] ObjectAttributes =
        [.. SimDataEncoder.ColumnObjectAttributes.Union(SimDataEncoder.ItemObjectAttributes, StringComparer.Ordinal)];

    private static readonly string[] VariantAttributes =
        [.. SimDataEncoder.ColumnVariantAttributes.Union(SimDataEncoder.ItemVariantAttributes, StringComparer.Ordinal)];

    /// <summary>The attributes that an element of this name has at any place.</summary>
    private static string[] AllowedAttributes(string name) => name switch
    {
        "SimData" => SimDataEncoder.RootAttributes,
        "I" => SimDataEncoder.InstanceAttributes,
        "Schema" => SimDataEncoder.SchemaAttributes,
        "Column" => SimDataEncoder.ColumnAttributes,
        "T" or "L" => TextAttributes,
        "U" => ObjectAttributes,
        "V" => VariantAttributes,
        _ => SimDataEncoder.NoAttributes,
    };

    /// <summary>Refuses an element at a place where SimData XML has no such element.</summary>
    private static void CheckPlace(List<(string Name, int Line, bool HasChildren, int TextLine)> open, string name,
        int line, ref bool instances, ref bool schemas, ref bool columns)
    {
        switch (open.Count)
        {
            case 0:
                if (name != "SimData")
                {
                    throw StructureError($"The root element on line {line} is <{SimDataEncoder.Cut(name)}>. It must be <SimData>.");
                }

                return;
            case 1:
                if (name is not ("Instances" or "Schemas"))
                {
                    throw StructureError($"The element <{SimDataEncoder.Cut(name)}> on line {line} cannot be in <SimData>. <SimData> holds one <Instances> and one <Schemas>.");
                }

                ref var seen = ref name == "Instances" ? ref instances : ref schemas;
                if (seen)
                {
                    throw StructureError($"The element <{SimDataEncoder.Cut(name)}> on line {line} is there two times. <SimData> holds one <Instances> and one <Schemas>.");
                }

                seen = true;
                return;
        }

        if (open[1].Name != "Schemas")
        {
            return;
        }

        var expected = open.Count switch { 2 => "Schema", 3 => "Columns", 4 => "Column", _ => null };
        if (name != expected)
        {
            throw StructureError($"The element <{SimDataEncoder.Cut(name)}> on line {line} cannot be in <{SimDataEncoder.Cut(open[^1].Name)}>. <Schemas> holds <Schema> elements, each <Schema> one <Columns>, and <Columns> holds <Column> elements with no children.");
        }

        if (name == "Schema")
        {
            columns = false;
        }
        else if (name == "Columns")
        {
            if (columns)
            {
                throw StructureError($"The element <Columns> on line {line} is there two times. A <Schema> holds one <Columns>.");
            }

            columns = true;
        }
    }

    /// <summary>
    /// Converts binary SimData to the XML form of Sims 4 Studio.
    /// </summary>
    /// <param name="data">The binary SimData.</param>
    /// <returns>The XML text: UTF-8 with no byte order mark, <c>\n</c> line ends and an indent of two spaces.</returns>
    /// <exception cref="ResourceFormatException">
    /// The data is not valid SimData, it holds a value that the XML form cannot hold (for example a text with no
    /// offset, or a character that XML cannot hold), or it passes a limit of size or nesting.
    /// </exception>
    public static byte[] ToXml(ReadOnlyMemory<byte> data) => SimDataDecoder.Decode(data);

    /// <summary>
    /// Converts binary SimData to the XML form of Sims 4 Studio when <see cref="FromXml"/> of the result gives back
    /// exactly <paramref name="data"/>.
    /// </summary>
    /// <param name="data">The binary SimData.</param>
    /// <param name="xml">The XML text when the result is true, else null.</param>
    /// <returns>
    /// True when the XML gives back the same bytes. False when the data is not valid SimData, when it has no XML
    /// form, when the XML would give other bytes (for example another layout of the same values, a row that many
    /// values share, or a row of a table, also a text, that no value points at), or when the XML would have more than 32 bytes for each byte of the data plus 64 KiB, or more than 8 MiB.
    /// </returns>
    /// <remarks>It is safe to call from many threads at once.</remarks>
    public static bool TryToExactXml(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out byte[]? xml) =>
        TryToExactXmlWithReason(data, out xml, out _);

    /// <summary>
    /// <see cref="TryToExactXml"/> with the reason when the result is false: the
    /// message of the decoder (bad data, no exact XML form such as a row that two values share or that no value points
    /// at, or the size limit), the message of the encoder for the
    /// XML, or that the XML does not give back the same bytes. The messages cut the names from the data.
    /// </summary>
    internal static bool TryToExactXmlWithReason(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out byte[]? xml,
        [NotNullWhen(false)] out string? reason)
    {
        xml = null;
        byte[] result;
        try
        {
            // The exact mode stops at the first row that the XML would hold two times, at rows that no value points at,
            // and at MaxExactXmlBytes.
            result = SimDataDecoder.DecodeExact(data);
        }
        catch (ResourceFormatException ex)
        {
            // Bad data, or data with no exact XML form. Both decoder and encoder report every such case with this
            // exception, so other exceptions are programming errors and are not caught.
            // The names in the message are cut and escaped. The whole text is escaped again, so that no text of the
            // data can start a new line in the list file of unpack.
            reason = MessageText.Printable(ex.Message, escapeBackslash: false);
            return false;
        }

        byte[] binary;
        try
        {
            binary = Encode(result, checkStructure: false);
        }
        catch (ResourceFormatException ex)
        {
            // The line of the message is in the XML of the conversion, which is not written: the reason says so.
            reason = "the XML does not convert back (a line in this message is in that XML, which is not written): "
                + MessageText.Printable(ex.Message, escapeBackslash: false);
            return false;
        }

        if (!binary.AsSpan().SequenceEqual(data.Span))
        {
            reason = "the XML does not give back the same bytes";
            return false;
        }

        xml = result;
        reason = null;
        return true;
    }
}
