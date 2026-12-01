using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// The payload of a "Parent" or "Unparent" timeline event (Sims4Studio <c>U3</c> to <c>U7</c>): five uint32 values.
/// The meaning of the values is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Unknown4">Sims4Studio <c>U4</c>.</param>
/// <param name="Unknown5">Sims4Studio <c>U5</c>.</param>
/// <param name="Unknown6">Sims4Studio <c>U6</c>.</param>
/// <param name="Unknown7">Sims4Studio <c>U7</c>.</param>
public readonly record struct TimelineParentEvent(uint Unknown3, uint Unknown4, uint Unknown5, uint Unknown6, uint Unknown7);

/// <summary>
/// The payload of a timeline event type that holds one uint32 value (Sims4Studio <c>U3</c>): "Sound",
/// "MuteLocomotionSoundEvent", "UnmuteLocomotionSoundEvent", "ClientLocationCapture", "ClientLocationRestore" and
/// "TimelineScript". The meaning of the value is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
public readonly record struct TimelineValueEvent(uint Unknown3);

/// <summary>
/// The payload of a "Script" timeline event (Sims4Studio <c>U3</c> to <c>U5</c>): two uint32 values and a float.
/// The meaning of the values is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Unknown4">Sims4Studio <c>U4</c>.</param>
/// <param name="Unknown5">Sims4Studio <c>U5</c>: a float (for example 20).</param>
public readonly record struct TimelineScriptEvent(uint Unknown3, uint Unknown4, float Unknown5);

/// <summary>
/// The payload of an "EnableLocomotionVFXEvent" or "DisableLocomotionVFXEvent" timeline event (Sims4Studio <c>U3</c>
/// to <c>U5</c>): two uint32 values and a uint16. The meaning of the values is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Unknown4">Sims4Studio <c>U4</c>.</param>
/// <param name="Unknown5">Sims4Studio <c>U5</c>: a uint16.</param>
public readonly record struct TimelineLocomotionVfxEvent(uint Unknown3, uint Unknown4, ushort Unknown5);

/// <summary>
/// The payload of a "DisableTerrainAlignmentFrameRange" timeline event (Sims4Studio <c>U3</c> to <c>U5</c>): three
/// uint32 values in versions 5 and 6, and only the first one in version 4. The meaning of the values is not
/// established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Unknown4">Sims4Studio <c>U4</c>; null in version 4, which does not have it.</param>
/// <param name="Unknown5">Sims4Studio <c>U5</c>; null in version 4, which does not have it.</param>
public readonly record struct TimelineTerrainAlignmentFrameRangeEvent(uint Unknown3, uint? Unknown4, uint? Unknown5);

/// <summary>
/// The payload of an "OverrideIKFrameRange" timeline event (Sims4Studio <c>U3</c> and <c>U4</c>): two uint32 values.
/// The meaning of the values is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Unknown4">Sims4Studio <c>U4</c>.</param>
public readonly record struct TimelineIkFrameRangeEvent(uint Unknown3, uint Unknown4);

/// <summary>
/// The payload of an "OverrideReferenceMotionFrameRange" timeline event (Sims4Studio <c>U3</c> and <c>Floats</c>): a
/// uint32 value and 19 floats. The meaning of the values is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Floats">Sims4Studio <c>Floats</c>: 19 floats, in file order.</param>
public sealed record TimelineReferenceMotionFrameRangeEvent(uint Unknown3, IReadOnlyList<float> Floats)
{
    /// <summary>The number of floats in the payload.</summary>
    public const int FloatCount = 19;

    /// <summary>True when the value and the floats (compared one by one) are equal.</summary>
    public bool Equals(TimelineReferenceMotionFrameRangeEvent? other) =>
        other is not null && Unknown3 == other.Unknown3 && Floats.SequenceEqual(other.Floats);

    /// <summary>A hash of the value and the floats.</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Unknown3);
        foreach (float value in Floats)
            hash.Add(value);
        return hash.ToHashCode();
    }

    /// <summary>The value and the floats.</summary>
    public override string ToString() =>
        $"{nameof(TimelineReferenceMotionFrameRangeEvent)} {{ Unknown3 = {Unknown3}, Floats = [{string.Join(", ", Floats)}] }}";
}

/// <summary>
/// The game's names for clip event types. Source: <c>ClipEventType</c> in <c>core/native/animation/arb.pyc</c> in
/// <c>Data/Simulation/Gameplay/core.zip</c>. Values 0 to 24 are small numbers and the last four are hashes. The game
/// does not name the other event types that appear in game data (for example 0x07807B9D); see
/// <see cref="TimelineEvent.TypeName"/> for those.
/// </summary>
/// <remarks>
/// This is not <see cref="ClipEventType"/>: that enum is ported from the legacy s4pi wrapper and numbers the values
/// from 7 on differently (it has no FootPlant and no GeometryState, so its 17 is the game's 18, and so on). The
/// wrappers keep the legacy enum because the legacy code reads clip events with it.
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

/// <summary>
/// One entry of <see cref="TimelineEventsResource.EventData"/> (Sims4Studio <c>EventData</c>): an event type, two header
/// values and a payload whose length depends on the type.
/// </summary>
/// <remarks>
/// The game names 8 of the 18 event types in game data (<see cref="GameClipEventType"/>); Sims4Studio names all 18 (<see cref="TypeName"/>) and shows the payload as the fields
/// <c>U3</c> to <c>U7</c> or <c>Floats</c>. The wrapper gives the fields through one typed property for each event type
/// that has a payload, for example <see cref="Parent"/> or <see cref="Script"/>. Each one is null for an event of
/// another type. Four types have no payload and so no property: "AdvanceFlipBook", "EnableDropShadowEvent",
/// "DisableDropShadowEvent" and "PreFootstepEvent". The raw payload is always in <see cref="Payload"/>.
/// </remarks>
/// <param name="Type">Sims4Studio <c>Type</c>: the event type, one of the <c>...Type</c> constants.</param>
/// <param name="Unknown1">Sims4Studio <c>U1</c>: first header value after the type (meaning not established).</param>
/// <param name="Unknown2">
/// Sims4Studio <c>U2</c>: second header value after the type (0, 1, 2 or 4 in game data; meaning not established).
/// </param>
/// <param name="Payload">The bytes after the header; the length is fixed for each type.</param>
public readonly record struct TimelineEvent(uint Type, uint Unknown1, uint Unknown2, ReadOnlyMemory<byte> Payload)
{
    /// <summary>The game's <see cref="GameClipEventType.Parent"/> event type (20-byte payload: five uint32).</summary>
    public const uint ParentType = 1;

    /// <summary>The game's <see cref="GameClipEventType.Unparent"/> event type (20-byte payload: five uint32).</summary>
    public const uint UnparentType = 2;

    /// <summary>The game's <see cref="GameClipEventType.Sound"/> event type (4-byte payload: one uint32).</summary>
    public const uint SoundType = 3;

    /// <summary>The game's <see cref="GameClipEventType.Script"/> event type (12-byte payload: two uint32 and a float).</summary>
    public const uint ScriptType = 4;

    /// <summary>The event type that Sims4Studio shows as "UnmuteLocomotionSoundEvent" (4-byte payload: one uint32).</summary>
    public const uint UnmuteLocomotionSoundEventType = 0x07807B9D;

    /// <summary>The event type that Sims4Studio shows as "MuteLocomotionSoundEvent" (4-byte payload: one uint32).</summary>
    public const uint MuteLocomotionSoundEventType = 0x9E5AD1C2;

    /// <summary>
    /// The event type that Sims4Studio shows as "EnableLocomotionVFXEvent" (10-byte payload: two uint32 and a uint16).
    /// </summary>
    public const uint EnableLocomotionVfxEventType = 0xF6D864D1;

    /// <summary>
    /// The event type that Sims4Studio shows as "DisableLocomotionVFXEvent" (10-byte payload: two uint32 and a uint16).
    /// </summary>
    public const uint DisableLocomotionVfxEventType = 0x0D65A114;

    /// <summary>
    /// The event type that Sims4Studio shows as "DisableTerrainAlignmentFrameRange" (12-byte payload: three uint32; 4
    /// bytes in version 4).
    /// </summary>
    public const uint DisableTerrainAlignmentFrameRangeType = 0x986E1E25;

    /// <summary>The game's <see cref="GameClipEventType.ClientLocationCapture"/> event type (4-byte payload: one uint32).</summary>
    public const uint ClientLocationCaptureType = 0xF76B94F7;

    /// <summary>The game's <see cref="GameClipEventType.ClientLocationRestore"/> event type (4-byte payload: one uint32).</summary>
    public const uint ClientLocationRestoreType = 0x10336F8F;

    /// <summary>The game's <see cref="GameClipEventType.TimelineScript"/> event type (4-byte payload: one uint32).</summary>
    public const uint TimelineScriptType = 0xCEA6378A;

    /// <summary>The event type that Sims4Studio shows as "OverrideIKFrameRange" (8-byte payload: two uint32).</summary>
    public const uint OverrideIkFrameRangeType = 0x2D48E903;

    /// <summary>
    /// The event type that Sims4Studio shows as "OverrideReferenceMotionFrameRange" (80-byte payload: a uint32 and 19
    /// floats).
    /// </summary>
    public const uint OverrideReferenceMotionFrameRangeType = 0x5B2DEF72;

    /// <summary>The game's <see cref="GameClipEventType.AdvanceFlipBook"/> event type (no payload).</summary>
    public const uint AdvanceFlipBookType = 0xCCA299FB;

    /// <summary>The event type that Sims4Studio shows as "EnableDropShadowEvent" (no payload).</summary>
    public const uint EnableDropShadowEventType = 0xCA72D6FB;

    /// <summary>The event type that Sims4Studio shows as "DisableDropShadowEvent" (no payload).</summary>
    public const uint DisableDropShadowEventType = 0xBA1EC054;

    /// <summary>The event type that Sims4Studio shows as "PreFootstepEvent" (no payload).</summary>
    public const uint PreFootstepEventType = 0x0AF0DDAA;

    /// <summary>The name of <see cref="Type"/>: the game's name where it has one (<see cref="GameClipEventType"/>), else the Sims4Studio name; null for a type that is not in game data.</summary>
    public string? TypeName => Type switch
    {
        ParentType => "Parent",
        UnparentType => "Unparent",
        SoundType => "Sound",
        ScriptType => "Script",
        UnmuteLocomotionSoundEventType => "UnmuteLocomotionSoundEvent",
        MuteLocomotionSoundEventType => "MuteLocomotionSoundEvent",
        EnableLocomotionVfxEventType => "EnableLocomotionVFXEvent",
        DisableLocomotionVfxEventType => "DisableLocomotionVFXEvent",
        DisableTerrainAlignmentFrameRangeType => "DisableTerrainAlignmentFrameRange",
        ClientLocationCaptureType => "ClientLocationCapture",
        ClientLocationRestoreType => "ClientLocationRestore",
        TimelineScriptType => "TimelineScript",
        OverrideIkFrameRangeType => "OverrideIKFrameRange",
        OverrideReferenceMotionFrameRangeType => "OverrideReferenceMotionFrameRange",
        AdvanceFlipBookType => "AdvanceFlipBook",
        EnableDropShadowEventType => "EnableDropShadowEvent",
        DisableDropShadowEventType => "DisableDropShadowEvent",
        PreFootstepEventType => "PreFootstepEvent",
        _ => null,
    };

    /// <summary>The fields of a "Parent" event; null for another type.</summary>
    public TimelineParentEvent? Parent => ReadParent(ParentType);

    /// <summary>The fields of an "Unparent" event; null for another type.</summary>
    public TimelineParentEvent? Unparent => ReadParent(UnparentType);

    /// <summary>The field of a "Sound" event; null for another type.</summary>
    public TimelineValueEvent? Sound => ReadValue(SoundType);

    /// <summary>The fields of a "Script" event; null for another type.</summary>
    public TimelineScriptEvent? Script =>
        Type == ScriptType && Payload.Length >= 12
            ? new TimelineScriptEvent(Word(0), Word(4), BinaryPrimitives.ReadSingleLittleEndian(Payload.Span[8..]))
            : null;

    /// <summary>The field of an "UnmuteLocomotionSoundEvent" event; null for another type.</summary>
    public TimelineValueEvent? UnmuteLocomotionSound => ReadValue(UnmuteLocomotionSoundEventType);

    /// <summary>The field of a "MuteLocomotionSoundEvent" event; null for another type.</summary>
    public TimelineValueEvent? MuteLocomotionSound => ReadValue(MuteLocomotionSoundEventType);

    /// <summary>The fields of an "EnableLocomotionVFXEvent" event; null for another type.</summary>
    public TimelineLocomotionVfxEvent? EnableLocomotionVfx => ReadLocomotionVfx(EnableLocomotionVfxEventType);

    /// <summary>The fields of a "DisableLocomotionVFXEvent" event; null for another type.</summary>
    public TimelineLocomotionVfxEvent? DisableLocomotionVfx => ReadLocomotionVfx(DisableLocomotionVfxEventType);

    /// <summary>The fields of a "DisableTerrainAlignmentFrameRange" event; null for another type.</summary>
    public TimelineTerrainAlignmentFrameRangeEvent? DisableTerrainAlignmentFrameRange
    {
        get
        {
            if (Type != DisableTerrainAlignmentFrameRangeType || Payload.Length < 4)
                return null;
            return Payload.Length >= 12
                ? new TimelineTerrainAlignmentFrameRangeEvent(Word(0), Word(4), Word(8))
                : new TimelineTerrainAlignmentFrameRangeEvent(Word(0), null, null);
        }
    }

    /// <summary>The field of a "ClientLocationCapture" event; null for another type.</summary>
    public TimelineValueEvent? ClientLocationCapture => ReadValue(ClientLocationCaptureType);

    /// <summary>The field of a "ClientLocationRestore" event; null for another type.</summary>
    public TimelineValueEvent? ClientLocationRestore => ReadValue(ClientLocationRestoreType);

    /// <summary>The field of a "TimelineScript" event; null for another type.</summary>
    public TimelineValueEvent? TimelineScript => ReadValue(TimelineScriptType);

    /// <summary>The fields of an "OverrideIKFrameRange" event; null for another type.</summary>
    public TimelineIkFrameRangeEvent? OverrideIkFrameRange =>
        Type == OverrideIkFrameRangeType && Payload.Length >= 8 ? new TimelineIkFrameRangeEvent(Word(0), Word(4)) : null;

    /// <summary>The fields of an "OverrideReferenceMotionFrameRange" event; null for another type.</summary>
    public TimelineReferenceMotionFrameRangeEvent? OverrideReferenceMotionFrameRange
    {
        get
        {
            const int count = TimelineReferenceMotionFrameRangeEvent.FloatCount;
            if (Type != OverrideReferenceMotionFrameRangeType || Payload.Length < 4 + count * 4)
                return null;
            var floats = new float[count];
            for (int i = 0; i < count; i++)
                floats[i] = BinaryPrimitives.ReadSingleLittleEndian(Payload.Span[(4 + i * 4)..]);
            return new TimelineReferenceMotionFrameRangeEvent(Word(0), floats);
        }
    }

    // A parsed event has the payload length of its type (TimelineEventsResource.PayloadSizes); an event built by hand
    // may be shorter, so a typed property whose fields do not fit is null.
    private TimelineParentEvent? ReadParent(uint type) =>
        Type == type && Payload.Length >= 20
            ? new TimelineParentEvent(Word(0), Word(4), Word(8), Word(12), Word(16))
            : null;

    private TimelineValueEvent? ReadValue(uint type) =>
        Type == type && Payload.Length >= 4 ? new TimelineValueEvent(Word(0)) : null;

    private TimelineLocomotionVfxEvent? ReadLocomotionVfx(uint type) =>
        Type == type && Payload.Length >= 10
            ? new TimelineLocomotionVfxEvent(Word(0), Word(4), BinaryPrimitives.ReadUInt16LittleEndian(Payload.Span[8..]))
            : null;

    private uint Word(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Payload.Span[offset..]);

    // The typed fields of this event, or null when the type has no payload or the payload does not fit.
    private object? Fields =>
        (object?)Parent ?? (object?)Unparent ?? (object?)Sound ?? (object?)Script ?? (object?)UnmuteLocomotionSound
        ?? (object?)MuteLocomotionSound ?? (object?)EnableLocomotionVfx ?? (object?)DisableLocomotionVfx
        ?? (object?)DisableTerrainAlignmentFrameRange ?? (object?)ClientLocationCapture ?? (object?)ClientLocationRestore
        ?? (object?)TimelineScript ?? (object?)OverrideIkFrameRange ?? OverrideReferenceMotionFrameRange;

    /// <summary>True when the type, both header values and the payload bytes (compared by content) are equal.</summary>
    public bool Equals(TimelineEvent other) =>
        Type == other.Type && Unknown1 == other.Unknown1 && Unknown2 == other.Unknown2
        && Payload.Span.SequenceEqual(other.Payload.Span);

    /// <summary>A hash of the type, both header values and the payload bytes.</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Type);
        hash.Add(Unknown1);
        hash.Add(Unknown2);
        hash.AddBytes(Payload.Span);
        return hash.ToHashCode();
    }

    /// <summary>
    /// The Sims4Studio type name (or the type in hex), the two header values, then the typed fields, or the payload in
    /// hex when the type has no typed fields.
    /// </summary>
    public override string ToString()
    {
        string name = TypeName ?? $"0x{Type:X8}";
        if (Fields is { } fields)
            return $"{name}: {Unknown1}, {Unknown2}, {fields}";
        return Payload.Length == 0
            ? $"{name}: {Unknown1}, {Unknown2}"
            : $"{name}: {Unknown1}, {Unknown2}, payload {Convert.ToHexString(Payload.Span)}";
    }
}

/// <summary>
/// One entry of <see cref="TimelineEventsResource.SyncPointSchemaOverrides"/> (Sims4Studio
/// <c>SyncPointSchemaOverrides</c>): the instance id of a sync point schema and the values of the clip for that schema.
/// </summary>
/// <param name="BaseSyncPointSchema">
/// Sims4Studio <c>BaseSyncPointSchema</c>: instance id of a sync point schema (<see cref="SyncPointSchemaResource"/>,
/// 0x2D277213), or 0.
/// </param>
/// <param name="Overrides">
/// Sims4Studio <c>Overrides</c>: the points, in file order; empty when <paramref name="BaseSyncPointSchema"/> is 0.
/// </param>
public sealed record SyncPointSchemaOverride(ulong BaseSyncPointSchema, IReadOnlyList<SyncPoint> Overrides)
{
    /// <summary>The schema id in hex and the number of points.</summary>
    public override string ToString() => $"0x{BaseSyncPointSchema:X16}: {Overrides.Count} points";
}

/// <summary>
/// Timeline events of an animation clip (Sims4Studio <c>TimelineEventsResource</c>): a counted list of events of several
/// types, then a list of sync point schema overrides.
/// Type ID: 0x06AC244F
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 46-61.</para>
/// <para>The layout was verified against every resource of this type in the game install (4,205 resources, 891
/// distinct contents, 12 to 300 bytes, versions 4, 5 and 6; none is empty):</para>
/// <code>
/// uint32 version (4, 5 or 6), uint32 eventCount,
/// eventCount times: uint32 type, uint32 unknown1, uint32 unknown2, payload (length depends on type and version),
/// uint32 overrideCount (0 or 1 in game data),
/// overrideCount times: uint64 baseSyncPointSchema, then only when it is not 0: uint32 pointCount,
///                      pointCount times: uint32 target, float value, float timecode
/// </code>
/// <para>Payload length in bytes per type: 1 and 2: 20; 3: 4; 4: 12; 0x986E1E25: 4 in version 4, 12 in versions 5 and
/// 6; 0x0D65A114 and 0xF6D864D1: 10; 0x07807B9D, 0x9E5AD1C2, 0xCEA6378A, 0xF76B94F7 and 0x10336F8F: 4; 0x2D48E903:
/// 8; 0x5B2DEF72: 80; 0x0AF0DDAA, 0xBA1EC054, 0xCA72D6FB and 0xCCA299FB: 0. A type that is not in this list has no
/// verified length and is refused. Of the 593 pairs of the same resource in an older pack (version 4 or 5) and in its
/// delta package (version 6), 560 have the same bytes after the version. The 9 version 4 resources that differ hold
/// type 0x986E1E25 and are 8 bytes longer in version 6; the version 5 ones that differ have other content.</para>
/// <para>The game confirms the names of 8 types (1 to 4, 0xCCA299FB, 0xCEA6378A, 0xF76B94F7 and 0x10336F8F) in its <c>ClipEventType</c> (<c>core/native/animation/arb.pyc</c> in <c>Data/Simulation/Gameplay/core.zip</c>; see <see cref="GameClipEventType"/>). The other type names and the property names come from the Sims4Studio exports of 12 resources (version 6, for example
/// <c>06AC244F:00000000:0048178E2BE00F76</c>, <c>06AC244F:00000000:0599623C4B13EC9D</c> and
/// <c>06AC244F:00000000:445847D3CF728281</c>). Together they show all 18 event types. They show the header values as
/// <c>U1</c> and <c>U2</c> and split each payload into the fields <c>U3</c> to <c>U7</c> or <c>Floats</c>, which match
/// the payload lengths above (<see cref="TimelineEvent"/> has a constant for each type and a typed property for each
/// type with a payload). The display name that Sims4Studio shows is the name of the clip and is not in the
/// resource.</para>
/// <para>What is confirmed: the instance id of every resource of this type is also the instance id of an animation
/// clip (0x6B20C4F3) or clip header (0xBC4A5044). Every non-zero schema id is the instance id of a sync point schema
/// (0x2D277213) and the points repeat the targets and timecodes of that schema, with values for this clip (for
/// example <c>06AC244F:00000000:2C68A2109419B0DF</c> refers to schema <c>2640942F73C87153</c>). The 24 resources with a
/// schema id of 0 (EP19) end right after the id, so the point list is present only for a non-zero id.</para>
/// <para>What is not established: the meaning of the header values and of the <c>U</c> fields. The version 4 payload
/// of "DisableTerrainAlignmentFrameRange" (4 bytes) is read as <c>U3</c> alone; no export shows a version 4
/// resource.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class TimelineEventsResource : TypedResource
{
    /// <summary>Type ID for timeline events.</summary>
    public const uint TypeId = 0x06AC244F;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version4 = 4;

    /// <summary>The middle version found in game data.</summary>
    public const uint Version5 = 5;

    /// <summary>The newest version found in game data.</summary>
    public const uint Version6 = 6;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version6;

    /// <summary>The event type whose payload is 4 bytes in version 4 and 12 bytes in later versions.</summary>
    public const uint VersionDependentType = TimelineEvent.DisableTerrainAlignmentFrameRangeType;

    private const int EventHeaderSize = 12;
    private const int PointSize = 12;
    private const int OverrideMinSize = 8;

    /// <summary>The versions the wrapper reads, in ascending order.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version4, Version5, Version6];

    /// <summary>
    /// Payload length in bytes for each event type found in game data (versions 5 and 6; see
    /// <see cref="VersionDependentType"/> for version 4).
    /// </summary>
    public static IReadOnlyDictionary<uint, int> PayloadSizes { get; } = new Dictionary<uint, int>
    {
        [TimelineEvent.ParentType] = 20,
        [TimelineEvent.UnparentType] = 20,
        [TimelineEvent.SoundType] = 4,
        [TimelineEvent.ScriptType] = 12,
        [VersionDependentType] = 12,
        [TimelineEvent.DisableLocomotionVfxEventType] = 10,
        [TimelineEvent.EnableLocomotionVfxEventType] = 10,
        [TimelineEvent.UnmuteLocomotionSoundEventType] = 4,
        [TimelineEvent.MuteLocomotionSoundEventType] = 4,
        [TimelineEvent.TimelineScriptType] = 4,
        [TimelineEvent.ClientLocationCaptureType] = 4,
        [TimelineEvent.ClientLocationRestoreType] = 4,
        [TimelineEvent.OverrideIkFrameRangeType] = 8,
        [TimelineEvent.OverrideReferenceMotionFrameRangeType] = 80,
        [TimelineEvent.PreFootstepEventType] = 0,
        [TimelineEvent.DisableDropShadowEventType] = 0,
        [TimelineEvent.EnableDropShadowEventType] = 0,
        [TimelineEvent.AdvanceFlipBookType] = 0,
    }.ToFrozenDictionary();

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (4, 5 or 6); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio <c>EventData</c>: the events, in file order.</summary>
    public IReadOnlyList<TimelineEvent> EventData { get; private set; } = [];

    /// <summary>Sims4Studio <c>SyncPointSchemaOverrides</c>: the overrides, in file order (0 or 1 in game data).</summary>
    public IReadOnlyList<SyncPointSchemaOverride> SyncPointSchemaOverrides { get; private set; } = [];

    /// <inheritdoc/>
    public TimelineEventsResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>Payload length of <paramref name="type"/> in <paramref name="version"/>, or null for an unknown type.</summary>
    public static int? GetPayloadSize(uint type, uint version)
    {
        if (!PayloadSizes.TryGetValue(type, out int size))
            return null;
        return type == VersionDependentType && version == Version4 ? 4 : size;
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Timeline events");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Timeline events", version, MaxSupportedVersion);

        // The copy backs the payload views, so it is made before the events are read.
        byte[] raw = data.ToArray();

        int eventCount = reader.CheckCount(reader.ReadUInt32(), EventHeaderSize, "events");
        var events = new TimelineEvent[eventCount];
        for (int i = 0; i < eventCount; i++)
        {
            int eventOffset = reader.Position;
            uint type = reader.ReadUInt32();
            uint unknown1 = reader.ReadUInt32();
            uint unknown2 = reader.ReadUInt32();
            int payloadSize = GetPayloadSize(type, version)
                ?? throw new ResourceFormatException(
                    $"Timeline events: event {i} at offset {eventOffset} has type 0x{type:X8}, which has no verified layout");
            int payloadOffset = reader.Position;
            reader.ReadSpan(payloadSize);
            events[i] = new TimelineEvent(type, unknown1, unknown2, raw.AsMemory(payloadOffset, payloadSize));
        }

        int overrideCount = reader.CheckCount(reader.ReadUInt32(), OverrideMinSize, "sync point schema overrides");
        var overrides = new SyncPointSchemaOverride[overrideCount];
        for (int i = 0; i < overrideCount; i++)
        {
            ulong schema = reader.ReadUInt64();
            SyncPoint[] points = [];
            if (schema != 0)
            {
                int pointCount = reader.CheckCount(reader.ReadUInt32(), PointSize, "sync points");
                points = new SyncPoint[pointCount];
                for (int j = 0; j < pointCount; j++)
                    points[j] = new SyncPoint(reader.ReadUInt32(), reader.ReadSingle(), reader.ReadSingle());
            }
            overrides[i] = new SyncPointSchemaOverride(schema, points);
        }
        reader.ExpectEnd();

        _raw = raw;
        Version = version;
        EventData = events;
        SyncPointSchemaOverrides = overrides;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
