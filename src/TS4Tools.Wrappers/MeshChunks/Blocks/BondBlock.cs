// Source: legacy_references/Sims4Tools/s4pi Wrappers/s4piRCOLChunks/SlotAdjust.cs
// Source: legacy_references/TS4MorphMaker/src/BOND.cs lines 30-36, 81-87, 112-118 and 145-211

using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers;

/// <summary>
/// Represents a slot adjustment for mesh deformation.
/// Contains offset, scale, and rotation for a named slot.
/// Source: SlotAdjust.cs Adjustment class lines 89-245
/// </summary>
public sealed class SlotAdjustment : IEquatable<SlotAdjustment>
{
    /// <summary>FNV32 hash of the slot name.</summary>
    public uint SlotNameHash { get; set; }

    /// <summary>Position offset (X, Y, Z).</summary>
    public MeshVector3 Offset { get; set; }

    /// <summary>Scale factor (X, Y, Z).</summary>
    public MeshVector3 Scale { get; set; }

    /// <summary>Rotation quaternion (X, Y, Z, W).</summary>
    public MeshVector4 Quaternion { get; set; }

    /// <summary>
    /// Creates a new slot adjustment with every value 0: slot hash 0, offset (0, 0, 0), scale (0, 0, 0) and
    /// quaternion (0, 0, 0, 0). This is the adjustment that changes nothing, as TS4 MorphMaker reads it.
    /// </summary>
    /// <remarks>
    /// Both references start with all zeros: the s4pi Adjustment constructor sets no field (SlotAdjust.cs lines
    /// 94-108), and neither does the default constructor of the MorphMaker class BoneAdjust
    /// (legacy_references/TS4MorphMaker/src/BOND.cs line 174). TS4Tools 0.7.0 started with scale (1, 1, 1) and
    /// quaternion (0, 0, 0, 1), which no reference does, so this is a change from 0.7.0 and no difference from legacy.
    /// MorphMaker reads the scale as a delta that it adds to 1, and an empty quaternion as the identity
    /// (legacy_references/TS4MorphMaker/src/MakeBoneDelta.cs lines 314-320). Game data holds both forms (about
    /// 17,200 adjustments with scale 0 and quaternion 0, about 9,400 with scale 1 and quaternion (0, 0, 0, 1)).
    /// </remarks>
    public SlotAdjustment()
    {
        // Source: BOND.cs line 174 (BoneAdjust(): every field keeps the default 0)
        Offset = MeshVector3.Zero;
        Scale = MeshVector3.Zero;
        Quaternion = new MeshVector4(0, 0, 0, 0);
    }

    /// <summary>
    /// Reads a slot adjustment from the data span.
    /// Source: SlotAdjust.cs Adjustment.Parse() lines 132-146
    /// </summary>
    public static SlotAdjustment Read(ReadOnlySpan<byte> data, ref int position)
    {
        var adj = new SlotAdjustment
        {
            SlotNameHash = BinaryPrimitives.ReadUInt32LittleEndian(data[position..])
        };
        position += 4;

        adj.Offset = MeshVector3.Read(data, ref position);
        adj.Scale = MeshVector3.Read(data, ref position);
        adj.Quaternion = MeshVector4.Read(data, ref position);

        return adj;
    }

    /// <summary>
    /// Writes the slot adjustment to the buffer.
    /// Source: SlotAdjust.cs Adjustment.UnParse() lines 148-162
    /// </summary>
    public void Write(Span<byte> buffer, ref int position)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[position..], SlotNameHash);
        position += 4;

        Offset.Write(buffer, ref position);
        Scale.Write(buffer, ref position);
        Quaternion.Write(buffer, ref position);
    }

    /// <summary>Size in bytes when serialized.</summary>
    public const int Size = 4 + MeshVector3.Size + MeshVector3.Size + MeshVector4.Size; // 4 + 12 + 12 + 16 = 44

    /// <inheritdoc/>
    public bool Equals(SlotAdjustment? other)
    {
        if (other is null) return false;
        return SlotNameHash == other.SlotNameHash
            && Offset == other.Offset
            && Scale == other.Scale
            && Quaternion == other.Quaternion;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is SlotAdjustment other && Equals(other);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(SlotNameHash, Offset, Scale, Quaternion);
    /// <inheritdoc/>
    public override string ToString() => $"SlotAdjustment 0x{SlotNameHash:X8}";
}

/// <summary>
/// BOND block - Slot adjustment/binding data for mesh deformation.
/// Resource Type: 0x0355E0A6
/// </summary>
/// <remarks>
/// Source: s4pi Wrappers/s4piRCOLChunks/SlotAdjust.cs
/// IMPORTANT: Unlike other RCOL blocks, this block has NO tag in the binary data.
/// The tag "BOND" is used for registration only.
/// <para>
/// Second reference: legacy_references/TS4MorphMaker/src/BOND.cs lines 66-88 and 159-172 (reader) and 96-119 and
/// 191-211 (writer).
/// </para>
/// <para>
/// The header of a BOND resource (the part before this block) is read by <see cref="RcolResource"/>. The two
/// references read it in different ways. The reader takes the layout of TS4 MorphMaker first, and the s4pi layout is
/// kept only (DECISIONS.md D-0026): see <see cref="RcolResource.HeaderLayout"/> and <see cref="RcolHeaderLayout"/>.
/// </para>
/// <para>
/// Two forms of the transform of an adjustment occur in game data. About 17.2 thousand adjustments store scale
/// (0, 0, 0) and quaternion (0, 0, 0, 0). That is the default of the MorphMaker class BoneAdjust, which reads the scale
/// as a delta (scale + 1, MakeBoneDelta.cs line 320) and an empty quaternion as the identity (MakeBoneDelta.cs lines
/// 314-316). About 9.4 thousand store scale (1, 1, 1) and quaternion (0, 0, 0, 1), which was the default of
/// <see cref="SlotAdjustment"/> up to TS4Tools 0.7.0. A new <see cref="SlotAdjustment"/> now has the first form, as
/// a new adjustment of s4pi and of MorphMaker has it. This class keeps the values as stored. In the first form the
/// quaternion is the difference from the identity: a rotation is (x, y, z, w - 1) of a unit quaternion (62 of the 63
/// such rotations of the base game fit within 2e-7; of the 275 that the packs of that install add, 160 fit and 115
/// fit neither form), and a test in the game (2027-01-01, game 1.130.87.1220) showed
/// that (0, 0, 0, 1) on a bone with offset 0 and scale 0 turned the bone, and (0, 0, 0, 0) did not. The second form
/// holds unit quaternions, and its meaning is not verified.
/// The MorphMaker writer stores W as 0 when none of X, Y and Z is above 0 (BOND.cs lines 203-210). This class writes W
/// as stored, a planned difference from MorphMaker that game data decides: about 9,400 game adjustments store
/// (0, 0, 0, 1), and the MorphMaker rule would change each of them on save.
/// </para>
/// </remarks>
public sealed class BondBlock : RcolBlock
{
    /// <summary>Resource type identifier for BOND (SlotAdjust).</summary>
    public const uint TypeId = 0x0355E0A6;

    /// <inheritdoc/>
    public override string Tag => "BOND";

    /// <inheritdoc/>
    public override uint ResourceType => TypeId;

    /// <inheritdoc/>
    public override bool IsKnownType => true;

    /// <summary>
    /// Format version of the body. A new block has version 1. Parsing keeps any version that the data holds. The
    /// writer of a BOND resource (<see cref="RcolResource"/>) refuses a version other than 1, unless that resource was
    /// loaded with a chunk of exactly that version. <see cref="Serialize"/> alone writes any version.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Planned difference from legacy: s4pi SlotAdjust.cs line 34 starts with version 4. TS4 MorphMaker
    /// (legacy_references/TS4MorphMaker/src/BOND.cs line 35) starts with version 1, and all 2,036 BOND resources of the
    /// game have the body version 1 and none has 4. A new block takes the version that the game uses.
    /// </para>
    /// <para>
    /// Every version other than 1 is kept only (DECISIONS.md D-0026): the game has only 1, and MorphMaker writes another
    /// version only when it copies it from a loaded file (BOND.cs lines 81 and 112). A BOND loaded with another
    /// version writes it again, also after an edit, after a change away and back, and after its chunk is replaced by a
    /// new block of that version. The setter takes any value, so that the order of assignments does not matter
    /// (D-0025), and the writer of the resource refuses the rest when <see cref="TS4Tools.Resources.TypedResource.Data"/> is read
    /// (<see cref="InvalidOperationException"/>).
    /// </para>
    /// <para>
    /// The mark "loaded with" belongs to the resource and not to the block. A block does not know its resource, and
    /// <see cref="RcolResource.ReplaceChunk"/>, <see cref="RcolResource.AddChunk"/> and
    /// <see cref="RcolResource.InsertChunk"/> can move a loaded block into another resource. A mark on the block would
    /// carry a kept-only version into a new BOND, and would refuse a new block of the version that the BOND was loaded
    /// with. For the same reason the deformer map, and not a <see cref="CasPartResource.ScanLine"/>, checks the kept-only forms of
    /// its scan lines.
    /// </para>
    /// </remarks>
    public uint Version { get; set; } = NewVersion;

    // The body version of a new block and of every game BOND, and the one that the writer of a BOND resource takes
    // for every block.
    internal const uint NewVersion = 1;

    /// <summary>
    /// The message for a kept-only body version that the BOND resource was not loaded with (DECISIONS.md D-0026).
    /// The writer of <see cref="RcolResource"/> uses it.
    /// </summary>
    internal static string KeptOnlyVersionMessage(uint version) =>
        $"BondBlock: Version is {version}. All BOND resources of the game have body version 1, and TS4 MorphMaker makes version 1. " +
        $"Version {version} is written only for a BOND that was loaded with it. Set Version to 1.";

    /// <summary>
    /// The most adjustments that the reader takes and the writer writes (a check of TS4Tools: neither reference
    /// limits the count).
    /// </summary>
    internal const int MaxAdjustmentCount = 10000;

    /// <summary>
    /// List of slot adjustments. The writer refuses a null item and more than 10,000 items, which the reader would
    /// refuse.
    /// </summary>
    public List<SlotAdjustment> Adjustments { get; } = [];

    /// <summary>
    /// Creates an empty BOND block.
    /// </summary>
    public BondBlock() : base()
    {
    }

    /// <summary>
    /// Creates a BOND block from raw data.
    /// </summary>
    public BondBlock(ReadOnlySpan<byte> data) : base(data)
    {
    }

    /// <summary>
    /// Parses the BOND block data.
    /// IMPORTANT: This block has NO tag in the binary data (unlike other RCOL blocks).
    /// Source: SlotAdjust.cs Parse() lines 58-69
    /// </summary>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4)
            throw new InvalidDataException("BOND data too short");

        int pos = 0;

        // NOTE: No tag to validate! This block starts directly with version.
        // Source: SlotAdjust.cs lines 61-65 shows the tag read is commented out

        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[pos..]);
        pos += 4;

        // Read adjustment count
        if (pos + 4 > data.Length)
            throw new InvalidDataException("BOND data too short for adjustment count");

        int count = BinaryPrimitives.ReadInt32LittleEndian(data[pos..]);
        pos += 4;

        if (count < 0 || count > MaxAdjustmentCount)
            throw new InvalidDataException($"Invalid BOND adjustment count: {count}");

        // Read adjustments
        Adjustments.Clear();
        for (int i = 0; i < count; i++)
        {
            if (pos + SlotAdjustment.Size > data.Length)
                throw new InvalidDataException($"Unexpected end of BOND data at adjustment {i}");

            Adjustments.Add(SlotAdjustment.Read(data, ref pos));
        }
    }

    /// <summary>
    /// Serializes the BOND block back to bytes.
    /// Source: SlotAdjust.cs UnParse() lines 71-83
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: s4pi (SlotAdjust.cs lines 71-83) and TS4 MorphMaker (BOND.cs lines 112-118)
    /// write any list. This writer refuses a list that its reader refuses (more than 10,000 items) and a null item,
    /// so that a save never gives a block that cannot be opened again (DECISIONS.md D-0025). It writes any
    /// <see cref="Version"/>: the writer of the BOND resource refuses a kept-only version (see <see cref="Version"/>).
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// The list has more than 10,000 items or a null item.
    /// </exception>
    public override ReadOnlyMemory<byte> Serialize()
    {
        if (Adjustments.Count > MaxAdjustmentCount)
            throw new InvalidOperationException(
                $"BOND has {Adjustments.Count} adjustments, and the reader takes at most {MaxAdjustmentCount}. Remove items from Adjustments.");
        int nullIndex = Adjustments.IndexOf(null!);
        if (nullIndex >= 0)
            throw new InvalidOperationException($"BOND Adjustments[{nullIndex}] is null. Remove it or set an adjustment.");

        // Calculate size: version(4) + count(4) + adjustments(count * 44)
        int size = 8 + (Adjustments.Count * SlotAdjustment.Size);
        byte[] buffer = new byte[size];
        int pos = 0;

        // NOTE: No tag written (unlike other RCOL blocks)
        // Source: SlotAdjust.cs line 76 shows w.Write(tag) is commented out

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(pos), Version);
        pos += 4;

        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(pos), Adjustments.Count);
        pos += 4;

        foreach (var adj in Adjustments)
        {
            adj.Write(buffer.AsSpan(), ref pos);
        }

        return buffer;
    }

    /// <summary>
    /// Finds an adjustment by slot name hash.
    /// </summary>
    public SlotAdjustment? FindAdjustment(uint slotNameHash) =>
        Adjustments.FirstOrDefault(a => a.SlotNameHash == slotNameHash);

    /// <summary>
    /// Adds a new adjustment.
    /// </summary>
    public void AddAdjustment(SlotAdjustment adjustment)
    {
        Adjustments.Add(adjustment);
    }
}
