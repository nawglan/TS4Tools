using AwesomeAssertions;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

public class GeomListResourceTests
{
    private static ResourceKey TestKey => new(GeomListResource.TypeId, 0, 0x12345678);

    [Fact]
    public void EmptyResource_ShouldNotBeValid()
    {
        // Arrange & Act
        var resource = new GeomListResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Assert
        resource.IsValid.Should().BeFalse();
    }

    [Fact]
    public void TruncatedHeader_ShouldNotBeValid()
    {
        // Arrange - Less than 20 bytes (5 uint32s)
        byte[] truncatedData = new byte[16];

        // Act
        var resource = new GeomListResource(TestKey, truncatedData);

        // Assert
        resource.IsValid.Should().BeFalse();
    }

    [Fact]
    public void MinimalValidResource_ShouldParse()
    {
        // Arrange - Minimum valid: header (20 bytes) + object position/length/version (12) + block count (4)
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Header
        writer.Write(1u); // ContextVersion
        writer.Write(0u); // publicKeyCount
        writer.Write(0u); // externalKeyCount
        writer.Write(0u); // delayLoadKeyCount
        writer.Write(0u); // objectCount

        // Object info
        writer.Write(0u); // objectPosition
        writer.Write(0u); // objectLength
        writer.Write(1u); // objectVersion

        // Reference block list (count only, no blocks)
        writer.Write(0); // blockCount

        byte[] data = ms.ToArray();

        // Act
        var resource = new GeomListResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.ContextData.Version.Should().Be(1);
        resource.ObjectVersion.Should().Be(1);
        resource.ContextData.PublicKeys.Should().BeEmpty();
        resource.ContextData.ExternalKeys.Should().BeEmpty();
        resource.ContextData.DelayLoadKeys.Should().BeEmpty();
        resource.ReferenceBlocks.Should().BeEmpty();
    }

    [Fact]
    public void ResourceWithKeys_ShouldParseCorrectly()
    {
        // Arrange
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Header
        writer.Write(2u); // ContextVersion
        writer.Write(1u); // publicKeyCount
        writer.Write(1u); // externalKeyCount
        writer.Write(1u); // delayLoadKeyCount
        writer.Write(0u); // objectCount

        // Public key (ITG order: Instance, Type, Group)
        writer.Write(0x1111111111111111UL); // Instance
        writer.Write(0x22222222u); // Type
        writer.Write(0x33333333u); // Group

        // External key
        writer.Write(0x4444444444444444UL);
        writer.Write(0x55555555u);
        writer.Write(0x66666666u);

        // Delay-load key
        writer.Write(0x7777777777777777UL);
        writer.Write(0x88888888u);
        writer.Write(0x99999999u);

        // Object info
        writer.Write(0u);
        writer.Write(4u); // length
        writer.Write(3u); // version

        // Reference block list
        writer.Write(0); // count

        byte[] data = ms.ToArray();

        // Act
        var resource = new GeomListResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.ContextData.PublicKeys.Should().HaveCount(1);
        resource.ContextData.PublicKeys[0].Instance.Should().Be(0x1111111111111111UL);
        resource.ContextData.PublicKeys[0].ResourceType.Should().Be(0x22222222u);
        resource.ContextData.PublicKeys[0].ResourceGroup.Should().Be(0x33333333u);

        resource.ContextData.ExternalKeys.Should().HaveCount(1);
        resource.ContextData.ExternalKeys[0].Instance.Should().Be(0x4444444444444444UL);

        resource.ContextData.DelayLoadKeys.Should().HaveCount(1);
        resource.ContextData.DelayLoadKeys[0].Instance.Should().Be(0x7777777777777777UL);

        // The single object entry (position, length) that follows the keys
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(0, 4));
    }

    [Fact]
    public void ResourceWithReferenceBlocks_ShouldParseCorrectly()
    {
        // Arrange
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Header
        writer.Write(1u);
        writer.Write(0u); // no public keys
        writer.Write(0u); // no external keys
        writer.Write(0u); // no delay-load keys
        writer.Write(1u); // 1 object

        // Object info
        writer.Write(32u); // position (after this header)
        writer.Write(17u); // length (13 + 4 for count)
        writer.Write(1u);

        // Reference block list
        writer.Write(1); // count

        // Reference block: region(4) + layer(4) + isReplacement(1) + tgiCount(4) = 13 bytes min
        writer.Write((uint)CASPartRegion.Chest); // region
        writer.Write(1.5f); // layer
        writer.Write(true); // isReplacement
        writer.Write(0); // no TGIs

        byte[] data = ms.ToArray();

        // Act
        var resource = new GeomListResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.ReferenceBlocks.Should().HaveCount(1);

        var block = resource.ReferenceBlocks[0];
        block.Region.Should().Be(CASPartRegion.Chest);
        block.Layer.Should().Be(1.5f);
        block.IsReplacement.Should().BeTrue();
        block.TgiList.Should().BeEmpty();
    }

    [Fact]
    public void ReferenceBlockWithTgiList_ShouldParseCorrectly()
    {
        // Arrange
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Header
        writer.Write(1u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(1u);

        // Object info
        writer.Write(32u);
        writer.Write(33u); // 13 + 4 + 16 (one TGI)
        writer.Write(1u);

        // Reference block list
        writer.Write(1);

        // Reference block
        writer.Write((uint)CASPartRegion.HandLeft);
        writer.Write(2.0f);
        writer.Write(false);
        writer.Write(1); // 1 TGI

        // TGI (ITG order)
        writer.Write(0xABCDEF0123456789UL);
        writer.Write(0x11111111u);
        writer.Write(0x22222222u);

        byte[] data = ms.ToArray();

        // Act
        var resource = new GeomListResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.ReferenceBlocks.Should().HaveCount(1);

        var block = resource.ReferenceBlocks[0];
        block.TgiList.Should().HaveCount(1);
        block.TgiList[0].Instance.Should().Be(0xABCDEF0123456789UL);
        block.TgiList[0].ResourceType.Should().Be(0x11111111u);
        block.TgiList[0].ResourceGroup.Should().Be(0x22222222u);
    }

    [Fact]
    public void RoundTrip_MinimalResource_ShouldPreserveData()
    {
        // Arrange
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        writer.Write(5u); // ContextVersion
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(4u); // objectLength
        writer.Write(2u); // objectVersion
        writer.Write(0);

        byte[] originalData = ms.ToArray();

        // Act
        var resource = new GeomListResource(TestKey, originalData);
        var serialized = resource.Data;

        // Re-parse
        var reparsed = new GeomListResource(TestKey, serialized);

        // Assert
        reparsed.IsValid.Should().BeTrue();
        reparsed.ContextData.Version.Should().Be(resource.ContextData.Version);
        reparsed.ObjectVersion.Should().Be(resource.ObjectVersion);
    }

    [Fact]
    public void RoundTrip_WithKeysAndBlocks_ShouldPreserveData()
    {
        // Arrange - Create resource programmatically
        var resource = new GeomListResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Set properties and add data
        resource.ContextData.Version = 3;
        resource.ObjectVersion = 2;

        resource.ContextData.PublicKeys.Add(new ResourceKey(0x11111111, 0x22222222, 0x3333333333333333));
        resource.ContextData.ExternalKeys.Add(new ResourceKey(0x44444444, 0x55555555, 0x6666666666666666));

        resource.AddReferenceBlock(new GeomReferenceBlock
        {
            Region = CASPartRegion.Neck,
            Layer = 0.5f,
            IsReplacement = true,
            TgiList = [new ResourceKey(0xAAAAAAAA, 0xBBBBBBBB, 0xCCCCCCCCCCCCCCCC)]
        });

        // Act
        var serialized = resource.Data;
        var reparsed = new GeomListResource(TestKey, serialized);

        // Assert
        reparsed.IsValid.Should().BeTrue();
        reparsed.ContextData.Version.Should().Be(3);
        reparsed.ObjectVersion.Should().Be(2);

        reparsed.ContextData.PublicKeys.Should().HaveCount(1);
        reparsed.ContextData.PublicKeys[0].ResourceType.Should().Be(0x11111111);

        reparsed.ContextData.ExternalKeys.Should().HaveCount(1);
        reparsed.ContextData.ExternalKeys[0].ResourceType.Should().Be(0x44444444);

        reparsed.ReferenceBlocks.Should().HaveCount(1);
        reparsed.ReferenceBlocks[0].Region.Should().Be(CASPartRegion.Neck);
        reparsed.ReferenceBlocks[0].Layer.Should().Be(0.5f);
        reparsed.ReferenceBlocks[0].IsReplacement.Should().BeTrue();
        reparsed.ReferenceBlocks[0].TgiList.Should().HaveCount(1);
    }

    [Fact]
    public void Serialize_ReplacesObjectDataWithTheWrittenEntry()
    {
        // The object entry is recomputed on write (legacy GEOMListResource.cs lines 112-117), so a hand edit to it
        // must not linger as if it were written.
        var resource = new GeomListResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.ContextData.PublicKeys.Add(new ResourceKey(1, 2, 3));
        resource.ContextData.ObjectData.Add(new ContextObjectEntry(111, 222));
        resource.ContextData.ObjectData.Add(new ContextObjectEntry(333, 444));
        resource.AddReferenceBlock(new GeomReferenceBlock { Region = CASPartRegion.Neck });

        var reparsed = new GeomListResource(TestKey, resource.Data);

        // header 20 + one key 16 + position/length 8 = 44; length = one empty block 13 + 4 + 4
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 21));
        reparsed.IsValid.Should().BeTrue();
        reparsed.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 21));
    }

    private static byte[] ValidDataWithObjectCount(uint objectCount)
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write(1u); // context version
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(objectCount);
        writer.Write(28u); // objectPosition: right after position and length
        writer.Write(8u);  // objectLength: no blocks, 4 + 4
        writer.Write(1u);  // objectVersion
        writer.Write(0);   // blockCount
        return ms.ToArray();
    }

    [Fact]
    public void ParsedResource_ReplacesObjectDataWithTheWrittenEntry()
    {
        var resource = new GeomListResource(TestKey, ValidDataWithObjectCount(1));
        resource.IsValid.Should().BeTrue();
        resource.ContextData.ObjectData[0] = new ContextObjectEntry(111, 222);
        resource.ContextData.ObjectData.Add(new ContextObjectEntry(333, 444));

        var bytes = resource.Data.ToArray();

        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(28, 8));
        bytes.Should().Equal(ValidDataWithObjectCount(1));
    }

    // Source: GEOMListResource.cs lines 67, 83-84 and 98: one object entry follows the keys whatever the header's
    // object count says, and the count is written back as read.
    [Theory]
    [InlineData(0u)]
    [InlineData(5u)]
    public void HeaderObjectCount_IsKeptVerbatim(uint objectCount)
    {
        var data = ValidDataWithObjectCount(objectCount);

        var resource = new GeomListResource(TestKey, data);

        resource.IsValid.Should().BeTrue();
        resource.ObjectCount.Should().Be(objectCount);
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(28, 8));
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void UnparsedResource_RejectsObjectDataEditsOnWrite()
    {
        // Same layout as UnparsedResource_KeepsObjectDataAsRead: the entry parses, then the data ends.
        var data = ValidDataWithObjectCount(1)[..28];
        var edited = new GeomListResource(TestKey, data);
        edited.IsValid.Should().BeFalse();
        edited.ContextData.ObjectData[0] = new ContextObjectEntry(1, 2);
        var added = new GeomListResource(TestKey, data);
        added.ContextData.ObjectData.Add(new ContextObjectEntry(3, 4));

        ((Action)(() => _ = edited.Data)).Should().Throw<InvalidOperationException>().WithMessage("*could not be parsed*");
        ((Action)(() => _ = added.Data)).Should().Throw<InvalidOperationException>().WithMessage("*could not be parsed*");
    }

    [Fact]
    public void UnparsedResource_KeepsObjectDataAsRead()
    {
        // Keys and the object entry parse, then the data ends before the object version: unparsed, kept verbatim.
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write(1u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(1u);
        writer.Write(77u); // objectPosition
        writer.Write(88u); // objectLength
        var data = ms.ToArray();

        var resource = new GeomListResource(TestKey, data);

        resource.IsValid.Should().BeFalse();
        resource.Data.ToArray().Should().Equal(data);
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(77, 88));
    }

    [Fact]
    public void UnreasonableArraySize_ShouldNotBeValid()
    {
        // Arrange - publicKeyCount set absurdly high
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        writer.Write(1u);
        writer.Write(100001u); // Unreasonable count
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);

        byte[] data = ms.ToArray();

        // Act
        var resource = new GeomListResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Clear_ShouldRemoveAllData()
    {
        // Arrange
        var resource = new GeomListResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.ContextData.PublicKeys.Add(new ResourceKey(1, 2, 3));
        resource.ContextData.ExternalKeys.Add(new ResourceKey(4, 5, 6));
        resource.ContextData.DelayLoadKeys.Add(new ResourceKey(7, 8, 9));
        resource.AddReferenceBlock(new GeomReferenceBlock { Region = CASPartRegion.Base });

        // Act
        resource.Clear();

        // Assert
        resource.ContextData.PublicKeys.Should().BeEmpty();
        resource.ContextData.ExternalKeys.Should().BeEmpty();
        resource.ContextData.DelayLoadKeys.Should().BeEmpty();
        resource.ReferenceBlocks.Should().BeEmpty();
    }

    [Fact]
    public void TypeId_ShouldMatchExpectedValue()
    {
        // Assert
        GeomListResource.TypeId.Should().Be(0xAC16FBEC);
    }

    // Data that did not parse is written back verbatim (Serialize returns the raw bytes), so an edit to such a
    // resource would be silently lost on save. Mutators must refuse instead.

    private static byte[] UnreasonableCountData()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write(1u);
        writer.Write(100001u); // publicKeyCount over the limit
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        return ms.ToArray();
    }

    [Fact]
    public void UnparsedResource_RejectsEdits()
    {
        var resource = new GeomListResource(TestKey, UnreasonableCountData());
        resource.IsValid.Should().BeFalse();

        ((Action)(() => resource.AddReferenceBlock(new GeomReferenceBlock()))).Should().Throw<InvalidOperationException>()
            .WithMessage("*could not be parsed*");
        ((Action)(() => resource.Clear())).Should().Throw<InvalidOperationException>();
        ((Action)(() => resource.ObjectVersion = 2)).Should().Throw<InvalidOperationException>();
        resource.Data.ToArray().Should().Equal(UnreasonableCountData(), "the unparsed bytes are kept unchanged");
    }

    // ContextData is a nested object, so an edit to it cannot be refused at the call; it is refused when the data is
    // written instead (UnparsedDataGuard snapshot).
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void UnparsedResource_RejectsContextDataEditsOnWrite(int edit)
    {
        var resource = new GeomListResource(TestKey, UnreasonableCountData());
        resource.IsValid.Should().BeFalse();

        switch (edit)
        {
            case 0: resource.ContextData.PublicKeys.Add(new ResourceKey(1, 2, 3)); break;
            case 1: resource.ContextData.ExternalKeys.Add(new ResourceKey(1, 2, 3)); break;
            case 2: resource.ContextData.DelayLoadKeys.Add(new ResourceKey(1, 2, 3)); break;
            default: resource.ContextData.Version = 2; break;
        }

        ((Action)(() => _ = resource.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*could not be parsed*");
    }

    [Fact]
    public void ValidResource_AcceptsEdits()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write(1u); // ContextVersion
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u);
        writer.Write(0u); // objectPosition
        writer.Write(0u); // objectLength
        writer.Write(1u); // objectVersion
        writer.Write(0); // blockCount
        var resource = new GeomListResource(TestKey, ms.ToArray());

        resource.ContextData.Version = 2;
        resource.ContextData.PublicKeys.Add(new ResourceKey(1, 2, 3));

        var reparsed = new GeomListResource(TestKey, resource.Data);
        reparsed.IsValid.Should().BeTrue();
        reparsed.ContextData.Version.Should().Be(2);
        reparsed.ContextData.PublicKeys.Should().ContainSingle().Which.Should().Be(new ResourceKey(1, 2, 3));
    }
}
