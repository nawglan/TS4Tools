using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>One entry of <see cref="CasPresetResource.Sculpts"/>.</summary>
/// <param name="SculptInstance">Instance id of a sculpt (0x9D1AB874) resource.</param>
/// <param name="Region">
/// Version 7 only (null in version 12): the same kind of value as <see cref="CasPresetResource.Region"/>; it equals the
/// preset's region in nearly all game data.
/// </param>
public readonly record struct CasPresetSculpt(ulong SculptInstance, uint? Region);

/// <summary>One entry of <see cref="CasPresetResource.Modifiers"/>.</summary>
/// <param name="ModifierInstance">Instance id of a sim modifier (0xC5F6763E) resource.</param>
/// <param name="Weight">How strongly the modifier is applied (0 to 1 in game data; the name is inferred).</param>
/// <param name="Region">
/// Version 7 only (null in version 12): the region of the face or body that the modifier changes (inferred: a full-face
/// preset lists modifiers of regions 0 to 10, a body preset modifiers of regions 14 to 27).
/// </param>
public readonly record struct CasPresetModifier(ulong ModifierInstance, float Weight, uint? Region);

/// <summary>The optional CAS part reference of a version 12 <see cref="CasPresetResource"/>.</summary>
/// <param name="CasPartInstance">Instance id of a CAS part (0x034AEECB) resource.</param>
/// <param name="Unknown">Value after the instance id (59 in all game data; meaning not established).</param>
public readonly record struct CasPresetPartReference(ulong CasPartInstance, uint Unknown);

/// <summary>
/// CAS preset: a face or body preset of Create a Sim, made of sculpts and weighted sim modifiers.
/// Type ID: 0xEAA32ADD
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 257 lists it only as <c>UNKN .bnry</c>. Community tools call it a CAS preset; the content agrees:
/// it lists sculpt (0x9D1AB874) and sim modifier (0xC5F6763E) instance ids, each modifier with a weight, plus CAS tags
/// in the format of CAS parts (legacy CASPartResource/Handlers/Flag.cs, see <see cref="CaspFlag"/>).</para>
/// <para>The layout was verified against every resource of this type in the game install (7,115 resources, 2,720
/// distinct contents, none empty). Two versions exist:</para>
/// <code>
/// uint32 version (7 or 12), uint32 ageGender,
/// version 12 only: uint32 unknown1, uint32 unknown2,
/// uint32 region,
/// version 12 only: uint32 unknown3,
/// uint32 unknown4, float unknown5, uint32 unknown6, uint32 unknown7,
/// uint32 sculptCount,   sculptCount times:   uint64 sculpt, (version 7: uint32 region)
/// uint32 modifierCount, modifierCount times: uint64 modifier, float weight, (version 7: uint32 region)
/// uint8 hasUnknownFloats (0 or 1), if 1: float x 4,
/// version 12 only: uint8 hasPartReference (0 or 1), if 1: uint64 casPart, uint32 unknown,
/// float unknown8,
/// uint32 tagCount, tagCount times: uint16 category, uint16 value (version 7) or uint32 value (version 12)
/// </code>
/// <para>Confirmed from game data: the instance ids (every sculpt, modifier and CAS part id is the instance of a
/// resource of that type in the game), the age and gender flags, and the tags. <see cref="Region"/> is inferred: its
/// values (0 to 12, 28, 32) match the face and body regions of the game, and in version 7 the region of each sculpt and
/// modifier agrees with it. All other values have neutral names: <see cref="Unknown1"/> holds only gender bits (0x1000,
/// 0x2000 or 0x3000), <see cref="Unknown4"/> holds the bits 0x01 to 0x10 or 0x1F, <see cref="Unknown5"/> looks like a
/// sort order (0 to 1200, for example 10, 30, 999), and <see cref="Unknown6"/> and <see cref="Unknown7"/> are 0x811C9DC5 (the
/// 32-bit FNV hash of an empty string) in all game data.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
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

    /// <summary>The ages and genders the preset is for.</summary>
    public AgeGenderFlags AgeGender { get; private set; }

    /// <summary>Version 12 only: gender bits 0x1000, 0x2000 or 0x3000 (meaning not established); null in version 7.</summary>
    public uint? Unknown1 { get; private set; }

    /// <summary>Version 12 only: 1 to 6 in game data (meaning not established); null in version 7.</summary>
    public uint? Unknown2 { get; private set; }

    /// <summary>
    /// The face or body region of the preset (inferred, see remarks; for example 12 for a full-face preset and 28 for a
    /// body preset).
    /// </summary>
    public uint Region { get; private set; }

    /// <summary>Version 12 only: 0, 1 or 2 in game data (meaning not established); null in version 7.</summary>
    public uint? Unknown3 { get; private set; }

    /// <summary>Bits 0x01 to 0x10, 0x1F or 0 in game data (meaning not established).</summary>
    public uint Unknown4 { get; private set; }

    /// <summary>0 to 1200 in game data (for example 10, 30, 999); perhaps a sort order (meaning not established).</summary>
    public float Unknown5 { get; private set; }

    /// <summary>0x811C9DC5 (FNV-32 of an empty string) in all game data (meaning not established).</summary>
    public uint Unknown6 { get; private set; }

    /// <summary>0x811C9DC5 (FNV-32 of an empty string) in all game data (meaning not established).</summary>
    public uint Unknown7 { get; private set; }

    /// <summary>The sculpts, in file order.</summary>
    public IReadOnlyList<CasPresetSculpt> Sculpts { get; private set; } = [];

    /// <summary>The weighted sim modifiers, in file order.</summary>
    public IReadOnlyList<CasPresetModifier> Modifiers { get; private set; } = [];

    /// <summary>
    /// Four floats that follow a flag byte of 1 (0 to 1 in game data; meaning not established); null when the flag
    /// is 0.
    /// </summary>
    public IReadOnlyList<float>? UnknownFloats { get; private set; }

    /// <summary>Version 12 only: the CAS part that follows a flag byte of 1; null when the flag is 0 and in version 7.</summary>
    public CasPresetPartReference? PartReference { get; private set; }

    /// <summary>Float before the tags (1 in most game data, otherwise 0 to 0.8; meaning not established).</summary>
    public float Unknown8 { get; private set; }

    /// <summary>
    /// The CAS tags, in file order. Version 7 stores each value in 16 bits, version 12 in 32 bits, like CAS parts before
    /// and from version 37.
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

        var ageGender = (AgeGenderFlags)reader.ReadUInt32();
        uint? unknown1 = v12 ? reader.ReadUInt32() : null;
        uint? unknown2 = v12 ? reader.ReadUInt32() : null;
        uint region = reader.ReadUInt32();
        uint? unknown3 = v12 ? reader.ReadUInt32() : null;
        uint unknown4 = reader.ReadUInt32();
        float unknown5 = reader.ReadSingle();
        uint unknown6 = reader.ReadUInt32();
        uint unknown7 = reader.ReadUInt32();

        int sculptCount = reader.CheckCount(reader.ReadUInt32(), v12 ? 8 : 12, "sculpts");
        var sculpts = new CasPresetSculpt[sculptCount];
        for (int i = 0; i < sculptCount; i++)
        {
            ulong instance = reader.ReadUInt64();
            sculpts[i] = new CasPresetSculpt(instance, v12 ? null : reader.ReadUInt32());
        }

        int modifierCount = reader.CheckCount(reader.ReadUInt32(), v12 ? 12 : 16, "modifiers");
        var modifiers = new CasPresetModifier[modifierCount];
        for (int i = 0; i < modifierCount; i++)
        {
            ulong instance = reader.ReadUInt64();
            float weight = reader.ReadSingle();
            modifiers[i] = new CasPresetModifier(instance, weight, v12 ? null : reader.ReadUInt32());
        }

        float[]? unknownFloats = null;
        if (ReadFlag(ref reader, "unknown floats"))
            unknownFloats = [reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()];

        CasPresetPartReference? partReference = null;
        if (v12 && ReadFlag(ref reader, "CAS part reference"))
        {
            ulong instance = reader.ReadUInt64();
            partReference = new CasPresetPartReference(instance, reader.ReadUInt32());
        }

        float unknown8 = reader.ReadSingle();

        int tagSize = CaspFlag.GetSerializedSize(use32BitValue: v12);
        int tagCount = reader.CheckCount(reader.ReadUInt32(), tagSize, "tags");
        var tags = new CaspFlag[tagCount];
        for (int i = 0; i < tagCount; i++)
            tags[i] = CaspFlag.Parse(reader.ReadSpan(tagSize), use32BitValue: v12);
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGender = ageGender;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Region = region;
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        Unknown5 = unknown5;
        Unknown6 = unknown6;
        Unknown7 = unknown7;
        Sculpts = sculpts;
        Modifiers = modifiers;
        UnknownFloats = unknownFloats;
        PartReference = partReference;
        Unknown8 = unknown8;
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
