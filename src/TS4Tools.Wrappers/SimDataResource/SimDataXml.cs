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
            using var stream = MemoryMarshal.TryGetArray(xml, out var segment)
                ? new MemoryStream(segment.Array!, segment.Offset, segment.Count, writable: false)
                : new MemoryStream(xml.ToArray(), writable: false);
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
    /// form, or when the XML would give other bytes (for example another layout of the same values).
    /// </returns>
    /// <remarks>It is safe to call from many threads at once.</remarks>
    public static bool TryToExactXml(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out byte[]? xml)
    {
        xml = null;
        try
        {
            var result = ToXml(data);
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
