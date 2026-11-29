// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/GEOMListResource.cs

using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// GEOM List resource containing geometry reference blocks.
/// Resource Type: 0xAC16FBEC
/// </summary>
/// <remarks>
/// Source: GEOMListResource.cs lines 32-241
/// Contains arrays of TGI keys (public, external, delay-load) and
/// reference blocks linking CAS part regions to geometry resources.
/// </remarks>
public sealed class GeomListResource : TypedResource
{
    /// <summary>Resource type identifier.</summary>
    public const uint TypeId = 0xAC16FBEC;

    private const int TgiBlockSize = 16; // Type (4) + Group (4) + Instance (8) in ITG order

    private byte[] _rawData = [];

    // Data that did not parse is written back verbatim (see Serialize), so an edit would be silently lost: refuse it.
    private readonly UnparsedDataGuard _unparsed = new();

    private void ThrowIfUnparsed() => _unparsed.ThrowIfEditing(IsValid, _rawData.Length, GetType().Name);
    private readonly List<GeomReferenceBlock> _referenceBlocks = [];

    /// <summary>
    /// The ContexData header: version, key lists and the single object entry (position, length), as read and then
    /// as last written.
    /// </summary>
    /// <remarks>
    /// Source: GEOMListResource.cs lines 63-84. On write the object entry is recomputed from the content
    /// (GEOMListResource.cs lines 112-117): <see cref="ContextData.ObjectData"/> is replaced by the entry that was
    /// written, so an edit to it does not survive. The header's object count is <see cref="ObjectCount"/>.
    /// A resource that did not parse (<see cref="IsValid"/> false) writes its original bytes, so any edit made
    /// here (version, key lists or object entries) is refused when the data is written.
    /// </remarks>
    public ContextData ContextData { get; private set; } = new();

    /// <summary>
    /// Object version.
    /// </summary>
    public uint ObjectVersion { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Object count from the header, preserved verbatim (legacy writes the parsed value back,
    /// GEOMListResource.cs lines 67 and 98; it is not the reference block count).
    /// </summary>
    public uint ObjectCount { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Reference blocks linking regions to geometry.
    /// </summary>
    public IReadOnlyList<GeomReferenceBlock> ReferenceBlocks => _referenceBlocks;

    /// <summary>
    /// Whether this resource was successfully parsed.
    /// </summary>
    public bool IsValid { get; private set; }

    /// <summary>
    /// Creates a new GeomListResource by parsing data.
    /// </summary>
    public GeomListResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        _unparsed.Parsing = true;
        try
        {
            _rawData = data.ToArray();
            ContextData = new ContextData();
            _referenceBlocks.Clear();
            IsValid = false;

            try
            {
                int offset = 0;

                // Read the header, the three key lists and the object position/length (shared reader:
                // Utilities/ContextData.cs). Exactly one object entry follows the keys whatever the object count
                // says; the count is kept verbatim.
                // Source: GEOMListResource.cs lines 63-84
                ContextData = ContextData.Read(data, ref offset, "GEOM list", out uint objectCount, objectEntries: 1);
                ObjectCount = objectCount;

                // Read object version
                // Source: GEOMListResource.cs line 85
                if (offset + 4 > data.Length)
                    return;

                ObjectVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                offset += 4;

                // Read reference block list
                // Source: GEOMListResource.cs lines 196-205
                if (offset + 4 > data.Length)
                    return;

                int blockCount = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
                offset += 4;

                if (blockCount < 0 || blockCount > 10000)
                    return;

                for (int i = 0; i < blockCount; i++)
                {
                    var block = ParseReferenceBlock(data, ref offset);
                    if (block == null)
                        return; // Parse failed
                    _referenceBlocks.Add(block);
                }

                IsValid = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                IsValid = false;
            }
    
        }
        finally
        {
            _unparsed.Parsing = false;
            // Also on the early returns above: remember the partly parsed state to detect nested edits later.
            if (!IsValid && _rawData.Length > 0)
                _unparsed.Capture(SerializeParsedState);
        }
    }

    /// <summary>
    /// Parses a single reference block.
    /// Source: GEOMListResource.cs lines 136-150
    /// </summary>
    private static GeomReferenceBlock? ParseReferenceBlock(ReadOnlySpan<byte> data, ref int offset)
    {
        // Minimum: region(4) + layer(4) + isReplacement(1) + count(4) = 13 bytes
        if (offset + 13 > data.Length)
            return null;

        var region = (CASPartRegion)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        float layer = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        offset += 4;

        bool isReplacement = data[offset] != 0;
        offset += 1;

        int tgiCount = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        if (tgiCount < 0 || tgiCount > 10000)
            return null;

        if (offset + (tgiCount * TgiBlockSize) > data.Length)
            return null;

        var tgiList = new List<ResourceKey>(tgiCount);
        for (int i = 0; i < tgiCount; i++)
        {
            var key = ReadTgiBlock(data, ref offset);
            tgiList.Add(key);
        }

        return new GeomReferenceBlock
        {
            Region = region,
            Layer = layer,
            IsReplacement = isReplacement,
            TgiList = tgiList
        };
    }

    /// <summary>
    /// Reads a TGI block in ITG order (Instance, Type, Group stored as Type, Group, Instance in file).
    /// Source: GEOMListResource.cs line 71 uses "ITG" order
    /// </summary>
    private static ResourceKey ReadTgiBlock(ReadOnlySpan<byte> data, ref int offset)
    {
        // ITG order: Instance (8 bytes), Type (4 bytes), Group (4 bytes)
        ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;

        uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        uint group = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        return new ResourceKey(type, group, instance);
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Data that did not parse is kept verbatim rather than replaced by the (partial) parsed state; an edit that
        // would be lost by that is refused.
        if (!IsValid && _rawData.Length > 0)
        {
            _unparsed.ThrowIfChanged(SerializeParsedState, GetType().Name);
            return _rawData;
        }

        return SerializeParsedState();
    }

    private ReadOnlyMemory<byte> SerializeParsedState()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Write header and the three key lists (shared writer: Utilities/ContextData.cs)
        // Source: GEOMListResource.cs lines 94-111; line 98 writes the parsed object count, not the block count
        var header = new byte[ContextData.HeaderAndKeysSize];
        int headerOffset = 0;
        ContextData.WriteHeaderAndKeys(header, ref headerOffset, ObjectCount);
        writer.Write(header);

        // Calculate and write object position, length
        // Source: GEOMListResource.cs lines 112-117
        uint objectPos = (uint)(ms.Position + 8); // After position and length fields
        // Source: GEOMListResource.cs line 113 and lines 181-191: objectLength = ReferenceBlockList.Size + 4,
        // where Size itself already starts at 4 (the count). Real game files carry the same value.
        uint objectLen = CalculateReferenceBlockListSize() + 4 + 4;

        if (!IsValid && _rawData.Length > 0)
        {
            // Unparsed data is held: the raw bytes are what gets written, and this output only serves to detect
            // edits (UnparsedDataGuard). Write the held entries so that an edit to them is detected too.
            foreach (var entry in ContextData.ObjectData)
            {
                writer.Write(entry.Position);
                writer.Write(entry.Length);
            }
        }
        else
        {
            // The object entry is derived from the content: make the exposed list equal to what is written.
            ContextData.PublishObjectEntry(new ContextObjectEntry(objectPos, objectLen));
            writer.Write(objectPos);
            writer.Write(objectLen);
        }

        writer.Write(ObjectVersion);

        // Write reference block list
        // Source: GEOMListResource.cs lines 207-214
        writer.Write(_referenceBlocks.Count);
        foreach (var block in _referenceBlocks)
        {
            WriteReferenceBlock(writer, block);
        }

        return ms.ToArray();
    }

    /// <summary>
    /// Writes a TGI block in ITG order.
    /// </summary>
    private static void WriteTgiBlock(BinaryWriter writer, ResourceKey key)
    {
        // ITG order: Instance (8), Type (4), Group (4)
        writer.Write(key.Instance);
        writer.Write(key.ResourceType);
        writer.Write(key.ResourceGroup);
    }

    /// <summary>
    /// Writes a reference block.
    /// Source: GEOMListResource.cs lines 152-162
    /// </summary>
    private static void WriteReferenceBlock(BinaryWriter writer, GeomReferenceBlock block)
    {
        writer.Write((uint)block.Region);
        writer.Write(block.Layer);
        writer.Write(block.IsReplacement);
        writer.Write(block.TgiList.Count);
        foreach (var tgi in block.TgiList)
        {
            WriteTgiBlock(writer, tgi);
        }
    }

    /// <summary>
    /// Calculates the total size of the reference block list (excluding count).
    /// Source: GEOMListResource.cs lines 183-194
    /// </summary>
    private uint CalculateReferenceBlockListSize()
    {
        uint size = 0;
        foreach (var block in _referenceBlocks)
        {
            // region(4) + layer(4) + isReplacement(1) + count(4) + tgis(16 each)
            size += 13 + (uint)(block.TgiList.Count * TgiBlockSize);
        }
        return size;
    }

    /// <summary>
    /// Adds a reference block.
    /// </summary>
    public void AddReferenceBlock(GeomReferenceBlock block)
    {
        ThrowIfUnparsed();
        _referenceBlocks.Add(block);
    }

    /// <summary>
    /// Clears all keys and reference blocks.
    /// </summary>
    public void Clear()
    {
        ThrowIfUnparsed();
        ContextData.PublicKeys.Clear();
        ContextData.ExternalKeys.Clear();
        ContextData.DelayLoadKeys.Clear();
        _referenceBlocks.Clear();
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        _rawData = [];
        ContextData = new ContextData();
        ObjectVersion = 0;
        ObjectCount = 0;
        _referenceBlocks.Clear();
        IsValid = false;
    }
}

/// <summary>
/// A reference block linking a CAS part region to geometry resources.
/// Source: GEOMListResource.cs ReferenceBlock class, lines 127-175
/// </summary>
public sealed class GeomReferenceBlock
{
    /// <summary>
    /// CAS part region this block applies to.
    /// </summary>
    public CASPartRegion Region { get; init; }

    /// <summary>
    /// Layer value for sorting.
    /// </summary>
    public float Layer { get; init; }

    /// <summary>
    /// Whether this is a replacement for existing geometry.
    /// </summary>
    public bool IsReplacement { get; init; }

    /// <summary>
    /// List of TGI references to geometry resources.
    /// </summary>
    public IReadOnlyList<ResourceKey> TgiList { get; init; } = [];
}
