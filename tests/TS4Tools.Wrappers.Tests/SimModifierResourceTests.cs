using AwesomeAssertions;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="SimModifierResource"/>.
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
///
/// Format:
/// - ContexData header (version, key lists)
/// - Version: uint32
/// - Gender: uint32
/// - Region: uint32
/// - SubRegion: uint32 (version 144 and later)
/// - LinkTag: uint32
/// - BonePoseKey: TGIBlock (ITG order, 16 bytes)
/// - DeformerMapShapeKey: TGIBlock (ITG order, 16 bytes)
/// - DeformerMapNormalKey: TGIBlock (ITG order, 16 bytes)
/// - BoneEntryCount: uint32
/// - BoneEntries: BoneEntry[] (8 bytes each)
///
/// The ContexData has one object entry, the body (position and length). Every game and mod SMOD has it, and TS4
/// MorphMaker writes it (legacy_references/TS4MorphMaker/src/SMOD.cs lines 136 and 140-141), so the fixtures compute it.
/// </summary>
public class SimModifierResourceTests
{
    private static readonly ResourceKey TestKey = new(0xC5F6763E, 0, 0);

    private const int TgiBlockSize = 16; // Instance (8) + Type (4) + Group (4)
    private const int ObjectDataSize = 8; // Position (4) + Length (4)
    private const int BoneEntrySize = 8; // BoneHash (4) + Multiplier (4)

    /// <summary>
    /// Creates valid SMOD resource data. Without <paramref name="objectData"/> the ContexData holds the one object entry
    /// that game data has: the body, from the version to the end.
    /// </summary>
    private static byte[] CreateValidData(
        uint contextVersion = 1,
        ResourceKey[]? publicKeys = null,
        ResourceKey[]? externalKeys = null,
        ResourceKey[]? delayLoadKeys = null,
        ContextObjectEntry[]? objectData = null,
        uint version = 1,
        uint gender = 0,
        uint region = 0,
        uint linkTag = 0,
        ResourceKey? bonePoseKey = null,
        ResourceKey? deformerMapShapeKey = null,
        ResourceKey? deformerMapNormalKey = null,
        SimModifierBoneEntry[]? boneEntries = null)
    {
        publicKeys ??= [];
        externalKeys ??= [];
        delayLoadKeys ??= [];
        boneEntries ??= [];
        bonePoseKey ??= default;
        deformerMapShapeKey ??= default;
        deformerMapNormalKey ??= default;

        using var bodyStream = new MemoryStream();
        using (var body = new BinaryWriter(bodyStream, Encoding.UTF8, leaveOpen: true))
        {
            // Main resource fields
            body.Write(version);
            body.Write(gender);
            body.Write(region);
            body.Write(linkTag);

            WriteTgiBlock(body, bonePoseKey.Value);
            WriteTgiBlock(body, deformerMapShapeKey.Value);
            WriteTgiBlock(body, deformerMapNormalKey.Value);

            // Bone entries
            body.Write(boneEntries.Length);
            foreach (var entry in boneEntries)
            {
                body.Write(entry.BoneHash);
                body.Write(entry.Multiplier);
            }
        }

        int headerSize = 20 + (publicKeys.Length + externalKeys.Length + delayLoadKeys.Length) * TgiBlockSize;
        objectData ??= [new((uint)(headerSize + ObjectDataSize), (uint)bodyStream.Length)];

        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // ContexData header
        writer.Write(contextVersion);
        writer.Write(publicKeys.Length);
        writer.Write(externalKeys.Length);
        writer.Write(delayLoadKeys.Length);
        writer.Write(objectData.Length);

        // Public keys
        foreach (var key in publicKeys)
        {
            WriteTgiBlock(writer, key);
        }

        // External keys
        foreach (var key in externalKeys)
        {
            WriteTgiBlock(writer, key);
        }

        // Delay load keys
        foreach (var key in delayLoadKeys)
        {
            WriteTgiBlock(writer, key);
        }

        // Object data
        foreach (var obj in objectData)
        {
            writer.Write(obj.Position);
            writer.Write(obj.Length);
        }

        writer.Write(bodyStream.ToArray());
        return ms.ToArray();
    }

    /// <summary>
    /// Sets the object entry of <paramref name="data"/> (one entry, no keys: bytes 20 to 27) to cover the bytes after
    /// it, so that a test of a body field reaches that field and not the object entry check.
    /// </summary>
    private static byte[] WithBodyEntry(byte[] data)
    {
        BitConverter.TryWriteBytes(data.AsSpan(20), 28u);
        BitConverter.TryWriteBytes(data.AsSpan(24), (uint)(data.Length - 28));
        return data;
    }

    private static void WriteTgiBlock(BinaryWriter writer, ResourceKey key)
    {
        // ITG order: Instance (8 bytes), Type (4 bytes), Group (4 bytes)
        writer.Write(key.Instance);
        writer.Write(key.ResourceType);
        writer.Write(key.ResourceGroup);
    }

    [Fact]
    public void Parse_ValidData_ExtractsFields()
    {
        // Arrange
        var publicKeys = new ResourceKey[]
        {
            new(0x12345678, 0x00000001, 0xABCDEF0123456789),
        };
        var boneEntries = new SimModifierBoneEntry[]
        {
            new(0x12345678, 1.5f),
            new(0xDEADBEEF, -0.5f),
        };
        var bonePoseKey = new ResourceKey(0xAAAAAAAA, 0xBBBBBBBB, 0xCCCCCCCCDDDDDDDD);

        var data = CreateValidData(
            contextVersion: 2,
            publicKeys: publicKeys,
            version: 3,
            gender: 1,
            region: 5,
            linkTag: 100,
            bonePoseKey: bonePoseKey,
            boneEntries: boneEntries);

        // Act
        var resource = new SimModifierResource(TestKey, data);

        // Assert
        resource.ContextData.Version.Should().Be(2);
        resource.ContextData.PublicKeys.Should().HaveCount(1);
        resource.ContextData.PublicKeys[0].Should().Be(publicKeys[0]);

        resource.Version.Should().Be(3);
        resource.Gender.Should().Be((AgeGenderFlags)1);
        resource.Region.Should().Be((SimRegion)5);
        resource.LinkTag.Should().Be(100);
        resource.BonePoseKey.Should().Be(bonePoseKey);

        resource.BoneEntries.Should().HaveCount(2);
        resource.BoneEntries[0].BoneHash.Should().Be(0x12345678);
        resource.BoneEntries[0].Multiplier.Should().Be(1.5f);
        resource.BoneEntries[1].BoneHash.Should().Be(0xDEADBEEF);
        resource.BoneEntries[1].Multiplier.Should().Be(-0.5f);
    }

    [Fact]
    public void Parse_AllKeyTypes_ParsesCorrectly()
    {
        // Arrange
        var publicKeys = new ResourceKey[] { new(0x11111111, 0x22222222, 0x3333333344444444) };
        var externalKeys = new ResourceKey[] { new(0x55555555, 0x66666666, 0x7777777788888888) };
        var delayLoadKeys = new ResourceKey[] { new(0x99999999, 0xAAAAAAAA, 0xBBBBBBBBCCCCCCCC) };

        var data = CreateValidData(
            publicKeys: publicKeys,
            externalKeys: externalKeys,
            delayLoadKeys: delayLoadKeys);

        // Act
        var resource = new SimModifierResource(TestKey, data);

        // Assert
        resource.ContextData.PublicKeys.Should().HaveCount(1);
        resource.ContextData.PublicKeys[0].Should().Be(publicKeys[0]);

        resource.ContextData.ExternalKeys.Should().HaveCount(1);
        resource.ContextData.ExternalKeys[0].Should().Be(externalKeys[0]);

        resource.ContextData.DelayLoadKeys.Should().HaveCount(1);
        resource.ContextData.DelayLoadKeys[0].Should().Be(delayLoadKeys[0]);

        // The body follows the header (20 + 3 keys * 16 + one entry of 8 = 76) and has 68 bytes (16 fields + 48 keys
        // + 4 count) at version 1.
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(76, 68));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Parse_ObjectCountAboveOne_ThrowsResourceFormatException(int count)
    {
        // Every game and mod SMOD has exactly one object entry (see the class summary). No file with more is known,
        // and the writer would keep only one, so such a count is refused.
        var objectData = Enumerable.Repeat(new ContextObjectEntry((uint)(20 + count * 8), 68), count).ToArray();
        var data = CreateValidData(objectData: objectData);

        Action act = () => _ = new SimModifierResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*object count {count}*");
    }

    [Fact]
    public void Parse_LegacySmodFromAnEmptyResource_IsReadAndWrittenWithTheBodyEntry()
    {
        // Legacy s4pi makes an SMOD from an empty resource with UnParse (SimModifierResource.cs line 49): a ContexData
        // with version 0, no keys and no object entry (lines 103 and 127-143), the version, gender, region and link
        // tag 0, three empty TGI blocks and an empty bone list (lines 66-85). That is 88 zero bytes. TS4Tools 0.7.0
        // wrote the same object count 0 for a new SMOD.
        var data = new byte[20 + 16 + 3 * TgiBlockSize + 4];

        var resource = new SimModifierResource(TestKey, data);
        resource.Version.Should().Be(0u);
        resource.ContextData.ObjectData.Should().BeEmpty();
        var written = resource.Data.ToArray();

        // The writer gives it the one object entry of game data (a repair): the body of 68 bytes after the 28-byte
        // header. Every other byte stays 0.
        written.Should().HaveCount(data.Length + ObjectDataSize);
        BitConverter.ToUInt32(written, 16).Should().Be(1u);
        BitConverter.ToUInt32(written, 20).Should().Be(28u);
        BitConverter.ToUInt32(written, 24).Should().Be(68u);
        written.AsSpan(28).ToArray().Should().OnlyContain(b => b == 0);
        new SimModifierResource(TestKey, written).Data.ToArray().Should().Equal(written);
    }

    [Fact]
    public void Parse_ObjectCountZeroWithContent_ReadsTheBodyAfterTheHeader()
    {
        var data = CreateValidData(publicKeys: [TestKey], objectData: [], version: 112, region: 5,
            boneEntries: [new SimModifierBoneEntry(0x30DAC3D0, 0.5f)]);

        var resource = new SimModifierResource(TestKey, data);

        resource.Version.Should().Be(112u);
        resource.Region.Should().Be((SimRegion)5);
        resource.BoneEntries.Should().Equal(new SimModifierBoneEntry(0x30DAC3D0, 0.5f));
        var reloaded = new SimModifierResource(TestKey, resource.Data);
        reloaded.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 68 + 8));
        reloaded.BoneEntries.Should().Equal(resource.BoneEntries);
    }

    [Fact]
    public void SubRegion_BelowVersion144_IsRefusedUntilTheVersionIsSet()
    {
        // Version 144 adds the sub-region (TS4 MorphMaker SMOD.cs lines 76 and 146), so on version 112 the order
        // "SubRegion, then Version" is refused with the way out, and "Version, then SubRegion" works.
        var resource = new SimModifierResource(TestKey, CreateValidData(version: 112));

        Action subRegionFirst = () => resource.SubRegion = SimSubRegion.EarsUp;

        subRegionFirst.Should().Throw<InvalidOperationException>()
            .WithMessage("*version 112 has no SubRegion field: set Version to 144 or later first*");
        resource.SubRegion.Should().Be(SimSubRegion.None);
        resource.SubRegion = SimSubRegion.None;
        resource.IsDirty.Should().BeFalse();

        resource.Version = SimModifierResource.SubRegionVersion;
        resource.SubRegion = SimSubRegion.EarsUp;

        new SimModifierResource(TestKey, resource.Data).SubRegion.Should().Be(SimSubRegion.EarsUp);
    }

    [Fact]
    public void Version_LowerThan144_WithASubRegion_IsRefused()
    {
        var resource = new SimModifierResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.Version = 144;
        resource.SubRegion = SimSubRegion.TailRing;

        Action act = () => resource.Version = 112;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*version 112 has no SubRegion field*set SubRegion to None first (it is TailRing)*");
        resource.Version.Should().Be(144u);
        resource.SubRegion = SimSubRegion.None;
        resource.Version = 112;
        resource.Version.Should().Be(112u);
    }

    [Fact]
    public void Version_144To112To144_WithoutASubRegion_GivesTheSameBytes()
    {
        var resource = new SimModifierResource(TestKey, ReadOnlyMemory<byte>.Empty);
        resource.Version = 144;
        resource.AddBoneEntry(new SimModifierBoneEntry(1, 1f));
        byte[] before = resource.Data.ToArray();

        resource.Version = 112;
        resource.Version = 144;

        resource.Data.ToArray().Should().Equal(before);
    }

    [Fact]
    public void SetBoneEntry_ComparesTheMultiplierByItsBits()
    {
        // -0 equals 0 by record equality, and all NaN values are equal by it, but each writes other bytes.
        var data = CreateValidData(boneEntries: [new SimModifierBoneEntry(1, 0f), new SimModifierBoneEntry(2, float.NaN)]);
        var resource = new SimModifierResource(TestKey, data);
        float otherNaN = BitConverter.Int32BitsToSingle(0x7FC00001);

        resource.SetBoneEntry(0, new SimModifierBoneEntry(1, -0f));
        resource.SetBoneEntry(1, new SimModifierBoneEntry(2, otherNaN));

        resource.IsDirty.Should().BeTrue();
        var reloaded = new SimModifierResource(TestKey, resource.Data);
        BitConverter.SingleToInt32Bits(reloaded.BoneEntries[0].Multiplier).Should().Be(BitConverter.SingleToInt32Bits(-0f));
        BitConverter.SingleToInt32Bits(reloaded.BoneEntries[1].Multiplier).Should().Be(0x7FC00001);
    }

    [Theory]
    [InlineData(27u, 68u)] // starts one byte early
    [InlineData(28u, 67u)] // ends one byte early
    [InlineData(28u, 69u)] // ends past the data
    public void Parse_ObjectEntryNotTheBody_ThrowsResourceFormatException(uint position, uint length)
    {
        // The body of this fixture starts at 28 and has 68 bytes. Game data has no other entry, and the writer
        // recomputes it, so another entry would not round-trip.
        var data = CreateValidData(objectData: [new(position, length)]);

        Action act = () => _ = new SimModifierResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*does not follow*");
    }

    [Fact]
    public void Parse_EmptyLists_ParsesCorrectly()
    {
        // Arrange
        var data = CreateValidData();

        // Act
        var resource = new SimModifierResource(TestKey, data);

        // Assert
        resource.ContextData.PublicKeys.Should().BeEmpty();
        resource.ContextData.ExternalKeys.Should().BeEmpty();
        resource.ContextData.DelayLoadKeys.Should().BeEmpty();
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(28, 68));
        resource.BoneEntries.Should().BeEmpty();
    }

    [Fact]
    public void Parse_AllTgiReferences_ParsesCorrectly()
    {
        // Arrange
        var bonePoseKey = new ResourceKey(0x11111111, 0x22222222, 0x3333333344444444);
        var deformerMapShapeKey = new ResourceKey(0x55555555, 0x66666666, 0x7777777788888888);
        var deformerMapNormalKey = new ResourceKey(0x99999999, 0xAAAAAAAA, 0xBBBBBBBBCCCCCCCC);

        var data = CreateValidData(
            bonePoseKey: bonePoseKey,
            deformerMapShapeKey: deformerMapShapeKey,
            deformerMapNormalKey: deformerMapNormalKey);

        // Act
        var resource = new SimModifierResource(TestKey, data);

        // Assert
        resource.BonePoseKey.Should().Be(bonePoseKey);
        resource.DeformerMapShapeKey.Should().Be(deformerMapShapeKey);
        resource.DeformerMapNormalKey.Should().Be(deformerMapNormalKey);
    }

    [Fact]
    public void Parse_TruncatedData_ThrowsResourceFormatException()
    {
        // Arrange - data too short for ContexData header
        var data = new byte[10];

        // Act
        Action act = () => _ = new SimModifierResource(TestKey, data);

        // Assert - the shared ContexData reader reports malformed headers as ResourceFormatException
        act.Should().Throw<ResourceFormatException>().WithMessage("*too short*");
    }

    [Fact]
    public void Parse_KeyCountLargerThanData_ThrowsResourceFormatException()
    {
        // Arrange - a public key count that cannot fit in the data
        var data = CreateValidData();
        BitConverter.TryWriteBytes(data.AsSpan(4), 0xFFFFFFFFu);

        // Act
        Action act = () => _ = new SimModifierResource(TestKey, data);

        // Assert
        act.Should().Throw<ResourceFormatException>().WithMessage("*count*");
    }

    [Fact]
    public void Parse_TruncatedBoneEntries_ThrowsResourceFormatException()
    {
        // Arrange
        var data = CreateValidData(boneEntries: [new SimModifierBoneEntry(1, 1.0f)]);
        // Truncate the bone entry data (the object entry follows, so that the bone entry check is what refuses it)
        var truncated = WithBodyEntry(data[..^4]);

        // Act
        Action act = () => _ = new SimModifierResource(TestKey, truncated);

        // Assert
        act.Should().Throw<ResourceFormatException>().WithMessage("*bone entry*");
    }

    [Fact]
    public void Parse_NegativeBoneCount_ThrowsResourceFormatException()
    {
        // Arrange - the bone entry count is the last four bytes of a resource without bone entries
        var data = CreateValidData();
        BitConverter.TryWriteBytes(data.AsSpan(data.Length - 4), -1);

        // Act
        Action act = () => _ = new SimModifierResource(TestKey, data);

        // Assert
        act.Should().Throw<ResourceFormatException>().WithMessage("*bone entry*");
    }

    [Theory]
    [InlineData(28)] // ends after the ContexData header and its object entry: no version
    [InlineData(32)] // ends after the version
    [InlineData(95)] // one byte short of the bone entry count (28 + 4 + 12 + 48 + 4 = 96)
    public void Parse_TruncatedMainFields_ThrowsResourceFormatException(int length)
    {
        // Arrange - the object entry follows the cut, so that the field checks are what refuse it
        var data = WithBodyEntry(CreateValidData()[..length]);

        // Act
        Action act = () => _ = new SimModifierResource(TestKey, data);

        // Assert - not an ArgumentOutOfRangeException from reading past the end
        act.Should().Throw<ResourceFormatException>().WithMessage("*too short*");
    }

    [Fact]
    public void Parse_ObjectCountLargerThanData_ThrowsResourceFormatException()
    {
        // Arrange - the key counts fit, the object entries cannot
        var data = CreateValidData();
        BitConverter.TryWriteBytes(data.AsSpan(16), 0xFFFFFFFFu);

        // Act
        Action act = () => _ = new SimModifierResource(TestKey, data);

        // Assert
        act.Should().Throw<ResourceFormatException>().WithMessage("*ContexData object*");
    }

    [Fact]
    public void Serialize_RoundTrip_PreservesData()
    {
        // Arrange
        var publicKeys = new ResourceKey[] { new(0x11111111, 0x22222222, 0x3333333344444444) };
        var externalKeys = new ResourceKey[] { new(0x55555555, 0x66666666, 0x7777777788888888) };
        var boneEntries = new SimModifierBoneEntry[] { new(0xAAAA, 2.0f), new(0xBBBB, 3.0f) };
        var bonePoseKey = new ResourceKey(0xDDDDDDDD, 0xEEEEEEEE, 0xFFFFFFFFFFFFFFFF);

        var data = CreateValidData(
            contextVersion: 5,
            publicKeys: publicKeys,
            externalKeys: externalKeys,
            version: 7,
            gender: 2,
            region: 3,
            linkTag: 999,
            bonePoseKey: bonePoseKey,
            boneEntries: boneEntries);

        var resource = new SimModifierResource(TestKey, data);

        // Act
        var serialized = resource.Data.ToArray();

        // Assert
        serialized.Should().BeEquivalentTo(data);
    }

    [Fact]
    public void AddBoneEntry_AddsToList()
    {
        // Arrange
        var data = CreateValidData();
        var resource = new SimModifierResource(TestKey, data);
        var newEntry = new SimModifierBoneEntry(0x12345678, 1.5f);

        // Act
        resource.AddBoneEntry(newEntry);

        // Assert
        resource.BoneEntries.Should().HaveCount(1);
        resource.BoneEntries[0].BoneHash.Should().Be(0x12345678);
        resource.BoneEntries[0].Multiplier.Should().Be(1.5f);
        resource.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void RemoveBoneEntry_RemovesFromList()
    {
        // Arrange
        var entry1 = new SimModifierBoneEntry(1, 1.0f);
        var entry2 = new SimModifierBoneEntry(2, 2.0f);
        var data = CreateValidData(boneEntries: [entry1, entry2]);
        var resource = new SimModifierResource(TestKey, data);

        // Act
        var result = resource.RemoveBoneEntry(entry1);

        // Assert
        result.Should().BeTrue();
        resource.BoneEntries.Should().HaveCount(1);
        resource.BoneEntries[0].BoneHash.Should().Be(2);
        resource.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void RemoveBoneEntry_NotFound_ReturnsFalse()
    {
        // Arrange
        var entry = new SimModifierBoneEntry(1, 1.0f);
        var data = CreateValidData(boneEntries: [entry]);
        var resource = new SimModifierResource(TestKey, data);
        var notFoundEntry = new SimModifierBoneEntry(99, 99.0f);

        // Act
        var result = resource.RemoveBoneEntry(notFoundEntry);

        // Assert
        result.Should().BeFalse();
        resource.BoneEntries.Should().HaveCount(1);
    }

    [Fact]
    public void ClearBoneEntries_RemovesAllEntries()
    {
        // Arrange
        var entries = new SimModifierBoneEntry[]
        {
            new(1, 1.0f),
            new(2, 2.0f),
            new(3, 3.0f),
        };
        var data = CreateValidData(boneEntries: entries);
        var resource = new SimModifierResource(TestKey, data);

        // Act
        resource.ClearBoneEntries();

        // Assert
        resource.BoneEntries.Should().BeEmpty();
        resource.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void SetBoneEntry_UpdatesEntry()
    {
        // Arrange
        var entry = new SimModifierBoneEntry(1, 1.0f);
        var data = CreateValidData(boneEntries: [entry]);
        var resource = new SimModifierResource(TestKey, data);
        var newEntry = new SimModifierBoneEntry(99, 99.99f);

        // Act
        resource.SetBoneEntry(0, newEntry);

        // Assert
        resource.BoneEntries[0].BoneHash.Should().Be(99);
        resource.BoneEntries[0].Multiplier.Should().Be(99.99f);
        resource.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void SetBoneEntry_InvalidIndex_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var data = CreateValidData();
        var resource = new SimModifierResource(TestKey, data);

        // Act
        Action act = () => resource.SetBoneEntry(0, new SimModifierBoneEntry(1, 1.0f));

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void SetBoneEntry_NegativeIndex_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var data = CreateValidData(boneEntries: [new SimModifierBoneEntry(1, 1.0f)]);
        var resource = new SimModifierResource(TestKey, data);

        // Act
        Action act = () => resource.SetBoneEntry(-1, new SimModifierBoneEntry(1, 1.0f));

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Properties_Set_MarksAsDirty()
    {
        // Arrange
        var data = CreateValidData();
        var resource = new SimModifierResource(TestKey, data);

        // Act
        resource.Version = 112;

        // Assert
        resource.IsDirty.Should().BeTrue();
        resource.Version.Should().Be(112);
    }

    /// <summary>
    /// A new SMOD is the one of TS4 MorphMaker (SMOD.cs lines 89-105, written by lines 127-157), with the resource's
    /// own key as the public key where MorphMaker writes 0:0:0 (SMOD.cs line 92): every SMOD of the game install and
    /// of the sample mods holds its own key there. The expected bytes are built by hand in the order of SMOD.Write.
    /// </summary>
    [Fact]
    public void EmptyData_InitializesTheMorphMakerDefaults()
    {
        var key = new ResourceKey(0xC5F6763E, 0x80000000, 0x421760CDF81556E4);

        var resource = new SimModifierResource(key, ReadOnlyMemory<byte>.Empty);

        resource.ContextData.Version.Should().Be(3u);
        resource.ContextData.PublicKeys.Should().Equal(key);
        resource.ContextData.ExternalKeys.Should().BeEmpty();
        resource.ContextData.DelayLoadKeys.Should().BeEmpty();
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 72));
        resource.Version.Should().Be(0x90u);
        resource.Gender.Should().Be(AgeGenderFlags.None);
        resource.Region.Should().Be(SimRegion.Eyes);
        resource.SubRegion.Should().Be(SimSubRegion.None);
        resource.LinkTag.Should().Be(0u);
        resource.BonePoseKey.Should().Be(default(ResourceKey));
        resource.DeformerMapShapeKey.Should().Be(default(ResourceKey));
        resource.DeformerMapNormalKey.Should().Be(default(ResourceKey));
        resource.BoneEntries.Should().BeEmpty();

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(3u);                                    // contextVersion
        w.Write(1); w.Write(0); w.Write(0); w.Write(1); // public, external, BGEO key counts, object count 1
        w.Write(0x421760CDF81556E4UL); w.Write(0xC5F6763Eu); w.Write(0x80000000u); // public key, ITG
        w.Write(44u); w.Write(72u);                     // object entry
        w.Write(0x90u);                                 // version
        w.Write(0u);                                    // AgeGender.None
        w.Write(0u);                                    // SimRegion.EYES
        w.Write(0u);                                    // SimSubRegion.None
        w.Write(0u);                                    // BgeoLinkTag.NoBGEO
        for (int i = 0; i < 3; i++)
        {
            w.Write(0UL); w.Write(0u); w.Write(0u);     // bone pose, shape and normal keys 0:0:0
        }
        w.Write(0);                                     // no bone entries
        resource.Data.ToArray().Should().Equal(ms.ToArray());
    }

    /// <summary>
    /// TS4 MorphMaker writes the link tag from the delay-load keys: 0x30000001 (<c>UseBGEO</c>) when the list is not
    /// empty, else 0 (SMOD.cs line 147). Every SMOD of the game and the sample mods holds that value.
    /// </summary>
    [Fact]
    public void LinkTag_IsDerivedFromTheDelayLoadKeys()
    {
        var bgeo = new ResourceKey(0x067CAA11, 0, 0x1234567890ABCDEF);
        var resource = new SimModifierResource(TestKey, CreateValidData(contextVersion: 3, version: 112));
        resource.LinkTag.Should().Be(0u);

        resource.ContextData.DelayLoadKeys.Add(bgeo);

        resource.LinkTag.Should().Be(0x30000001u);
        var added = resource.Data.ToArray();
        // header 20 + one key 16 + one object entry 8 = 44; the link tag follows version, gender and region (v112)
        BitConverter.ToUInt32(added, 44 + 12).Should().Be(0x30000001u);
        new SimModifierResource(TestKey, added).LinkTag.Should().Be(0x30000001u);

        resource.ContextData.DelayLoadKeys.Clear();

        resource.LinkTag.Should().Be(0u);
        BitConverter.ToUInt32(resource.Data.ToArray(), 28 + 12).Should().Be(0u);
    }

    /// <summary>
    /// No game or sample mod SMOD stores a link tag that is not the derived value. Such a file keeps its value, so
    /// that a save of the unedited resource gives back its bytes, until the delay-load keys stop being present or
    /// absent as in the file.
    /// </summary>
    [Fact]
    public void LinkTag_StoredValueThatIsNotDerived_IsKeptWhileTheDelayLoadKeysAreAsInTheFile()
    {
        var bgeo = new ResourceKey(0x067CAA11, 0, 0x1234567890ABCDEF);
        var data = CreateValidData(contextVersion: 3, version: 112, linkTag: 5);
        var resource = new SimModifierResource(TestKey, data);

        resource.LinkTag.Should().Be(5u);
        resource.Data.ToArray().Should().Equal(data);
        resource.Gender = (AgeGenderFlags)0x3078;
        BitConverter.ToUInt32(resource.Data.ToArray(), 28 + 12).Should().Be(5u);

        resource.ContextData.DelayLoadKeys.Add(bgeo);
        resource.LinkTag.Should().Be(0x30000001u);
        BitConverter.ToUInt32(resource.Data.ToArray(), 44 + 12).Should().Be(0x30000001u);

        // Back to no delay-load key, as in the file: the value of the file again.
        resource.ContextData.DelayLoadKeys.Clear();
        resource.LinkTag.Should().Be(5u);
    }

    [Fact]
    public void LinkTag_DelayLoadKeyWithAStoredZero_RoundTrips()
    {
        var bgeo = new ResourceKey(0x067CAA11, 0, 0x1234567890ABCDEF);
        var data = CreateValidData(contextVersion: 3, delayLoadKeys: [bgeo], version: 112, linkTag: 0);

        var resource = new SimModifierResource(TestKey, data);

        resource.LinkTag.Should().Be(0u);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void LinkTag_Setter_TakesOnlyTheCurrentOrTheDerivedValue()
    {
        var resource = new SimModifierResource(TestKey, CreateValidData(contextVersion: 3, version: 112, linkTag: 5));

        resource.LinkTag = 5;
        resource.IsDirty.Should().BeFalse();

        Action other = () => resource.LinkTag = 999;
        other.Should().Throw<InvalidOperationException>().WithMessage(
            "*derived from ContextData.DelayLoadKeys*The current value is 0x5, and the setter takes only that value or the derived value 0x0.*(got 0x3E7)");
        resource.LinkTag.Should().Be(5u);

        // The derived value drops the value of the file.
        resource.LinkTag = 0;
        resource.IsDirty.Should().BeTrue();
        BitConverter.ToUInt32(resource.Data.ToArray(), 28 + 12).Should().Be(0u);
        resource.ContextData.DelayLoadKeys.Add(new ResourceKey(0x067CAA11, 0, 1));
        resource.ContextData.DelayLoadKeys.Clear();
        resource.LinkTag.Should().Be(0u);

        Action bgeoTag = () => resource.LinkTag = SimModifierResource.BlendGeometryLinkTag;
        bgeoTag.Should().Throw<InvalidOperationException>().WithMessage("*Add or remove the BGEO key*");
    }

    [Fact]
    public void Serialize_ModifiedValues_ProducesValidData()
    {
        // Arrange
        var data = CreateValidData();
        var resource = new SimModifierResource(TestKey, data);
        resource.Version = 112;
        resource.Gender = (AgeGenderFlags)1;
        resource.Region = (SimRegion)5;
        resource.BonePoseKey = new ResourceKey(0x11111111, 0x22222222, 0x3333333344444444);
        resource.AddBoneEntry(new SimModifierBoneEntry(0xAAAA, 2.5f));

        // Act
        var serialized = resource.Data;
        var reloaded = new SimModifierResource(TestKey, serialized);

        // Assert
        reloaded.Version.Should().Be(112);
        reloaded.Gender.Should().Be((AgeGenderFlags)1);
        reloaded.Region.Should().Be((SimRegion)5);
        reloaded.BonePoseKey.Should().Be(new ResourceKey(0x11111111, 0x22222222, 0x3333333344444444));
        reloaded.BoneEntries.Should().HaveCount(1);
        reloaded.BoneEntries[0].BoneHash.Should().Be(0xAAAA);
        reloaded.BoneEntries[0].Multiplier.Should().Be(2.5f);
    }

    [Fact]
    public void SimModifierBoneEntry_Equality_WorksCorrectly()
    {
        // Arrange
        var entry1 = new SimModifierBoneEntry(0x12345678, 1.5f);
        var entry2 = new SimModifierBoneEntry(0x12345678, 1.5f);
        var entry3 = new SimModifierBoneEntry(0x12345678, 2.0f);

        // Assert
        entry1.Should().Be(entry2);
        entry1.Should().NotBe(entry3);
    }

    [Fact]
    public void ContextObjectEntry_Equality_WorksCorrectly()
    {
        // Arrange
        var data1 = new ContextObjectEntry(100, 200);
        var data2 = new ContextObjectEntry(100, 200);
        var data3 = new ContextObjectEntry(100, 300);

        // Assert
        data1.Should().Be(data2);
        data1.Should().NotBe(data3);
    }

    [Fact]
    public void Parse_ManyBoneEntries_ParsesCorrectly()
    {
        // Arrange
        var entries = Enumerable.Range(0, 100)
            .Select(i => new SimModifierBoneEntry((uint)i, i * 0.1f))
            .ToArray();
        var data = CreateValidData(boneEntries: entries);

        // Act
        var resource = new SimModifierResource(TestKey, data);

        // Assert
        resource.BoneEntries.Should().HaveCount(100);
        resource.BoneEntries[50].BoneHash.Should().Be(50);
        resource.BoneEntries[50].Multiplier.Should().BeApproximately(5.0f, 0.01f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Parse_GenderValues_PreservesValue(uint gender)
    {
        // Arrange
        var data = CreateValidData(gender: gender);

        // Act
        var resource = new SimModifierResource(TestKey, data);

        // Assert
        resource.Gender.Should().Be((AgeGenderFlags)gender);
    }

    [Fact]
    public void Serialize_AllFieldTypes_RoundTripsCorrectly()
    {
        // Arrange - test with extreme values
        var publicKeys = new ResourceKey[]
        {
            new(uint.MaxValue, uint.MaxValue, ulong.MaxValue),
            new(0, 0, 0),
        };
        var boneEntries = new SimModifierBoneEntry[]
        {
            new(uint.MaxValue, float.MaxValue),
            new(0, float.MinValue),
            new(0x12345678, float.Epsilon),
        };

        var data = CreateValidData(
            contextVersion: uint.MaxValue,
            publicKeys: publicKeys,
            version: SimModifierResource.SubRegionVersion - 1, // largest version without the v144 sub-region
            gender: uint.MaxValue,
            region: uint.MaxValue,
            linkTag: uint.MaxValue,
            bonePoseKey: new ResourceKey(uint.MaxValue, uint.MaxValue, ulong.MaxValue),
            deformerMapShapeKey: new ResourceKey(0, 0, 0),
            deformerMapNormalKey: new ResourceKey(0x12345678, 0x9ABCDEF0, 0xFEDCBA9876543210),
            boneEntries: boneEntries);

        // Act
        var resource = new SimModifierResource(TestKey, data);
        var serialized = resource.Data.ToArray();
        var reloaded = new SimModifierResource(TestKey, serialized);

        // Assert
        reloaded.ContextData.Version.Should().Be(uint.MaxValue);
        reloaded.Version.Should().Be(SimModifierResource.SubRegionVersion - 1);
        reloaded.Gender.Should().Be((AgeGenderFlags)uint.MaxValue);
        reloaded.Region.Should().Be((SimRegion)uint.MaxValue);
        reloaded.LinkTag.Should().Be(uint.MaxValue);
        reloaded.BonePoseKey.Should().Be(new ResourceKey(uint.MaxValue, uint.MaxValue, ulong.MaxValue));
        reloaded.BoneEntries.Should().HaveCount(3);
        reloaded.BoneEntries[0].Multiplier.Should().Be(float.MaxValue);
        reloaded.BoneEntries[1].Multiplier.Should().Be(float.MinValue);
    }

    [Fact]
    public void Factory_Create_ReturnsCorrectType()
    {
        // Arrange
        var factory = new SimModifierResourceFactory();
        var data = CreateValidData(version: 5);

        // Act
        var resource = factory.Create(TestKey, data);

        // Assert
        resource.Should().BeOfType<SimModifierResource>();
        ((SimModifierResource)resource).Version.Should().Be(5);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsDefaultResource()
    {
        // Arrange
        var factory = new SimModifierResourceFactory();

        // Act
        var resource = factory.CreateEmpty(TestKey);

        // Assert
        resource.Should().BeOfType<SimModifierResource>();
        var smod = (SimModifierResource)resource;
        smod.Version.Should().Be(SimModifierResource.SubRegionVersion);
        smod.ContextData.PublicKeys.Should().Equal(TestKey);
        smod.BoneEntries.Should().BeEmpty();
    }

    [Fact]
    public void ContextData_ModifyLists_WorksCorrectly()
    {
        // Arrange
        var data = CreateValidData();
        var resource = new SimModifierResource(TestKey, data);

        // Act
        resource.ContextData.PublicKeys.Add(new ResourceKey(1, 2, 3));
        resource.ContextData.ExternalKeys.Add(new ResourceKey(4, 5, 6));
        resource.ContextData.DelayLoadKeys.Add(new ResourceKey(7, 8, 9));
        resource.ContextData.ObjectData.Add(new ContextObjectEntry(100, 200));

        // Assert - the object data held the body entry before the add
        resource.ContextData.PublicKeys.Should().HaveCount(1);
        resource.ContextData.ExternalKeys.Should().HaveCount(1);
        resource.ContextData.DelayLoadKeys.Should().HaveCount(1);
        resource.ContextData.ObjectData.Should().HaveCount(2);
    }

    [Fact]
    public void Serialize_AfterObjectDataModification_WritesTheBodyEntry()
    {
        // The writer derives the one object entry from the content (TS4 MorphMaker SMOD.cs lines 140-141), so an
        // edit of the list does not survive, as on BGEO.
        var resource = new SimModifierResource(TestKey, CreateValidData());
        resource.ContextData.ObjectData.Add(new ContextObjectEntry(100, 200));

        var reloaded = new SimModifierResource(TestKey, resource.Data);

        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(28, 68));
        reloaded.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(28, 68));
    }

    [Fact]
    public void Serialize_AfterContextDataModification_PreservesChanges()
    {
        // Arrange
        var data = CreateValidData();
        var resource = new SimModifierResource(TestKey, data);
        var newKey = new ResourceKey(0x11111111, 0x22222222, 0x3333333344444444);
        resource.ContextData.PublicKeys.Add(newKey);

        // Act
        var serialized = resource.Data;
        var reloaded = new SimModifierResource(TestKey, serialized);

        // Assert
        reloaded.ContextData.PublicKeys.Should().HaveCount(1);
        reloaded.ContextData.PublicKeys[0].Should().Be(newKey);
    }

    /// <summary>
    /// Regression (real data): version-144 SMODs carry a sub-region uint after Region. Legacy
    /// (SimModifierResource.cs lines 52-64) predates it and dropped 4 bytes; in real files the bone-pose
    /// key's instance only lines up with the resource instance once the field is read.
    /// </summary>
    [Fact]
    public void Parse_Version144_RealLayout_ReadsSubRegionAndRoundTrips()
    {
        const ulong instance = 0x421760CDF81556E4;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        // ContexData: version 3, 1 public key, 0 external, 0 delay-load, 1 object
        w.Write(3u); w.Write(1u); w.Write(0u); w.Write(0u); w.Write(1u);
        w.Write(instance); w.Write(0xC5F6763Eu); w.Write(0u); // public key (ITG)
        w.Write(44u); w.Write(72u);                             // object data
        w.Write(144u);    // version
        w.Write(0x3078u); // gender
        w.Write(30u);     // region
        w.Write(5u);      // sub-region (v144+)
        w.Write(0u);      // link tag
        w.Write(instance); w.Write(0x0355E0A6u); w.Write(0u); // bone pose key
        w.Write(0UL); w.Write(0u); w.Write(0u);               // deformer map shape key
        w.Write(0UL); w.Write(0u); w.Write(0u);               // deformer map normal key
        w.Write(0);       // bone entry count
        var data = ms.ToArray();

        var resource = new SimModifierResource(TestKey, data);

        resource.SubRegion.Should().Be((SimSubRegion)5);
        resource.BonePoseKey.Instance.Should().Be(instance);
        resource.Data.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// After a change of the bone list the one object entry is (header + 8, body length): the values that TS4
    /// MorphMaker writes (legacy_references/TS4MorphMaker/src/SMOD.cs lines 140-141) and that all game data holds.
    /// Legacy writes the stored entry (SimModifierResource.cs lines 127-143), which then has the old length.
    /// </summary>
    [Fact]
    public void Serialize_AfterBoneListChange_RecomputesTheObjectEntry()
    {
        var publicKeys = new ResourceKey[] { new(0xC5F6763E, 0, 0x1234) };
        var resource = new SimModifierResource(TestKey, CreateValidData(publicKeys: publicKeys, version: 144 - 32));
        // header 20 + 16 (one key), entry at 36 + 8 = 44, body 16 + 48 + 4 = 68 at version 112
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 68));

        resource.AddBoneEntry(new SimModifierBoneEntry(0xAAAA, 1f));
        resource.AddBoneEntry(new SimModifierBoneEntry(0xBBBB, 2f));
        var added = resource.Data.ToArray();

        added.Should().HaveCount(44 + 68 + 16);
        BitConverter.ToUInt32(added, 36).Should().Be(44);
        BitConverter.ToUInt32(added, 40).Should().Be(68 + 16);
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 68 + 16));
        new SimModifierResource(TestKey, added).BoneEntries.Should().HaveCount(2);

        resource.ClearBoneEntries();
        var cleared = resource.Data.ToArray();

        cleared.Should().HaveCount(44 + 68);
        BitConverter.ToUInt32(cleared, 40).Should().Be(68);
        new SimModifierResource(TestKey, cleared).BoneEntries.Should().BeEmpty();
    }

    /// <summary>
    /// A change of <see cref="SimModifierResource.Version"/> from 112 to 144 adds the 4-byte sub-region
    /// (TS4 MorphMaker SMOD.cs lines 141 and 146), and the object entry takes the new length.
    /// </summary>
    [Fact]
    public void Serialize_VersionChangeTo144_AddsSubRegionAndUpdatesTheLength()
    {
        var data = CreateValidData(version: 112, boneEntries: [new SimModifierBoneEntry(1, 1f)]);
        var resource = new SimModifierResource(TestKey, data);

        resource.Version = SimModifierResource.SubRegionVersion;
        resource.SubRegion = SimSubRegion.TailRing;
        var written = resource.Data.ToArray();

        written.Should().HaveCount(data.Length + 4);
        BitConverter.ToUInt32(written, 24).Should().Be(68 + 8 + 4);
        var reloaded = new SimModifierResource(TestKey, written);
        reloaded.Version.Should().Be(144);
        reloaded.SubRegion.Should().Be(SimSubRegion.TailRing);
        reloaded.BoneEntries.Should().Equal(new SimModifierBoneEntry(1, 1f));
    }

    /// <summary>
    /// The bytes that TS4 MorphMaker writes for a new SMOD: <c>new SMOD()</c> (SMOD.cs lines 89-105) and
    /// <c>Write</c> (SMOD.cs lines 127-157), built here by hand in that order.
    /// </summary>
    [Fact]
    public void Parse_MorphMakerDefaultSmod_ReadsAndRoundTrips()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(3u);                                // contextVersion
        w.Write(1); w.Write(0); w.Write(0); w.Write(1); // public, external, BGEO key counts, then the object count 1
        w.Write(0UL); w.Write(0u); w.Write(0u);     // public key TGI(0, 0, 0) in ITG order
        w.Write(20u + 16 + 8);                      // object position: 20 + keys * 16 + 8 = 44
        w.Write(16u + 4 + 48 + 4);                  // object length: 16 + 4 (version >= 144) + 48 + 4 + 0 bones = 72
        w.Write(0x90u);                             // version
        w.Write(0u);                                // AgeGender.None
        w.Write(0u);                                // SimRegion.EYES
        w.Write(0u);                                // SimSubRegion.None
        w.Write(0u);                                // no BGEO key: BgeoLinkTag.NoBGEO
        for (int i = 0; i < 3; i++)
        {
            w.Write(0UL); w.Write(0u); w.Write(0u); // bone pose, shape and normal keys TGI(0, 0, 0)
        }
        w.Write(0);                                 // no bone entries
        var data = ms.ToArray();
        data.Should().HaveCount(44 + 72);

        var resource = new SimModifierResource(TestKey, data);

        resource.ContextData.Version.Should().Be(3);
        resource.ContextData.PublicKeys.Should().Equal(new ResourceKey(0, 0, 0));
        resource.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 72));
        resource.Version.Should().Be(0x90);
        resource.Region.Should().Be(SimRegion.Eyes);
        resource.SubRegion.Should().Be(SimSubRegion.None);
        resource.LinkTag.Should().Be(0);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_TrailingBytesInsideTheObjectEntry_ThrowsResourceFormatException()
    {
        // Every game and mod SMOD ends right after the bone list. Here the object entry covers the extra byte, so the
        // end check after the bone list refuses it.
        var data = WithBodyEntry([.. CreateValidData(), 0]);

        Action act = () => _ = new SimModifierResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*1 unexpected bytes after the bone entries*");
    }

    [Fact]
    public void Parse_TrailingBytesOutsideTheObjectEntry_ThrowsResourceFormatException()
    {
        // The object entry covers the body only, so the object entry check refuses the extra bytes.
        byte[] data = [.. CreateValidData(), 0, 0, 0, 0];

        Action act = () => _ = new SimModifierResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*does not follow*");
    }

    /// <summary>
    /// <see cref="SimModifierResource.BlendGeometryLinkTag"/> is TS4 MorphMaker <c>BgeoLinkTag.UseBGEO</c>
    /// (Enums.cs line 255). With one delay-load key (a BGEO, 0x067CAA11), as in game data, it is the derived value.
    /// </summary>
    [Fact]
    public void Parse_BlendGeometryLinkTagWithOneDelayLoadKey_RoundTrips()
    {
        SimModifierResource.BlendGeometryLinkTag.Should().Be(0x30000001);
        var bgeo = new ResourceKey(0x067CAA11, 0, 0x1234567890ABCDEF);
        var data = CreateValidData(contextVersion: 3, delayLoadKeys: [bgeo],
            version: 144 - 32, linkTag: SimModifierResource.BlendGeometryLinkTag);

        var resource = new SimModifierResource(TestKey, data);

        resource.ContextData.DelayLoadKeys.Should().Equal(bgeo);
        resource.LinkTag.Should().Be(SimModifierResource.BlendGeometryLinkTag);
        resource.Data.ToArray().Should().Equal(data);
    }

    /// <summary>
    /// Region 52 is TS4 MorphMaker <c>CUSTOM_Breasts</c> (Enums.cs lines 138-140). The game has no such region, and
    /// 7 SMODs of the sample mods hold it, so it must read and write back as it is.
    /// </summary>
    [Fact]
    public void Parse_MorphMakerCustomRegion_RoundTrips()
    {
        var data = CreateValidData(contextVersion: 3, version: 144 - 32, region: 52,
            boneEntries: [new SimModifierBoneEntry(0x1234, 0.5f)]);

        var resource = new SimModifierResource(TestKey, data);

        resource.Region.Should().Be((SimRegion)52);
        Enum.IsDefined(resource.Region).Should().BeFalse();
        resource.Data.ToArray().Should().Equal(data);
    }

    // Kept-only forms (DECISIONS.md D-0026): the game has sim modifiers of version 112 and 144 with the ContexData
    // version 3, and TS4 MorphMaker makes 144 and 3 (SMOD.cs lines 91 and 97). Another value is written only for a sim
    // modifier that was loaded with it. The fixtures are built by hand (CreateValidData writes no sub-region, so they
    // use versions below 144).

    [Fact]
    public void KeptOnlyVersion_LoadedWithIt_GivesBackItsBytes_AfterAnEditAndAfterAChangeAwayAndBack()
    {
        var data = CreateValidData(contextVersion: 3, version: 143);
        var resource = new SimModifierResource(TestKey, data);

        resource.Data.ToArray().Should().Equal(data);

        resource.Gender = (AgeGenderFlags)7;
        var edited = CreateValidData(contextVersion: 3, version: 143, gender: 7);
        resource.Data.ToArray().Should().Equal(edited);

        resource.Version = 112;
        resource.Version = 143;
        resource.Data.ToArray().Should().Equal(edited);
    }

    [Fact]
    public void KeptOnlyContextVersion_LoadedWithIt_GivesBackItsBytes_AfterAnEditAndAfterAChangeAwayAndBack()
    {
        var data = CreateValidData(contextVersion: 1, version: 112);
        var resource = new SimModifierResource(TestKey, data);

        resource.Data.ToArray().Should().Equal(data);

        resource.Gender = (AgeGenderFlags)7;
        var edited = CreateValidData(contextVersion: 1, version: 112, gender: 7);
        resource.Data.ToArray().Should().Equal(edited);

        resource.ContextData.Version = 3;
        resource.Data.ToArray().Should().Equal(CreateValidData(contextVersion: 3, version: 112, gender: 7));
        resource.ContextData.Version = 1;
        resource.Data.ToArray().Should().Equal(edited);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(111u)]
    [InlineData(113u)]
    [InlineData(143u)]
    [InlineData(145u)]
    [InlineData(uint.MaxValue)]
    public void KeptOnlyVersion_NewOrLoadedWithAnAllowedVersion_IsRefused(uint version)
    {
        var fresh = new SimModifierResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var loaded = new SimModifierResource(TestKey, CreateValidData(contextVersion: 3, version: 112));
        var keptOther = new SimModifierResource(TestKey, CreateValidData(contextVersion: 3, version: version == 1u ? 2u : 1u));

        foreach (var resource in new[] { fresh, loaded, keptOther })
        {
            uint before = resource.Version;
            Action act = () => resource.Version = version;

            act.Should().Throw<ArgumentOutOfRangeException>()
                .WithMessage($"SMOD: Version is {version}. The game has sim modifiers of version 112 and 144, and TS4 MorphMaker makes version 144. Version {version} is written only for a sim modifier that was loaded with it. Set Version to 112 or 144.*");
            resource.Version.Should().Be(before);
        }
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(4u)]
    [InlineData(uint.MaxValue)]
    public void KeptOnlyContextVersion_NewOrLoadedWithVersion3_IsRefusedByTheWriter(uint contextVersion)
    {
        var fresh = new SimModifierResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var loaded = new SimModifierResource(TestKey, CreateValidData(contextVersion: 3, version: 112));

        foreach (var resource in new[] { fresh, loaded })
        {
            resource.ContextData.Version = contextVersion;
            Action act = () => _ = resource.Data;

            act.Should().Throw<InvalidOperationException>()
                .WithMessage($"SMOD: ContextData.Version is {contextVersion}. The game has sim modifiers with the ContexData version 3 only, and TS4 MorphMaker makes version 3. ContexData version {contextVersion} is written only for a sim modifier that was loaded with it. Set ContextData.Version to 3.");
        }
    }

    [Theory]
    [InlineData(112u)]
    [InlineData(144u)]
    public void AllowedVersions_AreTakenByANewSimModifierAndByOneLoadedWithAKeptOnlyVersion(uint version)
    {
        var fresh = new SimModifierResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var kept = new SimModifierResource(TestKey, CreateValidData(contextVersion: 1, version: 5));

        foreach (var resource in new[] { fresh, kept })
        {
            resource.Version = version;
            resource.ContextData.Version = 3;
            var data = resource.Data.ToArray();
            BitConverter.ToUInt32(data, 0).Should().Be(3u);
            var reloaded = new SimModifierResource(TestKey, data);
            reloaded.Version.Should().Be(version);
            reloaded.ContextData.Version.Should().Be(3u);
        }

        // A change away from a kept-only version gives the bytes of the new version, built by hand.
        var bytes112 = new SimModifierResource(TestKey, CreateValidData(contextVersion: 1, version: 5));
        bytes112.Version = 112;
        bytes112.Data.ToArray().Should().Equal(CreateValidData(contextVersion: 1, version: 112));
    }
}
