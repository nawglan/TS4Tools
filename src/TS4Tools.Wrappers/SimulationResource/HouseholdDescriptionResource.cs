using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Household description (Sims4Studio <c>HouseholdDescriptionResource</c>): the lot, the household and the rental
/// values of one home in a region.
/// Type ID: 0x729F6C4F
/// The game calls this type HOUSEHOLD_DESCRIPTION (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 148 (0x729F6C4F UNKN .bnry).</para>
/// <para>The layout was verified against every resource of this type in the game install (2,559 resources with data,
/// 943 distinct contents). Five versions exist, each with one fixed size. Newer versions add fields in three places,
/// marked with the version that adds them:</para>
/// <code>
/// uint32 version, uint32 lotNameHash, uint32 lotDescriptionHash, byte[32] reserved (all 0),
/// uint8 bedroomCount, uint8 bathroomCount,
/// [10+] uint32 activePlex, uint32 rentCost, uint32 deposit,
/// [11+] uint32 universityNumberOfBeds, uint32 gender, uint64 universityTuningId, uint64 organizationId,
/// uint32 unknown1, uint32 unknown2, uint64 lotTemplateId, uint64 style, uint64 lotDescription,
/// uint32 householdNameHash, uint32 householdDescriptionHash, uint64 householdTemplate,
/// [14+] uint64 venueTuningId, uint8 unknown3, float unknown4,
/// [18+] uint8 rentalLeaseLength, byte[1] (0), uint8 rentalUnitNumber, byte[8] (all 0),
///       uint32 rentalActivePlex, uint32 rentalUnitSize
///
/// sizes: version 7 = 94, version 10 = 106, version 11 = 130, version 14 = 143, version 18 = 162 bytes
/// </code>
/// <para>The names come from Sims4Studio JSON exports of <c>729F6C4F:00000000:00000000000052C1</c> and
/// <c>729F6C4F:00000000:000000000007A890</c> (both version 18). The two lot hashes, the room counts, the plex, rent and
/// deposit, the gender value, "U1", the lot template id and the lot description id of the exports match the bytes, and
/// Sims4Studio lists them in file order. The other fields are 0 in both exports; their names follow from their size
/// and from that order. The places of the fields in the older versions come from game data: the same instance exists
/// in an old and a new version in different packages, and the shared fields hold the same values in both.</para>
/// <para>Sims4Studio labels four values only <c>U1</c>, <c>U2</c>, <c>B1</c> and <c>F1</c>, so they have neutral names
/// here: <see cref="Unknown1"/> to <see cref="Unknown4"/>. It spells the organization id <c>OrganizatonId</c>, and it
/// also shows a <c>DisplayName</c>, a string table text that is not in the resource.</para>
/// <para>For the last 19 bytes of version 18, Sims4Studio lists <c>RentalLeaseLength</c>, <c>RentalUnknown</c>,
/// <c>RentalUnitNumber</c>, <c>RentalName</c>, <c>RentalActivePlex</c> and <c>RentalUnitSize</c>. Only 7 game contents
/// hold values there. A third export, of <c>729F6C4F:00000000:0000000000059C63</c>, shows lease length 99, unit
/// number 1, active plex 0x12C and unit size 14, which are the bytes at offsets 143, 145, 154 and 158. The other 9
/// bytes (offset 144 and offsets 146 to 153) are 0 in every game resource. They hold the high bytes of the lease
/// length and of the unit number (if these are wider than one byte), <c>RentalUnknown</c> (0 in the export) and the
/// empty <c>RentalName</c>, but the data cannot show how they are divided. The wrapper reads the lease length and the
/// unit number from one byte each. When any of the 9 bytes is not 0, the two values cannot be read with certainty, so
/// <see cref="RentalLeaseLength"/> and <see cref="RentalUnitNumber"/> are null and the properties are never wrong.
/// <see cref="RentalData"/> gives all 19 bytes in every case.</para>
/// <para>The 32 reserved bytes (Sims4Studio's <c>Blanks</c>) are 0 in every game resource. Their meaning is not known;
/// <see cref="Reserved"/> gives them as they are. The wrapper is read-only and writes the original bytes back, so it
/// does not refuse a resource for values in bytes it cannot name. Versions other than the five above are not in game
/// data and are refused. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class HouseholdDescriptionResource : TypedResource
{
    /// <summary>Type ID for household descriptions.</summary>
    public const uint TypeId = 0x729F6C4F;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = 18;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [7, 10, 11, 14, 18];

    private const int ReservedOffset = 12;
    private const int ReservedSize = 32;
    private const int RentalDataSize = 19;
    private const int RentalUnsplitSize = 8;   // offsets 146 to 153: all 0 in game data

    private byte[] _raw = [];
    private int _rentalOffset;

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (7, 10, 11, 14 or 18); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio "LotNameHash": string table key of the lot name.</summary>
    public uint LotNameHash { get; private set; }

    /// <summary>Sims4Studio "LotDescriptionHash": string table key of the lot description text.</summary>
    public uint LotDescriptionHash { get; private set; }

    /// <summary>
    /// Sims4Studio "Blanks": the 32 bytes after the two lot hashes (all 0 in game data; meaning not established);
    /// empty when the resource is empty.
    /// </summary>
    public ReadOnlyMemory<byte> Reserved =>
        IsEmpty ? ReadOnlyMemory<byte>.Empty : _raw.AsMemory(ReservedOffset, ReservedSize);

    /// <summary>Sims4Studio "BedroomCount".</summary>
    public byte BedroomCount { get; private set; }

    /// <summary>Sims4Studio "BathroomCount".</summary>
    public byte BathroomCount { get; private set; }

    /// <summary>Sims4Studio "ActivePlex"; null before version 10.</summary>
    public uint? ActivePlex { get; private set; }

    /// <summary>Sims4Studio "RentCost"; null before version 10.</summary>
    public uint? RentCost { get; private set; }

    /// <summary>Sims4Studio "Deposit"; null before version 10.</summary>
    public uint? Deposit { get; private set; }

    /// <summary>Sims4Studio "UniversityNumberOfBeds"; null before version 11.</summary>
    public uint? UniversityNumberOfBeds { get; private set; }

    /// <summary>
    /// Sims4Studio "Gender": age and gender flags, shown by Sims4Studio as <c>Value</c>. The bits are the game's <c>Gender</c> in
    /// sims/sim_info_types.pyc in Data/Simulation/Gameplay/simulation.zip: <see cref="AgeGenderFlags.Male"/> (0x1000) and
    /// <see cref="AgeGenderFlags.Female"/> (0x2000); 0x3000 (both) in all game data. Null before version 11.
    /// </summary>
    public AgeGenderFlags? Gender { get; private set; }

    /// <summary>Sims4Studio "UniversityTuningId"; null before version 11.</summary>
    public ulong? UniversityTuningId { get; private set; }

    /// <summary>Sims4Studio "OrganizatonId" (spelled so by Sims4Studio); null before version 11.</summary>
    public ulong? OrganizationId { get; private set; }

    /// <summary>Sims4Studio "U1" (0 in most game data, else values up to 0x214 that look like bit flags; meaning not established).</summary>
    public uint Unknown1 { get; private set; }

    /// <summary>Sims4Studio "U2" (0, 2 or 4 in game data; meaning not established).</summary>
    public uint Unknown2 { get; private set; }

    /// <summary>Sims4Studio "LotTemplateId".</summary>
    public ulong LotTemplateId { get; private set; }

    /// <summary>Sims4Studio "Style".</summary>
    public ulong Style { get; private set; }

    /// <summary>
    /// Sims4Studio "LotDescription": instance id of the lot (<see cref="LotDescriptionResource"/>) of this home.
    /// </summary>
    public ulong LotDescription { get; private set; }

    /// <summary>Sims4Studio "HouseholdNameHash": string table key of the household name.</summary>
    public uint HouseholdNameHash { get; private set; }

    /// <summary>Sims4Studio "HouseholdDescriptionHash": string table key of the household description.</summary>
    public uint HouseholdDescriptionHash { get; private set; }

    /// <summary>Sims4Studio "HouseholdTemplate".</summary>
    public ulong HouseholdTemplate { get; private set; }

    /// <summary>Sims4Studio "VenueTuningId"; null before version 14.</summary>
    public ulong? VenueTuningId { get; private set; }

    /// <summary>Sims4Studio "B1" (0, 1 or 2 in game data; meaning not established); null before version 14.</summary>
    public byte? Unknown3 { get; private set; }

    /// <summary>Sims4Studio "F1" (meaning not established); null before version 14.</summary>
    public float? Unknown4 { get; private set; }

    /// <summary>
    /// Sims4Studio "RentalLeaseLength" (7 or 99 where set in game data). Null before version 18, and null when the
    /// rental bytes of unknown layout are not all 0 (see the class remarks); <see cref="RentalData"/> then still gives
    /// the bytes. The type is wider than the one byte that is read, because the width of the field is not established.
    /// </summary>
    public uint? RentalLeaseLength { get; private set; }

    /// <summary>
    /// Sims4Studio "RentalUnitNumber" (1 to 4 where set in game data). Null in the same cases as
    /// <see cref="RentalLeaseLength"/>, and wider than the one byte that is read for the same reason.
    /// </summary>
    public uint? RentalUnitNumber { get; private set; }

    /// <summary>Sims4Studio "RentalActivePlex"; null before version 18.</summary>
    public uint? RentalActivePlex { get; private set; }

    /// <summary>Sims4Studio "RentalUnitSize"; null before version 18.</summary>
    public uint? RentalUnitSize { get; private set; }

    /// <summary>
    /// The last 19 bytes of version 18, which hold the rental values (see the class remarks); empty before version 18.
    /// </summary>
    public ReadOnlyMemory<byte> RentalData =>
        Version >= 18 ? _raw.AsMemory(_rentalOffset, RentalDataSize) : ReadOnlyMemory<byte>.Empty;

    /// <inheritdoc/>
    public HouseholdDescriptionResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Household description");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Household description", version, MaxSupportedVersion);

        uint lotNameHash = reader.ReadUInt32();
        uint lotDescriptionHash = reader.ReadUInt32();
        reader.ReadSpan(ReservedSize);   // exposed as Reserved, from the kept bytes
        byte bedroomCount = reader.ReadByte();
        byte bathroomCount = reader.ReadByte();

        uint? activePlex = null, rentCost = null, deposit = null;
        if (version >= 10)
        {
            activePlex = reader.ReadUInt32();
            rentCost = reader.ReadUInt32();
            deposit = reader.ReadUInt32();
        }

        uint? universityBeds = null;
        AgeGenderFlags? gender = null;
        ulong? universityTuningId = null, organizationId = null;
        if (version >= 11)
        {
            universityBeds = reader.ReadUInt32();
            gender = (AgeGenderFlags)reader.ReadUInt32();
            universityTuningId = reader.ReadUInt64();
            organizationId = reader.ReadUInt64();
        }

        uint unknown1 = reader.ReadUInt32();
        uint unknown2 = reader.ReadUInt32();
        ulong lotTemplateId = reader.ReadUInt64();
        ulong style = reader.ReadUInt64();
        ulong lotDescription = reader.ReadUInt64();
        uint householdNameHash = reader.ReadUInt32();
        uint householdDescriptionHash = reader.ReadUInt32();
        ulong householdTemplate = reader.ReadUInt64();

        ulong? venueTuningId = null;
        byte? unknown3 = null;
        float? unknown4 = null;
        if (version >= 14)
        {
            venueTuningId = reader.ReadUInt64();
            unknown3 = reader.ReadByte();
            unknown4 = reader.ReadSingle();
        }

        int rentalOffset = reader.Position;
        uint? rentalLeaseLength = null, rentalUnitNumber = null;
        uint? rentalActivePlex = null, rentalUnitSize = null;
        if (version >= 18)
        {
            byte leaseLength = reader.ReadByte();
            byte afterLease = reader.ReadByte();
            byte unitNumber = reader.ReadByte();
            bool unsplitIsZero = !reader.ReadSpan(RentalUnsplitSize).ContainsAnyExcept((byte)0);
            // The two values are certain only while the bytes that may hold their high parts are 0.
            if (afterLease == 0 && unsplitIsZero)
            {
                rentalLeaseLength = leaseLength;
                rentalUnitNumber = unitNumber;
            }
            rentalActivePlex = reader.ReadUInt32();
            rentalUnitSize = reader.ReadUInt32();
        }
        reader.ExpectEnd();

        _raw = data.ToArray();
        _rentalOffset = rentalOffset;
        Version = version;
        LotNameHash = lotNameHash;
        LotDescriptionHash = lotDescriptionHash;
        BedroomCount = bedroomCount;
        BathroomCount = bathroomCount;
        ActivePlex = activePlex;
        RentCost = rentCost;
        Deposit = deposit;
        UniversityNumberOfBeds = universityBeds;
        Gender = gender;
        UniversityTuningId = universityTuningId;
        OrganizationId = organizationId;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        LotTemplateId = lotTemplateId;
        Style = style;
        LotDescription = lotDescription;
        HouseholdNameHash = householdNameHash;
        HouseholdDescriptionHash = householdDescriptionHash;
        HouseholdTemplate = householdTemplate;
        VenueTuningId = venueTuningId;
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        RentalLeaseLength = rentalLeaseLength;
        RentalUnitNumber = rentalUnitNumber;
        RentalActivePlex = rentalActivePlex;
        RentalUnitSize = rentalUnitSize;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
