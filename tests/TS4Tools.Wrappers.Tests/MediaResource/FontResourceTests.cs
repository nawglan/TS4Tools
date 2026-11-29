using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MediaResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MediaResource;

/// <summary>
/// Tests for <see cref="FontResource"/> (<c>_TTF</c> 0x276CA4B9, <c>_OTF</c> 0x25796DCA).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for either type; they are only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt (line 71 _OTF, line 77 _TTF).
/// - Layout verified against game data: whole sfnt files, big-endian header (version 0x00010000 or 'OTTO',
///   numTables, searchRange, entrySelector, rangeShift) followed by 16-byte table records
///   (tag, checksum, offset, length). All 9 _TTF are TrueType outlines; the 9 _OTF are 3 TrueType and 6 CFF.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical (including trailing padding).
/// </summary>
public class FontResourceTests
{
    private static readonly ResourceKey TtfKey = new(FontResource.TtfTypeId, 0, 0x1);
    private static readonly ResourceKey OtfKey = new(FontResource.OtfTypeId, 0, 0x2);

    /// <summary>Two tables: 'head' (4 bytes at 44) and 'name' (3 bytes at 48), 2 trailing pad bytes.</summary>
    private static byte[] TrueType() =>
    [
        0x00, 0x01, 0x00, 0x00,                         // sfnt version
        0x00, 0x02, 0x00, 0x20, 0x00, 0x01, 0x00, 0x00, // numTables 2, searchRange 32, entrySelector 1, rangeShift 0
        0x68, 0x65, 0x61, 0x64, 0x11, 0x22, 0x33, 0x44, 0x00, 0x00, 0x00, 0x2C, 0x00, 0x00, 0x00, 0x04, // head
        0x6E, 0x61, 0x6D, 0x65, 0x55, 0x66, 0x77, 0x88, 0x00, 0x00, 0x00, 0x30, 0x00, 0x00, 0x00, 0x03, // name
        0xAA, 0xBB, 0xCC, 0xDD,                         // head data
        0x01, 0x02, 0x03,                               // name data
        0x00, 0x00,                                     // padding
    ];

    private static byte[] WithTable(uint offset, uint length)
    {
        var data = TrueType();
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12 + 8), offset);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12 + 12), length);
        return data;
    }

    [Fact]
    public void Parse_TrueType_ReadsHeaderAndTables()
    {
        var data = TrueType();

        var font = new FontResource(TtfKey, data);

        font.SfntVersion.Should().Be(0x00010000u);
        font.IsCff.Should().BeFalse();
        font.IsEmpty.Should().BeFalse();
        font.Length.Should().Be(data.Length);
        font.Tables.Should().Equal(
            new FontTable("head", 0x11223344, 0x2C, 4),
            new FontTable("name", 0x55667788, 0x30, 3));
        font.FindTable("name")!.Value.Length.Should().Be(3);
        font.FindTable("glyf").Should().BeNull();
    }

    [Fact]
    public void Parse_TrueType_RoundTripsByteIdentical()
    {
        var data = TrueType();

        new FontResource(TtfKey, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_OpenTypeCff_IsRecognisedAndRoundTrips()
    {
        var data = TrueType();
        "OTTO"u8.CopyTo(data);

        var font = new FontResource(OtfKey, data);

        font.SfntVersion.Should().Be(0x4F54544Fu);
        font.IsCff.Should().BeTrue();
        font.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_DoesNotAliasInput()
    {
        var data = TrueType();
        var font = new FontResource(TtfKey, data);

        data[0x2C] = 0xFF;

        font.Data.Span[0x2C].Should().Be(0xAA);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var font = new FontResource(TtfKey, ReadOnlyMemory<byte>.Empty);

        font.IsEmpty.Should().BeTrue();
        font.Tables.Should().BeEmpty();
        font.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]    // inside the header
    [InlineData(12)]    // header only: numTables 2 does not fit
    [InlineData(27)]    // first record complete, second truncated
    [InlineData(43)]    // directory truncated by one byte
    [InlineData(44)]    // directory complete, tables missing
    [InlineData(46)]    // head table truncated
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new FontResource(TtfKey, TrueType().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x74727566u)] // 'truf'
    [InlineData(0x00020000u)]
    [InlineData(0u)]
    [InlineData(0x4D5A9000u)] // 'MZ' executable
    public void Parse_UnknownSfntVersion_IsRefused(uint version)
    {
        var data = TrueType();
        BinaryPrimitives.WriteUInt32BigEndian(data, version);

        var act = () => new FontResource(TtfKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ZeroTables_IsRefused()
    {
        var data = TrueType();
        data[5] = 0;

        var act = () => new FontResource(TtfKey, data.AsMemory(0, 12));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData((ushort)3)]      // one record more than the remaining bytes can hold
    [InlineData((ushort)0x1000)]
    [InlineData((ushort)0xFFFF)]
    public void Parse_HostileTableCount_IsRefused(ushort count)
    {
        var data = TrueType();
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), count);

        var act = () => new FontResource(TtfKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x2Cu, 0x1000u)]           // runs past the end
    [InlineData(0x100u, 4u)]               // starts past the end
    [InlineData(0xFFFFFFFFu, 4u)]          // offset + length wraps in 32 bits
    [InlineData(0x2Cu, 0xFFFFFFFFu)]       // length wraps
    [InlineData(0xFFFFFFF0u, 0x30u)]       // both near the top
    [InlineData(0x04u, 4u)]                // inside the directory
    public void Parse_TableOutsideData_IsRefused(uint offset, uint length)
    {
        var act = () => new FontResource(TtfKey, WithTable(offset, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TableEndingExactlyAtEnd_IsAccepted()
    {
        // 'name' ends at 51; drop the 2 padding bytes.
        var data = TrueType().AsMemory(0, 51);

        new FontResource(TtfKey, data).Tables.Should().HaveCount(2);
    }

    [Fact]
    public void Parse_AppleTrueTypeVersion_IsAcceptedAndRoundTrips()
    {
        // 'true' (from the specification; no game sample has it): same directory layout as 0x00010000.
        var data = TrueType();
        "true"u8.CopyTo(data);

        var font = new FontResource(TtfKey, data);

        font.SfntVersion.Should().Be(FontResource.AppleTrueTypeVersion);
        font.IsCff.Should().BeFalse();
        font.IsCollection.Should().BeFalse();
        font.Tables.Should().HaveCount(2);
        font.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0u)]                // a zero-length table may carry any offset, including 0
    [InlineData(0x10000u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_ZeroLengthTable_IgnoresItsOffset(uint offset)
    {
        var data = WithTable(offset, 0);

        var font = new FontResource(TtfKey, data);

        font.Tables[0].Should().Be(new FontTable("head", 0x11223344, offset, 0));
        font.Data.ToArray().Should().Equal(data);
    }

    /// <summary>A version 1 collection of two fonts at 20 and 32: header 12 + 2 offsets = 20, then 2 x 12 bytes.</summary>
    private static byte[] Collection() =>
    [
        0x74, 0x74, 0x63, 0x66, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02,
        0x00, 0x00, 0x00, 0x14, 0x00, 0x00, 0x00, 0x20,
        0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x4F, 0x54, 0x54, 0x4F, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x77,
    ];

    [Fact]
    public void Parse_Collection_ReadsHeaderAndRoundTrips()
    {
        var data = Collection();

        var font = new FontResource(TtfKey, data);

        font.IsCollection.Should().BeTrue();
        font.SfntVersion.Should().Be(FontResource.CollectionTag);
        font.CollectionMajorVersion.Should().Be(1);
        font.CollectionMinorVersion.Should().Be(0);
        font.FontOffsets.Should().Equal(20u, 32u);
        font.Tables.Should().BeEmpty();
        font.IsCff.Should().BeFalse();
        font.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(4)]     // header truncated
    [InlineData(11)]
    [InlineData(12)]    // numFonts 2 but no offsets
    [InlineData(19)]    // second offset truncated
    [InlineData(31)]    // first member has no room for an sfnt header at 20
    public void Parse_CollectionTruncated_IsRefused(int length)
    {
        var act = () => new FontResource(TtfKey, Collection().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(3u)]
    [InlineData(0x40000001u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_CollectionHostileFontCount_IsRefused(uint count)
    {
        var data = Collection();
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), count);

        var act = () => new FontResource(TtfKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]            // inside the collection header
    [InlineData(19u)]           // inside the offset table
    [InlineData(0x100u)]        // past the end
    [InlineData(0xFFFFFFFFu)]
    [InlineData(38u)]           // fewer than 12 bytes left for the sfnt header
    public void Parse_CollectionHostileOffset_IsRefused(uint offset)
    {
        var data = Collection();
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), offset);

        var act = () => new FontResource(TtfKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData((ushort)0)]
    [InlineData((ushort)3)]
    public void Parse_CollectionUnknownMajorVersion_IsRefused(ushort major)
    {
        var data = Collection();
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), major);

        var act = () => new FontResource(TtfKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesBothTypesToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        FontResource.TtfTypeId.Should().Be(0x276CA4B9);
        FontResource.OtfTypeId.Should().Be(0x25796DCA);
        registry.GetWrapperType(FontResource.TtfTypeId).Should().Be<FontResourceFactory>();
        registry.GetWrapperType(FontResource.OtfTypeId).Should().Be<FontResourceFactory>();

        var data = TrueType();
        var resource = registry.CreateResource(TtfKey, data, alwaysDefault: false);

        resource.Should().BeOfType<FontResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new FontResourceFactory().CreateEmpty(OtfKey);

        resource.Should().BeOfType<FontResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
