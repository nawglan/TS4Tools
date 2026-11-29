using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="LadderResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for type 0xCC09004D and Extensions.txt has no tag for it, so there is no legacy
///   parser to port.
/// - The layout follows the legacy simple catalog pattern (version + CatalogCommon + fields):
///   legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145 and CatalogCommon.cs
///   lines 342-389 (common block), lines 709-768 (ColorList). The aural materials block has the layout of
///   AbstractCatalogResource.cs lines 497-500.
/// - Field names follow Sims4Studio (ObjectKey for the COBJ reference); the layout was verified with byte analysis
///   against the installed game.
/// - Type ID: 0xCC09004D, resource version 2.
/// - Structure: Version + CatalogCommon + aural materials (4 x u32) + 4 MODL references (ITG) + ObjectRef (ITG)
///   + MaterialVariant (u32) + SwatchGrouping (u64) + Colors (byte count + u32 ARGB).
/// The fixtures rebuild that layout from field values; no game file is embedded.
/// </summary>
public class LadderResourceTests
{
    private const uint ModlType = 0x01661233;
    private const uint CobjType = 0x319E4F1D;

    private static readonly ResourceKey TestKey = new(LadderResource.TypeId, 0, 0x3C16F);

    /// <summary>Tail of a version 2 resource with one colour (113 bytes).</summary>
    private static readonly byte[] SampleTail =
    [
        0x01, 0x00, 0x00, 0x00, // AuralMaterialsVersion 1
        0xD1, 0x00, 0x84, 0xD6, // AuralMaterials1 0xD68400D1
        0xC5, 0x9D, 0x1C, 0x81, // AuralMaterials2 0x811C9DC5
        0xC5, 0x9D, 0x1C, 0x81, // AuralMaterials3 0x811C9DC5
        0x8C, 0xE7, 0xE3, 0x97, 0x83, 0x86, 0xC4, 0x40, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, // Model1Ref
        0x69, 0x73, 0xAC, 0x32, 0x6E, 0xCF, 0x43, 0xFC, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, // Model2Ref
        0x7B, 0xA0, 0xA5, 0xD0, 0xDB, 0x74, 0x90, 0x44, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, // Model3Ref
        0x82, 0xDF, 0x8E, 0x89, 0x83, 0x17, 0x3C, 0x27, 0x33, 0x12, 0x66, 0x01, 0x00, 0x00, 0x00, 0x00, // Model4Ref
        0xE8, 0xC2, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1D, 0x4F, 0x9E, 0x31, 0x00, 0x00, 0x00, 0x00, // ObjectRef
        0xE9, 0x1C, 0xBD, 0xF4, // MaterialVariant 0xF4BD1CE9
        0xB8, 0x68, 0x93, 0x98, 0x12, 0x51, 0xEC, 0x81, // SwatchGrouping 0x81EC5112989368B8
        0x01, // colour count
        0xC2, 0xC2, 0xC2, 0xFF, // 0xFFC2C2C2
    ];

    /// <summary>Version (uint32) followed by a CatalogCommon block written by its own writer.</summary>
    private static List<byte> Header(uint version)
    {
        var common = new CatalogCommon { NameHash = 0xBE35DF3B, DescriptionHash = 0x1AB6C754, Price = 8, DevCategoryFlags = 0x80 };
        common.Tags.Add(0x979);
        var buffer = new byte[common.GetSerializedSize()];
        common.WriteTo(buffer);
        var bytes = new List<byte>(BitConverter.GetBytes(version));
        bytes.AddRange(buffer);
        return bytes;
    }

    private static byte[] Sample(uint version = LadderResource.SupportedVersion)
    {
        var bytes = Header(version);
        bytes.AddRange(SampleTail);
        return bytes.ToArray();
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsEveryFieldAndRoundTripsByteIdentical()
    {
        SampleTail.Length.Should().Be(113);
        var bytes = Sample();

        var ladder = new LadderResource(TestKey, bytes);

        ladder.Version.Should().Be(2);
        ladder.CommonBlock.NameHash.Should().Be(0xBE35DF3B);
        ladder.CommonBlock.Price.Should().Be(8);
        ladder.AuralMaterialsVersion.Should().Be(1);
        ladder.AuralMaterials1.Should().Be(0xD68400D1);
        ladder.AuralMaterials2.Should().Be(0x811C9DC5);
        ladder.AuralMaterials3.Should().Be(0x811C9DC5);
        ladder.Model1Ref.Should().Be(new TgiReference(0x40C4868397E3E78C, ModlType, 0));
        ladder.Model2Ref.Should().Be(new TgiReference(0xFC43CF6E32AC7369, ModlType, 0));
        ladder.Model3Ref.Should().Be(new TgiReference(0x449074DBD0A5A07B, ModlType, 0));
        ladder.Model4Ref.Should().Be(new TgiReference(0x273C1783898EDF82, ModlType, 0));
        ladder.ObjectRef.Should().Be(new TgiReference(0x3C2E8, CobjType, 0));
        ladder.MaterialVariant.Should().Be(0xF4BD1CE9);
        ladder.SwatchGrouping.Should().Be(0x81EC5112989368B8);
        ladder.Colors.Colors.Should().Equal(0xFFC2C2C2u);
        ladder.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var ladder = new LadderResource(TestKey, ReadOnlyMemory<byte>.Empty);

        ladder.Version.Should().Be(LadderResource.SupportedVersion);
        ladder.CommonBlock.Should().NotBeNull();
        ladder.AuralMaterialsVersion.Should().Be(1);
        ladder.AuralMaterials1.Should().Be(CatalogCommon.FnvOffsetBasis);
        ladder.AuralMaterials2.Should().Be(CatalogCommon.FnvOffsetBasis);
        ladder.AuralMaterials3.Should().Be(CatalogCommon.FnvOffsetBasis);
        ladder.Model1Ref.Should().Be(TgiReference.Empty);
        ladder.Model2Ref.Should().Be(TgiReference.Empty);
        ladder.Model3Ref.Should().Be(TgiReference.Empty);
        ladder.Model4Ref.Should().Be(TgiReference.Empty);
        ladder.ObjectRef.Should().Be(TgiReference.Empty);
        ladder.MaterialVariant.Should().Be(0);
        ladder.SwatchGrouping.Should().Be(0);
        ladder.Colors.Count.Should().Be(0);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new LadderResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new LadderResource(TestKey, data);

        parsed.Version.Should().Be(LadderResource.SupportedVersion);
        parsed.AuralMaterials1.Should().Be(CatalogCommon.FnvOffsetBasis);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenSerialize_ReparsesEditedValues()
    {
        var ladder = new LadderResource(TestKey, Sample());
        ladder.AuralMaterials2 = 0x12345678;
        ladder.Model3Ref = new TgiReference(0x1111111122222222, ModlType, 0x80000000);
        ladder.ObjectRef = new TgiReference(0x99, CobjType, 0);
        ladder.MaterialVariant = 0xCAFEBABE;
        ladder.SwatchGrouping = 7;
        ladder.Colors.Add(0xFF102030);

        var data = ladder.Data.ToArray();
        var parsed = new LadderResource(TestKey, data);

        data.Length.Should().Be(Sample().Length + 4);
        parsed.AuralMaterials2.Should().Be(0x12345678);
        parsed.Model3Ref.Should().Be(new TgiReference(0x1111111122222222, ModlType, 0x80000000));
        parsed.Model4Ref.Should().Be(new TgiReference(0x273C1783898EDF82, ModlType, 0));
        parsed.ObjectRef.Should().Be(new TgiReference(0x99, CobjType, 0));
        parsed.MaterialVariant.Should().Be(0xCAFEBABE);
        parsed.SwatchGrouping.Should().Be(7);
        parsed.Colors.Colors.Should().Equal(0xFFC2C2C2u, 0xFF102030u);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_VersionAboveSupported_IsRefused()
    {
        var bytes = Sample(LadderResource.SupportedVersion + 1);

        var act = () => new LadderResource(TestKey, bytes);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_VersionAboveSupported_IsRefused()
    {
        var ladder = new LadderResource(TestKey, Sample());
        ladder.Version = LadderResource.SupportedVersion + 1;

        FluentActions.Invoking(() => ladder.Data).Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(1)] // inside the colours
    [InlineData(5)] // colour count missing
    [InlineData(20)] // inside the object reference
    [InlineData(100)] // inside the aural materials
    [InlineData(113)] // whole tail missing
    public void Parse_TruncatedTail_ThrowsFormatException(int missing)
    {
        var bytes = Sample()[..^missing];

        var act = () => new LadderResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ColourCountBeyondData_ThrowsFormatException()
    {
        var bytes = Sample();
        bytes[^5] = 2; // colour count, one colour present

        var act = () => new LadderResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_BytesAfterLastField_ThrowsFormatException()
    {
        byte[] bytes = [.. Sample(), 0x00];

        var act = () => new LadderResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>().WithMessage("*after the last field*");
    }

    [Fact]
    public void Serialize_TooManyColours_IsRefused()
    {
        var ladder = new LadderResource(TestKey, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i < 256; i++)
            ladder.Colors.Add(0xFF000000);

        FluentActions.Invoking(() => ladder.Data).Should().Throw<InvalidOperationException>().WithMessage("*at most 255*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(LadderResource.TypeId).Should().Be<LadderResourceFactory>();
        LadderResource.TypeId.Should().Be(0xCC09004D);
    }

    [Fact]
    public void Factory_CreatesResource()
    {
        var factory = new LadderResourceFactory();

        factory.Create(TestKey, Sample()).Should().BeOfType<LadderResource>();
        factory.CreateEmpty(TestKey).Should().BeOfType<LadderResource>()
            .Which.Version.Should().Be(LadderResource.SupportedVersion);
    }
}
