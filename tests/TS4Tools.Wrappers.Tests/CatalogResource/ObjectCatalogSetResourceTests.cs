using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="ObjectCatalogSetResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for type 0xFF56010C and Extensions.txt has no tag for it, so there is no legacy
///   parser to port.
/// - The layout follows the legacy simple catalog pattern (version + CatalogCommon + fields):
///   legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 115-145 and CatalogCommon.cs
///   lines 342-389 (common block), lines 709-768 (ColorList).
/// - Field names follow Sims4Studio (PrototypeId, Colors, MagalogResource); the layout was verified with byte
///   analysis against the installed game.
/// - Type ID: 0xFF56010C, resource version 1.
/// - Structure: Version + CatalogCommon + SwatchGrouping (u64) + Colors (byte count + u32 ARGB) + MagalogRef (ITG).
/// The fixtures rebuild that layout from field values; no game file is embedded.
/// </summary>
public class ObjectCatalogSetResourceTests
{
    private static readonly ResourceKey TestKey = new(ObjectCatalogSetResource.TypeId, 0, 0x42FF1);

    /// <summary>Tail of a version 1 resource: swatch grouping, three colours, magalog reference.</summary>
    private static readonly byte[] SampleTail =
    [
        0xEE, 0x2F, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, // SwatchGrouping 0x42FEE
        0x03, // colour count
        0x72, 0x65, 0x4A, 0xFF, // 0xFF4A6572
        0x59, 0x5C, 0x62, 0xFF, // 0xFF625C59
        0xC8, 0xC8, 0xC8, 0xFF, // 0xFFC8C8C8
        0xF3, 0x0E, 0x4E, 0x91, 0xAA, 0x96, 0xF8, 0x29, // MagalogRef instance 0x29F896AA914E0EF3
        0xDB, 0x18, 0x1E, 0xB9, // MagalogRef type 0xB91E18DB
        0x00, 0x00, 0x00, 0x00, // MagalogRef group
    ];

    /// <summary>Version (uint32) followed by a CatalogCommon block written by its own writer.</summary>
    private static List<byte> Header(uint version)
    {
        var common = new CatalogCommon { NameHash = 0xCE3C198C, DescriptionHash = 0xA36151A9, DevCategoryFlags = 0xA0 };
        common.Tags.Add(0x4ED);
        var buffer = new byte[common.GetSerializedSize()];
        common.WriteTo(buffer);
        var bytes = new List<byte>(BitConverter.GetBytes(version));
        bytes.AddRange(buffer);
        return bytes;
    }

    private static byte[] Sample(uint version = ObjectCatalogSetResource.SupportedVersion)
    {
        var bytes = Header(version);
        bytes.AddRange(SampleTail);
        return bytes.ToArray();
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsEveryFieldAndRoundTripsByteIdentical()
    {
        var bytes = Sample();

        var set = new ObjectCatalogSetResource(TestKey, bytes);

        set.Version.Should().Be(1);
        set.CommonBlock.NameHash.Should().Be(0xCE3C198C);
        set.CommonBlock.DescriptionHash.Should().Be(0xA36151A9);
        set.CommonBlock.Tags.Count.Should().Be(1);
        set.SwatchGrouping.Should().Be(0x42FEE);
        set.Colors.Colors.Should().Equal(0xFF4A6572u, 0xFF625C59u, 0xFFC8C8C8u);
        set.MagalogRef.Should().Be(new TgiReference(0x29F896AA914E0EF3, 0xB91E18DB, 0));
        set.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var set = new ObjectCatalogSetResource(TestKey, ReadOnlyMemory<byte>.Empty);

        set.Version.Should().Be(ObjectCatalogSetResource.SupportedVersion);
        set.CommonBlock.Should().NotBeNull();
        set.SwatchGrouping.Should().Be(0);
        set.Colors.Count.Should().Be(0);
        set.MagalogRef.Should().Be(TgiReference.Empty);
    }

    [Fact]
    public void CreateEmpty_SerializesAndReparses()
    {
        var empty = new ObjectCatalogSetResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new ObjectCatalogSetResource(TestKey, data);

        parsed.Version.Should().Be(ObjectCatalogSetResource.SupportedVersion);
        parsed.Colors.Count.Should().Be(0);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenSerialize_ReparsesEditedValues()
    {
        var set = new ObjectCatalogSetResource(TestKey, Sample());
        set.SwatchGrouping = 0x1122334455667788;
        set.Colors.Add(0xFF010203);
        set.MagalogRef = new TgiReference(0xAABBCCDDEEFF0011, 0xB91E18DB, 0x80000000);
        set.CommonBlock.Price = 42;

        var data = set.Data.ToArray();
        var parsed = new ObjectCatalogSetResource(TestKey, data);

        data.Length.Should().Be(Sample().Length + 4);
        parsed.SwatchGrouping.Should().Be(0x1122334455667788);
        parsed.Colors.Colors.Should().Equal(0xFF4A6572u, 0xFF625C59u, 0xFFC8C8C8u, 0xFF010203u);
        parsed.MagalogRef.Should().Be(new TgiReference(0xAABBCCDDEEFF0011, 0xB91E18DB, 0x80000000));
        parsed.CommonBlock.Price.Should().Be(42);
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_VersionAboveSupported_IsRefused()
    {
        var bytes = Sample(ObjectCatalogSetResource.SupportedVersion + 1);

        var act = () => new ObjectCatalogSetResource(TestKey, bytes);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_VersionAboveSupported_IsRefused()
    {
        var set = new ObjectCatalogSetResource(TestKey, Sample());
        set.Version = ObjectCatalogSetResource.SupportedVersion + 1;

        FluentActions.Invoking(() => set.Data).Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Theory]
    [InlineData(1)] // inside the magalog reference
    [InlineData(17)] // inside the colours
    [InlineData(30)] // inside the swatch grouping
    [InlineData(37)] // whole tail missing
    public void Parse_TruncatedTail_ThrowsFormatException(int missing)
    {
        var bytes = Sample()[..^missing];

        var act = () => new ObjectCatalogSetResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ColourCountBeyondData_ThrowsFormatException()
    {
        var bytes = Sample();
        bytes[^29] = 200; // colour count

        var act = () => new ObjectCatalogSetResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_BytesAfterLastField_ThrowsFormatException()
    {
        byte[] bytes = [.. Sample(), 0x00];

        var act = () => new ObjectCatalogSetResource(TestKey, bytes);

        act.Should().Throw<ResourceFormatException>().WithMessage("*after the last field*");
    }

    [Fact]
    public void Serialize_TooManyColours_IsRefused()
    {
        var set = new ObjectCatalogSetResource(TestKey, ReadOnlyMemory<byte>.Empty);
        for (int i = 0; i < 256; i++)
            set.Colors.Add(0xFF000000);

        FluentActions.Invoking(() => set.Data).Should().Throw<InvalidOperationException>().WithMessage("*at most 255*");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(ObjectCatalogSetResource.TypeId).Should().Be<ObjectCatalogSetResourceFactory>();
        ObjectCatalogSetResource.TypeId.Should().Be(0xFF56010C);
    }

    [Fact]
    public void Factory_CreatesResource()
    {
        var factory = new ObjectCatalogSetResourceFactory();

        factory.Create(TestKey, Sample()).Should().BeOfType<ObjectCatalogSetResource>();
        factory.CreateEmpty(TestKey).Should().BeOfType<ObjectCatalogSetResource>()
            .Which.Version.Should().Be(ObjectCatalogSetResource.SupportedVersion);
    }
}
