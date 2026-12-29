// Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 89-230
// (ContexData with its key lists and ObjectData list). Legacy reads and writes the same header inline in
// legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/GEOMListResource.cs lines 63-86 and 94-117.
// This is the one implementation shared by the SMOD, GEOM list, BGEO and sculpt wrappers.

namespace TS4Tools.Wrappers;

/// <summary>
/// The "ContexData" header that precedes the body of several resources (SMOD, GEOM list, BGEO, sculpt).
/// </summary>
/// <remarks>
/// <code>
/// uint32 version, uint32 publicKeyCount, uint32 externalKeyCount, uint32 delayLoadKeyCount, uint32 objectCount,
/// ITG keys[public + external + delayLoad], (uint32 position, uint32 length)[objects]
/// </code>
/// Keys are stored in ITG order: instance (8 bytes), type (4), group (4).
/// </remarks>
public sealed class ContextData
{
    /// <summary>Size of the version and the four counts.</summary>
    internal const int HeaderSize = 20;

    /// <summary>Size of one ITG key.</summary>
    internal const int KeySize = 16;

    /// <summary>Size of one object entry (position + length).</summary>
    internal const int ObjectEntrySize = 8;

    /// <summary>The context data version.</summary>
    /// <remarks>
    /// The setter takes any value. Some resources check it when they write: the BGEO and the sculpt refuse a version
    /// other than 3, and the SMOD refuses a version other than 3 unless it was loaded with that version (DECISIONS.md
    /// D-0026).
    /// </remarks>
    public uint Version { get; set; }

    /// <summary>Public resource keys.</summary>
    public List<ResourceKey> PublicKeys { get; }

    /// <summary>External resource keys.</summary>
    public List<ResourceKey> ExternalKeys { get; }

    /// <summary>Delay-load resource keys.</summary>
    public List<ResourceKey> DelayLoadKeys { get; }

    /// <summary>
    /// Object entries (position and length of each object in the resource data). SMOD, GEOM list, BGEO and sculpt have one
    /// entry that is derived from the content: when they write their data they replace this list with a new one
    /// holding the entry they wrote, so an edit made here does not survive on those resources. A GEOM list that did
    /// not parse writes its original bytes instead and refuses such an edit. The sculpt also refuses a header
    /// <see cref="Version"/> other than 3, at read and at write.
    /// </summary>
    public List<ContextObjectEntry> ObjectData { get; private set; }

    /// <summary>
    /// Makes <see cref="ObjectData"/> the single entry a resource wrote. The list is swapped in one assignment and
    /// only when it differs, so reading the data of an unchanged resource changes nothing.
    /// </summary>
    internal void PublishObjectEntry(ContextObjectEntry entry)
    {
        if (ObjectData is not [var current] || current != entry)
            ObjectData = [entry];
    }

    /// <summary>Creates empty context data.</summary>
    public ContextData()
    {
        PublicKeys = [];
        ExternalKeys = [];
        DelayLoadKeys = [];
        ObjectData = [];
    }

    /// <summary>Creates context data with the specified values.</summary>
    public ContextData(
        uint version,
        List<ResourceKey> publicKeys,
        List<ResourceKey> externalKeys,
        List<ResourceKey> delayLoadKeys,
        List<ContextObjectEntry> objectData)
    {
        Version = version;
        PublicKeys = publicKeys;
        ExternalKeys = externalKeys;
        DelayLoadKeys = delayLoadKeys;
        ObjectData = objectData;
    }

    /// <summary>Encoded size of the version, the counts and the three key lists.</summary>
    internal int HeaderAndKeysSize =>
        HeaderSize + (PublicKeys.Count + ExternalKeys.Count + DelayLoadKeys.Count) * KeySize;

    /// <summary>Encoded size of the whole header, including <see cref="ObjectData"/>.</summary>
    internal int Size => HeaderAndKeysSize + ObjectData.Count * ObjectEntrySize;

    /// <summary>
    /// Reads the header at <paramref name="offset"/> and advances it past the object entries.
    /// </summary>
    /// <param name="data">The resource data.</param>
    /// <param name="offset">Where the header starts; on return, the first byte after the object entries.</param>
    /// <param name="owner">Resource name for error messages (e.g. <c>SMOD</c>).</param>
    /// <param name="objectCount">The object count stored in the header.</param>
    /// <param name="objectEntries">How many object entries to read. Defaults to <paramref name="objectCount"/>;
    /// GEOM list always has exactly one whatever the count says (GEOMListResource.cs lines 67 and 83-84).</param>
    /// <param name="supportedVersion">The only header version the resource has a verified layout for, if it has
    /// one. Any other version is refused before the counts are read, because it may not share this layout.</param>
    /// <exception cref="UnsupportedResourceVersionException">The version is not
    /// <paramref name="supportedVersion"/>.</exception>
    /// <exception cref="ResourceFormatException">The header does not fit in the data.</exception>
    internal static ContextData Read(
        ReadOnlySpan<byte> data, ref int offset, string owner, out uint objectCount,
        uint? objectEntries = null, uint? supportedVersion = null)
    {
        // Source: SimModifierResource.cs lines 106-124 (ContexData.Parse).
        if (offset < 0 || data.Length - offset < HeaderSize)
            throw new ResourceFormatException(
                $"{owner} data too short for the ContexData header: {Math.Max(data.Length - offset, 0)} bytes");

        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        if (supportedVersion is { } supported && version != supported)
            throw new UnsupportedResourceVersionException($"{owner} ContexData", version, supported,
                $"{owner} ContexData version 0x{version:X} has no verified layout (only 0x{supported:X} is supported)");

        var result = new ContextData { Version = version };
        uint publicCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]);
        uint externalCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 8)..]);
        uint delayLoadCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 12)..]);
        objectCount = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 16)..]);
        offset += HeaderSize;

        // Counts come from the file: check them against the bytes that remain before reading anything.
        long keyCount = (long)publicCount + externalCount + delayLoadCount;
        CountGuard.Check(keyCount, data.Length - offset, KeySize, $"{owner} ContexData key");
        ReadKeys(data, ref offset, publicCount, result.PublicKeys);
        ReadKeys(data, ref offset, externalCount, result.ExternalKeys);
        ReadKeys(data, ref offset, delayLoadCount, result.DelayLoadKeys);

        // Source: SimModifierResource.cs lines 152-230 (ObjectData: position, length).
        uint entries = objectEntries ?? objectCount;
        CountGuard.Check(entries, data.Length - offset, ObjectEntrySize, $"{owner} ContexData object");
        for (uint i = 0; i < entries; i++)
        {
            result.ObjectData.Add(new ContextObjectEntry(
                BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]),
                BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..])));
            offset += ObjectEntrySize;
        }

        return result;
    }

    private static void ReadKeys(ReadOnlySpan<byte> data, ref int offset, uint count, List<ResourceKey> keys)
    {
        // Source: SimModifierResource.cs lines 114-122 (TGIBlock "ITG" order).
        for (uint i = 0; i < count; i++)
        {
            ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 8)..]);
            uint group = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 12)..]);
            keys.Add(new ResourceKey(type, group, instance));
            offset += KeySize;
        }
    }

    /// <summary>
    /// Writes the version, the counts and the three key lists (<see cref="HeaderAndKeysSize"/> bytes), for
    /// resources that write their own object entry.
    /// </summary>
    /// <param name="buffer">The destination.</param>
    /// <param name="offset">Where to write; advanced past the keys.</param>
    /// <param name="objectCount">The object count to store in the header.</param>
    internal void WriteHeaderAndKeys(Span<byte> buffer, ref int offset, uint objectCount)
    {
        // Source: SimModifierResource.cs lines 127-143 (ContexData.UnParse).
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Version);
        BinaryPrimitives.WriteInt32LittleEndian(buffer[(offset + 4)..], PublicKeys.Count);
        BinaryPrimitives.WriteInt32LittleEndian(buffer[(offset + 8)..], ExternalKeys.Count);
        BinaryPrimitives.WriteInt32LittleEndian(buffer[(offset + 12)..], DelayLoadKeys.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[(offset + 16)..], objectCount);
        offset += HeaderSize;

        foreach (var keys in (ReadOnlySpan<List<ResourceKey>>)[PublicKeys, ExternalKeys, DelayLoadKeys])
        {
            foreach (var key in keys)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], key.Instance);
                BinaryPrimitives.WriteUInt32LittleEndian(buffer[(offset + 8)..], key.ResourceType);
                BinaryPrimitives.WriteUInt32LittleEndian(buffer[(offset + 12)..], key.ResourceGroup);
                offset += KeySize;
            }
        }
    }

    /// <summary>Writes the whole header, including <see cref="ObjectData"/> (<see cref="Size"/> bytes).</summary>
    /// <param name="buffer">The destination.</param>
    /// <param name="offset">Where to write; advanced past the object entries.</param>
    internal void Write(Span<byte> buffer, ref int offset)
    {
        WriteHeaderAndKeys(buffer, ref offset, (uint)ObjectData.Count);
        foreach (var entry in ObjectData)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], entry.Position);
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[(offset + 4)..], entry.Length);
            offset += ObjectEntrySize;
        }
    }
}

/// <summary>
/// One object entry of a <see cref="ContextData"/> header.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 152-184
/// </summary>
/// <param name="Position">The position of the object in the resource data.</param>
/// <param name="Length">The length of the object.</param>
public readonly record struct ContextObjectEntry(uint Position, uint Length);
