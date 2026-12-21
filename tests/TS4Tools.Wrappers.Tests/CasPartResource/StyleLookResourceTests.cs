using AwesomeAssertions;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

public class StyleLookResourceTests
{
    private static ResourceKey TestKey => new(StyleLookResource.TypeId, 0, 0x12345678);

    [Fact]
    public void EmptyResource_ShouldNotBeValid()
    {
        // Arrange & Act
        var resource = new StyleLookResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // Assert
        resource.IsValid.Should().BeFalse();
    }

    [Fact]
    public void TruncatedData_ShouldNotBeValid()
    {
        // Arrange - Less than minimum size
        byte[] truncatedData = new byte[50];

        // Act
        var resource = new StyleLookResource(TestKey, truncatedData);

        // Assert
        resource.IsValid.Should().BeFalse();
    }

    /// <summary>
    /// Data that did not parse is written back as stored. An edit of a field would be lost by that, so it is
    /// refused when the data is read for a write (issue #264). Before, the edit was lost with no message.
    /// </summary>
    [Fact]
    public void DataThatDidNotParse_IsWrittenAsStored_AndAnEditIsRefused()
    {
        byte[] stored = [0x0A, 0x00, 0x00, 0x00, 1, 2, 3, 4, 5, 6];
        var resource = new StyleLookResource(new ResourceKey(StyleLookResource.TypeId, 0, 1), stored);
        resource.IsValid.Should().BeFalse();
        resource.Data.ToArray().Should().Equal(stored);

        uint old = resource.NameHash;
        resource.NameHash = old + 5;

        var read = () => resource.Data;
        read.Should().Throw<InvalidOperationException>().WithMessage("*could not be parsed*cannot be edited*");

        resource.NameHash = old;
        resource.Data.ToArray().Should().Equal(stored, "the edit was set back, so nothing is lost");
    }

    /// <summary>
    /// The guard compares the whole state that the writer writes, so it refuses an edit of a name, of a list and of
    /// the unknown blob too. The resource has no check in a setter: this comparison is its only protection.
    /// </summary>
    [Fact]
    public void DataThatDidNotParse_AnEditOfAName_OfAList_OrOfTheBlobIsRefused()
    {
        byte[] stored = [0x0A, 0x00, 0x00, 0x00, 1, 2, 3, 4, 5, 6];
        var edits = new Action<StyleLookResource>[]
        {
            r => r.AnimationStateName1 = "x",
            r => r.FlagList.Add(new CaspFlag(0x6D, 0xCE9)),
            r => r.ColorList.Add(new SwatchColor(0x11223344)),
            r => r.SetUnknownBlob(Enumerable.Repeat((byte)7, 14).ToArray()),
        };
        foreach (var edit in edits)
        {
            var resource = new StyleLookResource(new ResourceKey(StyleLookResource.TypeId, 0, 1), stored);

            edit(resource);

            var read = () => resource.Data;
            read.Should().Throw<InvalidOperationException>();
        }
    }

    /// <summary>
    /// A parse that fails after the first fields were read leaves those fields set. The guard takes that state as
    /// the state with no edit: the stored bytes are written, and an edit of a field is refused.
    /// </summary>
    [Fact]
    public void DataThatFailedPartWay_IsWrittenAsStored_AndAnEditIsRefused()
    {
        byte[] stored = CreateStyleLookDataWithFields(
            version: 0x0A, ageGender: AgeGenderFlags.Adult, groupingId: 7, unknown1: 1,
            simOutfitRef: 2, textureRef: 3, simDataRef: 4, nameHash: 0x1234, descHash: 0x5678, unknown3: 5);
        // The length of the first animation state name: more bytes than the data holds.
        const int FirstNameLength = 4 + 4 + 8 + 1 + 8 + 8 + 8 + 4 + 4 + 14 + 4 + 8;
        BinaryPrimitives.WriteInt32LittleEndian(stored.AsSpan(FirstNameLength), 0x7FFFFFF0);
        var resource = new StyleLookResource(new ResourceKey(StyleLookResource.TypeId, 0, 1), stored);
        resource.IsValid.Should().BeFalse();
        resource.NameHash.Should().Be(0x1234u, "the fields before the name were read");
        resource.Data.ToArray().Should().Equal(stored);

        resource.DescHash = 0x9999;

        var read = () => resource.Data;
        read.Should().Throw<InvalidOperationException>().WithMessage("*could not be parsed*cannot be edited*");
    }

    [Fact]
    public void MinimalValidResource_ShouldParse()
    {
        // Arrange
        byte[] data = CreateMinimalStyleLookData();

        // Act
        var resource = new StyleLookResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
    }

    [Fact]
    public void HeaderFields_ShouldParseCorrectly()
    {
        // Arrange
        byte[] data = CreateStyleLookDataWithFields(
            version: 5,
            ageGender: AgeGenderFlags.Adult | AgeGenderFlags.Female,
            groupingId: 0x1234567890ABCDEF,
            unknown1: 42,
            simOutfitRef: 0xAAAAAAAAAAAAAAAA,
            textureRef: 0xBBBBBBBBBBBBBBBB,
            simDataRef: 0xCCCCCCCCCCCCCCCC,
            nameHash: 0x11111111,
            descHash: 0x22222222,
            unknown3: 0x33333333);

        // Act
        var resource = new StyleLookResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.Version.Should().Be(5);
        resource.AgeGender.Should().Be(AgeGenderFlags.Adult | AgeGenderFlags.Female);
        resource.GroupingId.Should().Be(0x1234567890ABCDEF);
        resource.Unknown1.Should().Be(42);
        resource.SimOutfitReference.Should().Be(0xAAAAAAAAAAAAAAAA);
        resource.TextureReference.Should().Be(0xBBBBBBBBBBBBBBBB);
        resource.SimDataReference.Should().Be(0xCCCCCCCCCCCCCCCC);
        resource.NameHash.Should().Be(0x11111111);
        resource.DescHash.Should().Be(0x22222222);
        resource.Unknown3.Should().Be(0x33333333);
    }

    [Fact]
    public void AnimationNames_ShouldParseCorrectly()
    {
        // Arrange
        byte[] data = CreateStyleLookDataWithAnimations(
            animRef1: 0x1111111111111111,
            animName1: "IdleAnimation",
            animRef2: 0x2222222222222222,
            animName2: "WalkAnimation");

        // Act
        var resource = new StyleLookResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.AnimationReference1.Should().Be(0x1111111111111111);
        resource.AnimationStateName1.Should().Be("IdleAnimation");
        resource.AnimationReference2.Should().Be(0x2222222222222222);
        resource.AnimationStateName2.Should().Be("WalkAnimation");
    }

    [Fact]
    public void EmptyAnimationNames_ShouldParseCorrectly()
    {
        // Arrange
        byte[] data = CreateStyleLookDataWithAnimations(
            animRef1: 0,
            animName1: "",
            animRef2: 0,
            animName2: "");

        // Act
        var resource = new StyleLookResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.AnimationStateName1.Should().BeEmpty();
        resource.AnimationStateName2.Should().BeEmpty();
    }

    [Fact]
    public void RoundTrip_ShouldPreserveAllData()
    {
        // Arrange
        byte[] originalData = CreateStyleLookDataWithFields(
            version: 3,
            ageGender: AgeGenderFlags.Teen | AgeGenderFlags.Male,
            groupingId: 0xDEADBEEFCAFEBABE,
            unknown1: 255,
            simOutfitRef: 123456789,
            textureRef: 987654321,
            simDataRef: 111222333,
            nameHash: 0xABCDEF01,
            descHash: 0x12345678,
            unknown3: 0x99999999);

        var resource = new StyleLookResource(TestKey, originalData);
        resource.IsValid.Should().BeTrue();

        // Act
        var serialized = resource.Data;
        var reparsed = new StyleLookResource(TestKey, serialized);

        // Assert
        reparsed.IsValid.Should().BeTrue();
        reparsed.Version.Should().Be(resource.Version);
        reparsed.AgeGender.Should().Be(resource.AgeGender);
        reparsed.GroupingId.Should().Be(resource.GroupingId);
        reparsed.Unknown1.Should().Be(resource.Unknown1);
        reparsed.SimOutfitReference.Should().Be(resource.SimOutfitReference);
        reparsed.TextureReference.Should().Be(resource.TextureReference);
        reparsed.SimDataReference.Should().Be(resource.SimDataReference);
        reparsed.NameHash.Should().Be(resource.NameHash);
        reparsed.DescHash.Should().Be(resource.DescHash);
        reparsed.Unknown3.Should().Be(resource.Unknown3);
    }

    [Fact]
    public void RoundTrip_WithAnimations_ShouldPreserveData()
    {
        // Arrange
        byte[] originalData = CreateStyleLookDataWithAnimations(
            animRef1: 0xFFFFFFFFFFFFFFFF,
            animName1: "TestAnimation1",
            animRef2: 0x0123456789ABCDEF,
            animName2: "AnotherAnim");

        var resource = new StyleLookResource(TestKey, originalData);

        // Act
        var serialized = resource.Data;
        var reparsed = new StyleLookResource(TestKey, serialized);

        // Assert
        reparsed.IsValid.Should().BeTrue();
        reparsed.AnimationReference1.Should().Be(resource.AnimationReference1);
        reparsed.AnimationStateName1.Should().Be(resource.AnimationStateName1);
        reparsed.AnimationReference2.Should().Be(resource.AnimationReference2);
        reparsed.AnimationStateName2.Should().Be(resource.AnimationStateName2);
    }

    [Fact]
    public void TypeId_ShouldMatchExpectedValue()
    {
        // Assert
        StyleLookResource.TypeId.Should().Be(0x71BDB8A2);
    }

    [Fact]
    public void UnknownBlob_ShouldBe14Bytes()
    {
        // Arrange
        byte[] data = CreateMinimalStyleLookData();
        var resource = new StyleLookResource(TestKey, data);

        // Assert
        resource.UnknownBlob.Length.Should().Be(14);
    }

    [Fact]
    public void SetUnknownBlob_WithCorrectSize_ShouldSucceed()
    {
        // Arrange
        var resource = new StyleLookResource(TestKey, ReadOnlyMemory<byte>.Empty);
        byte[] newBlob = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14];

        // Act
        resource.SetUnknownBlob(newBlob);

        // Assert
        resource.UnknownBlob.ToArray().Should().Equal(newBlob);
    }

    [Fact]
    public void SetUnknownBlob_WithWrongSize_ShouldThrow()
    {
        // Arrange
        var resource = new StyleLookResource(TestKey, ReadOnlyMemory<byte>.Empty);
        byte[] wrongSize = [1, 2, 3];

        // Act & Assert
        var act = () => resource.SetUnknownBlob(wrongSize);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Version0C_ShouldParseExtraByteAndWideFlags_AndRoundTrip()
    {
        // Arrange - layout of a real version 0x0C look: an extra byte after Unknown1, 6-byte flags,
        // and one trailing byte after the flag list.
        byte[] data = CreateVersion0CData(unknown4: 0x01, trailing: 0x02);

        // Act
        var resource = new StyleLookResource(TestKey, data);

        // Assert
        resource.IsValid.Should().BeTrue();
        resource.Version.Should().Be(0x0C);
        resource.Unknown1.Should().Be(0x01);
        resource.Unknown4.Should().Be(0x01);
        resource.SimOutfitReference.Should().Be(0x36F3F8B50EFD3A41);
        resource.TextureReference.Should().Be(0xAB255B452006A00D);
        resource.SimDataReference.Should().Be(0xBA3CE8D6FC6DD282);
        resource.NameHash.Should().Be(0x58D2C394);
        resource.AnimationReference1.Should().Be(0xD8D5C1186BA97FDC);
        resource.AnimationStateName1.Should().Be("FeaturedLook_HighEnd");
        resource.AnimationStateName2.Should().Be("FeaturedLook_M_HandsOnHips");
        resource.ColorList.Should().HaveCount(1);
        resource.FlagList.Should().Equal(new CaspFlag(0x6F, 0x5FA), new CaspFlag(0x46, 0x10805));
        resource.TrailingData.ToArray().Should().Equal(0x02);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version0C_ModifiedFields_ShouldSerializeInVersionLayout()
    {
        var resource = new StyleLookResource(TestKey, CreateVersion0CData(unknown4: 0x00, trailing: 0x00));
        resource.Unknown4 = 0x7F;
        resource.FlagList.Add(new CaspFlag(0x6D, 0xCE9));

        var reparsed = new StyleLookResource(TestKey, resource.Data);

        reparsed.IsValid.Should().BeTrue();
        reparsed.Unknown4.Should().Be(0x7F);
        reparsed.FlagList.Should().HaveCount(3);
        reparsed.FlagList[2].Should().Be(new CaspFlag(0x6D, 0xCE9));
        reparsed.TrailingData.ToArray().Should().Equal(0x00);
        reparsed.Data.Length.Should().Be(resource.Data.Length);
    }

    [Fact]
    public void Version0B_ShouldNotReadExtraHeaderByte()
    {
        // Version 0x0B has no extra header byte (only 0x0C has it), so the outfit reference follows Unknown1.
        byte[] data = CreateStyleLookDataWithFields(0x0B, AgeGenderFlags.Adult, 1, 7, 0x1122334455667788, 0, 0, 0, 0, 0);

        var resource = new StyleLookResource(TestKey, data);

        resource.IsValid.Should().BeTrue();
        resource.Unknown4.Should().Be(0);
        resource.SimOutfitReference.Should().Be(0x1122334455667788);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version0B_RealLook_ShouldReadWideFlags_AndRoundTrip()
    {
        byte[] data = Convert.FromHexString(RealVersion0BLookHex);

        var resource = new StyleLookResource(TestKey, data);

        resource.IsValid.Should().BeTrue();
        resource.Version.Should().Be(0x0B);
        resource.AgeGender.Should().Be((AgeGenderFlags)0x2030);
        resource.GroupingId.Should().Be(0x1B72B);
        resource.Unknown1.Should().Be(0);
        resource.Unknown4.Should().Be(0);
        resource.SimOutfitReference.Should().Be(0x6BDE41665D5B6923);
        resource.TextureReference.Should().Be(0x8B2E103C861EFFE3);
        resource.SimDataReference.Should().Be(0xBA3CE8D6FC6DD282);
        resource.NameHash.Should().Be(0xBB2D8B5E);
        resource.AnimationStateName1.Should().Be("FeaturedLook_HighEnd");
        resource.AnimationStateName2.Should().Be("FeaturedLook_F_Indie");
        resource.ColorList.Should().HaveCount(1);
        resource.FlagList.Should().Equal(new CaspFlag(0x6D, 0x51E), new CaspFlag(0x46, 0x4D));
        resource.TrailingData.ToArray().Should().Equal(0x00);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version0B_EditedFlagList_ShouldWriteWideFlags_AndKeepTheTrailingByte()
    {
        byte[] data = Convert.FromHexString(RealVersion0BLookHex);
        var resource = new StyleLookResource(TestKey, data);
        var edited = new List<CaspFlag> { new(0x6F, 0x12345), new(0x46, 0x4D), new(0x70, 0x7) };

        resource.FlagList[0] = edited[0];
        resource.FlagList.Add(edited[2]);

        byte[] written = resource.Data.ToArray();
        var reparsed = new StyleLookResource(TestKey, written);

        reparsed.IsValid.Should().BeTrue();
        reparsed.Version.Should().Be(0x0B);
        reparsed.FlagList.Should().Equal(edited);
        reparsed.TrailingData.ToArray().Should().Equal(0x00);
        written.Length.Should().Be(data.Length + 6);
    }

    [Fact]
    public void Version0A_ShouldKeepNarrowFlags()
    {
        // The real 0x0B look above, patched to the 0x0A layout: version 0x0A, 4 bytes per flag, trailing byte 0x01.
        byte[] real = Convert.FromHexString(RealVersion0BLookHex);
        int flagStart = real.Length - 1 - 4 - 12; // trailing byte, count, two 6-byte flags
        using var ms = new MemoryStream();
        ms.Write(real, 0, flagStart);
        ms.Write(Convert.FromHexString("020000006D001E0546004D00"));
        ms.WriteByte(0x01);
        byte[] data = ms.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(data, 0x0A);

        var resource = new StyleLookResource(TestKey, data);

        resource.IsValid.Should().BeTrue();
        resource.Version.Should().Be(0x0A);
        resource.FlagList.Should().Equal(new CaspFlag(0x6D, 0x51E), new CaspFlag(0x46, 0x4D));
        resource.TrailingData.ToArray().Should().Equal(0x01);
        resource.Data.ToArray().Should().Equal(data);
    }

    // The complete bytes of a real version 0x0B look: EP02/ClientFullBuild0.package,
    // key 71BDB8A2:00000000:000000000001B770 (137 bytes).
    private const string RealVersion0BLookHex =
        "0B000000302000002BB70100000000000023695B5D6641DE6BE3FF1E863C102E8B82D26DFCD6E83CBA5E8B2DBB00000000000000000000000000000000000000000400DC7FA96B18C1D5D81400000046656174757265644C6F6F6B5F48696768456E64400AD81B573DFD921400000046656174757265644C6F6F6B5F465F496E646965018CA4AAFF020000006D001E05000046004D00000000";

    [Fact]
    public void VersionAboveMax_ShouldBeRefused()
    {
        byte[] data = CreateVersion0CData(0, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data, 0x0D);

        var act = () => new StyleLookResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void VersionAboveMax_ShouldNotBeWritten()
    {
        var resource = new StyleLookResource(TestKey, CreateVersion0CData(0, 0));
        resource.Version = 0x0D;

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    private static byte[] CreateVersion0CData(byte unknown4, byte trailing)
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        writer.Write(0x0Cu);
        writer.Write((uint)(AgeGenderFlags.Toddler | AgeGenderFlags.Female));
        writer.Write(0x2BE94UL);
        writer.Write((byte)0x01); // Unknown1
        writer.Write(unknown4); // version 0x0C extra byte
        writer.Write(0x36F3F8B50EFD3A41UL);
        writer.Write(0xAB255B452006A00DUL);
        writer.Write(0xBA3CE8D6FC6DD282UL);
        writer.Write(0x58D2C394u);
        writer.Write(0u);
        writer.Write(new byte[14]);
        writer.Write(0u);
        writer.Write(0xD8D5C1186BA97FDCUL);
        byte[] name1 = Encoding.ASCII.GetBytes("FeaturedLook_HighEnd");
        writer.Write(name1.Length);
        writer.Write(name1);
        writer.Write(0x92FD3D571BD80A40UL);
        byte[] name2 = Encoding.ASCII.GetBytes("FeaturedLook_M_HandsOnHips");
        writer.Write(name2.Length);
        writer.Write(name2);
        writer.Write((byte)1);
        writer.Write(0xFF6EB8DCu);
        writer.Write(2u);
        writer.Write((ushort)0x6F);
        writer.Write(0x5FAu);
        writer.Write((ushort)0x46);
        writer.Write(0x10805u);
        writer.Write(trailing);
        return ms.ToArray();
    }

    // Helper methods to create test data

    private static byte[] CreateMinimalStyleLookData()
    {
        return CreateStyleLookDataWithFields(
            version: 1,
            ageGender: AgeGenderFlags.Adult,
            groupingId: 0,
            unknown1: 0,
            simOutfitRef: 0,
            textureRef: 0,
            simDataRef: 0,
            nameHash: 0,
            descHash: 0,
            unknown3: 0);
    }

    private static byte[] CreateStyleLookDataWithFields(
        uint version,
        AgeGenderFlags ageGender,
        ulong groupingId,
        byte unknown1,
        ulong simOutfitRef,
        ulong textureRef,
        ulong simDataRef,
        uint nameHash,
        uint descHash,
        uint unknown3)
    {
        return CreateStyleLookDataWithAnimations(
            version, ageGender, groupingId, unknown1,
            simOutfitRef, textureRef, simDataRef,
            nameHash, descHash, unknown3,
            0, "", 0, "");
    }

    private static byte[] CreateStyleLookDataWithAnimations(
        ulong animRef1,
        string animName1,
        ulong animRef2,
        string animName2)
    {
        return CreateStyleLookDataWithAnimations(
            1, AgeGenderFlags.Adult, 0, 0,
            0, 0, 0, 0, 0, 0,
            animRef1, animName1, animRef2, animName2);
    }

    private static byte[] CreateStyleLookDataWithAnimations(
        uint version,
        AgeGenderFlags ageGender,
        ulong groupingId,
        byte unknown1,
        ulong simOutfitRef,
        ulong textureRef,
        ulong simDataRef,
        uint nameHash,
        uint descHash,
        uint unknown3,
        ulong animRef1,
        string animName1,
        ulong animRef2,
        string animName2)
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Header
        writer.Write(version);
        writer.Write((uint)ageGender);
        writer.Write(groupingId);
        writer.Write(unknown1);
        writer.Write(simOutfitRef);
        writer.Write(textureRef);
        writer.Write(simDataRef);
        writer.Write(nameHash);
        writer.Write(descHash);

        // Unknown blob (14 bytes)
        writer.Write(new byte[14]);

        writer.Write(unknown3);

        // Animation 1
        writer.Write(animRef1);
        byte[] animName1Bytes = Encoding.ASCII.GetBytes(animName1);
        writer.Write(animName1Bytes.Length);
        writer.Write(animName1Bytes);

        // Animation 2
        writer.Write(animRef2);
        byte[] animName2Bytes = Encoding.ASCII.GetBytes(animName2);
        writer.Write(animName2Bytes.Length);
        writer.Write(animName2Bytes);

        // Empty color list (1 byte count = 0)
        writer.Write((byte)0);

        // Empty flag list (4 byte count = 0)
        writer.Write(0);

        return ms.ToArray();
    }
}
