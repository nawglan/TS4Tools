using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="WallTrimResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for type 0xFE33068E, so there is no legacy file to port.
/// - Modelled on legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 115-145
///   (version + CatalogCommon + TrimRef + MaterialVariant + ModlRef + SwatchGrouping + Colors), which this type
///   shares as its prefix, and on CatalogCommon.cs for the common block.
/// - Field names follow the Sims4Studio "WallTrimResource" dump; the layout was verified against game data.
/// - Structure (resource version 7): Version + CatalogCommon + TrimRef + MaterialVariant + ModlRef + SwatchGrouping
///   + Colors + Unknown1 (S4S U1) + AuralMaterialsVersion + AuralMaterials1-3 + ObjectCatalogRef
///   (S4S ObjectCatalogKey1) + FenceRef (S4S FenceKey). The part after Colors is exactly 52 bytes.
/// </summary>
public class WallTrimResourceTests
{
    private const int TailSize = 52;

    private static readonly ResourceKey TestKey = new(WallTrimResource.TypeId, 0, 0x180FF);

    /// <summary>
    /// Builds the resource byte by byte: version, a CatalogCommon written by its own writer, then the type-specific
    /// fields with the values of game resource FE33068E:00000000:00000000000180FF.
    /// </summary>
    private static byte[] BuildSample(uint version = 7)
    {
        var common = new CatalogCommon { NameHash = 0x11223344, Price = 15 };
        var commonBytes = new byte[common.GetSerializedSize()];
        common.WriteTo(commonBytes).Should().Be(commonBytes.Length);

        byte[] tail =
        [
            // TrimRef (ITG): instance 0x6A949AA2B5EB0336, type 0x76BCF80C, group 0
            0x36, 0x03, 0xEB, 0xB5, 0xA2, 0x9A, 0x94, 0x6A, 0x0C, 0xF8, 0xBC, 0x76, 0x00, 0x00, 0x00, 0x00,
            // MaterialVariant 0xF4BD1CE9
            0xE9, 0x1C, 0xBD, 0xF4,
            // ModlRef (ITG): instance 0x6A949AA2B5EB0336, type 0x01661233, group 0
            0x36, 0x03, 0xEB, 0xB5, 0xA2, 0x9A, 0x94, 0x6A, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00,
            // SwatchGrouping 0x180FE
            0xFE, 0x80, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
            // Colors: count 1, 0xFF78644B
            0x01, 0x4B, 0x64, 0x78, 0xFF,
            // Unknown1 2
            0x02, 0x00, 0x00, 0x00,
            // AuralMaterialsVersion 1
            0x01, 0x00, 0x00, 0x00,
            // AuralMaterials1 0xEE22066E, AuralMaterials2 and 3 0x811C9DC5 (empty FNV-32)
            0x6E, 0x06, 0x22, 0xEE, 0xC5, 0x9D, 0x1C, 0x81, 0xC5, 0x9D, 0x1C, 0x81,
            // ObjectCatalogRef (ITG): instance 0x17B94, type 0xC0DB5AE7, group 0
            0x94, 0x7B, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0xE7, 0x5A, 0xDB, 0xC0, 0x00, 0x00, 0x00, 0x00,
            // FenceRef: all zero
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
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

        var resource = new WallTrimResource(TestKey, data);

        resource.Version.Should().Be(7);
        resource.CommonBlock.NameHash.Should().Be(0x11223344);
        resource.CommonBlock.Price.Should().Be(15);
        resource.TrimRef.Should().Be(new TgiReference(0x6A949AA2B5EB0336, 0x76BCF80C, 0));
        resource.MaterialVariant.Should().Be(0xF4BD1CE9);
        resource.ModlRef.Should().Be(new TgiReference(0x6A949AA2B5EB0336, 0x01661233, 0));
        resource.SwatchGrouping.Should().Be(0x180FE);
        resource.Colors.Colors.Should().Equal(0xFF78644Bu);
        resource.Unknown1.Should().Be(2);
        resource.AuralMaterialsVersion.Should().Be(1);
        resource.AuralMaterials1.Should().Be(0xEE22066E);
        resource.AuralMaterials2.Should().Be(0x811C9DC5);
        resource.AuralMaterials3.Should().Be(0x811C9DC5);
        resource.ObjectCatalogRef.Should().Be(new TgiReference(0x17B94, 0xC0DB5AE7, 0));
        resource.FenceRef.Should().Be(TgiReference.Empty);

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var resource = new WallTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Version.Should().Be(WallTrimResource.SupportedVersion);
        resource.CommonBlock.Should().NotBeNull();
        resource.TrimRef.Should().Be(TgiReference.Empty);
        resource.MaterialVariant.Should().Be(0);
        resource.ModlRef.Should().Be(TgiReference.Empty);
        resource.SwatchGrouping.Should().Be(0);
        resource.Colors.Count.Should().Be(0);
        resource.Unknown1.Should().Be(0);
        resource.AuralMaterialsVersion.Should().Be(1);
        resource.AuralMaterials1.Should().Be(CatalogCommon.FnvOffsetBasis);
        resource.AuralMaterials2.Should().Be(CatalogCommon.FnvOffsetBasis);
        resource.AuralMaterials3.Should().Be(CatalogCommon.FnvOffsetBasis);
        resource.ObjectCatalogRef.Should().Be(TgiReference.Empty);
        resource.FenceRef.Should().Be(TgiReference.Empty);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new WallTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new WallTrimResource(TestKey, data);

        parsed.Version.Should().Be(7);
        parsed.Colors.Count.Should().Be(0);
        parsed.AuralMaterials1.Should().Be(CatalogCommon.FnvOffsetBasis);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EditFields_SerializesAndReparses()
    {
        var resource = new WallTrimResource(TestKey, BuildSample());
        resource.CommonBlock.Price = 99;
        resource.TrimRef = new TgiReference(0x1111111122222222, 0xAAAAAAAA, 0xBBBBBBBB);
        resource.MaterialVariant = 0xABCDEF01;
        resource.ModlRef = new TgiReference(0x3333333344444444, 0xCCCCCCCC, 0xDDDDDDDD);
        resource.SwatchGrouping = 0x1234567890ABCDEF;
        resource.Colors.Add(0xFF00AA55);
        resource.Unknown1 = 7;
        resource.AuralMaterialsVersion = 1;
        resource.AuralMaterials1 = 0x01020304;
        resource.AuralMaterials2 = 0x05060708;
        resource.AuralMaterials3 = 0x090A0B0C;
        resource.ObjectCatalogRef = new TgiReference(0x5555555566666666, 0xEEEEEEEE, 0x12121212);
        resource.FenceRef = new TgiReference(0x7777777788888888, 0x0418FE2A, 0x34343434);

        var data = resource.Data.ToArray();
        var parsed = new WallTrimResource(TestKey, data);

        parsed.CommonBlock.Price.Should().Be(99);
        parsed.TrimRef.Should().Be(new TgiReference(0x1111111122222222, 0xAAAAAAAA, 0xBBBBBBBB));
        parsed.MaterialVariant.Should().Be(0xABCDEF01);
        parsed.ModlRef.Should().Be(new TgiReference(0x3333333344444444, 0xCCCCCCCC, 0xDDDDDDDD));
        parsed.SwatchGrouping.Should().Be(0x1234567890ABCDEF);
        parsed.Colors.Colors.Should().Equal(0xFF78644Bu, 0xFF00AA55u);
        parsed.Unknown1.Should().Be(7);
        parsed.AuralMaterialsVersion.Should().Be(1);
        parsed.AuralMaterials1.Should().Be(0x01020304);
        parsed.AuralMaterials2.Should().Be(0x05060708);
        parsed.AuralMaterials3.Should().Be(0x090A0B0C);
        parsed.ObjectCatalogRef.Should().Be(new TgiReference(0x5555555566666666, 0xEEEEEEEE, 0x12121212));
        parsed.FenceRef.Should().Be(new TgiReference(0x7777777788888888, 0x0418FE2A, 0x34343434));
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_NewerVersion_IsRefused()
    {
        var data = BuildSample(version: 8);

        var act = () => new WallTrimResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>()
            .Which.Version.Should().Be(8);
    }

    [Fact]
    public void Parse_OlderVersion_IsRefused()
    {
        var data = BuildSample(version: 6);

        var act = () => new WallTrimResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>()
            .Which.Version.Should().Be(6);
    }

    [Fact]
    public void Serialize_UnverifiedVersion_IsRefused()
    {
        var resource = new WallTrimResource(TestKey, BuildSample()) { Version = 6 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(TailSize)]
    [InlineData(TailSize + 5)]
    [InlineData(TailSize + 5 + 30)]
    public void Parse_TruncatedTail_IsRejected(int missingBytes)
    {
        var data = BuildSample();
        var truncated = data[..^missingBytes];

        var act = () => new WallTrimResource(TestKey, truncated);

        act.Should().Throw<ResourceFormatException>().WithMessage("*truncated*");
    }

    [Fact]
    public void Parse_ColorCountBeyondData_IsRejected()
    {
        var data = BuildSample();
        // The colour count byte sits before the single colour and the 52-byte tail.
        data[^(TailSize + 5)] = 0xFF;

        var act = () => new WallTrimResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*truncated*");
    }

    [Fact]
    public void Parse_BytesAfterLastField_AreRejectedNotDropped()
    {
        var data = BuildSample();
        byte[] extended = [.. data, 0xAB];

        var act = () => new WallTrimResource(TestKey, extended);

        act.Should().Throw<ResourceFormatException>().WithMessage("*1 byte*after*");
    }

    [Fact]
    public void Serialize_TooManyColors_IsRefused()
    {
        var resource = new WallTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i <= byte.MaxValue; i++)
            resource.Colors.Add(0xFF000000u + (uint)i);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*at most 255*");
    }

    [Fact]
    public void Registry_ResolvesTypeIdToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(0xFE33068E).Should().Be<WallTrimResourceFactory>();
        WallTrimResource.TypeId.Should().Be(0xFE33068E);
    }

    [Fact]
    public void Factory_CreateAndCreateEmpty_ReturnWallTrimResource()
    {
        var factory = new WallTrimResourceFactory();

        factory.Create(TestKey, BuildSample()).Should().BeOfType<WallTrimResource>()
            .Which.Key.Should().Be(TestKey);
        factory.CreateEmpty(TestKey).Should().BeOfType<WallTrimResource>()
            .Which.Version.Should().Be(7);
    }
}
