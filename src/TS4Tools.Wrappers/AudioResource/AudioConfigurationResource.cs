using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Audio configuration (Sims4Studio <c>AudioConfigurationResource</c>; tag PRPX, extension .propx): the playback
/// properties of one sound, the audio clips it plays and the parent configuration it inherits from.
/// Type ID: 0xFD04E3BE
/// </summary>
/// <remarks>
/// <para>Do not confuse the legacy tag PRPX with the game's PROPX: the game's <c>Types.PROPX</c> is 0x39B2AA4A, a
/// different type (<c>sims4/resources.pyc</c> in <c>Data/Simulation/Gameplay/core.zip</c>), which the game's scripts
/// use for audio property references (for example <c>objects/components/video.pyc</c>). The game's <c>Types</c> has no
/// name for 0xFD04E3BE.</para>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 271 ("0xFD04E3BE  PRPX   .propx").</para>
/// <para>The layout was verified against every resource of this type in the game install: 198,961 resources with data
/// (190,470 distinct contents; 10,080 more are empty) in versions 1 to 7. Each one parses to its last byte with this
/// layout. All counts are uint32; "hash" is uint32, "id" is uint64.</para>
/// <code>
/// uint16 version (1..7), uint64 parentKey,
/// count, count * uint64 sample                                         Samples
/// count, count * group (count, count * entry)                          GlobalConditions
/// count, count * (hash, count, count * float)                          IMusic
/// count, count * (id, float)            four times                     MoodPitchChange .. MoodAttenuations
/// count, count * (id, uint8)                                           MoodPlays
/// count, count * (hash, float)                                         VuMeterFacialOverlayModsOffset
/// count, count * (hash, float)                                         VuMeterFacialOverlayModsScale
/// float Gain, float Attenuation, uint8 AggregateGain, uint8 PolyphonyDiffersFromBase1 .. 3
/// count, count * entry                                                 Properties
/// version 2+: count, count * (id, uint32)                              SamplesWeights
/// version 3+: count, count * (id, uint32)                              UnknownList1
/// version 4+: count, count * (id, uint8)    four times                 Seasons, Weather, Temperatures, UnknownList2
/// version 5+: count, count * (id, uint8)                               UnknownList3
/// version 6+: count, count * (id, uint8)                               UnknownList4
/// version 7:  count, count * (id, uint8)                               UnknownList5
/// entry: hash key, uint16 data type, value (see AudioConfigDataType: float, uint32, uint64, uint8, string, curve)
/// </code>
/// <para>The names come from the Sims4Studio exports of 3 resources: <c>FD04E3BE:00000000:000214009A648AA4</c> and
/// <c>000214009A648AA5</c> (version 3) and the root <c>D27D923B395AB4E0</c> (version 7). Their values match the data:
/// <c>ParentKey</c>, <c>Samples</c>, the <c>Properties</c> entries (122 in the root, with all six data types),
/// <see cref="MoodPlays"/> (15 entries of a uint64 key and a boolean in the root, the only (id, uint8) list of the
/// header) and the two vuMeter lists (9 entries each in the root: <see cref="VuMeterFacialOverlayModsOffset"/> is the
/// first (hash, 4 bytes) list, with values 0, and <see cref="VuMeterFacialOverlayModsScale"/> the second, with values
/// 1). Sims4Studio shows the offset values as numbers, as it shows floats, not as the hex text it uses for uint32
/// values, so they are read as floats (the wrapper read them as uint32 before; they are 0 in all game data, so the
/// bytes are the same). The other lists of the header are empty in all three exports, so their names come from their
/// order: Sims4Studio shows 9 lists there, in the same order as the 9 lists of the data, and the types fit the names (the groups of
/// <see cref="GlobalConditions"/> have names such as "AmbienceTimeOfDayGC"; the ids of the four mood lists and of
/// <see cref="MoodPlays"/> are 0x3928 to 0x3936 or 0x3D747, which look like mood ids). Sims4Studio shows six numbers in
/// the 12 bytes before <see cref="Properties"/>, which the wrapper read before as float, float, uint32: over all
/// 190,470 distinct resources the first two hold float values in decibel-like steps (infinity, 0, -0.5, 3, -6, ...), the 9th byte is 0
/// or 1 and the last three are always 0, so they are read as two floats and four bytes. Sims4Studio shows
/// <c>Properties</c> as an object with a <c>ConfigEntries</c> list and <c>iMusic</c> as an object with an
/// <c>Entries</c> list; the wrapper gives the lists directly as <see cref="Properties"/> and <see cref="IMusic"/>.</para>
/// <para>After <see cref="Properties"/> Sims4Studio shows <c>SamplesWeights</c> and seven lists labelled only
/// <c>L1</c> to <c>L7</c>; the data has up to 9 lists there (one per version from 2 to 7, four in version 4). The root
/// export lines them up by count and by bytes: <c>SamplesWeights</c> (0 entries) is <see cref="SamplesWeights"/>, whose
/// ids are audio sample instances with a uint32 (1 in most entries); <c>L1</c> (12) is <see cref="Seasons"/>,
/// <c>L2</c> (13) <see cref="Weather"/>, <c>L3</c> (6) <see cref="Temperatures"/>, <c>L4</c> (3)
/// <see cref="UnknownList2"/>, <c>L5</c> (4) <see cref="UnknownList3"/>, <c>L6</c> (3) <see cref="UnknownList4"/> and
/// <c>L7</c> (6) <see cref="UnknownList5"/>; Sims4Studio shows each entry as the 9 bytes of a uint64 and a uint8.
/// Sims4Studio does not show <see cref="UnknownList1"/>, the second (id, uint32) list that version 3 adds (empty in all
/// three exports). Seasons, weather and temperatures keep the names that their ids prove (see below).</para>
/// <para>What the data shows:</para>
/// <list type="bullet">
/// <item><see cref="ParentKey"/>: in 198,959 resources it is the instance of another resource of this type; the
/// chains end at <c>FD04E3BE:00000000:D27D923B395AB4E0</c>, the only resource with 0 here.</item>
/// <item><see cref="Samples"/>: 791,372 of 793,183 ids are instances of audio resources (0x01A527DB and 0x01EEF63A,
/// group 0x001407EC) in the game install. The ids of <see cref="SamplesWeights"/> match audio resources too (11,578 of
/// 11,642).</item>
/// <item>Entry keys are FNV-1 32 hashes of lowercase names (for example "max_distance", "is_3d", "fade_in");
/// <see cref="AudioConfigEntry.KnownNames"/> lists the names found.</item>
/// <item>The ids of <see cref="Seasons"/>, <see cref="Weather"/> and <see cref="Temperatures"/> are FNV-1 64 hashes of
/// the names of the game's seasons ("spring early" .. "winter late"), weather types ("sunny", "cloudy",
/// "thunderstorm", "blizzard", "heatwave", "sunshower") and temperatures ("freezing", "cold", "cool", "warm", "hot",
/// "burning"). The uint8 after each id is 0 or 1.</item>
/// <item>The values of <see cref="UnknownList1"/> are single bits.</item>
/// </list>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class AudioConfigurationResource : TypedResource
{
    /// <summary>Type ID for audio configurations.</summary>
    public const uint TypeId = 0xFD04E3BE;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 7;

    /// <summary>
    /// The versions the wrapper reads, in ascending order (1 to 7, all of them in game data). The file stores the
    /// version as a uint16.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [1, 2, 3, 4, 5, 6, 7];

    private const string Name = "Audio configuration";

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (1 to 7); 0 when empty.</summary>
    public ushort Version { get; private set; }

    /// <summary>
    /// Sims4Studio <c>ParentKey</c>: instance id of the audio configuration this one inherits from (0 only for the root).
    /// </summary>
    public ulong ParentKey { get; private set; }

    /// <summary>Sims4Studio <c>Samples</c>: instance ids of the audio resources (0x01A527DB, 0x01EEF63A) of this sound.</summary>
    public IReadOnlyList<ulong> Samples { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>GlobalConditions</c> (name from the list order, see remarks): groups of entries. In game data each
    /// group has a "type" and a "name" text (for example "AmbienceTimeOfDayGC") and usually a curve.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<AudioConfigEntry>> GlobalConditions { get; private set; } = [];

    /// <summary>
    /// The entries of Sims4Studio <c>iMusic</c> (name from the list order, see remarks): a hash and a list of floats (8
    /// floats in all game data).
    /// </summary>
    public IReadOnlyList<AudioHashFloats> IMusic { get; private set; } = [];

    /// <summary>Sims4Studio <c>MoodPitchChange</c> (name from the list order, see remarks): id and float.</summary>
    public IReadOnlyList<AudioIdFloat> MoodPitchChange { get; private set; } = [];

    /// <summary>Sims4Studio <c>MoodFreqPeriods</c> (name from the list order, see remarks): id and float.</summary>
    public IReadOnlyList<AudioIdFloat> MoodFreqPeriods { get; private set; } = [];

    /// <summary>Sims4Studio <c>MoodFreqOffsets</c> (name from the list order, see remarks): id and float.</summary>
    public IReadOnlyList<AudioIdFloat> MoodFreqOffsets { get; private set; } = [];

    /// <summary>Sims4Studio <c>MoodAttenuations</c> (name from the list order, see remarks): id and float.</summary>
    public IReadOnlyList<AudioIdFloat> MoodAttenuations { get; private set; } = [];

    /// <summary>Sims4Studio <c>MoodPlays</c>: mood id and a uint8 (0 or 1; Sims4Studio shows a boolean).</summary>
    public IReadOnlyList<AudioIdFlag> MoodPlays { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>vuMeterFacialOverlayModsOffset</c>: hash and float (0 in all game data).
    /// </summary>
    public IReadOnlyList<AudioHashFloat> VuMeterFacialOverlayModsOffset { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>vuMeterFacialOverlayModsScale</c>: hash and float (1 in the root).
    /// </summary>
    public IReadOnlyList<AudioHashFloat> VuMeterFacialOverlayModsScale { get; private set; } = [];

    /// <summary>Sims4Studio <c>Gain</c> (infinity, 0 or a negative number down to -60 in game data).</summary>
    public float Gain { get; private set; }

    /// <summary>Sims4Studio <c>Attenuation</c> (whole and half numbers from -60 to 30 in game data, mostly 0).</summary>
    public float Attenuation { get; private set; }

    /// <summary>Sims4Studio <c>AggregateGain</c> (0 or 1 in game data).</summary>
    public byte AggregateGain { get; private set; }

    /// <summary>Sims4Studio <c>PolyphonyDiffersFromBase1</c> (0 in all game data).</summary>
    public byte PolyphonyDiffersFromBase1 { get; private set; }

    /// <summary>Sims4Studio <c>PolyphonyDiffersFromBase2</c> (0 in all game data).</summary>
    public byte PolyphonyDiffersFromBase2 { get; private set; }

    /// <summary>Sims4Studio <c>PolyphonyDiffersFromBase3</c> (0 in all game data).</summary>
    public byte PolyphonyDiffersFromBase3 { get; private set; }

    /// <summary>The entries of Sims4Studio <c>Properties</c> (<c>ConfigEntries</c>): the typed properties of the sound.</summary>
    public IReadOnlyList<AudioConfigEntry> Properties { get; private set; } = [];

    /// <summary>
    /// Sims4Studio <c>SamplesWeights</c>: audio resource instance ids with a uint32 (1 in most entries); empty in version
    /// 1.
    /// </summary>
    public IReadOnlyList<AudioIdValue> SamplesWeights { get; private set; } = [];

    /// <summary>Ids with a uint32 that is a single bit; empty before version 3. Sims4Studio does not show this list.</summary>
    public IReadOnlyList<AudioIdValue> UnknownList1 { get; private set; } = [];

    /// <summary>Sims4Studio <c>L1</c>: season ids (FNV-1 64 of names such as "spring early") with a uint8; empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> Seasons { get; private set; } = [];

    /// <summary>Sims4Studio <c>L2</c>: weather ids (FNV-1 64 of names such as "sunny") with a uint8; empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> Weather { get; private set; } = [];

    /// <summary>Sims4Studio <c>L3</c>: temperature ids (FNV-1 64 of names such as "cold") with a uint8; empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> Temperatures { get; private set; } = [];

    /// <summary>Sims4Studio <c>L4</c>: ids with a uint8 (list after <see cref="Temperatures"/>); empty before version 4.</summary>
    public IReadOnlyList<AudioIdFlag> UnknownList2 { get; private set; } = [];

    /// <summary>Sims4Studio <c>L5</c>: ids with a uint8; empty before version 5.</summary>
    public IReadOnlyList<AudioIdFlag> UnknownList3 { get; private set; } = [];

    /// <summary>Sims4Studio <c>L6</c>: ids with a uint8; empty before version 6.</summary>
    public IReadOnlyList<AudioIdFlag> UnknownList4 { get; private set; } = [];

    /// <summary>Sims4Studio <c>L7</c>: ids with a uint8; empty before version 7.</summary>
    public IReadOnlyList<AudioIdFlag> UnknownList5 { get; private set; } = [];

    /// <inheritdoc/>
    public AudioConfigurationResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, Name);
        ushort version = reader.ReadUInt16();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);

        ulong parentKey = reader.ReadUInt64();

        int count = reader.CheckCount(reader.ReadUInt32(), 8, "samples");
        ulong[] samples = count == 0 ? [] : new ulong[count];
        for (int i = 0; i < count; i++)
            samples[i] = reader.ReadUInt64();

        count = reader.CheckCount(reader.ReadUInt32(), 4, "global conditions");
        IReadOnlyList<AudioConfigEntry>[] globalConditions = count == 0 ? [] : new IReadOnlyList<AudioConfigEntry>[count];
        for (int i = 0; i < count; i++)
            globalConditions[i] = ReadEntries(ref reader);

        count = reader.CheckCount(reader.ReadUInt32(), 8, "iMusic entries");
        AudioHashFloats[] iMusic = count == 0 ? [] : new AudioHashFloats[count];
        for (int i = 0; i < count; i++)
        {
            uint hash = reader.ReadUInt32();
            int n = reader.CheckCount(reader.ReadUInt32(), 4, "floats");
            float[] values = n == 0 ? [] : new float[n];
            for (int j = 0; j < n; j++)
                values[j] = reader.ReadSingle();
            iMusic[i] = new AudioHashFloats(hash, values);
        }

        var moodPitchChange = ReadIdFloats(ref reader);
        var moodFreqPeriods = ReadIdFloats(ref reader);
        var moodFreqOffsets = ReadIdFloats(ref reader);
        var moodAttenuations = ReadIdFloats(ref reader);
        var moodPlays = ReadIdFlags(ref reader);

        count = reader.CheckCount(reader.ReadUInt32(), 8, "hash floats");
        AudioHashFloat[] vuOffset = count == 0 ? [] : new AudioHashFloat[count];
        for (int i = 0; i < count; i++)
            vuOffset[i] = new AudioHashFloat(reader.ReadUInt32(), reader.ReadSingle());

        count = reader.CheckCount(reader.ReadUInt32(), 8, "hash floats");
        AudioHashFloat[] vuScale = count == 0 ? [] : new AudioHashFloat[count];
        for (int i = 0; i < count; i++)
            vuScale[i] = new AudioHashFloat(reader.ReadUInt32(), reader.ReadSingle());

        float gain = reader.ReadSingle();
        float attenuation = reader.ReadSingle();
        byte aggregateGain = reader.ReadByte();
        byte polyphony1 = reader.ReadByte();
        byte polyphony2 = reader.ReadByte();
        byte polyphony3 = reader.ReadByte();
        var properties = ReadEntries(ref reader);

        // Each version adds lists at the end: 1 list in version 2, 2 in version 3, 6 in version 4, then one more per
        // version (see class remarks).
        AudioIdValue[] samplesWeights = version >= 2 ? ReadIdValues(ref reader) : [];
        AudioIdValue[] unknownList1 = version >= 3 ? ReadIdValues(ref reader) : [];
        AudioIdFlag[] seasons = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] weather = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] temperatures = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknownList2 = version >= 4 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknownList3 = version >= 5 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknownList4 = version >= 6 ? ReadIdFlags(ref reader) : [];
        AudioIdFlag[] unknownList5 = version >= 7 ? ReadIdFlags(ref reader) : [];
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        ParentKey = parentKey;
        Samples = samples;
        GlobalConditions = globalConditions;
        IMusic = iMusic;
        MoodPitchChange = moodPitchChange;
        MoodFreqPeriods = moodFreqPeriods;
        MoodFreqOffsets = moodFreqOffsets;
        MoodAttenuations = moodAttenuations;
        MoodPlays = moodPlays;
        VuMeterFacialOverlayModsOffset = vuOffset;
        VuMeterFacialOverlayModsScale = vuScale;
        Gain = gain;
        Attenuation = attenuation;
        AggregateGain = aggregateGain;
        PolyphonyDiffersFromBase1 = polyphony1;
        PolyphonyDiffersFromBase2 = polyphony2;
        PolyphonyDiffersFromBase3 = polyphony3;
        Properties = properties;
        SamplesWeights = samplesWeights;
        UnknownList1 = unknownList1;
        Seasons = seasons;
        Weather = weather;
        Temperatures = temperatures;
        UnknownList2 = unknownList2;
        UnknownList3 = unknownList3;
        UnknownList4 = unknownList4;
        UnknownList5 = unknownList5;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;

    private static AudioConfigEntry[] ReadEntries(ref BoundedSpanReader reader)
    {
        int count = reader.CheckCount(reader.ReadUInt32(), AudioConfigEntry.MinSize, "config entries");
        AudioConfigEntry[] entries = count == 0 ? [] : new AudioConfigEntry[count];
        for (int i = 0; i < count; i++)
            entries[i] = AudioConfigEntry.Read(ref reader);
        return entries;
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
