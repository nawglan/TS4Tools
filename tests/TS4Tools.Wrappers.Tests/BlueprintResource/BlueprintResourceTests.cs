using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.Blueprint;

/// <summary>
/// Tests for <see cref="BlueprintResource"/> (<c>_BPT</c> 0x3924DE26).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 102 (0x3924DE26 _BPT .blueprint) and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs line 39.
/// - Layout worked out from game data (88 resources, every byte accounted for) and named after a Sims4Studio export:
///   uint32 Version 1, uint32 compressed length, then a raw Snappy block. Decompressed: 0xFEA1BAAD, U1 2, a
///   length-prefixed protobuf (field 1 lot_id, field 2 lot_objects), U2 1, object fallbacks (From/To uint64 pairs),
///   uint32 0, then the 'LDNB' architecture bundle (the layout of LdnbResource): header, record data, padding to 8,
///   instance table (uint64), group table (type, group, first record), the terminating row 0, 0, count, and
///   (count + 1) big-endian uint24 record offsets.
/// - The values below come from real game resources: lot_id 0x7284C0 and the fallback 0x9488 -> 0x9484 from
///   3924DE26:00000000:03BC13C0CB9E01CB, the LotSize record (0x44E749F6, version 13, 40 x 30 x 7) and the
///   0xC9106475 record (version 3) from the same blueprint.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class BlueprintResourceTests
{
    private static readonly ResourceKey Key = new(BlueprintResource.TypeId, 0, 0x03BC13C0CB9E01CB);

    // Positions in Body().
    private const int U1At = 4;
    private const int ObjectsLengthAt = 8;
    private const int U2At = 21;
    private const int FallbackCountAt = 25;
    private const int BeforeBundleAt = 45;
    private const int BundleAt = 49;

    /// <summary>Decompressed blueprint body with 1 fallback and 2 records (121 bytes).</summary>
    private static byte[] Body()
    {
        var b = new List<byte>();
        void U32(uint v) { var t = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(t, v); b.AddRange(t); }
        void U64(ulong v) { var t = new byte[8]; BinaryPrimitives.WriteUInt64LittleEndian(t, v); b.AddRange(t); }

        U32(BlueprintResource.Signature);
        U32(2);                                                          // U1
        U32(9);                                                          // objects length
        b.AddRange([0x08, 0xC0, 0x89, 0xCA, 0x03, 0x12, 0x02, 0x08, 0x01]); // lot_id 0x7284C0, one lot_objects
        U32(1);                                                          // U2
        U32(1);                                                          // fallback count
        U64(0x9488);
        U64(0x9484);
        U32(0);

        // Bundle: 0x28 header, 15 bytes of records, 1 byte padding, instances at 0x38, the group table at 0x48
        // (two rows and the terminating row), offsets at 0x6C.
        b.AddRange("LDNB"u8.ToArray());
        U32(3);
        U32(0);
        U32(0);
        U32(2);
        U32(0x38);
        U32(0x6C);
        U32(0x28);
        U32(2);
        U32(0x48);
        b.AddRange([0x0D, 0x00, 0x00, 0x00, 0x28, 0x1E, 0x07]);           // LotSize record
        b.AddRange([0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]);     // 0xC9106475 record
        b.Add(0);                                                        // padding
        U64(1);
        U64(1);
        U32(0x44E749F6); U32(0); U32(0);
        U32(0xC9106475); U32(0); U32(1);
        U32(0); U32(0); U32(2);
        b.AddRange([0x00, 0x00, 0x00, 0x00, 0x00, 0x07, 0x00, 0x00, 0x0F]);
        return [.. b];
    }

    /// <summary>Encodes a body as a raw Snappy block of literals only, inside the outer header.</summary>
    private static byte[] Wrap(byte[] body)
    {
        var s = new List<byte>();
        for (uint n = (uint)body.Length; ; n >>= 7)
        {
            if (n < 0x80) { s.Add((byte)n); break; }
            s.Add((byte)(n | 0x80));
        }

        for (int pos = 0; pos < body.Length; pos += 60000)
        {
            int len = Math.Min(60000, body.Length - pos);
            if (len <= 60) s.Add((byte)((len - 1) << 2));
            else { s.Add(61 << 2); s.Add((byte)(len - 1)); s.Add((byte)((len - 1) >> 8)); }
            s.AddRange(body.AsSpan(pos, len).ToArray());
        }

        var data = new byte[8 + s.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(data, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)s.Count);
        s.CopyTo(data, 8);
        return data;
    }

    private static byte[] WithBody(Action<byte[]> mutate)
    {
        var body = Body();
        mutate(body);
        return Wrap(body);
    }

    [Fact]
    public void Parse_ReadsAllParts()
    {
        var data = Wrap(Body());

        var bpt = new BlueprintResource(Key, data);

        bpt.Version.Should().Be(1u);
        bpt.CompressedLength.Should().Be((uint)(data.Length - 8));
        bpt.DecompressedData.ToArray().Should().Equal(Body());
        bpt.U1.Should().Be(2u);
        bpt.ObjectsOffset.Should().Be(12);
        bpt.ObjectsLength.Should().Be(9);
        bpt.LotId.Should().Be(0x7284C0u);
        // Field offsets are relative to the objects message, which starts at ObjectsOffset (12).
        bpt.ObjectsFields.Should().Equal(
            new ProtobufField(1, ProtobufWireType.Varint, 0x7284C0, 1, 4),
            new ProtobufField(2, ProtobufWireType.LengthDelimited, 0, 7, 2));
        var message = bpt.DecompressedData.Span.Slice(bpt.ObjectsOffset, bpt.ObjectsLength);
        bpt.ObjectsFields[1].Slice(message).ToArray().Should().Equal(0x08, 0x01);
        bpt.U2.Should().Be(1u);
        bpt.ObjectFallbacks.Should().Equal(new BlueprintObjectFallback(0x9488, 0x9484));
        bpt.ArchitectureOffset.Should().Be(BundleAt);
        bpt.ArchitectureVersion.Should().Be(3u);
        bpt.ArchitectureU1.Should().Be(0u);
        bpt.ArchitectureU2.Should().Be(0u);
        bpt.Records.Should().Equal(
            new BlueprintRecord(new ResourceKey(0x44E749F6, 0, 1), BundleAt + 0x28, 7),
            new BlueprintRecord(new ResourceKey(0xC9106475, 0, 1), BundleAt + 0x28 + 7, 8));
        bpt.DecompressedData.Span.Slice(bpt.Records[0].Offset, 7).ToArray()
            .Should().Equal(0x0D, 0x00, 0x00, 0x00, 0x28, 0x1E, 0x07);
        bpt.Length.Should().Be(data.Length);
        bpt.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void Parse_RoundTripsByteIdentical()
    {
        var data = Wrap(Body());

        new BlueprintResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Snappy_RealHeaderPreamble_IsDecoded()
    {
        // Real first bytes of 03BC13C0CB9E01CB: varint 679891, then a literal with a 2-byte length (0x010E + 1 = 271)
        // (tag F4 0E 01) whose first bytes are the signature. Here the literal keeps the 2-byte length form but is
        // shortened to the signature (length 3 + 1), and the declared length to 4.
        byte[] stream = [0x04, 0xF4, 0x03, 0x00, 0xAD, 0xBA, 0xA1, 0xFE];

        BlueprintSnappy.Decompress(stream).Should().Equal(0xAD, 0xBA, 0xA1, 0xFE);
    }

    [Fact]
    public void Snappy_OverlappingCopies_AreDecoded()
    {
        // 12 bytes: literal "ab", copy-1 (length 4, offset 2), copy-2 (length 6, offset 1).
        byte[] stream = [0x0C, 0x04, (byte)'a', (byte)'b', 0x01, 0x02, 0x16, 0x01, 0x00];

        Encoding.ASCII.GetString(BlueprintSnappy.Decompress(stream)).Should().Be("abababbbbbbb");
    }

    [Theory]
    [InlineData(new byte[] { 0x04, 0x01, 0x00 })]                   // copy offset 0
    [InlineData(new byte[] { 0x04, 0x01, 0x05 })]                   // copy before the start of the output
    [InlineData(new byte[] { 0x04, 0x0C, 0x01, 0x02 })]             // literal runs past the data
    [InlineData(new byte[] { 0x02, 0x0C, 0x01, 0x02, 0x03, 0x04 })] // literal longer than declared
    [InlineData(new byte[] { 0x05, 0x0C, 0x01, 0x02, 0x03, 0x04 })] // decodes to fewer bytes than declared
    [InlineData(new byte[] { 0x80, 0x80, 0x80, 0x80, 0x80, 0x01 })] // length varint too long
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F })]             // implausible declared length
    [InlineData(new byte[] { 0x04, 0xF0 })]                         // literal length byte missing
    [InlineData(new byte[] { 0x04, 0x02, 0x01 })]                   // copy-2 truncated
    [InlineData(new byte[] { 0x04, 0x03, 0x01, 0x00, 0x00 })]       // copy-4 truncated
    public void Snappy_InvalidStream_IsRefused(byte[] stream)
    {
        var act = () => BlueprintSnappy.Decompress(stream);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Snappy_DeclaredLengthAboveTheLimit_IsRefused()
    {
        // The declared length is one byte above MaxDecompressedLength. The stream is long enough (more than 1/32 of
        // that length) to pass the expansion check, so only the size limit can refuse it.
        var stream = new byte[BlueprintSnappy.MaxDecompressedLength / 32 + 64];
        uint declared = BlueprintSnappy.MaxDecompressedLength + 1;
        for (int i = 0; ; i++, declared >>= 7)
        {
            if (declared < 0x80) { stream[i] = (byte)declared; break; }
            stream[i] = (byte)(declared | 0x80);
        }

        var act = () => BlueprintSnappy.Decompress(stream);

        act.Should().Throw<ResourceFormatException>().WithMessage("*implausible length*");
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var bpt = new BlueprintResource(Key, ReadOnlyMemory<byte>.Empty);

        bpt.IsEmpty.Should().BeTrue();
        bpt.Data.Length.Should().Be(0);
        bpt.Records.Should().BeEmpty();
        bpt.DecompressedData.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]     // outer header truncated
    [InlineData(8)]     // declared compressed length no longer matches
    [InlineData(40)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new BlueprintResource(Key, Wrap(Body()).AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = Wrap(Body());
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new BlueprintResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_CompressedLengthMismatch_IsRefused(uint length)
    {
        var data = Wrap(Body());
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), length);

        var act = () => new BlueprintResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0, 0xFEA1BAAEu)]                          // signature
    [InlineData(U1At, 1u)]                                // U1
    [InlineData(ObjectsLengthAt, 0xFFFFFFF0u)]            // objects length past the data
    [InlineData(ObjectsLengthAt, 8u)]                     // objects message ends inside a field
    [InlineData(ObjectsLengthAt, 4u)]                     // objects message ends inside a varint
    [InlineData(U2At, 2u)]                                // U2
    [InlineData(FallbackCountAt, 0x10000000u)]            // fallback count past the data
    [InlineData(BeforeBundleAt, 1u)]                      // unknown value before the bundle (images?)
    [InlineData(BundleAt, 0x4C444E42u)]                   // bundle signature "BNDL" instead of "LDNB"
    [InlineData(BundleAt + 4, 4u)]                        // bundle version
    [InlineData(BundleAt + 16, 3u)]                       // record count
    [InlineData(BundleAt + 16, 0x7FFFFFFFu)]              // hostile record count
    [InlineData(BundleAt + 20, 0x40u)]                    // instance table offset
    [InlineData(BundleAt + 24, 0x6Du)]                    // offset table offset
    [InlineData(BundleAt + 28, 0x2Cu)]                    // data offset
    [InlineData(BundleAt + 32, 1u)]                       // group count
    [InlineData(BundleAt + 36, 0x50u)]                    // group table offset
    [InlineData(BundleAt + 0x50, 5u)]                     // first record of the first group is not 0
    [InlineData(BundleAt + 0x60, 1u)]                     // first value of the terminating row
    [InlineData(BundleAt + 0x64, 1u)]                     // second value of the terminating row
    [InlineData(BundleAt + 0x68, 3u)]                     // record count in the terminating row
    public void Parse_CorruptBody_IsRefused(int at, uint value)
    {
        var data = WithBody(b => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), value));

        var act = () => new BlueprintResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_GroupWithTwoRecords_IsAccepted()
    {
        // The bundle has the LDNB layout (see LdnbResource): a group row names a type and its first record. Here the
        // second row starts at record 2, so the first group (0x44E749F6) holds both records and the second is empty.
        var data = WithBody(b => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(BundleAt + 0x5C), 2));

        var bpt = new BlueprintResource(Key, data);

        bpt.Records.Should().Equal(
            new BlueprintRecord(new ResourceKey(0x44E749F6, 0, 1), BundleAt + 0x28, 7),
            new BlueprintRecord(new ResourceKey(0x44E749F6, 0, 1), BundleAt + 0x28 + 7, 8));
    }

    [Fact]
    public void Parse_GroupRowSecondValue_IsTheGroupOfTheRecordKey()
    {
        // 0x4C is the second value of the first group row; Sims4Studio shows it as the group of the record key.
        var data = WithBody(b => BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(BundleAt + 0x4C), 0x80000001));

        var bpt = new BlueprintResource(Key, data);

        bpt.Records[0].Key.Should().Be(new ResourceKey(0x44E749F6, 0x80000001, 1));
        bpt.Records[1].Key.Should().Be(new ResourceKey(0xC9106475, 0, 1));
    }

    [Fact]
    public void Parse_RepeatedLotId_KeepsTheLastValue()
    {
        // Replace field 2 (12 02 08 01) with two more varint fields 1 (values 5 and 7): a protobuf parser keeps the
        // last value of a repeated scalar field.
        var data = WithBody(b => new byte[] { 0x08, 0x05, 0x08, 0x07 }.CopyTo(b, 17));

        new BlueprintResource(Key, data).LotId.Should().Be(7u);
    }

    [Fact]
    public void Parse_LotIdAbove32Bits_KeepsTheLow32Bits()
    {
        // lot_id is a uint32 in LotTemplate.proto. Replace the 9-byte objects message with field 1 = 2^32 + 5 (a 5-byte
        // varint) and an empty field 3 (1A 01 00) so that the length stays 9. A protobuf parser keeps the low 32 bits.
        byte[] message = [0x08, 0x85, 0x80, 0x80, 0x80, 0x10, 0x1A, 0x01, 0x00];
        var data = WithBody(b => message.CopyTo(b, 12));

        var bpt = new BlueprintResource(Key, data);

        bpt.LotId.Should().Be(5u);
        bpt.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_LotIdOf32Bits_IsAccepted()
    {
        byte[] message = [0x08, 0xFF, 0xFF, 0xFF, 0xFF, 0x0F, 0x1A, 0x01, 0x00];
        var data = WithBody(b => message.CopyTo(b, 12));

        new BlueprintResource(Key, data).LotId.Should().Be(uint.MaxValue);
    }

    [Fact]
    public void Parse_LotIdWithWrongWireType_IsRefused()
    {
        // Field 2 (12 02 08 01) becomes field 1 with the length-delimited wire type (0A 02 08 01).
        var act = () => new BlueprintResource(Key, WithBody(b => b[17] = 0x0A));

        act.Should().Throw<ResourceFormatException>().WithMessage("*lot_id*");
    }

    [Fact]
    public void Parse_NonZeroPadding_IsRefused()
    {
        var act = () => new BlueprintResource(Key, WithBody(b => b[BundleAt + 0x37] = 1));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x6E, 1)]       // first offset not 0
    [InlineData(0x71, 0x10)]    // offsets decrease
    [InlineData(0x74, 0x20)]    // last offset no longer matches the instance table
    public void Parse_BadRecordOffsets_AreRefused(int bundleOffset, byte value)
    {
        var act = () => new BlueprintResource(Key, WithBody(b => b[BundleAt + bundleOffset] = value));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_UnsupportedWireType_IsRefused()
    {
        // Field 2 key 0x12 becomes 0x13 (wire type 3, a group).
        var act = () => new BlueprintResource(Key, WithBody(b => b[17] = 0x13));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingByte_IsRefused()
    {
        var act = () => new BlueprintResource(Key, Wrap([.. Body(), 0]));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ZeroRecordsAndNoFallbacks_IsAccepted()
    {
        var b = new List<byte>();
        void U32(uint v) { var t = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(t, v); b.AddRange(t); }
        U32(BlueprintResource.Signature); U32(2); U32(0);
        U32(1); U32(0);
        U32(0);
        b.AddRange("LDNB"u8.ToArray());
        U32(3); U32(0); U32(0); U32(0);
        U32(0x28); U32(0x34); U32(0x28); U32(0); U32(0x28);
        U32(0); U32(0); U32(0);
        b.AddRange([0x00, 0x00, 0x00]);

        var bpt = new BlueprintResource(Key, Wrap([.. b]));

        bpt.Records.Should().BeEmpty();
        bpt.ObjectFallbacks.Should().BeEmpty();
        bpt.ObjectsFields.Should().BeEmpty();
        bpt.LotId.Should().BeNull();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        BlueprintResource.TypeId.Should().Be(0x3924DE26);
        registry.GetWrapperType(BlueprintResource.TypeId).Should().Be<BlueprintResourceFactory>();

        var data = Wrap(Body());
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<BlueprintResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new BlueprintResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<BlueprintResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
