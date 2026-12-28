// Source: legacy s4pi has no wrapper for this type (legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt
// line 163 lists it only as UNKN .bnry). The field names, the writer and the enums come from TS4 MorphMaker:
// legacy_references/TS4MorphMaker/src/HOTC.cs lines 59-79 (read), 102-122 (write), 124-135 (ReplaceSmodInstance),
// 137-189 (Slider) and 191-225 (HotSpotLevel, ViewAngle, RestrictToGender, SliderCursor).

using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// One entry of <see cref="SimHotspotControlResource.Items"/> (Sims4Studio <c>Items</c>, TS4 MorphMaker <c>Slider</c>):
/// four sim modifiers and their settings.
/// </summary>
/// <remarks>
/// The names <see cref="ViewAngles"/> and <see cref="Flip"/> come from TS4 MorphMaker (HOTC.cs lines 139-146). Game data
/// confirms the value ranges (1 to 63, and 0 or 1), not each meaning.
/// </remarks>
/// <param name="ViewAngles">
/// TS4 MorphMaker <c>Angle</c>, Sims4Studio <c>U1</c>: the camera views in which the item applies (1 to 63 in game data).
/// A value outside <see cref="HotspotViewAngles"/> is kept as it is.
/// </param>
/// <param name="Flip">
/// TS4 MorphMaker <c>Flip</c>, Sims4Studio <c>U2</c>: 1 reverses the directions in the left profile view (TS4
/// MorphMaker comment), 0 does not (0 or 1 in game data). TS4 MorphMaker reads it as a Boolean. This wrapper keeps the
/// byte, so that any other value round-trips.
/// </param>
/// <param name="Unknown3">TS4 MorphMaker <c>unknown7[0]</c>, Sims4Studio <c>F1</c>: first float (1 in most game data;
/// meaning not established). TS4 MorphMaker makes a new item with 1.</param>
/// <param name="Unknown4">TS4 MorphMaker <c>unknown7[1]</c>, Sims4Studio <c>F2</c>: second float (1 in most game data;
/// meaning not established). TS4 MorphMaker makes a new item with 1.</param>
/// <param name="ModifierInstanceId1">Sims4Studio <c>ModifierInstanceId1</c>: instance id of a sim modifier (0xC5F6763E),
/// or 0. TS4 MorphMaker calls the four ids left, right, up and down (not verified).</param>
/// <param name="ModifierInstanceId2">Sims4Studio <c>ModifierInstanceId2</c>: instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="ModifierInstanceId3">Sims4Studio <c>ModifierInstanceId3</c>: instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="ModifierInstanceId4">Sims4Studio <c>ModifierInstanceId4</c>: instance id of a sim modifier (0xC5F6763E), or 0.</param>
public readonly record struct SimHotspotControlItem(
    HotspotViewAngles ViewAngles,
    byte Flip,
    float Unknown3,
    float Unknown4,
    ulong ModifierInstanceId1,
    ulong ModifierInstanceId2,
    ulong ModifierInstanceId3,
    ulong ModifierInstanceId4)
{
    /// <summary>Serialized size in bytes.</summary>
    public const int Size = 42;
}

/// <summary>
/// Sim hotspot control (Sims4Studio <c>SimHotspotControlResource</c>, TS4 MorphMaker <c>HOTC</c>): one clickable area of
/// a sim in Create a Sim, with the sim modifiers that dragging it applies.
/// Type ID: 0x8B18FF6E
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 163 lists it only as <c>UNKN .bnry</c>. TS4 MorphMaker reads and writes it
/// (legacy_references/TS4MorphMaker/src/HOTC.cs lines 59-79 and 102-122), and the field names come from there.</para>
/// <para>The layout was verified against every resource of this type in the game install (2,226 resources, 839
/// distinct contents, none empty). Three versions exist:</para>
/// <code>
/// uint32 version (11, 14 or 15), uint32 ageGenderFlags,
/// version 14 and 15: uint32 species,
/// version 15 only:   uint32 occultTypes,
/// uint8 level, uint8 colorId, uint8 cursor, uint32 region,
/// version 14 and 15: uint32 subRegion, uint8 restrictToGender,
/// uint64 casHotSpotAtlasKey, uint32 unknown6,
/// uint8 itemCount, itemCount times: uint8 viewAngles, uint8 flip, float, float, uint64 modifier x 4 (42 bytes)
/// </code>
/// <para>The layout of TS4 MorphMaker splits the bytes in the same way, and it reads all 503 distinct version 15 and
/// all 161 distinct version 14 resources of the game to the exact end. Game data confirms the value ranges of the
/// fields that TS4 MorphMaker names (each property gives them), not each meaning.</para>
/// <para>Planned difference from legacy (TS4 MorphMaker, the reference for this format): TS4 MorphMaker reads the
/// species, the sub-region and the gender restriction with no version check (HOTC.cs lines 63, 69 and 70), so it fails
/// on 173 of the 175 distinct version 11 resources of the game. This wrapper reads version 11 without those fields,
/// which reads all of them to the exact end.</para>
/// <para>The names <see cref="AgeGenderFlags"/>, <see cref="Species"/>, <see cref="OccultTypes"/> and
/// <see cref="CasHotSpotAtlasKey"/> come from the Sims4Studio exports of 2 version 15 resources
/// (<c>8B18FF6E:00000000:0000000000001FFB</c>, "ChinHotspotControl", and <c>8B18FF6E:00000000:0000000000002029</c>,
/// "ForeheadHotspotControl"). Sims4Studio shows the 12 bytes between <see cref="OccultTypes"/> and
/// <see cref="CasHotSpotAtlasKey"/> as three uint32 (<c>U2</c>, <c>U3</c>, <c>U4</c>), which do not match the fields:
/// version 11 has only 7 bytes there.</para>
/// <para>The writer builds the bytes from the properties at each read of <c>Data</c>, in the order of TS4 MorphMaker
/// (HOTC.cs lines 102-122) and with the version checks of the reader, so an unchanged resource writes its original
/// bytes. The setters refuse a value that the version cannot hold (see <see cref="Version"/>), so the written data
/// always reads again.</para>
/// <para>Other versions have no verified layout and are refused. A resource of length 0 is valid and stays empty until
/// <see cref="Version"/> is set: each other setter and each item method refuses an edit of an empty resource, because
/// an empty resource writes no bytes.</para>
/// </remarks>
public sealed class SimHotspotControlResource : TypedResource
{
    /// <summary>Type ID for sim hotspot controls.</summary>
    public const uint TypeId = 0x8B18FF6E;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version11 = 11;

    /// <summary>The middle version found in game data.</summary>
    public const uint Version14 = 14;

    /// <summary>The newest version found in game data.</summary>
    public const uint Version15 = 15;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version15;

    /// <summary>The most items that the one-byte item count can hold.</summary>
    public const int MaxItemCount = byte.MaxValue;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version11, Version14, Version15];

    // The species that a raise to version 14 or 15 gives, and the value that a lower to version 11 requires. Every
    // version 14 and 15 hotspot of the game holds a species from 1 to 6 (none holds 0, Species.Invalid). TS4 MorphMaker
    // has no constructor for a new hotspot control, so the default is the one of a new TS4 MorphMaker CAS preset
    // (legacy_references/TS4MorphMaker/src/CPRE.cs line 130), as CasPresetResource uses for the same field.
    private const Species DefaultSpecies = global::TS4Tools.Wrappers.CasPartResource.Species.Human;

    private uint _version;
    private AgeGenderFlags _ageGenderFlags;
    private Species? _species;
    private OccultType? _occultTypes;
    private HotspotLevel _level;
    private byte _colorId;
    private HotspotCursor _cursor;
    private SimRegion _region;
    private SimSubRegion? _subRegion;
    private HotspotGenderRestriction? _restrictToGender;
    private ulong _casHotSpotAtlasKey;
    private uint _unknown6;
    private List<SimHotspotControlItem> _items = [];

    /// <summary>True when the resource holds no data (<see cref="Version"/> is 0).</summary>
    public bool IsEmpty => _version == 0;

    /// <summary>
    /// Format version (11, 14 or 15); 0 when empty.
    /// </summary>
    /// <remarks>
    /// <para>The setter takes 11, 14 or 15 only. Setting it on an empty resource starts a new resource with every
    /// field 0 (except <see cref="Species"/>, see below) and no items.</para>
    /// <para>A field that the new version adds gets a default: <see cref="Species"/> <see cref="Species.Human"/>,
    /// and <see cref="SubRegion"/> and <see cref="RestrictToGender"/> (from version 14) and <see cref="OccultTypes"/>
    /// (version 15) 0. The fields that the new version does not have become null, and the setter refuses the change
    /// while one of them is not at that default, so that no value is lost without notice.</para>
    /// <para>Planned difference from legacy: s4pi has no code for this type, so TS4 MorphMaker is the reference. Its
    /// version is a public field with no rule for a change, and its writer (HOTC.cs lines 101-121) writes the species,
    /// the sub-region and the gender restriction for every version, so a version 11 resource that it writes does not
    /// read again. This setter refuses a change that loses a value, and the other setters refuse a value that the
    /// version cannot hold at once. The default <see cref="Species.Human"/> follows game data: every version 14 and 15
    /// hotspot of the game holds a species, none holds 0. <c>docs/agent-guide.md</c>, "Fields that only some versions
    /// hold", states the rule that the five wrappers with such fields share.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not 11, 14 or 15.</exception>
    /// <exception cref="InvalidOperationException">A field that the new version does not have is not at its
    /// default.</exception>
    public uint Version
    {
        get => _version;
        set
        {
            if (value == _version)
                return;
            if (!SupportedVersions.Contains(value))
                throw new ArgumentOutOfRangeException(nameof(value), value,
                    $"Sim hotspot control version {value} has no verified layout (only 11, 14 and 15 are supported)");
            if (value < Version14)
            {
                RequireDefault(_species, DefaultSpecies, nameof(Species), value);
                RequireDefault(_subRegion, default, nameof(SubRegion), value);
                RequireDefault(_restrictToGender, default, nameof(RestrictToGender), value);
            }
            if (value < Version15)
                RequireDefault(_occultTypes, default, nameof(OccultTypes), value);

            _species = value >= Version14 ? _species ?? DefaultSpecies : null;
            _subRegion = value >= Version14 ? _subRegion ?? 0 : null;
            _restrictToGender = value >= Version14 ? _restrictToGender ?? 0 : null;
            _occultTypes = value >= Version15 ? _occultTypes ?? 0 : null;
            _version = value;
            OnChanged();
        }
    }

    /// <summary>
    /// Sims4Studio <c>AgeGenderFlags</c>, TS4 MorphMaker <c>AgeFrame</c>: the ages and genders the hotspot is for.
    /// </summary>
    public AgeGenderFlags AgeGenderFlags
    {
        get => _ageGenderFlags;
        set => Set(ref _ageGenderFlags, value);
    }

    /// <summary>
    /// Sims4Studio <c>Species</c>, versions 14 and 15: 1 is <see cref="Species.Human"/> (1 to 6 in game
    /// data; Sims4Studio shows the text, "LargeDog" for the game's <see cref="Species.Dog"/>); null in
    /// version 11.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null and the version has the field.</exception>
    /// <exception cref="InvalidOperationException">The value is not null and the version does not have the field.</exception>
    public Species? Species
    {
        get => _species;
        set => SetVersioned(ref _species, value, Version14, nameof(Species));
    }

    /// <summary>
    /// Sims4Studio <c>OccultTypes</c>, TS4 MorphMaker <c>Occult</c>, version 15 only: occult flags (0 or 32,
    /// <see cref="OccultType.Werewolf"/>, in game data; Sims4Studio shows 0 as no occult); null in versions 11 and 14.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null and the version has the field.</exception>
    /// <exception cref="InvalidOperationException">The value is not null and the version does not have the field.</exception>
    public OccultType? OccultTypes
    {
        get => _occultTypes;
        set => SetVersioned(ref _occultTypes, value, Version15, nameof(OccultTypes));
    }

    /// <summary>
    /// TS4 MorphMaker <c>Level</c>: the level of the hotspot (0, 1 or 2 in game data). A value outside
    /// <see cref="HotspotLevel"/> is kept as it is.
    /// </summary>
    public HotspotLevel Level
    {
        get => _level;
        set => Set(ref _level, value);
    }

    /// <summary>
    /// TS4 MorphMaker <c>ColorID</c> (field <c>sliderID</c>): the shade of the hotspot area in the hotspot texture
    /// (<see cref="CasHotSpotAtlasKey"/>), a multiple of 10 from 10 to 250 in game data. The meaning is that of TS4
    /// MorphMaker and is not verified.
    /// </summary>
    public byte ColorId
    {
        get => _colorId;
        set => Set(ref _colorId, value);
    }

    /// <summary>
    /// TS4 MorphMaker <c>Cursor</c>: the mouse cursor over the hotspot (0 to 5 in game data). A value outside
    /// <see cref="HotspotCursor"/> is kept as it is.
    /// </summary>
    public HotspotCursor Cursor
    {
        get => _cursor;
        set => Set(ref _cursor, value);
    }

    /// <summary>
    /// TS4 MorphMaker <c>Region</c>: the face or body region of the hotspot, numbered as
    /// <see cref="CasPresetResource.Region"/> (0 to 34 in game data; 4 in the chin hotspot, 6 in the forehead hotspot).
    /// Sims4Studio does not show it: the uint32 starts at the last byte of its <c>U2</c>.
    /// </summary>
    public SimRegion Region
    {
        get => _region;
        set => Set(ref _region, value);
    }

    /// <summary>
    /// TS4 MorphMaker <c>SubRegion</c>, versions 14 and 15: the variant of a pet region (0 to 6 in game data); null in
    /// version 11. A value outside <see cref="SimSubRegion"/> is kept as it is.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null and the version has the field.</exception>
    /// <exception cref="InvalidOperationException">The value is not null and the version does not have the field.</exception>
    public SimSubRegion? SubRegion
    {
        get => _subRegion;
        set => SetVersioned(ref _subRegion, value, Version14, nameof(SubRegion));
    }

    /// <summary>
    /// TS4 MorphMaker <c>RestricttoGender</c>, versions 14 and 15: the gender that the hotspot is for (0, 1 or 2 in game
    /// data); null in version 11. A value outside <see cref="HotspotGenderRestriction"/> is kept as it is.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null and the version has the field.</exception>
    /// <exception cref="InvalidOperationException">The value is not null and the version does not have the field.</exception>
    public HotspotGenderRestriction? RestrictToGender
    {
        get => _restrictToGender;
        set => SetVersioned(ref _restrictToGender, value, Version14, nameof(RestrictToGender));
    }

    /// <summary>
    /// Sims4Studio <c>CASHotSpotAtlasKey</c>, TS4 MorphMaker <c>TextureReference</c>: instance id of an image
    /// (0x00B2D882), or 0.
    /// </summary>
    public ulong CasHotSpotAtlasKey
    {
        get => _casHotSpotAtlasKey;
        set => Set(ref _casHotSpotAtlasKey, value);
    }

    /// <summary>
    /// Sims4Studio <c>U5</c>, TS4 MorphMaker <c>unknown4</c> (0 to 30 in game data; meaning not established).
    /// </summary>
    public uint Unknown6
    {
        get => _unknown6;
        set => Set(ref _unknown6, value);
    }

    /// <summary>
    /// Sims4Studio <c>Items</c>, TS4 MorphMaker <c>sliderDescriptions</c>, in file order (0 to 4 in game data). Change
    /// the list with <see cref="AddItem"/>, <see cref="SetItem"/>, <see cref="RemoveItem"/>, <see cref="ClearItems"/> and
    /// <see cref="ReplaceModifierInstance"/>.
    /// </summary>
    public IReadOnlyList<SimHotspotControlItem> Items => _items;

    /// <inheritdoc/>
    public SimHotspotControlResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    #region Item Management

    /// <summary>Adds an item at the end of <see cref="Items"/>.</summary>
    /// <exception cref="InvalidOperationException">The resource is empty, or <see cref="Items"/> holds
    /// <see cref="MaxItemCount"/> items.</exception>
    public void AddItem(SimHotspotControlItem item)
    {
        EnsureNotEmpty();
        if (_items.Count >= MaxItemCount)
            throw new InvalidOperationException($"A sim hotspot control holds at most {MaxItemCount} items");
        _items.Add(item);
        OnChanged();
    }

    /// <summary>
    /// Replaces the item at <paramref name="index"/>. The floats compare by their bits, so that a set of -0 over 0, or
    /// of another NaN, is written.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="Items"/>.</exception>
    public void SetItem(int index, SimHotspotControlItem item)
    {
        if (index < 0 || index >= _items.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        // The record equality takes 0 and -0 as equal, and all NaN values as equal, so it would drop such an edit.
        if (SameBits(_items[index], item))
            return;
        _items[index] = item;
        OnChanged();
    }

    /// <summary>Removes the first item equal to <paramref name="item"/>.</summary>
    /// <returns>True when an item was removed.</returns>
    public bool RemoveItem(SimHotspotControlItem item)
    {
        if (!_items.Remove(item))
            return false;
        OnChanged();
        return true;
    }

    /// <summary>Removes all items.</summary>
    public void ClearItems()
    {
        if (_items.Count == 0)
            return;
        _items.Clear();
        OnChanged();
    }

    /// <summary>
    /// Replaces each sim modifier instance id <paramref name="oldInstance"/> of the items with
    /// <paramref name="newInstance"/>, as TS4 MorphMaker <c>ReplaceSmodInstance</c> does (HOTC.cs lines 124-135). An id
    /// of 0 (no modifier) is never replaced.
    /// </summary>
    /// <returns>The number of ids replaced.</returns>
    public int ReplaceModifierInstance(ulong oldInstance, ulong newInstance)
    {
        if (oldInstance == 0 || oldInstance == newInstance)
            return 0;
        int replaced = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var updated = item with
            {
                ModifierInstanceId1 = Replace(item.ModifierInstanceId1),
                ModifierInstanceId2 = Replace(item.ModifierInstanceId2),
                ModifierInstanceId3 = Replace(item.ModifierInstanceId3),
                ModifierInstanceId4 = Replace(item.ModifierInstanceId4),
            };
            _items[i] = updated;
        }
        if (replaced > 0)
            OnChanged();
        return replaced;

        ulong Replace(ulong id)
        {
            if (id != oldInstance)
                return id;
            replaced++;
            return newInstance;
        }
    }

    #endregion

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks). Field order: TS4 MorphMaker HOTC.cs lines 59-79, with
        // the version checks of game data for version 11 (planned difference from legacy, see class remarks).
        var reader = new BoundedSpanReader(data, "Sim hotspot control");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Sim hotspot control", version, MaxSupportedVersion);

        var ageGenderFlags = (AgeGenderFlags)reader.ReadUInt32();
        Species? species = version >= Version14 ? (Species)reader.ReadUInt32() : null;
        OccultType? occultTypes = version >= Version15 ? (OccultType)reader.ReadUInt32() : null;
        var level = (HotspotLevel)reader.ReadByte();
        byte colorId = reader.ReadByte();
        var cursor = (HotspotCursor)reader.ReadByte();
        var region = (SimRegion)reader.ReadUInt32();
        SimSubRegion? subRegion = null;
        HotspotGenderRestriction? restrictToGender = null;
        if (version >= Version14)
        {
            subRegion = (SimSubRegion)reader.ReadUInt32();
            restrictToGender = (HotspotGenderRestriction)reader.ReadByte();
        }
        ulong atlasKey = reader.ReadUInt64();
        uint unknown6 = reader.ReadUInt32();

        // Source: TS4 MorphMaker HOTC.cs lines 73-78 (count) and 156-164 (Slider read).
        int itemCount = reader.CheckCount(reader.ReadByte(), SimHotspotControlItem.Size, "items");
        var items = new List<SimHotspotControlItem>(itemCount);
        for (int i = 0; i < itemCount; i++)
        {
            items.Add(new SimHotspotControlItem(
                (HotspotViewAngles)reader.ReadByte(),
                reader.ReadByte(),
                reader.ReadSingle(),
                reader.ReadSingle(),
                reader.ReadUInt64(),
                reader.ReadUInt64(),
                reader.ReadUInt64(),
                reader.ReadUInt64()));
        }
        reader.ExpectEnd();

        _version = version;
        _ageGenderFlags = ageGenderFlags;
        _species = species;
        _occultTypes = occultTypes;
        _level = level;
        _colorId = colorId;
        _cursor = cursor;
        _region = region;
        _subRegion = subRegion;
        _restrictToGender = restrictToGender;
        _casHotSpotAtlasKey = atlasKey;
        _unknown6 = unknown6;
        _items = items;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // An empty resource stays empty.
        if (IsEmpty)
            return ReadOnlyMemory<byte>.Empty;

        // Source: TS4 MorphMaker HOTC.cs lines 102-122, with the version checks of Parse. The setters keep the
        // nullable fields equal to what the version holds (non-null exactly when the version has the field).
        bool v14 = _version >= Version14;
        bool v15 = _version >= Version15;
        int size = 8 + (v14 ? 4 : 0) + (v15 ? 4 : 0) + 3 + 4 + (v14 ? 5 : 0) + 8 + 4 + 1
                   + _items.Count * SimHotspotControlItem.Size;
        var buffer = new byte[size];
        var span = buffer.AsSpan();
        int offset = 0;

        WriteUInt32(span, ref offset, _version);
        WriteUInt32(span, ref offset, (uint)_ageGenderFlags);
        if (v14)
            WriteUInt32(span, ref offset, (uint)_species!.Value);
        if (v15)
            WriteUInt32(span, ref offset, (uint)_occultTypes!.Value);
        span[offset++] = (byte)_level;
        span[offset++] = _colorId;
        span[offset++] = (byte)_cursor;
        WriteUInt32(span, ref offset, (uint)_region);
        if (v14)
        {
            WriteUInt32(span, ref offset, (uint)_subRegion!.Value);
            span[offset++] = (byte)_restrictToGender!.Value;
        }
        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], _casHotSpotAtlasKey);
        offset += 8;
        WriteUInt32(span, ref offset, _unknown6);

        // Source: TS4 MorphMaker HOTC.cs lines 116-121 (count) and 182-188 (Slider write).
        span[offset++] = (byte)_items.Count;
        foreach (var item in _items)
        {
            span[offset++] = (byte)item.ViewAngles;
            span[offset++] = item.Flip;
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], item.Unknown3);
            BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 4)..], item.Unknown4);
            BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + 8)..], item.ModifierInstanceId1);
            BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + 16)..], item.ModifierInstanceId2);
            BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + 24)..], item.ModifierInstanceId3);
            BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + 32)..], item.ModifierInstanceId4);
            offset += 40;
        }

        return buffer;
    }

    private static bool SameBits(SimHotspotControlItem a, SimHotspotControlItem b) =>
        a with { Unknown3 = 0, Unknown4 = 0 } == b with { Unknown3 = 0, Unknown4 = 0 }
        && BitConverter.SingleToInt32Bits(a.Unknown3) == BitConverter.SingleToInt32Bits(b.Unknown3)
        && BitConverter.SingleToInt32Bits(a.Unknown4) == BitConverter.SingleToInt32Bits(b.Unknown4);

    private static void WriteUInt32(Span<byte> span, ref int offset, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], value);
        offset += 4;
    }

    private void EnsureNotEmpty()
    {
        if (IsEmpty)
            throw new InvalidOperationException(
                "The sim hotspot control is empty and writes no bytes: set Version first");
    }

    private void Set<T>(ref T field, T value)
    {
        EnsureNotEmpty();
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        OnChanged();
    }

    private void SetVersioned<T>(ref T? field, T? value, uint firstVersion, string name) where T : struct
    {
        EnsureNotEmpty();
        bool hasField = _version >= firstVersion;
        if (hasField && value is null)
            throw new ArgumentNullException(nameof(value),
                $"Sim hotspot control version {_version} has the field {name}: it cannot be null");
        if (!hasField && value is not null)
            throw new InvalidOperationException(
                $"Sim hotspot control version {_version} has no field {name} (version {firstVersion} and later): set Version to {firstVersion}{(firstVersion < MaxSupportedVersion ? " or later" : "")} first");
        Set(ref field, value);
    }

    private static void RequireDefault<T>(T? field, T defaultValue, string name, uint newVersion) where T : struct
    {
        if (field is { } value && !EqualityComparer<T>.Default.Equals(value, defaultValue))
            throw new InvalidOperationException(
                $"Sim hotspot control version {newVersion} has no field {name}: set {name} to {defaultValue} first (it is {value})");
    }
}

/// <summary>
/// The level of a sim hotspot (TS4 MorphMaker <c>HOTC.HotSpotLevel</c>,
/// legacy_references/TS4MorphMaker/src/HOTC.cs lines 191-196). Game data holds 0, 1 and 2. The names are those of TS4
/// MorphMaker and are not verified.
/// </summary>
public enum HotspotLevel : byte
{
    /// <summary>A normal hotspot.</summary>
    Normal = 0,
    /// <summary>A micro hotspot.</summary>
    Micro = 1,
    /// <summary>A top-level hotspot.</summary>
    TopLevel = 2
}

/// <summary>
/// The camera views in which an item of a sim hotspot applies, as flags (TS4 MorphMaker <c>HOTC.ViewAngle</c>,
/// legacy_references/TS4MorphMaker/src/HOTC.cs lines 198-208). Game data holds 1 to 63 (all six bits). The names are
/// those of TS4 MorphMaker and are not verified.
/// </summary>
[Flags]
public enum HotspotViewAngles : byte
{
    /// <summary>No view.</summary>
    None = 0,
    /// <summary>The front view.</summary>
    Front = 1 << 0,
    /// <summary>The three-quarter view from the right.</summary>
    ThreeQuarterRight = 1 << 1,
    /// <summary>The three-quarter view from the left.</summary>
    ThreeQuarterLeft = 1 << 2,
    /// <summary>The profile view from the right.</summary>
    ProfileRight = 1 << 3,
    /// <summary>The profile view from the left.</summary>
    ProfileLeft = 1 << 4,
    /// <summary>The back view.</summary>
    Back = 1 << 5
}

/// <summary>
/// The gender that a sim hotspot is for (TS4 MorphMaker <c>HOTC.RestrictToGender</c>,
/// legacy_references/TS4MorphMaker/src/HOTC.cs lines 210-215). Game data holds 0, 1 and 2. The names are those of TS4
/// MorphMaker and are not verified.
/// </summary>
public enum HotspotGenderRestriction : byte
{
    /// <summary>Any gender.</summary>
    None = 0,
    /// <summary>Male sims only.</summary>
    Male = 1,
    /// <summary>Female sims only.</summary>
    Female = 2
}

/// <summary>
/// The mouse cursor over a sim hotspot (TS4 MorphMaker <c>HOTC.SliderCursor</c>,
/// legacy_references/TS4MorphMaker/src/HOTC.cs lines 217-225). Game data holds 0 to 5. The names are those of TS4
/// MorphMaker and are not verified.
/// </summary>
public enum HotspotCursor : byte
{
    /// <summary>No cursor.</summary>
    None = 0,
    /// <summary>Horizontal and vertical arrows.</summary>
    HorizontalAndVerticalArrows = 1,
    /// <summary>Horizontal arrows.</summary>
    HorizontalArrows = 2,
    /// <summary>Vertical arrows.</summary>
    VerticalArrows = 3,
    /// <summary>Diagonal.</summary>
    Diagonal = 4,
    /// <summary>Rotation.</summary>
    Rotation = 5
}
