using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="DecoTrimResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for type 0x13CF0ED2, so there is no legacy file to port.
/// - Modelled on legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 115-145
///   (version + CatalogCommon + TrimRef + MaterialVariant + ModlRef + SwatchGrouping + Colors), which this type
///   shares as its prefix, and on CatalogCommon.cs for the common block.
/// - Field names follow the Sims4Studio "DecoTrimResource" dump; the layout was verified against game data.
/// - Structure (resource version 7): Version + CatalogCommon + TrimRef + MaterialVariant + ModlRef + SwatchGrouping
///   + Colors + Unknown1 (uint32, S4S U1) + Unknown2 (float32, S4S F1) + Unknown3 (uint32, S4S U2)
///   + Unknown4 (byte, S4S B1). The part after Colors is exactly 13 bytes.
/// </summary>
public class DecoTrimResourceTests
{
    private const int TailSize = 13;

    private static readonly ResourceKey TestKey = new(DecoTrimResource.TypeId, 0, 0x2EA8D);

    /// <summary>
    /// Builds the resource byte by byte: version, a CatalogCommon written by its own writer, then the type-specific
    /// fields with the values of game resource 13CF0ED2:00000000:000000000002EA8D.
    /// </summary>
    private static byte[] BuildSample(uint version = 7)
    {
        var common = new CatalogCommon { NameHash = 0x55667788, Price = 4 };
        var commonBytes = new byte[common.GetSerializedSize()];
        common.WriteTo(commonBytes).Should().Be(commonBytes.Length);

        byte[] tail =
        [
            // TrimRef (ITG): instance 0x53B5DA39AD99D164, type 0x76BCF80C, group 0
            0x64, 0xD1, 0x99, 0xAD, 0x39, 0xDA, 0xB5, 0x53, 0x0C, 0xF8, 0xBC, 0x76, 0x00, 0x00, 0x00, 0x00,
            // MaterialVariant 0xF4BD1CE9
            0xE9, 0x1C, 0xBD, 0xF4,
            // ModlRef (ITG): instance 0x53B5DA39AD99D164, type 0x01661233, group 0
            0x64, 0xD1, 0x99, 0xAD, 0x39, 0xDA, 0xB5, 0x53, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00,
            // SwatchGrouping 0xDF14B07515F8562F
            0x2F, 0x56, 0xF8, 0x15, 0x75, 0xB0, 0x14, 0xDF,
            // Colors: count 2, 0xFFBD2113, 0xFF234C0E
            0x02, 0x13, 0x21, 0xBD, 0xFF, 0x0E, 0x4C, 0x23, 0xFF,
            // Unknown1 2
            0x02, 0x00, 0x00, 0x00,
            // Unknown2 1.0f
            0x00, 0x00, 0x80, 0x3F,
            // Unknown3 0
            0x00, 0x00, 0x00, 0x00,
            // Unknown4 1
            0x01,
        ];

        var data = new byte[4 + commonBytes.Length + tail.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);
        commonBytes.CopyTo(data, 4);
        tail.CopyTo(data, 4 + commonBytes.Length);
        return data;
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsEveryFieldAndRoundTrips()
    {
        var data = BuildSample();

        var resource = new DecoTrimResource(TestKey, data);

        resource.Version.Should().Be(7);
        resource.CommonBlock.NameHash.Should().Be(0x55667788);
        resource.CommonBlock.Price.Should().Be(4);
        resource.TrimRef.Should().Be(new TgiReference(0x53B5DA39AD99D164, 0x76BCF80C, 0));
        resource.MaterialVariant.Should().Be(0xF4BD1CE9);
        resource.ModlRef.Should().Be(new TgiReference(0x53B5DA39AD99D164, 0x01661233, 0));
        resource.SwatchGrouping.Should().Be(0xDF14B07515F8562F);
        resource.Colors.Colors.Should().Equal(0xFFBD2113u, 0xFF234C0Eu);
        resource.Unknown1.Should().Be(2);
        resource.Unknown2.Should().Be(1.0f);
        resource.Unknown3.Should().Be(0);
        resource.Unknown4.Should().Be(1);

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var resource = new DecoTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Version.Should().Be(DecoTrimResource.SupportedVersion);
        resource.CommonBlock.Should().NotBeNull();
        resource.TrimRef.Should().Be(TgiReference.Empty);
        resource.MaterialVariant.Should().Be(0);
        resource.ModlRef.Should().Be(TgiReference.Empty);
        resource.SwatchGrouping.Should().Be(0);
        resource.Colors.Count.Should().Be(0);
        resource.Unknown1.Should().Be(0);
        resource.Unknown2.Should().Be(0f);
        resource.Unknown3.Should().Be(0);
        resource.Unknown4.Should().Be(0);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new DecoTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new DecoTrimResource(TestKey, data);

        parsed.Version.Should().Be(7);
        parsed.Colors.Count.Should().Be(0);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EditFields_SerializesAndReparses()
    {
        var resource = new DecoTrimResource(TestKey, BuildSample());
        resource.CommonBlock.Price = 99;
        resource.TrimRef = new TgiReference(0x1111111122222222, 0xAAAAAAAA, 0xBBBBBBBB);
        resource.MaterialVariant = 0xABCDEF01;
        resource.ModlRef = new TgiReference(0x3333333344444444, 0xCCCCCCCC, 0xDDDDDDDD);
        resource.SwatchGrouping = 0x1234567890ABCDEF;
        resource.Colors.Clear();
        resource.Colors.Add(0xFF00AA55);
        resource.Unknown1 = 7;
        resource.Unknown2 = 2.5f;
        resource.Unknown3 = 0xDEADBEEF;
        resource.Unknown4 = 0x7F;

        var data = resource.Data.ToArray();
        var parsed = new DecoTrimResource(TestKey, data);

        parsed.CommonBlock.Price.Should().Be(99);
        parsed.TrimRef.Should().Be(new TgiReference(0x1111111122222222, 0xAAAAAAAA, 0xBBBBBBBB));
        parsed.MaterialVariant.Should().Be(0xABCDEF01);
        parsed.ModlRef.Should().Be(new TgiReference(0x3333333344444444, 0xCCCCCCCC, 0xDDDDDDDD));
        parsed.SwatchGrouping.Should().Be(0x1234567890ABCDEF);
        parsed.Colors.Colors.Should().Equal(0xFF00AA55u);
        parsed.Unknown1.Should().Be(7);
        parsed.Unknown2.Should().Be(2.5f);
        parsed.Unknown3.Should().Be(0xDEADBEEF);
        parsed.Unknown4.Should().Be(0x7F);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_NewerVersion_IsRefused()
    {
        var data = BuildSample(version: 8);

        var act = () => new DecoTrimResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>()
            .Which.Version.Should().Be(8);
    }

    [Fact]
    public void Parse_OlderVersion_IsRefused()
    {
        var data = BuildSample(version: 6);

        var act = () => new DecoTrimResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>()
            .Which.Version.Should().Be(6);
    }

    [Fact]
    public void Serialize_UnverifiedVersion_IsRefused()
    {
        var resource = new DecoTrimResource(TestKey, BuildSample()) { Version = 6 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(TailSize)]
    [InlineData(TailSize + 9)]
    [InlineData(TailSize + 9 + 30)]
    public void Parse_TruncatedTail_IsRejected(int missingBytes)
    {
        var data = BuildSample();
        var truncated = data[..^missingBytes];

        var act = () => new DecoTrimResource(TestKey, truncated);

        act.Should().Throw<ResourceFormatException>().WithMessage("*truncated*");
    }

    [Fact]
    public void Parse_ColorCountBeyondData_IsRejected()
    {
        var data = BuildSample();
        // The colour count byte sits before the two colours and the 13-byte tail.
        data[^(TailSize + 9)] = 0xFF;

        var act = () => new DecoTrimResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*truncated*");
    }

    [Fact]
    public void Parse_BytesAfterLastField_AreRejectedNotDropped()
    {
        var data = BuildSample();
        byte[] extended = [.. data, 0xAB];

        var act = () => new DecoTrimResource(TestKey, extended);

        act.Should().Throw<ResourceFormatException>().WithMessage("*1 byte*after*");
    }

    [Fact]
    public void Serialize_TooManyColors_IsRefused()
    {
        var resource = new DecoTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i <= byte.MaxValue; i++)
            resource.Colors.Add(0xFF000000u + (uint)i);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*at most 255*");
    }

    [Fact]
    public void Registry_ResolvesTypeIdToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(0x13CF0ED2).Should().Be<DecoTrimResourceFactory>();
        DecoTrimResource.TypeId.Should().Be(0x13CF0ED2);
    }

    [Fact]
    public void Factory_CreateAndCreateEmpty_ReturnDecoTrimResource()
    {
        var factory = new DecoTrimResourceFactory();

        factory.Create(TestKey, BuildSample()).Should().BeOfType<DecoTrimResource>()
            .Which.Key.Should().Be(TestKey);
        factory.CreateEmpty(TestKey).Should().BeOfType<DecoTrimResource>()
            .Which.Version.Should().Be(7);
    }
}
