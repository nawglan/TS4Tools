using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.WorldResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.WorldResource;

/// <summary>
/// Tests for <see cref="LdnbResource"/>.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper for 0x3EAAA87C, and
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list the id (it gives the tag LDNB
///   to 0x12952634, also without a wrapper).
/// - Layout verified against all 6 game resources: a 0x28-byte header (magic, version 3, two unknown uint32s, entry
///   count, instance/offset/data/group table offsets, group count), the payloads padded with zeros to 8 bytes, a
///   uint64 instance table, a group table of (type, unknown, first entry) rows ending with (0, 0, entryCount), and
///   entryCount + 1 big-endian 24-bit payload offsets.
/// </summary>
public class LdnbResourceTests
{
    private static readonly ResourceKey TestKey = new(LdnbResource.TypeId, 0, 0xA27153E30B890A30);

    // Two groups: LITE with payloads AA BB CC and DD EE, FTPT with payload FF. 6 payload bytes -> padding to 0x30.
    private static readonly byte[] TwoGroups =
    [
        0x4C, 0x44, 0x4E, 0x42,                         // 0x00 "LDNB"
        0x03, 0x00, 0x00, 0x00,                         // 0x04 version 3
        0x44, 0x50, 0x4A, 0xBC,                         // 0x08 Unknown1 0xBC4A5044
        0x00, 0x00, 0x00, 0x00,                         // 0x0C Unknown2 0
        0x03, 0x00, 0x00, 0x00,                         // 0x10 entry count 3
        0x30, 0x00, 0x00, 0x00,                         // 0x14 instance table offset 0x30
        0x6C, 0x00, 0x00, 0x00,                         // 0x18 offset table offset 0x6C
        0x28, 0x00, 0x00, 0x00,                         // 0x1C data offset 0x28
        0x02, 0x00, 0x00, 0x00,                         // 0x20 group count 2
        0x48, 0x00, 0x00, 0x00,                         // 0x24 group table offset 0x48
        0xAA, 0xBB, 0xCC, 0xDD, 0xEE, 0xFF,             // 0x28 payloads
        0x00, 0x00,                                     // 0x2E padding to 0x30
        0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // 0x30 instance 1
        0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // 0x38 instance 2
        0x10, 0x32, 0x54, 0x76, 0x98, 0xBA, 0xDC, 0xFE, // 0x40 instance 0xFEDCBA9876543210
        0x1D, 0xC6, 0xB4, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // 0x48 LITE, 0, first 0
        0x57, 0xBF, 0x82, 0xD3, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, // 0x54 FTPT, 0, first 2
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, // 0x60 terminator (0, 0, 3)
        0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x05, 0x00, 0x00, 0x06, // 0x6C offsets 0, 3, 5, 6
    ];

    // CreateEmpty output: header, no payloads, the terminator row and one offset.
    private static readonly byte[] Empty =
    [
        0x4C, 0x44, 0x4E, 0x42, 0x03, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x28, 0x00, 0x00, 0x00, 0x34, 0x00, 0x00, 0x00, 0x28, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x28, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // terminator (0, 0, 0)
        0x00, 0x00, 0x00,                                                       // offset 0
    ];

    private static byte[] Patch(int offset, uint value)
    {
        var data = (byte[])TwoGroups.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        return data;
    }

    [Fact]
    public void Parse_LiteralLayout_ReadsFieldsAndRoundTrips()
    {
        var resource = new LdnbResource(TestKey, TwoGroups);

        resource.Version.Should().Be(3);
        resource.Unknown1.Should().Be(0xBC4A5044);
        resource.Unknown2.Should().Be(0);
        resource.Groups.Should().HaveCount(2);
        resource.Groups[0].ResourceType.Should().Be(0x03B4C61D);
        resource.Groups[0].Entries.Select(e => e.Instance).Should().Equal(1UL, 2UL);
        resource.Groups[0].Entries[0].Data.Should().Equal(0xAA, 0xBB, 0xCC);
        resource.Groups[0].Entries[1].Data.Should().Equal(0xDD, 0xEE);
        resource.Groups[1].ResourceType.Should().Be(0xD382BF57);
        resource.Groups[1].Entries.Should().ContainSingle()
            .Which.Instance.Should().Be(0xFEDCBA9876543210);
        resource.Groups[1].Entries[0].Data.Should().Equal(0xFF);
        resource.Data.ToArray().Should().Equal(TwoGroups);
    }

    [Fact]
    public void CreateEmpty_SerializesToMinimalLayoutAndReparses()
    {
        var empty = new LdnbResource(TestKey, ReadOnlyMemory<byte>.Empty);

        var data = empty.Data.ToArray();
        var parsed = new LdnbResource(TestKey, data);

        empty.Version.Should().Be(LdnbResource.SupportedVersion);
        data.Should().Equal(Empty);
        parsed.Groups.Should().BeEmpty();
    }

    [Fact]
    public void Edit_ThenReserialize_RecomputesTables()
    {
        var resource = new LdnbResource(TestKey, TwoGroups);
        resource.Groups[0].Entries.RemoveAt(1);
        resource.Groups[1].Entries[0].Data = [1, 2, 3, 4, 5, 6, 7, 8];  // 3 + 8 = 11 payload bytes

        var data = resource.Data.ToArray();
        var parsed = new LdnbResource(TestKey, data);

        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x10)).Should().Be(2);      // entry count
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x14)).Should().Be(0x38);   // align8(0x28 + 11)
        parsed.Groups[0].Entries.Should().ContainSingle().Which.Data.Should().Equal(0xAA, 0xBB, 0xCC);
        parsed.Groups[1].Entries[0].Data.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8);
        parsed.Groups[1].Entries[0].Instance.Should().Be(0xFEDCBA9876543210);
    }

    [Fact]
    public void Parse_EmptyGroup_RoundTrips()
    {
        var resource = new LdnbResource(TestKey, TwoGroups);
        resource.Groups.Insert(1, new LdnbGroup { ResourceType = 0xD3044521 });

        var data = resource.Data.ToArray();
        var parsed = new LdnbResource(TestKey, data);

        parsed.Groups.Should().HaveCount(3);
        parsed.Groups[1].Entries.Should().BeEmpty();
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(2u)]
    [InlineData(4u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var act = () => new LdnbResource(TestKey, Patch(4, version));

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Serialize_UnsupportedVersion_IsRefused()
    {
        var resource = new LdnbResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 4 };

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written as version*");
    }

    [Fact]
    public void Serialize_PayloadsBeyond24BitOffsets_AreRefused()
    {
        var resource = new LdnbResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var group = new LdnbGroup { ResourceType = 1 };
        group.Entries.Add(new LdnbEntry { Data = new byte[LdnbResource.MaxDataSize + 1] });
        resource.Groups.Add(group);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*24-bit*");
    }

    [Theory]
    [InlineData(5ul, 3ul)]   // descending
    [InlineData(5ul, 5ul)]   // duplicate
    public void Serialize_InstancesNotUniqueAndAscending_AreRefused(ulong first, ulong second)
    {
        var resource = new LdnbResource(TestKey, ReadOnlyMemory<byte>.Empty);
        var group = new LdnbGroup { ResourceType = 1 };
        group.Entries.Add(new LdnbEntry { Instance = first, Data = [1] });
        group.Entries.Add(new LdnbEntry { Instance = second, Data = [2] });
        resource.Groups.Add(group);

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*unique and ascending*");
    }

    [Fact]
    public void Serialize_SameInstanceInDifferentGroups_IsAllowed()
    {
        var resource = new LdnbResource(TestKey, ReadOnlyMemory<byte>.Empty);
        foreach (uint type in (uint[])[1, 2])
        {
            var group = new LdnbGroup { ResourceType = type };
            group.Entries.Add(new LdnbEntry { Instance = 7, Data = [(byte)type] });
            resource.Groups.Add(group);
        }

        var parsed = new LdnbResource(TestKey, resource.Data);

        parsed.Groups.Should().HaveCount(2);
        parsed.Groups[1].Entries.Should().ContainSingle().Which.Instance.Should().Be(7);
    }

    [Fact]
    public void Serialize_NullGroupOrEntry_IsRefused()
    {
        var withNullGroup = new LdnbResource(TestKey, ReadOnlyMemory<byte>.Empty);
        withNullGroup.Groups.Add(null!);
        var withNullEntry = new LdnbResource(TestKey, ReadOnlyMemory<byte>.Empty);
        withNullEntry.Groups.Add(new LdnbGroup());
        withNullEntry.Groups[0].Entries.Add(null!);

        ((Func<ReadOnlyMemory<byte>>)(() => withNullGroup.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*group 0 is null*");
        ((Func<ReadOnlyMemory<byte>>)(() => withNullEntry.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*group 0 entry 0 is null*");
    }

    [Fact]
    public void EntryData_SetToNull_IsRefused()
    {
        var entry = new LdnbEntry();

        var act = () => entry.Data = null!;

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Parse_WrongMagic_IsRefused()
    {
        var act = () => new LdnbResource(TestKey, Patch(0, 0x42444E4C));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x10, 4u)]          // entry count does not match the tables
    [InlineData(0x10, 0xFFFFFFFFu)] // huge entry count
    [InlineData(0x14, 0x38u)]       // instance table offset
    [InlineData(0x18, 0x70u)]       // offset table offset
    [InlineData(0x1C, 0x30u)]       // data offset
    [InlineData(0x20, 3u)]          // group count
    [InlineData(0x20, 0xFFFFFFFFu)] // huge group count
    [InlineData(0x24, 0x4Cu)]       // group table offset
    public void Parse_InconsistentHeader_IsRefused(int offset, uint value)
    {
        var act = () => new LdnbResource(TestKey, Patch(offset, value));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_GroupUnknownValue_IsKept()
    {
        var data = Patch(0x4C, 1);   // first group's second uint32

        var resource = new LdnbResource(TestKey, data);

        resource.Groups[0].Unknown.Should().Be(1);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0x50, 1u)]          // first group first entry not 0
    [InlineData(0x5C, 4u)]          // second group first entry past the entry count
    [InlineData(0x60, 1u)]          // terminator type not 0
    [InlineData(0x64, 1u)]          // terminator unknown not 0
    [InlineData(0x68, 2u)]          // terminator first entry not the entry count
    public void Parse_BadGroupTable_IsRefused(int offset, uint value)
    {
        var act = () => new LdnbResource(TestKey, Patch(offset, value));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x6E, 0x01)]        // offsets[0] not 0
    [InlineData(0x71, 0x06)]        // offsets[1] above offsets[2]: out of order
    [InlineData(0x77, 0x09)]        // last offset past the padding: instance table no longer follows
    [InlineData(0x77, 0x01)]        // last offset below the previous one
    public void Parse_BadOffsetTable_IsRefused(int offset, byte value)
    {
        var data = (byte[])TwoGroups.Clone();
        data[offset] = value;

        var act = () => new LdnbResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_NonZeroPadding_IsRefused()
    {
        var data = (byte[])TwoGroups.Clone();
        data[0x2F] = 1;

        var act = () => new LdnbResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*padding*");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0x27)]
    [InlineData(0x29)]
    [InlineData(0x77)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new LdnbResource(TestKey, TwoGroups.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Parse_TrailingBytes_AreRefused(int extra)
    {
        var data = new byte[TwoGroups.Length + extra];
        TwoGroups.CopyTo(data, 0);

        var act = () => new LdnbResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        LdnbResource.TypeId.Should().Be(0x3EAAA87C);
        registry.GetWrapperType(LdnbResource.TypeId).Should().Be<LdnbResourceFactory>();
        var resource = registry.CreateResource(TestKey, TwoGroups, alwaysDefault: false);

        resource.Should().BeOfType<LdnbResource>().Which.Groups.Should().HaveCount(2);
        resource.Data.ToArray().Should().Equal(TwoGroups);
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsEmptyResource()
    {
        var resource = new LdnbResourceFactory().CreateEmpty(TestKey);

        resource.Should().BeOfType<LdnbResource>().Which.Groups.Should().BeEmpty();
    }
}
