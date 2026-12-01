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
/// <para>
/// This is the numbering that the event type field of a CLIP resource uses (see <see cref="ClipEvent.GameTypeId"/>).
/// The legacy <see cref="ClipEventType"/> numbers the values from 7 on differently: it has no FootPlant and no
/// GeometryState, so its name for 17 is the game's name for 18, and so on. The legacy members that disagree are
/// obsolete.
/// </para>
/// <para>
/// Evidence (issue #147): a survey of the 0x6B20C4F3 CLIP resources in all 253 Client packages of the game install
/// (347,570 events in all 85,245 clips that have data; the other 1,873 entries are zero-length deletion records).
/// Each payload fits the game's name for its value and not the legacy name.
/// </para>
/// <list type="bullet">
/// <item>17 (1,725 events): a name hash and a state name such as "FoodFlat", "blobShape_1" or "babyOn" (geometry
/// states; legacy says FocusCompatibility).</item>
/// <item>19 (7,532 events): one float, in eating, drinking and chat clips (lip sync; legacy says Censor).</item>
/// <item>20 (74 events): one byte with the values 0, 1, 2, 3, 7 and 8, in breastfeeding, toilet and diaper clips.
/// These are the game's censor states (<c>CENSOREVENT_STATE_OFF</c> 0 to <c>CENSOREVENT_STATE_FACE</c> 8 in
/// <c>arb.pyc</c>; legacy says SimulationSoundStart).</item>
/// <item>21 (276 events) and 22 (434 events): the same sound loop names, for example "treadmill_run_loop", in clips
/// that start and stop a machine (legacy says SimulationSoundStop and EnableFacialOverlay).</item>
/// <item>24 (1,044 events): a name hash, 0 or 1, and a short time (fade an object out or in; legacy says
/// DisableObjectHighlight).</item>
/// <item>7 does not occur, so the game's FootPlant cannot be checked from the bytes.</item>
/// <item>25, 28, 29, 30, 33 and 38 also occur. The game's <c>ClipEventType</c> does not name them.</item>
/// </list>
/// <para>
/// The legacy names from 17 on are one value too low, so they cannot be right for these bytes.
/// </para>
/// </remarks>
public enum GameClipEventType : uint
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
