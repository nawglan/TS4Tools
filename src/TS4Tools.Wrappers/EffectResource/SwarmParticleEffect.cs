// Source: legacy s4pi has no wrapper for the Swarm visual effect types; legacy_references/Sims4Tools/s4pi Extras/
// Extensions/Extensions.txt line 256 names only 0xEA5118B0 ("_SWB"). The version 27 particle layout comes from a survey
// of every particle of the game install (36,901 in the merged library, 34,899 in the split files), all parsed
// byte-exactly. Version 7 comes from a survey of the 4,696 particles of the older library in ClientFullBuild0.package;
// its field order follows Gibbed.Sims4's particle reader (versions 1 to 7, zlib licence, see NOTICE). The named fields follow the Sims 3 s3pi EffectResource ParticleEffect; the TS4-only fields are
// UnknownN, numbered in file order. No code was copied from another project.

namespace TS4Tools.Wrappers;

/// <summary>The optional 37-byte structure of a particle (<see cref="SwarmParticleEffect.Unknown29"/>).</summary>
/// <param name="Unknown1">A vector.</param>
/// <param name="Unknown2">A byte (0 or 0x1E in game data).</param>
/// <param name="Unknown3">A vector pair.</param>
/// <param name="Unknown4">A vector pair.</param>
/// <param name="Unknown5">Four bytes read as a big-endian uint32 (always 0 in game data; type not provable).</param>
/// <param name="Unknown6">Four bytes read as a big-endian uint32 (always 0 in game data; type not provable).</param>
public readonly record struct SwarmParticleUnknownBlock(
    SwarmVector3 Unknown1, byte Unknown2, SwarmVector2 Unknown3, SwarmVector2 Unknown4, uint Unknown5, uint Unknown6)
{
    /// <summary>The size in bytes.</summary>
    public const int Size = 37;
}

/// <summary>The optional 7-byte structure of a particle (<see cref="SwarmParticleEffect.Unknown31"/>).</summary>
/// <param name="Unknown1">Four bytes read as a big-endian uint32 (0 in game data).</param>
/// <param name="Unknown2">A byte.</param>
/// <param name="Unknown3">A byte.</param>
/// <param name="Unknown4">A byte.</param>
public readonly record struct SwarmParticleUnknownTail(uint Unknown1, byte Unknown2, byte Unknown3, byte Unknown4);

/// <summary>
/// A particle emitter (section 1, version 27, or version 7 in the older library). Fields are in file order. Lists of
/// floats are curves (big-endian floats); colours, vectors and bounding boxes are little-endian. Version 7 lacks the
/// fields that TS4 added (they are null there) and stores <see cref="Flags"/> in 32 bits.
/// </summary>
public sealed class SwarmParticleEffect
{
    /// <summary>Flags (64-bit in version 27; 32-bit in version 7 and in Sims 3).</summary>
    public ulong Flags { get; private set; }

    /// <summary>Particle lifetime range.</summary>
    public SwarmVector2 ParticleLifetime { get; private set; }

    /// <summary>Preroll time.</summary>
    public float PrerollTime { get; private set; }

    /// <summary>Emit delay range.</summary>
    public SwarmVector2 EmitDelay { get; private set; }

    /// <summary>Emit retrigger range.</summary>
    public SwarmVector2 EmitRetrigger { get; private set; }

    /// <summary>Emit direction box.</summary>
    public SwarmBoundingBox EmitDirection { get; private set; }

    /// <summary>Emit speed range.</summary>
    public SwarmVector2 EmitSpeed { get; private set; }

    /// <summary>A big-endian float (TS4 only; 0 by default). Version 27 only; null in version 7.</summary>
    public float? Unknown1 { get; private set; }

    /// <summary>A big-endian float (TS4 only; 1 by default). Version 27 only; null in version 7.</summary>
    public float? Unknown2 { get; private set; }

    /// <summary>Emit volume box.</summary>
    public SwarmBoundingBox EmitVolume { get; private set; }

    /// <summary>Emit torus width.</summary>
    public float EmitTorusWidth { get; private set; }

    /// <summary>Rate curve.</summary>
    public IReadOnlyList<float> RateCurve { get; private set; } = [];

    /// <summary>Rate curve time.</summary>
    public float RateCurveTime { get; private set; }

    /// <summary>Rate curve cycles (16-bit here, 32-bit in a metaparticle).</summary>
    public ushort RateCurveCycles { get; private set; }

    /// <summary>Rate speed scale.</summary>
    public float RateSpeedScale { get; private set; }

    /// <summary>A big-endian float (1 or 0 in game data). Version 27 only; null in version 7.</summary>
    public float? Unknown3 { get; private set; }

    /// <summary>A curve. Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown4 { get; private set; }

    /// <summary>A curve. Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown5 { get; private set; }

    /// <summary>12 bytes, always 0 in game data (type not provable). Version 27 only; null in version 7.</summary>
    public IReadOnlyList<byte>? Unknown6 { get; private set; }

    /// <summary>A list, always empty in game data (read as big-endian floats). Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown7 { get; private set; }

    /// <summary>A curve. Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown8 { get; private set; }

    /// <summary>Four bytes read as a big-endian uint32 (always 0 in game data). Version 27 only; null in version 7.</summary>
    public uint? Unknown9 { get; private set; }

    /// <summary>A list, always empty in game data (read as big-endian floats). Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown10 { get; private set; }

    /// <summary>A curve. Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown11 { get; private set; }

    /// <summary>A list, always empty in game data (read as big-endian floats). Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown12 { get; private set; }

    /// <summary>Size curve.</summary>
    public IReadOnlyList<float> SizeCurve { get; private set; } = [];

    /// <summary>Size vary.</summary>
    public float SizeVary { get; private set; }

    /// <summary>Aspect curve.</summary>
    public IReadOnlyList<float> AspectCurve { get; private set; } = [];

    /// <summary>Aspect vary.</summary>
    public float AspectVary { get; private set; }

    /// <summary>Rotation vary.</summary>
    public float RotationVary { get; private set; }

    /// <summary>Rotation offset.</summary>
    public float RotationOffset { get; private set; }

    /// <summary>Rotation curve.</summary>
    public IReadOnlyList<float> RotationCurve { get; private set; } = [];

    /// <summary>Alpha curve.</summary>
    public IReadOnlyList<float> AlphaCurve { get; private set; } = [];

    /// <summary>Alpha vary.</summary>
    public float AlphaVary { get; private set; }

    /// <summary>Colour curve.</summary>
    public IReadOnlyList<SwarmColor> ColorCurve { get; private set; } = [];

    /// <summary>Colour vary.</summary>
    public SwarmColor ColorVary { get; private set; }

    /// <summary>Texture and draw settings.</summary>
    public SwarmDrawInfo DrawInfo { get; private set; }

    /// <summary>Physics type.</summary>
    public byte PhysicsType { get; private set; }

    /// <summary>Override set.</summary>
    public byte OverrideSet { get; private set; }

    /// <summary>Tile count U.</summary>
    public byte TileCountU { get; private set; }

    /// <summary>Tile count V.</summary>
    public byte TileCountV { get; private set; }

    /// <summary>Align mode.</summary>
    public byte AlignMode { get; private set; }

    /// <summary>Frame speed.</summary>
    public float FrameSpeed { get; private set; }

    /// <summary>Frame start.</summary>
    public byte FrameStart { get; private set; }

    /// <summary>Frame count.</summary>
    public byte FrameCount { get; private set; }

    /// <summary>Frame random.</summary>
    public byte FrameRandom { get; private set; }

    /// <summary>Directional forces sum.</summary>
    public SwarmVector3 DirectionalForcesSum { get; private set; }

    /// <summary>Wind strength.</summary>
    public float WindStrength { get; private set; }

    /// <summary>Gravity strength.</summary>
    public float GravityStrength { get; private set; }

    /// <summary>Radial force.</summary>
    public float RadialForce { get; private set; }

    /// <summary>Radial force location.</summary>
    public SwarmVector3 RadialForceLocation { get; private set; }

    /// <summary>Drag.</summary>
    public float Drag { get; private set; }

    /// <summary>Velocity stretch.</summary>
    public float VelocityStretch { get; private set; }

    /// <summary>Screw rate.</summary>
    public float ScrewRate { get; private set; }

    /// <summary>A curve (TS4 only). Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown13 { get; private set; }

    /// <summary>A big-endian float (TS4 only). Version 27 only; null in version 7.</summary>
    public float? Unknown14 { get; private set; }

    /// <summary>A curve (TS4 only). Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown15 { get; private set; }

    /// <summary>A big-endian float (TS4 only). Version 27 only; null in version 7.</summary>
    public float? Unknown16 { get; private set; }

    /// <summary>Wiggles.</summary>
    public IReadOnlyList<SwarmWiggle> Wiggles { get; private set; } = [];

    /// <summary>Screen bloom alpha rate.</summary>
    public byte ScreenBloomAlphaRate { get; private set; }

    /// <summary>Screen bloom alpha base.</summary>
    public byte ScreenBloomAlphaBase { get; private set; }

    /// <summary>Screen bloom size rate.</summary>
    public byte ScreenBloomSizeRate { get; private set; }

    /// <summary>Screen bloom size base.</summary>
    public byte ScreenBloomSizeBase { get; private set; }

    /// <summary>Loop box colour curve (empty in game data).</summary>
    public IReadOnlyList<SwarmColor> LoopBoxColorCurve { get; private set; } = [];

    /// <summary>Loop box alpha curve (empty in game data; read as big-endian floats).</summary>
    public IReadOnlyList<float> LoopBoxAlphaCurve { get; private set; } = [];

    /// <summary>Collision surfaces.</summary>
    public IReadOnlyList<SwarmSurface> Surfaces { get; private set; } = [];

    /// <summary>Map bounce.</summary>
    public float MapBounce { get; private set; }

    /// <summary>Map repulse height.</summary>
    public float MapRepulseHeight { get; private set; }

    /// <summary>Map repulse strength.</summary>
    public float MapRepulseStrength { get; private set; }

    /// <summary>Map repulse scout distance.</summary>
    public float MapRepulseScoutDistance { get; private set; }

    /// <summary>Map repulse vertical.</summary>
    public float MapRepulseVertical { get; private set; }

    /// <summary>Map repulse kill height.</summary>
    public float MapRepulseKillHeight { get; private set; }

    /// <summary>Probability of death.</summary>
    public float ProbabilityOfDeath { get; private set; }

    /// <summary>Altitude range (-10000 to 10000 by default).</summary>
    public SwarmVector2 AltitudeRange { get; private set; }

    /// <summary>Force map instance.</summary>
    public ulong ForceMapId { get; private set; }

    /// <summary>Emit rate map instance.</summary>
    public ulong EmitRateMapId { get; private set; }

    /// <summary>Emit colour map instance.</summary>
    public ulong EmitColorMapId { get; private set; }

    /// <summary>Random walk.</summary>
    public SwarmRandomWalk RandomWalk { get; private set; } = new();

    /// <summary>Attractor origin.</summary>
    public SwarmVector3 AttractorOrigin { get; private set; }

    /// <summary>A vector (TS4 only). Version 27 only; null in version 7.</summary>
    public SwarmVector3? Unknown17 { get; private set; }

    /// <summary>Attractor strength curve.</summary>
    public IReadOnlyList<float> AttractorStrengthCurve { get; private set; } = [];

    /// <summary>Attractor range.</summary>
    public float AttractorRange { get; private set; }

    /// <summary>Attractor kill range.</summary>
    public float AttractorKillRange { get; private set; }

    /// <summary>A byte (TS4 only; 0, 1 or 2 in game data). Version 27 only; null in version 7.</summary>
    public byte? Unknown18 { get; private set; }

    /// <summary>Path points.</summary>
    public IReadOnlyList<SwarmPathPoint> PathPoints { get; private set; } = [];

    /// <summary>A vector.</summary>
    public SwarmVector3 Unknown19 { get; private set; }

    /// <summary>A list of vectors.</summary>
    public IReadOnlyList<SwarmVector3> Unknown20 { get; private set; } = [];

    /// <summary>A byte (0, 1 or 2 in game data).</summary>
    public byte Unknown21 { get; private set; }

    /// <summary>A big-endian float.</summary>
    public float Unknown22 { get; private set; }

    /// <summary>A vector.</summary>
    public SwarmVector3 Unknown23 { get; private set; }

    /// <summary>A byte.</summary>
    public byte Unknown24 { get; private set; }

    /// <summary>A vector pair.</summary>
    public SwarmVector2 Unknown25 { get; private set; }

    /// <summary>A vector pair.</summary>
    public SwarmVector2 Unknown26 { get; private set; }

    /// <summary>A big-endian float.</summary>
    public float Unknown27 { get; private set; }

    /// <summary>A big-endian float.</summary>
    public float Unknown28 { get; private set; }

    /// <summary>Optional 37-byte structures; the file stores their count as one byte (0 or 1 in game data).</summary>
    public IReadOnlyList<SwarmParticleUnknownBlock> Unknown29 { get; private set; } = [];

    /// <summary>A flag byte (0 or 1 in game data); when it is not 0, <see cref="Unknown31"/> follows.</summary>
    public byte Unknown30 { get; private set; }

    /// <summary>The 7 bytes that follow a non-zero <see cref="Unknown30"/>; null otherwise.</summary>
    public SwarmParticleUnknownTail? Unknown31 { get; private set; }

    /// <summary>A curve. Version 27 only; null in version 7.</summary>
    public IReadOnlyList<float>? Unknown32 { get; private set; }

    /// <summary>A big-endian float. Version 27 only; null in version 7.</summary>
    public float? Unknown33 { get; private set; }

    /// <summary>A byte (0 or 1 in game data). Version 27 only; null in version 7.</summary>
    public byte? Unknown34 { get; private set; }

    /// <summary>A list of bytes. Version 27 only; null in version 7.</summary>
    public IReadOnlyList<byte>? Unknown35 { get; private set; }

    /// <summary>A list of vectors ((1, 1, 1) by default). Version 27 only; null in version 7.</summary>
    public IReadOnlyList<SwarmVector3>? Unknown36 { get; private set; }

    /// <summary>A vector. Version 27 only; null in version 7.</summary>
    public SwarmVector3? Unknown37 { get; private set; }

    /// <summary>A big-endian float (0.65 in game data). Version 27 only; null in version 7.</summary>
    public float? Unknown38 { get; private set; }

    /// <summary>A byte (0 or 1 in game data). Version 27 only; null in version 7.</summary>
    public byte? Unknown39 { get; private set; }

    /// <summary>A byte (0 or 1 in game data). Version 27 only; null in version 7.</summary>
    public byte? Unknown40 { get; private set; }

    internal static SwarmParticleEffect Read(ref SwarmReader r, ushort version)
    {
        bool current = version >= 27;
        var p = new SwarmParticleEffect();
        p.Flags = current ? r.U64() : r.U32();
        p.ParticleLifetime = r.Vector2();
        p.PrerollTime = r.FloatBE();
        p.EmitDelay = r.Vector2();
        p.EmitRetrigger = r.Vector2();
        p.EmitDirection = r.BoundingBox();
        p.EmitSpeed = r.Vector2();
        if (current)
        {
            p.Unknown1 = r.FloatBE();
            p.Unknown2 = r.FloatBE();
        }

        p.EmitVolume = r.BoundingBox();
        p.EmitTorusWidth = r.FloatBE();
        p.RateCurve = r.FloatList("particle rate curve");
        p.RateCurveTime = r.FloatBE();
        p.RateCurveCycles = r.U16();
        p.RateSpeedScale = r.FloatBE();
        if (current)
        {
            p.Unknown3 = r.FloatBE();
            p.Unknown4 = r.FloatList("particle Unknown4");
            p.Unknown5 = r.FloatList("particle Unknown5");
            p.Unknown6 = r.Bytes(12);
            p.Unknown7 = r.FloatList("particle Unknown7");
            p.Unknown8 = r.FloatList("particle Unknown8");
            p.Unknown9 = r.U32();
            p.Unknown10 = r.FloatList("particle Unknown10");
            p.Unknown11 = r.FloatList("particle Unknown11");
            p.Unknown12 = r.FloatList("particle Unknown12");
        }

        p.SizeCurve = r.FloatList("particle size curve");
        p.SizeVary = r.FloatBE();
        p.AspectCurve = r.FloatList("particle aspect curve");
        p.AspectVary = r.FloatBE();
        p.RotationVary = r.FloatBE();
        p.RotationOffset = r.FloatBE();
        p.RotationCurve = r.FloatList("particle rotation curve");
        p.AlphaCurve = r.FloatList("particle alpha curve");
        p.AlphaVary = r.FloatBE();
        p.ColorCurve = r.ColorList("particle color curve");
        p.ColorVary = r.Color();
        p.DrawInfo = SwarmDrawInfo.Read(ref r);
        p.PhysicsType = r.U8();
        p.OverrideSet = r.U8();
        p.TileCountU = r.U8();
        p.TileCountV = r.U8();
        p.AlignMode = r.U8();
        p.FrameSpeed = r.FloatBE();
        p.FrameStart = r.U8();
        p.FrameCount = r.U8();
        p.FrameRandom = r.U8();
        p.DirectionalForcesSum = r.Vector3();
        p.WindStrength = r.FloatBE();
        p.GravityStrength = r.FloatBE();
        p.RadialForce = r.FloatBE();
        p.RadialForceLocation = r.Vector3();
        p.Drag = r.FloatBE();
        p.VelocityStretch = r.FloatBE();
        p.ScrewRate = r.FloatBE();
        if (current)
        {
            p.Unknown13 = r.FloatList("particle Unknown13");
            p.Unknown14 = r.FloatBE();
            p.Unknown15 = r.FloatList("particle Unknown15");
            p.Unknown16 = r.FloatBE();
        }

        p.Wiggles = SwarmWiggle.ReadList(ref r);
        p.ScreenBloomAlphaRate = r.U8();
        p.ScreenBloomAlphaBase = r.U8();
        p.ScreenBloomSizeRate = r.U8();
        p.ScreenBloomSizeBase = r.U8();
        p.LoopBoxColorCurve = r.ColorList("particle loop box color curve");
        p.LoopBoxAlphaCurve = r.FloatList("particle loop box alpha curve");
        p.Surfaces = SwarmSurface.ReadList(ref r);
        p.MapBounce = r.FloatBE();
        p.MapRepulseHeight = r.FloatBE();
        p.MapRepulseStrength = r.FloatBE();
        p.MapRepulseScoutDistance = r.FloatBE();
        p.MapRepulseVertical = r.FloatBE();
        p.MapRepulseKillHeight = r.FloatBE();
        p.ProbabilityOfDeath = r.FloatBE();
        p.AltitudeRange = r.Vector2();
        p.ForceMapId = r.U64();
        p.EmitRateMapId = r.U64();
        p.EmitColorMapId = r.U64();
        p.RandomWalk = SwarmRandomWalk.Read(ref r);
        p.AttractorOrigin = r.Vector3();
        if (current)
        {
            p.Unknown17 = r.Vector3();
        }

        p.AttractorStrengthCurve = r.FloatList("particle attractor strength curve");
        p.AttractorRange = r.FloatBE();
        p.AttractorKillRange = r.FloatBE();
        if (current)
        {
            p.Unknown18 = r.U8();
        }

        p.PathPoints = SwarmPathPoint.ReadList(ref r);
        p.Unknown19 = r.Vector3();
        p.Unknown20 = r.Vector3List("particle Unknown20");
        p.Unknown21 = r.U8();
        p.Unknown22 = r.FloatBE();
        p.Unknown23 = r.Vector3();
        p.Unknown24 = r.U8();
        p.Unknown25 = r.Vector2();
        p.Unknown26 = r.Vector2();
        p.Unknown27 = r.FloatBE();
        p.Unknown28 = r.FloatBE();
        p.Unknown29 = ReadBlocks(ref r);
        p.Unknown30 = r.U8();
        if (p.Unknown30 != 0)
            p.Unknown31 = new SwarmParticleUnknownTail(r.U32(), r.U8(), r.U8(), r.U8());
        if (current)
        {
            p.Unknown32 = r.FloatList("particle Unknown32");
            p.Unknown33 = r.FloatBE();
            p.Unknown34 = r.U8();
            p.Unknown35 = r.ByteList("particle Unknown35");
            p.Unknown36 = r.Vector3List("particle Unknown36");
            p.Unknown37 = r.Vector3();
            p.Unknown38 = r.FloatBE();
            p.Unknown39 = r.U8();
            p.Unknown40 = r.U8();
        }

        return p;
    }

    private static SwarmParticleUnknownBlock[] ReadBlocks(ref SwarmReader r)
    {
        int n = r.U8();
        if (n > r.Remaining / SwarmParticleUnknownBlock.Size)
            throw r.Error($"particle Unknown29: {n} structures do not fit in the {r.Remaining} bytes that remain");
        var v = n == 0 ? [] : new SwarmParticleUnknownBlock[n];
        for (int i = 0; i < n; i++)
            v[i] = new SwarmParticleUnknownBlock(r.Vector3(), r.U8(), r.Vector2(), r.Vector2(), r.U32(), r.U32());
        return v;
    }
}
