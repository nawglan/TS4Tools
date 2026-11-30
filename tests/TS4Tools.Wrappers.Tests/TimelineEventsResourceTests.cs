using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="TimelineEventsResource"/> (0x06AC244F).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and does not name the type (it is not in Extensions.txt).
/// - Layout verified against all 4,205 game resources (versions 4, 5 and 6): uint32 version, uint32 eventCount,
///   eventCount * (uint32 type, uint32 unknown1, uint32 unknown2, payload of a fixed length per type), uint32
///   overrideCount, overrideCount * (uint64 baseSyncPointSchema, and when it is not 0: uint32 pointCount, pointCount *
///   (uint32, float, float)).
/// - The literals below are real resources (named in each comment). The override of 2C68A2109419B0DF refers to
///   the sync point schema 2D277213:00000000:2640942F73C87153, whose single target is 0xF0010B13 with timecode 0.5.
/// - The names come from Sims4Studio exports (TimelineEventsResource) of 0048178E2BE00F76, 00A61BB6B5C9CAC4 and
///   0599623C4B13EC9D (NineRecords below); the export tests check the values those exports show.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class TimelineEventsResourceTests
{
    private static readonly ResourceKey Key = new(TimelineEventsResource.TypeId, 0, 0x434142521A77BD00);

    /// <summary>06AC244F:00000000:0048178E2BE00F76 (Data/Client delta), version 6, 28 bytes: one sound event.</summary>
    private static byte[] SoundEvent() =>
        Convert.FromHexString("06000000010000000300000000000000000000004B00000000000000");

    /// <summary>06AC244F:00000000:00A61BB6B5C9CAC4 (Data/Client delta), version 6, 96 bytes: two script events, one override.</summary>
    private static byte[] ScriptEventsAndOverride() => Convert.FromHexString(
        "0600000002000000040000000000000000000000470000005CCB00CE0000A0410400000027000000000000001F000000A831BA9200000000" +
        "010000000A0BA4F6BD71468902000000B8C288EA6766A63FABAAAA3EE3F6FFE356551540ABAA2A3F");

    [Fact]
    public void Parse_SoundEvent_MatchesSims4StudioExport()
    {
        // Sims4Studio: Version 6, EventData [{Type "Sound", U1 0, U2 0, U3 0x4B}], SyncPointSchemaOverrides [].
        var resource = new TimelineEventsResource(Key, SoundEvent());

        resource.Version.Should().Be(6u);
        var e = resource.EventData.Should().ContainSingle().Subject;
        e.Type.Should().Be(TimelineEvent.SoundType);
        e.Unknown1.Should().Be(0u);
        e.Unknown2.Should().Be(0u);
        e.Sound.Should().Be(new TimelineSoundEvent(0x4B));
        e.Script.Should().BeNull();
        e.Parent.Should().BeNull();
        resource.SyncPointSchemaOverrides.Should().BeEmpty();
    }

    [Fact]
    public void Parse_ScriptEventsAndOverride_MatchSims4StudioExport()
    {
        // Sims4Studio: two "Script" events (U1 0, U2 0, U3 0x47, U4 0xCE00CB5C, U5 20) and (U1 0x27, U2 0, U3 0x1F,
        // U4 0x92BA31A8, U5 0), and one override of schema 0x894671BDF6A40B0A with two points.
        var data = ScriptEventsAndOverride();
        data.Should().HaveCount(96);

        var resource = new TimelineEventsResource(Key, data);

        resource.EventData.Should().HaveCount(2);
        resource.EventData.Select(e => e.Type).Should().Equal(TimelineEvent.ScriptType, TimelineEvent.ScriptType);
        resource.EventData[0].Unknown1.Should().Be(0u);
        resource.EventData[0].Unknown2.Should().Be(0u);
        resource.EventData[0].Script.Should().Be(new TimelineScriptEvent(0x47, 0xCE00CB5C, 20f));
        resource.EventData[0].Sound.Should().BeNull();
        resource.EventData[1].Unknown1.Should().Be(0x27u);
        resource.EventData[1].Unknown2.Should().Be(0u);
        resource.EventData[1].Script.Should().Be(new TimelineScriptEvent(0x1F, 0x92BA31A8, 0f));
        var o = resource.SyncPointSchemaOverrides.Should().ContainSingle().Subject;
        o.BaseSyncPointSchema.Should().Be(0x894671BDF6A40B0AUL);
        o.Overrides.Should().Equal(
            new SyncPoint(0xEA88C2B8, BitConverter.UInt32BitsToSingle(0x3FA66667), 1f / 3),   // 1.30000007 in the export
            new SyncPoint(0xE3FFF6E3, BitConverter.UInt32BitsToSingle(0x40155556), 2f / 3));
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_NineEvents_MatchSims4StudioExport()
    {
        // 06AC244F:00000000:0599623C4B13EC9D is the resource of NineRecords(). Sims4Studio: "Parent" (U1 0, U2 0, U3 4,
        // U4 0xCAB05D80, U5..U7 0), three "UnmuteLocomotionSoundEvent" (U3 0x99896C65, 0x7AA3904D, 0x3CB1DF62), four
        // "EnableLocomotionVFXEvent" (U1 1, U2 0, U3/U4 two uint32, U5 0) and "Unparent" (U1 0x16, U3 7,
        // U4 0xEDD7421B, U5 7, U6 0, U7 0).
        var resource = new TimelineEventsResource(Key, NineRecords());
        var e = resource.EventData;

        e.Select(x => x.Type).Should().Equal(
            TimelineEvent.ParentType,
            TimelineEvent.UnmuteLocomotionSoundEventType, TimelineEvent.UnmuteLocomotionSoundEventType,
            TimelineEvent.UnmuteLocomotionSoundEventType,
            TimelineEvent.EnableLocomotionVfxEventType, TimelineEvent.EnableLocomotionVfxEventType,
            TimelineEvent.EnableLocomotionVfxEventType, TimelineEvent.EnableLocomotionVfxEventType,
            TimelineEvent.UnparentType);
        e[0].Parent.Should().Be(new TimelineParentEvent(4, 0xCAB05D80, 0, 0, 0));
        e[0].Unparent.Should().BeNull();
        e.Skip(1).Take(3).Select(x => x.UnmuteLocomotionSound).Should().Equal(
            new TimelineSoundEvent(0x99896C65), new TimelineSoundEvent(0x7AA3904D), new TimelineSoundEvent(0x3CB1DF62));
        e[1].Sound.Should().BeNull();
        e[4].Unknown1.Should().Be(1u);
        e[4].EnableLocomotionVfx.Should().Be(new TimelineEnableLocomotionVfxEvent(0x7B5882D2, 0x870C6333, 0));
        e[7].EnableLocomotionVfx.Should().Be(new TimelineEnableLocomotionVfxEvent(0x9A8E4C97, 0xF4B36EB4, 0));
        e[7].Parent.Should().BeNull();
        e[8].Unknown1.Should().Be(0x16u);
        e[8].Unparent.Should().Be(new TimelineParentEvent(7, 0xEDD7421B, 7, 0, 0));
        e[8].Parent.Should().BeNull();
        resource.SyncPointSchemaOverrides.Should().BeEmpty();
    }

    [Fact]
    public void TypedProperties_OfAShortHandMadePayload_AreNull()
    {
        byte[] four = [1, 0, 0, 0];

        new TimelineEvent(TimelineEvent.ParentType, 0, 0, four).Parent.Should().BeNull();
        new TimelineEvent(TimelineEvent.UnparentType, 0, 0, four).Unparent.Should().BeNull();
        new TimelineEvent(TimelineEvent.ScriptType, 0, 0, four).Script.Should().BeNull();
        new TimelineEvent(TimelineEvent.EnableLocomotionVfxEventType, 0, 0, four).EnableLocomotionVfx.Should().BeNull();
        new TimelineEvent(TimelineEvent.SoundType, 0, 0, Array.Empty<byte>()).Sound.Should().BeNull();
        new TimelineEvent(TimelineEvent.SoundType, 0, 0, four).Sound.Should().Be(new TimelineSoundEvent(1));
    }

    [Fact]
    public void ToString_ShowsTheTypedFields_OrThePayloadInHex()
    {
        new TimelineEvent(TimelineEvent.SoundType, 0, 0, new byte[] { 0x4B, 0, 0, 0 }).ToString()
            .Should().Be("0x00000003: 0, 0, Sound TimelineSoundEvent { Unknown3 = 75 }");
        new TimelineEvent(0x2D48E903, 1, 2, new byte[] { 0xAB, 0xCD }).ToString()
            .Should().Be("0x2D48E903: 1, 2, payload ABCD");
    }

    [Fact]
    public void TypedProperties_AreNullForOtherTypes()
    {
        var resource = new TimelineEventsResource(Key, FiveRecords());

        // Event 2 has type 0x2D48E903, which no export names.
        var e = resource.EventData[2];
        e.Parent.Should().BeNull();
        e.Unparent.Should().BeNull();
        e.Sound.Should().BeNull();
        e.Script.Should().BeNull();
        e.UnmuteLocomotionSound.Should().BeNull();
        e.EnableLocomotionVfx.Should().BeNull();
    }

    /// <summary>06AC244F:00000000:434142521A77BD00 (Delta/EP07), version 6, 144 bytes: types 4, 4, 0x2D48E903, 1, 1.</summary>
    private static byte[] FiveRecords() => Convert.FromHexString(
        "060000000500000004000000000000000000000068000000A831BA925C8FA2BF040000000000000000000000680000005CCB00CE0E2DC23F" +
        "03E9482D000000000000000025000000010000000100000000000000000000000C000000751F9F25000000000000000000000000010000000F" +
        "000000000000000B0000003233B3A500000000000000000000000000000000");

    private const int EventCountOffset = 4;
    private const int FirstTypeOffset = 8;
    private const int OverrideCountOffset = 140;

    /// <summary>06AC244F:00000000:0599623C4B13EC9D (Delta/EP10), version 6, 212 bytes, 9 events of 4 types.</summary>
    private static byte[] NineRecords() => Convert.FromHexString(
        "060000000900000001000000000000000000000004000000805DB0CA0000000000000000000000009D7B80070000000000000000656C8999" +
        "9D7B800700000000000000004D90A37A9D7B8007000000000000000062DFB13CD164D8F60100000000000000D282587B33630C870000D164" +
        "D8F60100000000000000D282587BCD7858040000D164D8F601000000000000001172821E8E7A22E80000D164D8F60100000000000000974C" +
        "8E9AB46EB3F40000020000001600000000000000070000001B42D7ED07000000000000000000000000000000");

    /// <summary>06AC244F:00000000:2C68A2109419B0DF (Delta/EP06), version 6, 36 bytes: no event, one sync point schema override.</summary>
    private static byte[] OneSyncPointSet() =>
        Convert.FromHexString("0600000000000000010000005371C8732F94402601000000130B01F08988883E0000003F");

    /// <summary>06AC244F:00000000:19F086F375D890A3 (EP19), version 6, 68 bytes: an override whose schema id is 0.</summary>
    private static byte[] ZeroSchemaInstance() => Convert.FromHexString(
        "0600000002000000040000000000000000000000420000005CCB00CE0000A04104000000000000000000000042000000A831BA9200000000" +
        "010000000000000000000000");

    /// <summary>06AC244F:00000000:175C43B6121506F8 (GP09 full build), version 4, 28 bytes: one 0x986E1E25 event.</summary>
    private static byte[] Version4Record() =>
        Convert.FromHexString("0400000001000000251E6E980000000000000000F100000000000000");

    /// <summary>The same resource in Delta/GP09, version 6, 36 bytes: the 0x986E1E25 payload is 12 bytes.</summary>
    private static byte[] Version6Record() =>
        Convert.FromHexString("0600000001000000251E6E980000000000000000F1000000000000000000000000000000");

    [Fact]
    public void Parse_FiveEvents_ReadsTypesHeadersAndPayloads()
    {
        var data = FiveRecords();
        data.Should().HaveCount(144);

        var resource = new TimelineEventsResource(Key, data);

        resource.IsEmpty.Should().BeFalse();
        resource.Version.Should().Be(6u);
        resource.EventData.Select(r => r.Type).Should().Equal(4u, 4u, 0x2D48E903u, 1u, 1u);
        resource.EventData[0].Unknown1.Should().Be(0u);
        resource.EventData[0].Payload.ToArray().Should().Equal(Convert.FromHexString("68000000A831BA925C8FA2BF"));
        resource.EventData[2].Payload.ToArray().Should().Equal(Convert.FromHexString("2500000001000000"));
        resource.EventData[4].Unknown1.Should().Be(0x0Fu);
        resource.EventData[4].Unknown2.Should().Be(0u);
        resource.EventData[4].Payload.Length.Should().Be(20);
        resource.SyncPointSchemaOverrides.Should().BeEmpty();
    }

    [Fact]
    public void Parse_NineEvents_ReadsTheTenByteAndFourByteTypes()
    {
        var resource = new TimelineEventsResource(Key, NineRecords());

        resource.EventData.Should().HaveCount(9);
        resource.EventData.Select(r => r.Type).Should().Equal(
            1u, 0x07807B9Du, 0x07807B9Du, 0x07807B9Du, 0xF6D864D1u, 0xF6D864D1u, 0xF6D864D1u, 0xF6D864D1u, 2u);
        resource.EventData[1].Payload.ToArray().Should().Equal(Convert.FromHexString("656C8999"));
        resource.EventData[4].Unknown1.Should().Be(1u);
        resource.EventData[4].Payload.ToArray().Should().Equal(Convert.FromHexString("D282587B33630C870000"));
        resource.EventData[8].Unknown1.Should().Be(0x16u);
        resource.SyncPointSchemaOverrides.Should().BeEmpty();
    }

    [Fact]
    public void Event_Equality_ComparesThePayloadByContent()
    {
        var a = new TimelineEvent(3, 1, 2, new byte[] { 1, 2, 3, 4 });
        var sameBytes = new TimelineEvent(3, 1, 2, new byte[] { 1, 2, 3, 4 });
        var otherBytes = new TimelineEvent(3, 1, 2, new byte[] { 1, 2, 3, 5 });
        var otherType = new TimelineEvent(4, 1, 2, new byte[] { 1, 2, 3, 4 });

        a.Should().Be(sameBytes);
        (a == sameBytes).Should().BeTrue();
        a.GetHashCode().Should().Be(sameBytes.GetHashCode());
        a.Should().NotBe(otherBytes);
        a.Should().NotBe(otherType);
    }

    [Fact]
    public void Events_OfTwoParsesOfTheSameData_AreEqual()
    {
        var first = new TimelineEventsResource(Key, FiveRecords());
        var second = new TimelineEventsResource(Key, FiveRecords());

        first.EventData.Should().Equal(second.EventData);
    }

    [Fact]
    public void PayloadSizes_AreNotMutable()
    {
        var sizes = (IDictionary<uint, int>)TimelineEventsResource.PayloadSizes;

        sizes.Invoking(d => d[1] = 99).Should().Throw<NotSupportedException>();
        sizes.Invoking(d => d.Add(0xDEADBEEF, 1)).Should().Throw<NotSupportedException>();
        TimelineEventsResource.PayloadSizes[1].Should().Be(20);
    }

    [Fact]
    public void Parse_SyncPointSchemaOverride_ReadsSchemaAndPoints()
    {
        var resource = new TimelineEventsResource(Key, OneSyncPointSet());

        resource.EventData.Should().BeEmpty();
        resource.SyncPointSchemaOverrides.Should().HaveCount(1);
        resource.SyncPointSchemaOverrides[0].BaseSyncPointSchema.Should().Be(0x2640942F73C87153UL);
        resource.SyncPointSchemaOverrides[0].Overrides.Should().Equal(
            new SyncPoint(0xF0010B13, BitConverter.UInt32BitsToSingle(0x3E888889), 0.5f));
    }

    [Fact]
    public void Parse_ZeroSchemaInstance_HasNoPointList()
    {
        var resource = new TimelineEventsResource(Key, ZeroSchemaInstance());

        resource.EventData.Should().HaveCount(2);
        resource.EventData[0].Payload.ToArray().Should().Equal(Convert.FromHexString("420000005CCB00CE0000A041"));
        resource.SyncPointSchemaOverrides.Should().ContainSingle();
        resource.SyncPointSchemaOverrides[0].BaseSyncPointSchema.Should().Be(0UL);
        resource.SyncPointSchemaOverrides[0].Overrides.Should().BeEmpty();
    }

    [Fact]
    public void Parse_VersionDependentType_HasFourBytesInVersion4AndTwelveLater()
    {
        var v4 = new TimelineEventsResource(Key, Version4Record());
        var v6 = new TimelineEventsResource(Key, Version6Record());

        v4.EventData.Should().ContainSingle().Which.Type.Should().Be(TimelineEventsResource.VersionDependentType);
        v4.EventData[0].Payload.ToArray().Should().Equal(Convert.FromHexString("F1000000"));
        v6.EventData[0].Payload.ToArray().Should().Equal(Convert.FromHexString("F10000000000000000000000"));
        TimelineEventsResource.GetPayloadSize(TimelineEventsResource.VersionDependentType, 4).Should().Be(4);
        TimelineEventsResource.GetPayloadSize(TimelineEventsResource.VersionDependentType, 5).Should().Be(12);
        TimelineEventsResource.GetPayloadSize(0x12345678, 6).Should().BeNull();
    }

    [Fact]
    public void Parse_VersionDependentType_WrongVersionForLength_IsRefused()
    {
        // The version 6 bytes read as version 4 leave 8 bytes over; the version 4 bytes read as version 6 run short.
        var v6AsV4 = Version6Record();
        BinaryPrimitives.WriteUInt32LittleEndian(v6AsV4, 4);
        var v4AsV6 = Version4Record();
        BinaryPrimitives.WriteUInt32LittleEndian(v4AsV6, 6);

        ((Action)(() => _ = new TimelineEventsResource(Key, v6AsV4))).Should().Throw<ResourceFormatException>();
        ((Action)(() => _ = new TimelineEventsResource(Key, v4AsV6))).Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Event_ToString_ShowsTypeAndPayloadInHex()
    {
        var resource = new TimelineEventsResource(Key, FiveRecords());

        resource.EventData[2].ToString().Should().Be("0x2D48E903: 0, 0, payload 2500000001000000");
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var data in new[] { FiveRecords(), NineRecords(), OneSyncPointSet(), ZeroSchemaInstance(), Version4Record() })
            new TimelineEventsResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var resource = new TimelineEventsResource(Key, ReadOnlyMemory<byte>.Empty);

        resource.IsEmpty.Should().BeTrue();
        resource.Version.Should().Be(0u);
        resource.EventData.Should().BeEmpty();
        resource.SyncPointSchemaOverrides.Should().BeEmpty();
        resource.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(7u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = FiveRecords();
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new TimelineEventsResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_UnknownType_IsRefused()
    {
        var data = FiveRecords();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(FirstTypeOffset), 5);

        var act = () => new TimelineEventsResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*type 0x00000005*");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(7)]      // event count truncated
    [InlineData(19)]     // event header truncated
    [InlineData(25)]     // payload truncated
    [InlineData(140)]    // no override count
    [InlineData(143)]
    public void Parse_Truncated_IsRefused(int length)
    {
        var act = () => new TimelineEventsResource(Key, FiveRecords().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(20)]     // schema id truncated
    [InlineData(23)]     // point count truncated
    [InlineData(35)]     // point truncated
    public void Parse_TruncatedSyncPointSchemaOverride_IsRefused(int length)
    {
        var act = () => new TimelineEventsResource(Key, OneSyncPointSet().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. FiveRecords(), 0];

        var act = () => new TimelineEventsResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(EventCountOffset, 6u)]
    [InlineData(EventCountOffset, 0x15555556u)]   // count * 12 overflows 32 bits
    [InlineData(EventCountOffset, 0xFFFFFFFFu)]
    [InlineData(OverrideCountOffset, 1u)]
    [InlineData(OverrideCountOffset, 0xFFFFFFFFu)]
    public void Parse_CountLargerThanData_IsRefused(int offset, uint count)
    {
        var data = FiveRecords();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new TimelineEventsResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(2u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_PointCountLargerThanData_IsRefused(uint count)
    {
        var data = OneSyncPointSet();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), count);

        var act = () => new TimelineEventsResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        TimelineEventsResource.TypeId.Should().Be(0x06AC244F);
        registry.GetWrapperType(TimelineEventsResource.TypeId).Should().Be<TimelineEventsResourceFactory>();

        var data = FiveRecords();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<TimelineEventsResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new TimelineEventsResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<TimelineEventsResource>().Which.IsEmpty.Should().BeTrue();
    }
}
