using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// SMOD (SimModifier) resource for storing sim body modifiers.
/// Resource Type: 0xC5F6763E
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
///
/// Format:
/// - ContexData header (version, key lists)
/// - Version: uint32
/// - Gender: uint32
/// - Region: uint32 (SimRegion)
/// - LinkTag: uint32
/// - BonePoseKey: TGIBlock (ITG order, 16 bytes)
/// - DeformerMapShapeKey: TGIBlock (ITG order, 16 bytes)
/// - DeformerMapNormalKey: TGIBlock (ITG order, 16 bytes)
/// - BoneEntryCount: uint32
/// - BoneEntries: BoneEntry[] (8 bytes each)
///
/// ContexData format:
/// - Version: uint32
/// - PublicKeyCount: uint32
/// - ExternalKeyCount: uint32
/// - DelayLoadKeyCount: uint32
/// - ObjectKeyCount: uint32
/// - PublicKeys: TGIBlock[] (ITG order, 16 bytes each)
/// - ExternalKeys: TGIBlock[] (ITG order, 16 bytes each)
/// - DelayLoadKeys: TGIBlock[] (ITG order, 16 bytes each)
/// - ObjectData: ObjectDataEntry[] (8 bytes each)
/// </summary>
public sealed class SimModifierResource : TypedResource
{
    // Sizes
    private const int TgiBlockSize = 16; // Instance (8) + Type (4) + Group (4)
    private const int BoneEntrySize = 8; // BoneHash (4) + Multiplier (4)

    /// <summary>
    /// First SMOD version with a sub-region field after <see cref="Region"/>.
    /// </summary>
    /// <remarks>
    /// Not in legacy (SimModifierResource.cs lines 52-64 predate it). Real game/mod SMODs of version 144
    /// (0x90) are exactly 4 bytes longer than the legacy layout, and only with those 4 bytes skipped do the
    /// three ITG keys line up (the bone-pose key's instance then equals the resource instance).
    /// Legacy would mis-read the keys and drop the trailing 4 bytes on save.
    /// </remarks>
    public const uint SubRegionVersion = 144;

    #region Fields

    private uint _version;
    private AgeGenderFlags _gender;
    private SimRegion _region;
    private uint _subRegion;
    private uint _linkTag;
    private ResourceKey _bonePoseKey;
    private ResourceKey _deformerMapShapeKey;
    private ResourceKey _deformerMapNormalKey;
    private List<SimModifierBoneEntry> _boneEntries;

    #endregion

    #region Properties

    /// <summary>
    /// The context data header.
    /// </summary>
    public ContextData ContextData { get; private set; }

    /// <summary>
    /// The format version.
    /// </summary>
    public uint Version
    {
        get => _version;
        set
        {
            if (_version != value)
            {
                _version = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// The ages and genders the modifier is for (legacy name <c>Gender</c>). The value holds age bits as well as gender
    /// bits, for example 0x307C (teen to elder, male and female) in game data, so it is typed as
    /// <see cref="AgeGenderFlags"/>; the bytes are the same uint32.
    /// </summary>
    public AgeGenderFlags Gender
    {
        get => _gender;
        set
        {
            if (_gender != value)
            {
                _gender = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// The body region (game <c>SimRegion</c>).
    /// </summary>
    public SimRegion Region
    {
        get => _region;
        set
        {
            if (_region != value)
            {
                _region = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// The sub-region (present only when <see cref="Version"/> &gt;= <see cref="SubRegionVersion"/>).
    /// </summary>
    public uint SubRegion
    {
        get => _subRegion;
        set
        {
            if (_subRegion != value)
            {
                _subRegion = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// The link tag.
    /// </summary>
    public uint LinkTag
    {
        get => _linkTag;
        set
        {
            if (_linkTag != value)
            {
                _linkTag = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Reference to the bone pose resource.
    /// </summary>
    public ResourceKey BonePoseKey
    {
        get => _bonePoseKey;
        set
        {
            if (_bonePoseKey != value)
            {
                _bonePoseKey = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Reference to the deformer map shape resource.
    /// </summary>
    public ResourceKey DeformerMapShapeKey
    {
        get => _deformerMapShapeKey;
        set
        {
            if (_deformerMapShapeKey != value)
            {
                _deformerMapShapeKey = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// Reference to the deformer map normal resource.
    /// </summary>
    public ResourceKey DeformerMapNormalKey
    {
        get => _deformerMapNormalKey;
        set
        {
            if (_deformerMapNormalKey != value)
            {
                _deformerMapNormalKey = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// The bone entries.
    /// </summary>
    public IReadOnlyList<SimModifierBoneEntry> BoneEntries => _boneEntries;

    #endregion

    /// <summary>
    /// Creates a new SMOD resource by parsing data.
    /// </summary>
    public SimModifierResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
        _boneEntries ??= [];
        ContextData ??= new ContextData();
    }

    #region Bone Entry Management

    /// <summary>
    /// Adds a bone entry.
    /// </summary>
    public void AddBoneEntry(SimModifierBoneEntry entry)
    {
        _boneEntries.Add(entry);
        OnChanged();
    }

    /// <summary>
    /// Removes a bone entry.
    /// </summary>
    public bool RemoveBoneEntry(SimModifierBoneEntry entry)
    {
        if (_boneEntries.Remove(entry))
        {
            OnChanged();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Clears all bone entries.
    /// </summary>
    public void ClearBoneEntries()
    {
        if (_boneEntries.Count > 0)
        {
            _boneEntries.Clear();
            OnChanged();
        }
    }

    /// <summary>
    /// Sets the bone entry at the specified index.
    /// </summary>
    public void SetBoneEntry(int index, SimModifierBoneEntry entry)
    {
        if (index < 0 || index >= _boneEntries.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        _boneEntries[index] = entry;
        OnChanged();
    }

    #endregion

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Source: SimModifierResource.cs lines 52-64
        int offset = 0;

        // Parse ContexData header
        // Source: SimModifierResource.cs line 55 (shared reader: Utilities/ContextData.cs)
        ContextData = ContextData.Read(data, ref offset, "SMOD", out _);

        // Parse main resource fields
        // Source: SimModifierResource.cs lines 56-63
        if (data.Length - offset < 4)
            throw new ResourceFormatException("SMOD data too short for the version");

        _version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // gender + region + link tag (4 each), sub-region (4, v144+), three ITG keys, bone entry count (4)
        int fixedSize = 12 + (_version >= SubRegionVersion ? 4 : 0) + (3 * TgiBlockSize) + 4;
        if (data.Length - offset < fixedSize)
            throw new ResourceFormatException(
                $"SMOD data too short for its version {_version} fields: {data.Length - offset} bytes, {fixedSize} needed");

        _gender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        _region = (SimRegion)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        if (_version >= SubRegionVersion)
        {
            _subRegion = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        _linkTag = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Read TGI blocks in ITG order (Instance, Type, Group)
        // Source: SimModifierResource.cs lines 60-62
        _bonePoseKey = ReadTgiBlock(data, ref offset);
        _deformerMapShapeKey = ReadTgiBlock(data, ref offset);
        _deformerMapNormalKey = ReadTgiBlock(data, ref offset);

        // Read bone entries
        // Source: SimModifierResource.cs line 63 - BoneEntryLIst constructor
        // Source: BoneEntryLIst.Parse lines 238-243
        // The count comes from the file: check it against the bytes that remain (the length check above covers
        // the count itself).
        int boneCount = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;
        CountGuard.Check(boneCount, data.Length - offset, BoneEntrySize, "SMOD bone entry");

        // Parse bone entries
        // Source: BoneEntry.Parse lines 265-270
        _boneEntries = new List<SimModifierBoneEntry>(boneCount);
        for (int i = 0; i < boneCount; i++)
        {
            uint boneHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
            float multiplier = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;

            _boneEntries.Add(new SimModifierBoneEntry(boneHash, multiplier));
        }
    }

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
        // Source: SimModifierResource.UnParse lines 66-85

        // Calculate size
        int contextDataSize = ContextData.Size;
        int mainDataSize = 16 + (Version >= SubRegionVersion ? 4 : 0) + (3 * TgiBlockSize) + 4 + (_boneEntries.Count * BoneEntrySize);
        // 16 = Version (4) + Gender (4) + Region (4) + LinkTag (4)
        // 3 * 16 = 3 TGI blocks
        // 4 = bone count
        // boneEntries.Count * 8 = bone entries

        int totalSize = contextDataSize + mainDataSize;
        var buffer = new byte[totalSize];
        int offset = 0;

        // Write ContexData
        // Source: ContexData.UnParse lines 127-143 (shared writer: Utilities/ContextData.cs)
        ContextData.Write(buffer.AsSpan(), ref offset);

        // Write main fields
        // Source: SimModifierResource.UnParse lines 72-75
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), Version);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)Gender);
        offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)Region);
        offset += 4;
        if (Version >= SubRegionVersion)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), SubRegion);
            offset += 4;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), LinkTag);
        offset += 4;

        // Write TGI blocks
        // Source: SimModifierResource.UnParse lines 76-81
        WriteTgiBlock(buffer.AsSpan(offset), BonePoseKey);
        offset += TgiBlockSize;
        WriteTgiBlock(buffer.AsSpan(offset), DeformerMapShapeKey);
        offset += TgiBlockSize;
        WriteTgiBlock(buffer.AsSpan(offset), DeformerMapNormalKey);
        offset += TgiBlockSize;

        // Write bone entries
        // Source: BoneEntryLIst.UnParse lines 245-249
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset), _boneEntries.Count);
        offset += 4;

        foreach (var entry in _boneEntries)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), entry.BoneHash);
            offset += 4;
            BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), entry.Multiplier);
            offset += 4;
        }

        return buffer;
    }

    private static void WriteTgiBlock(Span<byte> buffer, ResourceKey key)
    {
        // ITG order: Instance (8 bytes), Type (4 bytes), Group (4 bytes)
        BinaryPrimitives.WriteUInt64LittleEndian(buffer, key.Instance);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[8..], key.ResourceType);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[12..], key.ResourceGroup);
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        ContextData = new ContextData();
        _version = 0;
        _gender = 0;
        _region = 0;
        _subRegion = 0;
        _linkTag = 0;
        _bonePoseKey = default;
        _deformerMapShapeKey = default;
        _deformerMapNormalKey = default;
        _boneEntries = [];
    }
}

/// <summary>
/// Bone entry for SMOD resources.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs lines 257-292
/// </summary>
/// <param name="BoneHash">The bone name hash.</param>
/// <param name="Multiplier">The modifier multiplier value.</param>
public readonly record struct SimModifierBoneEntry(uint BoneHash, float Multiplier);
