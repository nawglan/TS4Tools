using AwesomeAssertions;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MeshChunks;

/// <summary>
/// Tests for RsltBlock parsing and serialization.
/// </summary>
public class RsltBlockTests
{
    /// <summary>
    /// Creates a minimal RSLT block with no parts.
    /// </summary>
    private static byte[] CreateMinimalRslt()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Tag: RSLT
        writer.Write((byte)'R');
        writer.Write((byte)'S');
        writer.Write((byte)'L');
        writer.Write((byte)'T');

        // Version
        writer.Write(4u);

        // 5 counts (all zero)
        writer.Write(0); // routes
        writer.Write(0); // containers
        writer.Write(0); // effects
        writer.Write(0); // IK targets
        writer.Write(0); // cones

        return ms.ToArray();
    }

    /// <summary>
    /// Creates an RSLT block with one route part.
    /// </summary>
    private static byte[] CreateRsltWithRoute()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Tag: RSLT
        writer.Write((byte)'R');
        writer.Write((byte)'S');
        writer.Write((byte)'L');
        writer.Write((byte)'T');

        // Version
        writer.Write(4u);

        // Counts: 1 route, 0 others
        writer.Write(1); // routes
        writer.Write(0); // containers
        writer.Write(0); // effects
        writer.Write(0); // IK targets
        writer.Write(0); // cones

        // Route parts (structure-of-arrays format)
        // Slot names array
        writer.Write(0x12345678u); // slotName[0]

        // Bone names array
        writer.Write(0xDEADBEEFu); // boneName[0]

        // Transform matrices and coordinates (interleaved per part)
        // MatrixX + CoordX
        writer.Write(1f); writer.Write(0f); writer.Write(0f); // matrixX row
        writer.Write(0f); // coordX

        // MatrixY + CoordY
        writer.Write(0f); writer.Write(1f); writer.Write(0f); // matrixY row
        writer.Write(0f); // coordY

        // MatrixZ + CoordZ
        writer.Write(0f); writer.Write(0f); writer.Write(1f); // matrixZ row
        writer.Write(0f); // coordZ

        // Route offsets list (count + entries)
        writer.Write(1); // count
        writer.Write(0); // slotIndex
        writer.Write(0f); writer.Write(0f); writer.Write(0f); // position
        writer.Write(0f); writer.Write(0f); writer.Write(0f); // rotation

        return ms.ToArray();
    }

    /// <summary>
    /// Creates an RSLT block with one container part.
    /// </summary>
    private static byte[] CreateRsltWithContainer()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Tag: RSLT
        writer.Write((byte)'R');
        writer.Write((byte)'S');
        writer.Write((byte)'L');
        writer.Write((byte)'T');

        // Version
        writer.Write(4u);

        // Counts: 0 routes, 1 container, 0 others
        writer.Write(0); // routes
        writer.Write(1); // containers
        writer.Write(0); // effects
        writer.Write(0); // IK targets
        writer.Write(0); // cones

        // Container parts (slotted parts, structure-of-arrays format)
        // Slot names array
        writer.Write(0x11111111u); // slotName[0]

        // Bone names array
        writer.Write(0x22222222u); // boneName[0]

        // Slot sizes array (byte)
        writer.Write((byte)0x10);

        // Slot type sets array (ulong)
        writer.Write(0x0000000000000038UL); // Small | Medium | Large

        // Slot direction locked array (bool/byte)
        writer.Write(true);

        // Slot legacy hashes array
        writer.Write(0x33333333u);

        // Transform matrices and coordinates (interleaved per part)
        // MatrixX + CoordX
        writer.Write(1f); writer.Write(0f); writer.Write(0f);
        writer.Write(1f); // coordX

        // MatrixY + CoordY
        writer.Write(0f); writer.Write(1f); writer.Write(0f);
        writer.Write(2f); // coordY

        // MatrixZ + CoordZ
        writer.Write(0f); writer.Write(0f); writer.Write(1f);
        writer.Write(3f); // coordZ

        // Container offsets list
        writer.Write(0); // count = 0

        return ms.ToArray();
    }

    /// <summary>
    /// Creates an RSLT block with two routes to verify multiple parts.
    /// </summary>
    private static byte[] CreateRsltWithTwoRoutes()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Tag: RSLT
        writer.Write((byte)'R');
        writer.Write((byte)'S');
        writer.Write((byte)'L');
        writer.Write((byte)'T');

        // Version
        writer.Write(4u);

        // Counts: 2 routes
        writer.Write(2); // routes
        writer.Write(0); // containers
        writer.Write(0); // effects
        writer.Write(0); // IK targets
        writer.Write(0); // cones

        // Route parts - structure of arrays
        // All slot names first
        writer.Write(0xAAAAAAAAu); // slotName[0]
        writer.Write(0xBBBBBBBBu); // slotName[1]

        // All bone names
        writer.Write(0xCCCCCCCCu); // boneName[0]
        writer.Write(0xDDDDDDDDu); // boneName[1]

        // Transform for part 0
        writer.Write(1f); writer.Write(0f); writer.Write(0f);
        writer.Write(10f); // coordX
        writer.Write(0f); writer.Write(1f); writer.Write(0f);
        writer.Write(20f); // coordY
        writer.Write(0f); writer.Write(0f); writer.Write(1f);
        writer.Write(30f); // coordZ

        // Transform for part 1
        writer.Write(0.5f); writer.Write(0.5f); writer.Write(0f);
        writer.Write(100f);
        writer.Write(0.5f); writer.Write(0.5f); writer.Write(0f);
        writer.Write(200f);
        writer.Write(0f); writer.Write(0f); writer.Write(1f);
        writer.Write(300f);

        // Route offsets
        writer.Write(2); // count
        // Offset 0
        writer.Write(0); // slotIndex
        writer.Write(1f); writer.Write(2f); writer.Write(3f); // position
        writer.Write(0f); writer.Write(0f); writer.Write(0f); // rotation
        // Offset 1
        writer.Write(1); // slotIndex
        writer.Write(4f); writer.Write(5f); writer.Write(6f);
        writer.Write(0.1f); writer.Write(0.2f); writer.Write(0.3f);

        return ms.ToArray();
    }

    [Fact]
    public void RsltBlock_Parse_MinimalBlock_ParsesCorrectly()
    {
        // Arrange
        var data = CreateMinimalRslt();

        // Act
        var block = new RsltBlock(data);

        // Assert
        block.Tag.Should().Be("RSLT");
        block.ResourceType.Should().Be(RsltBlock.TypeId);
        block.IsKnownType.Should().BeTrue();
        block.Version.Should().Be(4);
        block.Routes.Should().BeEmpty();
        block.RouteOffsets.Should().BeEmpty();
        block.Containers.Should().BeEmpty();
        block.ContainerOffsets.Should().BeEmpty();
        block.Effects.Should().BeEmpty();
        block.EffectOffsets.Should().BeEmpty();
        block.InverseKineticsTargets.Should().BeEmpty();
        block.InverseKineticsTargetOffsets.Should().BeEmpty();
        block.Cones.Should().BeEmpty();
        block.ConeOffsets.Should().BeEmpty();
    }

    [Fact]
    public void RsltBlock_Parse_WithRoute_ParsesCorrectly()
    {
        // Arrange
        var data = CreateRsltWithRoute();

        // Act
        var block = new RsltBlock(data);

        // Assert
        block.Routes.Should().HaveCount(1);
        var route = block.Routes[0];
        route.SlotNameHash.Should().Be(0x12345678u);
        route.BoneNameHash.Should().Be(0xDEADBEEFu);
        route.MatrixX.R1.Should().Be(1f);
        route.MatrixX.R2.Should().Be(0f);
        route.MatrixX.R3.Should().Be(0f);
        route.Coordinates.X.Should().Be(0f);
        route.Coordinates.Y.Should().Be(0f);
        route.Coordinates.Z.Should().Be(0f);

        block.RouteOffsets.Should().HaveCount(1);
        block.RouteOffsets[0].SlotIndex.Should().Be(0);
    }

    [Fact]
    public void RsltBlock_Parse_WithContainer_ParsesCorrectly()
    {
        // Arrange
        var data = CreateRsltWithContainer();

        // Act
        var block = new RsltBlock(data);

        // Assert
        block.Containers.Should().HaveCount(1);
        var container = block.Containers[0];
        container.SlotNameHash.Should().Be(0x11111111u);
        container.BoneNameHash.Should().Be(0x22222222u);
        container.SlotSize.Should().Be(0x10);
        container.SlotTypeSet.Should().Be(0x38UL);
        container.SlotDirectionLocked.Should().BeTrue();
        container.SlotLegacyHash.Should().Be(0x33333333u);
        container.Coordinates.X.Should().Be(1f);
        container.Coordinates.Y.Should().Be(2f);
        container.Coordinates.Z.Should().Be(3f);

        block.ContainerOffsets.Should().BeEmpty();
    }

    [Fact]
    public void RsltBlock_Parse_WithTwoRoutes_ParsesCorrectly()
    {
        // Arrange
        var data = CreateRsltWithTwoRoutes();

        // Act
        var block = new RsltBlock(data);

        // Assert
        block.Routes.Should().HaveCount(2);

        // First route
        block.Routes[0].SlotNameHash.Should().Be(0xAAAAAAAAu);
        block.Routes[0].BoneNameHash.Should().Be(0xCCCCCCCCu);
        block.Routes[0].Coordinates.X.Should().Be(10f);
        block.Routes[0].Coordinates.Y.Should().Be(20f);
        block.Routes[0].Coordinates.Z.Should().Be(30f);

        // Second route
        block.Routes[1].SlotNameHash.Should().Be(0xBBBBBBBBu);
        block.Routes[1].BoneNameHash.Should().Be(0xDDDDDDDDu);
        block.Routes[1].Coordinates.X.Should().Be(100f);
        block.Routes[1].Coordinates.Y.Should().Be(200f);
        block.Routes[1].Coordinates.Z.Should().Be(300f);

        // Route offsets
        block.RouteOffsets.Should().HaveCount(2);
        block.RouteOffsets[0].SlotIndex.Should().Be(0);
        block.RouteOffsets[0].Position.X.Should().Be(1f);
        block.RouteOffsets[1].SlotIndex.Should().Be(1);
        block.RouteOffsets[1].Rotation.Z.Should().Be(0.3f);
    }

    [Fact]
    public void RsltBlock_Serialize_MinimalBlock_RoundTrips()
    {
        // Arrange
        var originalData = CreateMinimalRslt();
        var block = new RsltBlock(originalData);

        // Act
        var serialized = block.Serialize();

        // Assert
        serialized.ToArray().Should().BeEquivalentTo(originalData);
    }

    [Fact]
    public void RsltBlock_Serialize_WithRoute_RoundTrips()
    {
        // Arrange
        var originalData = CreateRsltWithRoute();
        var block = new RsltBlock(originalData);

        // Act
        var serialized = block.Serialize();

        // Assert
        serialized.ToArray().Should().BeEquivalentTo(originalData);
    }

    [Fact]
    public void RsltBlock_Serialize_WithContainer_RoundTrips()
    {
        // Arrange
        var originalData = CreateRsltWithContainer();
        var block = new RsltBlock(originalData);

        // Act
        var serialized = block.Serialize();

        // Assert
        serialized.ToArray().Should().BeEquivalentTo(originalData);
    }

    [Fact]
    public void RsltBlock_Serialize_WithTwoRoutes_RoundTrips()
    {
        // Arrange
        var originalData = CreateRsltWithTwoRoutes();
        var block = new RsltBlock(originalData);

        // Act
        var serialized = block.Serialize();

        // Assert
        serialized.ToArray().Should().BeEquivalentTo(originalData);
    }

    [Fact]
    public void RsltBlock_Parse_InvalidTag_ThrowsException()
    {
        // Arrange
        var data = CreateMinimalRslt();
        data[0] = (byte)'X'; // Corrupt the tag

        // Act & Assert
        var action = () => new RsltBlock(data);
        action.Should().Throw<InvalidDataException>()
            .WithMessage("*Invalid RSLT tag*");
    }

    [Fact]
    public void RsltBlock_Registry_IsRegistered()
    {
        // Assert
        RcolBlockRegistry.IsRegistered(RsltBlock.TypeId).Should().BeTrue();
        RcolBlockRegistry.IsTagRegistered("RSLT").Should().BeTrue();
    }

    [Fact]
    public void RsltBlock_Registry_CreatesRsltBlock()
    {
        // Arrange
        var data = CreateMinimalRslt();

        // Act
        var block = RcolBlockRegistry.CreateBlock(RsltBlock.TypeId, data);

        // Assert
        block.Should().BeOfType<RsltBlock>();
    }

    /// <summary>
    /// Creates an RSLT block (version 9 or 0x0A) with two containers and one effect. Version 9 inserts the
    /// UnknownFlag2 byte array after the direction-locked flags; version 0x0A inserts UnknownFlag before it.
    /// </summary>
    private static byte[] CreateVersionedRsltWithContainers(uint version)
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        writer.Write("RSLT"u8.ToArray());
        writer.Write(version);
        writer.Write(0); // routes
        writer.Write(2); // containers
        writer.Write(1); // effects
        writer.Write(0); // IK targets
        writer.Write(0); // cones

        // Containers (structure of arrays)
        writer.Write(0x11111111u); writer.Write(0x44444444u); // slot names
        writer.Write(0x22222222u); writer.Write(0x55555555u); // bone names
        writer.Write((byte)1); writer.Write((byte)2);         // slot sizes
        writer.Write(0x38UL); writer.Write(0UL);              // slot type sets
        writer.Write((byte)0); writer.Write((byte)1);         // direction locked
        if (version >= 0x0A)
        {
            writer.Write((byte)1); writer.Write((byte)0);     // UnknownFlag
        }
        writer.Write((byte)0); writer.Write((byte)1);         // UnknownFlag2
        writer.Write(0x33333333u); writer.Write(0x66666666u); // legacy hashes
        for (int i = 0; i < 2; i++)
        {
            writer.Write(1f); writer.Write(0f); writer.Write(0f); writer.Write(1f + i);
            writer.Write(0f); writer.Write(1f); writer.Write(0f); writer.Write(2f + i);
            writer.Write(0f); writer.Write(0f); writer.Write(1f); writer.Write(3f + i);
        }
        writer.Write(1); // container offsets
        writer.Write(1); writer.Write(0.5f); writer.Write(0f); writer.Write(0f);
        writer.Write(0f); writer.Write(0f); writer.Write(0.25f);

        // Effect
        writer.Write(0x77777777u);
        writer.Write(0x88888888u);
        writer.Write(1f); writer.Write(0f); writer.Write(0f); writer.Write(0f);
        writer.Write(0f); writer.Write(1f); writer.Write(0f); writer.Write(0f);
        writer.Write(0f); writer.Write(0f); writer.Write(1f); writer.Write(0f);
        writer.Write(0); // effect offsets

        return ms.ToArray();
    }

    [Fact]
    public void RsltBlock_Parse_Version9_ReadsUnknownFlag2()
    {
        var data = CreateVersionedRsltWithContainers(9);

        var block = new RsltBlock(data);

        block.Version.Should().Be(9u);
        block.Containers.Should().HaveCount(2);
        block.Containers[0].SlotDirectionLocked.Should().BeFalse();
        block.Containers[1].SlotDirectionLocked.Should().BeTrue();
        block.Containers[0].UnknownFlag2.Should().Be(0);
        block.Containers[1].UnknownFlag2.Should().Be(1);
        block.Containers[0].UnknownFlag.Should().Be(0); // not present in version 9
        block.Containers[0].SlotLegacyHash.Should().Be(0x33333333u);
        block.Containers[1].SlotLegacyHash.Should().Be(0x66666666u);
        block.Containers[1].Coordinates.Z.Should().Be(4f);
        block.ContainerOffsets.Should().ContainSingle().Which.Rotation.Z.Should().Be(0.25f);
        block.Effects.Should().ContainSingle().Which.SlotNameHash.Should().Be(0x77777777u);
    }

    [Fact]
    public void RsltBlock_Parse_Version10_ReadsUnknownFlagAndUnknownFlag2()
    {
        var data = CreateVersionedRsltWithContainers(0x0A);

        var block = new RsltBlock(data);

        block.Version.Should().Be(0x0Au);
        block.Containers.Should().HaveCount(2);
        block.Containers[0].UnknownFlag.Should().Be(1);
        block.Containers[1].UnknownFlag.Should().Be(0);
        block.Containers[0].UnknownFlag2.Should().Be(0);
        block.Containers[1].UnknownFlag2.Should().Be(1);
        block.Containers[0].SlotLegacyHash.Should().Be(0x33333333u);
        block.Containers[1].SlotLegacyHash.Should().Be(0x66666666u);
        block.Containers[1].SlotSize.Should().Be(2);
        block.Containers[0].SlotTypeSet.Should().Be(0x38UL);
        block.Effects.Should().ContainSingle().Which.BoneNameHash.Should().Be(0x88888888u);
    }

    [Theory]
    [InlineData(9u)]
    [InlineData(0x0Au)]
    public void RsltBlock_Serialize_VersionedContainers_RoundTrips(uint version)
    {
        var data = CreateVersionedRsltWithContainers(version);

        var block = new RsltBlock(data);

        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void RsltBlock_Serialize_Version8_DoesNotWriteNewFlags()
    {
        // Version 8 and older use the legacy layout (RSLT.cs lines 647-701): no extra byte arrays.
        var data = CreateRsltWithContainer();
        BitConverter.GetBytes(8u).CopyTo(data, 4);

        var block = new RsltBlock(data);

        block.Serialize().ToArray().Should().Equal(data);
    }

    [Fact]
    public void RsltBlock_Parse_Version9_TruncatedFlags_Throws()
    {
        // Version 9 with only the legacy layout's bytes: the extra array shifts the read past the end.
        var data = CreateRsltWithContainer();
        BitConverter.GetBytes(9u).CopyTo(data, 4);

        FluentActions.Invoking(() => new RsltBlock(data)).Should().Throw<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// Versions newer than 0x0A have not been verified against game data and are refused as unsupported, even
    /// when the data would fit the 0x0A layout.
    /// </summary>
    [Fact]
    public void RsltBlock_Parse_VersionNewerThan10_ThrowsUnsupported()
    {
        var data = CreateMinimalRslt();
        BitConverter.GetBytes(0x0Bu).CopyTo(data, 4);

        FluentActions.Invoking(() => new RsltBlock(data)).Should().Throw<UnsupportedResourceVersionException>();
    }

    /// <summary>
    /// The version 9 and 0x0A layouts are derived, so data the layout does not account for is refused instead of
    /// being dropped on save.
    /// </summary>
    [Theory]
    [InlineData(9u)]
    [InlineData(0x0Au)]
    public void RsltBlock_Parse_DerivedVersionWithUnreadData_Throws(uint version)
    {
        var data = CreateMinimalRslt();
        BitConverter.GetBytes(version).CopyTo(data, 4);
        byte[] withTail = [.. data, .. new byte[32]];

        FluentActions.Invoking(() => new RsltBlock(data)).Should().NotThrow();
        FluentActions.Invoking(() => new RsltBlock(withTail)).Should().Throw<ResourceFormatException>()
            .WithMessage("*refusing to drop the unread data*");
    }

    /// <summary>Legacy-layout versions keep legacy's behaviour: no end-of-data check (RSLT.cs lines 76-121).</summary>
    [Fact]
    public void RsltBlock_Parse_LegacyVersionWithUnreadData_DoesNotThrow()
    {
        var data = CreateMinimalRslt();
        BitConverter.GetBytes(8u).CopyTo(data, 4);
        byte[] withTail = [.. data, .. new byte[32]];

        FluentActions.Invoking(() => new RsltBlock(withTail)).Should().NotThrow();
    }

    [Fact]
    public void Parse_RouteCountLargerThanData_ThrowsBeforeAllocating()
    {
        var data = CreateMinimalRslt();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), 0x7FFFFFFF); // routes

        var act = () => new RsltBlock(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*RSLT part*");
    }
}
