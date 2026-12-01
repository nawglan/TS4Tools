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
    [InlineData(GameClipEventType.Invalid, 0u)]
    [InlineData(GameClipEventType.Parent, 1u)]
    [InlineData(GameClipEventType.Unparent, 2u)]
    [InlineData(GameClipEventType.Sound, 3u)]
    [InlineData(GameClipEventType.Script, 4u)]
    [InlineData(GameClipEventType.Effect, 5u)]
    [InlineData(GameClipEventType.Visibility, 6u)]
    [InlineData(GameClipEventType.FootPlant, 7u)]
    [InlineData(GameClipEventType.CreateProp, 8u)]
    [InlineData(GameClipEventType.DestroyProp, 9u)]
    [InlineData(GameClipEventType.StopEffect, 10u)]
    [InlineData(GameClipEventType.BlockTransition, 11u)]
    [InlineData(GameClipEventType.Snap, 12u)]
    [InlineData(GameClipEventType.Reaction, 13u)]
    [InlineData(GameClipEventType.DoubleModifierSound, 14u)]
    [InlineData(GameClipEventType.DspInterval, 15u)]
    [InlineData(GameClipEventType.MaterialState, 16u)]
    [InlineData(GameClipEventType.GeometryState, 17u)]
    [InlineData(GameClipEventType.FocusCompatability, 18u)]
    [InlineData(GameClipEventType.SuppressLipSync, 19u)]
    [InlineData(GameClipEventType.Censor, 20u)]
    [InlineData(GameClipEventType.ServerSoundStart, 21u)]
    [InlineData(GameClipEventType.ServerSoundStop, 22u)]
    [InlineData(GameClipEventType.EnableFacialOverlay, 23u)]
    [InlineData(GameClipEventType.FadeObject, 24u)]
    [InlineData(GameClipEventType.AdvanceFlipBook, 3433208315u)]
    [InlineData(GameClipEventType.TimelineScript, 3466999690u)]
    [InlineData(GameClipEventType.ClientLocationCapture, 4151022839u)]
    [InlineData(GameClipEventType.ClientLocationRestore, 271806351u)]
    public void Value_EqualsGameValue(GameClipEventType type, uint value)
    {
        ((uint)type).Should().Be(value);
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
