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
        e.Sound.Should().Be(new TimelineValueEvent(0x4B));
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
            new TimelineValueEvent(0x99896C65), new TimelineValueEvent(0x7AA3904D), new TimelineValueEvent(0x3CB1DF62));
        e[1].Sound.Should().BeNull();
        e[4].Unknown1.Should().Be(1u);
        e[4].EnableLocomotionVfx.Should().Be(new TimelineLocomotionVfxEvent(0x7B5882D2, 0x870C6333, 0));
        e[7].EnableLocomotionVfx.Should().Be(new TimelineLocomotionVfxEvent(0x9A8E4C97, 0xF4B36EB4, 0));
        e[7].Parent.Should().BeNull();
        e[8].Unknown1.Should().Be(0x16u);
        e[8].Unparent.Should().Be(new TimelineParentEvent(7, 0xEDD7421B, 7, 0, 0));
        e[8].Parent.Should().BeNull();
        resource.SyncPointSchemaOverrides.Should().BeEmpty();
    }

    // The nine resources below are Sims4Studio exports that, with the three above, show all 18 event types.

    [Fact]
    public void Parse_LocomotionAndTerrainEvents_MatchSims4StudioExport()
    {
        // 06AC244F:00000000:445847D3CF728281 (Delta/EP10), version 6. Sims4Studio: two "DisableLocomotionVFXEvent"
        // (U3 0xC34F55FE / 0xA6DAF589, U4 0x63126441, U5 0), "DisableTerrainAlignmentFrameRange" (U3 0x17, U4 0, U5 5)
        // and "MuteLocomotionSoundEvent" (U1 8, U3 0x5B8692A8).
        var e = new TimelineEventsResource(Key, Convert.FromHexString(
            "060000000400000014A1650D0000000000000000FE554FC341641263000014A1650D000000000000000089F5DAA6416412630000" +
            "251E6E980000000000000000170000000000000005000000C2D15A9E0800000000000000A892865B00000000")).EventData;

        e.Select(x => x.TypeName).Should().Equal(
            "DisableLocomotionVFXEvent", "DisableLocomotionVFXEvent", "DisableTerrainAlignmentFrameRange",
            "MuteLocomotionSoundEvent");
        e[0].DisableLocomotionVfx.Should().Be(new TimelineLocomotionVfxEvent(0xC34F55FE, 0x63126441, 0));
        e[1].DisableLocomotionVfx.Should().Be(new TimelineLocomotionVfxEvent(0xA6DAF589, 0x63126441, 0));
        e[0].EnableLocomotionVfx.Should().BeNull();
        e[2].DisableTerrainAlignmentFrameRange.Should().Be(new TimelineTerrainAlignmentFrameRangeEvent(0x17, 0, 5));
        e[3].Unknown1.Should().Be(8u);
        e[3].MuteLocomotionSound.Should().Be(new TimelineValueEvent(0x5B8692A8));
        e[3].UnmuteLocomotionSound.Should().BeNull();
    }

    [Fact]
    public void Parse_ClientLocationEvents_MatchSims4StudioExport()
    {
        // 06AC244F:00000000:CB6E851C1BB5A06A (Delta/EP04). Sims4Studio: "ClientLocationCapture" (U1 0, U3 0xBA03CD08)
        // and "ClientLocationRestore" (U1 0x57, U3 0xBA03CD08).
        var e = new TimelineEventsResource(Key, Convert.FromHexString(
            "0600000002000000F7946BF7000000000000000008CD03BA8F6F3310570000000000000008CD03BA00000000")).EventData;

        e[0].TypeName.Should().Be("ClientLocationCapture");
        e[0].ClientLocationCapture.Should().Be(new TimelineValueEvent(0xBA03CD08));
        e[0].ClientLocationRestore.Should().BeNull();
        e[1].TypeName.Should().Be("ClientLocationRestore");
        e[1].Unknown1.Should().Be(0x57u);
        e[1].ClientLocationRestore.Should().Be(new TimelineValueEvent(0xBA03CD08));
    }

    [Fact]
    public void Parse_OverrideReferenceMotionFrameRange_MatchesSims4StudioExport()
    {
        // 06AC244F:00000000:03C2B08D51B70E94 (Data/Client delta). Sims4Studio: U3 0xC and Floats with 19 zeros.
        byte[] data = Convert.FromHexString("060000000100000072EF2D5B00000000000000000C000000" + new string('0', 152) + "00000000");
        var e = new TimelineEventsResource(Key, data).EventData.Should().ContainSingle().Subject;

        e.TypeName.Should().Be("OverrideReferenceMotionFrameRange");
        var fields = e.OverrideReferenceMotionFrameRange;
        fields.Should().NotBeNull();
        fields!.Unknown3.Should().Be(0xCu);
        fields.Floats.Should().Equal(new float[19]);
        fields.Should().Be(new TimelineReferenceMotionFrameRangeEvent(0xC, new float[19]));
    }

    [Fact]
    public void OverrideReferenceMotionFrameRange_ReadsTheFloatsInFileOrder()
    {
        // Game data has non-zero floats (0.5, 1, 10, ...); no export shows them, so this pins the order only.
        var payload = new byte[80];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 7);
        for (int i = 0; i < 19; i++)
            BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(4 + i * 4), i + 0.5f);

        var fields = new TimelineEvent(TimelineEvent.OverrideReferenceMotionFrameRangeType, 0, 0, payload)
            .OverrideReferenceMotionFrameRange;

        fields!.Unknown3.Should().Be(7u);
        fields.Floats.Should().Equal(Enumerable.Range(0, 19).Select(i => i + 0.5f));
    }

    [Theory]
    // 4D20BA786BA51AAC: "OverrideIKFrameRange" U3 0x1C, U4 1.
    [InlineData("060000000100000003E9482D00000000000000001C0000000100000000000000", "OverrideIKFrameRange", 0u)]
    // 724EFBE5C9F8D389: "TimelineScript" U1 0x16, U3 0x64.
    [InlineData("06000000010000008A37A6CE16000000000000006400000000000000", "TimelineScript", 0x16u)]
    // 2650FEFF55B9CB6B: "AdvanceFlipBook" U1 0x2C.
    [InlineData("0600000001000000FB99A2CC2C0000000000000000000000", "AdvanceFlipBook", 0x2Cu)]
    // 11230C205AEFD449: "EnableDropShadowEvent" U1 0x75.
    [InlineData("0600000001000000FBD672CA750000000000000000000000", "EnableDropShadowEvent", 0x75u)]
    // 43C5944C056BF8FA: "DisableDropShadowEvent" U1 0.
    [InlineData("060000000100000054C01EBA000000000000000000000000", "DisableDropShadowEvent", 0u)]
    // 1866A8986810AD78: "PreFootstepEvent" U1 8.
    [InlineData("0600000001000000AADDF00A080000000000000000000000", "PreFootstepEvent", 8u)]
    public void Parse_SingleEvent_HasTheSims4StudioTypeName(string hex, string typeName, uint unknown1)
    {
        var e = new TimelineEventsResource(Key, Convert.FromHexString(hex)).EventData.Should().ContainSingle().Subject;

        e.TypeName.Should().Be(typeName);
        e.Unknown1.Should().Be(unknown1);
        e.Unknown2.Should().Be(0u);
    }

    [Fact]
    public void Parse_SingleEvents_HaveTheSims4StudioFields()
    {
        new TimelineEventsResource(Key, Convert.FromHexString(
            "060000000100000003E9482D00000000000000001C0000000100000000000000")).EventData[0]
            .OverrideIkFrameRange.Should().Be(new TimelineIkFrameRangeEvent(0x1C, 1));
        new TimelineEventsResource(Key, Convert.FromHexString(
            "06000000010000008A37A6CE16000000000000006400000000000000")).EventData[0]
            .TimelineScript.Should().Be(new TimelineValueEvent(0x64));
    }

    [Fact]
    public void DisableTerrainAlignmentFrameRange_InVersion4_HasOnlyTheFirstField()
    {
        new TimelineEventsResource(Key, Version4Record()).EventData[0]
            .DisableTerrainAlignmentFrameRange.Should().Be(new TimelineTerrainAlignmentFrameRangeEvent(0xF1, null, null));
        new TimelineEventsResource(Key, Version6Record()).EventData[0]
            .DisableTerrainAlignmentFrameRange.Should().Be(new TimelineTerrainAlignmentFrameRangeEvent(0xF1, 0, 0));
    }

    [Fact]
    public void EveryTypeWithAPayloadSize_HasATypeName()
    {
        foreach (uint type in TimelineEventsResource.PayloadSizes.Keys)
            new TimelineEvent(type, 0, 0, ReadOnlyMemory<byte>.Empty).TypeName.Should().NotBeNull();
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
        new TimelineEvent(TimelineEvent.SoundType, 0, 0, four).Sound.Should().Be(new TimelineValueEvent(1));
    }

    [Fact]
    public void ToString_ShowsTheTypedFields_OrThePayloadInHex()
    {
        new TimelineEvent(TimelineEvent.SoundType, 0, 0, new byte[] { 0x4B, 0, 0, 0 }).ToString()
            .Should().Be("Sound: 0, 0, TimelineValueEvent { Unknown3 = 75 }");
        // A hand-made payload that is too short for the typed fields, a type with no payload, and an unknown type.
        new TimelineEvent(TimelineEvent.OverrideIkFrameRangeType, 1, 2, new byte[] { 0xAB, 0xCD }).ToString()
            .Should().Be("OverrideIKFrameRange: 1, 2, payload ABCD");
        new TimelineEvent(TimelineEvent.PreFootstepEventType, 8, 0, Array.Empty<byte>()).ToString()
            .Should().Be("PreFootstepEvent: 8, 0");
        new TimelineEvent(0x12345678, 0, 0, new byte[] { 1 }).ToString().Should().Be("0x12345678: 0, 0, payload 01");
    }

    [Fact]
    public void TypedProperties_AreNullForOtherTypes()
    {
        var resource = new TimelineEventsResource(Key, FiveRecords());

        // Event 2 is an "OverrideIKFrameRange" event (0x2D48E903): U3 0x25, U4 1.
        var e = resource.EventData[2];
        e.TypeName.Should().Be("OverrideIKFrameRange");
        e.OverrideIkFrameRange.Should().Be(new TimelineIkFrameRangeEvent(0x25, 1));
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

        resource.EventData[2].ToString()
            .Should().Be("OverrideIKFrameRange: 0, 0, TimelineIkFrameRangeEvent { Unknown3 = 37, Unknown4 = 1 }");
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
