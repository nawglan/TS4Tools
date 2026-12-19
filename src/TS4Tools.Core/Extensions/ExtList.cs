namespace TS4Tools.Extensions;

/// <summary>
/// Maps resource type IDs to their short tag (e.g. "STBL") and file extension (e.g. ".stbl").
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/ExtList.cs lines 32-82
/// Data:   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt (embedded verbatim), followed by
///         TS4ToolsExtensions.txt (types legacy does not name: 0x2BC04EDF LRLE, the XML types that TextResource
///         wraps and its JSON type 0x6BF15BBE); a type both files name keeps its legacy entry.
///
/// Legacy format: one entry per line, "0xTTTTTTTT TAG .ext", whitespace separated;
/// lines starting with ';' are comments; lines with fewer than two fields are skipped;
/// the "*" entry is the fallback for unknown types; duplicate keys are an error.
/// </remarks>
public static class ExtList
{
    private const string ResourceName = "TS4Tools.Extensions.Extensions.txt";
    private const string AdditionsResourceName = "TS4Tools.Extensions.TS4ToolsExtensions.txt";
    private const string FallbackKey = "*";

    private static readonly Lazy<Dictionary<string, IReadOnlyList<string>>> Entries = new(Load);

    /// <summary>
    /// Gets the tag and extension fields for <paramref name="resourceType"/>,
    /// or the "*" fallback entry ("UNKN", ".bnry") when the type is not listed.
    /// </summary>
    // Source: ExtList.cs lines 71-80 (uint indexer delegates to "0x" + X8 string key, falls back to "*")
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
    // Source: ExtList.cs lines 46-69
    internal static Dictionary<string, IReadOnlyList<string>> Parse(TextReader reader)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith(';'))
                continue;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                continue;

            if (!result.TryAdd(parts[0], parts[1..]))
                throw new InvalidOperationException($"ExtList already contains entry for key '{parts[0]}'");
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

    /// <summary>The parsed TS4Tools additions file, before merging.</summary>
    internal static Dictionary<string, IReadOnlyList<string>> LoadAdditions() => ParseEmbedded(AdditionsResourceName);

    /// <summary>The parsed legacy Extensions.txt, before merging.</summary>
    internal static Dictionary<string, IReadOnlyList<string>> LoadLegacy() => ParseEmbedded(ResourceName);

    private static Dictionary<string, IReadOnlyList<string>> ParseEmbedded(string resourceName)
    {
        using var stream = typeof(ExtList).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found");
        using var reader = new StreamReader(stream);
        return Parse(reader);
    }

    private static Dictionary<string, IReadOnlyList<string>> Load()
    {
        var result = Merge(LoadLegacy(), LoadAdditions());
        if (!result.ContainsKey(FallbackKey))
            throw new InvalidOperationException("Extensions list is missing the '*' fallback entry");
        return result;
    }
}
