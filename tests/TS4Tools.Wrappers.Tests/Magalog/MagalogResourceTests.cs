using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.Magalog;

/// <summary>
/// Tests for <see cref="MagalogResource"/> (0xB91E18DB).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt line 202 lists the type only as UNKN .bnry.
/// - The layout comes from a survey of all 2,840 game resources of the type (versions 8, 9, 10, 11, 13, 14 and 15);
///   see the remarks of <see cref="MagalogResource"/>. The builders below write that layout. The three byte arrays
///   named Real* are whole game resources: 090010B580B428F0 (EP13, version 14), 1AC7ADFDCC4E44EB (GP04, version 13)
///   and D9AE9E11D54C3A9E (EP02, version 11).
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

    private static byte[] Compact(params (ulong, ulong)[] pairs) =>
        [.. U32(1), .. U32((uint)pairs.Length), .. pairs.SelectMany(p => U64(p.Item1).Concat(U64(p.Item2))), .. U32(0)];

    private static byte[] IdList(params ulong[] ids) => [.. U32(1), .. U32((uint)ids.Length), .. ids.SelectMany(U64)];

    private static readonly byte[] Blob = [1, 0, 0, 0, 0x18, 9, 8, 7, 6, 5, 4, 3, 2, 1, 0xFF];

    private static readonly byte[] DefaultA = MessageA((0x319E4F1D, 25063), (0xB4F762C9, 5));

    private static readonly byte[] DefaultB = MessageB(Object(100, 0, 0, 25063), Object(101, 100, 1968627899, 26000, optional: true));

    /// <summary>A whole resource of <paramref name="version"/>; the tail is the compact form when <paramref name="k"/> is 2.</summary>
    private static byte[] Build(uint version, uint k, float f = 3f, byte[]? a = null, byte[]? b = null, byte[]? tail = null)
    {
        a ??= DefaultA;
        b ??= DefaultB;
        byte[] fBytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(fBytes, f);
        byte[] ids = IdList(0x414B9, 0x4FDF);
        byte[] compact = Compact((0x414B9, 0x4FDF), (7, 8));
        return version switch
        {
            <= 10 => [.. U32(version), .. Lp(b), .. Lp(a), .. (tail ?? Blob)],
            11 => [.. U32(version), .. U32(k), .. Lp(b), .. Lp(a), .. (tail ?? (k == 2 ? compact : Blob))],
            13 => [.. U32(version), .. Lp(a), .. U32(k), .. Lp(b), .. (tail ?? [.. ids, .. (k == 2 ? compact : Blob)])],
            _ => [.. U32(version), .. Lp(a), .. U32(k), .. fBytes, .. Lp(b), .. (tail ?? [.. ids, .. (k == 2 ? compact : Blob)])],
        };
    }

    // ------------------------------------------------------------------
    // Real game resources
    // ------------------------------------------------------------------

    [Fact]
    public void Parse_RealVersion8_MatchesTheSims4StudioExport()
    {
        var magalog = new MagalogResource(Key, RealV8);

        magalog.Version.Should().Be(8u);
        magalog.K.Should().BeNull();
        magalog.F.Should().BeNull();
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
        first.Level.Should().Be(0u);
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

        // RoomData is in the blob: 1 wall of version 29 (the export), which is not decoded.
        magalog.TailIds.Should().BeEmpty();
        magalog.HasCompactTail.Should().BeFalse();
        magalog.TailBlob.Length.Should().Be(1572);
        magalog.RoomWallCount.Should().Be(1u);
        magalog.FirstWallVersion.Should().Be((ushort)29);
        magalog.Data.ToArray().Should().Equal(RealV8);
    }

    [Fact]
    public void Parse_CompactTail_HasNoRoomWallCount()
    {
        var magalog = new MagalogResource(Key, RealV14);

        magalog.RoomWallCount.Should().BeNull();
        magalog.FirstWallVersion.Should().BeNull();
    }

    [Fact]
    public void Parse_RealVersion14Minimal_ReadsHeaderAndEmptyLists()
    {
        var magalog = new MagalogResource(Key, RealV14);

        magalog.Version.Should().Be(14u);
        magalog.K.Should().Be(2u);
        magalog.F.Should().Be(3f);
        magalog.ResourceKeys.Should().BeEmpty();
        magalog.LotId.Should().Be(0ul);
        magalog.LotObjects.Should().BeEmpty();
        magalog.TailIds.Should().BeEmpty();
        magalog.HasCompactTail.Should().BeTrue();
        magalog.TailPairs.Should().BeEmpty();
        magalog.TailBlob.Length.Should().Be(0);
        magalog.Data.ToArray().Should().Equal(RealV14);
    }

    [Fact]
    public void Parse_RealVersion13_ReadsLinksAndObjects()
    {
        var magalog = new MagalogResource(Key, RealV13);

        magalog.Version.Should().Be(13u);
        magalog.K.Should().Be(2u);
        magalog.F.Should().BeNull();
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
        magalog.TailIds.Should().BeEmpty();
        magalog.HasCompactTail.Should().BeTrue();
        magalog.TailPairs.Should().BeEmpty();
        magalog.Data.ToArray().Should().Equal(RealV13);
    }

    [Fact]
    public void Parse_RealVersion11Compact_ReadsBeforeOrderAndCompactTail()
    {
        var magalog = new MagalogResource(Key, RealV11);

        magalog.Version.Should().Be(11u);
        magalog.K.Should().Be(2u);
        magalog.F.Should().BeNull();
        magalog.ResourceKeys.Should().BeEmpty();
        magalog.LotObjects.Should().HaveCount(3);
        magalog.LotObjects[0].ParentId.Should().Be(0ul);
        magalog.LotObjects[1].ParentId.Should().Be(magalog.LotObjects[0].Id);
        magalog.LotObjects[2].ParentId.Should().Be(magalog.LotObjects[0].Id);
        magalog.TailIds.Should().BeEmpty();
        magalog.HasCompactTail.Should().BeTrue();
        magalog.TailPairs.Should().BeEmpty();
        magalog.Data.ToArray().Should().Equal(RealV11);
    }

    // ------------------------------------------------------------------
    // Layouts built from the survey
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(8u)]
    [InlineData(9u)]
    [InlineData(10u)]
    public void Parse_Versions8To10_BlobTailAndBeforeOrder(uint version)
    {
        var magalog = new MagalogResource(Key, Build(version, 0));

        magalog.Version.Should().Be(version);
        magalog.K.Should().BeNull();
        magalog.F.Should().BeNull();
        magalog.ResourceKeys.Should().Equal(new ResourceKey(0x319E4F1D, 0, 25063), new ResourceKey(0xB4F762C9, 0, 5));
        magalog.LotObjects.Should().HaveCount(2);
        magalog.TailIds.Should().BeEmpty();
        magalog.HasCompactTail.Should().BeFalse();
        magalog.TailPairs.Should().BeEmpty();
        magalog.TailBlob.ToArray().Should().Equal(Blob);
    }

    [Fact]
    public void Parse_Version11K0_BlobTail()
    {
        var magalog = new MagalogResource(Key, Build(11, 0));

        magalog.K.Should().Be(0u);
        magalog.ResourceKeys.Should().HaveCount(2);
        magalog.LotObjects.Should().HaveCount(2);
        magalog.HasCompactTail.Should().BeFalse();
        magalog.TailBlob.ToArray().Should().Equal(Blob);
    }

    [Fact]
    public void Parse_Version11K2_CompactTailWithoutIdList()
    {
        var magalog = new MagalogResource(Key, Build(11, 2));

        magalog.K.Should().Be(2u);
        magalog.HasCompactTail.Should().BeTrue();
        magalog.TailIds.Should().BeEmpty();
        magalog.TailPairs.Should().Equal(new MagalogTailPair(0x414B9, 0x4FDF), new MagalogTailPair(7, 8));
        magalog.TailBlob.Length.Should().Be(0);
    }

    [Fact]
    public void Parse_Version13K0_IdListThenBlob()
    {
        var magalog = new MagalogResource(Key, Build(13, 0));

        magalog.F.Should().BeNull();
        magalog.ResourceKeys.Should().HaveCount(2);
        magalog.LotObjects.Should().HaveCount(2);
        magalog.TailIds.Should().Equal(0x414B9ul, 0x4FDFul);
        magalog.HasCompactTail.Should().BeFalse();
        magalog.TailBlob.ToArray().Should().Equal(Blob);
    }

    [Fact]
    public void Parse_Version13K2_IdListThenCompactTail()
    {
        var magalog = new MagalogResource(Key, Build(13, 2));

        magalog.TailIds.Should().Equal(0x414B9ul, 0x4FDFul);
        magalog.HasCompactTail.Should().BeTrue();
        magalog.TailPairs.Should().Equal(new MagalogTailPair(0x414B9, 0x4FDF), new MagalogTailPair(7, 8));
        magalog.TailBlob.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(14u, 3f, 0u)]
    [InlineData(14u, 3f, 2u)]
    [InlineData(15u, 3f, 2u)]
    [InlineData(15u, 5f, 0u)]
    [InlineData(15u, 5f, 2u)]
    public void Parse_Versions14And15_ReadFloatAndBothTails(uint version, float f, uint k)
    {
        var magalog = new MagalogResource(Key, Build(version, k, f));

        magalog.Version.Should().Be(version);
        magalog.K.Should().Be(k);
        magalog.F.Should().Be(f);
        magalog.ResourceKeys.Should().HaveCount(2);
        magalog.LotObjects.Should().HaveCount(2);
        magalog.TailIds.Should().Equal(0x414B9ul, 0x4FDFul);
        magalog.HasCompactTail.Should().Be(k == 2);
        magalog.TailPairs.Count.Should().Be(k == 2 ? 2 : 0);
        magalog.TailBlob.ToArray().Should().Equal(k == 2 ? [] : Blob);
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
        first.Level.Should().Be(0u);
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
    public void Parse_MoreThanMaxCountLinks_IsRefused()
    {
        var links = Enumerable.Range(0, MagalogResource.MaxCount + 1).Select(i => ((uint)1, (ulong)i)).ToArray();

        var act = () => new MagalogResource(Key, Build(15, 0, a: MessageA(links)));

        act.Should().Throw<ResourceFormatException>().WithMessage("*links*limit*");
    }

    [Fact]
    public void Parse_MoreThanMaxCountTailIds_IsRefused()
    {
        var ids = new ulong[MagalogResource.MaxCount + 1];

        var act = () => new MagalogResource(Key, Build(13, 0, tail: [.. IdList(ids), .. Blob]));

        act.Should().Throw<ResourceFormatException>().WithMessage("*tail ids*limit*");
    }

    [Fact]
    public void Parse_MoreThanMaxCountTailPairs_IsRefused()
    {
        var pairs = new (ulong, ulong)[MagalogResource.MaxCount + 1];

        var act = () => new MagalogResource(Key, Build(11, 2, tail: Compact(pairs)));

        act.Should().Throw<ResourceFormatException>().WithMessage("*tail pairs*limit*");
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
    public void Parse_LargeIdsAndEmptyObjectMessage_UseDefaults()
    {
        // A runtime-sized object id (bit 47 set) and an object message with no fields at all.
        var b = MessageB(Object(1149265946644119587, 0, 0, 1), MessageField(2, []));
        var magalog = new MagalogResource(Key, Build(15, 0, b: b));

        magalog.LotObjects[0].Id.Should().Be(1149265946644119587ul);
        magalog.LotObjects[1].Should().Be(new MagalogLotObject(0, default, 0, 0, 0, 0, 0, 0, 0, 0, null, 0f, 0f, 0, 0, 0, null));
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
    public void RoundTrip_IsByteIdentical(uint version, uint k)
    {
        var data = Build(version, k);

        new MagalogResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RoundTrip_RealResources_AreByteIdentical()
    {
        new MagalogResource(Key, RealV8).Data.ToArray().Should().Equal(RealV8);
        new MagalogResource(Key, RealV14).Data.ToArray().Should().Equal(RealV14);
        new MagalogResource(Key, RealV13).Data.ToArray().Should().Equal(RealV13);
        new MagalogResource(Key, RealV11).Data.ToArray().Should().Equal(RealV11);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var magalog = new MagalogResource(Key, ReadOnlyMemory<byte>.Empty);

        magalog.IsEmpty.Should().BeTrue();
        magalog.Version.Should().Be(0u);
        magalog.K.Should().BeNull();
        magalog.ResourceKeys.Should().BeEmpty();
        magalog.LotObjects.Should().BeEmpty();
        magalog.TailBlob.Length.Should().Be(0);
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
    }

    [Theory]
    [InlineData(8u, 0u)]
    [InlineData(10u, 0u)]
    [InlineData(11u, 0u)]
    [InlineData(11u, 2u)]
    [InlineData(13u, 0u)]
    [InlineData(13u, 2u)]
    [InlineData(14u, 0u)]
    [InlineData(15u, 2u)]
    public void Parse_EveryTruncationBeforeTheBlob_IsRefused(uint version, uint k)
    {
        var data = Build(version, k);
        // A blob runs to the end of the resource, so only a cut before it is detectable.
        int blobLength = k == 2 ? 0 : Blob.Length;

        for (int length = 1; length < data.Length - blobLength; length++)
        {
            var act = () => new MagalogResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"a length of {length} of {data.Length} is truncated");
        }
    }

    [Theory]
    [InlineData(8u)]
    [InlineData(11u)]
    [InlineData(13u)]
    [InlineData(15u)]
    public void Parse_LengthOfFirstMessagePastTheEnd_IsRefused(uint version)
    {
        var data = Build(version, 0);
        // The first length: right after the version, or after the version and k for version 11.
        int offset = version == 11 ? 8 : 4;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), (uint)data.Length);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*declared*");
    }

    [Fact]
    public void Parse_LengthOfSecondMessagePastTheEnd_IsRefused()
    {
        var data = Build(15, 0);
        // Version 15: version, LP(A), k, f, LP(B): the second length is at 4 + 4 + A + 4 + 4.
        int offset = 4 + 4 + DefaultA.Length + 8;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), 0xFFFFFFFF);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*declared*");
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_KOtherThan0Or2_IsRefused(uint k)
    {
        var data = Build(13, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4 + 4 + DefaultA.Length), k);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*k*");
    }

    [Fact]
    public void Parse_KTwoWithBlobTail_IsRefused()
    {
        // k says compact, but the tail is a blob: the compact form does not fit.
        var data = Build(11, 2, tail: Blob);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_KZeroWithCompactTail_IsReadAsBlob()
    {
        // k = 0 means "blob", whatever the bytes are: nothing there is checked.
        var compact = Compact((1, 2));
        var magalog = new MagalogResource(Key, Build(11, 0, tail: compact));

        magalog.HasCompactTail.Should().BeFalse();
        magalog.TailBlob.ToArray().Should().Equal(compact);
    }

    [Fact]
    public void Parse_CompactTailBytesAfterTheEnd_IsRefused()
    {
        byte[] data = [.. Build(14, 2), 0];

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*unexpected bytes*");
    }

    [Fact]
    public void Parse_CompactTailTerminatorNotZero_IsRefused()
    {
        var data = Build(14, 2);
        data[^4] = 1;

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*expected 0*");
    }

    [Fact]
    public void Parse_CompactTailMarkerNotOne_IsRefused()
    {
        var data = Build(11, 2);
        // Version 11 compact tail: the marker is the first word after LP(A).
        int tailStart = data.Length - Compact((0x414B9, 0x4FDF), (7, 8)).Length;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tailStart), 5);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*expected 1*");
    }

    [Fact]
    public void Parse_IdListMarkerNotOne_IsRefused()
    {
        var data = Build(13, 2);
        int tailStart = data.Length - Compact((0x414B9, 0x4FDF), (7, 8)).Length - IdList(0x414B9, 0x4FDF).Length;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tailStart), 2);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*expected 1*");
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_IdCountLargerThanData_IsRefused(uint count)
    {
        var data = Build(13, 0, tail: [.. IdList(1, 2), .. Blob.Take(2)]);
        int tailStart = data.Length - IdList(1, 2).Length - 2;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tailStart + 4), count);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*tail ids*");
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_PairCountLargerThanData_IsRefused(uint count)
    {
        var data = Build(11, 2, tail: Compact((1, 2), (3, 4)));
        int tailStart = data.Length - Compact((1, 2), (3, 4)).Length;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(tailStart + 4), count);

        var act = () => new MagalogResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*tail pairs*");
    }

    [Fact]
    public void Parse_LinkWithWrongWireType_IsRefused()
    {
        // Field 1 of message A must be a message; a varint is refused.
        var act = () => new MagalogResource(Key, Build(14, 2, a: VarintField(1, 5)));

        act.Should().Throw<ResourceFormatException>().WithMessage("*LengthDelimited*");
    }

    [Fact]
    public void Parse_LinkTypeTooLargeFor32Bits_IsRefused()
    {
        var link = MessageField(1, VarintField(1, 0x1_0000_0000));

        var act = () => new MagalogResource(Key, Build(14, 2, a: link));

        act.Should().Throw<ResourceFormatException>().WithMessage("*32 bits*");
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
