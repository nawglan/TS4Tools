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
/// disagrees with it in two points. The game decides each of them:</para>
/// <list type="bullet">
/// <item>MorphMaker reads one layout for every version (Sculpt.cs lines 82-94). Version 96 is shorter, so MorphMaker
/// reads past its end. This wrapper reads the version 96 layout above.</item>
/// <item>MorphMaker reads the last uint32 as a plain unknown value (Sculpt.cs line 94) and leaves the bone entries
/// unread. On write it keeps that value and writes no entries (line 170), with an object length of 121 (line 156).
/// For a resource with 2 bone entries that gives a count of 2 with no entries: damaged output. This wrapper reads the
/// value as the count of the bone entries that follow, and writes the entries that it holds.</item>
/// </list>
/// <para>The link tag follows MorphMaker: the writer derives it from the delay-load keys (Sculpt.cs line 162), as the
/// SMOD wrapper does. Every sculpt of the game holds the derived value. See <see cref="LinkTag"/>.</para>
/// <para>This wrapper also refuses data that MorphMaker reads with no check (Sculpt.cs lines 67-95): a ContexData
/// version other than 3, an object count other than 1, an object entry that does not cover the body, a body version
/// other than 96 or 176, a bone entry count that the data cannot hold, and bytes after the last field. These refusals
/// are a planned difference from legacy too. The writer computes the header again and writes only the fields of the
/// two known layouts, so it would change or drop such data without notice. All 3,542 sculpts of the game pass these
/// checks.</para>
/// <para>MorphMaker has one layout, so it has no rule for a change of version. The rule of this wrapper (see
/// <see cref="Version"/>) is a planned difference from legacy: a set to 96 refuses while a field that version 96 lacks
/// holds a value other than its absent value, so that no value is lost, and a set to 176 gives those fields the forms
/// that game data uses for "no texture" (<see cref="NoSpecularKey"/> and <see cref="NoBumpMapKey"/>).</para>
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

    /// <summary>
    /// The value of <see cref="SpecularKey"/> that means "no specular texture": the type 0xBA856C78 (RLES), group 0 and
    /// instance 0. A version 96 sculpt reads this value, a set to 176 gives it, and a set to 96 requires it.
    /// </summary>
    /// <remarks>
    /// Game data (December 2026), all 931 distinct version 176 sculpts: every one holds this type and group 0 in the
    /// key. 888 of them hold instance 0, which is the game's form of "no texture", and 43 name a texture. None holds
    /// the key 0:0:0, so this wrapper does not use 0:0:0 as the absent value. Source for the new-sculpt
    /// default: legacy_references/TS4MorphMaker/src/Sculpt.cs lines 109-111.
    /// </remarks>
    public static readonly ResourceKey NoSpecularKey = new(0xBA856C78, 0, 0);

    /// <summary>
    /// The value of <see cref="BumpMapKey"/> that means "no bump map": the type 0x00B2D882 (DDS), group 0 and instance
    /// 0. A version 96 sculpt reads this value, a set to 176 gives it, and a set to 96 requires it.
    /// </summary>
    /// <remarks>
    /// Game data (December 2026), all 931 distinct version 176 sculpts: every one holds this type and group 0 in the
    /// key. 888 of them hold instance 0, which is the game's form of "no texture", and 43 name a texture. None holds
    /// the key 0:0:0.
    /// </remarks>
    public static readonly ResourceKey NoBumpMapKey = new(0x00B2D882, 0, 0);

    private const string Name = "Sculpt";
    private const int KeySize = 16;          // ITG: instance (8) + type (4) + group (4)
    private const int BoneEntrySize = 8;     // bone hash (4) + multiplier (4)
    private const int ShortBodySize = 16 + KeySize + 1 + 2 * KeySize;                // 65
    private const int FullBodyFixedSize = 20 + 3 * KeySize + 1 + 3 * KeySize + 4;    // 121

    private uint _version = FullVersion;
    private AgeGenderFlags _ageGender;
    private SimRegion _region;
    private SimSubRegion _subRegion;
    // The link tag of the file, kept only when it is not the value that the writer derives for the delay-load keys
    // of the file, and only while those keys are present or absent as in the file (see LinkTag).
    private uint? _keptLinkTag;
    private bool _keptLinkTagHasDelayLoad;
    private ResourceKey _textureKey;
    private ResourceKey _specularKey;
    private ResourceKey _bumpMapKey;
    private byte _unknown;
    private ResourceKey _deformerMapShapeKey;
    private ResourceKey _deformerMapNormalKey;
    private ResourceKey _boneDeltaKey;
    private readonly List<SimModifierBoneEntry> _boneEntries = [];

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
    /// The body version: <see cref="FullVersion"/> (176) or <see cref="ShortVersion"/> (96).
    /// </summary>
    /// <remarks>
    /// <para>The setter takes 96 or 176 only. A set to 176 gives the fields that version 96 does not have the values
    /// that a version 96 resource reads as: <see cref="SubRegion"/> <see cref="SimSubRegion.None"/>,
    /// <see cref="NoSpecularKey"/> for <see cref="SpecularKey"/>, <see cref="NoBumpMapKey"/> for
    /// <see cref="BumpMapKey"/>, the key 0:0:0 for <see cref="BoneDeltaKey"/> (846 of the 931 version 176 sculpts of the
    /// game hold it), and no bone entries.</para>
    /// <para>A set to 96 refuses while one of those fields has another value, or while <see cref="BoneEntries"/> is not
    /// empty, so that no value is lost without notice. Set the field to its default, or remove the bone entries, first.
    /// A new sculpt holds those defaults, so it needs no other step before a set to 96.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not 96 or 176.</exception>
    /// <exception cref="InvalidOperationException">A field that version 96 does not have is not at its default.</exception>
    public uint Version
    {
        get => _version;
        set
        {
            if (value == _version)
                return;
            if (value is not (ShortVersion or FullVersion))
                throw new ArgumentOutOfRangeException(nameof(value), value,
                    $"{Name} version {value} has no verified layout (only {ShortVersion} and {FullVersion} are supported)");
            if (value == ShortVersion)
            {
                RequireShortDefault(_subRegion, SimSubRegion.None, nameof(SubRegion));
                RequireShortDefault(_specularKey, NoSpecularKey, nameof(SpecularKey));
                RequireShortDefault(_bumpMapKey, NoBumpMapKey, nameof(BumpMapKey));
                RequireShortDefault(_boneDeltaKey, default, nameof(BoneDeltaKey));
                if (_boneEntries.Count != 0)
                    throw new InvalidOperationException(
                        $"{Name} version {ShortVersion} has no bone entries, and the sculpt has {_boneEntries.Count}. Remove them first.");
            }
            // A version 96 sculpt holds the absent value in every field that it lacks (the reader and the setters keep
            // it so), so a set to 176 needs to change no field.
            _version = value;
            OnChanged();
        }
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

    /// <summary>
    /// The variant of a pet region. Version 96 has no such field: it reads as <see cref="SimSubRegion.None"/>, and the
    /// setter refuses another value.
    /// </summary>
    /// <exception cref="InvalidOperationException">The version is 96, and the value is not <see cref="SimSubRegion.None"/>.</exception>
    public SimSubRegion SubRegion
    {
        get => _subRegion;
        set => SetFull(ref _subRegion, value, SimSubRegion.None, nameof(SubRegion));
    }

    /// <summary>
    /// The link tag: <see cref="SimModifierResource.BlendGeometryLinkTag"/> (0x30000001) when
    /// <see cref="ContextData.DelayLoadKeys"/> holds a key (a BGEO), else 0 (TS4 MorphMaker <c>BgeoLinkTag</c>,
    /// Enums.cs lines 252-256). It is derived from the delay-load keys and has no setter: add or remove the BGEO key to
    /// change it.
    /// </summary>
    /// <remarks>
    /// <para>Source: legacy_references/TS4MorphMaker/src/Sculpt.cs line 162, which writes the value from the
    /// delay-load keys. All 1,305 distinct sculpts of the game (3,542 resources) hold that value (a survey of
    /// December 2026). s4pi has no code for this type.</para>
    /// <para>A file whose stored link tag is not the derived value (no game sculpt has one) keeps its value, so that a
    /// save of the unedited resource gives back its bytes, as every unedited resource must (<c>DECISIONS.md</c> D-0024
    /// records the case). The value is kept while the delay-load key list is empty or not empty as in the file. A change of
    /// that gives the derived value, because the kept value then no longer describes the keys.</para>
    /// </remarks>
    public uint LinkTag =>
        _keptLinkTag is { } kept && HasDelayLoadKeys == _keptLinkTagHasDelayLoad ? kept : DerivedLinkTag;

    private bool HasDelayLoadKeys => ContextData.DelayLoadKeys.Count > 0;

    // Source: legacy_references/TS4MorphMaker/src/Sculpt.cs line 162.
    private uint DerivedLinkTag => HasDelayLoadKeys ? SimModifierResource.BlendGeometryLinkTag : 0;

    /// <summary>The texture key (type 0x3453CF95, RLE2, in game data).</summary>
    public ResourceKey TextureKey
    {
        get => _textureKey;
        set => Set(ref _textureKey, value);
    }

    /// <summary>
    /// The specular key (type 0xBA856C78, RLES, in game data). <see cref="NoSpecularKey"/> means no texture. Version 96
    /// has no such field: it reads as <see cref="NoSpecularKey"/>, and the setter refuses another value.
    /// </summary>
    /// <exception cref="InvalidOperationException">The version is 96, and the value is not <see cref="NoSpecularKey"/>.</exception>
    public ResourceKey SpecularKey
    {
        get => _specularKey;
        set => SetFull(ref _specularKey, value, NoSpecularKey, nameof(SpecularKey));
    }

    /// <summary>
    /// The bump map key (type 0x00B2D882, DDS, in game data). <see cref="NoBumpMapKey"/> means no texture. Version 96
    /// has no such field: it reads as <see cref="NoBumpMapKey"/>, and the setter refuses another value.
    /// </summary>
    /// <exception cref="InvalidOperationException">The version is 96, and the value is not <see cref="NoBumpMapKey"/>.</exception>
    public ResourceKey BumpMapKey
    {
        get => _bumpMapKey;
        set => SetFull(ref _bumpMapKey, value, NoBumpMapKey, nameof(BumpMapKey));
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

    /// <summary>
    /// The bone delta key (type 0x0355E0A6 or 0 in game data: the key 0:0:0 means no bone delta, and 846 of the 931
    /// version 176 sculpts of the game hold it). Version 96 has no such field: it reads as the key 0:0:0, and the
    /// setter refuses another value.
    /// </summary>
    /// <exception cref="InvalidOperationException">The version is 96, and the value is not the key 0:0:0.</exception>
    public ResourceKey BoneDeltaKey
    {
        get => _boneDeltaKey;
        set => SetFull(ref _boneDeltaKey, value, default, nameof(BoneDeltaKey));
    }

    /// <summary>
    /// The bone entries (the entry type of SMOD), in file order. Version 96 has none. In game data a version 176
    /// resource has 0 or 2 entries, with the bone hashes 0x30DAC3D0 and 0xF7374DFC. The bone names of the hashes are
    /// not verified. Change the list with <see cref="AddBoneEntry"/>, <see cref="SetBoneEntry"/>,
    /// <see cref="RemoveBoneEntry"/> and <see cref="ClearBoneEntries"/>, as for <see cref="SimModifierResource.BoneEntries"/>.
    /// </summary>
    public IReadOnlyList<SimModifierBoneEntry> BoneEntries => _boneEntries;

    /// <inheritdoc/>
    public SculptResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    #region Bone entries

    /// <summary>Adds a bone entry at the end of <see cref="BoneEntries"/>.</summary>
    /// <exception cref="InvalidOperationException">The version is 96, which has no bone entries.</exception>
    public void AddBoneEntry(SimModifierBoneEntry entry)
    {
        if (_version == ShortVersion)
            throw new InvalidOperationException(
                $"{Name} version {ShortVersion} has no bone entries: set Version to {FullVersion} first");
        _boneEntries.Add(entry);
        OnChanged();
    }

    /// <summary>
    /// Replaces the bone entry at <paramref name="index"/>. The multiplier compares by its bits, so that a set of -0
    /// over 0, or of another NaN, is written.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="BoneEntries"/>.</exception>
    public void SetBoneEntry(int index, SimModifierBoneEntry entry)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _boneEntries.Count);
        if (SimModifierBoneEntry.SameBits(_boneEntries[index], entry))
            return;
        _boneEntries[index] = entry;
        OnChanged();
    }

    /// <summary>Removes the first bone entry that equals <paramref name="entry"/>.</summary>
    /// <returns>True when an entry was removed.</returns>
    public bool RemoveBoneEntry(SimModifierBoneEntry entry)
    {
        if (!_boneEntries.Remove(entry))
            return false;
        OnChanged();
        return true;
    }

    /// <summary>Removes all bone entries.</summary>
    public void ClearBoneEntries()
    {
        if (_boneEntries.Count == 0)
            return;
        _boneEntries.Clear();
        OnChanged();
    }

    #endregion

    private void Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        OnChanged();
    }

    // A field that version 96 does not have: on version 96 only its absent value is accepted (the value that the
    // reader gives it), so that the writer never drops a value.
    private void SetFull<T>(ref T field, T value, T absent, string property) where T : struct
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        if (_version == ShortVersion && !EqualityComparer<T>.Default.Equals(value, absent))
            throw new InvalidOperationException(
                $"{Name} version {ShortVersion} has no {property} field: set Version to {FullVersion} first");
        field = value;
        OnChanged();
    }

    private static void RequireShortDefault<T>(T value, T absent, string property) where T : struct
    {
        if (!EqualityComparer<T>.Default.Equals(value, absent))
            throw new InvalidOperationException(
                $"{Name} version {ShortVersion} has no {property} field: set {property} to {absent} first (it is {value})");
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A new resource gets the header of the game data (version 3, the resource's own key as the only public key)
    /// and the body defaults of the TS4 MorphMaker constructor (Sculpt.cs lines 97-117): version 176, region
    /// <see cref="SimRegion.Eyes"/>, and texture, specular and bump map keys with their types and instance 0
    /// (<see cref="NoSpecularKey"/> and <see cref="NoBumpMapKey"/> for the last two).
    /// Planned difference from legacy: s4pi has no counterpart, and MorphMaker uses the key 0:0:0 as the public key
    /// (Sculpt.cs line 100). This wrapper uses the resource's own key, because every game resource holds that.
    /// A new resource writes data that this wrapper reads back. Its link tag is 0, as it has no delay-load key.
    /// </remarks>
    protected override void InitializeDefaults()
    {
        ContextData.PublicKeys.Add(Key);
        // The writer computes the entry again; this is the value that it writes for the defaults and that MorphMaker
        // gives a new sculpt (Sculpt.cs line 104): the body at 20 + 16 + 8 = 44, with 121 bytes.
        ContextData.ObjectData.Add(new ContextObjectEntry(44, FullBodyFixedSize));
        // Source: Sculpt.cs lines 109-111 (RLE2, RLES and DDS types; Enums.cs lines 238-240).
        _textureKey = new ResourceKey(0x3453CF95, 0, 0);
        _specularKey = NoSpecularKey;
        _bumpMapKey = NoBumpMapKey;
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
        // Keep the stored link tag only when it is not the value that the writer derives (see LinkTag).
        uint linkTag = reader.ReadUInt32();
        _keptLinkTag = linkTag != DerivedLinkTag ? linkTag : null;
        _keptLinkTagHasDelayLoad = HasDelayLoadKeys;
        _textureKey = ReadKey(ref reader);
        _specularKey = full ? ReadKey(ref reader) : NoSpecularKey;
        _bumpMapKey = full ? ReadKey(ref reader) : NoBumpMapKey;
        _unknown = reader.ReadByte();
        _deformerMapShapeKey = ReadKey(ref reader);
        _deformerMapNormalKey = ReadKey(ref reader);
        _boneDeltaKey = full ? ReadKey(ref reader) : default;

        _boneEntries.Clear();
        if (full)
        {
            // The count comes from the file: check it against the bytes that remain before anything is allocated.
            int count = reader.CheckCount(reader.ReadUInt32(), BoneEntrySize, "bone entries");
            _boneEntries.Capacity = count;
            for (int i = 0; i < count; i++)
                _boneEntries.Add(new SimModifierBoneEntry(reader.ReadUInt32(), reader.ReadSingle()));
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
    /// <exception cref="InvalidOperationException"><see cref="ContextData"/> has a version that this wrapper cannot
    /// write.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Only this header layout is known. ContextData is a mutable object that no setter of this class sees, so its
        // version is checked here. The setters keep the body in line with Version: a version 96 sculpt has every field
        // of version 176 at its default and no bone entries, and the property grid cannot add a bone entry to the
        // read-only list.
        if (ContextData.Version != SupportedContextVersion)
            throw new InvalidOperationException(
                $"{Name} can only be written as ContexData version 0x{SupportedContextVersion:X} (got 0x{ContextData.Version:X}): set ContextData.Version back to {SupportedContextVersion}");

        bool full = Version == FullVersion;

        int headerSize = ContextData.HeaderAndKeysSize + ContextData.ObjectEntrySize;
        int bodySize = full ? FullBodyFixedSize + _boneEntries.Count * BoneEntrySize : ShortBodySize;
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
        WriteUInt32(span, ref offset, LinkTag); // derived from the delay-load keys (Sculpt.cs line 162), see LinkTag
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
            WriteUInt32(span, ref offset, (uint)_boneEntries.Count);
            foreach (var entry in _boneEntries)
            {
                WriteUInt32(span, ref offset, entry.BoneHash);
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], entry.Multiplier);
                offset += 4;
            }
        }

        return buffer;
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
