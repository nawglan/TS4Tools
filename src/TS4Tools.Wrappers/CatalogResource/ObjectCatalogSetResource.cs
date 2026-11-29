using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Object catalog set resource: groups catalog objects under one swatch set and points at its magalog entry.
/// Resource Type: 0xFF56010C
///
/// Source: legacy s4pi has no wrapper (and no Extensions.txt tag) for this type. The class is modelled on the
/// legacy simple catalog pattern (version + CatalogCommon + fields),
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145, with the common block of
/// CatalogCommon.cs lines 342-389 and the colour list of CatalogCommon.cs lines 709-768. Field names follow
/// Sims4Studio; the layout is derived from byte analysis and verified against the installed game, where every
/// resource of this type has resource version 0x01 and walks to its exact end. Newer versions are refused.
/// </summary>
public sealed class ObjectCatalogSetResource : SimpleCatalogResource
{
    /// <summary>
    /// Resource type ID for object catalog set resources.
    /// </summary>
    public const uint TypeId = 0xFF56010C;

    /// <summary>
    /// The resource version this wrapper reads and writes (0x01, the only version in the installed game).
    /// </summary>
    public const uint SupportedVersion = 0x01;

    /// <inheritdoc/>
    protected override uint? MaxSupportedVersion => SupportedVersion;

    /// <inheritdoc/>
    protected override uint? MinSupportedVersion => SupportedVersion;

    #region Properties

    /// <summary>
    /// Swatch grouping instance ID (S4S "PrototypeId").
    /// </summary>
    public ulong SwatchGrouping { get; set; }

    /// <summary>
    /// Color list (ARGB values).
    /// </summary>
    public ColorList Colors { get; set; } = new();

    /// <summary>
    /// Reference to the magalog resource (S4S "MagalogResource"; type 0xB91E18DB in game data).
    /// </summary>
    public TgiReference MagalogRef { get; set; }

    #endregion

    /// <summary>
    /// Creates a new object catalog set resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public ObjectCatalogSetResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: no legacy parser; field order verified against game data (pattern: CFTRResource.cs lines 115-126).
    /// </remarks>
    /// <exception cref="ResourceFormatException">The data ends inside the fields, or bytes follow the last field.</exception>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // SwatchGrouping (ulong) + colour count (byte)
        RequireBytes(data, offset, 8 + 1);
        SwatchGrouping = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        // Colors (byte count + uint values), then MagalogRef: validate the count before reading the values.
        int colorCount = data[offset];
        RequireBytes(data, offset, 1 + (colorCount * 4) + TgiReference.SerializedSize);
        Colors = ColorList.Parse(data[offset..], out int colorBytes);
        offset += colorBytes;

        // MagalogRef (ITG order, 16 bytes)
        MagalogRef = TgiReference.Parse(data[offset..]);
        offset += TgiReference.SerializedSize;

        // Legacy wrappers never hold unparsed data; bytes after the last field mean an unknown layout.
        if (offset != data.Length)
            throw new ResourceFormatException($"{nameof(ObjectCatalogSetResource)} has {data.Length - offset} bytes after the last field.");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Source: no legacy writer; mirrors <see cref="ParseTypeSpecific"/> (pattern: CFTRResource.cs lines 128-145).
    /// </remarks>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // SwatchGrouping
        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], SwatchGrouping);
        offset += 8;

        // Colors
        offset += Colors.WriteTo(buffer[offset..]);

        // MagalogRef
        MagalogRef.WriteTo(buffer[offset..]);
        offset += TgiReference.SerializedSize;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The colour list has more entries than its one-byte count can store.</exception>
    protected override int GetTypeSpecificSerializedSize()
    {
        if (Colors.Count > byte.MaxValue)
            throw new InvalidOperationException($"Colors has {Colors.Count} entries; the format stores at most {byte.MaxValue}.");

        // SwatchGrouping (8) + Colors (1 + 4 per colour) + MagalogRef (16)
        return 8 + Colors.GetSerializedSize() + TgiReference.SerializedSize;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        // The base default (SimpleCatalogResource.DefaultVersion) is above this type's only version.
        Version = SupportedVersion;
        SwatchGrouping = 0;
        Colors = new ColorList();
        MagalogRef = TgiReference.Empty;
    }

    private static void RequireBytes(ReadOnlySpan<byte> data, int offset, int count)
    {
        if (count > data.Length - offset)
            throw new ResourceFormatException($"{nameof(ObjectCatalogSetResource)} is truncated: {count} bytes needed at offset {offset}, {Math.Max(0, data.Length - offset)} available.");
    }
}
