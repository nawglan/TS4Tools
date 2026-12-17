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
    /// <summary>
    /// The largest XML text, in bytes, that <see cref="TryToExactXml"/> gives. Larger SimData stays binary.
    /// </summary>
    /// <remarks>
    /// The largest XML of a SimData of the game of December 2026 (324,785 SimData in all packages below the game
    /// folder) has 3,219,556 bytes. The largest of 10,025 SimData of mods has 152,757 bytes. The limit is more than 10
    /// times the largest. It keeps the memory of a conversion low: a check of a valid SimData of 3 MB gave 87 MB of XML
    /// and took 1.7 GB of memory, because <see cref="FromXml"/> reads the whole XML to check it.
    /// <see cref="ToXml"/> keeps the limit of <see cref="PackageLimits.MaxResourceSize"/>.
    /// </remarks>
    internal const int MaxExactXmlBytes = 32 * 1024 * 1024;

    /// <summary>
    /// The largest number of nodes (elements, attributes, texts, comments and the like) of a document that
    /// <see cref="FromXml"/> reads. A value is one element with at most three attributes, one text and the white space
    /// before it, so a document with <see cref="SimDataEncoder.MaxValues"/> values and its schemas fits.
    /// </summary>
    internal const int MaxNodes = 6 * SimDataEncoder.MaxValues;

    /// <summary>
    /// Converts SimData XML to the binary form that the game reads.
    /// </summary>
    /// <param name="xml">The XML text, in any encoding that its byte order mark or declaration names.</param>
    /// <returns>The binary SimData.</returns>
    /// <exception cref="ResourceFormatException">
    /// The text is not XML, or not SimData XML. The message names the line and the reason.
    /// </exception>
    public static byte[] FromXml(ReadOnlyMemory<byte> xml)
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
            CheckSize(bytes, settings);
            using var stream = new MemoryStream(bytes.Array!, bytes.Offset, bytes.Count, writable: false);
            using var reader = XmlReader.Create(stream, settings);
            document = XDocument.Load(reader, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            throw new ResourceFormatException($"The SimData file is not valid XML. {ex.Message}", ex);
        }

        return SimDataEncoder.Encode(document);
    }

    /// <summary>
    /// Counts the nodes of the document with a reader that builds no tree, and stops a document that is too large
    /// before <see cref="XDocument"/> builds the tree: 100 MB of <c>&lt;a/&gt;</c> took 2.4 GB as a tree. Each element
    /// below <c>&lt;Instances&gt;</c> is a value, which the encoder counts against
    /// <see cref="SimDataEncoder.MaxValues"/>. This check counts them as the encoder does, so it refuses no document
    /// that the encoder takes, and the other nodes against <see cref="MaxNodes"/>.
    /// </summary>
    /// <exception cref="XmlException">The text is not XML.</exception>
    /// <exception cref="ResourceFormatException">The document has too many values or nodes.</exception>
    private static void CheckSize(ArraySegment<byte> xml, XmlReaderSettings settings)
    {
        using var stream = new MemoryStream(xml.Array!, xml.Offset, xml.Count, writable: false);
        using var reader = XmlReader.Create(stream, settings);
        var lineInfo = (IXmlLineInfo)reader;
        long nodes = 0;
        var values = 0;
        var inInstances = false;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    nodes += 1 + reader.AttributeCount;
                    if (inInstances && ++values > SimDataEncoder.MaxValues)
                    {
                        throw new ResourceFormatException(string.Create(CultureInfo.InvariantCulture,
                            $"The value on line {lineInfo.LineNumber} is more than the limit of {SimDataEncoder.MaxValues:N0} values."));
                    }

                    if (reader.Depth == 1 && reader.LocalName == "Instances" && !reader.IsEmptyElement)
                    {
                        inInstances = true;
                    }

                    break;
                case XmlNodeType.EndElement:
                    if (reader.Depth == 1)
                    {
                        inInstances = false;
                    }

                    break;
                default:
                    nodes++;
                    break;
            }

            if (nodes > MaxNodes)
            {
                throw new ResourceFormatException(string.Create(CultureInfo.InvariantCulture,
                    $"The SimData XML on line {lineInfo.LineNumber} has more than {MaxNodes:N0} nodes (elements, attributes, texts and comments). That is the limit for {SimDataEncoder.MaxValues:N0} values."));
            }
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
    /// form, when the XML would give other bytes (for example another layout of the same values, or a row that many
    /// values share), or when the XML would have more than 32 MiB (33,554,432 bytes).
    /// </returns>
    /// <remarks>It is safe to call from many threads at once.</remarks>
    public static bool TryToExactXml(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out byte[]? xml)
    {
        xml = null;
        try
        {
            // The exact mode stops at the first row that the XML would hold two times, and at MaxExactXmlBytes.
            var result = SimDataDecoder.DecodeExact(data);
            if (!FromXml(result).AsSpan().SequenceEqual(data.Span))
            {
                return false;
            }

            xml = result;
            return true;
        }
        catch (ResourceFormatException)
        {
            // Bad data, or data with no exact XML form. Both decoder and encoder report every such case with this
            // exception, so other exceptions are programming errors and are not caught.
            return false;
        }
    }
}
