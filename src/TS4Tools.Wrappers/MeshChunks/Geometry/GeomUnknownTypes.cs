namespace TS4Tools.Wrappers.MeshChunks;

/// <summary>
/// Unknown data structure used in GEOM version 0x0C.
/// Contains an unknown uint and a list of Vector2 values.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 1011-1085
/// </summary>
public sealed class GeomUnknownThing
{
    /// <summary>
    /// Unknown uint value. TS4 MorphMaker reads it as the vertex index of the stitch
    /// (legacy_references/TS4MorphMaker/src/GEOM.cs lines 2797-2840). Game data fits this reading but does not
    /// prove it: not verified in the game.
    /// </summary>
    public uint Unknown1 { get; set; }

    /// <summary>
    /// List of Vector2 values. TS4 MorphMaker reads them as the UV1 coordinates of the stitch
    /// (legacy_references/TS4MorphMaker/src/GEOM.cs lines 2797-2840). Not verified in the game.
    /// </summary>
    public List<MeshVector2> Unknown2 { get; } = [];

    /// <summary>
    /// Creates an empty UnknownThing.
    /// </summary>
    public GeomUnknownThing()
    {
    }

    /// <summary>
    /// Creates an UnknownThing with the specified values.
    /// </summary>
    public GeomUnknownThing(uint unknown1, IEnumerable<MeshVector2> unknown2)
    {
        Unknown1 = unknown1;
        Unknown2.AddRange(unknown2);
    }

    /// <summary>
    /// Reads an UnknownThing from the span.
    /// Source: GEOM.cs UnknownThing.Parse lines 1030-1035
    /// </summary>
    public static GeomUnknownThing Read(ReadOnlySpan<byte> data, ref int position)
    {
        GeomReadGuard.Require(data, position, 4, "a UV stitch");
        var thing = new GeomUnknownThing
        {
            Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[position..])
        };
        position += 4;

        // Read Vector2 list
        int count = GeomReadGuard.ReadCount(data, ref position, MeshVector2.Size, "UV stitch vector");

        for (int i = 0; i < count; i++)
        {
            thing.Unknown2.Add(MeshVector2.Read(data, ref position));
        }

        return thing;
    }

    /// <summary>
    /// Writes the UnknownThing to a binary writer.
    /// Source: GEOM.cs UnknownThing.UnParse lines 1036-1042
    /// </summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(Unknown1);
        writer.Write(Unknown2.Count);

        var buffer = new byte[MeshVector2.Size];
        foreach (var vec in Unknown2)
        {
            int pos = 0;
            vec.Write(buffer, ref pos);
            writer.Write(buffer);
        }
    }
}

/// <summary>
/// List of UnknownThing entries.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 1086-1096
/// </summary>
public sealed class GeomUnknownThingList
{
    private readonly List<GeomUnknownThing> _things = [];

    /// <summary>The entries in this list.</summary>
    public IReadOnlyList<GeomUnknownThing> Things => _things;

    /// <summary>Number of entries.</summary>
    public int Count => _things.Count;

    /// <summary>
    /// Creates an empty list.
    /// </summary>
    public GeomUnknownThingList()
    {
    }

    /// <summary>
    /// Reads the list from the span.
    /// </summary>
    public static GeomUnknownThingList Read(ReadOnlySpan<byte> data, ref int position)
    {
        // Each entry is at least 8 bytes: the uint and the vector count.
        int count = GeomReadGuard.ReadCount(data, ref position, 8, "UV stitch");

        var list = new GeomUnknownThingList();
        for (int i = 0; i < count; i++)
        {
            list._things.Add(GeomUnknownThing.Read(data, ref position));
        }

        return list;
    }

    /// <summary>
    /// Writes the list to a binary writer.
    /// </summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(_things.Count);
        foreach (var thing in _things)
        {
            thing.Write(writer);
        }
    }
}

/// <summary>
/// Second unknown data structure used in GEOM version 0x0C and later ("SlotRayIntersections" in Sims 4 Studio).
/// Contains 18 fields of various types (63 bytes total; 66 bytes from version 0x0E).
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 1099-1277
/// </summary>
/// <remarks>
/// Version 0x0E widens the trailing field from one byte (<see cref="Unknown18"/>) to four bytes
/// (<see cref="Unknown18Wide"/>); the other fields are unchanged. Derived from byte analysis verified against the
/// installed game: with 63-byte entries all 6,919 version 0x0D GEOMs, and with 66-byte entries all 58,832
/// version 0x0E and 111,658 version 0x0F GEOMs, reach the TGI list exactly (game data of December 2026; legacy has
/// no 0x0D-0x0F code).
/// <para>
/// Field meanings come from TS4 MorphMaker, the <c>SlotrayIntersection</c> type
/// (legacy_references/TS4MorphMaker/src/GEOM.cs lines 2933-2940), and s4pi does not name them.
/// <see cref="Unknown1"/> is the slot bone. <see cref="Unknown2"/> to <see cref="Unknown4"/> are the vertex indices
/// of the face. <see cref="Unknown5"/> and <see cref="Unknown6"/> are the barycentric coordinates.
/// <see cref="Unknown7"/> is the distance. <see cref="Unknown8"/> to <see cref="Unknown10"/> are the offset from the
/// intersection. <see cref="Unknown11"/> to <see cref="Unknown13"/> are the average position of the slot.
/// <see cref="Unknown14"/> to <see cref="Unknown17"/> are the quaternion to local space.
/// <see cref="Unknown18"/> and <see cref="Unknown18Wide"/> are the pivot bone: an index (0xFF for none) before
/// version 0x0E and a bone hash from version 0x0E. Game data fits this reading but does not prove it. For example
/// the narrow values are 0xFF in 116,325 entries, 0x39 in 5,481 and 0x54 in 5,401, and the wide value is 0 in
/// 895,463 entries. The meanings are not verified in the game, so the members keep their names.
/// </para>
/// </remarks>
public sealed class GeomUnknownThing2
{
    /// <summary>Size in bytes when serialized (4+2+2+2+13*4+1 = 63 bytes).</summary>
    public const int Size = 63;

    /// <summary>Size in bytes when serialized from GEOM version 0x0E (4+2+2+2+13*4+4 = 66 bytes).</summary>
    public const int SizeV14 = 66;

    /// <summary>First GEOM version whose trailing field is four bytes wide.</summary>
    internal const uint WideTrailingFieldVersion = 0x0000000E;

    /// <summary>Unknown field 1 (uint). The slot bone in TS4 MorphMaker.</summary>
    public uint Unknown1 { get; set; }

    /// <summary>Unknown field 2 (ushort).</summary>
    public ushort Unknown2 { get; set; }

    /// <summary>Unknown field 3 (ushort).</summary>
    public ushort Unknown3 { get; set; }

    /// <summary>Unknown field 4 (ushort).</summary>
    public ushort Unknown4 { get; set; }

    /// <summary>Unknown field 5 (float).</summary>
    public float Unknown5 { get; set; }

    /// <summary>Unknown field 6 (float).</summary>
    public float Unknown6 { get; set; }

    /// <summary>Unknown field 7 (float).</summary>
    public float Unknown7 { get; set; }

    /// <summary>Unknown field 8 (float).</summary>
    public float Unknown8 { get; set; }

    /// <summary>Unknown field 9 (float).</summary>
    public float Unknown9 { get; set; }

    /// <summary>Unknown field 10 (float).</summary>
    public float Unknown10 { get; set; }

    /// <summary>Unknown field 11 (float).</summary>
    public float Unknown11 { get; set; }

    /// <summary>Unknown field 12 (float).</summary>
    public float Unknown12 { get; set; }

    /// <summary>Unknown field 13 (float).</summary>
    public float Unknown13 { get; set; }

    /// <summary>Unknown field 14 (float).</summary>
    public float Unknown14 { get; set; }

    /// <summary>Unknown field 15 (float).</summary>
    public float Unknown15 { get; set; }

    /// <summary>Unknown field 16 (float).</summary>
    public float Unknown16 { get; set; }

    /// <summary>Unknown field 17 (float).</summary>
    public float Unknown17 { get; set; }

    /// <summary>
    /// Unknown field 18 (byte; GEOM versions up to 0x0D). The setter takes any value: the slot ray does not know the
    /// version of its GEOM. From version 0x0E the writer refuses a value other than 0 when the data of the GEOM is
    /// written (for example when <c>Data</c> of the resource is read by <c>package.ReplaceResource</c>), with
    /// <see cref="InvalidOperationException"/>. The GEOM version cannot be changed. The message says that this version does
    /// not store the field, and that the way out is to set Unknown18 to 0. The field that this version stores is
    /// <see cref="Unknown18Wide"/>, a 32-bit bone hash, which is a different kind of value from this one-byte index.
    /// </summary>
    public byte Unknown18 { get; set; }

    /// <summary>
    /// Trailing field (uint32; GEOM version 0x0E and later), which takes the place of
    /// <see cref="Unknown18"/>. TS4 MorphMaker reads it as the pivot bone hash (see the class remarks). Not
    /// verified in the game. It is preserved as read. The setter takes any value. Before version 0x0E the writer
    /// refuses a value other than 0 when the data of the GEOM is written, with <see cref="InvalidOperationException"/>.
    /// The GEOM version cannot be changed. The message says that this version does not store the field, and that the way
    /// out is to set Unknown18Wide to 0. The field that this version stores is <see cref="Unknown18"/>, a one-byte index,
    /// which is a different kind of value from this 32-bit bone hash.
    /// </summary>
    public uint Unknown18Wide { get; set; }

    /// <summary>
    /// Creates an empty UnknownThing2.
    /// </summary>
    public GeomUnknownThing2()
    {
    }

    /// <summary>
    /// Reads an UnknownThing2 from the span.
    /// Source: GEOM.cs UnknownThing2.Parse lines 1161-1182
    /// </summary>
    public static GeomUnknownThing2 Read(ReadOnlySpan<byte> data, ref int position) =>
        Read(data, ref position, GeomBlock.Version12);

    /// <summary>
    /// Reads an UnknownThing2 from the span using the layout of the given GEOM version.
    /// Source: GEOM.cs UnknownThing2.Parse lines 1161-1182; the 0x0E+ trailing field is described on the class.
    /// </summary>
    public static GeomUnknownThing2 Read(ReadOnlySpan<byte> data, ref int position, uint version)
    {
        GeomReadGuard.Require(
            data, position, version >= WideTrailingFieldVersion ? SizeV14 : Size, "a slot ray intersection");
        var thing = new GeomUnknownThing2
        {
            Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[position..])
        };
        position += 4;

        thing.Unknown2 = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
        position += 2;

        thing.Unknown3 = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
        position += 2;

        thing.Unknown4 = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
        position += 2;

        thing.Unknown5 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown6 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown7 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown8 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown9 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown10 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown11 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown12 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown13 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown14 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown15 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown16 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        thing.Unknown17 = BinaryPrimitives.ReadSingleLittleEndian(data[position..]);
        position += 4;

        if (version >= WideTrailingFieldVersion)
        {
            thing.Unknown18Wide = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
            position += 4;
        }
        else
        {
            thing.Unknown18 = data[position++];
        }

        return thing;
    }

    /// <summary>
    /// Writes the UnknownThing2 to a binary writer.
    /// Source: GEOM.cs UnknownThing2.UnParse lines 1183-1204
    /// </summary>
    public void Write(BinaryWriter writer) => Write(writer, GeomBlock.Version12);

    /// <summary>
    /// Writes the UnknownThing2 using the layout of the given GEOM version.
    /// Source: GEOM.cs UnknownThing2.UnParse lines 1183-1204; the 0x0E+ trailing field is described on the class.
    /// </summary>
    /// <exception cref="InvalidOperationException">The trailing field that the version does not store is not 0.</exception>
    public void Write(BinaryWriter writer, uint version)
    {
        CheckTrailingField(version, "GEOM slot ray");
        writer.Write(Unknown1);
        writer.Write(Unknown2);
        writer.Write(Unknown3);
        writer.Write(Unknown4);
        writer.Write(Unknown5);
        writer.Write(Unknown6);
        writer.Write(Unknown7);
        writer.Write(Unknown8);
        writer.Write(Unknown9);
        writer.Write(Unknown10);
        writer.Write(Unknown11);
        writer.Write(Unknown12);
        writer.Write(Unknown13);
        writer.Write(Unknown14);
        writer.Write(Unknown15);
        writer.Write(Unknown16);
        writer.Write(Unknown17);
        if (version >= WideTrailingFieldVersion)
            writer.Write(Unknown18Wide);
        else
            writer.Write(Unknown18);
    }

    // Planned difference from legacy: s4pi has only the one-byte field (GEOM.cs lines 1183-1204), and the layout of
    // version 0x0E and later has no legacy code. Each version stores one of the two trailing fields, and the reader
    // gives 0 for the other one. A writer that stored one and ignored the other would lose a value that a caller set
    // in the field that the version does not store. This check refuses such a value before any byte is written, so
    // that a save never loses it. A GEOM that was read holds 0 there, so it saves with no edit. The slot ray does not
    // know the version of its GEOM, so no setter can make this check (DECISIONS.md D-0025).
    internal void CheckTrailingField(uint version, string entry)
    {
        if (version >= WideTrailingFieldVersion && Unknown18 != 0)
            throw new InvalidOperationException(
                $"{entry}: Unknown18 is {Unknown18}, but GEOM version 0x{version:X2} does not store Unknown18 and the version cannot be changed, so the value would be lost. Set Unknown18 to 0. The field that this version stores is Unknown18Wide, a 32-bit bone hash, which is a different value from the one-byte index of Unknown18.");
        if (version < WideTrailingFieldVersion && Unknown18Wide != 0)
            throw new InvalidOperationException(
                $"{entry}: Unknown18Wide is {Unknown18Wide}, but GEOM version 0x{version:X2} does not store Unknown18Wide and the version cannot be changed, so the value would be lost. Set Unknown18Wide to 0. The field that this version stores is Unknown18, a one-byte index, which is a different value from the 32-bit bone hash of Unknown18Wide.");
    }
}

/// <summary>
/// List of UnknownThing2 entries.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 1278-1288
/// </summary>
public sealed class GeomUnknownThing2List
{
    private readonly List<GeomUnknownThing2> _things = [];

    /// <summary>The entries in this list.</summary>
    public IReadOnlyList<GeomUnknownThing2> Things => _things;

    /// <summary>Number of entries.</summary>
    public int Count => _things.Count;

    /// <summary>
    /// Creates an empty list.
    /// </summary>
    public GeomUnknownThing2List()
    {
    }

    /// <summary>
    /// Reads the list from the span.
    /// </summary>
    public static GeomUnknownThing2List Read(ReadOnlySpan<byte> data, ref int position) =>
        Read(data, ref position, GeomBlock.Version12);

    /// <summary>
    /// Reads the list from the span using the entry layout of the given GEOM version.
    /// </summary>
    public static GeomUnknownThing2List Read(ReadOnlySpan<byte> data, ref int position, uint version)
    {
        int count = GeomReadGuard.ReadCount(
            data, ref position, version >= GeomUnknownThing2.WideTrailingFieldVersion ? GeomUnknownThing2.SizeV14 : GeomUnknownThing2.Size,
            "slot ray");

        var list = new GeomUnknownThing2List();
        for (int i = 0; i < count; i++)
        {
            list._things.Add(GeomUnknownThing2.Read(data, ref position, version));
        }

        return list;
    }

    /// <summary>
    /// Writes the list to a binary writer.
    /// </summary>
    public void Write(BinaryWriter writer) => Write(writer, GeomBlock.Version12);

    /// <summary>
    /// Writes the list using the entry layout of the given GEOM version.
    /// </summary>
    /// <exception cref="InvalidOperationException">An entry holds a value in the trailing field that the version
    /// does not store (see <see cref="GeomUnknownThing2"/>).</exception>
    public void Write(BinaryWriter writer, uint version)
    {
        // Check every entry before the first byte, so that a refusal leaves nothing half written in the stream.
        for (int i = 0; i < _things.Count; i++)
            _things[i].CheckTrailingField(version, $"GEOM slot ray {i}");

        writer.Write(_things.Count);
        foreach (var thing in _things)
        {
            thing.Write(writer, version);
        }
    }
}

/// <summary>
/// A list of bone hash values (uint32).
/// Source: UIntList in legacy, used for bone references.
/// </summary>
public sealed class GeomBoneHashList
{
    private readonly List<uint> _hashes = [];

    /// <summary>The bone hashes in this list.</summary>
    public IReadOnlyList<uint> Hashes => _hashes;

    /// <summary>Number of hashes.</summary>
    public int Count => _hashes.Count;

    /// <summary>
    /// Creates an empty list.
    /// </summary>
    public GeomBoneHashList()
    {
    }

    /// <summary>
    /// Reads the list from the span.
    /// </summary>
    public static GeomBoneHashList Read(ReadOnlySpan<byte> data, ref int position)
    {
        int count = GeomReadGuard.ReadCount(data, ref position, sizeof(uint), "bone hash");

        var list = new GeomBoneHashList();
        for (int i = 0; i < count; i++)
        {
            list._hashes.Add(BinaryPrimitives.ReadUInt32LittleEndian(data[position..]));
            position += 4;
        }

        return list;
    }

    /// <summary>
    /// Writes the list to a binary writer.
    /// </summary>
    public void Write(BinaryWriter writer)
    {
        writer.Write(_hashes.Count);
        foreach (var hash in _hashes)
        {
            writer.Write(hash);
        }
    }
}
