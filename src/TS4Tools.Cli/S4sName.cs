// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/TGIN.cs lines 105-186 (export names with a name part,
//   "S4_TTTTTTTT_GGGGGGGG_IIIIIIIIIIIIIIII_%%+name.ext"); Sims 4 Studio (S4S) writes "T!G!I[.Name].Factory.xml"
//   instead, which no legacy file covers, so this file has no direct legacy counterpart. The form follows the file names
//   of an S4S export of the base game tuning (see S4sFactoryNames). The ".n" of duplicate keys is an addition of TS4Tools.

namespace TS4Tools.Cli;

using TS4Tools.Wrappers;

/// <summary>
/// Sims 4 Studio export file names: <c>TTTTTTTT!GGGGGGGG!IIIIIIIIIIIIIIII[.n][.Name].Factory.xml</c>, where
/// <c>.n</c> (1, 2, ...) marks the second and later entries sharing a key, <c>Name</c> is the resource's own name
/// (sanitised) and <c>Factory</c> the S4S factory that reads the type. The name and factory parts are cosmetic:
/// they only help a human, and parsing reads the key and the duplicate index alone.
/// SimData is written as the XML text of S4S when that text gives back the same bytes. Else it keeps its data and takes
/// the extension of its type in place of <c>.xml</c>, so that its file name does not say that it holds XML.
/// </summary>
internal static partial class S4sName
{
    /// <summary>The resource type of SimData, the one type of <see cref="S4sFactoryNames"/> that the game stores in a binary form.</summary>
    public const uint SimDataType = 0x545AC67A;

    /// <summary>The longest file name, in UTF-8 bytes, that the usual file systems of Linux, macOS and Windows all take.</summary>
    internal const int MaxFileNameBytes = 255;

    /// <summary>
    /// The file of <see cref="ToFile"/>. <c>BinaryReason</c> is set for SimData with data that stays binary: why it
    /// has no XML form that gives back the same bytes. The reason holds at most 64 characters of a name from the data.
    /// </summary>
    public readonly record struct S4sFile(string Name, ReadOnlyMemory<byte> Content, bool Converted, string? BinaryReason);

    /// <summary>
    /// The file that <c>--use-s4s-filenames</c> writes for a resource. The name is the S4S form for a type that S4S has
    /// a factory for, else the plain name of <see cref="KeyFormat.FileName"/>. SimData whose XML gives back exactly
    /// <paramref name="data"/> becomes that XML (<c>Converted</c> is true); other SimData keeps its data and the
    /// extension of its type. Every other resource keeps its data.
    /// </summary>
    public static S4sFile ToFile(ResourceKey key, int duplicateIndex, ReadOnlyMemory<byte> data)
    {
        if (S4sFactoryNames.TryGetFactory(key.ResourceType) is not string factory)
            return new(KeyFormat.FileName(key, duplicateIndex), data, false, null);
        // The name comes from the binary data, so it is read before the conversion.
        string? name = ExtractName(data.Span);
        if (key.ResourceType != SimDataType)
            return new(Format(key, duplicateIndex, factory, name), data, false, null);
        if (SimDataXml.TryToExactXmlWithReason(data, out var xml, out var reason))
            return new(Format(key, duplicateIndex, factory, name), xml, true, null);
        // An empty resource (a deletion record of a delta build) has nothing to convert.
        return new(Format(key, duplicateIndex, factory, name, KeyFormat.SafeExtension(key.ResourceType)), data, false,
            data.Length > 0 ? reason : null);
    }

    /// <summary>
    /// Formats the S4S export name; the name part drops out when null or empty, and is cut when the file name would be
    /// longer than <see cref="MaxFileNameBytes"/>. The cut loses nothing: the key alone identifies the resource.
    /// </summary>
    public static string Format(ResourceKey key, int duplicateIndex, string factory, string? name, string extension = ".xml")
    {
        string stem = string.Create(CultureInfo.InvariantCulture,
            $"{key.ResourceType:X8}!{key.ResourceGroup:X8}!{key.Instance:X16}");
        string dup = duplicateIndex > 0 ? "." + duplicateIndex.ToString(CultureInfo.InvariantCulture) : string.Empty;
        string start = stem + dup;
        string end = "." + factory + extension;
        if (string.IsNullOrEmpty(name)) return start + end;
        int room = MaxFileNameBytes - Encoding.UTF8.GetByteCount(start) - Encoding.UTF8.GetByteCount(end) - 1;
        return start + "." + CutToBytes(Sanitize(name), room) + end;
    }

    /// <summary>The longest start of <paramref name="text"/> that fits in <paramref name="maxBytes"/> UTF-8 bytes, in whole characters.</summary>
    private static string CutToBytes(string text, int maxBytes)
    {
        int bytes = 0, length = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes) return text[..length];
            length += rune.Utf16SequenceLength;
        }
        return text;
    }

    /// <summary>
    /// Parses an S4S export file name (see <see cref="Format"/>); any extension is accepted, and the name and
    /// factory parts are ignored, so a hand-edited name still packs.
    /// </summary>
    public static bool TryParse(string fileName, out ResourceKey key, out int duplicateIndex)
    {
        key = default;
        duplicateIndex = 0;
        var m = S4sFileNameRegex().Match(fileName);
        if (!m.Success) return false;
        uint t = uint.Parse(m.Groups[1].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        uint g = uint.Parse(m.Groups[2].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        ulong i = ulong.Parse(m.Groups[3].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        if (m.Groups[4].Success &&
            !int.TryParse(m.Groups[4].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out duplicateIndex))
            return false;
        key = new ResourceKey(t, g, i);
        return true;
    }

    /// <summary>
    /// The resource's own name for the file name. XML: the value of the first <c>n="..."</c> or <c>name="..."</c>
    /// attribute (tuning resources root at <c>&lt;I n=</c>, <c>&lt;M n=</c>, <c>&lt;I name=</c>), searching the first
    /// 4 KB; an attribute whose name ends in these letters (<c>version=</c>, <c>icon=</c>) does not count.
    /// SimData (magic "DATA"): the name of the first table with a non-empty name, which the S4S export uses.
    /// Null when no name is found; this is a heuristic, not an XML parse.
    /// </summary>
    /// <remarks>
    /// Planned difference from the Name column of the application, which reads names with
    /// <see cref="ResourceNameReader"/>. The two are kept apart on purpose, because this one names files that S4S users
    /// already have, and a change of it renames them. Where they differ: this one takes the first <c>n</c> or
    /// <c>name</c> attribute anywhere in the first 4 KB and does not trim it; the reader takes the <c>n</c> attribute of
    /// the root element only, trimmed, and gives null for XML that does not parse. For SimData this one takes the
    /// first table name, as S4S does; the Name column shows the name of the tuning with the same instance. On the
    /// mods folder of the project (December 2026, 707 packages, 28,311 XML resources of the S4S types) the two gave
    /// the same name for all but one resource, whose name has white space around it. The game install has no separate XML
    /// resource of these types (its tuning is combined tuning).
    /// </remarks>
    public static string? ExtractName(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == SimDataResource.Magic)
        {
            var sim = new SimDataResource(default, data.ToArray());
            foreach (var table in sim.Tables)
                if (!string.IsNullOrEmpty(table.Name)) return table.Name;
            return null;
        }
        int limit = Math.Min(data.Length, 4096);
        for (int i = 0; i < limit; i++)
        {
            // "n=\"" or "name=\"" preceded by a character that cannot be part of a longer attribute name.
            bool startsAttr = i == 0 || data[i - 1] is (byte)'<' or (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'/';
            if (!startsAttr || data[i] != (byte)'n') continue;
            int valueStart;
            if (i + 2 < limit && data[i + 1] == (byte)'=' && data[i + 2] == (byte)'"')
                valueStart = i + 3;                                  // n="..."
            else if (i + 6 < limit && data.Slice(i, 6).SequenceEqual("name=\""u8) && data[i + 6] != (byte)'"')
                valueStart = i + 6;                                  // name="..." with a non-empty value
            else
                continue;
            int end = valueStart;
            while (end < limit && data[end] != (byte)'"') end++;
            if (end == valueStart) return null;                      // empty value
            return WebUtility.HtmlDecode(Encoding.UTF8.GetString(data.Slice(valueStart, end - valueStart)));
        }
        return null;
    }

    /// <summary>Replaces the characters a Windows file name cannot hold (<c>\ / : * ? " &lt; &gt; |</c> and controls)
    /// with <c>%XX</c>; letters, digits, <c>.</c>, <c>-</c>, <c>_</c>, <c>+</c>, <c>&amp;</c>, <c>$</c>, <c>(</c>,
    /// <c>)</c> and <c>'</c> pass through, as the S4S export does.</summary>
    public static string Sanitize(string name)
    {
        static bool Invalid(char c) => c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' || c < ' ';
        if (!name.Any(Invalid)) return name;
        var sb = new StringBuilder(name.Length + 8);
        foreach (var c in name)
        {
            if (Invalid(c)) sb.Append('%').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// True for a SimData resource whose data is XML text: the form that S4S exports. The game reads binary SimData only.
    /// S4S writes UTF-8. An editor can save the file as UTF-16, so the zero bytes of that encoding are skipped too.
    /// </summary>
    public static bool IsSimDataXml(ResourceKey key, ReadOnlySpan<byte> data)
    {
        if (key.ResourceType != SimDataType) return false;
        if (data.StartsWith("\uFEFF"u8)) data = data[3..];
        else if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || data.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF])) data = data[2..];
        return data.TrimStart(" \t\r\n\0"u8).StartsWith("<"u8);
    }

    [GeneratedRegex(@"^([0-9A-Fa-f]{8})!([0-9A-Fa-f]{8})!([0-9A-Fa-f]{16})(?:\.([0-9]{1,9}))?(?:\..*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex S4sFileNameRegex();
}
