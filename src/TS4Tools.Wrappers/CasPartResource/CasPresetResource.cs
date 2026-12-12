using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>One entry of <see cref="CasPresetResource.Sculpts"/> (Sims4Studio <c>Sculpts</c>).</summary>
/// <param name="Instance">Sims4Studio <c>Instance</c>: instance id of a sculpt (0x9D1AB874) resource.</param>
/// <param name="Region">
/// Version 7 only (null in version 12): the same kind of value as <see cref="CasPresetResource.Region"/>; it equals the
/// preset's region in nearly all game data. Sims4Studio shows a <c>Region</c> for each sculpt of a version 12 preset
/// too, where the data has none.
/// </param>
public readonly record struct CasPresetSculpt(ulong Instance, SimRegion? Region);

/// <summary>One entry of <see cref="CasPresetResource.Modifiers"/> (Sims4Studio <c>Modifiers</c>).</summary>
/// <param name="Instance">Sims4Studio <c>Instance</c>: instance id of a sim modifier (0xC5F6763E) resource.</param>
/// <param name="Weight">Sims4Studio <c>Weight</c>: how strongly the modifier is applied (0 to 1 in game data).</param>
/// <param name="Region">
/// Version 7 only (null in version 12): the region of the face or body that the modifier changes (a full-face preset
/// lists modifiers of regions 0 to 10, a body preset modifiers of regions 14 to 27). Sims4Studio shows a <c>Region</c>
/// for each modifier of a version 12 preset too, where the data has none.
/// </param>
public readonly record struct CasPresetModifier(ulong Instance, float Weight, SimRegion? Region);

/// <summary>
/// CAS preset (Sims4Studio <c>CASPreset</c>): a face or body preset of Create a Sim, made of sculpts and weighted sim
/// modifiers.
/// Type ID: 0xEAA32ADD
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 257 lists it only as <c>UNKN .bnry</c>. The content lists sculpt (0x9D1AB874) and sim modifier
/// (0xC5F6763E) instance ids, each modifier with a weight, plus CAS tags in the format of CAS parts (legacy
/// CASPartResource/Handlers/Flag.cs, see <see cref="CaspFlag"/>).</para>
/// <para>The layout was verified against every resource of this type in the game install (7,115 resources, 2,720
/// distinct contents, none empty). Two versions exist:</para>
/// <code>
/// uint32 version (7 or 12), uint32 ageGenderFlags,
/// version 12 only: uint32 bodyFrameGender, uint32 species,
/// uint32 region,
/// version 12 only: uint32 bodySubType,
/// uint32 archetype, float displayIndex, uint32 presetNameKey, uint32 presetDescKey,
/// uint32 sculptCount,   sculptCount times:   uint64 instance, (version 7: uint32 region)
/// uint32 modifierCount, modifierCount times: uint64 instance, float weight, (version 7: uint32 region)
/// uint8 isPhysiqueSet (0 or 1), if 1: float heavyValue, fitValue, leanValue, bonyValue,
/// version 12 only: uint8 isPartSet (0 or 1), if 1: uint64 casPartInstance, uint32 partBodyType,
/// float chanceForRandom,
/// uint32 tagCount, tagCount times: uint16 category, uint16 value (version 7) or uint32 value (version 12)
/// </code>
/// <para>The names come from the Sims4Studio exports of 4 version 12 resources (<c>EAA32ADD:00000000:</c>
/// <c>0000000000001FFC</c>, <c>0000000000001FFD</c>, <c>00000000000063B4</c> and <c>0000000000027B28</c>), whose values
/// match the data: <c>AgeGenderFlags</c>, <c>BodyFrameGender</c> (0x2000, 0x3000), <c>Species</c> ("Human" 1,
/// "LargeDog" 2, the game's <c>DOG</c>), <c>Region</c> ("EYES" 0, "BODY" 28, "FUR" 32), <c>BodySubType</c> 0, <c>Archetype</c> ("NONE" 0,
/// "CAUCASIAN" 1, "ASIAN" 4), <c>DisplayIndex</c> (0, 10, 30), <c>PresetNameKey</c> and <c>PresetDescKey</c>
/// 0x811C9DC5 (the FNV-32 hash of an empty string, in all game data), the sculpts, the modifiers with their weights,
/// <c>IsPhisyiqueSet</c> (Sims4Studio's spelling; the property is <see cref="IsPhysiqueSet"/>), <c>IsPartSet</c>,
/// <c>ChanceForRandom</c> 1 and the tags. The physique preset 63B4 has <c>HeavyValue</c> 0.41, <c>FitValue</c> 0,
/// <c>LeanValue</c> 0 and <c>BonyValue</c> 0.26, and the data holds 0.41, 0, 0, 0.26: Heavy is first and Bony last,
/// while the order of Fit and Lean (both 0) follows the Sims4Studio order. The fur preset 27B28 has
/// <c>CASPartInstance</c> 0x26475 and <c>PartBodyType</c> "FurBody", and the data holds the instance and then the
/// uint32 59. In 27B28 the uint32 after <see cref="BodyFrameGender"/> is 2 ("LargeDog"), which places
/// <see cref="Species"/>. Two places come from the data, not from the exports, because the values there are equal or 0
/// in every export: <see cref="BodySubType"/> is the uint32 that version 12 adds after <see cref="Region"/> (0, 1 or 2
/// in game data), and <see cref="PresetNameKey"/> comes before <see cref="PresetDescKey"/> as in the Sims4Studio order.
/// Sims4Studio also shows a <c>Region</c> text for each sculpt and modifier of a version 12 preset, where the data has
/// none; that text is "EYES" even for the body modifiers of 63B4, so it is not used. <see cref="Archetype"/> holds the
/// bits 0x01 to 0x10, or 0x1F, in game data; <see cref="DisplayIndex"/> 0 to 1200.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class CasPresetResource : TypedResource
{
    /// <summary>Type ID for CAS presets.</summary>
    public const uint TypeId = 0xEAA32ADD;

    /// <summary>The older version found in game data.</summary>
    public const uint Version7 = 7;

    /// <summary>The newer version found in game data.</summary>
    public const uint Version12 = 12;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version12;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version7, Version12];

    private const string Name = "CAS preset";

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (7 or 12); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio <c>AgeGenderFlags</c>: the ages and genders the preset is for.</summary>
    public AgeGenderFlags AgeGenderFlags { get; private set; }

    /// <summary>
    /// Sims4Studio <c>BodyFrameGender</c>, version 12 only: the gender bits of <see cref="AgeGenderFlags"/>
    /// (<see cref="AgeGenderFlags.Male"/> 0x1000, <see cref="AgeGenderFlags.Female"/> 0x2000, both 0x3000, or 0 in
    /// three game resources); null in version 7.
    /// </summary>
    public AgeGenderFlags? BodyFrameGender { get; private set; }

    /// <summary>
    /// Sims4Studio <c>Species</c>, version 12 only: 1 is <see cref="Species.Human"/> and 2 <see cref="Species.Dog"/>
    /// (Sims4Studio shows "LargeDog"; 1 to 6 in game data); null in version 7.
    /// </summary>
    public Species? Species { get; private set; }

    /// <summary>
    /// Sims4Studio <c>Region</c>, the face or body region (game <c>SimRegion</c>): 0 is <see cref="SimRegion.Eyes"/>, 28
    /// <see cref="SimRegion.Body"/> and 32 <see cref="SimRegion.Fur"/> (0 to 12, 28 and 32 in game data; for example 12
    /// for a full-face preset).
    /// </summary>
    public SimRegion Region { get; private set; }

    /// <summary>Sims4Studio <c>BodySubType</c>, version 12 only: 0, 1 or 2 in game data; null in version 7.</summary>
    public uint? BodySubType { get; private set; }

    /// <summary>
    /// Sims4Studio <c>Archetype</c>, which Sims4Studio shows as text: 0 is "NONE", 1 "CAUCASIAN" and 4 "ASIAN" (bits
    /// 0x01 to 0x10, 0x1F or 0 in game data).
    /// </summary>
    public uint Archetype { get; private set; }

    /// <summary>Sims4Studio <c>DisplayIndex</c> (0 to 1200 in game data, for example 10, 30, 999).</summary>
    public float DisplayIndex { get; private set; }

    /// <summary>Sims4Studio <c>PresetNameKey</c>: a string table key (0x811C9DC5, the hash of an empty string, in all game data).</summary>
    public uint PresetNameKey { get; private set; }

    /// <summary>Sims4Studio <c>PresetDescKey</c>: a string table key (0x811C9DC5, the hash of an empty string, in all game data).</summary>
    public uint PresetDescKey { get; private set; }

    /// <summary>Sims4Studio <c>Sculpts</c>, in file order.</summary>
    public IReadOnlyList<CasPresetSculpt> Sculpts { get; private set; } = [];

    /// <summary>Sims4Studio <c>Modifiers</c>: the weighted sim modifiers, in file order.</summary>
    public IReadOnlyList<CasPresetModifier> Modifiers { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>IsPhisyiqueSet</c> (spelled so by Sims4Studio): true when the flag byte after the modifiers is 1, and
    /// the four physique values follow.
    /// </summary>
    public bool IsPhysiqueSet { get; private set; }

    /// <summary>Sims4Studio <c>HeavyValue</c>, the first float (0 to 1 in game data); null when <see cref="IsPhysiqueSet"/> is false.</summary>
    public float? HeavyValue { get; private set; }

    /// <summary>Sims4Studio <c>FitValue</c> (0 to 1 in game data; place among the middle two inferred, see remarks); null when <see cref="IsPhysiqueSet"/> is false.</summary>
    public float? FitValue { get; private set; }

    /// <summary>Sims4Studio <c>LeanValue</c> (0 to 1 in game data; place among the middle two inferred, see remarks); null when <see cref="IsPhysiqueSet"/> is false.</summary>
    public float? LeanValue { get; private set; }

    /// <summary>Sims4Studio <c>BonyValue</c>, the last float (0 to 1 in game data); null when <see cref="IsPhysiqueSet"/> is false.</summary>
    public float? BonyValue { get; private set; }

    /// <summary>
    /// Sims4Studio <c>IsPartSet</c>, version 12 only: true when the flag byte is 1, and a CAS part follows; null in
    /// version 7.
    /// </summary>
    public bool? IsPartSet { get; private set; }

    /// <summary>
    /// Sims4Studio <c>CASPartInstance</c>: instance id of a CAS part (0x034AEECB) resource; null when
    /// <see cref="IsPartSet"/> is not true.
    /// </summary>
    public ulong? CasPartInstance { get; private set; }

    /// <summary>
    /// Sims4Studio <c>PartBodyType</c>: the uint32 after <see cref="CasPartInstance"/>, a body type that Sims4Studio
    /// shows as text: 59 (the only value in game data) is "FurBody" (<see cref="BodyType.FurBody"/>), and "None" is shown when there is no part; null
    /// when <see cref="IsPartSet"/> is not true.
    /// </summary>
    public BodyType? PartBodyType { get; private set; }

    /// <summary>Sims4Studio <c>ChanceForRandom</c> (1 in most game data, otherwise 0 to 0.8).</summary>
    public float ChanceForRandom { get; private set; }

    /// <summary>
    /// Sims4Studio <c>Tags</c>, in file order. Version 7 stores each value in 16 bits, version 12 in 32 bits, like CAS
    /// parts before and from version 37.
    /// </summary>
    public IReadOnlyList<CaspFlag> Tags { get; private set; } = [];

    /// <inheritdoc/>
    public CasPresetResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, Name);
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        bool v12 = version == Version12;

        var ageGenderFlags = (AgeGenderFlags)reader.ReadUInt32();
        uint? bodyFrameGender = v12 ? reader.ReadUInt32() : null;
        Species? species = v12 ? (Species)reader.ReadUInt32() : null;
        var region = (SimRegion)reader.ReadUInt32();
        uint? bodySubType = v12 ? reader.ReadUInt32() : null;
        uint archetype = reader.ReadUInt32();
        float displayIndex = reader.ReadSingle();
        uint presetNameKey = reader.ReadUInt32();
        uint presetDescKey = reader.ReadUInt32();

        int sculptCount = reader.CheckCount(reader.ReadUInt32(), v12 ? 8 : 12, "sculpts");
        var sculpts = new CasPresetSculpt[sculptCount];
        for (int i = 0; i < sculptCount; i++)
        {
            ulong instance = reader.ReadUInt64();
            sculpts[i] = new CasPresetSculpt(instance, v12 ? null : (SimRegion)reader.ReadUInt32());
        }

        int modifierCount = reader.CheckCount(reader.ReadUInt32(), v12 ? 12 : 16, "modifiers");
        var modifiers = new CasPresetModifier[modifierCount];
        for (int i = 0; i < modifierCount; i++)
        {
            ulong instance = reader.ReadUInt64();
            float weight = reader.ReadSingle();
            modifiers[i] = new CasPresetModifier(instance, weight, v12 ? null : (SimRegion)reader.ReadUInt32());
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

        bool? isPartSet = v12 ? ReadFlag(ref reader, "CAS part") : null;
        ulong? casPartInstance = null;
        BodyType? partBodyType = null;
        if (isPartSet == true)
        {
            casPartInstance = reader.ReadUInt64();
            partBodyType = (BodyType)reader.ReadUInt32();
        }

        float chanceForRandom = reader.ReadSingle();

        var tags = CaspFlagList.ReadTags(ref reader, use32BitValue: v12);
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGenderFlags = ageGenderFlags;
        BodyFrameGender = (AgeGenderFlags?)bodyFrameGender;
        Species = species;
        Region = region;
        BodySubType = bodySubType;
        Archetype = archetype;
        DisplayIndex = displayIndex;
        PresetNameKey = presetNameKey;
        PresetDescKey = presetDescKey;
        Sculpts = sculpts;
        Modifiers = modifiers;
        IsPhysiqueSet = isPhysiqueSet;
        HeavyValue = heavy;
        FitValue = fit;
        LeanValue = lean;
        BonyValue = bony;
        IsPartSet = isPartSet;
        CasPartInstance = casPartInstance;
        PartBodyType = partBodyType;
        ChanceForRandom = chanceForRandom;
        Tags = tags;
    }

    // A flag byte is 0 or 1 in all game data; any other value means the layout is not understood.
    private static bool ReadFlag(ref BoundedSpanReader reader, string what)
    {
        int offset = reader.Position;
        byte flag = reader.ReadByte();
        if (flag > 1)
            throw new ResourceFormatException($"{Name}: the {what} flag at offset {offset} is {flag}, expected 0 or 1");
        return flag == 1;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
