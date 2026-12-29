using AwesomeAssertions;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for RigResource parsing and serialization.
/// </summary>
public class RigResourceTests
{
    /// <summary>
    /// Creates a minimal Clear format RIG with version 4.
    /// </summary>
    private static byte[] CreateClearFormatRig()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Version
        writer.Write(4u); // Major
        writer.Write(2u); // Minor

        // Bone count
        writer.Write(1); // 1 bone

        // Bone 1: Position, Orientation, Scaling, Name, indices, hash, unknown2
        writer.Write(1.0f); // Position.X
        writer.Write(2.0f); // Position.Y
        writer.Write(3.0f); // Position.Z
        writer.Write(0.0f); // Orientation.X (quaternion)
        writer.Write(0.0f); // Orientation.Y
        writer.Write(0.0f); // Orientation.Z
        writer.Write(1.0f); // Orientation.W
        writer.Write(1.0f); // Scaling.X
        writer.Write(1.0f); // Scaling.Y
        writer.Write(1.0f); // Scaling.Z

        // Name: "root"
        byte[] nameBytes = System.Text.Encoding.UTF8.GetBytes("root");
        writer.Write(nameBytes.Length);
        writer.Write(nameBytes);

        writer.Write(-1); // OpposingBoneIndex
        writer.Write(-1); // ParentBoneIndex
        writer.Write(0x12345678u); // Hash
        writer.Write(0u); // Unknown2

        // Skeleton name (version 4+)
        byte[] skelNameBytes = System.Text.Encoding.UTF8.GetBytes("TestSkeleton");
        writer.Write(skelNameBytes.Length);
        writer.Write(skelNameBytes);

        // IK chain count (version 4+)
        writer.Write(0); // No IK chains

        return ms.ToArray();
    }

    /// <summary>
    /// Creates a Clear format RIG with IK chains.
    /// </summary>
    private static byte[] CreateClearFormatRigWithIkChains()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Version
        writer.Write(4u); // Major
        writer.Write(2u); // Minor

        // Bone count = 0 (for simplicity)
        writer.Write(0);

        // Skeleton name
        byte[] skelNameBytes = System.Text.Encoding.UTF8.GetBytes("IKTest");
        writer.Write(skelNameBytes.Length);
        writer.Write(skelNameBytes);

        // IK chain count
        writer.Write(1); // 1 IK chain

        // IK chain 1
        writer.Write(2); // Bone count in chain
        writer.Write(0); // Bone 0
        writer.Write(1); // Bone 1

        // 11 info node indices (version 4+)
        for (int i = 0; i < 11; i++)
            writer.Write(i); // InfoNode indices

        writer.Write(100); // PoleVectorIndex
        writer.Write(101); // SlotInfoIndex (version 4+)
        writer.Write(102); // SlotOffsetIndex
        writer.Write(103); // RootIndex

        return ms.ToArray();
    }

    /// <summary>
    /// Creates a RawGranny format RIG (passthrough data).
    /// </summary>
    private static byte[] CreateRawGrannyRig()
    {
        // Just some arbitrary bytes that don't match Clear format detection
        return [0x47, 0x52, 0x41, 0x4E, 0x4E, 0x59, 0x32, 0x00, 0x01, 0x02, 0x03, 0x04];
    }

    /// <summary>
    /// Creates a WrappedGranny format RIG.
    /// </summary>
    private static byte[] CreateWrappedGrannyRig()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Magic: 0x8EAF13DE followed by 0x00000000
        writer.Write(0x8EAF13DEu);
        writer.Write(0x00000000u);
        writer.Write([0x01, 0x02, 0x03, 0x04]); // Some data

        return ms.ToArray();
    }

    [Fact]
    public void RigResource_Parse_ClearFormat_ParsesCorrectly()
    {
        // Arrange
        var data = CreateClearFormatRig();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);

        // Act
        var resource = new RigResource(key, data);

        // Assert
        resource.Format.Should().Be(RigFormat.Clear);
        resource.Major.Should().Be(4);
        resource.Minor.Should().Be(2);
        resource.Bones.Should().HaveCount(1);
        resource.Bones[0].Name.Should().Be("root");
        resource.Bones[0].Hash.Should().Be(0x12345678u);
        resource.Bones[0].Position.X.Should().Be(1.0f);
        resource.Bones[0].Position.Y.Should().Be(2.0f);
        resource.Bones[0].Position.Z.Should().Be(3.0f);
        resource.Bones[0].ParentBoneIndex.Should().Be(-1);
        resource.SkeletonName.Should().Be("TestSkeleton");
        resource.IkChains.Should().BeEmpty();
    }

    [Fact]
    public void RigResource_Parse_ClearFormatWithIkChains_ParsesCorrectly()
    {
        // Arrange
        var data = CreateClearFormatRigWithIkChains();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);

        // Act
        var resource = new RigResource(key, data);

        // Assert
        resource.Format.Should().Be(RigFormat.Clear);
        resource.SkeletonName.Should().Be("IKTest");
        resource.Layout.Should().Be(RigLayout.Extended, "only the s4pi layout reads this data, as the compact layout leaves bytes over");
        resource.IkChains.Should().HaveCount(1);
        resource.IkChains[0].Bones.Should().HaveCount(2);
        resource.IkChains[0].Bones[0].Should().Be(0);
        resource.IkChains[0].Bones[1].Should().Be(1);
        resource.IkChains[0].PoleVectorIndex.Should().Be(100);
        resource.IkChains[0].SlotInfoIndex.Should().Be(101);
        resource.IkChains[0].SlotOffsetIndex.Should().Be(102);
        resource.IkChains[0].RootIndex.Should().Be(103);
    }

    [Fact]
    public void RigResource_Parse_RawGrannyFormat_DetectsCorrectly()
    {
        // Arrange
        var data = CreateRawGrannyRig();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);

        // Act
        var resource = new RigResource(key, data);

        // Assert
        resource.Format.Should().Be(RigFormat.RawGranny);
        resource.RawGrannyData.ToArray().Should().BeEquivalentTo(data);
        resource.Bones.Should().BeEmpty();
    }

    [Fact]
    public void RigResource_Parse_WrappedGrannyFormat_DetectsCorrectly()
    {
        // Arrange
        var data = CreateWrappedGrannyRig();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);

        // Act
        var resource = new RigResource(key, data);

        // Assert
        resource.Format.Should().Be(RigFormat.WrappedGranny);
        resource.RawGrannyData.ToArray().Should().BeEquivalentTo(data);
    }

    [Fact]
    public void RigResource_Serialize_ClearFormat_RoundTrips()
    {
        // Arrange
        var originalData = CreateClearFormatRig();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);
        var resource = new RigResource(key, originalData);

        // Act
        var serialized = resource.Data.ToArray();

        // Assert
        serialized.Should().BeEquivalentTo(originalData);
    }

    [Fact]
    public void RigResource_Serialize_RawGrannyFormat_RoundTrips()
    {
        // Arrange
        var originalData = CreateRawGrannyRig();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);
        var resource = new RigResource(key, originalData);

        // Act
        var serialized = resource.Data.ToArray();

        // Assert
        serialized.Should().BeEquivalentTo(originalData);
    }

    [Fact]
    public void RigResource_EmptyData_InitializesDefaults()
    {
        // Arrange
        var key = new ResourceKey(RigResource.TypeId, 0, 0);

        // Act
        var resource = new RigResource(key, ReadOnlyMemory<byte>.Empty);

        // Assert
        resource.Format.Should().Be(RigFormat.Clear);
        resource.Major.Should().Be(3, "all 19,206 non-empty rigs of the game are 3.1");
        resource.Minor.Should().Be(1);
        resource.Layout.Should().Be(RigLayout.Compact, "the layout of every game rig and of TS4 MorphMaker, the first reference for this format");
        resource.Bones.Should().BeEmpty();
        resource.IkChains.Should().BeEmpty();
    }

    [Fact]
    public void RigResource_NewRig_WritesTheGameLayoutWithNoSkeletonNameAndShortIkChains()
    {
        // Version 3.1 is the only version of the game data. Its layout has no skeleton name and the short IK chain.
        var resource = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), ReadOnlyMemory<byte>.Empty);
        resource.AddBone(new RigBone { Name = "b", Hash = 1 });
        resource.AddIkChain(new IkChain { RootIndex = 5 });

        byte[] data = resource.Data.ToArray();

        // header 12 + bone (60 + 1 name byte) + IK count 4 + chain (bone count 4 + pole, slot offset, root 12)
        data.Length.Should().Be(12 + 61 + 4 + 16);
        BinaryPrimitives.ReadUInt32LittleEndian(data).Should().Be(3);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)).Should().Be(1);
        new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data).IkChains[0].RootIndex.Should().Be(5);
    }

    [Fact]
    public void RigResource_AddBone_AddsBoneToList()
    {
        // Arrange
        var key = new ResourceKey(RigResource.TypeId, 0, 0);
        var resource = new RigResource(key, ReadOnlyMemory<byte>.Empty);
        var bone = new RigBone
        {
            Name = "TestBone",
            Hash = 0xABCD1234
        };

        // Act
        resource.AddBone(bone);

        // Assert
        resource.Bones.Should().HaveCount(1);
        resource.Bones[0].Name.Should().Be("TestBone");
        resource.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void RigResource_FindBone_FindsByName()
    {
        // Arrange
        var data = CreateClearFormatRig();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);
        var resource = new RigResource(key, data);

        // Act
        var bone = resource.FindBone("root");

        // Assert
        bone.Should().NotBeNull();
        bone!.Name.Should().Be("root");
    }

    [Fact]
    public void RigResource_FindBone_FindsByHash()
    {
        // Arrange
        var data = CreateClearFormatRig();
        var key = new ResourceKey(RigResource.TypeId, 0, 0);
        var resource = new RigResource(key, data);

        // Act
        var bone = resource.FindBone(0x12345678u);

        // Assert
        bone.Should().NotBeNull();
        bone!.Hash.Should().Be(0x12345678u);
    }

    [Fact]
    public void RigBone_Equals_IdenticalBones_ReturnsTrue()
    {
        // Arrange
        var bone1 = new RigBone
        {
            Name = "Test",
            Hash = 0x1234,
            Position = new MeshVector3(1, 2, 3)
        };
        var bone2 = new RigBone
        {
            Name = "Test",
            Hash = 0x1234,
            Position = new MeshVector3(1, 2, 3)
        };

        // Assert
        bone1.Equals(bone2).Should().BeTrue();
    }

    [Fact]
    public void IkChain_Equals_IdenticalChains_ReturnsTrue()
    {
        // Arrange
        var chain1 = new IkChain { PoleVectorIndex = 10, RootIndex = 20 };
        chain1.Bones.Add(1);
        chain1.Bones.Add(2);

        var chain2 = new IkChain { PoleVectorIndex = 10, RootIndex = 20 };
        chain2.Bones.Add(1);
        chain2.Bones.Add(2);

        // Assert
        chain1.Equals(chain2).Should().BeTrue();
    }

    /// <summary>
    /// Regression (real data): game rigs are Clear format major 3 / minor 1 with no skeleton name but a
    /// trailing IK chain list. Legacy reads the list when (major &gt;= 4 || isTS4) and isTS4 is always true
    /// (RigResource.cs lines 33, 93-96, 139-149); the port skipped it for major 3 and dropped 4 bytes.
    /// </summary>
    [Fact]
    public void RigResource_Major3_RealLayout_RoundTripsWithIkChains()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write(3u); // Major
        writer.Write(1u); // Minor
        writer.Write(1);  // bone count
        for (int f = 0; f < 10; f++) writer.Write(f == 6 ? 1.0f : 0.0f); // position, orientation, scaling
        writer.Write(7);
        writer.Write("_FX_INT"u8.ToArray());
        writer.Write(9);   // opposing
        writer.Write(1);   // parent
        writer.Write(0xCEA49514u); // hash
        writer.Write(0x913Cu);     // unknown2
        // no skeleton name for major 3 (isTS4)
        writer.Write(1);   // IK chain count
        writer.Write(2);   // chain bone count
        writer.Write(0);
        writer.Write(0);
        writer.Write(5);   // pole vector
        writer.Write(6);   // slot offset
        writer.Write(7);   // root
        var data = ms.ToArray();

        var resource = new RigResource(new ResourceKey(0x8EAF13DE, 0, 0), data);

        resource.Major.Should().Be(3);
        resource.IkChains.Should().HaveCount(1);
        resource.IkChains[0].RootIndex.Should().Be(7);
        resource.Data.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// Legacy RigResource.cs lines 94, 142-143, 213 and 230-231 read/write the bone and skeleton names as
    /// <c>new String(r.ReadChars(r.ReadInt32()))</c> / <c>w.Write(Name.Length); w.Write(Name.ToCharArray())</c>:
    /// an Int32 char count followed by the chars as UTF-8, not a byte count.
    /// </summary>
    [Fact]
    public void RigResource_NonAsciiNames_UseCharCountPrefix()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);
        writer.Write(4u); // Major
        writer.Write(2u); // Minor
        writer.Write(1); // bone count
        foreach (float f in new[] { 0f, 0f, 0f, 0f, 0f, 0f, 1f, 1f, 1f, 1f })
            writer.Write(f); // Position, Orientation, Scaling
        writer.Write(1); // bone name: 1 char ...
        writer.Write(new byte[] { 0xC3, 0xA9 }); // ... "é" as UTF-8
        writer.Write(-1); // OpposingBoneIndex
        writer.Write(-1); // ParentBoneIndex
        writer.Write(0x12345678u); // Hash
        writer.Write(0u); // Unknown2
        writer.Write(1); // skeleton name: 1 char ...
        writer.Write(new byte[] { 0xC3, 0xA9 }); // ... "é"
        writer.Write(0); // IK chain count
        var data = ms.ToArray();

        var resource = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        resource.Bones.Should().ContainSingle().Which.Name.Should().Be("é");
        resource.Bones[0].Hash.Should().Be(0x12345678u);
        resource.SkeletonName.Should().Be("é");
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RigResource_NewNonAsciiNames_SerializeCharCount()
    {
        // The skeleton name exists only in the extended layout of major 4, which only a rig that was loaded with it
        // writes (DECISIONS.md D-0026).
        var resource = Extended42();
        resource.IkChains.Clear();
        resource.SkeletonName = "é";
        resource.AddBone(new RigBone { Name = "é", Hash = 1 });

        byte[] serialized = resource.Data.ToArray();

        byte[] charCountThenUtf8 = [0x01, 0x00, 0x00, 0x00, 0xC3, 0xA9];
        int first = serialized.AsSpan().IndexOf(charCountThenUtf8);
        first.Should().BeGreaterThan(0, "the bone name is written as char count 1 + C3 A9");
        serialized.AsSpan(first + 1).IndexOf(charCountThenUtf8).Should().BeGreaterThan(0,
            "the skeleton name is written the same way");
        var parsed = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), serialized);
        parsed.Bones[0].Name.Should().Be("é");
        parsed.SkeletonName.Should().Be("é");
    }

    // Layout of MorphMaker's reader (legacy_references/TS4MorphMaker/src/RIG.cs lines 169-186 for the rig, 310-334 for
    // a bone, 459-471 for an IK chain) for version 3.1. The expected values of the tests below come from it.
    // 2 bones, one IK chain of 3 bones.
    private static byte[] Version31Rig(bool withIkChain = true, uint major = 3)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(major);   // version
        w.Write(1u);   // minor version
        w.Write(2);    // bone count
        // bone 0 "root": position (1, 2, 3), orientation (0, 0, 0, 1), scaling (1, 1, 1)
        foreach (float f in new[] { 1f, 2f, 3f, 0f, 0f, 0f, 1f, 1f, 1f, 1f }) w.Write(f);
        w.Write(4); w.Write("root"u8.ToArray());
        w.Write(0);              // opposing bone: its own index
        w.Write(-1);             // parent
        w.Write(0xAABBCCDDu);    // hash
        w.Write(0x913Cu);        // flags
        // bone 1 "child": position (4, 5, 6), orientation (0.5, 0.5, 0.5, 0.5), scaling (2, 2, 2)
        foreach (float f in new[] { 4f, 5f, 6f, 0.5f, 0.5f, 0.5f, 0.5f, 2f, 2f, 2f }) w.Write(f);
        w.Write(5); w.Write("child"u8.ToArray());
        w.Write(1);              // opposing bone: its own index
        w.Write(0);              // parent
        w.Write(0x11223344u);    // hash
        w.Write(0u);             // flags
        if (withIkChain)
        {
            w.Write(1);          // IK chain count
            w.Write(3); w.Write(0); w.Write(1); w.Write(0);   // 3 bones
            w.Write(1);          // pole vector
            w.Write(0);          // slot offset
            w.Write(0);          // root
        }
        else
        {
            w.Write(0);
        }
        return ms.ToArray();
    }

    [Fact]
    public void RigResource_Version31_ReadsEveryFieldAsMorphMakerDoes()
    {
        byte[] data = Version31Rig();

        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        data.Length.Should().Be(12 + 64 + 65 + 4 + 28);
        rig.Format.Should().Be(RigFormat.Clear);
        rig.Major.Should().Be(3);
        rig.Minor.Should().Be(1);
        rig.SkeletonName.Should().BeNull("a version 3 rig has no skeleton name");
        rig.Bones.Should().HaveCount(2);
        var b0 = rig.Bones[0];
        (b0.Position.X, b0.Position.Y, b0.Position.Z).Should().Be((1f, 2f, 3f));
        (b0.Orientation.X, b0.Orientation.Y, b0.Orientation.Z, b0.Orientation.W).Should().Be((0f, 0f, 0f, 1f));
        (b0.Scaling.X, b0.Scaling.Y, b0.Scaling.Z).Should().Be((1f, 1f, 1f));
        b0.Name.Should().Be("root");
        b0.OpposingBoneIndex.Should().Be(0);
        b0.ParentBoneIndex.Should().Be(-1);
        b0.Hash.Should().Be(0xAABBCCDDu);
        b0.Unknown2.Should().Be(0x913Cu);
        var b1 = rig.Bones[1];
        (b1.Position.X, b1.Position.Y, b1.Position.Z).Should().Be((4f, 5f, 6f));
        (b1.Orientation.X, b1.Orientation.Y, b1.Orientation.Z, b1.Orientation.W).Should().Be((0.5f, 0.5f, 0.5f, 0.5f));
        (b1.Scaling.X, b1.Scaling.Y, b1.Scaling.Z).Should().Be((2f, 2f, 2f));
        b1.Name.Should().Be("child");
        b1.OpposingBoneIndex.Should().Be(1);
        b1.ParentBoneIndex.Should().Be(0);
        b1.Hash.Should().Be(0x11223344u);
        b1.Unknown2.Should().Be(0u);
        rig.IkChains.Should().ContainSingle();
        var chain = rig.IkChains[0];
        chain.Bones.Should().Equal(0, 1, 0);
        chain.PoleVectorIndex.Should().Be(1);
        chain.SlotOffsetIndex.Should().Be(0);
        chain.RootIndex.Should().Be(0);
        chain.InfoNodeIndices.Should().AllBeEquivalentTo(0, "a version 3 chain has no info nodes");
        chain.SlotInfoIndex.Should().Be(0);
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RigResource_Version31WithNoIkChains_RoundTripsByteIdentical()
    {
        byte[] data = Version31Rig(withIkChain: false);

        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        rig.IkChains.Should().BeEmpty();
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RigResource_TruncatedAtAnyLength_IsAResourceFormatError()
    {
        byte[] data = Version31Rig();

        // Below 8 bytes the data is not a Clear rig and is kept as raw data, so the cut starts at 8.
        for (int length = 8; length < data.Length; length++)
        {
            var act = () => new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"the rig is cut to {length} of {data.Length} bytes");
        }
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(1000)]
    [InlineData(-1)]
    public void RigResource_BoneCountLargerThanTheData_IsAResourceFormatError(int boneCount)
    {
        byte[] data = Version31Rig();
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), boneCount);

        var act = () => new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(4u)]
    public void RigResource_IkChainCountLargerThanTheData_IsAResourceFormatError(uint major)
    {
        // Version 4.2 with no bones and an empty skeleton name, then an IK chain count that the data cannot hold.
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(major); w.Write(major == 4 ? 2u : 1u); w.Write(0);
        if (major == 4) w.Write(0);
        w.Write(int.MaxValue);

        var act = () => new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), ms.ToArray());

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void RigResource_BytesAfterTheLastIkChain_AreRefused()
    {
        // Planned difference from legacy: s4pi does not check. Serialize would drop the bytes without a word.
        byte[] data = [.. Version31Rig(), 0x00];

        var act = () => new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*unexpected bytes*");
    }

    // The writer refuses every state that the reader refuses (the save must give a rig that opens again). The limits
    // come from the reader (RigResource.ParseClear, RigBone.Read, IkChain.Read): 10,000 bones, 1,000 IK chains,
    // 1,000 bones in a chain, 1,024 chars in a name, and the extended layout only for version 4.1 and 4.2.

    private static RigResource Rig31() => new(new ResourceKey(RigResource.TypeId, 0, 0), Version31Rig());

    // A rig that the reader gives the extended layout of s4pi (version 4.2, the name "IKTest", one long chain). Only
    // such a rig writes that layout (DECISIONS.md D-0026).
    private static RigResource Extended42(uint minor = 2)
    {
        byte[] data = CreateClearFormatRigWithIkChains();
        data[4] = (byte)minor;
        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);
        rig.Layout.Should().Be(RigLayout.Extended);
        return rig;
    }

    // The bytes of Version31Rig with another version.
    private static byte[] Version31RigAs(uint major, uint minor) =>
        [.. BitConverter.GetBytes(major), .. BitConverter.GetBytes(minor), .. Version31Rig().AsSpan(8)];

    private static void ReadsBack(RigResource rig)
    {
        var bytes = rig.Data.ToArray();
        var reread = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), bytes);
        reread.Format.Should().Be(RigFormat.Clear);
        reread.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Writer_RefusesABoneNameLongerThanTheReaderAccepts()
    {
        var rig = Rig31();
        rig.Bones[1].Name = new string('x', 1025);

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("RIG bone 1 name \"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx...\" has 1025 UTF-16 chars but the reader accepts at most 1024*");
        rig.Bones[1].Name = new string('x', 1024);
        ReadsBack(rig);
    }

    [Fact]
    public void Writer_CountsTheNameInUtf16Chars_AsTheReaderDoes()
    {
        // The stored length is a count of chars, not of bytes (legacy RigResource.cs line 213 reads it with ReadChars).
        // U+00E9 is 1 UTF-16 char and 2 UTF-8 bytes: 1,024 of them are accepted by both sides, and one more is refused.
        var rig = Rig31();
        rig.Bones[0].Name = new string('\u00E9', 1024);
        ReadsBack(rig);

        rig.Bones[0].Name = new string('\u00E9', 1025);
        var act = () => rig.Data;
        act.Should().Throw<InvalidOperationException>().WithMessage("*bone 0 name*1025 UTF-16 chars*");
    }

    [Fact]
    public void Writer_CountsASurrogatePairAsTwoChars_AsTheReaderDoes()
    {
        // U+1F600 is 1 code point, 2 UTF-16 chars (a surrogate pair) and 4 UTF-8 bytes. Legacy ReadChars counts UTF-16
        // chars (RigResource.cs line 213), so the reader takes 512 of them (1,024 chars) as the longest name. A count
        // of code points would also accept 513.
        var rig = Rig31();
        string longest = string.Concat(Enumerable.Repeat("\U0001F600", 512));
        rig.Bones[0].Name = longest;
        var reread = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), rig.Data.ToArray());
        reread.Bones[0].Name.Should().Be(longest);
        ReadsBack(rig);

        rig.Bones[0].Name = string.Concat(Enumerable.Repeat("\U0001F600", 513));
        var act = () => rig.Data;
        act.Should().Throw<InvalidOperationException>().WithMessage("*bone 0 name*1026 UTF-16 chars*");
    }

    [Fact]
    public void Writer_RefusesASkeletonNameLongerThanTheReaderAccepts()
    {
        var rig = Extended42();
        rig.SkeletonName = new string('s', 1025);

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("RIG skeleton name \"sss*\" has 1025 UTF-16 chars*at most 1024*");
        rig.SkeletonName = new string('s', 1024);
        ReadsBack(rig);
    }

    [Fact]
    public void Writer_RefusesMoreBonesThanTheReaderAccepts()
    {
        var rig = Rig31();
        while (rig.Bones.Count < 10001)
            rig.Bones.Add(new RigBone());

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("RIG has 10001 bones but the reader accepts at most 10000. Remove bones.");
        rig.Bones.RemoveAt(rig.Bones.Count - 1);
        ReadsBack(rig);
    }

    [Fact]
    public void Writer_RefusesMoreIkChainsThanTheReaderAccepts()
    {
        var rig = Rig31();
        while (rig.IkChains.Count < 1001)
            rig.IkChains.Add(new IkChain());

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("RIG has 1001 IK chains but the reader accepts at most 1000. Remove IK chains.");
        rig.IkChains.RemoveAt(rig.IkChains.Count - 1);
        ReadsBack(rig);
    }

    [Fact]
    public void Writer_RefusesAnIkChainWithMoreBonesThanTheReaderAccepts()
    {
        var rig = Rig31();
        rig.IkChains[0].Bones.AddRange(Enumerable.Repeat(0, 1001 - rig.IkChains[0].Bones.Count));

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("RIG IK chain 0 has 1001 bones but the reader accepts at most 1000*");
        rig.IkChains[0].Bones.RemoveAt(0);
        ReadsBack(rig);
    }

    [Theory]
    [InlineData(5u, 1u)]
    [InlineData(2u, 1u)]
    [InlineData(3u, 3u)]
    [InlineData(4u, 0u)]
    [InlineData(4u, 3u)]
    [InlineData(0x8EAF13DEu, 0u)]
    public void Writer_CompactRigOfAnyVersionLoadedWithIt_ReadsBackAsClear(uint major, uint minor)
    {
        // TS4 MorphMaker reads every RIG as the Clear format (RIG.cs lines 169-186), with no test of the version, and
        // the reader follows it (DECISIONS.md D-0024). s4pi (RigResource.cs lines 58-72) takes only 3 or 4 and 1 or 2 as
        // Clear. 0x8EAF13DE.0 is the version that s4pi takes as wrapped Granny data. A version other than 3.1 is kept
        // only (DECISIONS.md D-0026), so the rig is loaded with it and then edited.
        var rig = Read(Version31RigAs(major, minor));
        rig.Bones[1].Hash = 0x55667788;

        var reread = ReadBack(rig);

        reread.Format.Should().Be(RigFormat.Clear);
        reread.Major.Should().Be(major);
        reread.Minor.Should().Be(minor);
        reread.Layout.Should().Be(RigLayout.Compact);
        reread.Bones.Select(b => (b.Name, b.Hash)).Should().Equal(("root", 0xAABBCCDDu), ("child", 0x55667788u));
        reread.IkChains.Should().ContainSingle().Which.Bones.Should().Equal(0, 1, 0);
        ReadsBack(rig);
    }

    [Theory]
    [InlineData(5u, 1u)]
    [InlineData(4u, 3u)]
    [InlineData(4u, 0u)]
    public void Writer_ExtendedRigChangedToAVersionOtherThanTheLoadedOne_IsRefused(uint major, uint minor)
    {
        // The reader reads the s4pi layout only for 4.1 and 4.2, the only versions that s4pi reads it for (RigResource.cs
        // lines 58-72 and 93-96), and a version other than 3.1 is written only for a rig that was loaded with it.
        var rig = Extended42();
        rig.SkeletonName = "auRig";
        rig.Major = major;
        rig.Minor = minor;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            $"RIG: the version is {major}.{minor} (Major {major}, Minor {minor}). The game has rigs of version 3.1 only, and TS4 MorphMaker writes no rig. Version {major}.{minor} is written only for a rig that was loaded with it. Set Major to 3 and Minor to 1, or set them back to 4 and 2, the version that the rig was loaded with.");
        rig.Major = 4;
        rig.Minor = 2;
        var reread = ReadBack(rig);
        reread.Layout.Should().Be(RigLayout.Extended);
        reread.SkeletonName.Should().Be("auRig");
    }

    [Theory]
    [InlineData(5u, 1u)]
    [InlineData(4u, 2u)]
    public void Writer_CompactRigOfAKeptVersionSetToExtended_IsRefused(uint major, uint minor)
    {
        // The extended layout is kept only: a rig that the reader gave the compact layout does not get it, also at 4.2,
        // where it would change the bytes.
        var rig = Read(Version31RigAs(major, minor));
        rig.Layout = RigLayout.Extended;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            $"RIG: Layout is Extended at version {major}.{minor}. The game has rigs of the compact layout only, and TS4 MorphMaker writes no rig (it reads every rig with the compact layout). The extended layout is written only for a rig that was loaded with it. Set Layout to RigLayout.Compact, which stores no skeleton name and no long IK chain field.");
        rig.Layout = RigLayout.Compact;
        rig.Data.ToArray().Should().Equal(Version31RigAs(major, minor));
    }

    [Fact]
    public void Writer_Major5Compact_RefusesASkeletonName_AndSaysWhichRigStoresIt()
    {
        var rig = Read(Version31RigAs(5, 1));
        rig.SkeletonName = "auRig";

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG version 5.1 with Layout Compact has no skeleton name, so the name \"auRig\" would be lost. Only a rig that was loaded with Layout Extended stores it, so set SkeletonName to null.");
    }

    [Theory]
    [InlineData(new byte[] { 0x05, 0, 0, 0, 0x01, 0, 0, 0 }, 5u, 1u)]
    [InlineData(new byte[] { 0x04, 0, 0, 0, 0x03, 0, 0, 0 }, 4u, 3u)]
    [InlineData(new byte[] { 0x00, 0, 0, 0, 0x00, 0, 0, 0 }, 0u, 0u)]
    [InlineData(new byte[] { 0xDE, 0x13, 0xAF, 0x8E, 0x00, 0, 0, 0 }, 0x8EAF13DEu, 0u)]
    public void Reader_VersionThatS4piPassesThroughAsRaw_IsReadAsClear_AsMorphMakerDoes(byte[] version, uint major, uint minor)
    {
        // Planned difference from legacy: s4pi gives raw Granny data for these first 8 bytes (RigResource.cs lines
        // 58-72), MorphMaker reads the version, the bones and the IK chains (RIG.cs lines 169-186). The rest of the data
        // is the 3.1 rig of Version31Rig, which the compact layout reads to the end.
        byte[] data = [.. version, .. Version31Rig().AsSpan(8)];

        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        rig.Format.Should().Be(RigFormat.Clear);
        rig.Major.Should().Be(major);
        rig.Minor.Should().Be(minor);
        rig.Layout.Should().Be(RigLayout.Compact);
        rig.RawGrannyData.IsEmpty.Should().BeTrue();
        rig.Bones.Select(b => (b.Name, b.Hash)).Should().Equal(("root", 0xAABBCCDDu), ("child", 0x11223344u));
        rig.IkChains.Should().ContainSingle().Which.Bones.Should().Equal(0, 1, 0);
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Reader_Version43WithTheS4piLayout_IsRawGranny_AndKeepsItsBytes()
    {
        // The compact layout does not read this data: after the bone it reads the skeleton name length 12 as an IK chain
        // count that the 16 bytes left cannot hold. s4pi does not take 4.3 as Clear (RigResource.cs lines 58-72), so the
        // s4pi reading is raw Granny data, as in TS4Tools 0.7.0.
        byte[] data = CreateClearFormatRig();
        data[4] = 3;

        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        rig.Format.Should().Be(RigFormat.RawGranny);
        rig.RawGrannyData.ToArray().Should().Equal(data);
        rig.Bones.Should().BeEmpty();
        rig.Major.Should().Be(3u, "a rig that is not read as Clear keeps the version of a new rig");
        rig.Minor.Should().Be(1u);
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Reader_Version31ThatTheClearReadingRefuses_IsStillAParseError()
    {
        // s4pi takes 3.1 as Clear too, so no reading passes it through as raw data.
        byte[] data = [.. Version31Rig(), 0x00];

        var act = () => new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Writer_RawGranny_RefusesDataThatReadsBackAsClear_OrIsRefused_OrIsEmpty()
    {
        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), CreateRawGrannyRig());

        byte[] readAsClear = [0x05, 0, 0, 0, .. Version31Rig().AsSpan(4)];
        rig.SetRawGrannyData(readAsClear);
        var clear = () => rig.Data;
        clear.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG raw Granny data of 173 bytes cannot be written: the reader reads it as a Clear rig, so it would read back with other values. To store it as a Clear rig, make a new RigResource from these bytes (SetRawGrannyData always keeps the data as raw Granny data). To store raw Granny data, set data that the reader does not read as a Clear rig.");

        // The first way of the message: a new resource from the same bytes is a Clear rig, and it writes them
        var asClear = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), readAsClear);
        asClear.Format.Should().Be(RigFormat.Clear);
        asClear.Data.ToArray().Should().Equal(readAsClear);

        rig.SetRawGrannyData(Version31Rig().AsSpan(0, 20));
        var refused = () => rig.Data;
        refused.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG raw Granny data of 20 bytes cannot be written: it starts with the Clear version 3.1, and the reader refuses it as a Clear rig (*). To store a Clear rig, correct the data and make a new RigResource from it (SetRawGrannyData always keeps the data as raw Granny data). To store raw Granny data, set data that the reader does not read as a Clear rig: data that starts with the version 3.1, 3.2, 4.1 or 4.2 is always read as one.");

        // The first way of that message, on the same object, gives the other refusal: a new resource is needed
        rig.SetRawGrannyData(Version31Rig());
        var corrected = () => rig.Data;
        corrected.Should().Throw<InvalidOperationException>().WithMessage("*make a new RigResource from these bytes*");
        new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), Version31Rig()).Data.ToArray().Should().Equal(Version31Rig());

        rig.SetRawGrannyData([]);
        var empty = () => rig.Data;
        empty.Should().Throw<InvalidOperationException>().WithMessage("RIG raw Granny data is empty*");

        rig.SetRawGrannyData(CreateWrappedGrannyRig());
        var reread = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), rig.Data.ToArray());
        reread.Format.Should().Be(RigFormat.WrappedGranny, "raw data that reads back as wrapped Granny data is the same pass-through");
        reread.RawGrannyData.ToArray().Should().Equal(CreateWrappedGrannyRig());
    }

    [Fact]
    public void Writer_RefusesANullBoneOrIkChain()
    {
        var rig = Rig31();
        rig.Bones.Add(null!);
        var nullBone = () => rig.Data;
        nullBone.Should().Throw<InvalidOperationException>().WithMessage("RIG bone 2 is null*");
        rig.Bones.RemoveAt(2);

        rig.IkChains.Add(null!);
        var nullChain = () => rig.Data;
        nullChain.Should().Throw<InvalidOperationException>().WithMessage("RIG IK chain 1 is null*");
        rig.IkChains.RemoveAt(1);
        ReadsBack(rig);
    }

    // Below major 4 the layout has no skeleton name, no info nodes and no slot info index (legacy RigResource.cs lines
    // 93-94 and 365-390). The reader gives null and 0 for them, so the writer refuses any other value.

    private static RigResource NewRigWithChain()
    {
        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), ReadOnlyMemory<byte>.Empty);
        rig.AddBone(new RigBone { Name = "b", Hash = 1 });
        rig.AddIkChain(new IkChain { RootIndex = 5 });
        return rig;
    }

    private static RigResource ReadBack(RigResource rig) =>
        new(new ResourceKey(RigResource.TypeId, 0, 0), rig.Data.ToArray());

    [Fact]
    public void Writer_Major3_RefusesASkeletonName()
    {
        var rig = NewRigWithChain();
        rig.SkeletonName = "auRig";

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG version 3.1 has no skeleton name, so the name \"auRig\" would be lost. Only a rig that was loaded with Layout Extended stores it, so set SkeletonName to null.");
    }

    [Fact]
    public void Writer_Major3_RefusesAnInfoNodeIndexOtherThanZero()
    {
        var rig = NewRigWithChain();
        rig.IkChains[0].InfoNodeIndices[3] = 5;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG IK chain 0: InfoNodeIndices[3] is 5, but RIG version 3.1 does not store the info nodes*Only a rig that was loaded with Layout Extended stores it, so set InfoNodeIndices[3] to 0.");
    }

    [Fact]
    public void Writer_Major3_RefusesASlotInfoIndexOtherThanZero()
    {
        var rig = NewRigWithChain();
        rig.AddIkChain(new IkChain { SlotInfoIndex = -1 });

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG IK chain 1: SlotInfoIndex is -1, but RIG version 3.1 does not store it*Only a rig that was loaded with Layout Extended stores it, so set SlotInfoIndex to 0.");
    }

    [Fact]
    public void Writer_Major3_AcceptsAnEmptySkeletonNameAndZeroFields_AndReadsThemBack()
    {
        // The second way out of each message: null (or empty) and 0 are the values that the reader gives for major 3.
        var rig = NewRigWithChain();
        rig.SkeletonName = "";

        var reread = ReadBack(rig);

        reread.Major.Should().Be(3);
        reread.SkeletonName.Should().BeNull();
        reread.IkChains[0].InfoNodeIndices.Should().AllBeEquivalentTo(0);
        reread.IkChains[0].SlotInfoIndex.Should().Be(0);
        reread.IkChains[0].RootIndex.Should().Be(5);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    public void Writer_Major4_KeepsTheSkeletonNameAndTheLongChainFields(uint minor)
    {
        // A 4.x rig with Layout Extended stores the name and the long chain (legacy RigResource.cs lines 139-144 and
        // 392-418). The minor version gates no field. Only a rig that was loaded with that layout writes it
        // (DECISIONS.md D-0026), so the rig is read from bytes.
        var rig = Extended42(minor);
        rig.SkeletonName = "auRig";
        rig.IkChains[0].SlotInfoIndex = 7;
        rig.IkChains[0].InfoNodeIndices[0] = 5;
        rig.IkChains[0].InfoNodeIndices[10] = -1;

        var reread = ReadBack(rig);

        reread.Major.Should().Be(4);
        reread.Minor.Should().Be(minor);
        reread.Layout.Should().Be(RigLayout.Extended);
        reread.SkeletonName.Should().Be("auRig");
        reread.IkChains[0].SlotInfoIndex.Should().Be(7);
        reread.IkChains[0].InfoNodeIndices[0].Should().Be(5);
        reread.IkChains[0].InfoNodeIndices[10].Should().Be(-1);
        reread.IkChains[0].RootIndex.Should().Be(103);
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    public void Writer_ExtendedRigChangedTo31_NamesTheWayBackToTheLoadedForm(uint minor)
    {
        // The first way out of the message of a rig that was loaded with the extended layout: its version and layout.
        var rig = Extended42(minor);
        rig.Major = 3;
        rig.Minor = 1;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            $"RIG version 3.1 has no skeleton name, so the name \"IKTest\" would be lost. Set Major to 4, Minor to {minor} and Layout to RigLayout.Extended, or set SkeletonName to null.");
        rig.Major = 4;
        rig.Minor = minor;
        rig.Layout = RigLayout.Compact;
        act.Should().Throw<InvalidOperationException>().WithMessage(
            $"RIG version 4.{minor} with Layout Compact has no skeleton name, so the name \"IKTest\" would be lost. Set Layout to RigLayout.Extended, or set SkeletonName to null.");
        rig.Layout = RigLayout.Extended;
        byte[] expected = CreateClearFormatRigWithIkChains();
        expected[4] = (byte)minor;
        rig.Data.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void Writer_GameRig31_SavesWithNoEdit()
    {
        // The real layout of a game rig (3.1, short chains) reads with null and 0 for the absent fields, so it saves.
        var rig = Rig31();
        rig.IkChains.Should().NotBeEmpty();
        ReadsBack(rig);
    }

    [Fact]
    public void Writer_Rig42ChangedToMajor3_RefusesTheLongChainFields()
    {
        // A chain read from a 4.2 rig holds info nodes 0 to 10 and slot info index 101 (CreateClearFormatRigWithIkChains).
        var rig = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), CreateClearFormatRigWithIkChains());
        rig.SkeletonName = null;
        rig.Major = 3;
        rig.Minor = 1;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("RIG IK chain 0: InfoNodeIndices[1] is 1*");
    }

    // A lone surrogate (half of a UTF-16 pair) has no UTF-8 form. The s4pi writer (RigResource.cs lines 131, 142-143,
    // 222 and 230-231, BinaryWriter.Write(char[]) on new BinaryWriter(stream), .NET Framework 4.0) throws
    // EncoderFallbackException for it, so s4pi does not save the name. Modern .NET would store EF BF BD, and the name
    // would read back with U+FFFD. The writer refuses such a name with InvalidOperationException and names the bone,
    // the position and the code of the char.

    [Theory]
    [InlineData(@"bone\uDC00", 4, "DC00")]
    [InlineData(@"A\uD800", 1, "D800")]
    [InlineData(@"\uD83D\uD83D\uDE00", 0, "D83D")]
    [InlineData(@"a\uDE00\uD83D", 1, "DE00")]
    public void Writer_RefusesABoneNameWithALoneSurrogate(string name, int position, string code)
    {
        var rig = Rig31();
        rig.Bones[1].Name = System.Text.RegularExpressions.Regex.Unescape(name); // an attribute cannot hold half of a pair, so the data holds the escape as text

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            $"RIG bone 1 name holds half of a surrogate pair, U+{code} at char {position}. UTF-8 cannot store it*Remove the char or complete the surrogate pair.");
    }

    [Fact]
    public void Writer_AcceptsACompleteSurrogatePairInABoneName_AndReadsItBack()
    {
        // The way out of the message: complete the pair. U+1F600 is the pair D83D DE00 (4 UTF-8 bytes).
        var rig = Rig31();
        rig.Bones[1].Name = "bone\uD83D\uDE00";

        var reread = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), rig.Data.ToArray());

        reread.Bones[1].Name.Should().Be("bone\U0001F600");
        ReadsBack(rig);
    }

    [Fact]
    public void Writer_Major4_RefusesASkeletonNameWithALoneSurrogate_AndKeepsAPair()
    {
        var rig = Extended42();
        rig.SkeletonName = "rig\uD83D";

        var act = () => rig.Data;
        act.Should().Throw<InvalidOperationException>().WithMessage("RIG skeleton name holds half of a surrogate pair, U+D83D at char 3*");

        rig.SkeletonName = "rig\uDE00x";
        act.Should().Throw<InvalidOperationException>().WithMessage("RIG skeleton name holds half of a surrogate pair, U+DE00 at char 3*");

        rig.SkeletonName = "rig\U0001F600";
        var reread = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), rig.Data.ToArray());
        reread.SkeletonName.Should().Be("rig\U0001F600");
    }

    [Fact]
    public void Writer_NameCutInsideASurrogatePair_IsRefused_AndACutBeforeThePairSaves()
    {
        // 1,023 chars and an emoji give 1,025 UTF-16 chars. A cut to 1,024 chars keeps only the high surrogate, which
        // UTF-8 cannot store. A cut to 1,023 chars removes the whole pair.
        var rig = Rig31();
        string name = new string('x', 1023) + "\U0001F600";
        rig.Bones[0].Name = name;
        var tooLong = () => rig.Data;
        tooLong.Should().Throw<InvalidOperationException>()
            .WithMessage("*bone 0 name*has 1025 UTF-16 chars*Shorten the name to at most 1024 UTF-16 chars, and do not cut a surrogate pair in two.");

        rig.Bones[0].Name = name[..1024];
        var cut = () => rig.Data;
        cut.Should().Throw<InvalidOperationException>().WithMessage("RIG bone 0 name holds half of a surrogate pair, U+D83D at char 1023*");

        rig.Bones[0].Name = name[..1023];
        ReadsBack(rig);
    }

    [Fact]
    public void Reader_InvalidUtf8InAName_GivesNoLoneSurrogate_SoTheRigSavesWithNoEdit()
    {
        // ED A0 80 is the UTF-8 form of the surrogate U+D800, which UTF-8 does not allow. The reader replaces each
        // byte of it with U+FFFD, a valid char, as the legacy ReadChars does, so a rig that was read never holds a
        // lone surrogate and the writer does not refuse it.
        var rig = Rig31();
        rig.Bones[0].Name = "abc";
        byte[] bytes = rig.Data.ToArray();
        int at = bytes.AsSpan().IndexOf("abc"u8);
        bytes[at] = 0xED;
        bytes[at + 1] = 0xA0;
        bytes[at + 2] = 0x80;

        var reread = new RigResource(new ResourceKey(RigResource.TypeId, 0, 0), bytes);

        reread.Bones[0].Name.Should().Be("\uFFFD\uFFFD\uFFFD");
        byte[] replacement = [0xEF, 0xBF, 0xBD, 0xEF, 0xBF, 0xBD, 0xEF, 0xBF, 0xBD];
        reread.Data.ToArray().Should().Equal([.. bytes[..at], .. replacement, .. bytes[(at + 3)..]]);
    }

    // Major 4: s4pi (RigResource.cs lines 93-96, 365-390) reads a skeleton name and long IK chains, TS4 MorphMaker
    // (RIG.cs lines 169-186, 459-471) reads neither. The reader takes the layout that the data fits, MorphMaker first.

    private static RigResource Read(byte[] data) => new(new ResourceKey(RigResource.TypeId, 0, 0), data);

    // Version 4.2 with no bones, then the given ints.
    private static byte[] Rig42WithTail(params int[] tail)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(4u); w.Write(2u); w.Write(0);
        foreach (int value in tail) w.Write(value);
        return ms.ToArray();
    }

    [Fact]
    public void Reader_Major4_MorphMakerLayout_IsRead_AndGivesBackItsBytes()
    {
        // The 3.1 layout of MorphMaker with the major version 4: after the bones the IK chain count 1 and a short chain
        // of 3 bones. s4pi would read 1 as the length of the skeleton name and fails at the end of the data.
        byte[] data = Version31Rig(major: 4);

        var rig = Read(data);

        rig.Major.Should().Be(4);
        rig.Layout.Should().Be(RigLayout.Compact);
        rig.SkeletonName.Should().BeNull();
        rig.Bones.Select(b => b.Name).Should().Equal("root", "child");
        rig.IkChains.Should().ContainSingle();
        rig.IkChains[0].Bones.Should().Equal(0, 1, 0);
        rig.IkChains[0].PoleVectorIndex.Should().Be(1);
        rig.IkChains[0].SlotOffsetIndex.Should().Be(0);
        rig.IkChains[0].RootIndex.Should().Be(0);
        rig.IkChains[0].InfoNodeIndices.Should().AllBeEquivalentTo(0);
        rig.IkChains[0].SlotInfoIndex.Should().Be(0);
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Reader_Major4_S4piLayout_IsRead_AndGivesBackItsBytes()
    {
        byte[] data = CreateClearFormatRigWithIkChains();

        var rig = Read(data);

        rig.Layout.Should().Be(RigLayout.Extended);
        rig.IkChains[0].InfoNodeIndices.Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Reader_Major4_DataThatFitsBothLayouts_IsReadAsMorphMaker()
    {
        // s4pi would read: name length 4, 4 NUL chars, chain count 1, a long chain with no bones, InfoNodeIndices[9] = 2.
        // MorphMaker reads: chain count 4, then (0 bones, pole 1, slot offset 0, root 0), two chains of zeros, and a chain of
        // 2 bones (0, 0) with pole, slot offset and root 0. Both end at the last byte.
        byte[] data = Rig42WithTail(4, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0, 0);

        var rig = Read(data);

        rig.Layout.Should().Be(RigLayout.Compact, "MorphMaker is the first reference, so it wins when both layouts fit");
        rig.SkeletonName.Should().BeNull();
        rig.IkChains.Should().HaveCount(4);
        rig.IkChains[0].Bones.Should().BeEmpty();
        rig.IkChains[0].PoleVectorIndex.Should().Be(1);
        rig.IkChains[1].Bones.Should().BeEmpty();
        rig.IkChains[2].Bones.Should().BeEmpty();
        rig.IkChains[3].Bones.Should().Equal(0, 0);
        rig.IkChains[3].PoleVectorIndex.Should().Be(0);
        rig.IkChains[3].SlotOffsetIndex.Should().Be(0);
        rig.IkChains[3].RootIndex.Should().Be(0);
        rig.IkChains.Should().OnlyContain(c => c.SlotInfoIndex == 0 && c.InfoNodeIndices.All(i => i == 0));
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Reader_Major4_MorphMakerRigThatS4piReadsOnlyWithADamagedName_IsReadAsMorphMaker()
    {
        // MorphMaker: chain count 4, a chain of 128 bones (1, 126, then 126 zeros) with pole, slot offset and root 0,
        // and three chains of zeros. s4pi reaches the same end: name length 4, the name bytes 80 00 00 00, chain count
        // 1, and a long chain of 126 bones. The byte 0x80 is not valid UTF-8, so that reading gives U+FFFD and would
        // write EF BF BD: it does not give back the bytes. The MorphMaker reading does.
        int[] tail = [4, 128, 1, 126, .. new int[126], 0, 0, 0, .. new int[12]];
        byte[] data = Rig42WithTail(tail);

        var rig = Read(data);

        rig.Layout.Should().Be(RigLayout.Compact);
        rig.SkeletonName.Should().BeNull();
        rig.IkChains.Should().HaveCount(4);
        rig.IkChains[0].Bones.Should().HaveCount(128);
        rig.IkChains[0].Bones[0].Should().Be(1);
        rig.IkChains[0].Bones[1].Should().Be(126);
        rig.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Reader_Major4_S4piRigWithANameThatIsNotUtf8_IsReadAsS4piWhenMorphMakerCannotReadIt()
    {
        // s4pi: name length 4, the name bytes FF 00 00 00, chain count 0. MorphMaker would read 4 chains, the first
        // with 255 bones, and the data ends long before that. So only the s4pi layout reads the rig, and the name
        // gets U+FFFD for the byte 0xFF, as every RIG name does.
        byte[] data = Rig42WithTail(4, 0xFF, 0);

        var rig = Read(data);

        rig.Layout.Should().Be(RigLayout.Extended);
        rig.SkeletonName.Should().Be("\uFFFD\0\0\0");
        rig.IkChains.Should().BeEmpty();
        // The writer stores EF BF BD for U+FFFD: 2 bytes more than the file.
        rig.Data.Length.Should().Be(data.Length + 2);
        Read(rig.Data.ToArray()).SkeletonName.Should().Be("\uFFFD\0\0\0");
    }

    [Fact]
    public void Writer_Major4Extended_RefusesDataThatTheReaderWouldReadAsMorphMaker()
    {
        // The s4pi reading of the data of the test above (name of 4 NUL chars, one long chain with no bones,
        // InfoNodeIndices[9] = 2). Written with Layout Extended it gives the same bytes, which the reader takes as the
        // MorphMaker layout, so the writer refuses it.
        // A rig that the reader gives the extended layout (see the test above), because only such a rig writes it.
        var rig = Read(Rig42WithTail(4, 0xFF, 0));
        rig.Layout.Should().Be(RigLayout.Extended);
        rig.SkeletonName = "\0\0\0\0";
        var chain = new IkChain();
        chain.InfoNodeIndices[9] = 2;
        rig.AddIkChain(chain);

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG version 4.2 with Layout Extended gives data that also fits the compact layout, and the reader takes the compact layout first, so the rig would read back with other values. Change the skeleton name or the IK chains, or set Layout to RigLayout.Compact (which stores no skeleton name and no long IK chain field).");

        // A neighbouring rig: InfoNodeIndices[9] = 3 makes the compact layout fail (its last chain would need 3 bones).
        chain.InfoNodeIndices[9] = 3;
        var reread = ReadBack(rig);
        reread.Layout.Should().Be(RigLayout.Extended);
        reread.SkeletonName.Should().Be("\0\0\0\0");
        reread.IkChains.Should().ContainSingle();
        reread.IkChains[0].InfoNodeIndices[9].Should().Be(3);
    }

    [Fact]
    public void Reader_Major4_DataThatFitsNeitherLayout_IsRefused_WithBothReasons()
    {
        // After the bones: 0, 0, 0. s4pi reads an empty name and no chain, and 4 bytes remain. MorphMaker reads no
        // chain, and 8 bytes remain.
        byte[] data = Rig42WithTail(0, 0, 0);

        var act = () => Read(data);

        act.Should().Throw<ResourceFormatException>().WithMessage(
            "RIG version 4.2: the 12 bytes after the 0 bones (from offset 0xC) fit neither layout of major 4, so the rig is damaged or has a layout that this reader does not know. " +
            "The compact layout of TS4 MorphMaker (no skeleton name, short IK chains) fails with \"RIG: 8 unexpected bytes after the last field\". " +
            "The extended layout of s4pi (skeleton name and long IK chains) fails with \"RIG: 4 unexpected bytes after the last field\".");
        act.Should().Throw<ResourceFormatException>().Which.InnerException.Should().BeOfType<ResourceFormatException>()
            .Which.Message.Should().Be("RIG: 8 unexpected bytes after the last field", "the inner exception is the compact error");
    }

    [Fact]
    public void Writer_NewRigRaisedToMajor4_IsRefused()
    {
        // No game rig has major 4 and TS4 MorphMaker writes no rig, so a new rig keeps 3.1 (DECISIONS.md D-0026).
        var rig = NewRigWithChain();
        rig.Major = 4;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG: the version is 4.1 (Major 4, Minor 1). The game has rigs of version 3.1 only, and TS4 MorphMaker writes no rig. Version 4.1 is written only for a rig that was loaded with it. Set Major to 3 and Minor to 1.");
        rig.Major = 3;
        ReadBack(rig).Major.Should().Be(3);
    }

    [Fact]
    public void Writer_LoadedMajor4CompactRig_WritesTheMorphMakerLayoutAfterAnEdit_AndReadsBackCompact()
    {
        var rig = Read(Version31Rig(major: 4));
        rig.Bones.RemoveAt(1);
        rig.IkChains.Clear();
        rig.AddIkChain(new IkChain { RootIndex = 5 });

        byte[] data = rig.Data.ToArray();

        // header 12 + bone (60 + 4 name bytes) + IK count 4 + short chain 16: no skeleton name, no info nodes
        data.Length.Should().Be(12 + 64 + 4 + 16);
        var reread = Read(data);
        reread.Major.Should().Be(4);
        reread.Layout.Should().Be(RigLayout.Compact);
        reread.SkeletonName.Should().BeNull();
        reread.IkChains[0].RootIndex.Should().Be(5);
        reread.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Writer_Major4Compact_RefusesASkeletonName()
    {
        var rig = Read(Version31Rig(major: 4));
        rig.SkeletonName = "auRig";

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG version 4.1 with Layout Compact has no skeleton name, so the name \"auRig\" would be lost. Only a rig that was loaded with Layout Extended stores it, so set SkeletonName to null.");
        rig.Layout = RigLayout.Extended;
        act.Should().Throw<InvalidOperationException>().WithMessage("RIG: Layout is Extended at version 4.1*loaded with it*");
        rig.Layout = RigLayout.Compact;
        rig.SkeletonName = null;
        rig.Data.ToArray().Should().Equal(Version31Rig(major: 4));
    }

    [Fact]
    public void Writer_Major4Compact_RefusesAnInfoNodeIndexOrSlotInfoIndexOtherThanZero()
    {
        var rig = Read(Version31Rig(major: 4));
        rig.IkChains[0].InfoNodeIndices[10] = 3;

        var infoNode = () => rig.Data;

        infoNode.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG IK chain 0: InfoNodeIndices[10] is 3, but RIG version 4.1 with Layout Compact does not store the info nodes, so the value would be lost. Only a rig that was loaded with Layout Extended stores it, so set InfoNodeIndices[10] to 0.");
        rig.IkChains[0].InfoNodeIndices[10] = 0;
        rig.IkChains[0].SlotInfoIndex = 9;

        var slotInfo = () => rig.Data;

        slotInfo.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG IK chain 0: SlotInfoIndex is 9, but RIG version 4.1 with Layout Compact does not store it, so the value would be lost. Only a rig that was loaded with Layout Extended stores it, so set SlotInfoIndex to 0.");
        rig.IkChains[0].SlotInfoIndex = 0;
        rig.Data.ToArray().Should().Equal(Version31Rig(major: 4));
    }

    [Fact]
    public void Writer_NewRigWithASkeletonName_NamesTheStepThatWorks_InBothLayouts()
    {
        // Below major 4 the layout changes nothing, so a new rig with Layout Extended writes as the compact one.
        var rig = NewRigWithChain();
        rig.SkeletonName = "auRig";
        foreach (var layout in new[] { RigLayout.Compact, RigLayout.Extended })
        {
            rig.Layout = layout;
            var act = () => rig.Data;

            act.Should().Throw<InvalidOperationException>().WithMessage(
                "RIG version 3.1 has no skeleton name, so the name \"auRig\" would be lost. Only a rig that was loaded with Layout Extended stores it, so set SkeletonName to null.");
        }

        rig.SkeletonName = null;
        byte[] extended = rig.Data.ToArray();
        rig.Layout = RigLayout.Compact;
        rig.Data.ToArray().Should().Equal(extended);
    }

    [Fact]
    public void Writer_RefusesALayoutThatIsNotAMemberOfRigLayout()
    {
        var rig = Rig31();
        rig.Layout = (RigLayout)7;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG Layout 7 is not a member of RigLayout. Set Layout to RigLayout.Extended or RigLayout.Compact.");
    }

    // The message names Extended only where the writer takes it. A rig that was loaded as 4.1 with the compact layout
    // is refused with Extended (D-0026), so the message must not send the caller there.
    [Fact]
    public void Writer_RefusesALayoutThatIsNotAMember_AndNamesOnlyALayoutThatItTakes()
    {
        var compact = Read(Version31RigAs(4, 1));
        compact.Layout.Should().Be(RigLayout.Compact);
        compact.Layout = (RigLayout)7;

        ((Action)(() => _ = compact.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "RIG Layout 7 is not a member of RigLayout. Set Layout to RigLayout.Compact.");

        compact.Layout = RigLayout.Compact;
        compact.Data.ToArray().Should().Equal(Version31RigAs(4, 1));
    }

    // A rig that was loaded with the extended layout takes both layouts, so the message names both.
    [Fact]
    public void Writer_RefusesALayoutThatIsNotAMember_AndNamesExtendedForARigLoadedWithIt()
    {
        var rig = Extended42();
        byte[] loaded = rig.Data.ToArray();
        rig.Layout = (RigLayout)7;

        ((Action)(() => _ = rig.Data)).Should().Throw<InvalidOperationException>().WithMessage(
            "RIG Layout 7 is not a member of RigLayout. Set Layout to RigLayout.Extended or RigLayout.Compact.");

        rig.Layout = RigLayout.Extended;
        rig.Data.ToArray().Should().Equal(loaded);
    }

    // Kept-only forms (DECISIONS.md D-0026): every game rig is a Clear rig of version 3.1 with the compact layout, and
    // TS4 MorphMaker writes no rig. Another version, the extended layout of major 4 and raw Granny data are written
    // only for a rig that was loaded with them.

    [Theory]
    [InlineData(5u, 1u)]
    [InlineData(3u, 2u)]
    [InlineData(4u, 1u)]
    [InlineData(0u, 0u)]
    public void KeptOnlyVersion_LoadedWithIt_GivesBackItsBytes_AfterAnEditAndAfterAChangeAwayAndBack(uint major, uint minor)
    {
        byte[] data = Version31RigAs(major, minor);
        var rig = Read(data);

        rig.Data.ToArray().Should().Equal(data);

        rig.Bones[0].Hash = 0x01020304;
        byte[] edited = (byte[])data.Clone();
        // The hash of bone 0: header 12, then position, orientation and scaling (40), the name (4 + 4), two indices (8).
        BitConverter.TryWriteBytes(edited.AsSpan(12 + 40 + 8 + 8), 0x01020304u);
        rig.Data.ToArray().Should().Equal(edited);

        rig.Major = 3;
        rig.Minor = 1;
        rig.Data.ToArray().Should().Equal([.. Version31RigAs(3, 1).AsSpan(0, 8), .. edited.AsSpan(8)]);
        rig.Major = major;
        rig.Minor = minor;
        rig.Data.ToArray().Should().Equal(edited);
    }

    [Theory]
    [InlineData(5u, 1u)]
    [InlineData(3u, 2u)]
    [InlineData(4u, 1u)]
    [InlineData(4u, 2u)]
    [InlineData(2u, 1u)]
    [InlineData(0u, 0u)]
    public void KeptOnlyVersion_NewRigOrGameRig_IsRefusedByTheWriter(uint major, uint minor)
    {
        foreach (var rig in new[] { NewRigWithChain(), Rig31() })
        {
            rig.Major = major;
            rig.Minor = minor;

            var act = () => rig.Data;

            act.Should().Throw<InvalidOperationException>().WithMessage(
                $"RIG: the version is {major}.{minor} (Major {major}, Minor {minor}). The game has rigs of version 3.1 only, and TS4 MorphMaker writes no rig. Version {major}.{minor} is written only for a rig that was loaded with it. Set Major to 3 and Minor to 1.");
        }
    }

    [Fact]
    public void KeptOnlyVersion_RigLoadedWithAnotherKeptVersion_IsRefused_AndTheMessageNamesTheLoadedVersion()
    {
        var rig = Read(Version31RigAs(5, 1));
        rig.Major = 4;
        rig.Minor = 0;

        var act = () => rig.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage(
            "RIG: the version is 4.0 (Major 4, Minor 0). The game has rigs of version 3.1 only, and TS4 MorphMaker writes no rig. Version 4.0 is written only for a rig that was loaded with it. Set Major to 3 and Minor to 1, or set them back to 5 and 1, the version that the rig was loaded with.");
    }

    [Fact]
    public void Version31_IsWrittenForARigLoadedWithAKeptOnlyVersion()
    {
        var rig = Read(Version31RigAs(5, 1));
        rig.Major = 3;
        rig.Minor = 1;

        rig.Data.ToArray().Should().Equal(Version31Rig());
    }

    [Fact]
    public void KeptOnlyExtendedLayout_LoadedWithIt_GivesBackItsBytes_AfterAnEditAndAfterAChangeAwayAndBack()
    {
        byte[] data = CreateClearFormatRigWithIkChains();
        var rig = Read(data);

        rig.Data.ToArray().Should().Equal(data);

        rig.IkChains[0].RootIndex = 7;
        byte[] edited = (byte[])data.Clone();
        BitConverter.TryWriteBytes(edited.AsSpan(edited.Length - 4), 7);
        rig.Data.ToArray().Should().Equal(edited);

        rig.Layout = RigLayout.Compact;
        rig.Layout = RigLayout.Extended;
        rig.Data.ToArray().Should().Equal(edited);
    }

    [Fact]
    public void KeptOnlyExtendedLayout_LoadedRigCanChangeToTheCompactLayout()
    {
        // The way out of the layout message: Compact, with the fields that it does not store at their empty values.
        var rig = Read(CreateClearFormatRigWithIkChains());
        rig.Layout = RigLayout.Compact;
        rig.SkeletonName = null;
        rig.IkChains[0].SlotInfoIndex = 0;
        Array.Clear(rig.IkChains[0].InfoNodeIndices);

        var reread = ReadBack(rig);

        reread.Layout.Should().Be(RigLayout.Compact);
        reread.IkChains[0].Bones.Should().Equal(0, 1);
        reread.IkChains[0].RootIndex.Should().Be(103);
    }

    [Fact]
    public void SetRawGrannyData_OnANewRigOrAClearRig_IsRefused()
    {
        foreach (var rig in new[] { NewRigWithChain(), Rig31(), Extended42() })
        {
            byte[] before = rig.Data.ToArray();

            var act = () => rig.SetRawGrannyData(CreateRawGrannyRig());

            act.Should().Throw<InvalidOperationException>().WithMessage(
                "RIG: SetRawGrannyData makes the rig raw Granny data. The game has Clear rigs only, and TS4 MorphMaker writes no rig and reads every rig as the Clear format. Raw Granny data is written only for a rig that was loaded as raw Granny data. Edit the bones and IK chains of this Clear rig, or make a new RigResource from the raw bytes.");
            rig.Format.Should().Be(RigFormat.Clear);
            rig.Data.ToArray().Should().Equal(before);
        }

        // The second way out: a new resource from raw bytes is a rig that was loaded as raw Granny data.
        Read(CreateRawGrannyRig()).Format.Should().Be(RigFormat.RawGranny);
    }

    [Fact]
    public void SetRawGrannyData_OnARigLoadedAsRawOrWrappedGrannyData_IsTaken()
    {
        byte[] other = [0x47, 0x52, 0x41, 0x4E, 0x4E, 0x59, 0x32, 0x00, 0x09, 0x08];
        foreach (var data in new[] { CreateRawGrannyRig(), CreateWrappedGrannyRig(), [0x01, 0x02, 0x03] })
        {
            var rig = Read(data);
            rig.Data.ToArray().Should().Equal(data);

            rig.SetRawGrannyData(other);

            rig.Format.Should().Be(RigFormat.RawGranny);
            rig.Data.ToArray().Should().Equal(other);
        }
    }
}
