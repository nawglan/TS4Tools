using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Pins <see cref="GameClipEventType"/> to the game's <c>ClipEventType</c> (core/native/animation/arb.pyc in
/// Data/Simulation/Gameplay/core.zip) and checks that the <see cref="TimelineEvent"/> constants agree with it.
/// </summary>
public class GameClipEventTypeTests
{
    [Theory]
    [InlineData((uint)GameClipEventType.Invalid, 0u)]
    [InlineData((uint)GameClipEventType.Parent, 1u)]
    [InlineData((uint)GameClipEventType.Unparent, 2u)]
    [InlineData((uint)GameClipEventType.Sound, 3u)]
    [InlineData((uint)GameClipEventType.Script, 4u)]
    [InlineData((uint)GameClipEventType.Effect, 5u)]
    [InlineData((uint)GameClipEventType.Visibility, 6u)]
    [InlineData((uint)GameClipEventType.FootPlant, 7u)]
    [InlineData((uint)GameClipEventType.CreateProp, 8u)]
    [InlineData((uint)GameClipEventType.DestroyProp, 9u)]
    [InlineData((uint)GameClipEventType.StopEffect, 10u)]
    [InlineData((uint)GameClipEventType.BlockTransition, 11u)]
    [InlineData((uint)GameClipEventType.Snap, 12u)]
    [InlineData((uint)GameClipEventType.Reaction, 13u)]
    [InlineData((uint)GameClipEventType.DoubleModifierSound, 14u)]
    [InlineData((uint)GameClipEventType.DspInterval, 15u)]
    [InlineData((uint)GameClipEventType.MaterialState, 16u)]
    [InlineData((uint)GameClipEventType.GeometryState, 17u)]
    [InlineData((uint)GameClipEventType.FocusCompatability, 18u)]
    [InlineData((uint)GameClipEventType.SuppressLipSync, 19u)]
    [InlineData((uint)GameClipEventType.Censor, 20u)]
    [InlineData((uint)GameClipEventType.ServerSoundStart, 21u)]
    [InlineData((uint)GameClipEventType.ServerSoundStop, 22u)]
    [InlineData((uint)GameClipEventType.EnableFacialOverlay, 23u)]
    [InlineData((uint)GameClipEventType.FadeObject, 24u)]
    [InlineData((uint)GameClipEventType.AdvanceFlipBook, 3433208315u)]
    [InlineData((uint)GameClipEventType.TimelineScript, 3466999690u)]
    [InlineData((uint)GameClipEventType.ClientLocationCapture, 4151022839u)]
    [InlineData((uint)GameClipEventType.ClientLocationRestore, 271806351u)]
    public void Value_EqualsGameValue(uint type, uint value)
    {
        type.Should().Be(value);
    }

    // Each legacy member whose value means something else in the game, and the game member for that value. The clip
    // bytes use the game's numbering: see the remarks of GameClipEventType for the survey of the game install.
    [Theory]
    [InlineData("Deprecated6", GameClipEventType.FootPlant)]
    [InlineData("FocusCompatibility", GameClipEventType.GeometryState)]
    [InlineData("SuppressLipSync", GameClipEventType.FocusCompatability)]
    [InlineData("Censor", GameClipEventType.SuppressLipSync)]
    [InlineData("SimulationSoundStart", GameClipEventType.Censor)]
    [InlineData("SimulationSoundStop", GameClipEventType.ServerSoundStart)]
    [InlineData("EnableFacialOverlay", GameClipEventType.ServerSoundStop)]
    [InlineData("FadeObject", GameClipEventType.EnableFacialOverlay)]
    [InlineData("DisableObjectHighlight", GameClipEventType.FadeObject)]
    public void LegacyMember_ThatDisagreesWithTheGame_IsObsoleteAndNamesTheGameMember(string legacyName, GameClipEventType gameMember)
    {
        var field = typeof(ClipEventType).GetField(legacyName)!;
        var obsolete = field.GetCustomAttributes<ObsoleteAttribute>(false).Single();

        // The legacy value is unchanged: it is the same stored value as the game member.
        ((uint)field.GetValue(null)!).Should().Be((uint)gameMember);
        obsolete.Message.Should().Contain($"GameClipEventType.{gameMember}");
    }

    [Fact]
    public void LegacyThighTargetOffset_IsObsolete_BecauseTheGameDoesNotName25()
    {
        var field = typeof(ClipEventType).GetField("ThighTargetOffset")!;

        ((uint)field.GetValue(null)!).Should().Be(25u);
        field.IsDefined(typeof(ObsoleteAttribute), false).Should().BeTrue();
        Enum.IsDefined((GameClipEventType)25u).Should().BeFalse();
    }

    [Fact]
    public void LegacyMembers_ThatAgreeWithTheGame_AreNotObsolete()
    {
        var obsolete = typeof(ClipEventType).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsDefined(typeof(ObsoleteAttribute), false))
            .Select(f => (uint)f.GetValue(null)!)
            .ToList();

        obsolete.Should().BeEquivalentTo([7u, 17u, 18u, 19u, 20u, 21u, 22u, 23u, 24u, 25u]);
        foreach (uint value in Enum.GetValues<ClipEventType>().Select(v => (uint)v).Except(obsolete))
            Enum.IsDefined((GameClipEventType)value).Should().BeTrue($"the game names {value}");
    }

    [Theory]
    [InlineData(7u, GameClipEventType.FootPlant)]
    [InlineData(17u, GameClipEventType.GeometryState)]
    [InlineData(19u, GameClipEventType.SuppressLipSync)]
    [InlineData(20u, GameClipEventType.Censor)]
    public void GameTypeId_IsTheStoredTypeInTheGameNumbering(uint stored, GameClipEventType expected)
    {
        var evt = new ClipEventUnknown((ClipEventType)stored, 1);

        evt.GameTypeId.Should().Be(expected);
        ((uint)evt.TypeId).Should().Be(stored);
    }

    [Fact]
    public void GameNumberingOverloads_AreTheSameStoredValue()
    {
        byte[] data = new byte[13];

        var created = ClipEvent.Create(GameClipEventType.Censor, 13, data, 0);
        var legacy = ClipEvent.Create((ClipEventType)GameClipEventType.Censor, 13, data, 0);
        var unknown = new ClipEventUnknown(GameClipEventType.GeometryState, 2);

        created.TypeId.Should().Be(legacy.TypeId);
        created.GameTypeId.Should().Be(GameClipEventType.Censor);
        ((uint)unknown.TypeId).Should().Be(17u);
        unknown.Data.Should().HaveCount(2);

        var lipSync = ClipEvent.Create(GameClipEventType.SuppressLipSync, 16, new byte[28], 0);
        lipSync.Should().BeOfType<ClipEventCensor>("the legacy reader of type 19 is chosen by value");
    }

    [Fact]
    public void ClipEventCensor_KeepsTheLegacyType19_WhichIsTheGamesSuppressLipSync()
    {
        var evt = new ClipEventCensor();

        ((uint)evt.TypeId).Should().Be(19u);
        evt.GameTypeId.Should().Be(GameClipEventType.SuppressLipSync);
    }

    [Fact]
    public void GameCensorEvent_WithItsOneByteState_IsKeptAsRawBytes()
    {
        // Type 20 (the game's Censor) with a 1-byte state, as in the game's breastfeeding clips. The legacy censor
        // reader (one float on type 19) must not take it, so the byte is kept exactly.
        byte[] data = new byte[13];
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(8), 3.5f);
        data[12] = 1; // CENSOREVENT_STATE_TORSO

        var evt = ClipEvent.Create((ClipEventType)GameClipEventType.Censor, 13, data, 0);

        evt.Should().BeOfType<ClipEventUnknown>();
        evt.GameTypeId.Should().Be(GameClipEventType.Censor);
        ((ClipEventUnknown)evt).Data.Should().Equal([(byte)1]);
    }

    [Fact]
    public void TimelineEventConstants_AgreeWithTheGame()
    {
        TimelineEvent.ParentType.Should().Be((uint)GameClipEventType.Parent);
        TimelineEvent.UnparentType.Should().Be((uint)GameClipEventType.Unparent);
        TimelineEvent.SoundType.Should().Be((uint)GameClipEventType.Sound);
        TimelineEvent.ScriptType.Should().Be((uint)GameClipEventType.Script);
        TimelineEvent.AdvanceFlipBookType.Should().Be((uint)GameClipEventType.AdvanceFlipBook);
        TimelineEvent.TimelineScriptType.Should().Be((uint)GameClipEventType.TimelineScript);
        TimelineEvent.ClientLocationCaptureType.Should().Be((uint)GameClipEventType.ClientLocationCapture);
        TimelineEvent.ClientLocationRestoreType.Should().Be((uint)GameClipEventType.ClientLocationRestore);
    }
}
