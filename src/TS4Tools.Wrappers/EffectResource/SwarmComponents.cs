// Source: legacy s4pi has no wrapper for the Swarm visual effect types; legacy_references/Sims4Tools/s4pi Extras/
// Extensions/Extensions.txt line 256 names only 0xEA5118B0 ("_SWB"). The layouts of the component families below come
// from a survey of every item of every resource of types 0x1B192049 and 0xEA5118B0 in the game install, all parsed
// byte-exactly; the older versions (metaparticle 1, sound 2, ribbon 2) come from a survey of the older library in
// ClientFullBuild0.package and follow the version branches of Gibbed.Sims4's Swarm reader. The field names follow the Sims 3 s3pi EffectResource wrapper (MetaparticleEffect, DecalEffect,
// SequenceEffect, SoundEffect, ShakeEffect, GameEffect, DistributeEffect, RibbonEffect, SpriteEffect); fields that
// the TS4 layout added, or whose meaning is not known, are UnknownN in file order. No code was copied from another
// project.

namespace TS4Tools.Wrappers;

/// <summary>
/// An emitter of child effects (section 2, version 4, or version 1 in the older library). Fields are in file order;
/// a field that a version does not have is null.
/// </summary>
public sealed class SwarmMetaparticleEffect
{
    /// <summary>Flags.</summary>
    public ulong Flags { get; init; }

    /// <summary>Particle lifetime range.</summary>
    public SwarmVector2 ParticleLifetime { get; init; }

    /// <summary>Preroll time.</summary>
    public float PrerollTime { get; init; }

    /// <summary>Emit delay range.</summary>
    public SwarmVector2 EmitDelay { get; init; }

    /// <summary>Emit retrigger range.</summary>
    public SwarmVector2 EmitRetrigger { get; init; }

    /// <summary>Emit direction box.</summary>
    public SwarmBoundingBox EmitDirection { get; init; }

    /// <summary>Emit speed range.</summary>
    public SwarmVector2 EmitSpeed { get; init; }

    /// <summary>Emit volume box.</summary>
    public SwarmBoundingBox EmitVolume { get; init; }

    /// <summary>Emit torus width.</summary>
    public float EmitTorusWidth { get; init; }

    /// <summary>Rate curve.</summary>
    public IReadOnlyList<float> RateCurve { get; init; } = [];

    /// <summary>Rate curve time.</summary>
    public float RateCurveTime { get; init; }

    /// <summary>Rate curve cycles (32-bit here, 16-bit in a particle).</summary>
    public uint RateCurveCycles { get; init; }

    /// <summary>Size curve.</summary>
    public IReadOnlyList<float> SizeCurve { get; init; } = [];

    /// <summary>Size vary.</summary>
    public float SizeVary { get; init; }

    /// <summary>Pitch curve.</summary>
    public IReadOnlyList<float> PitchCurve { get; init; } = [];

    /// <summary>Roll curve.</summary>
    public IReadOnlyList<float> RollCurve { get; init; } = [];

    /// <summary>Heading curve.</summary>
    public IReadOnlyList<float> HeadingCurve { get; init; } = [];

    /// <summary>Pitch vary.</summary>
    public float PitchVary { get; init; }

    /// <summary>Roll vary.</summary>
    public float RollVary { get; init; }

    /// <summary>Heading vary.</summary>
    public float HeadingVary { get; init; }

    /// <summary>Pitch offset.</summary>
    public float PitchOffset { get; init; }

    /// <summary>Roll offset.</summary>
    public float RollOffset { get; init; }

    /// <summary>Heading offset.</summary>
    public float HeadingOffset { get; init; }

    /// <summary>Colour curve.</summary>
    public IReadOnlyList<SwarmColor> ColorCurve { get; init; } = [];

    /// <summary>Colour vary.</summary>
    public SwarmColor ColorVary { get; init; }

    /// <summary>Alpha curve.</summary>
    public IReadOnlyList<float> AlphaCurve { get; init; } = [];

    /// <summary>Alpha vary.</summary>
    public float AlphaVary { get; init; }

    /// <summary>Name of the child effect.</summary>
    public string ComponentName { get; init; } = string.Empty;

    /// <summary>Component type string (empty in game data).</summary>
    public string ComponentType { get; init; } = string.Empty;

    /// <summary>Align mode.</summary>
    public byte AlignMode { get; init; }

    /// <summary>Directional forces sum.</summary>
    public SwarmVector3 DirectionalForcesSum { get; init; }

    /// <summary>Global forces sum.</summary>
    public SwarmVector3 GlobalForcesSum { get; init; }

    /// <summary>Wind strength.</summary>
    public float WindStrength { get; init; }

    /// <summary>Gravity strength.</summary>
    public float GravityStrength { get; init; }

    /// <summary>Radial force.</summary>
    public float RadialForce { get; init; }

    /// <summary>Radial force location.</summary>
    public SwarmVector3 RadialForceLocation { get; init; }

    /// <summary>Drag.</summary>
    public float Drag { get; init; }

    /// <summary>Screw rate.</summary>
    public float ScrewRate { get; init; }

    /// <summary>Wiggles.</summary>
    public IReadOnlyList<SwarmWiggle> Wiggles { get; init; } = [];

    /// <summary>Screen bloom alpha rate.</summary>
    public byte ScreenBloomAlphaRate { get; init; }

    /// <summary>Screen bloom alpha base.</summary>
    public byte ScreenBloomAlphaBase { get; init; }

    /// <summary>Screen bloom size rate.</summary>
    public byte ScreenBloomSizeRate { get; init; }

    /// <summary>Screen bloom size base.</summary>
    public byte ScreenBloomSizeBase { get; init; }

    /// <summary>Loop box colour curve (empty in game data).</summary>
    public IReadOnlyList<SwarmColor> LoopBoxColorCurve { get; init; } = [];

    /// <summary>Loop box alpha curve (empty in game data).</summary>
    public IReadOnlyList<float> LoopBoxAlphaCurve { get; init; } = [];

    /// <summary>Collision surfaces.</summary>
    public IReadOnlyList<SwarmSurface> Surfaces { get; init; } = [];

    /// <summary>Map bounce.</summary>
    public float MapBounce { get; init; }

    /// <summary>Map repulse height.</summary>
    public float MapRepulseHeight { get; init; }

    /// <summary>Map repulse strength.</summary>
    public float MapRepulseStrength { get; init; }

    /// <summary>Map repulse scout distance.</summary>
    public float MapRepulseScoutDistance { get; init; }

    /// <summary>Map repulse vertical.</summary>
    public float MapRepulseVertical { get; init; }

    /// <summary>Map repulse kill height.</summary>
    public float MapRepulseKillHeight { get; init; }

    /// <summary>Probability of death.</summary>
    public float ProbabilityOfDeath { get; init; }

    /// <summary>Altitude range.</summary>
    public SwarmVector2 AltitudeRange { get; init; }

    /// <summary>Force map instance.</summary>
    public ulong ForceMapId { get; init; }

    /// <summary>Emit rate map instance.</summary>
    public ulong EmitRateMapId { get; init; }

    /// <summary>Emit colour map instance.</summary>
    public ulong EmitColorMapId { get; init; }

    /// <summary>First random walk.</summary>
    public SwarmRandomWalk RandomWalk1 { get; init; } = new();

    /// <summary>Second random walk.</summary>
    public SwarmRandomWalk RandomWalk2 { get; init; } = new();

    /// <summary>Random walk preferred direction.</summary>
    public SwarmVector3 RandomWalkPreferredDirection { get; init; }

    /// <summary>Align damping.</summary>
    public float AlignDamping { get; init; }

    /// <summary>Bank amount.</summary>
    public float BankAmount { get; init; }

    /// <summary>Bank restore.</summary>
    public float BankRestore { get; init; }

    /// <summary>Attractor origin.</summary>
    public SwarmVector3 AttractorOrigin { get; init; }

    /// <summary>A vector (version 4; the same slot as <see cref="SwarmParticleEffect.Unknown17"/>); null in version 1.</summary>
    public SwarmVector3? Unknown1 { get; init; }

    /// <summary>Attractor strength curve.</summary>
    public IReadOnlyList<float> AttractorStrengthCurve { get; init; } = [];

    /// <summary>Attractor range.</summary>
    public float AttractorRange { get; init; }

    /// <summary>Attractor kill range.</summary>
    public float AttractorKillRange { get; init; }

    /// <summary>A byte (version 4; 0 to 3 in game data); null in version 1.</summary>
    public byte? Unknown2 { get; init; }

    /// <summary>Path points.</summary>
    public IReadOnlyList<SwarmPathPoint> PathPoints { get; init; } = [];

    /// <summary>Tractor reset speed.</summary>
    public float TractorResetSpeed { get; init; }

    /// <summary>A byte (version 4; 0 or 1 in game data); null in version 1.</summary>
    public byte? Unknown3 { get; init; }

    internal static SwarmMetaparticleEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Flags = r.U64(),
        ParticleLifetime = r.Vector2(),
        PrerollTime = r.FloatBE(),
        EmitDelay = r.Vector2(),
        EmitRetrigger = r.Vector2(),
        EmitDirection = r.BoundingBox(),
        EmitSpeed = r.Vector2(),
        EmitVolume = r.BoundingBox(),
        EmitTorusWidth = r.FloatBE(),
        RateCurve = r.FloatList("metaparticle rate curve"),
        RateCurveTime = r.FloatBE(),
        RateCurveCycles = r.U32(),
        SizeCurve = r.FloatList("metaparticle size curve"),
        SizeVary = r.FloatBE(),
        PitchCurve = r.FloatList("metaparticle pitch curve"),
        RollCurve = r.FloatList("metaparticle roll curve"),
        HeadingCurve = r.FloatList("metaparticle heading curve"),
        PitchVary = r.FloatBE(),
        RollVary = r.FloatBE(),
        HeadingVary = r.FloatBE(),
        PitchOffset = r.FloatBE(),
        RollOffset = r.FloatBE(),
        HeadingOffset = r.FloatBE(),
        ColorCurve = r.ColorList("metaparticle color curve"),
        ColorVary = r.Color(),
        AlphaCurve = r.FloatList("metaparticle alpha curve"),
        AlphaVary = r.FloatBE(),
        ComponentName = r.String(),
        ComponentType = r.String(),
        AlignMode = r.U8(),
        DirectionalForcesSum = r.Vector3(),
        GlobalForcesSum = r.Vector3(),
        WindStrength = r.FloatBE(),
        GravityStrength = r.FloatBE(),
        RadialForce = r.FloatBE(),
        RadialForceLocation = r.Vector3(),
        Drag = r.FloatBE(),
        ScrewRate = r.FloatBE(),
        Wiggles = SwarmWiggle.ReadList(ref r),
        ScreenBloomAlphaRate = r.U8(),
        ScreenBloomAlphaBase = r.U8(),
        ScreenBloomSizeRate = r.U8(),
        ScreenBloomSizeBase = r.U8(),
        LoopBoxColorCurve = r.ColorList("metaparticle loop box color curve"),
        LoopBoxAlphaCurve = r.FloatList("metaparticle loop box alpha curve"),
        Surfaces = SwarmSurface.ReadList(ref r),
        MapBounce = r.FloatBE(),
        MapRepulseHeight = r.FloatBE(),
        MapRepulseStrength = r.FloatBE(),
        MapRepulseScoutDistance = r.FloatBE(),
        MapRepulseVertical = r.FloatBE(),
        MapRepulseKillHeight = r.FloatBE(),
        ProbabilityOfDeath = r.FloatBE(),
        AltitudeRange = r.Vector2(),
        ForceMapId = r.U64(),
        EmitRateMapId = r.U64(),
        EmitColorMapId = r.U64(),
        RandomWalk1 = SwarmRandomWalk.Read(ref r),
        RandomWalk2 = SwarmRandomWalk.Read(ref r),
        RandomWalkPreferredDirection = r.Vector3(),
        AlignDamping = r.FloatBE(),
        BankAmount = r.FloatBE(),
        BankRestore = r.FloatBE(),
        AttractorOrigin = r.Vector3(),
        Unknown1 = version >= 4 ? r.Vector3() : null,
        AttractorStrengthCurve = r.FloatList("metaparticle attractor strength curve"),
        AttractorRange = r.FloatBE(),
        AttractorKillRange = r.FloatBE(),
        Unknown2 = version >= 4 ? r.U8() : null,
        PathPoints = SwarmPathPoint.ReadList(ref r),
        TractorResetSpeed = r.FloatBE(),
        Unknown3 = version >= 4 ? r.U8() : null,
    };
}

/// <summary>A projected texture (section 3, version 2). Fields are in file order.</summary>
public sealed class SwarmDecalEffect
{
    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Instance of the DDS texture.</summary>
    public ulong TextureId { get; init; }

    /// <summary>A byte.</summary>
    public byte Unknown1 { get; init; }

    /// <summary>A big-endian uint32.</summary>
    public uint Unknown2 { get; init; }

    /// <summary>A byte.</summary>
    public byte Unknown3 { get; init; }

    /// <summary>Lifetime.</summary>
    public float Lifetime { get; init; }

    /// <summary>Rotation curve.</summary>
    public IReadOnlyList<float> RotationCurve { get; init; } = [];

    /// <summary>Size curve.</summary>
    public IReadOnlyList<float> SizeCurve { get; init; } = [];

    /// <summary>Alpha curve.</summary>
    public IReadOnlyList<float> AlphaCurve { get; init; } = [];

    /// <summary>Colour curve.</summary>
    public IReadOnlyList<SwarmColor> ColorCurve { get; init; } = [];

    /// <summary>Aspect curve.</summary>
    public IReadOnlyList<float> AspectCurve { get; init; } = [];

    /// <summary>Alpha vary.</summary>
    public float AlphaVary { get; init; }

    /// <summary>Size vary.</summary>
    public float SizeVary { get; init; }

    /// <summary>Rotation vary.</summary>
    public float RotationVary { get; init; }

    /// <summary>Texture repeat.</summary>
    public float TextureRepeat { get; init; }

    /// <summary>Texture offset.</summary>
    public SwarmVector2 TextureOffset { get; init; }

    /// <summary>Emit colour map instance.</summary>
    public ulong EmitColorMapId { get; init; }

    /// <summary>A byte (version 2).</summary>
    public byte Unknown4 { get; init; }

    internal static SwarmDecalEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Flags = r.U32(),
        TextureId = r.U64(),
        Unknown1 = r.U8(),
        Unknown2 = r.U32(),
        Unknown3 = r.U8(),
        Lifetime = r.FloatBE(),
        RotationCurve = r.FloatList("decal rotation curve"),
        SizeCurve = r.FloatList("decal size curve"),
        AlphaCurve = r.FloatList("decal alpha curve"),
        ColorCurve = r.ColorList("decal color curve"),
        AspectCurve = r.FloatList("decal aspect curve"),
        AlphaVary = r.FloatBE(),
        SizeVary = r.FloatBE(),
        RotationVary = r.FloatBE(),
        TextureRepeat = r.FloatBE(),
        TextureOffset = r.Vector2(),
        EmitColorMapId = r.U64(),
        Unknown4 = r.U8(),
    };
}

/// <summary>One element of a sequence: when it plays and the name of the effect.</summary>
/// <param name="TimeRange">Time range.</param>
/// <param name="EffectName">Name of the effect to play.</param>
public readonly record struct SwarmSequenceElement(SwarmVector2 TimeRange, string EffectName)
{
    /// <summary>The smallest size in bytes (an empty name).</summary>
    public const int MinSize = 9;
}

/// <summary>A timed sequence of other effects (section 4, version 1).</summary>
public sealed class SwarmSequenceEffect
{
    /// <summary>The elements.</summary>
    public IReadOnlyList<SwarmSequenceElement> Elements { get; init; } = [];

    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    internal static SwarmSequenceEffect Read(ref SwarmReader r, ushort version)
    {
        int n = r.Count(SwarmSequenceElement.MinSize, "sequence elements");
        var elements = n == 0 ? [] : new SwarmSequenceElement[n];
        for (int i = 0; i < n; i++) elements[i] = new SwarmSequenceElement(r.Vector2(), r.String());
        return new SwarmSequenceEffect { Elements = elements, Flags = r.U32() };
    }
}

/// <summary>
/// A sound (section 5, version 10, or version 2 in the older library). Fields are in file order. Version 2 ends after
/// <see cref="Unknown1"/>, so the later fields are null there.
/// </summary>
public sealed class SwarmSoundEffect
{
    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Instance of the sound.</summary>
    public ulong SoundId { get; init; }

    /// <summary>Location update delta (0.25 by default).</summary>
    public float LocationUpdateDelta { get; init; }

    /// <summary>Play time.</summary>
    public float PlayTime { get; init; }

    /// <summary>Volume (0 in game data).</summary>
    public float Volume { get; init; }

    /// <summary>A byte (0 or 2 in game data).</summary>
    public byte Unknown1 { get; init; }

    /// <summary>A list of 64-bit values, perhaps more sound ids (non-empty in one item of the game); null in version 2.</summary>
    public IReadOnlyList<ulong>? Unknown2 { get; init; }

    /// <summary>A list of bytes (non-empty in the same item as <see cref="Unknown2"/>).</summary>
    public IReadOnlyList<byte>? Unknown3 { get; init; }

    /// <summary>A name (empty in all but two items of the game).</summary>
    public string? Unknown4 { get; init; }

    /// <summary>A 64-bit value, perhaps a hash.</summary>
    public ulong? Unknown5 { get; init; }

    /// <summary>A byte (0 in game data).</summary>
    public byte? Unknown6 { get; init; }

    /// <summary>A big-endian float.</summary>
    public float? Unknown7 { get; init; }

    /// <summary>A big-endian float.</summary>
    public float? Unknown8 { get; init; }

    internal static SwarmSoundEffect Read(ref SwarmReader r, ushort version)
    {
        var sound = new SwarmSoundEffect
        {
            Flags = r.U32(),
            SoundId = r.U64(),
            LocationUpdateDelta = r.FloatBE(),
            PlayTime = r.FloatBE(),
            Volume = r.FloatBE(),
            Unknown1 = r.U8(),
        };
        if (version < 10)
            return sound;

        int n = r.Count(8, "sound Unknown2");
        var ids = n == 0 ? [] : new ulong[n];
        for (int i = 0; i < n; i++) ids[i] = r.U64();
        return new SwarmSoundEffect
        {
            Flags = sound.Flags,
            SoundId = sound.SoundId,
            LocationUpdateDelta = sound.LocationUpdateDelta,
            PlayTime = sound.PlayTime,
            Volume = sound.Volume,
            Unknown1 = sound.Unknown1,
            Unknown2 = ids,
            Unknown3 = r.ByteList("sound Unknown3"),
            Unknown4 = r.String(),
            Unknown5 = r.U64(),
            Unknown6 = r.U8(),
            Unknown7 = r.FloatBE(),
            Unknown8 = r.FloatBE(),
        };
    }
}

/// <summary>A camera shake (section 6, version 1).</summary>
public sealed class SwarmShakeEffect
{
    /// <summary>Lifetime.</summary>
    public float Lifetime { get; init; }

    /// <summary>Fade time.</summary>
    public float FadeTime { get; init; }

    /// <summary>Strength curve.</summary>
    public IReadOnlyList<float> StrengthCurve { get; init; } = [];

    /// <summary>Frequency curve.</summary>
    public IReadOnlyList<float> FrequencyCurve { get; init; } = [];

    /// <summary>Aspect ratio.</summary>
    public float AspectRatio { get; init; }

    /// <summary>Base table type.</summary>
    public byte BaseTableType { get; init; }

    /// <summary>Falloff.</summary>
    public float Falloff { get; init; }

    internal static SwarmShakeEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Lifetime = r.FloatBE(),
        FadeTime = r.FloatBE(),
        StrengthCurve = r.FloatList("shake strength curve"),
        FrequencyCurve = r.FloatList("shake frequency curve"),
        AspectRatio = r.FloatBE(),
        BaseTableType = r.U8(),
        Falloff = r.FloatBE(),
    };
}

/// <summary>A game message effect (section 11, version 1).</summary>
public sealed class SwarmGameEffect
{
    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Message id.</summary>
    public uint MessageId { get; init; }

    /// <summary>First message data value.</summary>
    public uint MessageData1 { get; init; }

    /// <summary>Second message data value.</summary>
    public uint MessageData2 { get; init; }

    /// <summary>Third message data value.</summary>
    public uint MessageData3 { get; init; }

    /// <summary>Fourth message data value.</summary>
    public uint MessageData4 { get; init; }

    /// <summary>Message string.</summary>
    public string MessageString { get; init; } = string.Empty;

    /// <summary>Life.</summary>
    public float Life { get; init; }

    /// <summary>16 bytes that TS4 added (all 0 in game data; their fields are not known).</summary>
    public IReadOnlyList<byte> Unknown1 { get; init; } = [];

    internal static SwarmGameEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Flags = r.U32(),
        MessageId = r.U32(),
        MessageData1 = r.U32(),
        MessageData2 = r.U32(),
        MessageData3 = r.U32(),
        MessageData4 = r.U32(),
        MessageString = r.String(),
        Life = r.FloatBE(),
        Unknown1 = r.Bytes(16),
    };
}

/// <summary>Distributes copies of an effect over a surface (section 13, version 1). Fields are in file order.</summary>
public sealed class SwarmDistributeEffect
{
    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Density.</summary>
    public uint Density { get; init; }

    /// <summary>Name of the distributed effect.</summary>
    public string ComponentName { get; init; } = string.Empty;

    /// <summary>Start.</summary>
    public uint Start { get; init; }

    /// <summary>Source type.</summary>
    public byte SourceType { get; init; }

    /// <summary>Source size.</summary>
    public float SourceSize { get; init; }

    /// <summary>Pre-transform.</summary>
    public SwarmTransform PreTransform { get; init; }

    /// <summary>Size curve.</summary>
    public IReadOnlyList<float> SizeCurve { get; init; } = [];

    /// <summary>Size vary.</summary>
    public float SizeVary { get; init; }

    /// <summary>Pitch curve.</summary>
    public IReadOnlyList<float> PitchCurve { get; init; } = [];

    /// <summary>Roll curve.</summary>
    public IReadOnlyList<float> RollCurve { get; init; } = [];

    /// <summary>Heading curve.</summary>
    public IReadOnlyList<float> HeadingCurve { get; init; } = [];

    /// <summary>Pitch vary.</summary>
    public float PitchVary { get; init; }

    /// <summary>Roll vary.</summary>
    public float RollVary { get; init; }

    /// <summary>Heading vary.</summary>
    public float HeadingVary { get; init; }

    /// <summary>Pitch offset.</summary>
    public float PitchOffset { get; init; }

    /// <summary>Roll offset.</summary>
    public float RollOffset { get; init; }

    /// <summary>Heading offset.</summary>
    public float HeadingOffset { get; init; }

    /// <summary>Colour curve.</summary>
    public IReadOnlyList<SwarmColor> ColorCurve { get; init; } = [];

    /// <summary>Colour vary.</summary>
    public SwarmColor ColorVary { get; init; }

    /// <summary>Alpha curve.</summary>
    public IReadOnlyList<float> AlphaCurve { get; init; } = [];

    /// <summary>Alpha vary.</summary>
    public float AlphaVary { get; init; }

    /// <summary>Collision surfaces.</summary>
    public IReadOnlyList<SwarmSurface> Surfaces { get; init; } = [];

    /// <summary>Emit map instance.</summary>
    public ulong EmitMapId { get; init; }

    /// <summary>Colour map instance.</summary>
    public ulong ColorMapId { get; init; }

    /// <summary>Pin map instance.</summary>
    public ulong PinMapId { get; init; }

    /// <summary>Altitude range.</summary>
    public SwarmVector2 AltitudeRange { get; init; }

    /// <summary>Texture and draw settings.</summary>
    public SwarmDrawInfo DrawInfo { get; init; }

    /// <summary>Override set.</summary>
    public byte OverrideSet { get; init; }

    /// <summary>Message id.</summary>
    public uint MessageId { get; init; }

    internal static SwarmDistributeEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Flags = r.U32(),
        Density = r.U32(),
        ComponentName = r.String(),
        Start = r.U32(),
        SourceType = r.U8(),
        SourceSize = r.FloatBE(),
        PreTransform = SwarmTransform.Read(ref r),
        SizeCurve = r.FloatList("distribute size curve"),
        SizeVary = r.FloatBE(),
        PitchCurve = r.FloatList("distribute pitch curve"),
        RollCurve = r.FloatList("distribute roll curve"),
        HeadingCurve = r.FloatList("distribute heading curve"),
        PitchVary = r.FloatBE(),
        RollVary = r.FloatBE(),
        HeadingVary = r.FloatBE(),
        PitchOffset = r.FloatBE(),
        RollOffset = r.FloatBE(),
        HeadingOffset = r.FloatBE(),
        ColorCurve = r.ColorList("distribute color curve"),
        ColorVary = r.Color(),
        AlphaCurve = r.FloatList("distribute alpha curve"),
        AlphaVary = r.FloatBE(),
        Surfaces = SwarmSurface.ReadList(ref r),
        EmitMapId = r.U64(),
        ColorMapId = r.U64(),
        PinMapId = r.U64(),
        AltitudeRange = r.Vector2(),
        DrawInfo = SwarmDrawInfo.Read(ref r),
        OverrideSet = r.U8(),
        MessageId = r.U32(),
    };
}

/// <summary>
/// A ribbon trail (section 14, version 3, or version 2 in the older library). Fields are in file order; a field that
/// a version does not have is null.
/// </summary>
public sealed class SwarmRibbonEffect
{
    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Ribbon lifetime range.</summary>
    public SwarmVector2 RibbonLifetime { get; init; }

    /// <summary>Offset curve.</summary>
    public IReadOnlyList<float> OffsetCurve { get; init; } = [];

    /// <summary>Width curve.</summary>
    public IReadOnlyList<float> WidthCurve { get; init; } = [];

    /// <summary>Taper.</summary>
    public float Taper { get; init; }

    /// <summary>Fade.</summary>
    public float Fade { get; init; }

    /// <summary>Alpha decay.</summary>
    public float AlphaDecay { get; init; }

    /// <summary>Colour curve.</summary>
    public IReadOnlyList<SwarmColor> ColorCurve { get; init; } = [];

    /// <summary>Alpha curve.</summary>
    public IReadOnlyList<float> AlphaCurve { get; init; } = [];

    /// <summary>Length colour curve.</summary>
    public IReadOnlyList<SwarmColor> LengthColorCurve { get; init; } = [];

    /// <summary>Length alpha curve.</summary>
    public IReadOnlyList<float> LengthAlphaCurve { get; init; } = [];

    /// <summary>Edge colour curve.</summary>
    public IReadOnlyList<SwarmColor> EdgeColorCurve { get; init; } = [];

    /// <summary>Edge alpha curve.</summary>
    public IReadOnlyList<float> EdgeAlphaCurve { get; init; } = [];

    /// <summary>Start edge alpha curve.</summary>
    public IReadOnlyList<float> StartEdgeAlphaCurve { get; init; } = [];

    /// <summary>End edge alpha curve.</summary>
    public IReadOnlyList<float> EndEdgeAlphaCurve { get; init; } = [];

    /// <summary>Segment count.</summary>
    public uint SegmentCount { get; init; }

    /// <summary>Segment length.</summary>
    public float SegmentLength { get; init; }

    /// <summary>Texture and draw settings.</summary>
    public SwarmDrawInfo DrawInfo { get; init; }

    /// <summary>Tile UV.</summary>
    public uint TileUV { get; init; }

    /// <summary>Slip curve speed.</summary>
    public float SlipCurveSpeed { get; init; }

    /// <summary>Slip UV speed.</summary>
    public float SlipUVSpeed { get; init; }

    /// <summary>UV repeat.</summary>
    public float UVRepeat { get; init; }

    /// <summary>Directional forces sum.</summary>
    public SwarmVector3 DirectionalForcesSum { get; init; }

    /// <summary>Wind strength.</summary>
    public float WindStrength { get; init; }

    /// <summary>Gravity strength.</summary>
    public float GravityStrength { get; init; }

    /// <summary>Emit colour map instance.</summary>
    public ulong EmitColorMapId { get; init; }

    /// <summary>Force map instance.</summary>
    public ulong ForceMapId { get; init; }

    /// <summary>Map repulse strength.</summary>
    public float MapRepulseStrength { get; init; }

    /// <summary>A big-endian float (version 3; 0, 1, 1.2 or 2 in game data); null in version 2.</summary>
    public float? Unknown1 { get; init; }

    internal static SwarmRibbonEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Flags = r.U32(),
        RibbonLifetime = r.Vector2(),
        OffsetCurve = r.FloatList("ribbon offset curve"),
        WidthCurve = r.FloatList("ribbon width curve"),
        Taper = r.FloatBE(),
        Fade = r.FloatBE(),
        AlphaDecay = r.FloatBE(),
        ColorCurve = r.ColorList("ribbon color curve"),
        AlphaCurve = r.FloatList("ribbon alpha curve"),
        LengthColorCurve = r.ColorList("ribbon length color curve"),
        LengthAlphaCurve = r.FloatList("ribbon length alpha curve"),
        EdgeColorCurve = r.ColorList("ribbon edge color curve"),
        EdgeAlphaCurve = r.FloatList("ribbon edge alpha curve"),
        StartEdgeAlphaCurve = r.FloatList("ribbon start edge alpha curve"),
        EndEdgeAlphaCurve = r.FloatList("ribbon end edge alpha curve"),
        SegmentCount = r.U32(),
        SegmentLength = r.FloatBE(),
        DrawInfo = SwarmDrawInfo.Read(ref r),
        TileUV = r.U32(),
        SlipCurveSpeed = r.FloatBE(),
        SlipUVSpeed = r.FloatBE(),
        UVRepeat = r.FloatBE(),
        DirectionalForcesSum = r.Vector3(),
        WindStrength = r.FloatBE(),
        GravityStrength = r.FloatBE(),
        EmitColorMapId = r.U64(),
        ForceMapId = r.U64(),
        MapRepulseStrength = r.FloatBE(),
        Unknown1 = version >= 3 ? r.FloatBE() : null,
    };
}

/// <summary>
/// A sprite or beam (section 15, version 5). Only the flags, the colour curve and the draw info have known names;
/// the other fields are UnknownN in file order.
/// </summary>
public sealed class SwarmSpriteEffect
{
    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>A big-endian uint32 (8, 0x0A or 0x16 in game data).</summary>
    public uint Unknown1 { get; init; }

    /// <summary>A big-endian uint32 (0 in game data).</summary>
    public uint Unknown2 { get; init; }

    /// <summary>A big-endian float.</summary>
    public float Unknown3 { get; init; }

    /// <summary>A big-endian uint16 (1 in game data).</summary>
    public ushort Unknown4 { get; init; }

    /// <summary>A curve.</summary>
    public IReadOnlyList<float> Unknown5 { get; init; } = [];

    /// <summary>Colour curve.</summary>
    public IReadOnlyList<SwarmColor> ColorCurve { get; init; } = [];

    /// <summary>A curve.</summary>
    public IReadOnlyList<float> Unknown6 { get; init; } = [];

    /// <summary>A big-endian float.</summary>
    public float Unknown7 { get; init; }

    /// <summary>A big-endian float.</summary>
    public float Unknown8 { get; init; }

    /// <summary>A big-endian float.</summary>
    public float Unknown9 { get; init; }

    /// <summary>A vector (perhaps the beam start offset).</summary>
    public SwarmVector3 Unknown10 { get; init; }

    /// <summary>A vector (perhaps the beam end offset).</summary>
    public SwarmVector3 Unknown11 { get; init; }

    /// <summary>20 big-endian floats (s3pi read 16 here; TS4 has 20).</summary>
    public IReadOnlyList<float> Unknown12 { get; init; } = [];

    /// <summary>Texture and draw settings.</summary>
    public SwarmDrawInfo DrawInfo { get; init; }

    /// <summary>A byte.</summary>
    public byte Unknown13 { get; init; }

    /// <summary>A curve.</summary>
    public IReadOnlyList<float> Unknown14 { get; init; } = [];

    /// <summary>A curve.</summary>
    public IReadOnlyList<float> Unknown15 { get; init; } = [];

    internal static SwarmSpriteEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Flags = r.U32(),
        Unknown1 = r.U32(),
        Unknown2 = r.U32(),
        Unknown3 = r.FloatBE(),
        Unknown4 = r.U16(),
        Unknown5 = r.FloatList("sprite Unknown5"),
        ColorCurve = r.ColorList("sprite color curve"),
        Unknown6 = r.FloatList("sprite Unknown6"),
        Unknown7 = r.FloatBE(),
        Unknown8 = r.FloatBE(),
        Unknown9 = r.FloatBE(),
        Unknown10 = r.Vector3(),
        Unknown11 = r.Vector3(),
        Unknown12 = ReadFloats(ref r, 20),
        DrawInfo = SwarmDrawInfo.Read(ref r),
        Unknown13 = r.U8(),
        Unknown14 = r.FloatList("sprite Unknown14"),
        Unknown15 = r.FloatList("sprite Unknown15"),
    };

    private static float[] ReadFloats(ref SwarmReader r, int count)
    {
        var v = new float[count];
        for (int i = 0; i < count; i++) v[i] = r.FloatBE();
        return v;
    }
}
