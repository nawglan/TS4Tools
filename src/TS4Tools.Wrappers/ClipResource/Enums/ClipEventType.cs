// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/ClipEvents.cs lines 629-657

namespace TS4Tools.Wrappers;

/// <summary>
/// Types of events that can occur during animation playback, in the legacy s4pi numbering.
/// </summary>
/// <remarks>
/// <para>
/// This enum keeps the legacy s4pi names and values for plugin compatibility, and <see cref="ClipEvent.TypeId"/> still
/// has this type. Use <see cref="GameClipEventType"/> and <see cref="ClipEvent.GameTypeId"/> for the meaning of a
/// value.
/// </para>
/// <para>
/// The game's own <c>ClipEventType</c> (<c>core.zip</c> <c>native/animation/arb.pyc</c>) agrees with this enum for 0
/// to 6 and 8 to 16. At 7 legacy has a placeholder where the game has <c>FootPlant</c>. Legacy has no
/// <c>GeometryState</c> (17), so from 17 on each legacy name is on a value one too low. The clip bytes use the game's
/// numbering. A survey of the CLIP resources in the game install (issue #147) found geometry state names such as
/// "FoodFlat" at 17, a float in eating and chat clips at 19 (lip sync), one-byte censor states at 20 in breastfeeding
/// clips, and the same sound loops started at 21 and stopped at 22. Each member whose value means something else in
/// the game is marked <see cref="ObsoleteAttribute"/>, and its message names the game member for that value.
/// </para>
/// </remarks>
public enum ClipEventType : uint
{
    /// <summary>Invalid or uninitialized event.</summary>
    Invalid = 0,

    /// <summary>Parent attachment event.</summary>
    Parent = 1,

    /// <summary>Unparent detachment event.</summary>
    UnParent = 2,

    /// <summary>Sound playback event.</summary>
    Sound = 3,

    /// <summary>Script execution event.</summary>
    Script = 4,

    /// <summary>Visual effect event.</summary>
    Effect = 5,

    /// <summary>Visibility change event.</summary>
    Visibility = 6,

    /// <summary>Legacy placeholder for 7. The game's 7 is <see cref="GameClipEventType.FootPlant"/>.</summary>
    [Obsolete("7 is the game's FootPlant event. Use GameClipEventType.FootPlant.")]
    Deprecated6 = 7,

    /// <summary>Create prop event.</summary>
    CreateProp = 8,

    /// <summary>Destroy prop event.</summary>
    DestroyProp = 9,

    /// <summary>Stop effect event.</summary>
    StopEffect = 10,

    /// <summary>Block transition event.</summary>
    BlockTransition = 11,

    /// <summary>Snap/positioning event.</summary>
    Snap = 12,

    /// <summary>Reaction event.</summary>
    Reaction = 13,

    /// <summary>Double modifier sound event.</summary>
    DoubleModifierSound = 14,

    /// <summary>DSP interval event.</summary>
    DspInterval = 15,

    /// <summary>Material state change event.</summary>
    MaterialState = 16,

    /// <summary>Legacy name for 17. The game's 17 is <see cref="GameClipEventType.GeometryState"/>.</summary>
    [Obsolete("17 is the game's GeometryState event. Use GameClipEventType.GeometryState. The game's FocusCompatability is 18.")]
    FocusCompatibility = 17,

    /// <summary>Legacy name for 18. The game's 18 is <see cref="GameClipEventType.FocusCompatability"/>.</summary>
    [Obsolete("18 is the game's FocusCompatability event. Use GameClipEventType.FocusCompatability. The game's SuppressLipSync is 19.")]
    SuppressLipSync = 18,

    /// <summary>Legacy name for 19. The game's 19 is <see cref="GameClipEventType.SuppressLipSync"/>.</summary>
    [Obsolete("19 is the game's SuppressLipSync event. Use GameClipEventType.SuppressLipSync. The game's Censor is 20.")]
    Censor = 19,

    /// <summary>Legacy name for 20. The game's 20 is <see cref="GameClipEventType.Censor"/>.</summary>
    [Obsolete("20 is the game's Censor event. Use GameClipEventType.Censor. The game's ServerSoundStart is 21.")]
    SimulationSoundStart = 20,

    /// <summary>Legacy name for 21. The game's 21 is <see cref="GameClipEventType.ServerSoundStart"/>.</summary>
    [Obsolete("21 is the game's ServerSoundStart event. Use GameClipEventType.ServerSoundStart. The game's ServerSoundStop is 22.")]
    SimulationSoundStop = 21,

    /// <summary>Legacy name for 22. The game's 22 is <see cref="GameClipEventType.ServerSoundStop"/>.</summary>
    [Obsolete("22 is the game's ServerSoundStop event. Use GameClipEventType.ServerSoundStop. The game's EnableFacialOverlay is 23.")]
    EnableFacialOverlay = 22,

    /// <summary>Legacy name for 23. The game's 23 is <see cref="GameClipEventType.EnableFacialOverlay"/>.</summary>
    [Obsolete("23 is the game's EnableFacialOverlay event. Use GameClipEventType.EnableFacialOverlay. The game's FadeObject is 24.")]
    FadeObject = 23,

    /// <summary>Legacy name for 24. The game's 24 is <see cref="GameClipEventType.FadeObject"/>.</summary>
    [Obsolete("24 is the game's FadeObject event. Use GameClipEventType.FadeObject.")]
    DisableObjectHighlight = 24,

    /// <summary>Legacy name for 25. The game's <c>ClipEventType</c> does not name 25.</summary>
    [Obsolete("The game's ClipEventType does not name 25, and legacy's names from 17 on are one value too low.")]
    ThighTargetOffset = 25
}
