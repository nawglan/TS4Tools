using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.PickleResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.PickleResource;

/// <summary>
/// Tests for <see cref="PythonPickleResource"/> (0x1C99B344 ANCH, 0xE2249422, 0x346CB93E).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper. 0x1C99B344 and 0xE2249422 are only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt lines 64 (ANCH .bnry) and 245 (UNKN .bnry);
///   0x346CB93E is not named anywhere in legacy.
/// - Layout verified against game data (1448 resources in a full install): the 12 ASCII bytes 'version#NNNN'
///   (0001 to 0004), then a protocol 3 Python pickle (80 03 ...) whose last byte is STOP ('.'). Empty resources exist.
///   The smallest real resource is 'version#0004' 80 03 7D 71 00 2E (an empty dict); the literals below use the same
///   header and opcodes seen in game data (EMPTY_DICT, BINPUT, MARK, BINUNICODE, GLOBAL _math Transform, REDUCE,
///   SETITEMS, ...).
/// - The wrapper only walks the opcode stream (nothing is built or executed) and keeps the original bytes, so a round
///   trip is byte-identical.
/// </summary>
public class PythonPickleResourceTests
{
    private static readonly ResourceKey Key = new(PythonPickleResource.AnchTypeId, 0, 0x1);

    /// <summary>The smallest game resource (0xE2249422 in SP47): version 4, an empty dict.</summary>
    private static byte[] EmptyDict() => [.. "version#0004"u8, 0x80, 0x03, 0x7D, 0x71, 0x00, 0x2E];

    /// <summary>
    /// Version 1, 91-byte protocol 3 pickle, 24 opcodes: {'x': _math.Transform(), 'y': builtins.set([]),
    /// 'z': _math.Transform()}.
    /// </summary>
    private static byte[] Dict() =>
    [
        .. "version#0001"u8,
        0x80, 0x03, 0x7D, 0x71, 0x00, 0x28,                         // PROTO 3, EMPTY_DICT, BINPUT 0, MARK
        0x58, 0x01, 0x00, 0x00, 0x00, (byte)'x', 0x71, 0x01,        // BINUNICODE 'x', BINPUT 1
        .. "c_math\nTransform\n"u8, 0x71, 0x02, 0x29, 0x52, 0x71, 0x03, // GLOBAL, BINPUT, EMPTY_TUPLE, REDUCE, BINPUT
        0x58, 0x01, 0x00, 0x00, 0x00, (byte)'y', 0x71, 0x04,        // BINUNICODE 'y', BINPUT 4
        .. "cbuiltins\nset\n"u8, 0x5D, 0x85, 0x52, 0x71, 0x05,     // GLOBAL, EMPTY_LIST, TUPLE1, REDUCE, BINPUT
        0x58, 0x01, 0x00, 0x00, 0x00, (byte)'z',                    // BINUNICODE 'z'
        .. "c_math\nTransform\n"u8, 0x29, 0x52,                     // GLOBAL (again), EMPTY_TUPLE, REDUCE
        0x75, 0x2E,                                                 // SETITEMS, STOP
    ];

    private static byte[] Versioned(params byte[] pickle) => [.. "version#0001"u8, .. pickle];

    [Fact]
    public void Parse_SmallPickle_IsAccepted()
    {
        var data = EmptyDict();

        var pickle = new PythonPickleResource(Key, data);

        pickle.IsEmpty.Should().BeFalse();
        pickle.FormatVersion.Should().Be(4);
        pickle.PickleProtocol.Should().Be(3);
        pickle.PayloadLength.Should().Be(6);
        pickle.OpcodeCount.Should().Be(4);
        pickle.GlobalNames.Should().BeEmpty();
        pickle.Length.Should().Be(18);
    }

    [Fact]
    public void Parse_GlobalNames_AreDistinctInFirstSeenOrder()
    {
        var pickle = new PythonPickleResource(Key, Dict());

        pickle.FormatVersion.Should().Be(1);
        pickle.PayloadLength.Should().Be(91);
        pickle.OpcodeCount.Should().Be(24);
        pickle.GlobalNames.Should().Equal("_math.Transform", "builtins.set");
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = Dict();

        var pickle = new PythonPickleResource(Key, data);

        pickle.Data.ToArray().Should().Equal(data);
        new PythonPickleResource(Key, pickle.Data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var pickle = new PythonPickleResource(Key, ReadOnlyMemory<byte>.Empty);

        pickle.IsEmpty.Should().BeTrue();
        pickle.FormatVersion.Should().Be(0);
        pickle.PickleProtocol.Should().Be(0);
        pickle.OpcodeCount.Should().Be(0);
        pickle.GlobalNames.Should().BeEmpty();
        pickle.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData("Version#0001")]
    [InlineData("version_0001")]
    [InlineData("version#00a1")]
    [InlineData("version# 001")]
    public void Parse_WrongHeader_IsRefused(string header)
    {
        var data = EmptyDict();
        Encoding.ASCII.GetBytes(header).CopyTo(data, 0);

        var act = () => new PythonPickleResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]    // header truncated
    [InlineData(12)]    // header only
    [InlineData(14)]    // PROTO without anything after it
    [InlineData(17)]    // no STOP
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new PythonPickleResource(Key, EmptyDict().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_MissingProto_IsRefused()
    {
        var act = () => new PythonPickleResource(Key, Versioned(0x7D, 0x71, 0x00, 0x2E));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]     // beyond the opcodes the walk knows
    [InlineData(255)]
    public void Parse_UnsupportedProtocol_IsRefused(byte protocol)
    {
        var act = () => new PythonPickleResource(Key, Versioned(0x80, protocol, 0x7D, 0x2E));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_NoStop_IsRefused()
    {
        var act = () => new PythonPickleResource(Key, Versioned(0x80, 0x03, 0x7D, 0x71, 0x00, 0x4E));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_BytesAfterStop_IsRefused()
    {
        byte[] data = [.. EmptyDict(), 0x00];

        var act = () => new PythonPickleResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData((byte)0xFF)]
    [InlineData((byte)0x00)]
    [InlineData((byte)0x96)]    // BYTEARRAY8 (protocol 5) is not in the table
    [InlineData((byte)'A')]
    public void Parse_UnknownOpcode_IsRefused(byte opcode)
    {
        var act = () => new PythonPickleResource(Key, Versioned(0x80, 0x03, opcode, 0x2E));

        act.Should().Throw<ResourceFormatException>();
    }

    public static TheoryData<byte[]> TruncatedArguments() => new()
    {
        Versioned(0x80, 0x03, 0x58, 0x10, 0x00, 0x00, 0x00, (byte)'x', 0x2E),         // BINUNICODE 16 > rest
        Versioned(0x80, 0x03, 0x58, 0xFF, 0xFF, 0xFF, 0xFF, 0x2E),                   // BINUNICODE 4 GB
        Versioned(0x80, 0x03, 0x58, 0x01, 0x00),                                     // BINUNICODE length cut
        Versioned(0x80, 0x03, 0x54, 0xFF, 0xFF, 0xFF, 0xFF, 0x2E),                   // BINSTRING negative length
        Versioned(0x80, 0x03, 0x8B, 0x00, 0x00, 0x00, 0x80, 0x2E),                   // LONG4 negative length
        Versioned(0x80, 0x03, 0x43, 0x05, 0x01, 0x2E),                               // SHORT_BINBYTES 5 > rest
        Versioned(0x80, 0x03, 0x8D, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x2E), // BINUNICODE8 huge
        Versioned(0x80, 0x03, 0x4A, 0x01, 0x02, 0x2E),                               // BININT needs 4 bytes
        Versioned(0x80, 0x03, 0x47, 0x00, 0x00, 0x00, 0x2E),                         // BINFLOAT needs 8 bytes
        Versioned(0x80, 0x03, 0x71),                                                 // BINPUT without index
        Versioned([0x80, 0x03, .. "c_math\nTransform."u8]),                          // GLOBAL name has no line end
        Versioned([0x80, 0x03, .. "I12."u8]),                                        // INT has no line end
        Versioned(0x80, 0x04, 0x95, 0x10, 0, 0, 0, 0, 0, 0, 0, 0x2E),                // FRAME longer than the data
    };

    [Theory]
    [MemberData(nameof(TruncatedArguments))]
    public void Parse_TruncatedArgument_IsRefused(byte[] data)
    {
        var act = () => new PythonPickleResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TextAndLengthPrefixedOpcodes_AreAccepted()
    {
        // MARK, INT 12, LONG 3L, STRING 'a', SHORT_BINSTRING 'b', SHORT_BINBYTES, BINBYTES, LONG1, BINFLOAT, NEWTRUE,
        // TUPLE, STOP: protocol 0 to 3 opcodes not all seen in game data.
        byte[] data = Versioned(
        [
            0x80, 0x03, 0x28, .. "I12\n"u8, .. "L3L\n"u8, .. "S'a'\n"u8, 0x55, 0x01, (byte)'b',
            0x43, 0x02, 0x01, 0x02, 0x42, 0x01, 0x00, 0x00, 0x00, 0x07, 0x8A, 0x01, 0x7F,
            0x47, 0x3F, 0xF0, 0, 0, 0, 0, 0, 0, 0x88, 0x74, 0x2E,
        ]);

        var pickle = new PythonPickleResource(Key, data);

        pickle.OpcodeCount.Should().Be(13);
        pickle.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Protocol4Frame_IsAccepted()
    {
        // PROTO 4, FRAME 3, SHORT_BINUNICODE 'a', STOP.
        byte[] data = Versioned(0x80, 0x04, 0x95, 0x04, 0, 0, 0, 0, 0, 0, 0, 0x8C, 0x01, (byte)'a', 0x2E);

        var pickle = new PythonPickleResource(Key, data);

        pickle.PickleProtocol.Should().Be(4);
        pickle.OpcodeCount.Should().Be(4);
    }

    [Theory]
    [InlineData(PythonPickleResource.AnchTypeId)]
    [InlineData(PythonPickleResource.E2249422TypeId)]
    [InlineData(PythonPickleResource.Type346CB93EId)]
    public void Registry_ResolvesTypeToFactory(uint typeId)
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(typeId).Should().Be<PythonPickleResourceFactory>();

        var data = Dict();
        var resource = registry.CreateResource(new ResourceKey(typeId, 0, 0x1), data, alwaysDefault: false);

        resource.Should().BeOfType<PythonPickleResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void TypeIds_MatchTheGameTypes()
    {
        PythonPickleResource.AnchTypeId.Should().Be(0x1C99B344);
        PythonPickleResource.E2249422TypeId.Should().Be(0xE2249422);
        PythonPickleResource.Type346CB93EId.Should().Be(0x346CB93E);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new PythonPickleResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<PythonPickleResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
