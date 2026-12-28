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
/// - SubRegion: uint32 (SimSubRegion), version 144 and later only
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
///
/// The object data holds exactly one entry: the position and the length of the body (from the version to the end).
/// Every SMOD of the game install (2,032 distinct contents) and of the sample mods (57) has that one entry, and TS4
/// MorphMaker writes it (legacy_references/TS4MorphMaker/src/SMOD.cs lines 136 and 140-141). An SMOD that legacy or
/// TS4Tools 0.7.0 made from an empty resource has no entry (object count 0). It is read, and the writer gives it the
/// entry, so its data changes in the object count and the added entry.
///
/// TS4 MorphMaker makes a new SMOD with ContexData version 3, one public key, the object entry (44, 72) and version
/// 0x90 (legacy_references/TS4MorphMaker/src/SMOD.cs lines 89-105). This wrapper does not use those values for an
/// empty resource: its defaults are 0, as in legacy.
/// </summary>
public sealed class SimModifierResource : TypedResource
{
    // Sizes
    private const int TgiBlockSize = 16; // Instance (8) + Type (4) + Group (4)
    private const int BoneEntrySize = 8; // BoneHash (4) + Multiplier (4)

    /// <summary>
    /// The <see cref="LinkTag"/> of an SMOD that has one delay-load key, a blend geometry (BGEO, 0x067CAA11) in all
    /// game data (TS4 MorphMaker <c>BgeoLinkTag.UseBGEO</c>, legacy_references/TS4MorphMaker/src/Enums.cs lines
    /// 252-256). An SMOD with no delay-load key has the link tag 0.
    /// </summary>
    public const uint BlendGeometryLinkTag = 0x30000001;

    /// <summary>
    /// First SMOD version with a sub-region field after <see cref="Region"/>.
    /// </summary>
    /// <remarks>
    /// Not in legacy (SimModifierResource.cs lines 52-64 predate it). Real game/mod SMODs of version 144
    /// (0x90) are exactly 4 bytes longer than the legacy layout, and only with those 4 bytes skipped do the
    /// three ITG keys line up (the bone-pose key's instance then equals the resource instance).
    /// Legacy would mis-read the keys and drop the trailing 4 bytes on save. TS4 MorphMaker reads and writes the
    /// field as <see cref="SimSubRegion"/> from version 144 on (legacy_references/TS4MorphMaker/src/SMOD.cs lines 76
    /// and 146).
    /// </remarks>
    public const uint SubRegionVersion = 144;

    #region Fields

    private uint _version;
    private AgeGenderFlags _gender;
    private SimRegion _region;
    private SimSubRegion _subRegion;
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
    /// <remarks>
    /// On write the single object entry (position, length) is recomputed from the content:
    /// <see cref="ContextData.ObjectData"/> is replaced by the entry that was written, so an edit to it does not
    /// survive.
    /// </remarks>
    public ContextData ContextData { get; private set; }

    /// <summary>
    /// The format version. Any value is accepted, as the reader accepts any version. From
    /// <see cref="SubRegionVersion"/> (144) the body holds <see cref="SubRegion"/>.
    /// </summary>
    /// <remarks>
    /// A set to a version below 144 refuses while <see cref="SubRegion"/> is not <see cref="SimSubRegion.None"/>, the
    /// value that such a version reads as, so that no value is lost without notice. A set to 144 or later gives the
    /// field the value <see cref="SimSubRegion.None"/> when it comes from a lower version.
    /// <para>
    /// Planned difference from legacy: the s4pi setter (SimModifierResource.cs line 300) takes any value, and s4pi has
    /// no sub-region field. TS4 MorphMaker writes the sub-region only from version 144 (SMOD.cs line 146), so a lower
    /// version drops its value without notice. This setter refuses that change, because the loss of a value that the
    /// user set is a defect, and <c>docs/agent-guide.md</c>, "Fields that only some versions hold", states the rule
    /// that the five wrappers with such fields share.
    /// </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">The value is below 144, and <see cref="SubRegion"/> is not
    /// <see cref="SimSubRegion.None"/>.</exception>
    public uint Version
    {
        get => _version;
        set
        {
            if (_version != value)
            {
                if (value < SubRegionVersion && _subRegion != SimSubRegion.None)
                    throw new InvalidOperationException(
                        $"SMOD version {value} has no SubRegion field (version {SubRegionVersion} and later): set SubRegion to None first (it is {_subRegion})");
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
    /// The variant of a pet region (present only when <see cref="Version"/> &gt;= <see cref="SubRegionVersion"/>).
    /// A value that is not a member of <see cref="SimSubRegion"/> is kept as it is. A version below 144 has no such
    /// field: it reads as <see cref="SimSubRegion.None"/>, and the setter refuses another value. On a new SMOD
    /// (version 0), set <see cref="Version"/> to 144 or later first.
    /// </summary>
    /// <exception cref="InvalidOperationException"><see cref="Version"/> is below 144, and the value is not
    /// <see cref="SimSubRegion.None"/>.</exception>
    public SimSubRegion SubRegion
    {
        get => _subRegion;
        set
        {
            if (_subRegion != value)
            {
                if (_version < SubRegionVersion && value != SimSubRegion.None)
                    throw new InvalidOperationException(
                        $"SMOD version {_version} has no SubRegion field: set Version to {SubRegionVersion} or later first");
                _subRegion = value;
                OnChanged();
            }
        }
    }

    /// <summary>
    /// The link tag: <see cref="BlendGeometryLinkTag"/> or 0.
    /// </summary>
    /// <remarks>
    /// In every SMOD of the game install and of the sample mods, the link tag is <see cref="BlendGeometryLinkTag"/>
    /// exactly when <see cref="ContextData"/> has one delay-load key (a BGEO), and 0 otherwise. TS4 MorphMaker derives
    /// the value from the delay-load keys when it writes (legacy_references/TS4MorphMaker/src/SMOD.cs line 147).
    /// Legacy stores it (SimModifierResource.cs lines 58 and 74), and so does this wrapper: it writes the value of this
    /// property, so a change of the delay-load keys needs a change of this property too.
    /// </remarks>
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
    /// Sets the bone entry at the specified index. The multiplier compares by its bits, so that a set of -0 over 0, or
    /// of another NaN, is written.
    /// </summary>
    public void SetBoneEntry(int index, SimModifierBoneEntry entry)
    {
        if (index < 0 || index >= _boneEntries.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        if (SimModifierBoneEntry.SameBits(_boneEntries[index], entry))
            return;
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
        ContextData = ContextData.Read(data, ref offset, "SMOD", out uint objectCount);

        // Planned difference from legacy: legacy reads any number of object entries and writes them back as they are
        // (SimModifierResource.cs lines 105-143). This wrapper reads 0 or 1 entries and refuses an entry that is not
        // the body, as the BGEO wrapper does, because it recomputes the entry on write (see Serialize). Every game and
        // mod SMOD has exactly this one entry, and TS4 MorphMaker writes it (legacy_references/TS4MorphMaker/src/SMOD.cs
        // lines 136 and 140-141).
        // A count of 0 is what legacy and TS4Tools 0.7.0 write for an SMOD made from an empty resource: the
        // from-scratch ContexData has an empty object list (legacy SimModifierResource.cs lines 49, 103 and 135-141).
        // Such an SMOD is read with the body right after the header, and the writer gives it the computed entry (a
        // repair: legacy would write the count 0 again). Two or more entries stay refused: no file is known to hold
        // them, and the writer would drop all but one.
        if (objectCount > 1)
            throw new ResourceFormatException($"SMOD ContexData object count {objectCount} is not supported (expected 0 or 1)");
        if (objectCount == 1)
        {
            var (position, length) = ContextData.ObjectData[0];
            if (position != offset || (long)position + length != data.Length)
                throw new ResourceFormatException(
                    $"SMOD body at 0x{position:X} (+{length}) does not follow the {offset}-byte header to the end of the {data.Length}-byte resource");
        }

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
            _subRegion = (SimSubRegion)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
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
        // the count itself). Planned difference from legacy: s4pi (SimModifierResource.cs lines 238-243) reads the
        // entries until the stream ends, with no check of the count. This check refuses a count that the data cannot
        // hold before it reserves memory for it. A file that s4pi reads gives the same result.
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

        // Planned difference from legacy: legacy stops after the bone list and drops any bytes after it on save
        // (SimModifierResource.cs lines 52-63). Every game and mod SMOD ends exactly after the bone list, so bytes
        // after it are refused and not lost without notice. When the object entry leaves them out, the object entry
        // check above refuses them. When the entry covers them, this check refuses them.
        if (offset != data.Length)
            throw new ResourceFormatException($"SMOD has {data.Length - offset} unexpected bytes after the bone entries");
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
        int headerSize = ContextData.HeaderAndKeysSize + ContextData.ObjectEntrySize;
        int mainDataSize = 16 + (Version >= SubRegionVersion ? 4 : 0) + (3 * TgiBlockSize) + 4 + (_boneEntries.Count * BoneEntrySize);
        // 16 = Version (4) + Gender (4) + Region (4) + LinkTag (4)
        // 3 * 16 = 3 TGI blocks
        // 4 = bone count
        // boneEntries.Count * 8 = bone entries

        var buffer = new byte[headerSize + mainDataSize];
        int offset = 0;

        // Write ContexData
        // Source: ContexData.UnParse lines 127-143 (shared writer: Utilities/ContextData.cs)
        // Planned difference from legacy: legacy writes the stored object entries (SimModifierResource.cs lines
        // 127-143), so an added bone entry or a change of Version across 144 leaves a wrong body length. This writer
        // writes one entry, the body, as TS4 MorphMaker does (legacy_references/TS4MorphMaker/src/SMOD.cs lines 136
        // and 140-141) and as all game data has it. The exposed list is made equal to the entry that is written.
        var objectEntry = new ContextObjectEntry((uint)headerSize, (uint)mainDataSize);
        ContextData.PublishObjectEntry(objectEntry);
        ContextData.WriteHeaderAndKeys(buffer.AsSpan(), ref offset, objectCount: 1);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), objectEntry.Position);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset + 4), objectEntry.Length);
        offset += ContextData.ObjectEntrySize;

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
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)SubRegion);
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
public readonly record struct SimModifierBoneEntry(uint BoneHash, float Multiplier)
{
    /// <summary>
    /// True when both entries write the same bytes: the multipliers compare by their bits, so -0 differs from 0 and
    /// two NaN values with other bits differ. The record equality takes 0 and -0 as equal, and all NaN values as
    /// equal, so a setter that used it would drop such an edit.
    /// </summary>
    internal static bool SameBits(SimModifierBoneEntry a, SimModifierBoneEntry b) =>
        a.BoneHash == b.BoneHash
        && BitConverter.SingleToInt32Bits(a.Multiplier) == BitConverter.SingleToInt32Bits(b.Multiplier);
}
