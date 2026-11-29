using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CatalogResource;

/// <summary>
/// Tests for <see cref="C48c28979CatalogResource"/>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/48C28979CatalogResource.cs
/// - Type ID: 0x48C28979
/// - Extends ObjectCatalogResource with unknown fields and data blobs
/// - DataBlob2 only present in version >= 0x19
/// </summary>
public class C48c28979CatalogResourceTests
{
    private static readonly ResourceKey TestKey = new(C48c28979CatalogResource.TypeId, 0, 0);

    [Fact]
    public void TypeId_IsCorrect()
    {
        C48c28979CatalogResource.TypeId.Should().Be(0x48C28979);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var resource = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Base class defaults
        resource.Version.Should().Be(ObjectCatalogResource.DefaultVersion);

        // Type-specific defaults
        resource.Unknown1.Should().Be(0);
        resource.Unknown2.Should().Be(0);
        resource.Unknown3.Should().Be(0);
        resource.Unknown4.Should().Be(0);
        resource.Unknown5.Should().Be(0);
        resource.Unknown6.Should().Be(0);
        resource.Unknown7.Should().Be(0);
        resource.DataBlob1.Should().HaveCount(29);
        resource.Unknown8.Should().Be(0);
        resource.Unknown9.Should().Be(0);
        resource.Unknown10.Should().Be(0);
        resource.DataBlob2.Should().HaveCount(16);
        resource.Unknown11.Should().Be(0);
    }

    [Fact]
    public void RoundTrip_UnknownFields_PreservesData()
    {
        var original = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Unknown1 = 0x11111111;
        original.Unknown2 = 0x22222222;
        original.Unknown3 = 0x33333333;
        original.Unknown4 = 0x44444444;
        original.Unknown5 = 0x55555555;
        original.Unknown6 = 0x66666666;
        original.Unknown7 = 0x77777777;
        original.Unknown8 = 0x8888888888888888;
        original.Unknown9 = 0x99999999;
        original.Unknown10 = 0xAAAAAAAA;
        original.Unknown11 = 0xBBBBBBBB;

        var data = original.Data.ToArray();
        var parsed = new C48c28979CatalogResource(TestKey, data);

        parsed.Unknown1.Should().Be(0x11111111);
        parsed.Unknown2.Should().Be(0x22222222);
        parsed.Unknown3.Should().Be(0x33333333);
        parsed.Unknown4.Should().Be(0x44444444);
        parsed.Unknown5.Should().Be(0x55555555);
        parsed.Unknown6.Should().Be(0x66666666);
        parsed.Unknown7.Should().Be(0x77777777);
        parsed.Unknown8.Should().Be(0x8888888888888888);
        parsed.Unknown9.Should().Be(0x99999999);
        parsed.Unknown10.Should().Be(0xAAAAAAAA);
        parsed.Unknown11.Should().Be(0xBBBBBBBB);
    }

    [Fact]
    public void RoundTrip_DataBlob1_PreservesData()
    {
        var original = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var blob1 = new byte[29];
        for (int i = 0; i < 29; i++) blob1[i] = (byte)(i + 1);
        original.DataBlob1 = blob1;

        var data = original.Data.ToArray();
        var parsed = new C48c28979CatalogResource(TestKey, data);

        parsed.DataBlob1.Should().BeEquivalentTo(blob1);
    }

    [Fact]
    public void RoundTrip_DataBlob2_WithHighVersion_PreservesData()
    {
        var original = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 0x19; // Enable DataBlob2

        var blob2 = new byte[16];
        for (int i = 0; i < 16; i++) blob2[i] = (byte)(100 + i);
        original.DataBlob2 = blob2;

        var data = original.Data.ToArray();
        var parsed = new C48c28979CatalogResource(TestKey, data);

        parsed.Version.Should().Be(0x19);
        parsed.HasDataBlob2.Should().BeTrue();
        parsed.DataBlob2.Should().BeEquivalentTo(blob2);
    }

    [Fact]
    public void HasDataBlob2_IsFalseForLowVersion()
    {
        var resource = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.Version = 0x18; // Below threshold

        resource.HasDataBlob2.Should().BeFalse();
    }

    [Fact]
    public void HasDataBlob2_IsTrueForHighVersion()
    {
        var resource = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.Version = 0x19; // At threshold

        resource.HasDataBlob2.Should().BeTrue();
    }

    [Fact]
    public void RoundTrip_FullResource_LowVersion_ByteForByte()
    {
        var original = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 0x18; // No DataBlob2

        // Base class fields
        original.CatalogNameHash = 0xDEADBEEF;
        original.CatalogPrice = 1500;

        // Type-specific fields
        original.Unknown1 = 0xAAAAAAAA;
        original.Unknown7 = 0xBBBBBBBB;
        var blob1 = new byte[29];
        blob1[0] = 0xAB;
        blob1[28] = 0xCD;
        original.DataBlob1 = blob1;
        original.Unknown8 = 0xCCCCCCCCCCCCCCCC;
        original.Unknown11 = 0xDDDDDDDD;

        // Serialize twice
        var data1 = original.Data.ToArray();
        var parsed = new C48c28979CatalogResource(TestKey, data1);
        var data2 = parsed.Data.ToArray();

        data2.Should().BeEquivalentTo(data1, "round-trip should produce identical bytes");
    }

    [Fact]
    public void RoundTrip_FullResource_HighVersion_ByteForByte()
    {
        var original = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 0x19; // With DataBlob2

        // Base class fields
        original.CatalogNameHash = 0xDEADBEEF;
        original.CatalogPrice = 1500;

        // Type-specific fields
        original.Unknown1 = 0xAAAAAAAA;
        var blob1 = new byte[29];
        blob1[0] = 0xAB;
        original.DataBlob1 = blob1;
        var blob2 = new byte[16];
        blob2[0] = 0xEF;
        original.DataBlob2 = blob2;
        original.Unknown11 = 0xDDDDDDDD;

        // Serialize twice
        var data1 = original.Data.ToArray();
        var parsed = new C48c28979CatalogResource(TestKey, data1);
        var data2 = parsed.Data.ToArray();

        data2.Should().BeEquivalentTo(data1, "round-trip should produce identical bytes");
    }

    [Fact]
    public void Factory_Create_ReturnsCorrectType()
    {
        var factory = new C48c28979CatalogResourceFactory();
        var resource = factory.Create(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Should().BeOfType<C48c28979CatalogResource>();
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsResourceWithDefaults()
    {
        var factory = new C48c28979CatalogResourceFactory();
        var resource = factory.CreateEmpty(TestKey) as C48c28979CatalogResource;

        resource.Should().NotBeNull();
        resource!.Unknown1.Should().Be(0);
        resource.DataBlob1.Should().HaveCount(29);
    }

    [Fact]
    public void Version1A_ParsesNewFieldsAndRoundTrips()
    {
        byte[] data = CreateVersion1AData(auralVersion: 5, auralList: [0xCAFEBABE], auralU2: 1);

        var resource = new C48c28979CatalogResource(TestKey, data);

        resource.Version.Should().Be(0x1A);
        resource.CatalogVersion.Should().Be(0x0B);
        resource.CatalogNameHash.Should().Be(0xACCC0AD7);
        resource.CatalogUnknown3.Should().Be(0x81);
        resource.CatalogUnknown4.Should().Be(22); // pack ID
        resource.CatalogPackFlags.Should().Be(1);
        resource.CatalogPackReserved.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9);
        resource.CatalogWideTagList.Should().Equal(0x0001018Du);
        resource.CatalogTagList.Should().BeEmpty();
        resource.CatalogUnknown6.Should().Be(0xFFFF);
        resource.Unknown1.Should().Be(1);
        resource.Unknown5.Should().Be(5);
        resource.Unknown7.Should().Be(0x811C9DC5);
        resource.AuralPropertiesU1.Should().Equal(0xCAFEBABE);
        resource.AuralPropertiesU2.Should().Be(1);
        resource.Unknown8.Should().Be(0x57605D220B883E8B);
        resource.DataBlob2[0].Should().Be(0x44);
        resource.ProxyObjectKey.Should().Be(new TgiReference(0x1122334455667788, 0x319E4F1D, 0));
        resource.Unknown11.Should().Be(2);

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version1A_AuralVersion4_HasListWithoutTrailingByte()
    {
        byte[] data = CreateVersion1AData(auralVersion: 4, auralList: [7, 8], auralU2: null);

        var resource = new C48c28979CatalogResource(TestKey, data);

        resource.AuralPropertiesU1.Should().Equal(7u, 8u);
        resource.AuralPropertiesU2.Should().Be(0);
        resource.Unknown11.Should().Be(2);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version1A_ModifiedFields_SerializeInVersionLayout()
    {
        var resource = new C48c28979CatalogResource(TestKey, CreateVersion1AData(5, [], 0));
        resource.CatalogWideTagList.Add(0x12345678);
        resource.AuralPropertiesU1.Add(0xABCDEF01);
        resource.ProxyObjectKey = new TgiReference(1, 2, 3);

        var reparsed = new C48c28979CatalogResource(TestKey, resource.Data);

        reparsed.CatalogWideTagList.Should().Equal(0x0001018Du, 0x12345678u);
        reparsed.AuralPropertiesU1.Should().Equal(0xABCDEF01);
        reparsed.ProxyObjectKey.Should().Be(new TgiReference(1, 2, 3));
        reparsed.Unknown11.Should().Be(2);
    }

    [Fact]
    public void Version18_KeepsLegacyHeaderLayout()
    {
        // Catalog version 9 header: 16-bit tags and no pack fields, even though the type opts in for 0x1A.
        var original = new C48c28979CatalogResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 0x18;
        original.CatalogTagList.Add(0x018D);
        original.Unknown5 = 5; // no aural list before 0x1A

        var data = original.Data.ToArray();
        var parsed = new C48c28979CatalogResource(TestKey, data);

        data.Length.Should().Be(140); // size of the version 0x18 game resources with one tag
        parsed.CatalogTagList.Should().Equal((ushort)0x018D);
        parsed.AuralPropertiesU1.Should().BeEmpty();
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0x1Bu, 5u)]
    [InlineData(0x1Au, 3u)]
    [InlineData(0x1Au, 6u)]
    public void UnverifiedVersions_AreRefused(uint version, uint auralVersion)
    {
        byte[] data = CreateVersion1AData(auralVersion, [], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new C48c28979CatalogResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    /// <summary>
    /// Builds a version 0x1A resource in the layout observed in the installed game (catalog version 0x0B), with
    /// non-zero values in the fields that are zero in every game resource.
    /// </summary>
    private static byte[] CreateVersion1AData(uint auralVersion, uint[] auralList, byte? auralU2)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(0x1Au);
        w.Write(0x0Bu); // catalog version
        w.Write(0xACCC0AD7u);
        w.Write(0xACCC0AD7u);
        w.Write(0u); // price
        w.Write(0u);
        w.Write(0u);
        w.Write(0x81u);
        w.Write((byte)0); // style TGI count
        w.Write((ushort)22); // pack ID
        w.Write((byte)1); // pack flags
        w.Write(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 });
        w.Write(1); // tag count
        w.Write(0x0001018Du); // uint32 tag
        w.Write(0); // selling points
        w.Write(0UL);
        w.Write((ushort)0xFFFF);
        w.Write(0UL);
        w.Write(1u); // aural materials version
        w.Write(0x811C9DC5u);
        w.Write(0x811C9DC5u);
        w.Write(0x811C9DC5u);
        w.Write(auralVersion);
        w.Write(0x811C9DC5u);
        w.Write(0x811C9DC5u);
        if (auralVersion >= 4)
        {
            w.Write((byte)auralList.Length);
            foreach (uint v in auralList)
                w.Write(v);
            if (auralVersion >= 5)
                w.Write(auralU2 ?? 0);
        }

        w.Write(new byte[29]); // DataBlob1
        w.Write(0x57605D220B883E8BUL);
        w.Write(0x00010000u);
        w.Write(0x00010000u);
        byte[] blob2 = new byte[16];
        blob2[0] = 0x44;
        w.Write(blob2); // fallback object key
        w.Write(0x1122334455667788UL); // proxy key, ITG order
        w.Write(0x319E4F1Du);
        w.Write(0u);
        w.Write(2u);
        return ms.ToArray();
    }
}
