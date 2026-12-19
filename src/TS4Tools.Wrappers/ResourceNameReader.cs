// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 227-234 (ResourceName) and 742-776
//   (CreateNameMap): legacy s4pe takes the name of a resource only from the name map resources (0x0166038C) of the
//   package. Legacy has no counterpart for a name read from the data of the resource itself, see the planned difference
//   below. The clip name is read by ClipResource.TryReadClipName, beside the port of legacy ClipResource.cs lines
//   170-194 (Parse) that it depends on. The name of a state machine is the name attribute of its ASM root, as
//   AsmDocument.Name reads it; the binary form is read with PackedXml.

using TS4Tools.Extensions;

namespace TS4Tools.Wrappers;

/// <summary>The kind of resource that <see cref="ResourceNameReader"/> can read a name from.</summary>
/// <remarks>
/// A later version can add members, for new kinds of resources that hold a name. A caller treats a value that it does
/// not know like <see cref="None"/>.
/// </remarks>
public enum ResourceNameSource
{
    /// <summary>The type holds no name that the reader knows.</summary>
    None,

    /// <summary>Tuning and other XML text: the <c>n</c> attribute of the root element.</summary>
    Tuning,

    /// <summary>A clip header (CLHD, 0xBC4A5044): the clip name. It is small and has the instance of its clip.</summary>
    ClipHeader,

    /// <summary>An animation clip (CLIP, 0x6B20C4F3): the clip name.</summary>
    Clip,

    /// <summary>An animation state machine (0x02D5DF13), XML or binary: the <c>name</c> attribute of the ASM root.</summary>
    StateMachine,
}

/// <summary>
/// Reads the name that a resource holds in its own data: the name of a tuning, a clip or a state machine.
/// </summary>
/// <remarks>
/// Planned difference from legacy: legacy s4pe shows a name in its Name column only when a name map resource of the
/// package has one for the instance (BrowserWidget.cs lines 227-234). Most mod packages hold no name map, so the
/// column was empty for them (GitHub issue 268). The application uses this reader for a resource that the name map
/// does not name. A name from the name map still wins.
/// <para>
/// Planned difference from the S4S file names of the CLI (<c>S4sName.ExtractName</c> in TS4Tools.Cli): that one is a
/// byte heuristic (the first <c>n</c> or <c>name</c> attribute in the first 4 KB, not trimmed), kept as it is because
/// it names files that users already have. This reader parses the root element only. On 28,311 XML resources of mods
/// the two differ for one, by white space around the name; the remarks of <c>ExtractName</c> give the details.
/// </para>
/// <para>
/// Every method validates what it reads and returns null for data that it cannot read: a damaged resource gives no
/// name and no exception. A name is at most <see cref="MaxNameLength"/> characters and has no control characters.
/// </para>
/// </remarks>
public static class ResourceNameReader
{
    /// <summary>The longest name that the reader gives. A longer value is not a name, and the reader gives null.</summary>
    internal const int MaxNameLength = ClipResource.MaxClipNameLength;

    /// <summary>
    /// The most characters that the XML reader reads before the root tag ends. A root tag with more (for example
    /// millions of attributes) gives no name.
    /// </summary>
    internal const long MaxXmlCharacters = 1024 * 1024;

    private static readonly XmlReaderSettings XmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
        MaxCharactersFromEntities = MaxNameLength,
        MaxCharactersInDocument = MaxXmlCharacters,
    };

    private static readonly Lazy<FrozenSet<uint>> TuningTypes = new(() =>
        TextResourceFactory.SupportedTypes
            .Concat(ExtList.KnownTypes.Where(t => t.Tag == "_XML").Select(t => t.ResourceType))
            .Where(t => t is not CombinedTuningResource.TypeId and not TextResourceFactory.JazzTuningType)
            .ToFrozenSet());

    /// <summary>
    /// The kind of name that a resource of <paramref name="resourceType"/> can hold. Tuning is every XML text type of
    /// <see cref="TextResourceFactory"/> and every type that Extensions.txt tags <c>_XML</c>, except combined tuning
    /// (binary, and one resource of tens of megabytes in the game).
    /// </summary>
    public static ResourceNameSource SourceOf(uint resourceType) => resourceType switch
    {
        ClipResource.TypeId => ResourceNameSource.Clip,
        ClipHeaderResource.TypeId => ResourceNameSource.ClipHeader,
        TextResourceFactory.JazzTuningType => ResourceNameSource.StateMachine,
        _ => TuningTypes.Value.Contains(resourceType) ? ResourceNameSource.Tuning : ResourceNameSource.None,
    };

    /// <summary>
    /// Reads the name of a resource of <paramref name="resourceType"/> from its data.
    /// </summary>
    /// <returns>The name, or null when the type holds no name, the data holds none or the data cannot be read.</returns>
    public static string? ReadName(uint resourceType, ReadOnlyMemory<byte> data)
    {
        var source = SourceOf(resourceType);
        if (source == ResourceNameSource.None || data.IsEmpty) return null;
        try
        {
            return source switch
            {
                ResourceNameSource.Tuning => ReadXmlRootAttribute(data, rootName: null, "n"),
                ResourceNameSource.StateMachine => ReadStateMachineName(data),
                ResourceNameSource.Clip or ResourceNameSource.ClipHeader => ReadClipName(resourceType, data),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is XmlException or ResourceFormatException or InvalidDataException
            or DecoderFallbackException)
        {
            // A damaged resource has no name. The caller goes on with the next resource.
            return null;
        }
    }

    /// <summary>The name of a state machine: the <c>name</c> attribute of its <c>ASM</c> root, in either form.</summary>
    private static string? ReadStateMachineName(ReadOnlyMemory<byte> data)
    {
        switch (AsmDocument.DetectForm(data.Span))
        {
            case AsmForm.Xml:
                return ReadXmlRootAttribute(data, "ASM", "name");
            case AsmForm.BinaryData:
                var root = PackedXml.DecodeRoot(data);
                return root.Name.LocalName == "ASM" ? Clean((string?)root.Attribute("name")) : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// An attribute of the root element of XML text. The reader stops at the start tag of the root, so a large
    /// document costs no more than its first bytes. A DTD is refused.
    /// </summary>
    private static string? ReadXmlRootAttribute(ReadOnlyMemory<byte> data, string? rootName, string attribute)
    {
        using var stream = MemoryMarshal.TryGetArray(data, out var segment) && segment.Array is not null
            ? new MemoryStream(segment.Array, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(data.ToArray(), writable: false);
        using var reader = XmlReader.Create(stream, XmlSettings);
        if (reader.MoveToContent() != XmlNodeType.Element) return null;
        if (rootName is not null && reader.LocalName != rootName) return null;
        return Clean(reader.GetAttribute(attribute));
    }

    /// <summary>
    /// The clip name of a clip or a clip header. The fixed fields give it for the versions with a known layout
    /// (<see cref="ClipResource.TryReadClipName"/>). An empty name there, or a version below 7, has the name in the
    /// codec data, and only then is the clip parsed, as <see cref="ClipAnimation"/> takes the name, but without the
    /// channels and frames of the codec data. A version with no verified layout gives no name: a guess would give a
    /// wrong name to every row of the instance.
    /// </summary>
    private static string? ReadClipName(uint resourceType, ReadOnlyMemory<byte> data)
    {
        if (ClipResource.TryReadClipName(data.Span, out var name) && name.Length > 0) return Clean(name);
        if (data.Length < 4) return null;
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data.Span);
        if (!ClipHeaderResource.IsSupportedVersion(version) || version < 4) return null;

        // The channels and frames of the codec data are not parsed: the name is in its header.
        ClipResource clip = resourceType == ClipHeaderResource.TypeId
            ? new ClipHeaderResource(new ResourceKey(resourceType, 0, 0), data, codecStructure: false)
            : new ClipResource(new ResourceKey(resourceType, 0, 0), data, codecStructure: false);
        if (!clip.IsValid) return null;
        return Clean(clip.ClipName.Length > 0 ? clip.ClipName : clip.CodecData.ClipName);
    }

    /// <summary>A name as it is shown: trimmed; null when it is empty, too long or holds a control character.</summary>
    private static string? Clean(string? name)
    {
        if (name is null) return null;
        name = name.Trim();
        if (name.Length == 0 || name.Length > MaxNameLength) return null;
        foreach (char c in name)
        {
            if (char.IsControl(c)) return null;
        }
        return name;
    }
}
