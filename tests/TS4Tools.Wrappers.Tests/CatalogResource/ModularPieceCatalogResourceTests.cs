using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="ModularPieceCatalogResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for type 0xA0451CBD, so there is no legacy parser to port. The only legacy mention
///   is the tag: legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 181 (CPMP, .bnry).
/// - The layout follows the legacy simple catalog pattern (version + CatalogCommon + fields):
///   legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145 and CatalogCommon.cs
///   lines 342-389 (common block; the game stores this type with common block versions 9 and 11). The aural
///   materials block has the layout of AbstractCatalogResource.cs lines 497-500.
/// - Field names follow Sims4Studio; its "PreviewTexture" is derived from the common block's thumbnail hash and is
///   not a stored field. The layout was verified with byte analysis against the installed game.
/// - Type ID: 0xA0451CBD, resource version 4.
/// - Structure: Version + CatalogCommon + aural materials (4 x u32) + Model1Ref (ITG) + Model2Ref (ITG).
/// The fixtures rebuild that layout from field values; no game file is embedded.
/// </summary>
public class ModularPieceCatalogResourceTests
{
    private const uint ModlType = 0x01661233;

    private static readonly ResourceKey TestKey = new(ModularPieceCatalogResource.TypeId, 0, 0x9BA);

    /// <summary>Tail of a version 4 resource (48 bytes).</summary>
    private static readonly byte[] SampleTail =
    [
        0x01, 0x00, 0x00, 0x00, // AuralMaterialsVersion 1
        0xC5, 0x9D, 0x1C, 0x81, // AuralMaterials1 0x811C9DC5
        0xC5, 0x9D, 0x1C, 0x81, // AuralMaterials2 0x811C9DC5
        0xC5, 0x9D, 0x1C, 0x81, // AuralMaterials3 0x811C9DC5
        0x93, 0x62, 0xDA, 0x93, 0x82, 0x53, 0xDF, 0x25, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, // Model1Ref
        0xFA, 0xE1, 0x49, 0x10, 0xAF, 0x48, 0xF3, 0x39, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, // Model2Ref
    ];

    /// <summary>Version (uint32) followed by a CatalogCommon block written by its own writer.</summary>
    private static List<byte> Header(uint version, uint commonBlockVersion)
    {
        var common = new CatalogCommon
        {
            CommonBlockVersion = commonBlockVersion,
            Price = 120,
            ThumbnailHash = 0xB9BA8EAFD8B92EAE,
            DevCategoryFlags = 0x80,
        };
        var buffer = new byte[common.GetSerializedSize()];
        common.WriteTo(buffer);
        var bytes = new List<byte>(BitConverter.GetBytes(version));
        bytes.AddRange(buffer);
        return bytes;
    }

    private static byte[] Sample(uint version = ModularPieceCatalogResource.SupportedVersion, uint commonBlockVersion = 9)
    {
        var bytes = Header(version, commonBlockVersion);
        bytes.AddRange(SampleTail);
        return bytes.ToArray();
    }

    [Theory]
    [InlineData(9u)]
    [InlineData(11u)]
    public void Parse_LiteralLayout_ReadsEveryFieldAndRoundTripsByteIdentical(uint commonBlockVersion)
    {
        SampleTail.Length.Should().Be(48);
        var bytes = Sample(commonBlockVersion: commonBlockVersion);

        var piece = new ModularPieceCatalogResource(TestKey, bytes);

        piece.Version.Should().Be(4);
        piece.CommonBlock.CommonBlockVersion.Should().Be(commonBlockVersion);
        piece.CommonBlock.Price.Should().Be(120);
        piece.CommonBlock.ThumbnailHash.Should().Be(0xB9BA8EAFD8B92EAE);
        piece.AuralMaterialsVersion.Should().Be(1);
        piece.AuralMaterials1.Should().Be(0x811C9DC5);
        piece.AuralMaterials2.Should().Be(0x811C9DC5);
        piece.AuralMaterials3.Should().Be(0x811C9DC5);
        piece.Model1Ref.Should().Be(new TgiReference(0x25DF538293DA6293, ModlType, 0));
        piece.Model2Ref.Should().Be(new TgiReference(0x39F348AF1049E1FA, ModlType, 0));
        piece.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var piece = new ModularPieceCatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);

        piece.Version.Should().Be(ModularPieceCatalogResource.SupportedVersion);
        piece.CommonBlock.Should().NotBeNull();
        piece.AuralMaterialsVersion.Should().Be(1);
        piece.AuralMaterials1.Should().Be(CatalogCommon.FnvOffsetBasis);
        piece.AuralMaterials2.Should().Be(CatalogCommon.FnvOffsetBasis);
        piece.AuralMaterials3.Should().Be(CatalogCommon.FnvOffsetBasis);
        piece.Model1Ref.Should().Be(TgiReference.Empty);
        piece.Model2Ref.Should().Be(TgiReference.Empty);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new ModularPieceCatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new ModularPieceCatalogResource(TestKey, data);

        parsed.Version.Should().Be(ModularPieceCatalogResource.SupportedVersion);
        parsed.AuralMaterials3.Should().Be(CatalogCommon.FnvOffsetBasis);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenSerialize_ReparsesEditedValues()
    {
        var piece = new ModularPieceCatalogResource(TestKey, Sample());
        piece.AuralMaterialsVersion = 2;
        piece.AuralMaterials1 = 0xD68400D1;
        piece.Model1Ref = new TgiReference(0x1122334455667788, ModlType, 0x80000000);
        piece.Model2Ref = TgiReference.Empty;

        var data = piece.Data.ToArray();
        var parsed = new ModularPieceCatalogResource(TestKey, data);

        data.Length.Should().Be(Sample().Length);
        parsed.AuralMaterialsVersion.Should().Be(2);
        parsed.AuralMaterials1.Should().Be(0xD68400D1);
        parsed.AuralMaterials2.Should().Be(0x811C9DC5);
        parsed.Model1Ref.Should().Be(new TgiReference(0x1122334455667788, ModlType, 0x80000000));
        parsed.Model2Ref.Should().Be(TgiReference.Empty);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_VersionAboveSupported_IsRefused()
    {
        var bytes = Sample(ModularPieceCatalogResource.SupportedVersion + 1);

        var act = () => new ModularPieceCatalogResource(TestKey, bytes);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_VersionAboveSupported_IsRefused()
    {
        var piece = new ModularPieceCatalogResource(TestKey, Sample());
        piece.Version = ModularPieceCatalogResource.SupportedVersion + 1;

        FluentActions.Invoking(() => piece.Data).Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(1)] // inside the second model reference
    [InlineData(20)] // inside the first model reference
    [InlineData(46)] // inside the aural materials
    [InlineData(48)] // whole tail missing
    public void Parse_TruncatedTail_ThrowsFormatException(int missing)
    {
        var bytes = Sample()[..^missing];

        var act = () => new ModularPieceCatalogResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_BytesAfterLastField_ThrowsFormatException()
    {
        byte[] bytes = [.. Sample(), 0x00];

        var act = () => new ModularPieceCatalogResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>().WithMessage("*after the last field*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(ModularPieceCatalogResource.TypeId).Should().Be<ModularPieceCatalogResourceFactory>();
        ModularPieceCatalogResource.TypeId.Should().Be(0xA0451CBD);
    }

    [Fact]
    public void Factory_CreatesResource()
    {
        var factory = new ModularPieceCatalogResourceFactory();

        factory.Create(TestKey, Sample()).Should().BeOfType<ModularPieceCatalogResource>();
        factory.CreateEmpty(TestKey).Should().BeOfType<ModularPieceCatalogResource>()
            .Which.Version.Should().Be(ModularPieceCatalogResource.SupportedVersion);
    }
}
