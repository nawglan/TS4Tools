using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="CfltResource"/>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs
/// - CFLT is a simple catalog type for floor trim
/// - Type ID: 0x84C23219
/// - Structure: Version + CatalogCommon + TrimRef + MaterialVariant + ModlRef + SwatchGrouping + Colors + Unk02
/// </summary>
public class CfltResourceTests
{
    private static readonly ResourceKey TestKey = new(CfltResource.TypeId, 0, 0);

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var cflt = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);

        cflt.Version.Should().Be(SimpleCatalogResource.DefaultVersion);
        cflt.CommonBlock.Should().NotBeNull();
        cflt.CommonBlock.Price.Should().Be(0);
        cflt.TrimRef.Should().Be(TgiReference.Empty);
        cflt.ModlRef.Should().Be(TgiReference.Empty);
        cflt.MaterialVariant.Should().Be(0);
        cflt.SwatchGrouping.Should().Be(0);
        cflt.Colors.Count.Should().Be(0);
        cflt.Unk02.Should().Be(0);
    }

    [Fact]
    public void RoundTrip_EmptyResource_PreservesData()
    {
        // Create resource
        var original = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.CommonBlock.Price = 75;
        original.CommonBlock.NameHash = 0xCAFEBABE;
        original.MaterialVariant = 0xABCDEF01;
        original.SwatchGrouping = 0x1234567890ABCDEF;
        original.Unk02 = 0x12345678;

        // Serialize
        var data = original.Data.ToArray();

        // Parse
        var parsed = new CfltResource(TestKey, data);

        // Verify
        parsed.Version.Should().Be(original.Version);
        parsed.CommonBlock.Price.Should().Be(75);
        parsed.CommonBlock.NameHash.Should().Be(0xCAFEBABE);
        parsed.MaterialVariant.Should().Be(0xABCDEF01);
        parsed.SwatchGrouping.Should().Be(0x1234567890ABCDEF);
        parsed.Unk02.Should().Be(0x12345678);
    }

    [Fact]
    public void RoundTrip_WithTgiReferences_PreservesReferences()
    {
        var original = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.TrimRef = new TgiReference(0x1111111122222222, 0xAAAAAAAA, 0xBBBBBBBB);
        original.ModlRef = new TgiReference(0x3333333344444444, 0xCCCCCCCC, 0xDDDDDDDD);

        var data = original.Data.ToArray();
        var parsed = new CfltResource(TestKey, data);

        parsed.TrimRef.Instance.Should().Be(0x1111111122222222);
        parsed.TrimRef.Type.Should().Be(0xAAAAAAAA);
        parsed.TrimRef.Group.Should().Be(0xBBBBBBBB);

        parsed.ModlRef.Instance.Should().Be(0x3333333344444444);
        parsed.ModlRef.Type.Should().Be(0xCCCCCCCC);
        parsed.ModlRef.Group.Should().Be(0xDDDDDDDD);
    }

    [Fact]
    public void RoundTrip_WithColors_PreservesColors()
    {
        var original = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Colors.Add(0xFFAA5500);
        original.Colors.Add(0xFF00AA55);

        var data = original.Data.ToArray();
        var parsed = new CfltResource(TestKey, data);

        parsed.Colors.Count.Should().Be(2);
        parsed.Colors[0].Should().Be(0xFFAA5500);
        parsed.Colors[1].Should().Be(0xFF00AA55);
    }

    [Fact]
    public void RoundTrip_FullResource_ByteForByte()
    {
        var original = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Common block fields
        original.CommonBlock.Price = 999;
        original.CommonBlock.NameHash = 0x11223344;
        original.CommonBlock.DescriptionHash = 0x55667788;
        original.CommonBlock.ThumbnailHash = 0xAABBCCDDEEFF0011;
        original.CommonBlock.DevCategoryFlags = 0x42;
        original.CommonBlock.PackId = 10;

        // Type-specific fields
        original.TrimRef = new TgiReference(0xABCDEF0123456789, 0x11111111, 0x22222222);
        original.MaterialVariant = 0xFEDCBA98;
        original.ModlRef = new TgiReference(0x9876543210FEDCBA, 0x33333333, 0x44444444);
        original.SwatchGrouping = 0x0123456789ABCDEF;
        original.Unk02 = 0xDEADBEEF;

        original.Colors.Add(0xFF112233);
        original.CommonBlock.Tags.Add(0x00001234);

        // Serialize twice and compare
        var data1 = original.Data.ToArray();
        var parsed = new CfltResource(TestKey, data1);
        var data2 = parsed.Data.ToArray();

        data2.Should().BeEquivalentTo(data1, "round-trip should produce identical bytes");
    }

    [Fact]
    public void Factory_Create_ReturnsCorrectType()
    {
        var factory = new CfltResourceFactory();
        var resource = factory.Create(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Should().BeOfType<CfltResource>();
        ((CfltResource)resource).Key.Should().Be(TestKey);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsResourceWithDefaults()
    {
        var factory = new CfltResourceFactory();
        var resource = factory.CreateEmpty(TestKey) as CfltResource;

        resource.Should().NotBeNull();
        resource!.Version.Should().Be(SimpleCatalogResource.DefaultVersion);
        resource.TrimRef.Should().Be(TgiReference.Empty);
    }

    [Fact]
    public void Cflt_TrailingBytes_AreStillAccepted()
    {
        // Legacy CFLT (CFLTResource.cs lines 115-126) ignores bytes after Unk02. The exact-length rule of the types
        // legacy never handled (e.g. PlatformTrimResource) must not reach it.
        var plain = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty).Data.ToArray();
        byte[] data = [.. plain, 0xAA];

        var act = () => new CfltResource(TestKey, data);

        act.Should().NotThrow();
    }

    [Fact]
    public void Serialize_TooManyColors_IsRefused()
    {
        // ColorList stores its count in one byte; legacy refuses more than 255 (Convert.ToByte in WriteListCount).
        var cflt = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i <= ColorList.MaxCount; i++)
            cflt.Colors.Add((uint)i);

        FluentActions.Invoking(() => cflt.Data).Should().Throw<InvalidOperationException>().WithMessage("*at most 255*");
    }

    /// <summary>A simple catalog type that sets only a minimum version, which no game wrapper does today.</summary>
    private sealed class MinOnlyCatalog(ResourceKey key, ReadOnlyMemory<byte> data) : SimpleCatalogResource(key, data)
    {
        protected override uint? MinSupportedVersion => 5;
        protected override void ParseTypeSpecific(ReadOnlySpan<byte> data, ref int offset) { }
        protected override void SerializeTypeSpecific(Span<byte> buffer, ref int offset) { }
        protected override int GetTypeSpecificSerializedSize() => 0;
    }

    [Fact]
    public void Parse_BelowMinimumWithNoMaximum_NamesTheMinimum()
    {
        var data = new MinOnlyCatalog(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 5 }.Data.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 4);

        var act = () => new MinOnlyCatalog(TestKey, data);

        var ex = act.Should().Throw<UnsupportedResourceVersionException>().Which;
        ex.Message.Should().Contain("older than the lowest version").And.Contain("0x5");
        ex.MaxSupportedVersion.Should().Be(uint.MaxValue, "the type has no upper bound");
    }

    [Fact]
    public void Parse_EmptyData_CreatesDefaults()
    {
        // TypedResource treats empty data as a new resource, so the length guard below never sees zero bytes.
        var act = () => new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Parse_ShorterThanVersion_IsResourceFormatException(int length)
    {
        var act = () => new CfltResource(TestKey, new byte[length].AsMemory());

        act.Should().Throw<ResourceFormatException>().WithMessage("*too short for its version*");
    }

    /// <summary>
    /// Every cut inside the common block must surface as malformed data. Single-byte reads in CatalogCommon throw
    /// IndexOutOfRangeException rather than ArgumentOutOfRangeException: the product-style count and PackOptions
    /// (common version 10+), and Unused2/Unused3 (common version below 10, CatalogCommon.cs lines 186-193).
    /// </summary>
    [Theory]
    [InlineData(11u, (byte)0)]
    [InlineData(9u, (byte)0)]
    [InlineData(9u, (byte)1)] // Unused2 > 0, so Unused3 is read too
    public void Parse_TruncatedInsideCommonBlock_IsResourceFormatException(uint commonVersion, byte unused2)
    {
        var cflt = new CfltResource(TestKey, ReadOnlyMemory<byte>.Empty);
        cflt.CommonBlock.CommonBlockVersion = commonVersion;
        cflt.CommonBlock.Unused2 = unused2;
        var full = cflt.Data.ToArray();
        int commonEnd = 4 + cflt.CommonBlock.GetSerializedSize();

        // The full resource parses, so every failure below comes from the cut.
        new CfltResource(TestKey, full).CommonBlock.CommonBlockVersion.Should().Be(commonVersion);

        for (int length = 5; length < commonEnd; length++)
        {
            var act = () => new CfltResource(TestKey, full.AsMemory(0, length));

            act.Should().Throw<ResourceFormatException>($"data cut to {length} bytes ends inside the common block")
                .WithMessage("*truncated inside its catalog common block*");
        }
    }
}
