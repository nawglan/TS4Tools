using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="PlatformTrimResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no handler for 0x99C07284 (Sims4Studio "PlatformResource").
/// - The layout is CFLT field for field: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs
///   lines 115-145 (Version + CatalogCommon + TrimRef + MaterialVariant + ModlRef + SwatchGrouping + Colors + Unk02).
/// - Layout verified against game data: every resource is version 7 and ends exactly after the last field. With no
///   legacy reader to stay compatible with, other versions and other lengths are refused.
/// </summary>
public class PlatformTrimResourceTests
{
    private static readonly ResourceKey TestKey = new(PlatformTrimResource.TypeId, 0, 0x3FB57);

    private static byte[] Sample(int colorCount = 2)
    {
        var sample = new PlatformTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i < colorCount; i++)
            sample.Colors.Add(0xFF000000u + (uint)i);
        return sample.Data.ToArray();
    }

    /// <summary>
    /// The values are those of a game resource as Sims4Studio shows them (TrimKey, MaterialVariant, ModelKey,
    /// PrototypeId, SwatchColors, U1).
    /// </summary>
    [Fact]
    public void Parse_GameLayout_ReadsFieldsAndRoundTrips()
    {
        var common = new CatalogCommon();
        var commonBytes = new byte[common.GetSerializedSize()];
        common.WriteTo(commonBytes);
        byte[] data =
        [
            0x07, 0x00, 0x00, 0x00, // version
            .. commonBytes,
            0x59, 0xC1, 0x7B, 0x82, 0xDA, 0x2A, 0x17, 0xAC, 0x0C, 0xF8, 0xBC, 0x76, 0x00, 0x00, 0x00, 0x00, // TRIM key (ITG)
            0xD6, 0xF5, 0x5C, 0xDE, // material variant
            0x59, 0xC1, 0x7B, 0x82, 0xDA, 0x2A, 0x17, 0xAC, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, // MODL key (ITG)
            0x5F, 0xE8, 0x33, 0x89, 0xCE, 0x20, 0xA7, 0xEA, // swatch grouping
            0x02, 0x4B, 0x64, 0x78, 0xFF, 0xC2, 0xC2, 0xC2, 0xFF, // two colours
            0x01, 0x00, 0x00, 0x00, // U1
        ];

        var registry = ResourceHandlerRegistry.CreateDefault();
        var resource = registry.CreateResource(TestKey, data, alwaysDefault: false);

        var platform = resource.Should().BeOfType<PlatformTrimResource>().Subject;
        platform.Version.Should().Be(7u);
        platform.TrimRef.Should().Be(new TgiReference(0xAC172ADA827BC159, 0x76BCF80C, 0));
        platform.MaterialVariant.Should().Be(0xDE5CF5D6u);
        platform.ModlRef.Should().Be(new TgiReference(0xAC172ADA827BC159, 0x01661233, 0));
        platform.SwatchGrouping.Should().Be(0xEAA720CE8933E85FUL);
        platform.Colors.Count.Should().Be(2);
        platform.Unknown1.Should().Be(1u);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CreateEmpty_IsWritableAtSupportedVersion()
    {
        var data = new PlatformTrimResourceFactory().CreateEmpty(TestKey).Data.ToArray();

        BinaryPrimitives.ReadUInt32LittleEndian(data).Should().Be(PlatformTrimResource.SupportedVersion);
        new PlatformTrimResource(TestKey, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_TrailingBytes_AreRefused()
    {
        // Writing the resource back would drop bytes after U1, so they are refused.
        byte[] data = [.. Sample(), 0xAA, 0xBB, 0xCC, 0xDD];

        var act = () => new PlatformTrimResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*4 byte(s) after the last field*");
    }

    [Theory]
    [InlineData(1)]  // inside U1
    [InlineData(5)]  // inside the colour values
    [InlineData(20)] // before the colour count
    public void Parse_Truncated_IsResourceFormatException(int cut)
    {
        var full = Sample();

        var act = () => new PlatformTrimResource(TestKey, full.AsMemory(0, full.Length - cut));

        act.Should().Throw<ResourceFormatException>().WithMessage("*truncated*");
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(8u)]
    public void Parse_UnverifiedVersion_IsRefused(uint version)
    {
        var data = Sample();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new PlatformTrimResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(8u)]
    public void Serialize_UnverifiedVersion_IsNotWritten(uint version)
    {
        var platform = new PlatformTrimResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = version };

        FluentActions.Invoking(() => platform.Data).Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Fact]
    public void Serialize_TooManyColors_IsRefused()
    {
        var platform = new PlatformTrimResource(TestKey, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i <= ColorList.MaxCount; i++)
            platform.Colors.Add((uint)i);

        FluentActions.Invoking(() => platform.Data).Should().Throw<InvalidOperationException>().WithMessage("*at most 255*");
    }

    [Fact]
    public void Registry_ResolvesTypeIdToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(0x99C07284).Should().Be<PlatformTrimResourceFactory>();
        PlatformTrimResource.TypeId.Should().Be(0x99C07284);
    }
}
