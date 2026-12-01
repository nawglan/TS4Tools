using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.Magalog;

/// <summary>
/// Tests for <see cref="MagalogResource"/> (0xB91E18DB).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt line 202 lists the type only as UNKN .bnry.
/// - The layout comes from a survey of all 2,840 game resources of the type (versions 8, 9, 10, 11, 13, 14 and 15,
///   wall versions 29, 31, 32, 33, 35 and 36) and from Sims4Studio JSON exports; see the remarks of
///   <see cref="MagalogResource"/> and <see cref="MagalogWall"/>. The builders below write that layout. The arrays
///   named Real* here and in <see cref="MagalogRealResources"/> are whole game resources; the tests named
///   *_MatchesTheSims4StudioExport check them against the values of the export of the same resource.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class MagalogResourceTests
{
    private static readonly ResourceKey Key = new(MagalogResource.TypeId, 0, 0x090010B580B428F0);

    private static readonly byte[] RealV14 = Convert.FromHexString("0e0000000000000002000000000040400200000008000100000000000000" + "010000000000000000000000");

    private static readonly byte[] RealV13 = Convert.FromHexString(
        "0d0000001c0000000a0c089d9ef98c03100018c59f090a0c089d9ef98c03100018f8a20902000000b500000008001260089880cc9a998ec17f" +
        "1a270a0f0d00000040150000803f1d0000004012140d0000000015feff7f3f1d0000000025000000002800309780c49a998ec17f38c68bbbb1" +
        "0b4800500158c0aef4b6fcff016d0000803f750000803f78f8a209800100124f089780c49a998ec17f1a270a0f0d0000004015000000001d00" +
        "00004012140d0000000015feff7f3f1d0000000025000000002800300038004800500058006d0000803f750000803f78c59f09800100010000" +
        "0000000000010000000000000000000000");

    private static readonly byte[] RealV11 = Convert.FromHexString(
        "0b000000020000001e0100001250089581c484fbc9c0ab031a270a0f0d0000604015000000001d0000204012140d0000000015feff7f3f1d00" +
        "00000025000000002800300038004800500058006d0000803f750000803f78abc0068001001264089681b885fbc9c0ab031a270a0f0d000041" +
        "40150000803f1d00c0204012140d0000000015000000001d00000000250000803f2800309581c484fbc9c0ab0338f48383f504480050015882" +
        "e69782e089ddb3286d0000803f750000803f78dffd068001001264089781d085fbc9c0ab031a270a0f0d00400940150000803f1d00c0204012" +
        "140d0000000015000000001d00000000250000803f2800309581c484fbc9c0ab0338f7daf5b108480050015882e69782e089ddb3286d0000" +
        "803f750000803f78e6af0680010000000000010000000000000000000000");

    // B91E18DB:00000000:029DD3B547731892 (Data/Client/magalog.package, version 8, 2,104 bytes): the resource of the
    // Sims4Studio export that the tests below compare with.
    private static readonly byte[] RealV8 = Convert.FromHexString(
        "08000000fa010000126008c7be80809080201a270a0f0d00c002401500ae4c3f1d0000204012140d0000000015feff7f3f1d0000000025" +
        "00000000280030d587838090802038bbc1dbaa074800500158a0808080c0d996b4016d0000803f750000803f78e7c301800100125708c8" +
        "be80809080201a270a0f0d0000c03f150000a4ba1d0080e63f12140d0000000015000000001d00000000250000803f280030d587838090" +
        "802038efe8c0614800500158006d0000803f750000803f78fda202800100124e08ccbe80809080201a270a0f0d0000c03f15806b36401d" +
        "0000c03f12140d0000000015ef04353f1d0000000025f504353f2800300038004800500058006d0000803f750000803f78e58302800100" +
        "124e08d0be80809080201a270a0f0d0000983d150000a4ba1d0000204012140d0000000015ef04353f1d0000000025f504353f28003000" +
        "38004800500058006d0000803f750000803f78cab703800100124e08d58783809080201a270a0f0d0000c03f150000a4ba1d0000204012" +
        "140d0000000015feff7f3f1d0000000025000000002800300038004800500058006d0000803f750000803f78d2b703800100124d088f9a" +
        "ae809080201a270a0f0d00000000150000a4ba1d0000c03f12140d0000000015ef04353f1d0000000025f504353f280030003800480050" +
        "0058006d0000803f750000803f78c75c8001000e0000000a0c08a1f2c3af0d100018aeb302010000001d0002000000010100a4b63e0100" +
        "04000003030303000000000600000004000000000000000000000002000000000000000300000000000000000000000000000000060000" +
        "00040000000000000000000000020000000000000003000000000000000000000000000000000600000004000000000000000000000002" +
        "00000000000000030000000000000000000000000000000006000000040000000000000000000000020000000000000003000000000000" +
        "00000000000000000000000000000000000000000000000000040000002bc000000000000021f9f0d5000000000400000001000000ec1d" +
        "0000000000001932c284000000000300000001000000aa6b0000000000003e98ae2f000000000200000001000000ae9900000000000021" +
        "f9f0d5000000000600000001000000090000000000000000000000000000000000000021f9f0d500000000ae990000000000001d4f9e31" +
        "00000000e5810000000000001d4f9e3100000000472e0000000000001d4f9e3100000000cadb0000000000001d4f9e3100000000d2db00" +
        "00000000001d4f9e3100000000e7610000000000001d4f9e31000000007d91000000000000c962f7b400000000676f0000000000002400" +
        "00000100040001000000000200080001000000000200040001000000000002010001000000000102010001000000000202010001000000" +
        "00000101000100000000010101000100000000020101000100000000000001000100000000010001000100000000020001000100000000" +
        "00020200010000000001020200010000000002020200010000000000010200010000000001010200010000000002010200010000000000" +
        "00020001000000000100020001000000000200020001000000000002080001000000000002040001000000000102080001000000000102" +
        "04000100000000020208000100000000000108000100000000020204000100000000000104000100000000010108000100000000010104" +
        "00010000000002010800010000000000000800010000000002010400010000000000000400010000000001000800010000000000000000" +
        "00000000c962f7b40000000001000000676f000000000000c962f7b4000000000100000001000000240000000002080101000000000002" +
        "04010100000000010208010100000000010204010100000000020208010100000000000108010100000000020204010100000000000104" +
        "01010000000001010801010000000001010401010000000002010801010000000000000801010000000002010401010000000001000801" +
        "01000000000000040101000000000200080101000000000100040101000000000200040101000000000002010101000000000102010101" +
        "00000000020201010100000000000101010100000000010101010100000000020101010100000000000001010100000000010001010100" +
        "00000002000101010000000000020201010000000001020201010000000002020201010000000000010201010000000001010201010000" +
        "00000201020101000000000000020101000000000100020101000000000200020101000000000000000000000000c962f7b40000000001" +
        "000000c3bf000000000000c962f7b400000000010000000100000024000000000208010100000000000204010100000000010208010100" +
        "00000001020401010000000002020801010000000000010801010000000002020401010000000000010401010000000001010801010000" +
        "00000101040101000000000201080101000000000000080101000000000201040101000000000100080101000000000000040101000000" +
        "00020008010100000000010004010100000000020004010100000000000201010100000000010201010100000000020201010100000000" +
        "00010101010000000001010101010000000002010101010000000000000101010000000001000101010000000002000101010000000000" +
        "02020101000000000102020101000000000202020101000000000001020101000000000101020101000000000201020101000000000000" +
        "020101000000000100020101000000000200020101000000000000000000000000c962f7b4000000000100000000000000000000000000" +
        "0000000000000100000001000000");

    // ------------------------------------------------------------------
    // Builders
    // ------------------------------------------------------------------

    private static byte[] Varint(ulong value)
    {
        var bytes = new List<byte>();
        while (value >= 0x80)
        {
            bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        bytes.Add((byte)value);
        return [.. bytes];
    }

    private static byte[] VarintField(int number, ulong value) => [.. Varint((ulong)(number << 3)), .. Varint(value)];

    private static byte[] Fixed32Field(int number, float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return [.. Varint((ulong)((number << 3) | 5)), .. bytes];
    }

    private static byte[] MessageField(int number, byte[] message) =>
        [.. Varint((ulong)((number << 3) | 2)), .. Varint((ulong)message.Length), .. message];

    private static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] U64(ulong value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Vec3(float x, float y, float z) =>
        [.. Fixed32Field(1, x), .. Fixed32Field(2, y), .. Fixed32Field(3, z)];

    private static byte[] Link(uint type, ulong instance) =>
        MessageField(1, [.. VarintField(1, type), .. VarintField(2, 0), .. VarintField(3, instance)]);

    /// <summary>Message A with the given links.</summary>
    private static byte[] MessageA(params (uint Type, ulong Instance)[] links) =>
        [.. links.SelectMany(l => Link(l.Type, l.Instance))];

    /// <summary>One placed object with every required field; <paramref name="optional"/> adds fields 12 and 19.</summary>
    private static byte[] Object(ulong id, ulong parent, uint slot, ulong definition, bool optional = false)
    {
        var transform = MessageField(3, [
            .. MessageField(1, Vec3(2.043f, 0.8f, 2.5f)),
            .. MessageField(2, [.. Fixed32Field(1, 0f), .. Fixed32Field(2, 1f), .. Fixed32Field(3, 0f), .. Fixed32Field(4, 0f)])]);
        return MessageField(2, [
            .. VarintField(1, id),
            .. transform,
            .. VarintField(5, 0),
            .. VarintField(6, parent),
            .. VarintField(7, slot),
            .. VarintField(9, 5),
            .. VarintField(10, 1),
            .. VarintField(11, 77),
            .. (optional ? MessageField(12, Vec3(0.88f, 0.88f, 0.88f)) : []),
            .. Fixed32Field(13, 1.5f),
            .. Fixed32Field(14, 1f),
            .. VarintField(15, definition),
            .. VarintField(16, 9),
            .. (optional ? VarintField(19, 4) : [])]);
    }

    private static byte[] MessageB(params byte[][] objects) => [.. VarintField(1, 0), .. objects.SelectMany(o => o)];
    private static byte[] Lp(byte[] message) => [.. U32((uint)message.Length), .. message];

    private static byte[] U16(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] F32(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] RugList(params ulong[] ids) => [.. U32(1), .. U32((uint)ids.Length), .. ids.SelectMany(U64)];

    private static byte[] Fallbacks(params (ulong From, ulong To)[] pairs) =>
        [.. U32(1), .. U32((uint)pairs.Length), .. pairs.SelectMany(p => U64(p.From).Concat(U64(p.To)))];

    /// <summary>A 24-byte item definition: uint64 instance, uint32 type, uint32 group, U1, U2.</summary>
    private static byte[] Definition(uint type, ulong instance, uint u1) =>
        [.. U64(instance), .. U32(type), .. U32(0), .. U32(u1), .. U32(1)];

    /// <summary>A wall of <paramref name="wallVersion"/> with two segments and one build item definition.</summary>
    private static byte[] Wall(ushort wallVersion, ushort lists = 1, ushort? segments = null, uint? definitions = null)
    {
        bool platformTrim = wallVersion is 31 or 35 or 36;
        byte[] header =
        [
            .. U16(wallVersion), .. U16(7), 0, 0,
            .. (wallVersion == 36 ? U16(0) : []),
            1, 1, .. F32(0.5f),
            .. (wallVersion is 31 or 32 ? new byte[1] : []),
            .. (wallVersion is 35 or 36 ? F32(0f) : []),
        ];
        // Fields after B1: WallCovering, Wall, Fence, Spandrel, Foundation, U1, FloorTrim, WallTrim, [PlatformTrim], U2, U3.
        byte[] Record(uint first) =>
        [
            1, .. U32(first), .. U32(2), .. U32(3), .. U32(4), .. U32(5), .. U32(0), .. U32(6), .. U32(7),
            .. (platformTrim ? U32(8) : []), .. U32(9), .. U32(10),
        ];
        return
        [
            .. header, .. U16(lists), .. U16(segments ?? 2), 3, 0, 3, 4, .. Record(11), .. Record(12), .. new byte[16],
            .. U32(definitions ?? 1), .. Definition(0xD5F0F921, 0xC02B, 2),
        ];
    }

    /// <summary>A floor with one point and one item definition.</summary>
    private static byte[] Floor(uint? points = null, uint? definitions = null) =>
    [
        .. U32(points ?? 1), 1, 2, .. U16(260), .. U32(1), 3,
        .. U64(0), .. U32(0xB4F762C9), .. U32(0),
        .. U32(definitions ?? 1), .. Definition(0xB4F762C9, 0xBFC3, 1),
    ];

    /// <summary>Room data with one wall, two keys and three floors (five in version 15).</summary>
    private static byte[] Room(uint version, ushort wallVersion, byte[]? wall = null, uint? keys = null, byte[]? floor = null) =>
    [
        .. U32(1), .. (wall ?? Wall(wallVersion)),
        .. U32(keys ?? 2), .. U32(0), .. U32(0), .. U64(0), .. U32(0x319E4F1D), .. U32(0), .. U64(0x81E5),
        .. (floor ?? Floor()), .. Floor(), .. Floor(), .. (version >= 15 ? Floor().Concat(Floor()).ToArray() : []),
    ];

    private static ushort DefaultWallVersion(uint version) => version switch
    {
        8 => 29,
        9 => 31,
        10 or 11 => 32,
        13 => 33,
        14 => 35,
        _ => 36,
    };

    /// <summary>The tail of a resource: rugs (13+), room data (Room only), fallbacks (9+) and the end word (10+).</summary>
    private static byte[] Tail(uint version, uint itemType, byte[]? room = null) =>
    [
        .. (version >= 13 ? RugList(DefaultRugs) : []),
        .. (itemType == 2 ? [] : room ?? Room(version, DefaultWallVersion(version))),
        .. (version >= 9 ? Fallbacks((0x188E4, 0xA627), (7, 8)) : []),
        .. (version >= 10 ? U32(0) : []),
    ];

    private static readonly ulong[] DefaultRugs = [0x8001000052E5];

    private static readonly byte[] DefaultA = MessageA((0x319E4F1D, 25063), (0xB4F762C9, 5));

    private static readonly byte[] DefaultB = MessageB(Object(100, 0, 0, 25063), Object(101, 100, 1968627899, 26000, optional: true));

    /// <summary>A whole resource of <paramref name="version"/>; <paramref name="itemType"/> 2 is an ObjectSet.</summary>
    private static byte[] Build(uint version, uint itemType = 0, float f = 3f, byte[]? a = null, byte[]? b = null, byte[]? tail = null)
    {
        a ??= DefaultA;
        b ??= DefaultB;
        tail ??= Tail(version, itemType);
        return version switch
        {
            <= 10 => [.. U32(version), .. Lp(b), .. Lp(a), .. tail],
            11 => [.. U32(version), .. U32(itemType), .. Lp(b), .. Lp(a), .. tail],
            13 => [.. U32(version), .. Lp(a), .. U32(itemType), .. Lp(b), .. tail],
            _ => [.. U32(version), .. Lp(a), .. U32(itemType), .. F32(f), .. Lp(b), .. tail],
        };
    }

    /// <summary>The offset where the tail starts in <see cref="Build"/> output with the default messages.</summary>
    private static int TailOffset(uint version) => version switch
    {
        <= 10 => 4 + 4 + DefaultB.Length + 4 + DefaultA.Length,
        11 or 13 => 4 + 4 + 4 + DefaultB.Length + 4 + DefaultA.Length,
        _ => 4 + 4 + 4 + 4 + DefaultB.Length + 4 + DefaultA.Length,
    };

    private static MagalogWallSegment Segment(
        byte x, byte y, uint wallCovering, uint wall, uint fence, uint spandrel, uint foundation, uint floorTrim,
        uint wallTrim, uint? platformTrim, uint u2, uint u3 = uint.MaxValue) =>
        new(x, y, 0, wallCovering, wall, fence, spandrel, foundation, 0, floorTrim, wallTrim, platformTrim, u2,
            u3 == uint.MaxValue ? u2 : u3);

    private static MagalogItemDefinition Def(uint type, ulong instance, uint u1) => new(new ResourceKey(type, 0, instance), u1, 1);

    private static readonly ResourceKey EmptyFloorKey = new(0xB4F762C9, 0, 0);

    private static void ShouldBeEmptyBytes(MagalogWall wall) => wall.UnknownBytes.ToArray().Should().Equal(new byte[16]);

    // ------------------------------------------------------------------
    // Real game resources (each compared with its Sims4Studio export)
    // ------------------------------------------------------------------

    [Fact]
    public void Parse_RealVersion8_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, RealV8);

        magalog.Version.Should().Be(8u);
        magalog.ItemType.Should().BeNull();
        magalog.Unknown1.Should().BeNull();
        // KeyList.resource_keys: one key, D5F0F921:00000000:99AE ("Desert Skies", a wall).
        magalog.ResourceKeys.Should().Equal(new ResourceKey(0xD5F0F921, 0, 0x99AE));
        // LotObjects.lot_id and the six lot_objects.
        // The message has no field 1 here; the export shows the default 0.
        magalog.LotId.Should().BeNull();
        magalog.LotObjects.Select(o => o.Id).Should().Equal(
            0x800100001F47ul, 0x800100001F48ul, 0x800100001F4Cul, 0x800100001F50ul, 0x80010000C3D5ul, 0x8001000B8D0Ful);
        magalog.LotObjects.Select(o => o.ObjectDefGuid64).Should().Equal(
            0x61E7ul, 0x917Dul, 0x81E5ul, 0xDBCAul, 0xDBD2ul, 0x2E47ul);

        var first = magalog.LotObjects[0];
        first.QuatPos.Translation.Should().Be(new MagalogVector3(2.04296875f, 0.799530029f, 2.5f));
        first.QuatPos.Orientation.Should().Be(new MagalogQuaternion(0f, 0.999999881f, 0f, 0f));
        first.ParentId.Should().Be(0x80010000C3D5ul);
        first.SlotHash.Should().Be(0x7556E0BBu);
        first.ParentType.Should().Be(1u);
        first.ParentLocation.Should().Be(0x01685ACC00000020ul);
        first.Scale.Should().Be(1f);
        first.LightDimmerValue.Should().Be(1f);
        first.LightColor.Should().BeNull();
        first.ObjectDefGuid.Should().Be(0u);
        first.Level.Should().Be(0);
        first.SlotIndex.Should().Be(0u);
        first.ObjectStateIdx.Should().Be(0u);
        first.GeoStateId.Should().Be(0u);
        first.BuildbuyUseFlags.Should().BeNull();

        var second = magalog.LotObjects[1];
        second.QuatPos.Translation.Should().Be(new MagalogVector3(1.5f, -0.0012512207f, 1.80078125f));
        second.QuatPos.Orientation.Should().Be(new MagalogQuaternion(0f, 0f, 0f, 1f));
        second.ParentId.Should().Be(0x80010000C3D5ul);
        second.SlotHash.Should().Be(0x0C30346Fu);
        second.ParentLocation.Should().Be(0ul);

        magalog.LotObjects[2].QuatPos.Translation.Y.Should().BeApproximately(2.850311f, 1e-5f);
        magalog.LotObjects[2].ParentId.Should().Be(0ul);
        magalog.LotObjects[5].QuatPos.Translation.Should().Be(new MagalogVector3(0f, -0.0012512207f, 1.5f));

        // Version 8 has no rug list and no fallbacks (the export shows both empty).
        magalog.RugObjectIdList.Should().BeEmpty();
        magalog.ObjectFallbacks.Should().BeEmpty();

        var room = magalog.RoomData!;
        var wall = room.Walls.Should().ContainSingle().Subject;
        wall.Version.Should().Be((ushort)29);
        wall.BlockId.Should().Be((ushort)2);
        wall.FloorLevel.Should().Be((byte)0);
        wall.Unknown1.Should().Be((byte)0);
        wall.Unknown2.Should().BeNull();
        wall.Unknown3.Should().Be((byte)1);
        wall.Unknown4.Should().Be((byte)1);
        wall.Unknown5.Should().Be(0.356719971f);
        wall.Unknown6.Should().BeNull();
        wall.Unknown7.Should().BeNull();
        wall.WallSegments.Should().Equal(
            Segment(0, 3, 6, 4, 0, 0, 2, 3, 0, null, 0),
            Segment(3, 3, 6, 4, 0, 0, 2, 3, 0, null, 0),
            Segment(3, 0, 6, 4, 0, 0, 2, 3, 0, null, 0),
            Segment(0, 0, 6, 4, 0, 0, 2, 3, 0, null, 0));
        ShouldBeEmptyBytes(wall);
        wall.BuildItemDefinitions.Should().Equal(
            Def(0xD5F0F921, 0xC02B, 4), Def(0x84C23219, 0x1DEC, 3), Def(0x2FAE983E, 0x6BAA, 2), Def(0xD5F0F921, 0x99AE, 6));

        room.Keys.Should().HaveCount(9);
        room.Keys[0].Should().Be(new ResourceKey(0, 0, 0));
        room.Keys[1].Should().Be(new ResourceKey(0xD5F0F921, 0, 0x99AE));
        room.Keys[2].Should().Be(new ResourceKey(0x319E4F1D, 0, 0x81E5));
        room.Keys[8].Should().Be(new ResourceKey(0xB4F762C9, 0, 0x6F67));

        room.Floor1.Points.Should().HaveCount(36);
        room.Floor1.Points[0].Should().Be(new MagalogFloorPoint(1, 0, 4, 1, 0));
        room.Floor1.Points[^1].Should().Be(new MagalogFloorPoint(1, 0, 8, 1, 0));
        room.Floor1.FloorKey.Should().Be(EmptyFloorKey);
        room.Floor1.FloorItemDefinitions.Should().Equal(Def(0xB4F762C9, 0x6F67, 1));
        room.Floor2.Points.Should().HaveCount(36);
        room.Floor2.Points[0].Should().Be(new MagalogFloorPoint(0, 2, 264, 1, 0));
        room.Floor2.Points[^1].Should().Be(new MagalogFloorPoint(2, 0, 258, 1, 0));
        room.Floor2.FloorItemDefinitions.Should().Equal(Def(0xB4F762C9, 0xBFC3, 1));
        room.Floor3.Points.Should().HaveCount(36);
        room.Floor3.FloorItemDefinitions.Should().Equal(new MagalogItemDefinition(new ResourceKey(0, 0, 0), 1, 1));
        // Floor4 and Ceiling exist from version 15; the export shows them empty.
        room.Floor4.Should().BeNull();
        room.Ceiling.Should().BeNull();
        magalog.Data.ToArray().Should().Equal(RealV8);
    }

    [Fact]
    public void Parse_RealVersion9Wall31_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, MagalogRealResources.RealV9Wall31);

        magalog.Version.Should().Be(9u);
        magalog.ItemType.Should().BeNull();
        magalog.RugObjectIdList.Should().BeEmpty();
        magalog.ObjectFallbacks.Should().BeEmpty();
        var room = magalog.RoomData!;
        var wall = room.Walls.Should().ContainSingle().Subject;
        wall.Version.Should().Be((ushort)31);
        wall.BlockId.Should().Be((ushort)1);
        wall.Unknown3.Should().Be((byte)1);
        wall.Unknown4.Should().Be((byte)1);
        wall.Unknown5.Should().Be(0.0810394287f);
        wall.Unknown6.Should().Be((byte)0);
        wall.Unknown7.Should().BeNull();
        wall.WallSegments.Should().Equal(
            Segment(2, 3, 1, 4, 0, 0, 2, 3, 0, 0, 0x48),
            Segment(2, 0, 1, 4, 0, 0, 2, 3, 0, 0, 0x48),
            Segment(0, 0, 1, 4, 0, 0, 2, 3, 0, 0, 0x48),
            Segment(0, 3, 1, 4, 0, 0, 2, 3, 0, 0, 0x48));
        ShouldBeEmptyBytes(wall);
        wall.BuildItemDefinitions.Should().Equal(
            Def(0xD5F0F921, 0xC02B, 4), Def(0x84C23219, 0x1DEC, 3), Def(0xD5F0F921, 0x9977, 1), Def(0x2FAE983E, 0x496E, 2));
        room.Keys.Should().HaveCount(9);
        room.Keys[^1].Should().Be(new ResourceKey(0xB4F762C9, 0, 0x2949));
        room.Floor1.Points.Should().HaveCount(24);
        room.Floor1.Points[0].Should().Be(new MagalogFloorPoint(0, 2, 4, 1, 0));
        room.Floor1.FloorItemDefinitions.Should().Equal(Def(0xB4F762C9, 0x2949, 1));
        room.Floor2.Points[0].Should().Be(new MagalogFloorPoint(1, 1, 260, 1, 0));
        room.Floor4.Should().BeNull();
        room.Ceiling.Should().BeNull();
    }

    [Fact]
    public void Parse_RealVersion10Wall32_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, MagalogRealResources.RealV10Wall32);

        magalog.Version.Should().Be(10u);
        magalog.ObjectFallbacks.Should().BeEmpty();
        var room = magalog.RoomData!;
        var wall = room.Walls.Should().ContainSingle().Subject;
        wall.Version.Should().Be((ushort)32);
        wall.Unknown5.Should().Be(0.0810394287f);
        wall.Unknown6.Should().Be((byte)0);
        wall.Unknown7.Should().BeNull();
        // Wall version 32 has no PlatformTrim: the record is one uint32 shorter than in version 31.
        wall.WallSegments.Should().Equal(
            Segment(2, 3, 1, 4, 0, 0, 2, 3, 0, null, 0x48),
            Segment(2, 0, 1, 4, 0, 0, 2, 3, 0, null, 0x48),
            Segment(0, 0, 1, 4, 0, 0, 2, 3, 0, null, 0x48),
            Segment(0, 3, 1, 4, 0, 0, 2, 3, 0, null, 0x48));
        wall.BuildItemDefinitions.Should().HaveCount(4);
        room.Keys.Should().HaveCount(9);
        room.Floor3.Points.Should().HaveCount(24);
        room.Floor3.FloorKey.Should().Be(EmptyFloorKey);
    }

    [Fact]
    public void Parse_RealVersion14Wall33_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, MagalogRealResources.RealV14Wall33);

        magalog.Version.Should().Be(14u);
        magalog.ItemType.Should().Be(MagalogItemType.Room);
        magalog.Unknown1.Should().Be(3f);
        magalog.RugObjectIdList.Should().Equal(0x09CF0A6C08D604E6ul);
        magalog.ObjectFallbacks.Should().Equal(
            new ObjectFallback(0xA5B1, 0xA5B1),
            new ObjectFallback(0x3A458, 0x3BC0),
            new ObjectFallback(0x3A611, 0xA526),
            new ObjectFallback(0x5524, 0x5522),
            new ObjectFallback(0x3A550, 0x966B),
            new ObjectFallback(0x3A526, 0xDBFE));
        var room = magalog.RoomData!;
        var wall = room.Walls.Should().ContainSingle().Subject;
        wall.Version.Should().Be((ushort)33);
        wall.Unknown5.Should().Be(0f);
        wall.Unknown6.Should().BeNull();
        wall.Unknown7.Should().BeNull();
        wall.WallSegments.Should().Equal(
            Segment(0, 3, 1, 2, 0, 0, 7, 5, 6, null, 0),
            Segment(2, 3, 1, 2, 0, 0, 7, 5, 6, null, 0),
            Segment(2, 0, 1, 0xB, 0, 0, 7, 5, 0, null, 0),
            Segment(0, 0, 8, 0xB, 0, 0, 7, 5, 0, null, 0));
        wall.BuildItemDefinitions.Should().Equal(
            Def(0xD5F0F921, 0x3844B, 8), Def(0x84C23219, 0x1DEC, 5), Def(0xD5F0F921, 0x6FD1, 1),
            Def(0x2FAE983E, 0x496E, 7), Def(0xD5F0F921, 0x3B4B, 0xB), Def(0xFE33068E, 0x180FF, 6),
            Def(0xD5F0F921, 0xC02B, 2));
        room.Keys.Should().HaveCount(12);
        room.Keys[1].Should().Be(new ResourceKey(0xD5F0F921, 0, 0x3844B));
        room.Floor1.FloorItemDefinitions.Should().Equal(Def(0xB4F762C9, 0x37F8, 1));
        room.Floor2.Points[0].Should().Be(new MagalogFloorPoint(1, 1, 260, 1, 2));
        room.Floor4.Should().BeNull();
    }

    [Fact]
    public void Parse_RealVersion14Wall35_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, MagalogRealResources.RealV14Wall35);

        magalog.Version.Should().Be(14u);
        magalog.Unknown1.Should().Be(3f);
        magalog.RugObjectIdList.Should().BeEmpty();
        magalog.ObjectFallbacks.Should().BeEmpty();
        var room = magalog.RoomData!;
        var wall = room.Walls.Should().ContainSingle().Subject;
        wall.Version.Should().Be((ushort)35);
        wall.Unknown2.Should().BeNull();
        wall.Unknown6.Should().BeNull();
        wall.Unknown7.Should().Be(0f);
        wall.WallSegments.Should().Equal(
            Segment(2, 0, 3, 3, 0, 0, 4, 5, 1, 2, 0),
            Segment(0, 0, 3, 3, 0, 0, 4, 5, 1, 2, 0),
            Segment(0, 2, 3, 3, 0, 0, 4, 5, 1, 2, 0),
            Segment(2, 2, 3, 3, 0, 0, 4, 5, 1, 2, 0));
        ShouldBeEmptyBytes(wall);
        wall.BuildItemDefinitions.Should().Equal(
            Def(0xD5F0F921, 0xC02B, 3), Def(0x84C23219, 0x1DEC, 5), Def(0x99C07284, 0x3FBFB, 2),
            Def(0x2FAE983E, 0x6BAA, 4), Def(0xFE33068E, 0x180FF, 1));
        room.Keys.Should().Equal(new ResourceKey(0, 0, 0));
        room.Floor1.Points.Should().HaveCount(16);
        room.Floor1.Points[0].Should().Be(new MagalogFloorPoint(0, 0, 1, 1, 0));
        room.Floor1.Points[^1].Should().Be(new MagalogFloorPoint(1, 1, 8, 1, 0));
        room.Floor4.Should().BeNull();
        room.Ceiling.Should().BeNull();
    }

    [Fact]
    public void Parse_RealVersion15Wall36_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, MagalogRealResources.RealV15Wall36);

        magalog.Version.Should().Be(15u);
        magalog.ItemType.Should().Be(MagalogItemType.Room);
        magalog.Unknown1.Should().Be(3f);
        var room = magalog.RoomData!;
        var wall = room.Walls.Should().ContainSingle().Subject;
        wall.Version.Should().Be((ushort)36);
        wall.BlockId.Should().Be((ushort)1);
        wall.Unknown2.Should().Be((ushort)0);
        wall.Unknown3.Should().Be((byte)1);
        wall.Unknown4.Should().Be((byte)1);
        wall.Unknown7.Should().Be(0f);
        wall.WallSegments.Should().Equal(
            Segment(2, 0, 3, 3, 0, 0, 4, 5, 1, 2, 0),
            Segment(0, 0, 3, 3, 0, 0, 4, 5, 1, 2, 0),
            Segment(0, 2, 3, 3, 0, 0, 4, 5, 1, 2, 0),
            Segment(2, 2, 3, 3, 0, 0, 4, 5, 1, 2, 0));
        wall.BuildItemDefinitions.Should().HaveCount(5);
        // Version 15 adds Floor4 and Ceiling.
        room.Floor4!.Points.Should().HaveCount(16);
        room.Floor4.Points[0].Should().Be(new MagalogFloorPoint(0, 0, 257, 1, 0));
        room.Floor4.FloorKey.Should().Be(EmptyFloorKey);
        room.Floor4.FloorItemDefinitions.Should().Equal(Def(0xB4F762C9, 0x1C74, 1));
        room.Ceiling!.Points.Should().HaveCount(16);
        room.Ceiling.Points[0].Should().Be(new MagalogFloorPoint(0, 0, 1, 1, 0));
        room.Ceiling.Points[^1].Should().Be(new MagalogFloorPoint(1, 1, 8, 1, 0));
        room.Ceiling.FloorItemDefinitions.Should().Equal(Def(0xB4F762C9, 0x1C74, 1));
    }

    [Fact]
    public void Parse_RealVersion13ObjectSet_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, MagalogRealResources.RealV13ObjectSet);

        magalog.Version.Should().Be(13u);
        magalog.ItemType.Should().Be(MagalogItemType.ObjectSet);
        magalog.Unknown1.Should().BeNull();
        magalog.RoomData.Should().BeNull();
        magalog.RugObjectIdList.Should().Equal(0x0000800100005E05ul);
        magalog.ObjectFallbacks.Should().Equal(
            new ObjectFallback(0xBBDD, 0x5011),
            new ObjectFallback(0xBA0F, 0x3BC0),
            new ObjectFallback(0xBBC8, 0x4FFF),
            new ObjectFallback(0xBBB3, 0x6C6A),
            new ObjectFallback(0xBBBF, 0x4FF7),
            new ObjectFallback(0xBFDA, 0xA5B1));
    }

    [Fact]
    public void Parse_RealVersion14ObjectSetMinimal_ReadsHeaderAndEmptyLists()
    {
        var magalog = new MagalogResource(Key, RealV14);

        magalog.Version.Should().Be(14u);
        magalog.ItemType.Should().Be(MagalogItemType.ObjectSet);
        magalog.Unknown1.Should().Be(3f);
        magalog.ResourceKeys.Should().BeEmpty();
        magalog.LotId.Should().Be(0u);
        magalog.LotObjects.Should().BeEmpty();
        magalog.RugObjectIdList.Should().BeEmpty();
        magalog.RoomData.Should().BeNull();
        magalog.ObjectFallbacks.Should().BeEmpty();
        magalog.Data.ToArray().Should().Equal(RealV14);
    }

    [Fact]
    public void Parse_RealVersion13_ReadsLinksAndObjects()
    {
        var magalog = new MagalogResource(Key, RealV13);

        magalog.Version.Should().Be(13u);
        magalog.ItemType.Should().Be(MagalogItemType.ObjectSet);
        magalog.Unknown1.Should().BeNull();
        magalog.ResourceKeys.Should().HaveCount(2);
        magalog.ResourceKeys[0].ResourceType.Should().Be(0x319E4F1Du);
        magalog.ResourceKeys[0].ResourceGroup.Should().Be(0u);
        magalog.ResourceKeys[0].Instance.Should().Be(151493ul);
        magalog.LotObjects.Should().HaveCount(2);
        magalog.LotObjects[0].QuatPos.Translation.Should().Be(new MagalogVector3(2f, 1f, 2f));
        magalog.LotObjects[0].QuatPos.Orientation.Should().Be(new MagalogQuaternion(0f, BitConverter.UInt32BitsToSingle(0x3F7FFFFE), 0f, 0f));
        magalog.LotObjects[0].ObjectDefGuid64.Should().Be(151928ul);
        magalog.LotObjects[0].Scale.Should().Be(1f);
        magalog.LotObjects[0].LightDimmerValue.Should().Be(1f);
        magalog.LotObjects[1].ObjectDefGuid64.Should().Be(151493ul);
        magalog.RugObjectIdList.Should().BeEmpty();
        magalog.RoomData.Should().BeNull();
        magalog.ObjectFallbacks.Should().BeEmpty();
        magalog.Data.ToArray().Should().Equal(RealV13);
    }

    [Fact]
    public void Parse_RealVersion11ObjectSet_ReadsBeforeOrderAndFallbacks()
    {
        var magalog = new MagalogResource(Key, RealV11);

        magalog.Version.Should().Be(11u);
        magalog.ItemType.Should().Be(MagalogItemType.ObjectSet);
        magalog.Unknown1.Should().BeNull();
        magalog.ResourceKeys.Should().BeEmpty();
        magalog.LotObjects.Should().HaveCount(3);
        magalog.LotObjects[0].ParentId.Should().Be(0ul);
        magalog.LotObjects[1].ParentId.Should().Be(magalog.LotObjects[0].Id);
        magalog.LotObjects[2].ParentId.Should().Be(magalog.LotObjects[0].Id);
        magalog.RugObjectIdList.Should().BeEmpty();
        magalog.RoomData.Should().BeNull();
        magalog.ObjectFallbacks.Should().BeEmpty();
        magalog.Data.ToArray().Should().Equal(RealV11);
    }

    // ------------------------------------------------------------------
    // Layouts built from the survey
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(8u, (ushort)29)]
    [InlineData(9u, (ushort)31)]
    [InlineData(10u, (ushort)32)]
    [InlineData(11u, (ushort)32)]
    [InlineData(13u, (ushort)33)]
    [InlineData(14u, (ushort)35)]
    [InlineData(15u, (ushort)35)]
    [InlineData(15u, (ushort)36)]
    public void Parse_RoomData_EveryWallVersion(uint version, ushort wallVersion)
    {
        var data = Build(version, tail: Tail(version, 0, Room(version, wallVersion)));
        var magalog = new MagalogResource(Key, data);

        magalog.ItemType.Should().Be(version >= 11 ? MagalogItemType.Room : null);
        magalog.ResourceKeys.Should().Equal(new ResourceKey(0x319E4F1D, 0, 25063), new ResourceKey(0xB4F762C9, 0, 5));
        magalog.LotObjects.Should().HaveCount(2);
        magalog.RugObjectIdList.Should().Equal(version >= 13 ? DefaultRugs : []);
        magalog.ObjectFallbacks.Should().Equal(
            version >= 9 ? new[] { new ObjectFallback(0x188E4, 0xA627), new ObjectFallback(7, 8) } : []);

        var room = magalog.RoomData!;
        var wall = room.Walls.Should().ContainSingle().Subject;
        bool platformTrim = wallVersion is 31 or 35 or 36;
        wall.Version.Should().Be(wallVersion);
        wall.BlockId.Should().Be((ushort)7);
        wall.Unknown2.Should().Be(wallVersion == 36 ? (ushort)0 : null);
        wall.Unknown3.Should().Be((byte)1);
        wall.Unknown4.Should().Be((byte)1);
        wall.Unknown5.Should().Be(0.5f);
        wall.Unknown6.Should().Be(wallVersion is 31 or 32 ? (byte)0 : null);
        wall.Unknown7.Should().Be(wallVersion is 35 or 36 ? 0f : null);
        wall.WallSegments.Should().Equal(
            new MagalogWallSegment(3, 0, 1, 11, 2, 3, 4, 5, 0, 6, 7, platformTrim ? 8u : null, 9, 10),
            new MagalogWallSegment(3, 4, 1, 12, 2, 3, 4, 5, 0, 6, 7, platformTrim ? 8u : null, 9, 10));
        ShouldBeEmptyBytes(wall);
        wall.BuildItemDefinitions.Should().Equal(Def(0xD5F0F921, 0xC02B, 2));
        room.Keys.Should().Equal(new ResourceKey(0, 0, 0), new ResourceKey(0x319E4F1D, 0, 0x81E5));
        var floor = new[] { room.Floor1, room.Floor2, room.Floor3 };
        foreach (var f in floor)
        {
            f.Points.Should().Equal(new MagalogFloorPoint(1, 2, 260, 1, 3));
            f.FloorKey.Should().Be(EmptyFloorKey);
            f.FloorItemDefinitions.Should().Equal(Def(0xB4F762C9, 0xBFC3, 1));
        }

        (room.Floor4 is not null).Should().Be(version >= 15);
        (room.Ceiling is not null).Should().Be(version >= 15);
        magalog.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_SeveralWallsAndEmptyLists_AreRead()
    {
        byte[] floor = [.. U32(0), .. U64(0), .. U32(0), .. U32(0), .. U32(0)];
        byte[] room =
        [
            .. U32(2), .. Wall(32, definitions: 0).Take(Wall(32, definitions: 0).Length - 24), .. Wall(32),
            .. U32(0), .. floor, .. floor, .. floor,
        ];
        var magalog = new MagalogResource(Key, Build(11, tail: Tail(11, 0, room)));

        magalog.RoomData!.Walls.Should().HaveCount(2);
        magalog.RoomData.Walls[0].BuildItemDefinitions.Should().BeEmpty();
        magalog.RoomData.Walls[1].BuildItemDefinitions.Should().HaveCount(1);
        magalog.RoomData.Keys.Should().BeEmpty();
        magalog.RoomData.Floor1.Points.Should().BeEmpty();
        magalog.RoomData.Floor1.FloorKey.Should().Be(new ResourceKey(0, 0, 0));
        magalog.RoomData.Floor3.FloorItemDefinitions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(13u)]
    [InlineData(14u)]
    [InlineData(15u)]
    public void Parse_ObjectSet_HasNoRoomData(uint version)
    {
        var magalog = new MagalogResource(Key, Build(version, 2));

        magalog.ItemType.Should().Be(MagalogItemType.ObjectSet);
        magalog.RoomData.Should().BeNull();
        magalog.RugObjectIdList.Should().Equal(version >= 13 ? DefaultRugs : []);
        magalog.ObjectFallbacks.Should().Equal(new ObjectFallback(0x188E4, 0xA627), new ObjectFallback(7, 8));
    }

    [Theory]
    [InlineData(14u, 3f)]
    [InlineData(15u, 5f)]
    public void Parse_Versions14And15_ReadTheFloat(uint version, float f)
    {
        new MagalogResource(Key, Build(version, 0, f)).Unknown1.Should().Be(f);
        new MagalogResource(Key, Build(version, 2, f)).Unknown1.Should().Be(f);
    }

    [Fact]
    public void Parse_ObjectFields_AreMapped()
    {
        var magalog = new MagalogResource(Key, Build(15, 2));
        var first = magalog.LotObjects[0];
        var second = magalog.LotObjects[1];

        first.Id.Should().Be(100ul);
        first.QuatPos.Translation.Should().Be(new MagalogVector3(2.043f, 0.8f, 2.5f));
        first.QuatPos.Orientation.Should().Be(new MagalogQuaternion(0f, 1f, 0f, 0f));
        first.Level.Should().Be(0);
        first.ParentId.Should().Be(0ul);
        first.SlotHash.Should().Be(0u);
        first.ObjectStateIdx.Should().Be(5u);
        first.ParentType.Should().Be(1u);
        first.ParentLocation.Should().Be(77ul);
        first.LightColor.Should().BeNull();
        first.Scale.Should().Be(1.5f);
        first.LightDimmerValue.Should().Be(1f);
        first.ObjectDefGuid64.Should().Be(25063ul);
        first.GeoStateId.Should().Be(9u);
        first.BuildbuyUseFlags.Should().BeNull();

        second.Id.Should().Be(101ul);
        second.ParentId.Should().Be(100ul);
        second.SlotHash.Should().Be(1968627899u);
        second.LightColor.Should().Be(new MagalogVector3(0.88f, 0.88f, 0.88f));
        second.BuildbuyUseFlags.Should().Be(4u);
        second.ObjectDefGuid64.Should().Be(26000ul);
    }

    [Fact]
    public void Parse_LargeIdsAndEmptyObjectMessage_UseDefaults()
    {
        // A runtime-sized object id (bit 47 set) and an object message with no fields at all.
        var b = MessageB(Object(1149265946644119587, 0, 0, 1), MessageField(2, []));
        var magalog = new MagalogResource(Key, Build(15, 0, b: b));

        magalog.LotObjects[0].Id.Should().Be(1149265946644119587ul);
        var empty = magalog.LotObjects[1];
        empty.Multicolor.Should().BeEmpty();
        empty.Should().Be(new MagalogLotObject(
            0, default, 0, 0, 0, 0, 0, 0, 0, 0, null, 0f, 0f, 0, 0, 0, null, null, null, null, null, null, []));
    }

    [Fact]
    public void LotObject_TwoParsesOfTheSameBytes_AreEqual()
    {
        // Attributes (bytes) and Multicolor (a list) compare by content, so record equality still means equal values.
        var obj = ObjectOf(VarintField(1, 9), MessageField(21, [1, 2, 3]), MessageField(24, Vec3(1f, 2f, 3f)));
        var data = Build(14, 2, b: MessageB(obj));

        var a = new MagalogResource(Key, data).LotObjects[0];
        var b = new MagalogResource(Key, data).LotObjects[0];

        a.Should().Be(b);
        a.GetHashCode().Should().Be(b.GetHashCode());
        a.Should().NotBe(a with { Attributes = new byte[] { 1, 2, 4 } });
        a.Should().NotBe(a with { Attributes = null });
        a.Should().NotBe(a with { Multicolor = [] });
        a.Should().NotBe(a with { Level = 1 });
    }

    [Fact]
    public void Parse_UnknownProtobufField_IsIgnored()
    {
        var a = MessageA((0x319E4F1D, 1)).Concat(VarintField(9, 3)).ToArray();
        var magalog = new MagalogResource(Key, Build(15, 0, a: a));

        magalog.ResourceKeys.Should().HaveCount(1);
        magalog.Data.ToArray().Should().Equal(Build(15, 0, a: a));
    }

    [Fact]
    public void Parse_EmptyMessageA_IsAnEmptyList()
    {
        var magalog = new MagalogResource(Key, Build(14, 2, a: []));

        magalog.ResourceKeys.Should().BeEmpty();
        magalog.LotObjects.Should().HaveCount(2);
    }

    [Fact]
    public void Parse_NoObjectsFieldOne_IsNull()
    {
        var magalog = new MagalogResource(Key, Build(14, 2, b: Object(1, 0, 0, 2)));

        magalog.LotId.Should().BeNull();
        magalog.LotObjects.Should().HaveCount(1);
    }

    // ------------------------------------------------------------------
    // Round trip and empty data
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(8u, 0u)]
    [InlineData(9u, 0u)]
    [InlineData(10u, 0u)]
    [InlineData(11u, 0u)]
    [InlineData(11u, 2u)]
    [InlineData(13u, 0u)]
    [InlineData(13u, 2u)]
    [InlineData(14u, 0u)]
    [InlineData(14u, 2u)]
    [InlineData(15u, 0u)]
    [InlineData(15u, 2u)]
    public void RoundTrip_IsByteIdentical(uint version, uint itemType)
    {
        var data = Build(version, itemType);

        new MagalogResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RoundTrip_RealResources_AreByteIdentical()
    {
        byte[][] all =
        [
            RealV8, RealV14, RealV13, RealV11, MagalogRealResources.RealV9Wall31, MagalogRealResources.RealV10Wall32,
            MagalogRealResources.RealV14Wall33, MagalogRealResources.RealV14Wall35, MagalogRealResources.RealV15Wall36,
            MagalogRealResources.RealV13ObjectSet,
        ];
        foreach (var data in all)
            new MagalogResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var magalog = new MagalogResource(Key, ReadOnlyMemory<byte>.Empty);

        magalog.IsEmpty.Should().BeTrue();
        magalog.Version.Should().Be(0u);
        magalog.ItemType.Should().BeNull();
        magalog.ResourceKeys.Should().BeEmpty();
        magalog.LotObjects.Should().BeEmpty();
        magalog.RoomData.Should().BeNull();
        magalog.ObjectFallbacks.Should().BeEmpty();
        magalog.Data.Length.Should().Be(0);
    }

    // ------------------------------------------------------------------
    // Refusals
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(0u)]
    [InlineData(7u)]
    [InlineData(12u)]
    [InlineData(16u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_UnknownVersion_IsRefused(uint version)
    {
        var data = Build(15, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void SupportedVersions_ListsExactlyTheGameVersions()
    {
        MagalogResource.SupportedVersions.Should().Equal(8u, 9u, 10u, 11u, 13u, 14u, 15u);
        MagalogResource.MaxSupportedVersion.Should().Be(15u);
        MagalogResource.SupportedWallVersions.Should().Equal((ushort)29, (ushort)31, (ushort)32, (ushort)33, (ushort)35, (ushort)36);
        MagalogResource.MaxSupportedWallVersion.Should().Be((ushort)36);
    }

    [Theory]
    [InlineData((ushort)0)]
    [InlineData((ushort)28)]
    [InlineData((ushort)30)]
    [InlineData((ushort)34)]
    [InlineData((ushort)37)]
    public void Parse_UnknownWallVersion_IsRefused(ushort wallVersion)
    {
        // The wall is built as version 32, then its version word is changed.
        var wall = Wall(32);
        BinaryPrimitives.WriteUInt16LittleEndian(wall, wallVersion);

        var act = () => new MagalogResource(Key, Build(11, tail: Tail(11, 0, Room(11, 32, wall: wall))));

        act.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*wall*");
    }

    [Theory]
    [InlineData(8u, 0u)]
    [InlineData(9u, 0u)]
    [InlineData(10u, 0u)]
    [InlineData(11u, 0u)]
    [InlineData(11u, 2u)]
    [InlineData(13u, 0u)]
    [InlineData(13u, 2u)]
    [InlineData(14u, 0u)]
    [InlineData(15u, 0u)]
    [InlineData(15u, 2u)]
    public void Parse_EveryTruncation_IsRefused(uint version, uint itemType)
    {
        var data = Build(version, itemType);

        for (int length = 1; length < data.Length; length++)
        {
            var act = () => new MagalogResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"a length of {length} of {data.Length} is truncated");
        }
    }

    [Theory]
    [InlineData(8u, 0u)]
    [InlineData(9u, 0u)]
    [InlineData(11u, 2u)]
    [InlineData(15u, 0u)]
    public void Parse_BytesAfterTheEnd_AreRefused(uint version, uint itemType)
    {
        byte[] data = [.. Build(version, itemType), 0];

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*unexpected bytes*");
    }

    [Theory]
    [InlineData((ushort)0)]
    [InlineData((ushort)2)]
    public void Parse_SegmentListCountOtherThanOne_IsRefused(ushort lists)
    {
        var act = () => new MagalogResource(Key, Build(14, tail: Tail(14, 0, Room(14, 35, wall: Wall(35, lists: lists)))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*segment lists*");
    }

    [Fact]
    public void Parse_WallCountLargerThanData_IsRefused()
    {
        var room = Room(13, 33);
        BinaryPrimitives.WriteUInt32LittleEndian(room, 1000);

        var act = () => new MagalogResource(Key, Build(13, tail: Tail(13, 0, room)));

        act.Should().Throw<ResourceFormatException>().WithMessage("*walls*");
    }

    [Fact]
    public void Parse_SegmentCountLargerThanData_IsRefused()
    {
        var act = () => new MagalogResource(Key, Build(13, tail: Tail(13, 0, Room(13, 33, wall: Wall(33, segments: 0xFFFF)))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*wall segments*");
    }

    [Fact]
    public void Parse_BuildItemDefinitionCountLargerThanData_IsRefused()
    {
        var act = () => new MagalogResource(Key, Build(13, tail: Tail(13, 0, Room(13, 33, wall: Wall(33, definitions: 0xFFFFFFFF)))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*build item definitions*");
    }

    [Fact]
    public void Parse_RoomKeyCountLargerThanData_IsRefused()
    {
        var act = () => new MagalogResource(Key, Build(15, tail: Tail(15, 0, Room(15, 36, keys: 0x10000000))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*room keys*");
    }

    [Fact]
    public void Parse_FloorPointCountLargerThanData_IsRefused()
    {
        var act = () => new MagalogResource(Key, Build(15, tail: Tail(15, 0, Room(15, 36, floor: Floor(points: 5000)))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*floor points*");
    }

    [Fact]
    public void Parse_FloorItemDefinitionCountLargerThanData_IsRefused()
    {
        var act = () => new MagalogResource(Key, Build(15, tail: Tail(15, 0, Room(15, 36, floor: Floor(definitions: 1000)))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*floor item definitions*");
    }

    [Fact]
    public void Parse_MoreFloorPointsThanTheLimit_IsRefused()
    {
        // 65,536 points fit in the data, but the count is over the limit.
        byte[] point = [1, 2, .. U16(1), .. U32(1), 0];
        byte[] floor =
        [
            .. U32(MagalogResource.MaxCount + 1), .. Enumerable.Repeat(point, MagalogResource.MaxCount + 1).SelectMany(p => p),
            .. U64(0), .. U32(0), .. U32(0), .. U32(0),
        ];

        var act = () => new MagalogResource(Key, Build(13, tail: Tail(13, 0, Room(13, 33, floor: floor))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*floor points*limit*");
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_RugCountLargerThanData_IsRefused(uint count)
    {
        var data = Build(13, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(TailOffset(13) + 4), count);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*rug object ids*");
    }

    [Fact]
    public void Parse_MoreRugIdsThanTheLimit_IsRefused()
    {
        var ids = new ulong[MagalogResource.MaxCount + 1];
        byte[] tail = [.. RugList(ids), .. Fallbacks(), .. U32(0)];

        var act = () => new MagalogResource(Key, Build(13, 2, tail: tail));

        act.Should().Throw<ResourceFormatException>().WithMessage("*rug object ids*limit*");
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_FallbackCountLargerThanData_IsRefused(uint count)
    {
        var data = Build(11, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(TailOffset(11) + 4), count);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*object fallbacks*");
    }

    [Fact]
    public void Parse_MoreFallbacksThanTheLimit_IsRefused()
    {
        var pairs = new (ulong, ulong)[MagalogResource.MaxCount + 1];

        var act = () => new MagalogResource(Key, Build(11, 2, tail: [.. Fallbacks(pairs), .. U32(0)]));

        act.Should().Throw<ResourceFormatException>().WithMessage("*object fallbacks*limit*");
    }

    [Fact]
    public void Parse_RugListWordNotOne_IsRefused()
    {
        var data = Build(13, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(TailOffset(13)), 2);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*rug object id list*expected 1*");
    }

    [Fact]
    public void Parse_FallbackListWordNotOne_IsRefused()
    {
        var data = Build(11, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(TailOffset(11)), 5);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*object fallback list*expected 1*");
    }

    [Theory]
    [InlineData(10u, 0u)]
    [InlineData(14u, 2u)]
    public void Parse_EndWordNotZero_IsRefused(uint version, uint itemType)
    {
        var data = Build(version, itemType);
        data[^4] = 1;

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*end of the resource*expected 0*");
    }

    [Fact]
    public void Parse_ObjectSetWithRoomData_IsRefused()
    {
        // ItemType 2 says there is no room data, so the room bytes are left over.
        var act = () => new MagalogResource(Key, Build(15, 2, tail: Tail(15, 0)));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(8u)]
    [InlineData(11u)]
    [InlineData(13u)]
    [InlineData(15u)]
    public void Parse_LengthOfFirstMessagePastTheEnd_IsRefused(uint version)
    {
        var data = Build(version, 0);
        // The first length: right after the version, or after the version and ItemType for version 11.
        int offset = version == 11 ? 8 : 4;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), (uint)data.Length);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*declared*");
    }

    [Fact]
    public void Parse_LengthOfSecondMessagePastTheEnd_IsRefused()
    {
        var data = Build(15, 0);
        // Version 15: version, LP(A), ItemType, f, LP(B): the second length is at 4 + 4 + A + 4 + 4.
        int offset = 4 + 4 + DefaultA.Length + 8;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), 0xFFFFFFFF);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*declared*");
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_ItemTypeOtherThan0Or2_IsRefused(uint itemType)
    {
        var data = Build(13, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4 + 4 + DefaultA.Length), itemType);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*ItemType*");
    }

    [Fact]
    public void Parse_MoreThanMaxCountLinks_IsRefused()
    {
        var links = Enumerable.Range(0, MagalogResource.MaxCount + 1).Select(i => ((uint)1, (ulong)i)).ToArray();

        var act = () => new MagalogResource(Key, Build(15, 0, a: MessageA(links)));

        act.Should().Throw<ResourceFormatException>().WithMessage("*links*limit*");
    }

    [Fact]
    public void Parse_DataOverMaxResourceSize_IsRefused()
    {
        var data = new byte[MagalogResource.MaxResourceSize + 1];
        data[0] = 8;

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*limit*");
    }

    [Fact]
    public void Parse_LinkWithWrongWireType_IsRefused()
    {
        // Field 1 of message A must be a message; a varint is refused.
        var act = () => new MagalogResource(Key, Build(14, 2, a: VarintField(1, 5)));

        act.Should().Throw<ResourceFormatException>().WithMessage("*LengthDelimited*");
    }

    [Fact]
    public void Parse_LinkTypeTooLargeFor32Bits_KeepsTheLow32Bits()
    {
        var link = MessageField(1, VarintField(1, 0x1_0000_0005));

        new MagalogResource(Key, Build(14, 2, a: link)).ResourceKeys[0].ResourceType.Should().Be(5u);
    }

    private static byte[] Fixed64Field(int number, ulong value) =>
        [.. Varint((ulong)((number << 3) | 1)), .. U64(value)];

    private static byte[] ObjectOf(params byte[][] fields) => MessageField(2, [.. fields.SelectMany(f => f)]);

    [Fact]
    public void Parse_NegativeLevel_ReadsTheInt32AndRoundTrips()
    {
        // level is int32 in LotTemplate.proto: -1 is a sign-extended 10-byte varint.
        var obj = ObjectOf(VarintField(1, 5), VarintField(5, ulong.MaxValue));
        var data = Build(14, 2, b: MessageB(obj));

        var magalog = new MagalogResource(Key, data);

        magalog.LotObjects[0].Level.Should().Be(-1);
        magalog.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_LevelAs5ByteVarint_TruncatesToInt32()
    {
        // 0xFFFFFFFE as a 5-byte varint is -2 once truncated to the low 32 bits, as the protobuf specification says.
        var obj = ObjectOf(VarintField(5, 0xFFFFFFFEul));

        new MagalogResource(Key, Build(14, 2, b: MessageB(obj))).LotObjects[0].Level.Should().Be(-2);
    }

    [Fact]
    public void Parse_LotIdAbove32Bits_KeepsTheLow32Bits()
    {
        // lot_id is a uint32: a protobuf parser keeps the low 32 bits of a wider varint.
        var data = Build(14, 2, b: VarintField(1, 0x1_0000_0005));

        var magalog = new MagalogResource(Key, data);

        magalog.LotId.Should().Be(5u);
        magalog.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_LotIdOf32Bits_IsAccepted()
    {
        var b = VarintField(1, uint.MaxValue);

        new MagalogResource(Key, Build(14, 2, b: b)).LotId.Should().Be(uint.MaxValue);
    }

    [Fact]
    public void Parse_ObjectFieldsFrom17To24_AreRead()
    {
        var key = MessageField(17, [.. VarintField(1, 0x319E4F1D), .. VarintField(2, 0x80), .. VarintField(3, 0x1122334455667788)]);
        var obj = ObjectOf(
            VarintField(1, 9),
            key,
            Fixed64Field(20, 0x0102030405060708),
            MessageField(21, [1, 2, 3]),
            VarintField(22, 7),
            VarintField(23, 0xFFFFFFFF),
            MessageField(24, Vec3(1f, 2f, 3f)),
            MessageField(24, Vec3(4f, 5f, 6f)));
        var data = Build(14, 2, b: MessageB(obj));

        var o = new MagalogResource(Key, data).LotObjects[0];

        o.ModelOverrideKey.Should().Be(new ResourceKey(0x319E4F1D, 0x80, 0x1122334455667788));
        o.TextureId.Should().Be(0x0102030405060708ul);
        o.Attributes!.Value.ToArray().Should().Equal(1, 2, 3);
        o.MaterialVariant.Should().Be(7u);
        o.TextureEffect.Should().Be(0xFFFFFFFFu);
        o.Multicolor.Should().Equal(new MagalogVector3(1f, 2f, 3f), new MagalogVector3(4f, 5f, 6f));
        new MagalogResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_ObjectFieldsFrom17To24_AreNullOrEmptyWhenAbsent()
    {
        var o = new MagalogResource(Key, Build(14, 2, b: MessageB(ObjectOf(VarintField(1, 1))))).LotObjects[0];

        o.ModelOverrideKey.Should().BeNull();
        o.TextureId.Should().BeNull();
        o.Attributes.Should().BeNull();
        o.MaterialVariant.Should().BeNull();
        o.TextureEffect.Should().BeNull();
        o.Multicolor.Should().BeEmpty();
    }

    [Fact]
    public void Parse_EmptyAttributes_IsEmptyNotNull()
    {
        var o = new MagalogResource(Key, Build(14, 2, b: MessageB(ObjectOf(MessageField(21, []))))).LotObjects[0];

        o.Attributes.Should().NotBeNull();
        o.Attributes!.Value.Length.Should().Be(0);
    }

    [Fact]
    public void Parse_TextureIdWithWrongWireType_IsRefused()
    {
        var act = () => new MagalogResource(Key, Build(14, 2, b: MessageB(ObjectOf(VarintField(20, 1)))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*texture_id*Fixed64*");
    }

    [Fact]
    public void Parse_MaterialVariantAbove32Bits_KeepsTheLow32Bits()
    {
        new MagalogResource(Key, Build(14, 2, b: MessageB(ObjectOf(VarintField(22, 0x1_0000_0005)))))
            .LotObjects[0].MaterialVariant.Should().Be(5u);
    }

    [Fact]
    public void Parse_ModelOverrideKeyTypeAbove32Bits_KeepsTheLow32Bits()
    {
        var key = MessageField(17, VarintField(1, 0x1_0000_0005));

        new MagalogResource(Key, Build(14, 2, b: MessageB(ObjectOf(key))))
            .LotObjects[0].ModelOverrideKey!.Value.ResourceType.Should().Be(5u);
    }

    [Fact]
    public void Parse_MulticolorWithWrongWireType_IsRefused()
    {
        var act = () => new MagalogResource(Key, Build(14, 2, b: MessageB(ObjectOf(VarintField(24, 1)))));

        act.Should().Throw<ResourceFormatException>().WithMessage("*multicolor*LengthDelimited*");
    }

    [Fact]
    public void Parse_ObjectFieldWithWrongWireType_IsRefused()
    {
        // Field 15 (the definition) as fixed32 instead of varint.
        var obj = MessageField(2, Fixed32Field(15, 1f));

        var act = () => new MagalogResource(Key, Build(14, 2, b: obj));

        act.Should().Throw<ResourceFormatException>().WithMessage("*field 15*");
    }

    [Fact]
    public void Parse_TransformFloatWithWrongWireType_IsRefused()
    {
        var transform = MessageField(3, MessageField(1, VarintField(1, 1)));
        var obj = MessageField(2, transform);

        var act = () => new MagalogResource(Key, Build(14, 2, b: obj));

        act.Should().Throw<ResourceFormatException>().WithMessage("*Fixed32*");
    }

    [Fact]
    public void Parse_MalformedProtobufInMessageA_IsRefused()
    {
        // Tag 0x0A (field 1, length-delimited) with a length that runs past the message.
        var act = () => new MagalogResource(Key, Build(14, 2, a: [0x0A, 0x7F, 0x01]));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_MoreObjectsThanTheLimit_IsRefused()
    {
        byte[] empty = [0x12, 0x00];
        var b = new byte[(MagalogResource.MaxCount + 1) * 2];
        for (int i = 0; i < b.Length; i += 2)
            empty.CopyTo(b, i);

        var act = () => new MagalogResource(Key, Build(14, 0, b: b));

        act.Should().Throw<ResourceFormatException>().WithMessage("*limit*");
    }

    [Fact]
    public void Parse_ExactlyTheObjectLimit_IsAccepted()
    {
        byte[] empty = [0x12, 0x00];
        var b = new byte[MagalogResource.MaxCount * 2];
        for (int i = 0; i < b.Length; i += 2)
            empty.CopyTo(b, i);

        var magalog = new MagalogResource(Key, Build(14, 0, b: b));

        magalog.LotObjects.Should().HaveCount(MagalogResource.MaxCount);
    }

    // ------------------------------------------------------------------
    // Registration
    // ------------------------------------------------------------------

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        MagalogResource.TypeId.Should().Be(0xB91E18DB);
        registry.GetWrapperType(MagalogResource.TypeId).Should().Be<MagalogResourceFactory>();

        var resource = registry.CreateResource(Key, RealV13, alwaysDefault: false);

        resource.Should().BeOfType<MagalogResource>();
        resource.Data.ToArray().Should().Equal(RealV13);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new MagalogResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<MagalogResource>().Which.IsEmpty.Should().BeTrue();
    }
}
