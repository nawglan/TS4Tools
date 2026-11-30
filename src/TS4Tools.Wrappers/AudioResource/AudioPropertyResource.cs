using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Audio property resource (tag PRPX, extension .propx): the playback properties of one sound, the audio clips it plays
/// and the parent property resource it inherits from.
/// Type ID: 0xFD04E3BE
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 271 ("0xFD04E3BE  PRPX   .propx").</para>
/// <para>The layout was verified against every resource of this type in the game install: 198,961 resources with data
/// (190,470 distinct contents; 10,080 more are empty) in versions 1 to 7. Each one parses to its last byte with this
/// layout. All counts are uint32; "hash" is uint32, "id" is uint64.</para>
/// <code>
/// uint16 version (1..7), uint64 parentInstance,
/// count, count * uint64 soundInstance
/// count, count * property group (count, count * property)
/// count, count * (hash, count, count * float)                          Unknown1
/// count, count * (id, float)            four times                     Unknown2 .. Unknown5
/// count, count * (id, uint8)                                           Unknown6
/// count, count * (hash, uint32)                                        Unknown7
/// count, count * (hash, float)                                         Unknown8
/// float Unknown9, float Unknown10, uint32 Unknown11
/// count, count * property                                              Properties
/// version 2+: count, count * (id, uint32)                              SoundReferences
/// version 3+: count, count * (id, uint32)                              Unknown12
/// version 4+: count, count * (id, uint8)    four times                 Seasons, Weather, Temperatures, Unknown13
/// version 5+: count, count * (id, uint8)                               Unknown14
/// version 6+: count, count * (id, uint8)                               Unknown15
/// version 7:  count, count * (id, uint8)                               Unknown16
/// property: hash key, uint16 type, value (see AudioPropertyType: float, uint32, uint64, uint8, string, curve)
/// </code>
/// <para>What the data shows:</para>
/// <list type="bullet">
/// <item><see cref="ParentInstance"/>: in 198,959 resources it is the instance of another resource of this type; the
/// chains end at <c>FD04E3BE:00000000:D27D923B395AB4E0</c>, the only resource with 0 here.</item>
/// <item><see cref="SoundInstances"/>: 791,372 of 793,183 ids are instances of audio resources (0x01A527DB and
/// 0x01EEF63A, group 0x001407EC) in the game install. The ids of <see cref="SoundReferences"/> match audio resources
/// too (11,578 of 11,642).</item>
/// <item>Property keys are FNV-1 32 hashes of lowercase names (for example "max_distance", "is_3d", "fade_in");
/// <see cref="AudioProperty.KnownNames"/> lists the names found.</item>
/// <item>The ids of <see cref="Seasons"/>, <see cref="Weather"/> and <see cref="Temperatures"/> are FNV-1 64 hashes of
/// the names of the game's seasons ("spring early" .. "winter late"), weather types ("sunny", "cloudy",
/// "thunderstorm", "blizzard", "heatwave", "sunshower") and temperatures ("freezing", "cold", "cool", "warm", "hot",
/// "burning"). The uint8 after each id is 0 or 1.</item>
/// <item>The other sections have neutral names because no data names them. The ids of <see cref="Unknown2"/> to
/// <see cref="Unknown6"/> are 0x3928 to 0x3936 or 0x3D747. The values of <see cref="Unknown12"/> are single bits.
/// <see cref="Unknown9"/> is infinity, 0 or a negative whole number; <see cref="Unknown11"/> is 0 or 1. The second
/// value of each <see cref="Unknown7"/> entry is 0 in all 49 entries in game data, so it could also be the count of
/// an empty list.</item>
/// </list>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class AudioPropertyResource : TypedResource
{
    /// <summary>Type ID for audio property resources.</summary>
    public const uint TypeId = 0xFD04E3BE;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 7;

    /// <summary>
    /// The versions the wrapper reads, in ascending order (1 to 7, all of them in game data). The file stores the
    /// version as a uint16.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [1, 2, 3, 4, 5, 6, 7];

    private const string Name = "Audio property";

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (1 to 7); 0 when empty.</summary>
    public ushort Version { get; private set; }

    /// <summary>Instance id of the audio property resource this one inherits from (0 only for the root).</summary>
    public ulong ParentInstance { get; private set; }

    /// <summary>Instance ids of the audio resources (0x01A527DB, 0x01EEF63A) of this sound.</summary>
    public IReadOnlyList<ulong> SoundInstances { get; private set; } = [];

    /// <summary>
    /// Property groups in the header. In game data each group has a "type" and a "name" text (for example
    /// "AmbienceTimeOfDayGC") and usually a curve.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<AudioProperty>> PropertyGroups { get; private set; } = [];

    /// <summary>First list of the header: a hash and a list of floats (8 floats in all game data).</summary>
    public IReadOnlyList<AudioHashFloats> Unknown1 { get; private set; } = [];

    /// <summary>Second list of the header: id and float.</summary>
    public IReadOnlyList<AudioIdFloat> Unknown2 { get; private set; } = [];

    /// <summary>Third list of the header: id and float.</summary>
    public IReadOnlyList<AudioIdFloat> Unknown3 { get; private set; } = [];

    /// <summary>Fourth list of the header: id and float.</summary>
    public IReadOnlyList<AudioIdFloat> Unknown4 { get; private set; } = [];

    /// <summary>Fifth list of the header: id and float.</summary>
    public IReadOnlyList<AudioIdFloat> Unknown5 { get; private set; } = [];

    /// <summary>Sixth list of the header: id and a uint8 (0 or 1).</summary>
    public IReadOnlyList<AudioIdFlag> Unknown6 { get; private set; } = [];

    /// <summary>Seventh list of the header: hash and uint32 (0 in all game data).</summary>
    public IReadOnlyList<AudioHashValue> Unknown7 { get; private set; } = [];

    /// <summary>Eighth list of the header: hash and float.</summary>
    public IReadOnlyList<AudioHashFloat> Unknown8 { get; private set; } = [];

    /// <summary>Float after the header lists (infinity, 0 or a negative whole number in game data).</summary>
    public float Unknown9 { get; private set; }

    /// <summary>Second float after the header lists.</summary>
    public float Unknown10 { get; private set; }

    /// <summary>uint32 before the properties (0 or 1 in game data).</summary>
    public uint Unknown11 { get; private set; }

    /// <summary>The typed properties of the sound.</summary>
    public IReadOnlyList<AudioProperty> Properties { get; private set; } = [];

    /// <summary>Audio resource instance ids with a uint32 (1 in most entries); empty in version 1.</summary>
    public IReadOnlyList<AudioIdValue> SoundReferences { get; private set; } = [];

    /// <summary>Ids with a uint32 that is a single bit; empty before version 3.</summary>
    public IReadOnlyList<AudioIdValue> Unknown12 { get; private set; } = [];

    /// <summary>Season ids (FNV-1 64 of names such as "spring early") with a uint8; empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> Seasons { get; private set; } = [];

    /// <summary>Weather ids (FNV-1 64 of names such as "sunny") with a uint8; empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> Weather { get; private set; } = [];

    /// <summary>Temperature ids (FNV-1 64 of names such as "cold") with a uint8; empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> Temperatures { get; private set; } = [];

    /// <summary>Ids with a uint8 (list after <see cref="Temperatures"/>); empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> Unknown13 { get; private set; } = [];

    /// <summary>Ids with a uint8; empty before version 5.</summary>
    public IReadOnlyList<AudioIdFlag> Unknown14 { get; private set; } = [];

    /// <summary>Ids with a uint8; empty before version 6.</summary>
    public IReadOnlyList<AudioIdFlag> Unknown15 { get; private set; } = [];

    /// <summary>Ids with a uint8; empty before version 7.</summary>
    public IReadOnlyList<AudioIdFlag> Unknown16 { get; private set; } = [];

    /// <inheritdoc/>
    public AudioPropertyResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, Name);
        ushort version = reader.ReadUInt16();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);

        ulong parent = reader.ReadUInt64();

        int count = reader.CheckCount(reader.ReadUInt32(), 8, "sound instances");
        ulong[] sounds = count == 0 ? [] : new ulong[count];
        for (int i = 0; i < count; i++)
            sounds[i] = reader.ReadUInt64();

        count = reader.CheckCount(reader.ReadUInt32(), 4, "property groups");
        IReadOnlyList<AudioProperty>[] groups = count == 0 ? [] : new IReadOnlyList<AudioProperty>[count];
        for (int i = 0; i < count; i++)
            groups[i] = ReadProperties(ref reader);

        count = reader.CheckCount(reader.ReadUInt32(), 8, "hashed float lists");
        AudioHashFloats[] unknown1 = count == 0 ? [] : new AudioHashFloats[count];
        for (int i = 0; i < count; i++)
        {
            uint hash = reader.ReadUInt32();
            int n = reader.CheckCount(reader.ReadUInt32(), 4, "floats");
            float[] values = n == 0 ? [] : new float[n];
            for (int j = 0; j < n; j++)
                values[j] = reader.ReadSingle();
            unknown1[i] = new AudioHashFloats(hash, values);
        }

        var unknown2 = ReadIdFloats(ref reader);
        var unknown3 = ReadIdFloats(ref reader);
        var unknown4 = ReadIdFloats(ref reader);
        var unknown5 = ReadIdFloats(ref reader);
        var unknown6 = ReadIdFlags(ref reader);

        count = reader.CheckCount(reader.ReadUInt32(), 8, "hash values");
        AudioHashValue[] unknown7 = count == 0 ? [] : new AudioHashValue[count];
        for (int i = 0; i < count; i++)
            unknown7[i] = new AudioHashValue(reader.ReadUInt32(), reader.ReadUInt32());

        count = reader.CheckCount(reader.ReadUInt32(), 8, "hash floats");
        AudioHashFloat[] unknown8 = count == 0 ? [] : new AudioHashFloat[count];
        for (int i = 0; i < count; i++)
            unknown8[i] = new AudioHashFloat(reader.ReadUInt32(), reader.ReadSingle());

        float unknown9 = reader.ReadSingle();
        float unknown10 = reader.ReadSingle();
        uint unknown11 = reader.ReadUInt32();
        var properties = ReadProperties(ref reader);

        // Each version adds lists at the end: 1 list in version 2, 2 in version 3, 6 in version 4, then one more per
        // version (see class remarks).
        AudioIdValue[] soundReferences = version >= 2 ? ReadIdValues(ref reader) : [];
        AudioIdValue[] unknown12 = version >= 3 ? ReadIdValues(ref reader) : [];
        AudioIdFlag[] seasons = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] weather = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] temperatures = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknown13 = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknown14 = version >= 5 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknown15 = version >= 6 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknown16 = version >= 7 ? ReadIdFlags(ref reader) : [];
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        ParentInstance = parent;
        SoundInstances = sounds;
        PropertyGroups = groups;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        Unknown5 = unknown5;
        Unknown6 = unknown6;
        Unknown7 = unknown7;
        Unknown8 = unknown8;
        Unknown9 = unknown9;
        Unknown10 = unknown10;
        Unknown11 = unknown11;
        Properties = properties;
        SoundReferences = soundReferences;
        Unknown12 = unknown12;
        Seasons = seasons;
        Weather = weather;
        Temperatures = temperatures;
        Unknown13 = unknown13;
        Unknown14 = unknown14;
        Unknown15 = unknown15;
        Unknown16 = unknown16;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;

    private static AudioProperty[] ReadProperties(ref BoundedSpanReader reader)
    {
        int count = reader.CheckCount(reader.ReadUInt32(), AudioProperty.MinSize, "properties");
        AudioProperty[] properties = count == 0 ? [] : new AudioProperty[count];
        for (int i = 0; i < count; i++)
            properties[i] = AudioProperty.Read(ref reader);
        return properties;
    }

    private static AudioIdFloat[] ReadIdFloats(ref BoundedSpanReader reader)
    {
        int count = reader.CheckCount(reader.ReadUInt32(), 12, "id/float entries");
        AudioIdFloat[] entries = count == 0 ? [] : new AudioIdFloat[count];
        for (int i = 0; i < count; i++)
            entries[i] = new AudioIdFloat(reader.ReadUInt64(), reader.ReadSingle());
        return entries;
    }

    private static AudioIdValue[] ReadIdValues(ref BoundedSpanReader reader)
    {
        int count = reader.CheckCount(reader.ReadUInt32(), 12, "id/value entries");
        AudioIdValue[] entries = count == 0 ? [] : new AudioIdValue[count];
        for (int i = 0; i < count; i++)
            entries[i] = new AudioIdValue(reader.ReadUInt64(), reader.ReadUInt32());
        return entries;
    }

    private static AudioIdFlag[] ReadIdFlags(ref BoundedSpanReader reader)
    {
        int count = reader.CheckCount(reader.ReadUInt32(), 9, "id/flag entries");
        AudioIdFlag[] entries = count == 0 ? [] : new AudioIdFlag[count];
        for (int i = 0; i < count; i++)
            entries[i] = new AudioIdFlag(reader.ReadUInt64(), reader.ReadByte());
        return entries;
    }
}
