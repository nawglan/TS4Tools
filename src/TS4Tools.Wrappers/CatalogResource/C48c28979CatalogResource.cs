using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Resource type 0x48C28979 catalog resource.
/// Extends ObjectCatalogResource with unknown fields and data blobs.
/// Has version-dependent fields (DataBlob2 only present in version >= 0x19).
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/48C28979CatalogResource.cs lines 37-156
/// (versions up to 0x19). Version 0x1A is derived from S4S field names plus byte analysis verified against the
/// installed game: all 500 version 0x1A resources (catalog version 0x0B, aural properties version 5) walk to their
/// exact end. Its additions are the catalog version 10+/11+ header fields (pack flags, 9 reserved bytes, uint32
/// tags; legacy CatalogCommon.cs lines 342-389), the aural properties version 4/5 list and byte
/// (<see cref="AuralPropertiesU1"/>, <see cref="AuralPropertiesU2"/>) and <see cref="ProxyObjectKey"/>.
/// </summary>
/// <remarks>
/// The type-specific block has the same shape as the <see cref="AbstractCatalogResource"/> tail: Unknown1-4 are the
/// aural materials (version + 3 hashes), Unknown5 the aural properties version, Unknown6/7 the aural quality and
/// ambient object, DataBlob1 the unused/placement/slot fields and DataBlob2 the fallback object key. In every game
/// resource the version 0x1A additions after the header are zero (aural list count 0, aural U2 0, proxy key 0), so
/// their exact split is taken from the S4S field names (AuralProperties version 5 U1/U2, ProxyObjectKey) and the
/// layout already verified for COBJ/CCOL 0x1A; it is unverified in detail, but round-trips exactly either way.
/// </remarks>
public sealed class C48c28979CatalogResource : ObjectCatalogResource
{
    /// <summary>
    /// Type ID for 48C28979 catalog resources.
    /// </summary>
    public const uint TypeId = 0x48C28979;

    /// <summary>
    /// Version threshold for DataBlob2.
    /// </summary>
    private const uint DataBlob2VersionThreshold = 0x19;

    /// <summary>
    /// First version with the proxy object key and version-dependent aural properties.
    /// </summary>
    private const uint Version1A = 0x1A;

    /// <summary>
    /// Highest resource version this wrapper parses (0x1A verified against the installed game, see the class
    /// summary); newer versions are refused.
    /// </summary>
    public const uint MaxSupportedVersion = Version1A;

    /// <summary>
    /// Size of DataBlob1 in bytes.
    /// </summary>
    private const int DataBlob1Size = 29;

    /// <summary>
    /// Size of DataBlob2 in bytes.
    /// </summary>
    private const int DataBlob2Size = 16;

    #region Properties

    /// <summary>
    /// Unknown field 1.
    /// Source: 48C28979CatalogResource.cs line 40
    /// </summary>
    public uint Unknown1 { get; set; }

    /// <summary>
    /// Unknown field 2.
    /// Source: 48C28979CatalogResource.cs line 41
    /// </summary>
    public uint Unknown2 { get; set; }

    /// <summary>
    /// Unknown field 3.
    /// Source: 48C28979CatalogResource.cs line 42
    /// </summary>
    public uint Unknown3 { get; set; }

    /// <summary>
    /// Unknown field 4.
    /// Source: 48C28979CatalogResource.cs line 43
    /// </summary>
    public uint Unknown4 { get; set; }

    /// <summary>
    /// Unknown field 5.
    /// Source: 48C28979CatalogResource.cs line 44
    /// </summary>
    public uint Unknown5 { get; set; }

    /// <summary>
    /// Unknown field 6.
    /// Source: 48C28979CatalogResource.cs line 45
    /// </summary>
    public uint Unknown6 { get; set; }

    /// <summary>
    /// Unknown field 7.
    /// Source: 48C28979CatalogResource.cs line 46
    /// </summary>
    public uint Unknown7 { get; set; }

    /// <summary>
    /// Data blob 1 (29 bytes).
    /// Source: 48C28979CatalogResource.cs line 47
    /// </summary>
    public byte[] DataBlob1 { get; set; } = new byte[DataBlob1Size];

    /// <summary>
    /// Unknown field 8.
    /// Source: 48C28979CatalogResource.cs line 48
    /// </summary>
    public ulong Unknown8 { get; set; }

    /// <summary>
    /// Unknown field 9.
    /// Source: 48C28979CatalogResource.cs line 49
    /// </summary>
    public uint Unknown9 { get; set; }

    /// <summary>
    /// Unknown field 10.
    /// Source: 48C28979CatalogResource.cs line 50
    /// </summary>
    public uint Unknown10 { get; set; }

    /// <summary>
    /// Data blob 2 (16 bytes). Only present if Version >= 0x19.
    /// Source: 48C28979CatalogResource.cs line 52
    /// </summary>
    public byte[] DataBlob2 { get; set; } = new byte[DataBlob2Size];

    /// <summary>
    /// Unknown field 11.
    /// Source: 48C28979CatalogResource.cs line 54
    /// </summary>
    public uint Unknown11 { get; set; }

    /// <summary>
    /// Unknown uint32 list (version 0x1A+ with aural properties version 4+, i.e. <see cref="Unknown5"/> &gt;= 4):
    /// a byte count followed by that many values, written after <see cref="Unknown7"/>. Named after S4S
    /// <c>AuralProperties.U1</c>; same field as <see cref="AbstractCatalogResource.AuralPropertiesU1"/>.
    /// </summary>
    public List<uint> AuralPropertiesU1 { get; set; } = [];

    /// <summary>
    /// Unknown byte after <see cref="AuralPropertiesU1"/> (version 0x1A+ with aural properties version 5+).
    /// Named after S4S <c>AuralProperties.U2</c>; same field as <see cref="AbstractCatalogResource.AuralPropertiesU2"/>.
    /// </summary>
    public byte AuralPropertiesU2 { get; set; }

    /// <summary>
    /// Proxy object key (version 0x1A+), ITG order, written after <see cref="DataBlob2"/> (the fallback object key).
    /// Named after S4S <c>ProxyObjectKey</c>; same field as <see cref="AbstractCatalogResource.ProxyObjectKey"/>.
    /// </summary>
    public TgiReference ProxyObjectKey { get; set; } = TgiReference.Empty;

    /// <summary>
    /// Whether DataBlob2 is present based on version.
    /// </summary>
    public bool HasDataBlob2 => Version >= DataBlob2VersionThreshold;

    /// <summary>
    /// Whether the aural properties list/byte are present: version 0x1A+ with aural properties version
    /// (<see cref="Unknown5"/>) 4+. Earlier versions keep the legacy fixed layout.
    /// </summary>
    private bool HasAuralList => Version >= Version1A && Unknown5 >= 4;

    /// <inheritdoc/>
    /// <remarks>Version 0x1A resources use catalog version 0x0B (pack fields + uint32 tags).</remarks>
    protected override bool UsesVersionedCatalogHeader => Version >= Version1A;

    /// <inheritdoc/>
    protected override uint? HighestSupportedVersion => MaxSupportedVersion;

    // Version 0x1A+: Unknown5 is the aural properties version; 3 and anything above the verified maximum have no
    // verified layout for this type (see ParseTypeSpecific).
    private bool HasUnsupportedAuralVersion =>
        Version >= Version1A
        && (Unknown5 < 2 || Unknown5 == 3 || Unknown5 > AbstractCatalogResource.MaxSupportedAuralPropertiesVersion);

    #endregion

    /// <summary>
    /// Creates a new 48C28979 catalog resource.
    /// </summary>
    public C48c28979CatalogResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Refuse unverified versions before the header is read (its layout depends on the version).
        if (data.Length >= 4)
        {
            uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
            if (version > MaxSupportedVersion)
                throw new UnsupportedResourceVersionException(nameof(C48c28979CatalogResource), version, MaxSupportedVersion);
        }

        base.Parse(data);
    }

    /// <inheritdoc/>
    protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset)
    {
        // Source: 48C28979CatalogResource.cs lines 64-79
        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown2 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown4 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown5 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown6 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown7 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Version 0x1A+: Unknown5 is the aural properties version. Version 3 (extra ambience fields) and versions
        // above 5 are not verified for this type and are refused; 4/5 add the list (+ byte for 5), as in
        // AbstractCatalogResource (verified for COBJ/CCOL; all 500 CLCT 0x1A resources use version 5).
        AuralPropertiesU1 = [];
        AuralPropertiesU2 = 0;
        if (Version >= Version1A)
        {
            if (HasUnsupportedAuralVersion)
                throw new UnsupportedResourceVersionException(nameof(C48c28979CatalogResource) + " aural properties", Unknown5, AbstractCatalogResource.MaxSupportedAuralPropertiesVersion);

            if (HasAuralList)
            {
                if (offset + 1 > data.Length)
                    throw new ResourceFormatException("C48c28979CatalogResource truncated in aural properties list.");
                int count = data[offset++];
                if (count * 4 + (Unknown5 >= 5 ? 1 : 0) > data.Length - offset)
                    throw new ResourceFormatException($"C48c28979CatalogResource aural properties list count {count} exceeds the remaining {data.Length - offset} bytes.");

                AuralPropertiesU1 = new List<uint>(count);
                for (int i = 0; i < count; i++)
                {
                    AuralPropertiesU1.Add(BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]));
                    offset += 4;
                }

                if (Unknown5 >= 5)
                    AuralPropertiesU2 = data[offset++];
            }
        }

        DataBlob1 = data.Slice(offset, DataBlob1Size).ToArray();
        offset += DataBlob1Size;

        Unknown8 = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        Unknown9 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        Unknown10 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // DataBlob2 only present in version >= 0x19
        if (Version >= DataBlob2VersionThreshold)
        {
            DataBlob2 = data.Slice(offset, DataBlob2Size).ToArray();
            offset += DataBlob2Size;
        }

        // Proxy object key (version 0x1A+). No legacy equivalent; see the class remarks.
        ProxyObjectKey = TgiReference.Empty;
        if (Version >= Version1A)
        {
            if (offset + TgiReference.SerializedSize > data.Length)
                throw new ResourceFormatException("C48c28979CatalogResource truncated in proxy object key.");
            ProxyObjectKey = TgiReference.Parse(data[offset..]);
            offset += TgiReference.SerializedSize;
        }

        Unknown11 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
    }

    /// <inheritdoc/>
    protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset)
    {
        // Same gate as ParseTypeSpecific: an aural properties version the parser refuses is not written.
        if (HasUnsupportedAuralVersion)
            throw new InvalidOperationException(
                $"{nameof(C48c28979CatalogResource)} aural properties version {Unknown5} (Unknown5) has no verified layout and cannot be written.");

        // Source: 48C28979CatalogResource.cs lines 86-106
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown1);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown2);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown3);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown4);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown5);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown6);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown7);
        offset += 4;

        if (HasAuralList)
        {
            buffer[offset++] = (byte)AuralPropertiesU1.Count;
            foreach (uint value in AuralPropertiesU1)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], value);
                offset += 4;
            }

            if (Unknown5 >= 5)
                buffer[offset++] = AuralPropertiesU2;
        }

        EnsureDataBlobSize(DataBlob1, DataBlob1Size).CopyTo(buffer[offset..]);
        offset += DataBlob1Size;

        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], Unknown8);
        offset += 8;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown9);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown10);
        offset += 4;

        // DataBlob2 only present in version >= 0x19
        if (Version >= DataBlob2VersionThreshold)
        {
            EnsureDataBlobSize(DataBlob2, DataBlob2Size).CopyTo(buffer[offset..]);
            offset += DataBlob2Size;
        }

        if (Version >= Version1A)
        {
            ProxyObjectKey.WriteTo(buffer[offset..]);
            offset += TgiReference.SerializedSize;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown11);
        offset += 4;
    }

    /// <inheritdoc/>
    protected override int GetTypeSpecificSerializedSize()
    {
        // 7 uints (28) + DataBlob1 (29) + ulong (8) + 2 uints (8) + optional DataBlob2 (16) + uint (4)
        int size = 28 + DataBlob1Size + 8 + 8 + 4;

        if (Version >= DataBlob2VersionThreshold)
            size += DataBlob2Size;

        if (HasAuralList)
        {
            if (AuralPropertiesU1.Count > byte.MaxValue)
                throw new InvalidOperationException($"AuralPropertiesU1 has {AuralPropertiesU1.Count} entries; the format stores at most {byte.MaxValue}.");
            size += 1 + (AuralPropertiesU1.Count * 4) + (Unknown5 >= 5 ? 1 : 0);
        }

        if (Version >= Version1A)
            size += TgiReference.SerializedSize;

        return size;
    }

    /// <inheritdoc/>
    protected override void InitializeTypeSpecificDefaults()
    {
        Unknown1 = 0;
        Unknown2 = 0;
        Unknown3 = 0;
        Unknown4 = 0;
        Unknown5 = 0;
        Unknown6 = 0;
        Unknown7 = 0;
        DataBlob1 = new byte[DataBlob1Size];
        Unknown8 = 0;
        Unknown9 = 0;
        Unknown10 = 0;
        DataBlob2 = new byte[DataBlob2Size];
        Unknown11 = 0;
        AuralPropertiesU1 = [];
        AuralPropertiesU2 = 0;
        ProxyObjectKey = TgiReference.Empty;
    }

    /// <summary>
    /// Ensures a data blob is exactly the expected size.
    /// </summary>
    private static ReadOnlySpan<byte> EnsureDataBlobSize(byte[] blob, int expectedSize)
    {
        if (blob.Length == expectedSize)
            return blob;

        var result = new byte[expectedSize];
        blob.AsSpan(0, Math.Min(blob.Length, expectedSize)).CopyTo(result);
        return result;
    }
}
