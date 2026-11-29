using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MiscResource;

/// <summary>
/// Crossblended texture resource (tag <c>CBTR</c>; Sims4Studio "CrossblendedTextureResource"): a list of texture
/// keys.
/// Type ID: 0xAEE860E4
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it. The keys are stored in the
/// "ITG" order legacy uses for key lists (e.g.
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 106-124), and the
/// count is checked the way <see cref="CountGuard"/> describes.</para>
/// <para>The type and list names follow Sims4Studio. The layout was verified against game data: every resource
/// starts with <c>CBTR</c>, has version 1 and is exactly <c>12 + 16 * count</c> bytes long.</para>
/// <code>
/// char[4] "CBTR", uint32 version (1), uint32 count,
/// (uint64 instance, uint32 type, uint32 group)[count]
/// </code>
/// <para>Other versions have no verified layout and are refused, on read and on write. Data that is shorter or
/// longer than its count describes is refused.</para>
/// </remarks>
public sealed class CrossblendedTextureResource : TypedResource
{
    /// <summary>Type ID for crossblended texture resources.</summary>
    public const uint TypeId = 0xAEE860E4;

    /// <summary>The only version found in game data.</summary>
    public const uint SupportedVersion = 1;

    /// <summary>The magic <c>CBTR</c>, read as a little-endian uint32.</summary>
    public const uint Magic = 0x52544243;

    private const int HeaderSize = 12;  // magic + version + count
    private const int KeySize = 16;     // instance + type + group

    /// <summary>Format version (1 in all game data).</summary>
    public uint Version { get; set; } = SupportedVersion;

    /// <summary>
    /// The texture keys (Sims4Studio "Textures"), in file order. Game data references image resources.
    /// </summary>
    public List<ResourceKey> Textures { get; } = [];

    /// <inheritdoc/>
    public CrossblendedTextureResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"CBTR data too short: {data.Length} bytes");

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (magic != Magic)
            throw new ResourceFormatException($"CBTR magic 0x{magic:X8} is not 'CBTR'");

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (Version != SupportedVersion)
            throw new UnsupportedResourceVersionException("CBTR", Version, SupportedVersion,
                $"CBTR version 0x{Version:X} has no verified layout (only 0x{SupportedVersion:X} is supported)");

        // The count comes from the file: check it against the bytes that remain before sizing the list.
        uint storedCount = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
        int count = CountGuard.Check(storedCount, data.Length - HeaderSize, KeySize, "CBTR texture");

        int expected = HeaderSize + count * KeySize;
        if (expected != data.Length)
            throw new ResourceFormatException(
                $"CBTR is {data.Length} bytes but its {count} textures describe {expected}");

        Textures.Clear();
        Textures.Capacity = count;
        int offset = HeaderSize;
        for (int i = 0; i < count; i++)
        {
            // Source: SimModifierResource.cs lines 114-122 (TGIBlock "ITG" order).
            ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 8)..]);
            uint group = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 12)..]);
            Textures.Add(new ResourceKey(type, group, instance));
            offset += KeySize;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version was set to one this wrapper cannot read back.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Only one layout is known. Writing it under another version number would produce data that Parse refuses.
        if (Version != SupportedVersion)
            throw new InvalidOperationException(
                $"CBTR can only be written as version 0x{SupportedVersion:X} (got 0x{Version:X})");

        var buffer = new byte[HeaderSize + Textures.Count * KeySize];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Magic);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], Version);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], Textures.Count);

        int offset = HeaderSize;
        foreach (var key in Textures)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], key.Instance);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 8)..], key.ResourceType);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 12)..], key.ResourceGroup);
            offset += KeySize;
        }

        return buffer;
    }
}
