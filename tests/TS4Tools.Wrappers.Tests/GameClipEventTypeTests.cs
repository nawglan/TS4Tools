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
        // The enum is internal, so the cases pass its values as uint.
        type.Should().Be(value);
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
