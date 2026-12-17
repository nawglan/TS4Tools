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
}
