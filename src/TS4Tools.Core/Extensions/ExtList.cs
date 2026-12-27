namespace TS4Tools.Extensions;

/// <summary>
/// Maps resource type IDs to their short tag (e.g. "STBL") and file extension (e.g. ".stbl").
/// </summary>
/// <remarks>
/// <para>Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/ExtList.cs lines 32-108</para>
/// <para>Data: three embedded files, read in this order.</para>
/// <list type="number">
/// <item>Extensions.txt: a byte-identical copy of legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt.</item>
/// <item>TS4ToolsExtensionCorrections.txt: each line replaces the tag and extension of the legacy entry of the same
/// key, in its place in the list order. A correction for a key that the legacy list does not name, or for the "*"
/// key, is an error.</item>
/// <item>TS4ToolsExtensions.txt: types that legacy does not name (for example 0x2BC04EDF LRLE, the XML types that
/// TextResource wraps and its JSON type 0x6BF15BBE). They come after the legacy entries. An addition for a key that
/// the legacy list names is ignored.</item>
/// </list>
/// <para>Planned difference from legacy: legacy ExtList reads Extensions.txt only. Legacy gives the tag UNKN, or a
/// wrong tag, to some types that the current game data and the TS4Tools wrappers identify (issue #327). With the
/// corrections and additions, the tools show a tag for these types and not "unknown". The s4pi compatibility layer
/// (s4pi.Extensions.ExtList) reads the legacy list only, so recompiled plugins see the legacy values.</para>
///
/// <para>Legacy format: one entry per line, "0xTTTTTTTT TAG .ext", with spaces between the fields;
/// lines starting with ';' are comments; lines with fewer than two fields are skipped;
/// the "*" entry is the fallback for unknown types; duplicate keys are an error. A tab in a line that is not a
/// comment is an error too (a planned difference from legacy, see <see cref="Parse"/>).</para>
/// </remarks>
public static class ExtList
{
    private const string ResourceName = "TS4Tools.Extensions.Extensions.txt";
    private const string CorrectionsResourceName = "TS4Tools.Extensions.TS4ToolsExtensionCorrections.txt";
    private const string AdditionsResourceName = "TS4Tools.Extensions.TS4ToolsExtensions.txt";
    private const string FallbackKey = "*";

    private static readonly Lazy<Dictionary<string, IReadOnlyList<string>>> Entries = new(Load);

    /// <summary>
    /// Gets the tag and extension fields for <paramref name="resourceType"/>,
    /// or the "*" fallback entry ("UNKN", ".bnry") when the type is not listed.
    /// </summary>
    // Source: ExtList.cs lines 91-108 (the uint indexer at lines 91-94 delegates to the "0x" + X8 string key, and the
    // string indexer at lines 104-108 falls back to "*")
    public static IReadOnlyList<string> Get(uint resourceType) =>
        Entries.Value.TryGetValue($"0x{resourceType:X8}", out var parts) ? parts : Entries.Value[FallbackKey];

    /// <summary>
    /// Returns true if <paramref name="resourceType"/> has its own entry (not the fallback).
    /// </summary>
    public static bool IsKnown(uint resourceType) => Entries.Value.ContainsKey($"0x{resourceType:X8}");

    /// <summary>
    /// Gets the short tag for a resource type (e.g. "STBL"), or "UNKN" for unknown types.
    /// </summary>
    public static string GetTag(uint resourceType) => Get(resourceType)[0];

    /// <summary>
    /// Gets the file extension for a resource type (e.g. ".stbl"), or ".bnry" for unknown types.
    /// </summary>
    public static string GetExtension(uint resourceType)
    {
        var parts = Get(resourceType);
        return parts.Count > 1 ? parts[1] : Entries.Value[FallbackKey][1];
    }

    /// <summary>
    /// Gets every resource type that has its own entry, with its tag, in list order.
    /// </summary>
    // Source: legacy_references/Sims4Tools/s4pi Extras/s4piControls/ResourceTypeCombo/ResourceTypeCombo.cs
    // lines 33-43 (the type drop-down lists "TAG 0xTTTTTTTT" for every "0x" key in ExtList.Ext)
    public static IReadOnlyList<(uint ResourceType, string Tag)> KnownTypes => KnownTypeList.Value;

    private static readonly Lazy<IReadOnlyList<(uint ResourceType, string Tag)>> KnownTypeList = new(() =>
    {
        var list = new List<(uint, string)>();
        foreach (var (key, parts) in Entries.Value)
        {
            if (key.StartsWith("0x", StringComparison.Ordinal) &&
                uint.TryParse(key.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var type))
            {
                list.Add((type, parts[0]));
            }
        }
        return list;
    });

    /// <summary>
    /// Parses the legacy Extensions.txt format.
    /// </summary>
    /// <param name="reader">The text of the list.</param>
    /// <param name="source">The name of the list, for the message of an error.</param>
    /// <exception cref="InvalidOperationException">
    /// The list has two lines for one key, or a line that is not a comment has a tab.
    /// </exception>
    // Source: ExtList.cs lines 55-82
    // Planned differences from legacy, both for a list that is not valid:
    // - Legacy splits a line at spaces only, so a line whose fields are separated by tabs has one field and legacy
    //   skips it without a message (lines 66-70). The type of that line then shows as UNKN, and nothing says why.
    //   This code refuses a tab in a line that is not a comment. No list of legacy or of TS4Tools has one.
    // - The message for a second line with the same key gives the line number and the name of the list. Legacy
    //   reads one list, and its message gives the key only (lines 73-77). Three lists are read here.
    internal static Dictionary<string, IReadOnlyList<string>> Parse(TextReader reader, string source = "the list")
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var lineNumber = 0;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            if (line.StartsWith(';'))
                continue;

            if (line.Contains('\t'))
            {
                throw new InvalidOperationException(
                    $"Line {lineNumber} of {source} has a tab. Separate the fields with spaces.");
            }

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                continue;

            if (!result.TryAdd(parts[0], parts[1..]))
            {
                throw new InvalidOperationException(
                    $"Line {lineNumber} of {source} is a second entry for the key '{parts[0]}'.");
            }
        }

        return result;
    }

    /// <summary>
    /// Adds the TS4Tools entries to the legacy list: entries for keys the legacy list has are ignored, the others are
    /// appended in their file order.
    /// </summary>
    internal static Dictionary<string, IReadOnlyList<string>> Merge(
        Dictionary<string, IReadOnlyList<string>> legacy, Dictionary<string, IReadOnlyList<string>> additions)
    {
        foreach (var (key, parts) in additions)
            legacy.TryAdd(key, parts);
        return legacy;
    }

    /// <summary>
    /// Replaces the legacy entries that the TS4Tools corrections name. Each corrected entry keeps its place in the
    /// list order, because a dictionary keeps the place of a key when its value changes.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A correction names the "*" key, or a key that the legacy list does not have (such a line belongs in the
    /// additions file).
    /// </exception>
    internal static Dictionary<string, IReadOnlyList<string>> ApplyCorrections(
        Dictionary<string, IReadOnlyList<string>> legacy, Dictionary<string, IReadOnlyList<string>> corrections)
    {
        foreach (var (key, parts) in corrections)
        {
            if (key == FallbackKey)
                throw new InvalidOperationException($"ExtList correction for key '{key}': the fallback entry cannot be corrected");
            if (!legacy.ContainsKey(key))
            {
                throw new InvalidOperationException(
                    $"ExtList correction for key '{key}': the legacy list has no such entry (add it to TS4ToolsExtensions.txt)");
            }
            legacy[key] = parts;
        }
        return legacy;
    }

    /// <summary>The parsed TS4Tools corrections file, before it is applied.</summary>
    internal static Dictionary<string, IReadOnlyList<string>> LoadCorrections() => ParseEmbedded(CorrectionsResourceName);

    /// <summary>The parsed TS4Tools additions file, before merging.</summary>
    internal static Dictionary<string, IReadOnlyList<string>> LoadAdditions() => ParseEmbedded(AdditionsResourceName);

    /// <summary>The parsed legacy Extensions.txt, before merging.</summary>
    internal static Dictionary<string, IReadOnlyList<string>> LoadLegacy() => ParseEmbedded(ResourceName);

    private static Dictionary<string, IReadOnlyList<string>> ParseEmbedded(string resourceName)
    {
        using var stream = typeof(ExtList).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found");
        using var reader = new StreamReader(stream);
        return Parse(reader, resourceName);
    }

    private static Dictionary<string, IReadOnlyList<string>> Load()
    {
        var result = Merge(ApplyCorrections(LoadLegacy(), LoadCorrections()), LoadAdditions());
        if (!result.ContainsKey(FallbackKey))
            throw new InvalidOperationException("Extensions list is missing the '*' fallback entry");
        return result;
    }
}
