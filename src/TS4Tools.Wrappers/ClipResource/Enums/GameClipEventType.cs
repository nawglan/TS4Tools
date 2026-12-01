// Source: no legacy s4pi equivalent. The values are the game's ClipEventType in core/native/animation/arb.pyc in
// Data/Simulation/Gameplay/core.zip; the legacy numbering is ClipEventType.cs (from
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/ClipEvents.cs lines 629-657).

namespace TS4Tools.Wrappers;

/// <summary>
/// The game's names for clip event types. Source: <c>ClipEventType</c> in <c>core/native/animation/arb.pyc</c> in
/// <c>Data/Simulation/Gameplay/core.zip</c>. Values 0 to 24 are small numbers and the last four are hashes. The game
/// does not name the other event types that appear in game data (for example 0x07807B9D); see
/// <see cref="TimelineEvent.TypeName"/> for those.
/// </summary>
/// <remarks>
/// This is not <see cref="ClipEventType"/>: that enum is ported from the legacy s4pi wrapper and numbers the values
/// from 7 on differently (it has no FootPlant and no GeometryState, so its 17 is the game's 18, and so on). The
/// wrappers keep the legacy enum because the legacy code reads clip events with it. This enum stays internal until a
/// check of the clip bytes shows which numbering they use (issue #147): two public enums with the same member names and
/// different numbers would let a caller mix them up without a compiler error.
/// </remarks>
internal enum GameClipEventType : uint
{
    /// <summary>The game's <c>Invalid</c> (0).</summary>
    Invalid = 0,
    /// <summary>The game's <c>Parent</c> (1).</summary>
    Parent = 1,
    /// <summary>The game's <c>Unparent</c> (2).</summary>
    Unparent = 2,
    /// <summary>The game's <c>Sound</c> (3).</summary>
    Sound = 3,
    /// <summary>The game's <c>Script</c> (4).</summary>
    Script = 4,
    /// <summary>The game's <c>Effect</c> (5).</summary>
    Effect = 5,
    /// <summary>The game's <c>Visibility</c> (6).</summary>
    Visibility = 6,
    /// <summary>The game's <c>FootPlant</c> (7).</summary>
    FootPlant = 7,
    /// <summary>The game's <c>CreateProp</c> (8).</summary>
    CreateProp = 8,
    /// <summary>The game's <c>DestroyProp</c> (9).</summary>
    DestroyProp = 9,
    /// <summary>The game's <c>StopEffect</c> (10).</summary>
    StopEffect = 10,
    /// <summary>The game's <c>BlockTransition</c> (11).</summary>
    BlockTransition = 11,
    /// <summary>The game's <c>Snap</c> (12).</summary>
    Snap = 12,
    /// <summary>The game's <c>Reaction</c> (13).</summary>
    Reaction = 13,
    /// <summary>The game's <c>DoubleModifierSound</c> (14).</summary>
    DoubleModifierSound = 14,
    /// <summary>The game's <c>DspInterval</c> (15).</summary>
    DspInterval = 15,
    /// <summary>The game's <c>MaterialState</c> (16).</summary>
    MaterialState = 16,
    /// <summary>The game's <c>GeometryState</c> (17).</summary>
    GeometryState = 17,
    /// <summary>The game's <c>FocusCompatability</c> (18).</summary>
    FocusCompatability = 18,
    /// <summary>The game's <c>SuppressLipSync</c> (19).</summary>
    SuppressLipSync = 19,
    /// <summary>The game's <c>Censor</c> (20).</summary>
    Censor = 20,
    /// <summary>The game's <c>ServerSoundStart</c> (21).</summary>
    ServerSoundStart = 21,
    /// <summary>The game's <c>ServerSoundStop</c> (22).</summary>
    ServerSoundStop = 22,
    /// <summary>The game's <c>EnableFacialOverlay</c> (23).</summary>
    EnableFacialOverlay = 23,
    /// <summary>The game's <c>FadeObject</c> (24).</summary>
    FadeObject = 24,
    /// <summary>The game's <c>AdvanceFlipBook</c> (3433208315).</summary>
    AdvanceFlipBook = 0xCCA299FB,
    /// <summary>The game's <c>TimelineScript</c> (3466999690).</summary>
    TimelineScript = 0xCEA6378A,
    /// <summary>The game's <c>ClientLocationCapture</c> (4151022839).</summary>
    ClientLocationCapture = 0xF76B94F7,
    /// <summary>The game's <c>ClientLocationRestore</c> (271806351).</summary>
    ClientLocationRestore = 0x10336F8F,
}
