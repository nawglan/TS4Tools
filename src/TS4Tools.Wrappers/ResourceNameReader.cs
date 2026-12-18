// Source: legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 227-234 (ResourceName) and 742-776
//   (CreateNameMap): legacy s4pe takes the name of a resource only from the name map resources (0x0166038C) of the
//   package. Legacy has no counterpart for a name read from the data of the resource itself, see the planned difference
//   below. The layout of a clip up to its name follows legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/
//   ClipResource.cs lines 170-194 (Parse), as ClipResource.cs ports it. The name of a state machine is the name
//   attribute of its ASM root, as AsmDocument.Name reads it; the binary form is read with PackedXml.

using TS4Tools.Extensions;

namespace TS4Tools.Wrappers;

/// <summary>The kind of resource that <see cref="ResourceNameReader"/> can read a name from.</summary>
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
/// Every method validates what it reads and returns null for data that it cannot read: a damaged resource gives no
/// name and no exception. A name is at most <see cref="MaxNameLength"/> characters and has no control characters.
/// </para>
/// </remarks>
public static class ResourceNameReader
{
    /// <summary>The longest name that the reader gives. A longer value is not a name, and the reader gives null.</summary>
    public const int MaxNameLength = 1024;

    /// <summary>Animation clip.</summary>
    public const uint ClipType = ClipResource.TypeId;

    /// <summary>Animation clip header.</summary>
    public const uint ClipHeaderType = ClipHeaderResource.TypeId;

    /// <summary>Animation state machine (JAZZ), in the XML or the binary form.</summary>
    public const uint StateMachineType = TextResourceFactory.JazzTuningType;

    /// <summary>
    /// Combined tuning (<c>_XML .bnry</c>): binary, and one resource of tens of megabytes in the game. It has no name,
    /// so it is not read, though Extensions.txt tags it <c>_XML</c>.
    /// </summary>
    public const uint CombinedTuningType = 0x62E94D38;

    private static readonly Lazy<FrozenSet<uint>> TuningTypes = new(() =>
        TextResourceFactory.SupportedTypes
            .Concat(ExtList.KnownTypes.Where(t => t.Tag == "_XML").Select(t => t.ResourceType))
            .Where(t => t is not CombinedTuningType and not StateMachineType)
            .ToFrozenSet());

    /// <summary>
    /// The kind of name that a resource of <paramref name="resourceType"/> can hold. Tuning is every XML text type of
    /// <see cref="TextResourceFactory"/> and every type that Extensions.txt tags <c>_XML</c>, except combined tuning.
    /// </summary>
    public static ResourceNameSource SourceOf(uint resourceType) => resourceType switch
    {
        ClipType => ResourceNameSource.Clip,
        ClipHeaderType => ResourceNameSource.ClipHeader,
        StateMachineType => ResourceNameSource.StateMachine,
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
            or ArgumentException or OverflowException or DecoderFallbackException or IndexOutOfRangeException
            or EndOfStreamException)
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
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
            MaxCharactersFromEntities = MaxNameLength,
        };
        using var reader = XmlReader.Create(stream, settings);
        if (reader.MoveToContent() != XmlNodeType.Element) return null;
        if (rootName is not null && reader.LocalName != rootName) return null;
        return Clean(reader.GetAttribute(attribute));
    }

    /// <summary>
    /// The clip name of a clip or a clip header. The two share the layout up to the codec data (see
    /// <see cref="ClipHeaderResource"/>). From version 7 on the name follows the fixed fields; this reads only those
    /// bytes. A clip with no name there (version 6 or older, or an empty name) has its name in the codec data, and
    /// only then is the whole clip parsed, as <see cref="ClipAnimation"/> takes the name.
    /// </summary>
    private static string? ReadClipName(uint resourceType, ReadOnlyMemory<byte> data)
    {
        var span = data.Span;
        if (span.Length < 4) return null;
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(span);
        if (version >= 7)
        {
            // Source: ClipResource.cs lines 173-194: version, flags, duration (4 each), the offset quaternion (16) and
            // vector (12), then the hashes that the version adds, then the name as a 32-bit length and ASCII bytes.
            int offset = 4 + 4 + 4 + 16 + 12;
            if (version >= 5) offset += 4;
            if (version >= 10) offset += 8;
            if (version >= 11) offset += 4;
            if (span.Length < offset + 4) return null;
            int length = BinaryPrimitives.ReadInt32LittleEndian(span[offset..]);
            if (length < 0 || length > MaxNameLength || length > span.Length - offset - 4) return null;
            if (length > 0) return Clean(Encoding.ASCII.GetString(span.Slice(offset + 4, length)));
        }

        ClipResource clip = resourceType == ClipHeaderType
            ? new ClipHeaderResource(new ResourceKey(resourceType, 0, 0), data)
            : new ClipResource(new ResourceKey(resourceType, 0, 0), data);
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
