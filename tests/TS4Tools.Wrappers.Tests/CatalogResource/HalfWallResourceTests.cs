using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="HalfWallResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for type 0x9151E6BC, so there is no legacy parser to port. The only legacy mention
///   is the tag: legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 167 (CWST, .wallstyle).
/// - The layout follows the legacy simple catalog pattern (version + CatalogCommon + fields):
///   legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145 and CatalogCommon.cs
///   lines 342-389 (common block).
/// - Field names follow Sims4Studio (F1, Height, WallPattern, PoolTrim); the layout was verified with byte analysis
///   against the installed game.
/// - Type ID: 0x9151E6BC, resource version 1.
/// - Structure: Version + CatalogCommon + Unknown1 (float32) + Height (float32) + WallPatternRef (ITG)
///   + PoolTrimRef (ITG).
/// The fixtures rebuild that layout from field values; no game file is embedded.
/// </summary>
public class HalfWallResourceTests
{
    private const uint WallPatternType = 0xD5F0F921;
    private const uint PoolTrimType = 0xA5DFFCF3;

    private static readonly ResourceKey TestKey = new(HalfWallResource.TypeId, 0, 0x16E76);

    /// <summary>Tail of a version 1 resource (40 bytes).</summary>
    private static readonly byte[] SampleTail =
    [
        0x00, 0x00, 0x00, 0x00, // Unknown1 0.0
        0x00, 0x00, 0xC0, 0x3F, // Height 1.5
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x21, 0xF9, 0xF0, 0xD5, 0x00, 0x00, 0x00, 0x00, // WallPatternRef
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xF3, 0xFC, 0xDF, 0xA5, 0x00, 0x00, 0x00, 0x00, // PoolTrimRef
    ];

    /// <summary>Version (uint32) followed by a CatalogCommon block written by its own writer.</summary>
    private static List<byte> Header(uint version)
    {
        var common = new CatalogCommon { NameHash = 0x5FEAC3CA, DescriptionHash = 0x3855E483, Price = 30, DevCategoryFlags = 0x80 };
        common.Tags.Add(0x5A1);
        var buffer = new byte[common.GetSerializedSize()];
        common.WriteTo(buffer);
        var bytes = new List<byte>(BitConverter.GetBytes(version));
        bytes.AddRange(buffer);
        return bytes;
    }

    private static byte[] Sample(uint version = HalfWallResource.SupportedVersion)
    {
        var bytes = Header(version);
        bytes.AddRange(SampleTail);
        return bytes.ToArray();
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsEveryFieldAndRoundTripsByteIdentical()
    {
        SampleTail.Length.Should().Be(40);
        var bytes = Sample();

        var wall = new HalfWallResource(TestKey, bytes);

        wall.Version.Should().Be(1);
        wall.CommonBlock.NameHash.Should().Be(0x5FEAC3CA);
        wall.CommonBlock.Price.Should().Be(30);
        wall.Unknown1.Should().Be(0f);
        wall.Height.Should().Be(1.5f);
        wall.WallPatternRef.Should().Be(new TgiReference(0, WallPatternType, 0));
        wall.PoolTrimRef.Should().Be(new TgiReference(0, PoolTrimType, 0));
        wall.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Parse_NonZeroUnknown1_RoundTripsBitExactly()
    {
        var bytes = Sample();
        int tail = bytes.Length - SampleTail.Length;
        // 0x80000000 is negative zero: equal to 0.0 as a float, so only the bit pattern tells them apart.
        bytes[tail + 3] = 0x80;

        var wall = new HalfWallResource(TestKey, bytes);

        BitConverter.SingleToUInt32Bits(wall.Unknown1).Should().Be(0x80000000);
        wall.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var wall = new HalfWallResource(TestKey, ReadOnlyMemory<byte>.Empty);

        wall.Version.Should().Be(HalfWallResource.SupportedVersion);
        wall.CommonBlock.Should().NotBeNull();
        wall.Unknown1.Should().Be(0f);
        wall.Height.Should().Be(0f);
        wall.WallPatternRef.Should().Be(TgiReference.Empty);
        wall.PoolTrimRef.Should().Be(TgiReference.Empty);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new HalfWallResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new HalfWallResource(TestKey, data);

        parsed.Version.Should().Be(HalfWallResource.SupportedVersion);
        parsed.Height.Should().Be(0f);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenSerialize_ReparsesEditedValues()
    {
        var wall = new HalfWallResource(TestKey, Sample());
        wall.Unknown1 = 0.25f;
        wall.Height = 2.5f;
        wall.WallPatternRef = new TgiReference(0x1122334455667788, WallPatternType, 0);
        wall.PoolTrimRef = new TgiReference(0x8877665544332211, PoolTrimType, 0x80000000);

        var data = wall.Data.ToArray();
        var parsed = new HalfWallResource(TestKey, data);

        data.Length.Should().Be(Sample().Length);
        parsed.Unknown1.Should().Be(0.25f);
        parsed.Height.Should().Be(2.5f);
        parsed.WallPatternRef.Should().Be(new TgiReference(0x1122334455667788, WallPatternType, 0));
        parsed.PoolTrimRef.Should().Be(new TgiReference(0x8877665544332211, PoolTrimType, 0x80000000));
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_VersionAboveSupported_IsRefused()
    {
        var bytes = Sample(HalfWallResource.SupportedVersion + 1);

        var act = () => new HalfWallResource(TestKey, bytes);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_VersionAboveSupported_IsRefused()
    {
        var wall = new HalfWallResource(TestKey, Sample());
        wall.Version = HalfWallResource.SupportedVersion + 1;

        FluentActions.Invoking(() => wall.Data).Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(1)] // inside the pool trim reference
    [InlineData(20)] // inside the wall pattern reference
    [InlineData(38)] // inside Unknown1
    [InlineData(40)] // whole tail missing
    public void Parse_TruncatedTail_ThrowsFormatException(int missing)
    {
        var bytes = Sample()[..^missing];

        var act = () => new HalfWallResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_BytesAfterLastField_ThrowsFormatException()
    {
        byte[] bytes = [.. Sample(), 0x00];

        var act = () => new HalfWallResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>().WithMessage("*after the last field*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(HalfWallResource.TypeId).Should().Be<HalfWallResourceFactory>();
        HalfWallResource.TypeId.Should().Be(0x9151E6BC);
    }

    [Fact]
    public void Factory_CreatesResource()
    {
        var factory = new HalfWallResourceFactory();

        factory.Create(TestKey, Sample()).Should().BeOfType<HalfWallResource>();
        factory.CreateEmpty(TestKey).Should().BeOfType<HalfWallResource>()
            .Which.Version.Should().Be(HalfWallResource.SupportedVersion);
    }
}
