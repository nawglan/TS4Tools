using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

// Source: legacy_references/TS4MorphMaker/src/SPRE.cs lines 41-65 (reader of version 5) with lines 97-109 (tag), and
// lines 67-89 (writer of version 5) with lines 125-136. Versions 1 and 2 come from game data (see the remarks of
// SimPresetResource). Legacy s4pi has no parser for this type.

/// <summary>
/// Sim preset (Sims4Studio <c>SimPresetResource</c>, TS4 MorphMaker <c>SPRE</c>): a premade look for Create a Sim (one
/// sim outfit, 0x025ED6F4) with age, gender, species, colors and tags.
/// Type ID: 0x105205BA
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type.
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 49 lists the type id only as
/// "UNKN .bnry". The age and gender field uses the flags of
/// legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs lines 42-54, and the tag list the CAS part
/// flag layout of Handlers/Flag.cs lines 39-46 (a 16-bit category and a 32-bit value; this type stores the value in
/// 16 bits in version 2 and in 32 bits in version 5). TS4 MorphMaker
/// reads and writes version 5 only (legacy_references/TS4MorphMaker/src/SPRE.cs lines 41-89), and it never makes a new
/// sim preset.</para>
/// <para>The layout was verified against every resource of this type in the game install (2,964 resources with data,
/// 44 more are empty). Three versions exist:</para>
/// <code>
/// version 1: uint32 version, uint32 ageGenderFlags, uint32 species, float sortOrder, uint64 simInfoFileInstanceId
/// version 2: the same, then uint32 tagCount, tagCount times: uint16 category, uint16 value
/// version 5: uint32 version, uint32 ageGenderFlags, uint32 species, uint32 casPresetFlag, float sortOrder,
///            uint16 unknown2, uint64 prototypeId, uint8 colorCount, colorCount times uint32 color (0xAARRGGBB),
///            uint64 variantThumbnailInstance, uint64 simInfoFileInstanceId,
///            uint32 tagCount, tagCount times: uint16 category, uint32 value
/// </code>
/// <para>The version 5 layout of TS4 MorphMaker is the same, byte for byte. Its reader reads all 1,263 distinct
/// version 5 contents of the game to the exact end. It cannot read version 1 or 2. The TS4 MorphMaker names:
/// <c>isCASPreset</c> for <see cref="CasPresetFlag"/>, <c>sortPriority</c> for <see cref="SortOrder"/>,
/// <c>unknown2</c> for <see cref="Unknown2"/>, <c>presetID</c> (uint32) and <c>unknown3</c> (uint32) for the two halves
/// of <see cref="PrototypeId"/>, <c>coatSwatches</c> for <see cref="SwatchColors"/>, <c>coatPatternLink</c> for
/// <see cref="VariantThumbnailInstance"/> and <c>simOutfitLink</c> for <see cref="SimInfoFileInstanceId"/>.</para>
/// <para>The names come from the Sims4Studio exports of 3 version 5 resources (<c>105205BA:00000000:000000000000324A</c>,
/// <c>00000000000032E4</c> and <c>000000000002525F</c>). Their values match the data: <c>AgeGenderFlags</c>,
/// <c>Species</c> ("Human" 1, "SmallDog" 4), <c>U1</c> (1, 1, 0), <c>SortOrder</c> (2, 12, 50), <c>U2</c> 0,
/// <c>PrototypeId</c> (0x31CF, 0x2C62D), <c>SwatchColors</c> (none, or three), <c>VariantThumbnailInstance</c>,
/// <c>SimInfoFileInstanceId</c> and the tags. In 2525F <c>Species</c> is 4 and <c>U1</c> 0, which places
/// <see cref="Species"/> right after the age and gender (it is also in version 1) and <see cref="CasPresetFlag"/> after
/// it. 2525F also has a non-zero <c>VariantThumbnailInstance</c> (0x25DA27F3CE209BBA) where the data has its only
/// uint64 between the colors and the sim info id, so that uint64 is <see cref="VariantThumbnailInstance"/>.
/// Sims4Studio also shows <c>ThumbnailInstance</c> (0 in all three) and <c>SortField</c> (equal to <c>SortOrder</c>
/// in all three). Neither is in the data.</para>
/// <para>What the data shows: <see cref="SimInfoFileInstanceId"/> is the instance of a sim outfit (0x025ED6F4) for 839
/// of the 840 distinct values. <see cref="VariantThumbnailInstance"/>, when not 0, is the instance of a DST image
/// (0x00B2D882) in all 194 distinct values, and it is not 0 only for the species 2, 3 and 4.
/// <see cref="AgeGenderFlags"/> holds valid CAS age and gender flags (one age and one gender in version 1).
/// <see cref="Species"/> holds 1 to 6 (0 in 30 version 1 resources), the values the species field of deformer maps
/// uses (1 human, 2 dog, 3 cat, 4 little dog, 5 fox, 6 horse). The colors have an alpha of 0xFF. All 72 version 2
/// resources have exactly one tag, so the 16-bit split of their 4-byte tag is inferred from the CAS part layout.
/// <see cref="PrototypeId"/> is a small id. In 520 version 5 resources it is the instance of the preset plus or minus
/// 1, and its upper 32 bits are 0 in all game data. <see cref="CasPresetFlag"/> is 1 only on presets with no colors and
/// no variant thumbnail.</para>
/// <para>Not established: the meaning of <see cref="Unknown2"/> (0, 1, 2, 5, 10 or 15).</para>
/// <para>The writer builds the data from the properties at each read of <see cref="IResource.Data"/>. A resource of
/// length 0 is valid and stays empty until <see cref="Version"/> is set. Other versions have no verified layout and are
/// refused.</para>
/// </remarks>
public sealed class SimPresetResource : TypedResource
{
    /// <summary>Type ID for sim presets.</summary>
    public const uint TypeId = 0x105205BA;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version1 = 1;

    /// <summary>The version that adds the tag list (16-bit values).</summary>
    public const uint Version2 = 2;

    /// <summary>The newest version found in game data.</summary>
    public const uint Version5 = 5;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version5;

    /// <summary>
    /// The versions the wrapper reads and writes, in ascending order. A version that is not in this list (for example 3
    /// or 4) has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version1, Version2, Version5];

    /// <summary>The most colors that version 5 can hold: the count is one byte.</summary>
    public const int MaxSwatchColors = byte.MaxValue;

    private const string Name = "Sim preset";

    private uint _version;
    private AgeGenderFlags _ageGenderFlags;
    private Species _species;
    private uint? _casPresetFlag;
    private float _sortOrder;
    private ushort? _unknown2;
    private ulong? _prototypeId;
    private List<uint> _swatchColors = [];
    private ulong? _variantThumbnailInstance;
    private ulong _simInfoFileInstanceId;
    private List<CaspFlag> _tags = [];

    /// <summary>True when the resource holds no data (<see cref="Version"/> is 0).</summary>
    public bool IsEmpty => _version == 0;

    /// <summary>
    /// Format version (1, 2 or 5), or 0 when empty. Set it to start a preset in an empty resource, or to change the version.
    /// </summary>
    /// <remarks>
    /// <para>A set gives an empty resource the value 0 in every field (TS4 MorphMaker has no defaults, because it never
    /// makes a new sim preset). A field that version 5 adds (<see cref="CasPresetFlag"/>, <see cref="Unknown2"/>,
    /// <see cref="PrototypeId"/> and <see cref="VariantThumbnailInstance"/>) gets the value 0. A field that the new
    /// version does not hold becomes null.</para>
    /// <para>A set refuses a version that is not in <see cref="SupportedVersions"/>, including 0. A set to version 1 or
    /// 2 refuses while one of the four version 5 fields is not 0, so that no value is lost without notice: set it to 0
    /// first. It also refuses a version below 5 while <see cref="SwatchColors"/> is not empty, version 1 while
    /// <see cref="Tags"/> is not empty, and version 2 when a tag value does not fit in 16 bits, because the version
    /// cannot hold them. Before a set, the other setters and the list methods of an empty resource refuse.</para>
    /// <para>Planned difference from legacy: s4pi has no code for this type, so TS4 MorphMaker is the reference. Its
    /// version is private (SPRE.cs line 28) and it reads and writes only version 5 (lines 41-89), so it has no rule for
    /// a change of version. The refusals above make sure that a value that the user set is not lost. The default of a
    /// raise is 0 for each version 5 field. No game preset holds 0 in <see cref="PrototypeId"/>, but that value is an
    /// id that the user sets, so no other default fits. <c>docs/agent-guide.md</c>, "Fields that only some versions
    /// hold", states the rule that the five wrappers with such fields share.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The version is not supported.</exception>
    /// <exception cref="InvalidOperationException">A field, the colors or the tags hold a value that the new version
    /// cannot hold.</exception>
    public uint Version
    {
        get => _version;
        set
        {
            if (value == _version) return;
            if (!SupportedVersions.Contains(value))
                throw new ArgumentOutOfRangeException(nameof(value), value,
                    $"{Name} version {value} is not supported. The supported versions are {string.Join(", ", SupportedVersions)}.");
            if (value < Version5 && _swatchColors.Count > 0)
                throw new InvalidOperationException(
                    $"{Name} version {value} has no colors, and the preset has {_swatchColors.Count}. Remove them first.");
            if (value < Version2 && _tags.Count > 0)
                throw new InvalidOperationException(
                    $"{Name} version {value} has no tags, and the preset has {_tags.Count}. Remove them first.");
            if (value < Version5)
            {
                int tag = _tags.FindIndex(t => t.Value > ushort.MaxValue);
                if (tag >= 0)
                    throw new InvalidOperationException(
                        $"{Name} version {value} stores tag values in 16 bits, and tag {tag} has the value 0x{_tags[tag].Value:X}. Change or remove the tag first.");
                // A field that the new version does not hold must be 0, the value that a raise to version 5 gives it,
                // so that no value is lost without notice.
                RequireZero(_casPresetFlag, nameof(CasPresetFlag), value);
                RequireZero(_unknown2, nameof(Unknown2), value);
                RequireZero(_prototypeId, nameof(PrototypeId), value);
                RequireZero(_variantThumbnailInstance, nameof(VariantThumbnailInstance), value);
            }

            _version = value;
            bool v5 = value >= Version5;
            _casPresetFlag = v5 ? _casPresetFlag ?? 0 : null;
            _unknown2 = v5 ? _unknown2 ?? 0 : null;
            _prototypeId = v5 ? _prototypeId ?? 0 : null;
            _variantThumbnailInstance = v5 ? _variantThumbnailInstance ?? 0 : null;
            OnChanged();
        }
    }

    /// <summary>Sims4Studio <c>AgeGenderFlags</c>: the ages and genders the preset is for.</summary>
    public AgeGenderFlags AgeGenderFlags
    {
        get => _ageGenderFlags;
        set => Set(ref _ageGenderFlags, value);
    }

    /// <summary>
    /// Sims4Studio <c>Species</c>: 1 is <see cref="Species.Human"/> and 4 <see cref="Species.SmallDog"/>. Game data holds
    /// 1 to 6 (2 <see cref="Species.Dog"/>, which Sims4Studio shows as "LargeDog", 3 cat, 4 small dog, 5 fox, 6 horse) and
    /// 0 in some version 1 resources.
    /// </summary>
    public Species Species
    {
        get => _species;
        set => Set(ref _species, value);
    }

    /// <summary>
    /// TS4 MorphMaker <c>isCASPreset</c>, Sims4Studio <c>U1</c>: the uint32 that version 5 adds after
    /// <see cref="Species"/>. Game data holds 0 or 1, and 1 only on presets with no colors and no variant thumbnail.
    /// Null before version 5.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version is 5, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version is below 5, and the value is not null.</exception>
    public uint? CasPresetFlag
    {
        get => _casPresetFlag;
        set => SetVersion5(ref _casPresetFlag, value, nameof(CasPresetFlag));
    }

    /// <summary>Sims4Studio <c>SortOrder</c>, TS4 MorphMaker <c>sortPriority</c> (0 to 595 in game data).</summary>
    public float SortOrder
    {
        get => _sortOrder;
        set
        {
            if (BitConverter.SingleToInt32Bits(_sortOrder) == BitConverter.SingleToInt32Bits(value)) return;
            RequireNotEmpty();
            _sortOrder = value;
            OnChanged();
        }
    }

    /// <summary>
    /// Sims4Studio <c>U2</c>, TS4 MorphMaker <c>unknown2</c>: the uint16 that version 5 adds (meaning not established).
    /// Null before version 5.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version is 5, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version is below 5, and the value is not null.</exception>
    public ushort? Unknown2
    {
        get => _unknown2;
        set => SetVersion5(ref _unknown2, value, nameof(Unknown2));
    }

    /// <summary>
    /// Sims4Studio <c>PrototypeId</c>: the uint64 that version 5 adds (a small id). TS4 MorphMaker reads it as two
    /// uint32 values, <c>presetID</c> and then <c>unknown3</c>. The upper half (<c>unknown3</c>) is 0 in all game data.
    /// Null before version 5.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version is 5, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version is below 5, and the value is not null.</exception>
    public ulong? PrototypeId
    {
        get => _prototypeId;
        set => SetVersion5(ref _prototypeId, value, nameof(PrototypeId));
    }

    /// <summary>
    /// Sims4Studio <c>SwatchColors</c>, TS4 MorphMaker <c>coatSwatches</c>: the colors (0xAARRGGBB), in file order.
    /// Empty before version 5. Change the list with <see cref="AddSwatchColor"/>, <see cref="SetSwatchColor"/>,
    /// <see cref="RemoveSwatchColorAt"/> and <see cref="ClearSwatchColors"/>.
    /// </summary>
    public IReadOnlyList<uint> SwatchColors => _swatchColors;

    /// <summary>
    /// Sims4Studio <c>VariantThumbnailInstance</c>, TS4 MorphMaker <c>coatPatternLink</c>: instance of a DST image
    /// (0x00B2D882), 0 for none. Not 0 only for the species 2, 3 and 4 in game data. Null before version 5.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version is 5, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version is below 5, and the value is not null.</exception>
    public ulong? VariantThumbnailInstance
    {
        get => _variantThumbnailInstance;
        set => SetVersion5(ref _variantThumbnailInstance, value, nameof(VariantThumbnailInstance));
    }

    /// <summary>
    /// Sims4Studio <c>SimInfoFileInstanceId</c>, TS4 MorphMaker <c>simOutfitLink</c>: instance of the sim outfit
    /// (0x025ED6F4) that holds the look.
    /// </summary>
    public ulong SimInfoFileInstanceId
    {
        get => _simInfoFileInstanceId;
        set => Set(ref _simInfoFileInstanceId, value);
    }

    /// <summary>
    /// Sims4Studio <c>Tags</c>, in file order. Empty in version 1. Version 2 stores 16-bit values, version 5 32-bit
    /// values. Change the list with <see cref="AddTag"/>, <see cref="SetTag"/>, <see cref="RemoveTag"/> and
    /// <see cref="ClearTags"/>.
    /// </summary>
    public IReadOnlyList<CaspFlag> Tags => _tags;

    /// <inheritdoc/>
    public SimPresetResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    #region Colors and tags

    /// <summary>Adds a color (0xAARRGGBB) at the end of <see cref="SwatchColors"/>.</summary>
    /// <exception cref="InvalidOperationException">The resource is empty, the version is below 5, or the list already
    /// holds <see cref="MaxSwatchColors"/> colors.</exception>
    public void AddSwatchColor(uint color)
    {
        RequireColors();
        if (_swatchColors.Count >= MaxSwatchColors)
            throw new InvalidOperationException($"A {Name} holds at most {MaxSwatchColors} colors.");
        _swatchColors.Add(color);
        OnChanged();
    }

    /// <summary>Replaces the color at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="SwatchColors"/>.</exception>
    public void SetSwatchColor(int index, uint color)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _swatchColors.Count);
        if (_swatchColors[index] == color) return;
        _swatchColors[index] = color;
        OnChanged();
    }

    /// <summary>Removes the color at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="SwatchColors"/>.</exception>
    public void RemoveSwatchColorAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _swatchColors.Count);
        _swatchColors.RemoveAt(index);
        OnChanged();
    }

    /// <summary>Removes all colors.</summary>
    public void ClearSwatchColors()
    {
        if (_swatchColors.Count == 0) return;
        _swatchColors.Clear();
        OnChanged();
    }

    /// <summary>Adds a tag at the end of <see cref="Tags"/>.</summary>
    /// <exception cref="InvalidOperationException">The resource is empty, the version is 1 (no tags), or the version is
    /// 2 and the value does not fit in 16 bits.</exception>
    public void AddTag(CaspFlag tag)
    {
        RequireTag(tag);
        _tags.Add(tag);
        OnChanged();
    }

    /// <summary>Replaces the tag at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="Tags"/>.</exception>
    /// <exception cref="InvalidOperationException">The version is 2, and the value does not fit in 16 bits.</exception>
    public void SetTag(int index, CaspFlag tag)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _tags.Count);
        RequireTag(tag);
        _tags[index] = tag;
        OnChanged();
    }

    /// <summary>Removes the first tag that equals <paramref name="tag"/>.</summary>
    /// <returns>True when a tag was removed.</returns>
    public bool RemoveTag(CaspFlag tag)
    {
        if (!_tags.Remove(tag)) return false;
        OnChanged();
        return true;
    }

    /// <summary>Removes all tags.</summary>
    public void ClearTags()
    {
        if (_tags.Count == 0) return;
        _tags.Clear();
        OnChanged();
    }

    #endregion

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks). Version 5 follows
        // legacy_references/TS4MorphMaker/src/SPRE.cs lines 41-65 and 97-109.
        var reader = new BoundedSpanReader(data, Name);
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);

        var ageGenderFlags = (AgeGenderFlags)reader.ReadUInt32();
        var species = (Species)reader.ReadUInt32();
        uint? casPresetFlag = version >= Version5 ? reader.ReadUInt32() : null;
        float sortOrder = reader.ReadSingle();

        ushort? unknown2 = null;
        ulong? prototypeId = null;
        ulong? variantThumbnailInstance = null;
        var swatchColors = new List<uint>();
        if (version >= Version5)
        {
            unknown2 = reader.ReadUInt16();
            prototypeId = reader.ReadUInt64();
            int colorCount = reader.ReadByte();
            reader.CheckCount((uint)colorCount, sizeof(uint), "colors");
            swatchColors.Capacity = colorCount;
            for (int i = 0; i < colorCount; i++)
                swatchColors.Add(reader.ReadUInt32());
            variantThumbnailInstance = reader.ReadUInt64();
        }

        ulong simInfoFileInstanceId = reader.ReadUInt64();
        CaspFlag[] tags = version >= Version2
            ? CaspFlagList.ReadTags(ref reader, use32BitValue: version >= Version5)
            : [];
        reader.ExpectEnd();

        _version = version;
        _ageGenderFlags = ageGenderFlags;
        _species = species;
        _casPresetFlag = casPresetFlag;
        _sortOrder = sortOrder;
        _unknown2 = unknown2;
        _prototypeId = prototypeId;
        _swatchColors = swatchColors;
        _variantThumbnailInstance = variantThumbnailInstance;
        _simInfoFileInstanceId = simInfoFileInstanceId;
        _tags = [.. tags];
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">A tag that was changed in the list itself (not through the methods of
    /// this class) does not fit in 16 bits in version 2, or the color list holds more than
    /// <see cref="MaxSwatchColors"/> colors.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (_version == 0) return ReadOnlyMemory<byte>.Empty;

        // The setters and the list methods keep each field in line with the version. A property grid replaces list
        // items in place, without those methods, so the items are checked here.
        bool v5 = _version >= Version5;
        if (v5 && _swatchColors.Count > MaxSwatchColors)
            throw new InvalidOperationException(
                $"{Name} version {_version} holds at most {MaxSwatchColors} colors, and the preset has {_swatchColors.Count}. Remove colors.");
        if (!v5 && _swatchColors.Count > 0)
            throw new InvalidOperationException(
                $"{Name} version {_version} has no colors, and the preset has {_swatchColors.Count}. Remove them, or set {nameof(Version)} to {Version5}.");
        if (_version < Version2 && _tags.Count > 0)
            throw new InvalidOperationException(
                $"{Name} version {_version} has no tags, and the preset has {_tags.Count}. Remove them, or set {nameof(Version)} to {Version2} or later.");
        int badTag = v5 ? -1 : _tags.FindIndex(t => t.Value > ushort.MaxValue);
        if (badTag >= 0)
            throw new InvalidOperationException(TagWidthMessage($"tag {badTag}", _tags[badTag].Value));

        // Version 5: legacy_references/TS4MorphMaker/src/SPRE.cs lines 67-89 and 125-136. Versions 1 and 2 write the
        // fields that Parse reads, in the same order.
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(_version);
        w.Write((uint)_ageGenderFlags);
        w.Write((uint)_species);
        if (v5) w.Write(_casPresetFlag!.Value);
        w.Write(_sortOrder);
        if (v5)
        {
            w.Write(_unknown2!.Value);
            w.Write(_prototypeId!.Value);
            w.Write((byte)_swatchColors.Count);
            foreach (uint color in _swatchColors)
                w.Write(color);
            w.Write(_variantThumbnailInstance!.Value);
        }
        w.Write(_simInfoFileInstanceId);
        if (_version >= Version2)
        {
            w.Write(_tags.Count);
            foreach (var tag in _tags)
            {
                w.Write(tag.Category);
                if (v5) w.Write(tag.Value);
                else w.Write((ushort)tag.Value);
            }
        }
        w.Flush();
        return ms.ToArray();
    }

    private void RequireNotEmpty()
    {
        if (_version == 0)
            throw new InvalidOperationException($"The {Name} is empty. Set {nameof(Version)} first.");
    }

    private void RequireColors()
    {
        RequireNotEmpty();
        if (_version < Version5)
            throw new InvalidOperationException(
                $"{Name} version {_version} has no colors. They start at version {Version5}. Set {nameof(Version)} to {Version5} first.");
    }

    private void RequireTag(CaspFlag tag)
    {
        RequireNotEmpty();
        if (_version < Version2)
            throw new InvalidOperationException(
                $"{Name} version {_version} has no tags. They start at version {Version2}. Set {nameof(Version)} to {Version2} or later first.");
        if (_version < Version5 && tag.Value > ushort.MaxValue)
            throw new InvalidOperationException(TagWidthMessage("the new tag", tag.Value));
    }

    // The refusal of a tag value that does not fit in 16 bits, from a list method or from the writer (an item that a
    // property grid changed in place). Both remedies work in both places.
    private string TagWidthMessage(string subject, uint value) =>
        $"{Name} version {_version} stores tag values in 16 bits, and {subject} has the value 0x{value:X}. Set "
        + $"{nameof(Version)} to {Version5} first, or give the tag a value of 0x{ushort.MaxValue:X} or less.";

    private static void RequireZero<T>(T? field, string property, uint newVersion) where T : struct
    {
        if (field is { } value && !EqualityComparer<T>.Default.Equals(value, default))
            throw new InvalidOperationException(
                $"{Name} version {newVersion} has no {property}: set {property} to 0 first (it is {value}).");
    }

    private void Set<T>(ref T field, T value) where T : struct
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        RequireNotEmpty();
        field = value;
        OnChanged();
    }

    private void SetVersion5<T>(ref T? field, T? value, string property) where T : struct
    {
        if (EqualityComparer<T?>.Default.Equals(field, value)) return;
        RequireNotEmpty();
        if (_version >= Version5 && !value.HasValue)
            throw new ArgumentNullException(property, $"{Name} version {_version} holds {property}, so it cannot be null.");
        if (_version < Version5 && value.HasValue)
            throw new InvalidOperationException(
                $"{Name} version {_version} has no {property}. The field starts at version {Version5}. Set {nameof(Version)} to {Version5} first.");
        field = value;
        OnChanged();
    }
}
