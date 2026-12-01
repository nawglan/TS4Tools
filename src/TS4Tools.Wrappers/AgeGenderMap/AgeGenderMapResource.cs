// Source: legacy s4pi has no wrapper for type 0x010FAF71. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 4 ("0x010FAF71  UNKN   .bnry"). The layout
// comes from a survey of every resource of the type in the game install (46 index entries in 22 packages, 44 of them
// non-empty, 16 distinct contents, versions 1, 2 and 3; every size equals the size that the header gives). The names
// (AgeGenderMapResource, Sets, SetLength, AgeGenderFlags, Species, OccultFlags, Instances) are the Sims4Studio names,
// taken from its exports of nine resources (see the class remarks). The AgeGenderFlags type is the legacy one
// (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPFlags.cs).

using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// One set of an <see cref="AgeGenderMapResource"/> (a column of the table): the kind of sim that the set is for, and one
/// instance id per row.
/// </summary>
/// <param name="AgeGenderFlags">
/// The ages and genders of the set (Sims4Studio <c>AgeGenderFlags</c>). 0x80 is infant
/// (<see cref="AgeGenderFlags.Infant"/>, which the legacy enum predates). 0 together with species 0 and occult flags 0
/// is a set that Sims4Studio shows as age/gender 0, species None.
/// </param>
/// <param name="Species">
/// The species of the set (Sims4Studio <c>Species</c>, shown as text: 0 is "None", 1 "Human", 2 "LargeDog",
/// 3 "Cat", 4 "SmallDog", 5 "Fox" and 6 "Horse"; the game's <c>SpeciesExtended</c>, where 2 is <c>DOG</c>). Null when the
/// version does not store it (version 1); Sims4Studio then shows "Human".
/// </param>
/// <param name="OccultFlags">
/// The occult flags of the set (Sims4Studio <c>OccultFlags</c>, the bits of the game's <c>OccultType</c>, here
/// <see cref="OccultType"/>: 0x1 Human,
/// 0x2 Alien, 0x4 Vampire, 0x8 Mermaid, 0x10 Witch (Sims4Studio "Spellcaster"), 0x20 Werewolf and 0x40 Fairy). Null
/// when the version does not store it (versions 1 and 2); Sims4Studio then shows 0.
/// </param>
/// <param name="Instances">
/// One instance id per row (Sims4Studio <c>Instances</c>). It is the instance of a sculpt (0x9D1AB874) or sim modifier
/// (0xC5F6763E) resource, or <see cref="AgeGenderMapResource.NoInstance"/> when the row has no entry for the set.
/// </param>
public sealed record AgeGenderMapSet(
    AgeGenderFlags AgeGenderFlags,
    Species? Species,
    OccultType? OccultFlags,
    IReadOnlyList<ulong> Instances);

/// <summary>
/// Age/gender map (type 0x010FAF71, no legacy wrapper; Sims4Studio <c>AgeGenderMapResource</c>). Each row is one modifier.
/// Each set (column) is one kind of sim (ages and genders, species, occult flags) and gives the instance id of the
/// variant of the modifier for that kind of sim.
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 4 ("0x010FAF71  UNKN   .bnry"). The layout
/// comes from a survey of every resource of the type in the game install: 46 index entries in base game, EP01, EP04,
/// EP11, EP14 and GP12 packages (2 of them are 0-byte deletion entries in Delta/EP01), 16 distinct contents of 12 to
/// 10,032 bytes, versions 1, 2 and 3.</para>
/// <code>
/// uint32 version (1, 2 or 3), uint32 setCount, uint32 setLength (rows)
/// setCount sets:
///   uint32 ageGenderFlags
///   uint32 species       (version 2 and later)
///   uint32 occultFlags   (version 3)
///   setLength x uint64 instance
/// </code>
/// <para>Names confirmed by Sims4Studio exports: the type name AgeGenderMapResource, <c>Version</c>, <c>SetLength</c>,
/// <c>Sets</c>, and per set <c>AgeGenderFlags</c>, <c>Species</c>, <c>OccultFlags</c> and <c>Instances</c>. The exports
/// are of 010FAF71:00000000:47024C087EADDC8A in ClientFullBuild0 (version 1, 3 sets, 162 rows) and in ClientDeltaBuild0
/// (version 3, 6 sets, 185 rows), of 010FAF71:00000000:0B957AC448989E80 in ClientDeltaBuild0 (version 3, 5 sets, 249
/// rows), of 010FAF71:00000000:C4326C6E60E9F6CA (version 3, 3 sets, 167 rows) and 010FAF71:00000000:6FCBF884A8004E4C
/// (version 3, 3 sets, 301 rows) in Delta/GP12/SimulationPreload, of 010FAF71:00000000:3695DA3AABDAB889 (version 3,
/// 4 sets, 36 rows) and 010FAF71:00000000:367DCC3AABC60F37 (version 3, 3 sets, 4 rows) in
/// Delta/EP04/ClientDeltaBuild0, of 010FAF71:00000000:368EBA3AABD46398 in Delta/EP11/ClientDeltaBuild0 (version 3,
/// 2 sets, 16 rows), and of 010FAF71:00000000:1BC42CA34553068A in EP14/ClientFullBuild0 (version 3, 2 sets, 62
/// rows). For all nine the set order, version, row count, the
/// age/gender word, the species word, the occult word and every instance in order equal the values parsed from the
/// bytes (no mismatch). The age/gender flag bits that Sims4Studio names are Baby 0x1, Toddler 0x2, Child 0x4, Teen 0x8,
/// YoungAdult 0x10, Adult 0x20, Elder 0x40, Infant 0x80, Male 0x1000 and Female 0x2000, and the export of the version 3
/// resources has a set with Infant (0x80).</para>
/// <para>Values confirmed by these exports (the word in the bytes and the text Sims4Studio shows for it):</para>
/// <list type="table">
/// <listheader><term>Word</term><description>Confirmed values</description></listheader>
/// <item><term>Species</term><description>0 "None" (<see cref="Species.Invalid"/>), 1 "Human", 2 "LargeDog"
/// (<see cref="Species.Dog"/>), 3 "Cat", 4 "SmallDog", 5 "Fox", 6 "Horse"</description></item>
/// <item><term>OccultFlags</term><description>0x1 Human, 0x20 Werewolf</description></item>
/// </list>
/// <para>The game's own Python enums give every value, also those that no table holds. They are in
/// Data/Simulation/Gameplay/simulation.zip of the game install: <c>OccultType</c> in sims/occult/occult_enums.pyc
/// (an IntFlags: HUMAN 1, ALIEN 2, VAMPIRE 4, MERMAID 8, WITCH 16, WEREWOLF 32, FAIRY 64), and <c>Age</c>,
/// <c>Gender</c> and <c>SpeciesExtended</c> in sims/sim_info_types.pyc (INFANT 128, MALE 4096, FEMALE 8192; INVALID 0,
/// HUMAN 1, DOG 2, CAT 3, SMALLDOG 4, FOX 5, HORSE 6). These agree with every value of the exports. Sims4Studio lists
/// the occult flags in the same order, with Spellcaster for WITCH.</para>
/// <para>Sims4Studio fills a default for a word that the version does not store (it shows "Human" and occult flags 0
/// for every set of the version 1 export). The wrapper does not: <see cref="AgeGenderMapSet.Species"/> is null before
/// version 2 and <see cref="AgeGenderMapSet.OccultFlags"/> is null before version 3.</para>
/// <para>Proven: the layout. In every resource the size is exactly
/// 12 + setCount * (4 * version + 8 * setLength), and no other split fits. The same instance in version 2 and in
/// version 3 (EP04 and Delta/EP04, EP11 and Delta/EP11) has the same sets and values; version 3 adds one uint32 per
/// set (and in some resources one more set).</para>
/// <para>Proven: the cells are resource instance ids. Most cells are instances of sculpt (0x9D1AB874) or sim
/// modifier (0xC5F6763E) resources in the same packs; 0xFFFFFFFFFFFFFFFF marks a row with no entry for the set.</para>
/// <para>Proven: the first word is an age and gender flag set (<see cref="AgeGenderFlags"/>, with 0x80
/// <see cref="AgeGenderFlags.Infant"/>, which the legacy enum predates). Every referenced sim modifier carries its own
/// age and gender value (its <c>Gender</c> field), and it always shares bits with the set value; for the 0x3002, 0x3080, 0x3004, 0x3078 and
/// 0x307C sets it is equal in every case.</para>
/// <para>The species words in the game install are 0 to 6 and the occult words are 0, 0x1 and 0x20 (0x20 only in GP12
/// Werewolves; 0x1 for humans and horses, 0 for species 2 to 5 and the all-zero set), so every value in game data is
/// confirmed by an export and by the game's enums. The species numbering is also the one that SimPresetResource
/// documents. The wrapper keeps both words as raw numbers.</para>
/// <para>A version 3 table has a set whose three words are all 0: age/gender 0, species None, occult flags 0.
/// Sims4Studio shows it as such, and the wrapper keeps it as a normal set. Its cells are not instances of resources in
/// the game packages; in one table they are 0xFFFFFFFFFFFFFFFF in the same rows as another set.</para>
/// <para>The wrapper is read-only. It writes the table back from the parsed sets, which gives the original bytes
/// for every resource in the game install. Versions other than 1, 2 and 3 are refused, and so is data whose size is
/// not the size that the header gives. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class AgeGenderMapResource : TypedResource
{
    /// <summary>Type ID for age/gender maps.</summary>
    public const uint TypeId = 0x010FAF71;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 3;

    /// <summary>The lowest version found in game data.</summary>
    public const uint MinSupportedVersion = 1;

    /// <summary>The size of the header in bytes.</summary>
    public const int HeaderSize = 12;

    /// <summary>The cell value for a row that has no entry for the set.</summary>
    public const ulong NoInstance = ulong.MaxValue;

    private const string Name = "Age/gender map";

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty { get; private set; } = true;

    /// <summary>Format version (1, 2 or 3); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>The number of rows (Sims4Studio <c>SetLength</c>). Every set has this many instances.</summary>
    public uint SetLength { get; private set; }

    /// <summary>The sets (the table columns) in file order (Sims4Studio <c>Sets</c>).</summary>
    public IReadOnlyList<AgeGenderMapSet> Sets { get; private set; } = [];

    /// <inheritdoc/>
    public AgeGenderMapResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>The size of a set header in bytes for a version: 4 bytes per header word.</summary>
    public static int SetHeaderSize(uint version) => checked(4 * (int)version);

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"{Name}: {data.Length} bytes are less than the {HeaderSize} header bytes");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (version is < MinSupportedVersion or > MaxSupportedVersion)
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        uint setCount = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        uint rowCount = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);

        int headerSize = SetHeaderSize(version);
        long available = data.Length - HeaderSize;
        // Without sets the row count takes no bytes, so it is not bounded by the data (the size rule still holds).
        if (setCount > 0 && rowCount > available / 8)
            throw new ResourceFormatException(
                $"{Name}: {rowCount} rows are declared, but only {available} bytes follow the header");
        long setSize = headerSize + 8L * rowCount;
        if (setCount > available / setSize)
            throw new ResourceFormatException(
                $"{Name}: {setCount} sets of {setSize} bytes are declared, but only {available} bytes follow " +
                "the header");
        long expected = HeaderSize + setCount * setSize;
        if (expected != data.Length)
            throw new ResourceFormatException(
                $"{Name}: the header gives {expected} bytes ({setCount} sets of {rowCount} rows, version " +
                $"{version}), but the data has {data.Length}");

        int rows = (int)rowCount;
        var sets = new AgeGenderMapSet[setCount];
        int pos = HeaderSize;
        for (int s = 0; s < sets.Length; s++)
        {
            var ageGender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
            Species? species = version >= 2 ? (Species)BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 4)..]) : null;
            OccultType? occultFlags = version >= 3 ? (OccultType)BinaryPrimitives.ReadUInt32LittleEndian(data[(pos + 8)..]) : null;
            pos += headerSize;
            var instances = new ulong[rows];
            for (int r = 0; r < rows; r++, pos += 8)
                instances[r] = BinaryPrimitives.ReadUInt64LittleEndian(data[pos..]);
            sets[s] = new AgeGenderMapSet(ageGender, species, occultFlags, instances);
        }

        IsEmpty = false;
        Version = version;
        SetLength = rowCount;
        Sets = sets;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        if (IsEmpty)
            return ReadOnlyMemory<byte>.Empty;

        int headerSize = SetHeaderSize(Version);
        // In long arithmetic: a table without sets may declare any row count, which then takes no bytes.
        var buffer = new byte[checked((int)(HeaderSize + Sets.Count * (headerSize + 8L * SetLength)))];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, Version);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], (uint)Sets.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], SetLength);
        int pos = HeaderSize;
        foreach (var set in Sets)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[pos..], (uint)set.AgeGenderFlags);
            if (Version >= 2)
                BinaryPrimitives.WriteUInt32LittleEndian(span[(pos + 4)..], (uint)(set.Species ?? 0));
            if (Version >= 3)
                BinaryPrimitives.WriteUInt32LittleEndian(span[(pos + 8)..], (uint)(set.OccultFlags ?? 0));
            pos += headerSize;
            foreach (ulong instance in set.Instances)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[pos..], instance);
                pos += 8;
            }
        }

        return buffer;
    }
}
