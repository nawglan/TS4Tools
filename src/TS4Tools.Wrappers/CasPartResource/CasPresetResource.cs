using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

// Source: legacy_references/TS4MorphMaker/src/CPRE.cs lines 66-123 (reader), with lines 232-240 (sculpt), 269-278
// (modifier) and 305-317 (tag). Lines 148-205 (writer), with lines 252-259, 288-296 and 326-337. Lines 207-223
// (ReplaceSculptInstance and ReplaceSmodInstance). Lines 125-146 (the defaults of a new preset).
// Source: ArchetypeFlags in legacy_references/TS4MorphMaker/src/Enums.cs lines 198-209.
// Legacy s4pi has no parser for this type (see the remarks of CasPresetResource).

/// <summary>One entry of <see cref="CasPresetResource.Sculpts"/> (Sims4Studio <c>Sculpts</c>).</summary>
/// <param name="Instance">Sims4Studio <c>Instance</c>: instance id of a sculpt (0x9D1AB874) resource.</param>
/// <param name="Region">
/// Versions 7 and 8 only (null from version 9): the same kind of value as <see cref="CasPresetResource.Region"/>. It
/// equals the preset's region in nearly all game data. TS4 MorphMaker marks the field as deprecated. Sims4Studio shows
/// a <c>Region</c> for each sculpt of a version 12 preset too, where the data has none.
/// </param>
public readonly record struct CasPresetSculpt(ulong Instance, SimRegion? Region);

/// <summary>One entry of <see cref="CasPresetResource.Modifiers"/> (Sims4Studio <c>Modifiers</c>).</summary>
/// <param name="Instance">Sims4Studio <c>Instance</c>: instance id of a sim modifier (0xC5F6763E) resource.</param>
/// <param name="Weight">Sims4Studio <c>Weight</c>: how strongly the modifier is applied (0 to 1 in game data).</param>
/// <param name="Region">
/// Versions 7 and 8 only (null from version 9): the region of the face or body that the modifier changes (a full-face
/// preset lists modifiers of regions 0 to 10, a body preset modifiers of regions 14 to 27). TS4 MorphMaker marks the
/// field as deprecated. Sims4Studio shows a <c>Region</c> for each modifier of a version 12 preset too, where the data
/// has none.
/// </param>
public readonly record struct CasPresetModifier(ulong Instance, float Weight, SimRegion? Region);

/// <summary>
/// The archetypes that a CAS preset is for (TS4 MorphMaker <c>ArchetypeFlags</c>, Sims4Studio <c>Archetype</c>).
/// </summary>
/// <remarks>
/// The game scripts do not define this field, so the names are those of TS4 MorphMaker. The Sims4Studio exports agree
/// where they show a value: "NONE" 0, "CAUCASIAN" 1 and "ASIAN" 4. Game data holds one of the five bits, or 0x1F (all
/// five). TS4 MorphMaker also has <c>All</c> with the value 0xFFFFFFFF. It is not a member here, because no game
/// resource holds that value, and 0x1F shows as the five names.
/// </remarks>
[Flags]
public enum Archetypes : uint
{
    /// <summary>No archetype.</summary>
    None = 0,
    /// <summary>Caucasian.</summary>
    Caucasian = 0x01,
    /// <summary>African.</summary>
    African = 0x02,
    /// <summary>Asian.</summary>
    Asian = 0x04,
    /// <summary>Middle Eastern.</summary>
    MiddleEastern = 0x08,
    /// <summary>Native American.</summary>
    NativeAmerican = 0x10,
}

/// <summary>
/// CAS preset (Sims4Studio <c>CASPreset</c>, TS4 MorphMaker <c>CPRE</c>): a face or body preset of Create a Sim, made
/// of sculpts and weighted sim modifiers.
/// Type ID: 0xEAA32ADD
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 257 lists it only as <c>UNKN .bnry</c>. The content lists sculpt (0x9D1AB874) and sim modifier
/// (0xC5F6763E) instance ids, each modifier with a weight, plus CAS tags in the format of CAS parts (legacy
/// CASPartResource/Handlers/Flag.cs, see <see cref="CaspFlag"/>). TS4 MorphMaker reads and writes the type
/// (legacy_references/TS4MorphMaker/src/CPRE.cs lines 66-123 and 148-205). The reader and the writer port it.</para>
/// <para>The layout of versions 7 and 12 was verified against every resource of this type in the game install (7,115
/// resources, 2,720 distinct contents, none empty). The TS4 MorphMaker reader gives the same layout for both, and it
/// reads all 937 distinct version 7 and all 1,783 distinct version 12 contents to the exact end. The fields that a
/// version holds:</para>
/// <code>
/// uint32 version, uint32 ageGenderFlags,
/// version 11 and later: uint32 bodyFrameGender,
/// version 8 and later: uint32 species,
/// uint32 region,
/// version 9 and later: uint32 subRegion,
/// uint32 archetype, float displayIndex, uint32 presetNameKey, uint32 presetDescKey,
/// uint32 sculptCount,   sculptCount times:   uint64 instance, (before version 9: uint32 region)
/// uint32 modifierCount, modifierCount times: uint64 instance, float weight, (before version 9: uint32 region)
/// uint8 isPhysiqueSet (0 or 1), if 1: float heavyValue, fitValue, leanValue, bonyValue,
/// version 12: uint8 isPartSet (0 or 1), if 1: uint64 casPartInstance, uint32 partBodyType,
/// float chanceForRandom,
/// uint32 tagCount, tagCount times: uint16 category, uint16 value (before version 10) or uint32 value (version 10 and
/// later)
/// </code>
/// <para>Versions 8 to 11: the layout of these versions comes from the version checks of the TS4 MorphMaker reader
/// alone (CPRE.cs lines 70-121, 236-239, 274-277 and 309-316). No game or mod resource of these versions was found, so
/// no resource confirmed it. They are read so that an older custom content preset can be opened, and the check for the
/// exact end refuses data that does not have this layout. They are kept only: a preset that was loaded with one of
/// them keeps it and is written with it, but no other preset can be set to it (see <see cref="Version"/>). TS4 MorphMaker would read a version below 7
/// or above 12 with the same checks. This wrapper refuses those versions, because nothing shows their layout.</para>
/// <para>The names come from the Sims4Studio exports of 4 version 12 resources (<c>EAA32ADD:00000000:</c>
/// <c>0000000000001FFC</c>, <c>0000000000001FFD</c>, <c>00000000000063B4</c> and <c>0000000000027B28</c>), whose values
/// match the data: <c>AgeGenderFlags</c>, <c>BodyFrameGender</c> (0x2000, 0x3000), <c>Species</c> ("Human" 1,
/// "LargeDog" 2, the game's <c>DOG</c>), <c>Region</c> ("EYES" 0, "BODY" 28, "FUR" 32), <c>BodySubType</c> 0 (TS4
/// MorphMaker <c>subRegion</c>, the property <see cref="SubRegion"/>), <c>Archetype</c> ("NONE" 0, "CAUCASIAN" 1,
/// "ASIAN" 4), <c>DisplayIndex</c> (0, 10, 30), <c>PresetNameKey</c> and <c>PresetDescKey</c> 0x811C9DC5 (the FNV-32
/// hash of an empty string, in all game data), the sculpts, the modifiers with their weights, <c>IsPhisyiqueSet</c>
/// (Sims4Studio's spelling. The property is <see cref="IsPhysiqueSet"/>), <c>IsPartSet</c>, <c>ChanceForRandom</c> 1
/// and the tags. The physique preset 63B4 has <c>HeavyValue</c> 0.41, <c>FitValue</c> 0, <c>LeanValue</c> 0 and
/// <c>BonyValue</c> 0.26, and the data holds 0.41, 0, 0, 0.26. TS4 MorphMaker reads and writes the four floats in the
/// order heavy, fit, lean, bony (CPRE.cs lines 102-105 and 184-187). The fur preset 27B28 has <c>CASPartInstance</c>
/// 0x26475 and <c>PartBodyType</c> "FurBody", and the data holds the instance and then the uint32 59. In 27B28 the
/// uint32 after <see cref="BodyFrameGender"/> is 2 ("LargeDog"), which places <see cref="Species"/>. Sims4Studio also
/// shows a <c>Region</c> text for each sculpt and modifier of a version 12 preset, where the data has none. That text
/// is "EYES" even for the body modifiers of 63B4, so it is not used. <see cref="Archetype"/> holds the bits 0x01 to
/// 0x10, or 0x1F, in game data. <see cref="DisplayIndex"/> holds 0 to 1200.</para>
/// <para>The tag values are kept as numbers. A value that the catalog tag name table does not know (a tag of a later
/// game patch, or of a mod) reads, shows and writes like any other.</para>
/// <para>The writer builds the data from the properties at each read of <see cref="IResource.Data"/>. A resource of
/// length 0 is valid and stays empty until <see cref="Version"/> is set. The writer refuses a state that the version
/// cannot hold (see <see cref="Version"/>).</para>
/// </remarks>
public sealed class CasPresetResource : TypedResource
{
    /// <summary>Type ID for CAS presets.</summary>
    public const uint TypeId = 0xEAA32ADD;

    /// <summary>The older version found in game data.</summary>
    public const uint Version7 = 7;

    /// <summary>The version that adds <see cref="Species"/>. No resource of this version was found, so it is kept only (see <see cref="Version"/>).</summary>
    public const uint Version8 = 8;

    /// <summary>
    /// The version that adds <see cref="SubRegion"/> and drops the region of each sculpt and modifier. No resource of
    /// this version was found, so it is kept only (see <see cref="Version"/>).
    /// </summary>
    public const uint Version9 = 9;

    /// <summary>The version that stores tag values in 32 bits. No resource of this version was found, so it is kept only (see <see cref="Version"/>).</summary>
    public const uint Version10 = 10;

    /// <summary>The version that adds <see cref="BodyFrameGender"/>. No resource of this version was found, so it is kept only (see <see cref="Version"/>).</summary>
    public const uint Version11 = 11;

    /// <summary>The newer version found in game data. It adds the CAS part (<see cref="IsPartSet"/>).</summary>
    public const uint Version12 = 12;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version12;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. Any other version has no known layout and is refused.
    /// Versions 8 to 11 are kept only: <see cref="Version"/> takes them only for a preset that was loaded with that
    /// version.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } =
        [Version7, Version8, Version9, Version10, Version11, Version12];

    // The FNV-32 hash of an empty string: the name and description key of every game preset, and the default of TS4
    // MorphMaker (CPRE.cs lines 135-136).
    private const uint EmptyStringKey = 0x811C9DC5;

    private const string Name = "CAS preset";

    // The species of a new TS4 MorphMaker preset (CPRE.cs line 130), and the value that a raise to version 8 gives.
    // TS4 MorphMaker gives a new preset the body frame gender Male & Female, which is 0 (CPRE.cs line 129).
    private const Species DefaultSpecies = global::TS4Tools.Wrappers.CasPartResource.Species.Human;

    private uint _version;
    // The version that the reader gave, or 0 for a new preset. A kept-only version (8 to 11) is taken only when it is
    // this one (DECISIONS.md D-0026).
    private uint _loadedVersion;
    private AgeGenderFlags _ageGenderFlags;
    private AgeGenderFlags? _bodyFrameGender;
    private Species? _species;
    private SimRegion _region;
    private SimSubRegion? _subRegion;
    private Archetypes _archetype;
    private float _displayIndex;
    private uint _presetNameKey;
    private uint _presetDescKey;
    private List<CasPresetSculpt> _sculpts = [];
    private List<CasPresetModifier> _modifiers = [];
    private bool _isPhysiqueSet;
    private float? _heavyValue;
    private float? _fitValue;
    private float? _leanValue;
    private float? _bonyValue;
    private bool? _isPartSet;
    private ulong? _casPartInstance;
    private BodyType? _partBodyType;
    private float _chanceForRandom;
    private List<CaspFlag> _tags = [];

    /// <summary>True when the resource holds no data (<see cref="Version"/> is 0).</summary>
    public bool IsEmpty => _version == 0;

    /// <summary>
    /// Format version (7 to 12), or 0 when empty. Set it to start a preset in an empty resource, or to change the version.
    /// A set takes 7 and 12, and a version from 8 to 11 only when the preset was loaded with exactly that version.
    /// </summary>
    /// <remarks>
    /// <para>The game has presets of version 7 (1,882 resources) and 12 (5,233 resources), and TS4 MorphMaker makes
    /// version 12 (legacy_references/TS4MorphMaker/src/CPRE.cs line 127). Versions 8 to 11 are kept only: a preset that
    /// was loaded with one of them keeps it, gives back its bytes and can be edited and saved with it, or set to 7 or 12
    /// and back. A set to such a version on any other preset (a new one too) is refused with
    /// <see cref="ArgumentOutOfRangeException"/>. Planned difference from legacy: s4pi has no code for this type, and
    /// TS4 MorphMaker takes any version in its public field (CPRE.cs line 40) and writes it (line 150). This setter
    /// refuses a version that no game file has and that MorphMaker does not make, unless the preset was loaded with it,
    /// because TS4Tools does not write a form that MorphMaker cannot write by itself (DECISIONS.md D-0026).</para>
    /// <para>A set gives an empty resource the defaults of a new TS4 MorphMaker preset (CPRE.cs lines 125-146): every
    /// value 0, <see cref="Species"/> <see cref="Species.Human"/>, and <see cref="PresetNameKey"/> and
    /// <see cref="PresetDescKey"/> 0x811C9DC5. A field that the new version adds gets the same default:
    /// <see cref="BodyFrameGender"/> 0, <see cref="Species"/> <see cref="Species.Human"/>, <see cref="SubRegion"/>
    /// <see cref="SimSubRegion.None"/> and <see cref="IsPartSet"/> false. A field that the new version does not hold
    /// becomes null.</para>
    /// <para>A set to a lower version refuses while a field that the new version does not hold is not at that
    /// default, so that no value is lost without notice. Set the field to its default first. The same applies to a tag
    /// value that does not fit in 16 bits (below version 10).</para>
    /// <para>Versions 7 and 8 hold a region for each sculpt and modifier. A set from version 9 or later to version 7 or
    /// 8 gives each of them the preset's <see cref="Region"/>, as TS4 MorphMaker does for a new entry. A set from
    /// version 7 or 8 to version 9 or later makes those regions null, and refuses while an entry has a region other
    /// than the preset's <see cref="Region"/>: give it that region first with <see cref="SetSculpt"/> or
    /// <see cref="SetModifier"/>.</para>
    /// <para>A set refuses a version that is not in <see cref="SupportedVersions"/>, including 0. Before a set, the
    /// other setters and the list methods of an empty resource refuse.</para>
    /// <para>Planned difference from legacy: s4pi has no code for this type, so TS4 MorphMaker is the reference. Its
    /// version is a public field with no rule for a change, and its writer (CPRE.cs lines 148-205) writes only the
    /// fields of the version, so a lower version drops the values of the other fields without notice. This setter
    /// refuses such a change, and the other setters refuse a value that the version cannot hold at once, because a
    /// value that the user set must not be lost. <c>docs/agent-guide.md</c>, "Fields that only some versions hold",
    /// states the rule that the five wrappers with such fields share. The defaults of a raise are those of a new
    /// MorphMaker preset (CPRE.cs lines 40 and 125-146).</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The version is not supported, or it is a version from 8 to 11 that
    /// the preset was not loaded with.</exception>
    /// <exception cref="InvalidOperationException">A field, a sculpt, a modifier or a tag holds a value that the new
    /// version cannot hold.</exception>
    public uint Version
    {
        get => _version;
        set
        {
            if (value == _version) return;
            if (!SupportedVersions.Contains(value))
                throw new ArgumentOutOfRangeException(nameof(value), value,
                    $"{Name} version {value} is not supported. The supported versions are {string.Join(", ", SupportedVersions)}.");
            // Planned difference from legacy (see the remarks): versions 8 to 11 are kept only. DECISIONS.md D-0026.
            if (value is not (Version7 or Version12) && value != _loadedVersion)
                throw new ArgumentOutOfRangeException(nameof(value), value,
                    $"{Name}: Version is {value}. The game has presets of version 7 and 12, and TS4 MorphMaker makes version 12. Version {value} is written only for a preset that was loaded with it. Set Version to 7 or 12.");
            // A field that the new version does not hold must have the default that a raise of the version gives it,
            // so that no value is lost without notice.
            if (value < Version11)
                RequireDefault(_bodyFrameGender, default, nameof(BodyFrameGender), value);
            if (value < Version8)
                RequireDefault(_species, DefaultSpecies, nameof(Species), value);
            if (value < Version9)
                RequireDefault(_subRegion, SimSubRegion.None, nameof(SubRegion), value);
            if (value < Version12 && _isPartSet == true)
                throw new InvalidOperationException(
                    $"{Name} version {value} has no {nameof(IsPartSet)}: set {nameof(IsPartSet)} to false first (it is true).");
            if (value < Version10)
            {
                int tag = _tags.FindIndex(t => t.Value > ushort.MaxValue);
                if (tag >= 0)
                    throw new InvalidOperationException(
                        $"{Name} version {value} stores tag values in 16 bits, and tag {tag} has the value 0x{_tags[tag].Value:X}. Change or remove the tag first.");
            }
            bool entryRegionsBefore = _version != 0 && _version < Version9;
            if (value >= Version9 && entryRegionsBefore)
            {
                // Version 9 and later hold no region for each entry. A region that equals the preset's region is what
                // a lower version gets back (see below), so only another region is lost. An entry with no region (a
                // list item that a property grid changed in place) has nothing to lose.
                int sculpt = _sculpts.FindIndex(s => s.Region is { } r && r != _region);
                if (sculpt >= 0)
                    throw new InvalidOperationException(EntryRegionLossMessage("sculpt", sculpt, _sculpts[sculpt].Region, value));
                int modifier = _modifiers.FindIndex(m => m.Region is { } r && r != _region);
                if (modifier >= 0)
                    throw new InvalidOperationException(EntryRegionLossMessage("modifier", modifier, _modifiers[modifier].Region, value));
            }

            if (_version == 0)
            {
                _presetNameKey = EmptyStringKey;
                _presetDescKey = EmptyStringKey;
            }
            _version = value;
            _bodyFrameGender = value >= Version11 ? _bodyFrameGender ?? 0 : null;
            _species = value >= Version8 ? _species ?? DefaultSpecies : null;
            _subRegion = value >= Version9 ? _subRegion ?? SimSubRegion.None : null;
            if (value >= Version9)
            {
                for (int i = 0; i < _sculpts.Count; i++)
                    _sculpts[i] = _sculpts[i] with { Region = null };
                for (int i = 0; i < _modifiers.Count; i++)
                    _modifiers[i] = _modifiers[i] with { Region = null };
            }
            else
            {
                // TS4 MorphMaker gives each new sculpt and modifier the region of the preset: the editor passes the
                // preset's region to the constructors (EditControls.cs lines 793-794, 841-842, 877-878 and 910-911,
                // constructors CPRE.cs lines 242-250 and 280-286). An entry that has no region yet gets it here.
                for (int i = 0; i < _sculpts.Count; i++)
                    _sculpts[i] = _sculpts[i] with { Region = _sculpts[i].Region ?? _region };
                for (int i = 0; i < _modifiers.Count; i++)
                    _modifiers[i] = _modifiers[i] with { Region = _modifiers[i].Region ?? _region };
            }
            if (value >= Version12)
            {
                _isPartSet ??= false;
            }
            else
            {
                _isPartSet = null;
                _casPartInstance = null;
                _partBodyType = null;
            }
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
    /// Sims4Studio <c>BodyFrameGender</c>, version 11 and later: the gender bits of <see cref="AgeGenderFlags"/>
    /// (<see cref="AgeGenderFlags.Male"/> 0x1000, <see cref="AgeGenderFlags.Female"/> 0x2000, both 0x3000, or 0 in
    /// three game resources). Null before version 11.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version holds the field, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version does not hold the field, and the value is not null.</exception>
    public AgeGenderFlags? BodyFrameGender
    {
        get => _bodyFrameGender;
        set => SetGated(ref _bodyFrameGender, value, Version11, nameof(BodyFrameGender));
    }

    /// <summary>
    /// Sims4Studio <c>Species</c>, version 8 and later: 1 is <see cref="Species.Human"/> and 2
    /// <see cref="Species.Dog"/> (Sims4Studio shows "LargeDog", 1 to 6 in game data). Null before
    /// version 8.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version holds the field, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version does not hold the field, and the value is not null.</exception>
    public Species? Species
    {
        get => _species;
        set => SetGated(ref _species, value, Version8, nameof(Species));
    }

    /// <summary>
    /// Sims4Studio <c>Region</c>, the face or body region (game <c>SimRegion</c>, TS4 MorphMaker
    /// <c>SimRegionPreset</c>): 0 is <see cref="SimRegion.Eyes"/>, 28 <see cref="SimRegion.Body"/> and 32
    /// <see cref="SimRegion.Fur"/> (0 to 12, 28 and 32 in game data, for example 12 for a full-face preset).
    /// </summary>
    public SimRegion Region
    {
        get => _region;
        set => Set(ref _region, value);
    }

    /// <summary>
    /// Sims4Studio <c>BodySubType</c>, TS4 MorphMaker <c>subRegion</c>, version 9 and later: the ear or tail variant of
    /// a pet region. Game data holds 0, or 1 and 2 (the two ear forms) in the ear presets of dogs, small dogs and cats.
    /// Null before version 9.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version holds the field, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version does not hold the field, and the value is not null.</exception>
    public SimSubRegion? SubRegion
    {
        get => _subRegion;
        set => SetGated(ref _subRegion, value, Version9, nameof(SubRegion));
    }

    /// <summary>
    /// Sims4Studio <c>Archetype</c>, TS4 MorphMaker <c>archetype</c>: the archetypes the preset is for (one bit, 0x1F
    /// or 0 in game data).
    /// </summary>
    public Archetypes Archetype
    {
        get => _archetype;
        set => Set(ref _archetype, value);
    }

    /// <summary>Sims4Studio <c>DisplayIndex</c> (0 to 1200 in game data, for example 10, 30, 999).</summary>
    public float DisplayIndex
    {
        get => _displayIndex;
        set => SetFloat(ref _displayIndex, value);
    }

    /// <summary>Sims4Studio <c>PresetNameKey</c>: a string table key (0x811C9DC5, the hash of an empty string, in all game data).</summary>
    public uint PresetNameKey
    {
        get => _presetNameKey;
        set => Set(ref _presetNameKey, value);
    }

    /// <summary>Sims4Studio <c>PresetDescKey</c>: a string table key (0x811C9DC5, the hash of an empty string, in all game data).</summary>
    public uint PresetDescKey
    {
        get => _presetDescKey;
        set => Set(ref _presetDescKey, value);
    }

    /// <summary>
    /// Sims4Studio <c>Sculpts</c>, in file order. Change the list with <see cref="AddSculpt"/>, <see cref="SetSculpt"/>,
    /// <see cref="RemoveSculpt"/>, <see cref="ClearSculpts"/> and <see cref="ReplaceSculptInstance"/>.
    /// </summary>
    public IReadOnlyList<CasPresetSculpt> Sculpts => _sculpts;

    /// <summary>
    /// Sims4Studio <c>Modifiers</c>: the weighted sim modifiers, in file order. Change the list with
    /// <see cref="AddModifier"/>, <see cref="SetModifier"/>, <see cref="RemoveModifier"/>, <see cref="ClearModifiers"/>
    /// and <see cref="ReplaceModifierInstance"/>.
    /// </summary>
    public IReadOnlyList<CasPresetModifier> Modifiers => _modifiers;

    /// <summary>
    /// Sims4Studio <c>IsPhisyiqueSet</c> (spelled so by Sims4Studio): true when the flag byte after the modifiers is 1,
    /// and the four physique values follow. Set to true, it gives each physique value that is null the value 0. Set to
    /// false, it makes the four values null.
    /// </summary>
    public bool IsPhysiqueSet
    {
        get => _isPhysiqueSet;
        set
        {
            if (value == _isPhysiqueSet) return;
            RequireNotEmpty();
            _isPhysiqueSet = value;
            _heavyValue = value ? _heavyValue ?? 0 : null;
            _fitValue = value ? _fitValue ?? 0 : null;
            _leanValue = value ? _leanValue ?? 0 : null;
            _bonyValue = value ? _bonyValue ?? 0 : null;
            OnChanged();
        }
    }

    /// <summary>
    /// Sims4Studio <c>HeavyValue</c>, TS4 MorphMaker <c>heavyValue</c>, the first float (0 to 1 in game data). Null when
    /// <see cref="IsPhysiqueSet"/> is false.
    /// </summary>
    /// <exception cref="ArgumentNullException"><see cref="IsPhysiqueSet"/> is true, and the value is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="IsPhysiqueSet"/> is false, and the value is not null.</exception>
    public float? HeavyValue
    {
        get => _heavyValue;
        set => SetPhysique(ref _heavyValue, value, nameof(HeavyValue));
    }

    /// <summary>
    /// Sims4Studio <c>FitValue</c>, TS4 MorphMaker <c>fitValue</c>, the second float (0 to 1 in game data). Null when
    /// <see cref="IsPhysiqueSet"/> is false.
    /// </summary>
    /// <exception cref="ArgumentNullException"><see cref="IsPhysiqueSet"/> is true, and the value is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="IsPhysiqueSet"/> is false, and the value is not null.</exception>
    public float? FitValue
    {
        get => _fitValue;
        set => SetPhysique(ref _fitValue, value, nameof(FitValue));
    }

    /// <summary>
    /// Sims4Studio <c>LeanValue</c>, TS4 MorphMaker <c>leanValue</c>, the third float (0 to 1 in game data). Null when
    /// <see cref="IsPhysiqueSet"/> is false.
    /// </summary>
    /// <exception cref="ArgumentNullException"><see cref="IsPhysiqueSet"/> is true, and the value is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="IsPhysiqueSet"/> is false, and the value is not null.</exception>
    public float? LeanValue
    {
        get => _leanValue;
        set => SetPhysique(ref _leanValue, value, nameof(LeanValue));
    }

    /// <summary>
    /// Sims4Studio <c>BonyValue</c>, TS4 MorphMaker <c>bonyValue</c>, the last float (0 to 1 in game data). Null when
    /// <see cref="IsPhysiqueSet"/> is false.
    /// </summary>
    /// <exception cref="ArgumentNullException"><see cref="IsPhysiqueSet"/> is true, and the value is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="IsPhysiqueSet"/> is false, and the value is not null.</exception>
    public float? BonyValue
    {
        get => _bonyValue;
        set => SetPhysique(ref _bonyValue, value, nameof(BonyValue));
    }

    /// <summary>
    /// Sims4Studio <c>IsPartSet</c>, version 12 only: true when the flag byte is 1, and a CAS part follows, null before
    /// version 12. Set to true, it gives <see cref="CasPartInstance"/> and <see cref="PartBodyType"/> the value 0 when
    /// they are null. Set to false, it makes them null.
    /// </summary>
    /// <exception cref="ArgumentNullException">The version is 12, and the value is null.</exception>
    /// <exception cref="InvalidOperationException">The version is below 12, and the value is not null.</exception>
    public bool? IsPartSet
    {
        get => _isPartSet;
        set
        {
            if (value == _isPartSet) return;
            RequireGate(value.HasValue, Version12, nameof(IsPartSet));
            _isPartSet = value;
            _casPartInstance = value == true ? _casPartInstance ?? 0 : null;
            _partBodyType = value == true ? _partBodyType ?? 0 : null;
            OnChanged();
        }
    }

    /// <summary>
    /// Sims4Studio <c>CASPartInstance</c>: instance id of a CAS part (0x034AEECB) resource, null when
    /// <see cref="IsPartSet"/> is not true.
    /// </summary>
    /// <exception cref="ArgumentNullException"><see cref="IsPartSet"/> is true, and the value is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="IsPartSet"/> is not true, and the value is not null.</exception>
    public ulong? CasPartInstance
    {
        get => _casPartInstance;
        set => SetPart(ref _casPartInstance, value, nameof(CasPartInstance));
    }

    /// <summary>
    /// Sims4Studio <c>PartBodyType</c>: the uint32 after <see cref="CasPartInstance"/>, a body type that Sims4Studio
    /// shows as text: 59 (the only value in game data) is "FurBody" (<see cref="BodyType.FurBody"/>), and "None" is
    /// shown when there is no part, null when <see cref="IsPartSet"/> is not true.
    /// </summary>
    /// <exception cref="ArgumentNullException"><see cref="IsPartSet"/> is true, and the value is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="IsPartSet"/> is not true, and the value is not null.</exception>
    public BodyType? PartBodyType
    {
        get => _partBodyType;
        set => SetPart(ref _partBodyType, value, nameof(PartBodyType));
    }

    /// <summary>Sims4Studio <c>ChanceForRandom</c> (1 in most game data, otherwise 0 to 0.8).</summary>
    public float ChanceForRandom
    {
        get => _chanceForRandom;
        set => SetFloat(ref _chanceForRandom, value);
    }

    /// <summary>
    /// Sims4Studio <c>Tags</c>, in file order. Before version 10 each value is stored in 16 bits, from version 10 in 32
    /// bits, like CAS parts before and from version 37. Change the list with <see cref="AddTag"/>,
    /// <see cref="SetTag"/>, <see cref="RemoveTag"/> and <see cref="ClearTags"/>.
    /// </summary>
    public IReadOnlyList<CaspFlag> Tags => _tags;

    /// <inheritdoc/>
    public CasPresetResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    #region Sculpts, modifiers and tags

    /// <summary>Adds a sculpt at the end of <see cref="Sculpts"/>.</summary>
    /// <exception cref="InvalidOperationException">The resource is empty, or the region of the sculpt does not match
    /// the version (see <see cref="CasPresetSculpt.Region"/>).</exception>
    public void AddSculpt(CasPresetSculpt sculpt)
    {
        RequireEntryRegion(sculpt.Region, "sculpt");
        _sculpts.Add(sculpt);
        OnChanged();
    }

    /// <summary>Replaces the sculpt at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="Sculpts"/>.</exception>
    /// <exception cref="InvalidOperationException">The resource is empty, or the region of the sculpt does not match
    /// the version.</exception>
    public void SetSculpt(int index, CasPresetSculpt sculpt)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _sculpts.Count);
        RequireEntryRegion(sculpt.Region, "sculpt");
        _sculpts[index] = sculpt;
        OnChanged();
    }

    /// <summary>Removes the first sculpt that equals <paramref name="sculpt"/>.</summary>
    /// <returns>True when a sculpt was removed.</returns>
    public bool RemoveSculpt(CasPresetSculpt sculpt)
    {
        if (!_sculpts.Remove(sculpt)) return false;
        OnChanged();
        return true;
    }

    /// <summary>Removes all sculpts.</summary>
    public void ClearSculpts()
    {
        if (_sculpts.Count == 0) return;
        _sculpts.Clear();
        OnChanged();
    }

    /// <summary>
    /// Gives each sculpt whose instance is <paramref name="oldInstance"/> the instance <paramref name="newInstance"/>
    /// (TS4 MorphMaker <c>ReplaceSculptInstance</c>, CPRE.cs lines 207-214). As there, a sculpt with the instance 0 is
    /// never changed.
    /// </summary>
    /// <returns>The number of sculpts changed.</returns>
    public int ReplaceSculptInstance(ulong oldInstance, ulong newInstance)
    {
        if (oldInstance == 0 || oldInstance == newInstance) return 0;
        int count = 0;
        for (int i = 0; i < _sculpts.Count; i++)
        {
            if (_sculpts[i].Instance != oldInstance) continue;
            _sculpts[i] = _sculpts[i] with { Instance = newInstance };
            count++;
        }
        if (count > 0) OnChanged();
        return count;
    }

    /// <summary>Adds a modifier at the end of <see cref="Modifiers"/>.</summary>
    /// <exception cref="InvalidOperationException">The resource is empty, or the region of the modifier does not match
    /// the version (see <see cref="CasPresetModifier.Region"/>).</exception>
    public void AddModifier(CasPresetModifier modifier)
    {
        RequireEntryRegion(modifier.Region, "modifier");
        _modifiers.Add(modifier);
        OnChanged();
    }

    /// <summary>Replaces the modifier at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="Modifiers"/>.</exception>
    /// <exception cref="InvalidOperationException">The resource is empty, or the region of the modifier does not match
    /// the version.</exception>
    public void SetModifier(int index, CasPresetModifier modifier)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _modifiers.Count);
        RequireEntryRegion(modifier.Region, "modifier");
        _modifiers[index] = modifier;
        OnChanged();
    }

    /// <summary>Removes the first modifier that equals <paramref name="modifier"/>.</summary>
    /// <returns>True when a modifier was removed.</returns>
    public bool RemoveModifier(CasPresetModifier modifier)
    {
        if (!_modifiers.Remove(modifier)) return false;
        OnChanged();
        return true;
    }

    /// <summary>Removes all modifiers.</summary>
    public void ClearModifiers()
    {
        if (_modifiers.Count == 0) return;
        _modifiers.Clear();
        OnChanged();
    }

    /// <summary>
    /// Gives each modifier whose instance is <paramref name="oldInstance"/> the instance <paramref name="newInstance"/>
    /// and keeps its weight (TS4 MorphMaker <c>ReplaceSmodInstance</c>, CPRE.cs lines 216-223). As there, a modifier
    /// with the instance 0 is never changed.
    /// </summary>
    /// <returns>The number of modifiers changed.</returns>
    public int ReplaceModifierInstance(ulong oldInstance, ulong newInstance)
    {
        if (oldInstance == 0 || oldInstance == newInstance) return 0;
        int count = 0;
        for (int i = 0; i < _modifiers.Count; i++)
        {
            if (_modifiers[i].Instance != oldInstance) continue;
            _modifiers[i] = _modifiers[i] with { Instance = newInstance };
            count++;
        }
        if (count > 0) OnChanged();
        return count;
    }

    /// <summary>Adds a tag at the end of <see cref="Tags"/>.</summary>
    /// <exception cref="InvalidOperationException">The resource is empty, or the version is below 10 and the value does
    /// not fit in 16 bits.</exception>
    public void AddTag(CaspFlag tag)
    {
        RequireTagValue(tag);
        _tags.Add(tag);
        OnChanged();
    }

    /// <summary>Replaces the tag at <paramref name="index"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not an index of <see cref="Tags"/>.</exception>
    /// <exception cref="InvalidOperationException">The resource is empty, or the version is below 10 and the value does
    /// not fit in 16 bits.</exception>
    public void SetTag(int index, CaspFlag tag)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _tags.Count);
        RequireTagValue(tag);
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
        // Source: legacy_references/TS4MorphMaker/src/CPRE.cs lines 66-123, 232-240, 269-278 and 305-317. The field
        // checks of each version are those of TS4 MorphMaker. Versions 7 and 12 were verified against game data.
        var reader = new BoundedSpanReader(data, Name);
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        bool entryRegions = version < Version9;

        var ageGenderFlags = (AgeGenderFlags)reader.ReadUInt32();
        AgeGenderFlags? bodyFrameGender = version >= Version11 ? (AgeGenderFlags)reader.ReadUInt32() : null;
        Species? species = version >= Version8 ? (Species)reader.ReadUInt32() : null;
        var region = (SimRegion)reader.ReadUInt32();
        SimSubRegion? subRegion = version >= Version9 ? (SimSubRegion)reader.ReadUInt32() : null;
        var archetype = (Archetypes)reader.ReadUInt32();
        float displayIndex = reader.ReadSingle();
        uint presetNameKey = reader.ReadUInt32();
        uint presetDescKey = reader.ReadUInt32();

        int sculptCount = reader.CheckCount(reader.ReadUInt32(), entryRegions ? 12 : 8, "sculpts");
        var sculpts = new List<CasPresetSculpt>(sculptCount);
        for (int i = 0; i < sculptCount; i++)
        {
            ulong instance = reader.ReadUInt64();
            sculpts.Add(new CasPresetSculpt(instance, entryRegions ? (SimRegion)reader.ReadUInt32() : null));
        }

        int modifierCount = reader.CheckCount(reader.ReadUInt32(), entryRegions ? 16 : 12, "modifiers");
        var modifiers = new List<CasPresetModifier>(modifierCount);
        for (int i = 0; i < modifierCount; i++)
        {
            ulong instance = reader.ReadUInt64();
            float weight = reader.ReadSingle();
            modifiers.Add(new CasPresetModifier(instance, weight, entryRegions ? (SimRegion)reader.ReadUInt32() : null));
        }

        bool isPhysiqueSet = ReadFlag(ref reader, "physique");
        float? heavy = null, fit = null, lean = null, bony = null;
        if (isPhysiqueSet)
        {
            heavy = reader.ReadSingle();
            fit = reader.ReadSingle();
            lean = reader.ReadSingle();
            bony = reader.ReadSingle();
        }

        bool? isPartSet = version >= Version12 ? ReadFlag(ref reader, "CAS part") : null;
        ulong? casPartInstance = null;
        BodyType? partBodyType = null;
        if (isPartSet == true)
        {
            casPartInstance = reader.ReadUInt64();
            partBodyType = (BodyType)reader.ReadUInt32();
        }

        float chanceForRandom = reader.ReadSingle();

        var tags = CaspFlagList.ReadTags(ref reader, use32BitValue: version >= Version10);
        reader.ExpectEnd();

        _version = version;
        _loadedVersion = version;
        _ageGenderFlags = ageGenderFlags;
        _bodyFrameGender = bodyFrameGender;
        _species = species;
        _region = region;
        _subRegion = subRegion;
        _archetype = archetype;
        _displayIndex = displayIndex;
        _presetNameKey = presetNameKey;
        _presetDescKey = presetDescKey;
        _sculpts = sculpts;
        _modifiers = modifiers;
        _isPhysiqueSet = isPhysiqueSet;
        _heavyValue = heavy;
        _fitValue = fit;
        _leanValue = lean;
        _bonyValue = bony;
        _isPartSet = isPartSet;
        _casPartInstance = casPartInstance;
        _partBodyType = partBodyType;
        _chanceForRandom = chanceForRandom;
        _tags = [.. tags];
    }

    // A flag byte is 0 or 1 in all game data. Any other value means the layout is not understood. Planned difference
    // from legacy (TS4 MorphMaker, the reference for this format): its reader (BinaryReader.ReadBoolean, CPRE.cs lines
    // 99 and 109) takes any byte that is not 0 as true, and its writer then writes 1, so the data would change.
    private static bool ReadFlag(ref BoundedSpanReader reader, string what)
    {
        int offset = reader.Position;
        byte flag = reader.ReadByte();
        if (flag > 1)
            throw new ResourceFormatException($"{Name}: the {what} flag at offset {offset} is {flag}, expected 0 or 1");
        return flag == 1;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">A sculpt, modifier or tag that was changed in the list itself (not
    /// through the methods of this class) does not fit the version: a region that the version does not hold, a missing
    /// region, or a tag value that does not fit in 16 bits.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (_version == 0) return ReadOnlyMemory<byte>.Empty;

        // The setters and the list methods keep each field in line with the version. A property grid replaces list
        // items in place, without those methods, so the items are checked here.
        bool entryRegions = _version < Version9;
        int badSculpt = _sculpts.FindIndex(s => s.Region.HasValue != entryRegions);
        if (badSculpt >= 0)
            throw new InvalidOperationException(EntryRegionMessage("sculpt", $"sculpt {badSculpt}"));
        int badModifier = _modifiers.FindIndex(m => m.Region.HasValue != entryRegions);
        if (badModifier >= 0)
            throw new InvalidOperationException(EntryRegionMessage("modifier", $"modifier {badModifier}"));
        bool wideTags = _version >= Version10;
        int badTag = wideTags ? -1 : _tags.FindIndex(t => t.Value > ushort.MaxValue);
        if (badTag >= 0)
            throw new InvalidOperationException(TagWidthMessage($"tag {badTag}", _tags[badTag].Value));

        // Source: legacy_references/TS4MorphMaker/src/CPRE.cs lines 148-205, 252-259, 288-296 and 326-337.
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(_version);
        w.Write((uint)_ageGenderFlags);
        if (_version >= Version11) w.Write((uint)_bodyFrameGender!.Value);
        if (_version >= Version8) w.Write((uint)_species!.Value);
        w.Write((uint)_region);
        if (_version >= Version9) w.Write((uint)_subRegion!.Value);
        w.Write((uint)_archetype);
        w.Write(_displayIndex);
        w.Write(_presetNameKey);
        w.Write(_presetDescKey);
        w.Write(_sculpts.Count);
        foreach (var sculpt in _sculpts)
        {
            w.Write(sculpt.Instance);
            if (entryRegions) w.Write((uint)sculpt.Region!.Value);
        }
        w.Write(_modifiers.Count);
        foreach (var modifier in _modifiers)
        {
            w.Write(modifier.Instance);
            w.Write(modifier.Weight);
            if (entryRegions) w.Write((uint)modifier.Region!.Value);
        }
        w.Write((byte)(_isPhysiqueSet ? 1 : 0));
        if (_isPhysiqueSet)
        {
            w.Write(_heavyValue!.Value);
            w.Write(_fitValue!.Value);
            w.Write(_leanValue!.Value);
            w.Write(_bonyValue!.Value);
        }
        if (_version >= Version12)
        {
            w.Write((byte)(_isPartSet == true ? 1 : 0));
            if (_isPartSet == true)
            {
                w.Write(_casPartInstance!.Value);
                w.Write((uint)_partBodyType!.Value);
            }
        }
        w.Write(_chanceForRandom);
        w.Write(_tags.Count);
        // Planned difference from legacy (TS4 MorphMaker, the reference for this format): its tag writer (CPRE.cs line
        // 335) cuts a value to 16 bits before version 10. This writer refuses such a value above, so that no tag
        // changes without notice.
        foreach (var tag in _tags)
        {
            w.Write(tag.Category);
            if (wideTags) w.Write(tag.Value);
            else w.Write((ushort)tag.Value);
        }
        w.Flush();
        return ms.ToArray();
    }

    private string EntryRegionLossMessage(string what, int index, SimRegion? region, uint newVersion) =>
        $"{Name} version {newVersion} has no region for each {what}, and {what} {index} has the region {region}, not the "
        + $"preset's {nameof(Region)} {_region}. Give the {what} the region {_region} first (Set{char.ToUpperInvariant(what[0])}{what[1..]}).";

    private static void RequireDefault<T>(T? field, T defaultValue, string property, uint newVersion) where T : struct
    {
        if (field is { } value && !EqualityComparer<T>.Default.Equals(value, defaultValue))
            throw new InvalidOperationException(
                $"{Name} version {newVersion} has no {property}: set {property} to {defaultValue} first (it is {value}).");
    }

    // The refusal of an entry whose region does not fit the version, from a list method or from the writer (an item
    // that a property grid changed in place). Each remedy works in both places: a raise of the version drops the
    // regions, and a lower one gives each entry with no region the preset's region.
    private string EntryRegionMessage(string what, string subject) => _version < Version9
        ? $"{Name} version {_version} needs a region for each {what}, and {subject} has none. Give the {what} a region, "
          + $"or set {nameof(Version)} to {VersionChoices(v => v >= Version9)} first."
        : $"{Name} version {_version} has no region for each {what}, and {subject} has one. Give the {what} no region "
          + $"(null), or set {nameof(Version)} to {VersionChoices(v => v < Version9)} first.";

    // The refusal of a tag value that does not fit in 16 bits, from a list method or from the writer.
    private string TagWidthMessage(string subject, uint value) =>
        $"{Name} version {_version} stores tag values in 16 bits, and {subject} has the value 0x{value:X}. Set "
        + $"{nameof(Version)} to {VersionChoices(v => v >= Version10)} first, or give the tag a value of 0x{ushort.MaxValue:X} or less.";

    // The versions that a set of Version takes and that the condition holds for, for the remedy of a message: 7 and 12,
    // and the kept-only version that the preset was loaded with (DECISIONS.md D-0026). For example "12", or "9 or 12".
    private string VersionChoices(Func<uint, bool> condition)
    {
        var versions = SupportedVersions
            .Where(v => (v is Version7 or Version12 || v == _loadedVersion) && condition(v))
            .ToList();
        return versions.Count switch
        {
            0 => "another version",
            1 => $"{versions[0]}",
            _ => $"{string.Join(", ", versions.Take(versions.Count - 1))} or {versions[^1]}",
        };
    }

    private void RequireNotEmpty()
    {
        if (_version == 0)
            throw new InvalidOperationException($"The {Name} is empty. Set {nameof(Version)} first.");
    }

    private void RequireGate(bool hasValue, uint firstVersion, string property)
    {
        RequireNotEmpty();
        bool held = _version >= firstVersion;
        if (held && !hasValue)
            throw new ArgumentNullException(property, $"{Name} version {_version} holds {property}, so it cannot be null.");
        if (!held && hasValue)
            throw new InvalidOperationException(
                $"{Name} version {_version} has no {property}. The field starts at version {firstVersion}. Set "
                + $"{nameof(Version)} to {VersionChoices(v => v >= firstVersion)} first.");
    }

    private void RequireEntryRegion(SimRegion? region, string what)
    {
        RequireNotEmpty();
        bool entryRegions = _version < Version9;
        if (region.HasValue != entryRegions)
            throw new InvalidOperationException(EntryRegionMessage(what, $"the new {what}"));
    }

    private void RequireTagValue(CaspFlag tag)
    {
        RequireNotEmpty();
        if (_version < Version10 && tag.Value > ushort.MaxValue)
            throw new InvalidOperationException(TagWidthMessage("the new tag", tag.Value));
    }

    private void Set<T>(ref T field, T value) where T : struct
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        RequireNotEmpty();
        field = value;
        OnChanged();
    }

    // A float compares by its bits, so that a set of -0 over 0, or of another NaN, is written.
    private void SetFloat(ref float field, float value)
    {
        if (BitConverter.SingleToInt32Bits(field) == BitConverter.SingleToInt32Bits(value)) return;
        RequireNotEmpty();
        field = value;
        OnChanged();
    }

    private void SetGated<T>(ref T? field, T? value, uint firstVersion, string property) where T : struct
    {
        if (EqualityComparer<T?>.Default.Equals(field, value)) return;
        RequireGate(value.HasValue, firstVersion, property);
        field = value;
        OnChanged();
    }

    private void SetPhysique(ref float? field, float? value, string property)
    {
        if (field.HasValue == value.HasValue
            && (!value.HasValue || BitConverter.SingleToInt32Bits(field!.Value) == BitConverter.SingleToInt32Bits(value.Value)))
            return;
        RequireNotEmpty();
        if (_isPhysiqueSet && !value.HasValue)
            throw new ArgumentNullException(property, $"{property} cannot be null while {nameof(IsPhysiqueSet)} is true.");
        if (!_isPhysiqueSet && value.HasValue)
            throw new InvalidOperationException($"{property} needs {nameof(IsPhysiqueSet)} to be true. Set it first.");
        field = value;
        OnChanged();
    }

    private void SetPart<T>(ref T? field, T? value, string property) where T : struct
    {
        if (EqualityComparer<T?>.Default.Equals(field, value)) return;
        RequireNotEmpty();
        if (_isPartSet == true && !value.HasValue)
            throw new ArgumentNullException(property, $"{property} cannot be null while {nameof(IsPartSet)} is true.");
        if (_isPartSet != true && value.HasValue)
            throw new InvalidOperationException($"{property} needs {nameof(IsPartSet)} to be true. Set it first.");
        field = value;
        OnChanged();
    }
}
