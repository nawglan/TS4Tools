using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Sculpt (SCLP, TS4 MorphMaker <c>Sculpt</c>): a CAS face or body sculpt. It names the blend geometry, the deformer
/// maps, the bone delta and the texture maps of one shape.
/// Type ID: 0x9D1AB874
/// </summary>
/// <remarks>
/// <para>Source: legacy_references/TS4MorphMaker/src/Sculpt.cs lines 67-95 (reader) and 142-171 (writer), and the
/// type in legacy_references/TS4MorphMaker/src/Enums.cs line 247. Legacy s4pi has no code for this type: it is not in
/// Extensions.txt, and s4pi registers no handler for it. The outer header is the "ContexData" block that legacy reads
/// in front of SMOD resources (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
/// lines 89-143), read and written by the shared <see cref="ContextData"/> type.</para>
/// <para>The layout was verified on all 3,542 sculpt resources of the installed game (1,305 distinct contents, game
/// version of December 2026). All have ContexData version 3, one public key (the resource's own key), no external
/// key, no delay-load key or one 0x067CAA11 (BGEO) key, and one object entry that covers the body from the end of the
/// header to the end of the data. The body has one of two versions:</para>
/// <code>
/// Body 176 (0xB0): uint32 version, uint32 ageGender, uint32 region, uint32 subRegion, uint32 linkTag,
///                  ITG textureKey, ITG specularKey, ITG bumpMapKey, uint8 unknown,
///                  ITG deformerMapShapeKey, ITG deformerMapNormalKey, ITG boneDeltaKey,
///                  uint32 boneEntryCount, (uint32 boneHash, float multiplier)[boneEntryCount]
/// Body 96 (0x60):  uint32 version, uint32 ageGender, uint32 region, uint32 linkTag,
///                  ITG textureKey, uint8 unknown, ITG deformerMapShapeKey, ITG deformerMapNormalKey
/// </code>
/// <para>Keys are in ITG order: instance (8 bytes), type (4), group (4). In game data the texture key has type
/// 0x3453CF95 (RLE2), the specular key 0xBA856C78 (RLES), the bump map key 0x00B2D882 (DDS), the deformer map keys
/// 0xDB43E069 or 0, and the bone delta key 0x0355E0A6 or 0. The unknown byte is 0 in all of them. The field names of
/// version 96 come from the types of its keys. Each version 176 resource has 0 or 2 bone entries.</para>
/// <para>Planned difference from legacy: s4pi has no counterpart, so the reference is TS4 MorphMaker, and game data
/// disagrees with it in three points. The game decides each of them:</para>
/// <list type="bullet">
/// <item>MorphMaker reads one layout for every version (Sculpt.cs lines 82-94). Version 96 is shorter, so MorphMaker
/// reads past its end. This wrapper reads the version 96 layout above.</item>
/// <item>MorphMaker reads the last uint32 as a plain unknown value (Sculpt.cs line 94) and leaves the bone entries
/// unread. On write it keeps that value and writes no entries (line 170), with an object length of 121 (line 156).
/// For a resource with 2 bone entries that gives a count of 2 with no entries: damaged output. This wrapper reads the
/// value as the count of the bone entries that follow, and writes the entries that it holds.</item>
/// <item>MorphMaker computes the link tag on write from the delay-load keys (Sculpt.cs line 162). This wrapper keeps
/// <see cref="LinkTag"/> as it was read, as the SMOD wrapper does. In game data the link tag is 0x30000001 exactly
/// when there is one delay-load key, and 0 otherwise.</item>
/// </list>
/// <para>The object entry is derived from the content: on write it is computed again, as for
/// <see cref="BlendGeometryResource"/>.</para>
/// </remarks>
public sealed class SculptResource : TypedResource
{
    /// <summary>Type ID for sculpt resources (legacy_references/TS4MorphMaker/src/Enums.cs line 247).</summary>
    public const uint TypeId = 0x9D1AB874;

    /// <summary>The only ContexData version found in game data.</summary>
    public const uint SupportedContextVersion = 3;

    /// <summary>The short body version: no sub-region, no specular, bump map or bone delta key, and no bone entries.</summary>
    public const uint ShortVersion = 0x60;

    /// <summary>The full body version (the one that TS4 MorphMaker writes, Sculpt.cs line 105).</summary>
    public const uint FullVersion = 0xB0;

    private const string Name = "Sculpt";
    private const int KeySize = 16;          // ITG: instance (8) + type (4) + group (4)
    private const int BoneEntrySize = 8;     // bone hash (4) + multiplier (4)
    private const int ShortBodySize = 16 + KeySize + 1 + 2 * KeySize;                // 65
    private const int FullBodyFixedSize = 20 + 3 * KeySize + 1 + 3 * KeySize + 4;    // 121

    private uint _version = FullVersion;
    private AgeGenderFlags _ageGender;
    private SimRegion _region;
    private SimSubRegion _subRegion;
    private uint _linkTag;
    private ResourceKey _textureKey;
    private ResourceKey _specularKey;
    private ResourceKey _bumpMapKey;
    private byte _unknown;
    private ResourceKey _deformerMapShapeKey;
    private ResourceKey _deformerMapNormalKey;
    private ResourceKey _boneDeltaKey;

    /// <summary>
    /// The ContexData header. Game data: version 3, one public key (the resource's own key), no external key, no
    /// delay-load key or one BGEO key, and one object entry that covers the body.
    /// </summary>
    /// <remarks>
    /// On write the single object entry (position, length) is computed again from the content:
    /// <see cref="ContextData.ObjectData"/> is replaced by the entry that was written, so an edit to it does not
    /// survive.
    /// </remarks>
    public ContextData ContextData { get; private set; } = new() { Version = SupportedContextVersion };

    /// <summary>
    /// The body version: <see cref="FullVersion"/> (176) or <see cref="ShortVersion"/> (96). The writer refuses any
    /// other value.
    /// </summary>
    public uint Version
    {
        get => _version;
        set => Set(ref _version, value);
    }

    /// <summary>The ages and genders the sculpt is for (the same type as <see cref="SimModifierResource.Gender"/>).</summary>
    public AgeGenderFlags AgeGender
    {
        get => _ageGender;
        set => Set(ref _ageGender, value);
    }

    /// <summary>The face or body region.</summary>
    public SimRegion Region
    {
        get => _region;
        set => Set(ref _region, value);
    }

    /// <summary>The variant of a pet region. Version 96 has no such field: there it must stay <see cref="SimSubRegion.None"/>.</summary>
    public SimSubRegion SubRegion
    {
        get => _subRegion;
        set => Set(ref _subRegion, value);
    }

    /// <summary>
    /// The link tag, kept as it was read. In game data it is 0x30000001 when <see cref="ContextData.DelayLoadKeys"/>
    /// holds one BGEO key and 0 when it holds none (TS4 MorphMaker <c>BgeoLinkTag</c>, Enums.cs lines 252-256).
    /// </summary>
    public uint LinkTag
    {
        get => _linkTag;
        set => Set(ref _linkTag, value);
    }

    /// <summary>The texture key (type 0x3453CF95, RLE2, in game data).</summary>
    public ResourceKey TextureKey
    {
        get => _textureKey;
        set => Set(ref _textureKey, value);
    }

    /// <summary>The specular key (type 0xBA856C78, RLES, in game data). Version 96 has no such field.</summary>
    public ResourceKey SpecularKey
    {
        get => _specularKey;
        set => Set(ref _specularKey, value);
    }

    /// <summary>The bump map key (type 0x00B2D882, DDS, in game data). Version 96 has no such field.</summary>
    public ResourceKey BumpMapKey
    {
        get => _bumpMapKey;
        set => Set(ref _bumpMapKey, value);
    }

    /// <summary>
    /// A byte of unknown meaning after the texture keys (TS4 MorphMaker <c>unknown7</c>, Sculpt.cs line 90). It is 0
    /// in all game data. It is kept as it was read, as the neighbouring wrappers keep their unknown fields.
    /// </summary>
    public byte Unknown
    {
        get => _unknown;
        set => Set(ref _unknown, value);
    }

    /// <summary>The deformer map shape key (type 0xDB43E069 or 0 in game data).</summary>
    public ResourceKey DeformerMapShapeKey
    {
        get => _deformerMapShapeKey;
        set => Set(ref _deformerMapShapeKey, value);
    }

    /// <summary>The deformer map normal key (type 0xDB43E069 or 0 in game data).</summary>
    public ResourceKey DeformerMapNormalKey
    {
        get => _deformerMapNormalKey;
        set => Set(ref _deformerMapNormalKey, value);
    }

    /// <summary>The bone delta key (type 0x0355E0A6 or 0 in game data). Version 96 has no such field.</summary>
    public ResourceKey BoneDeltaKey
    {
        get => _boneDeltaKey;
        set => Set(ref _boneDeltaKey, value);
    }

    /// <summary>
    /// The bone entries (the entry type of SMOD). Version 96 has none. In game data a version 176 resource has 0 or 2
    /// entries, with the bone hashes 0x30DAC3D0 and 0xF7374DFC. The bone names of the hashes are not verified.
    /// </summary>
    public List<SimModifierBoneEntry> BoneEntries { get; } = [];

    /// <inheritdoc/>
    public SculptResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        OnChanged();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A new resource gets the header of the game data (version 3, the resource's own key as the only public key)
    /// and the body defaults of the TS4 MorphMaker constructor (Sculpt.cs lines 97-117): version 176, region
    /// <see cref="SimRegion.Eyes"/>, and texture, specular and bump map keys with their types and instance 0.
    /// Planned difference from legacy: s4pi has no counterpart, and MorphMaker uses the key 0:0:0 as the public key
    /// (Sculpt.cs line 100). This wrapper uses the resource's own key, because every game resource holds that.
    /// A new resource writes data that this wrapper reads back.
    /// </remarks>
    protected override void InitializeDefaults()
    {
        ContextData.PublicKeys.Add(Key);
        // Source: Sculpt.cs lines 109-111 (RLE2, RLES and DDS types; Enums.cs lines 238-240).
        _textureKey = new ResourceKey(0x3453CF95, 0, 0);
        _specularKey = new ResourceKey(0xBA856C78, 0, 0);
        _bumpMapKey = new ResourceKey(0x00B2D882, 0, 0);
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Source: Sculpt.cs lines 69-81 (ContexData: version, four counts, ITG key lists, object list). The shared
        // reader refuses any other version before it reads the rest: it may not share this layout.
        int offset = 0;
        ContextData = ContextData.Read(data, ref offset, Name, out uint objectCount, supportedVersion: SupportedContextVersion);

        // Game data always has exactly one object: the body, right after the header, up to the end.
        if (objectCount != 1)
            throw new ResourceFormatException($"{Name} ContexData object count {objectCount} is not supported (expected 1)");
        var (position, length) = ContextData.ObjectData[0];
        if (position != offset || (long)position + length != data.Length)
            throw new ResourceFormatException(
                $"{Name} body at 0x{position:X} (+{length}) does not follow the {offset}-byte header to the end of the {data.Length}-byte resource");

        var reader = new BoundedSpanReader(data, Name) { Position = offset };

        // Source: Sculpt.cs lines 82-94, with the version 96 layout and the bone entries of game data (see the class
        // remarks for the planned differences).
        _version = reader.ReadUInt32();
        if (_version is not (ShortVersion or FullVersion))
            throw new UnsupportedResourceVersionException(Name, _version, FullVersion,
                $"{Name} version 0x{_version:X} has no verified layout (only 0x{ShortVersion:X} and 0x{FullVersion:X} are supported)");
        bool full = _version == FullVersion;

        _ageGender = (AgeGenderFlags)reader.ReadUInt32();
        _region = (SimRegion)reader.ReadUInt32();
        _subRegion = full ? (SimSubRegion)reader.ReadUInt32() : SimSubRegion.None;
        _linkTag = reader.ReadUInt32();
        _textureKey = ReadKey(ref reader);
        _specularKey = full ? ReadKey(ref reader) : default;
        _bumpMapKey = full ? ReadKey(ref reader) : default;
        _unknown = reader.ReadByte();
        _deformerMapShapeKey = ReadKey(ref reader);
        _deformerMapNormalKey = ReadKey(ref reader);
        _boneDeltaKey = full ? ReadKey(ref reader) : default;

        BoneEntries.Clear();
        if (full)
        {
            // The count comes from the file: check it against the bytes that remain before anything is allocated.
            int count = reader.CheckCount(reader.ReadUInt32(), BoneEntrySize, "bone entries");
            BoneEntries.Capacity = count;
            for (int i = 0; i < count; i++)
                BoneEntries.Add(new SimModifierBoneEntry(reader.ReadUInt32(), reader.ReadSingle()));
        }

        reader.ExpectEnd();
    }

    private static ResourceKey ReadKey(ref BoundedSpanReader reader)
    {
        // ITG order: instance, type, group (Sculpt.cs line 87, TGI.TGIsequence.ITG).
        ulong instance = reader.ReadUInt64();
        uint type = reader.ReadUInt32();
        uint group = reader.ReadUInt32();
        return new ResourceKey(type, group, instance);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">A version was set that this wrapper cannot write, or the version
    /// is 96 and a field that version 96 cannot hold is not at its default.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Only these layouts are known. Writing one under another version number would give data that Parse refuses
        // and that the game would read as a layout it is not.
        if (ContextData.Version != SupportedContextVersion || Version is not (ShortVersion or FullVersion))
            throw new InvalidOperationException(
                $"{Name} can only be written as ContexData version 0x{SupportedContextVersion:X} and body version " +
                $"0x{ShortVersion:X} or 0x{FullVersion:X} (got 0x{ContextData.Version:X} and 0x{Version:X})");

        bool full = Version == FullVersion;
        if (!full)
            RefuseFieldsOfFullVersion();

        int headerSize = ContextData.HeaderAndKeysSize + ContextData.ObjectEntrySize;
        int bodySize = full ? FullBodyFixedSize + BoneEntries.Count * BoneEntrySize : ShortBodySize;
        var buffer = new byte[headerSize + bodySize];
        var span = buffer.AsSpan();

        // Source: SimModifierResource.cs lines 127-143 (ContexData.UnParse). One object entry: the body, which starts
        // right after the header and runs to the end. It is derived from the content, so the exposed list is made
        // equal to the entry that is written. TS4 MorphMaker does the same with a fixed length (Sculpt.cs lines
        // 151 and 155-157).
        var objectEntry = new ContextObjectEntry((uint)headerSize, (uint)bodySize);
        ContextData.PublishObjectEntry(objectEntry);
        int offset = 0;
        ContextData.WriteHeaderAndKeys(span, ref offset, objectCount: 1);
        WriteUInt32(span, ref offset, objectEntry.Position);
        WriteUInt32(span, ref offset, objectEntry.Length);

        // Source: Sculpt.cs lines 158-170, with the version 96 layout and the bone entries (see the class remarks).
        WriteUInt32(span, ref offset, Version);
        WriteUInt32(span, ref offset, (uint)AgeGender);
        WriteUInt32(span, ref offset, (uint)Region);
        if (full)
            WriteUInt32(span, ref offset, (uint)SubRegion);
        WriteUInt32(span, ref offset, LinkTag);
        WriteKey(span, ref offset, TextureKey);
        if (full)
        {
            WriteKey(span, ref offset, SpecularKey);
            WriteKey(span, ref offset, BumpMapKey);
        }
        span[offset++] = Unknown;
        WriteKey(span, ref offset, DeformerMapShapeKey);
        WriteKey(span, ref offset, DeformerMapNormalKey);
        if (full)
        {
            WriteKey(span, ref offset, BoneDeltaKey);
            WriteUInt32(span, ref offset, (uint)BoneEntries.Count);
            foreach (var entry in BoneEntries)
            {
                WriteUInt32(span, ref offset, entry.BoneHash);
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], entry.Multiplier);
                offset += 4;
            }
        }

        return buffer;
    }

    /// <summary>
    /// Refuses a version 96 write that would drop a value: version 96 has no sub-region, no specular, bump map or
    /// bone delta key, and no bone entries.
    /// </summary>
    private void RefuseFieldsOfFullVersion()
    {
        string? field =
            SubRegion != SimSubRegion.None ? nameof(SubRegion) :
            SpecularKey != default ? nameof(SpecularKey) :
            BumpMapKey != default ? nameof(BumpMapKey) :
            BoneDeltaKey != default ? nameof(BoneDeltaKey) :
            BoneEntries.Count != 0 ? nameof(BoneEntries) :
            null;
        if (field is not null)
            throw new InvalidOperationException(
                $"{Name} version 0x{ShortVersion:X} has no {field} field: set it to its default, or set the version " +
                $"to 0x{FullVersion:X}");
    }

    private static void WriteUInt32(Span<byte> span, ref int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], value);
        offset += 4;
    }

    private static void WriteKey(Span<byte> span, ref int offset, ResourceKey key)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], key.Instance);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 8)..], key.ResourceType);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 12)..], key.ResourceGroup);
        offset += KeySize;
    }
}
