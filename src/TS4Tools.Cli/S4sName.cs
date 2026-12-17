// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/TGIN.cs lines 105-186 (export names with a name part,
//   "S4_TTTTTTTT_GGGGGGGG_IIIIIIIIIIIIIIII_%%+name.ext"); the S4S batch export writes "T!G!I[.n][.Name][.Factory].xml"
//   instead, which no legacy file covers, so this file has no direct legacy counterpart and follows the S4S export
//   folder in /mnt/ai/sims/base_game/tuning (see S4sFactoryNames for its provenance).

namespace TS4Tools.Cli;

using TS4Tools.Wrappers;

/// <summary>
/// Sims 4 Studio export file names: <c>TTTTTTTT!GGGGGGGG!IIIIIIIIIIIIIIII[.n][.Name][.Factory].xml</c>, where
/// <c>.n</c> (1, 2, ...) marks the second and later entries sharing a key, <c>Name</c> is the resource's own name
/// (sanitised) and <c>Factory</c> the S4S factory that reads the type. The name and factory parts are cosmetic:
/// they only help a human, and parsing reads the key and the duplicate index alone.
/// </summary>
internal static partial class S4sName
{
    private const string Extension = ".xml";

    /// <summary>Formats the S4S export name; the name and factory parts drop out when null or empty.</summary>
    public static string Format(ResourceKey key, int duplicateIndex, string? factory, string? name)
    {
        string stem = string.Create(CultureInfo.InvariantCulture,
            $"{key.ResourceType:X8}!{key.ResourceGroup:X8}!{key.Instance:X16}");
        string dup = duplicateIndex > 0 ? "." + duplicateIndex.ToString(CultureInfo.InvariantCulture) : string.Empty;
        string namePart = string.IsNullOrEmpty(name) ? string.Empty : "." + Sanitize(name);
        string factoryPart = string.IsNullOrEmpty(factory) ? string.Empty : "." + factory;
        return stem + dup + namePart + factoryPart + Extension;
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
            return DecodeEntities(data.Slice(valueStart, end - valueStart));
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

    private static string DecodeEntities(ReadOnlySpan<byte> raw)
    {
        if (!raw.Contains((byte)'&')) return Encoding.UTF8.GetString(raw);
        var text = Encoding.UTF8.GetString(raw);
        return text.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">")
                   .Replace("&quot;", "\"").Replace("&apos;", "'");
    }

    [GeneratedRegex(@"^([0-9A-Fa-f]{8})!([0-9A-Fa-f]{8})!([0-9A-Fa-f]{16})(?:\.([0-9]{1,9}))?(?:\..*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex S4sFileNameRegex();
}
