// Source: legacy s4pi has no wrapper for the Swarm visual effect types; legacy_references/Sims4Tools/s4pi Extras/
// Extensions/Extensions.txt line 256 names only 0xEA5118B0 ("_SWB"). The layout comes from a survey of every resource
// of types 0x1B192049, 0xEA5118B0 and 0x1B19204A in the game install (12,215 resources, all parsed byte-exactly).
// Names of the shared structures follow the Sims 3 s3pi EffectResource wrapper (ResourceReference = draw info,
// TransformElement, Surface, RandomWalk, Wiggle, PathPoint) and Gibbed.Sims4's Swarm reader (zlib licence, see NOTICE).
// No code was copied from either project: only the names and the surveyed layout are used.

namespace TS4Tools.Wrappers;

/// <summary>The component families of a Swarm file. The value is the section type number in the file.</summary>
public enum SwarmComponentType : byte
{
    /// <summary>Not a component: a block of this type references another visual effect of the same file.</summary>
    VisualEffect = 0,

    /// <summary>Particle emitter (section 1, version 27).</summary>
    Particle = 1,

    /// <summary>Emitter of child effects (section 2, version 4).</summary>
    Metaparticle = 2,

    /// <summary>Projected texture (section 3, version 2).</summary>
    Decal = 3,

    /// <summary>A timed sequence of other effects (section 4, version 1).</summary>
    Sequence = 4,

    /// <summary>Sound (section 5, version 10).</summary>
    Sound = 5,

    /// <summary>Camera shake (section 6, version 1).</summary>
    Shake = 6,

    /// <summary>Camera effect (section 7; always empty in game data, its layout is unknown).</summary>
    Camera = 7,

    /// <summary>Model effect (section 8; always empty in game data, its layout is unknown).</summary>
    Model = 8,

    /// <summary>Screen effect (section 9; always empty in game data, its layout is unknown).</summary>
    Screen = 9,

    /// <summary>Game message effect (section 11, version 1).</summary>
    Game = 11,

    /// <summary>Fast particle effect (section 12; always empty in game data, its layout is unknown).</summary>
    FastParticle = 12,

    /// <summary>Distributes copies of an effect over a surface (section 13, version 1).</summary>
    Distribute = 13,

    /// <summary>Ribbon trail (section 14, version 3).</summary>
    Ribbon = 14,

    /// <summary>Sprite or beam (section 15, version 5).</summary>
    Sprite = 15,
}

/// <summary>The set of section versions that a Swarm file uses.</summary>
public enum SwarmLayout
{
    /// <summary>The versions of the current game data (particle 27, metaparticle 4, sound 10, ribbon 3, visual effect 16).</summary>
    Current = 0,

    /// <summary>
    /// The older versions of the library copy in <c>ClientFullBuild0.package</c> (particle 7, metaparticle 1, sound 2,
    /// ribbon 2, visual effect 3, no sprite section).
    /// </summary>
    Older = 1,
}

/// <summary>Two little-endian floats.</summary>
/// <param name="X">First value.</param>
/// <param name="Y">Second value.</param>
public readonly record struct SwarmVector2(float X, float Y);

/// <summary>Three little-endian floats.</summary>
/// <param name="X">First value.</param>
/// <param name="Y">Second value.</param>
/// <param name="Z">Third value.</param>
public readonly record struct SwarmVector3(float X, float Y, float Z);

/// <summary>A bounding box: minimum and maximum corner (24 bytes, little-endian floats).</summary>
/// <param name="Min">Minimum corner.</param>
/// <param name="Max">Maximum corner.</param>
public readonly record struct SwarmBoundingBox(SwarmVector3 Min, SwarmVector3 Max);

/// <summary>An RGB colour (three little-endian floats).</summary>
/// <param name="R">Red.</param>
/// <param name="G">Green.</param>
/// <param name="B">Blue.</param>
public readonly record struct SwarmColor(float R, float G, float B);

/// <summary>A 3x3 matrix, row major (nine little-endian floats).</summary>
/// <param name="Row0">First row.</param>
/// <param name="Row1">Second row.</param>
/// <param name="Row2">Third row.</param>
public readonly record struct SwarmMatrix3(SwarmVector3 Row0, SwarmVector3 Row1, SwarmVector3 Row2);

/// <summary>
/// How a component is drawn: the texture or model and its draw settings (31 bytes; s3pi <c>ResourceReference</c>).
/// </summary>
/// <param name="ResourceId">Instance of the texture or model, or all bits set for none.</param>
/// <param name="Format">Format byte.</param>
/// <param name="DrawMode">Draw mode; every value in game data has bit 0x80 set.</param>
/// <param name="DrawValue">Draw value. It is always present in the file (s3pi read it only when bit 0x80 of the draw
/// mode is set, which is true in all game data).</param>
/// <param name="DrawFlags">Draw flags.</param>
/// <param name="Buffer">Buffer.</param>
/// <param name="Layer">Layer.</param>
/// <param name="SortOffset">Sort offset.</param>
/// <param name="SecondaryResourceId">A second instance, usually all bits set.</param>
public readonly record struct SwarmDrawInfo(
    ulong ResourceId,
    byte Format,
    byte DrawMode,
    float DrawValue,
    ushort DrawFlags,
    byte Buffer,
    ushort Layer,
    float SortOffset,
    ulong SecondaryResourceId)
{
    /// <summary>The size in bytes.</summary>
    public const int Size = 31;

    internal static SwarmDrawInfo Read(ref SwarmReader r) =>
        new(r.U64(), r.U8(), r.U8(), r.FloatBE(), r.U16(), r.U8(), r.U16(), r.FloatBE(), r.U64());
}

/// <summary>A transform (54 bytes; s3pi <c>TransformElement</c>).</summary>
/// <param name="Flags">Flags.</param>
/// <param name="Scale">Uniform scale (big-endian).</param>
/// <param name="Orientation">Rotation matrix (little-endian).</param>
/// <param name="Position">Translation (little-endian).</param>
public readonly record struct SwarmTransform(ushort Flags, float Scale, SwarmMatrix3 Orientation, SwarmVector3 Position)
{
    /// <summary>The size in bytes.</summary>
    public const int Size = 54;

    internal static SwarmTransform Read(ref SwarmReader r) =>
        new(r.U16(), r.FloatBE(), new SwarmMatrix3(r.Vector3(), r.Vector3(), r.Vector3()), r.Vector3());
}

/// <summary>A wiggle (28 bytes; s3pi <c>Wiggle</c>).</summary>
/// <param name="TimeRate">Time rate (big-endian).</param>
/// <param name="RateDirection">Rate direction.</param>
/// <param name="WiggleDirection">Wiggle direction.</param>
public readonly record struct SwarmWiggle(float TimeRate, SwarmVector3 RateDirection, SwarmVector3 WiggleDirection)
{
    /// <summary>The size in bytes.</summary>
    public const int Size = 28;

    internal static SwarmWiggle Read(ref SwarmReader r) => new(r.FloatBE(), r.Vector3(), r.Vector3());

    internal static SwarmWiggle[] ReadList(ref SwarmReader r)
    {
        int n = r.Count(Size, "wiggles");
        var v = n == 0 ? [] : new SwarmWiggle[n];
        for (int i = 0; i < n; i++) v[i] = Read(ref r);
        return v;
    }
}

/// <summary>A point of a path (28 bytes; s3pi <c>PathPoint</c>).</summary>
/// <param name="Position">Position.</param>
/// <param name="Velocity">Velocity.</param>
/// <param name="Time">Time (big-endian).</param>
public readonly record struct SwarmPathPoint(SwarmVector3 Position, SwarmVector3 Velocity, float Time)
{
    /// <summary>The size in bytes.</summary>
    public const int Size = 28;

    internal static SwarmPathPoint[] ReadList(ref SwarmReader r)
    {
        int n = r.Count(Size, "path points");
        var v = n == 0 ? [] : new SwarmPathPoint[n];
        for (int i = 0; i < n; i++) v[i] = new SwarmPathPoint(r.Vector3(), r.Vector3(), r.FloatBE());
        return v;
    }
}

/// <summary>A collision surface (s3pi <c>Surface</c>).</summary>
public sealed class SwarmSurface
{
    /// <summary>The smallest size in bytes (empty strings and no points).</summary>
    public const int MinSize = 4 + 8 + 20 + 1 + 1 + 4;

    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Instance of the surface resource.</summary>
    public ulong ResourceId { get; init; }

    /// <summary>Bounce.</summary>
    public float Bounce { get; init; }

    /// <summary>Slide.</summary>
    public float Slide { get; init; }

    /// <summary>Collision radius.</summary>
    public float CollisionRadius { get; init; }

    /// <summary>Probability of death on contact.</summary>
    public float DeathProbability { get; init; }

    /// <summary>Pin offset.</summary>
    public float PinOffset { get; init; }

    /// <summary>First string (meaning not known).</summary>
    public string Unknown1 { get; init; } = string.Empty;

    /// <summary>Second string (meaning not known).</summary>
    public string Unknown2 { get; init; } = string.Empty;

    /// <summary>Points of the surface.</summary>
    public IReadOnlyList<SwarmVector3> Points { get; init; } = [];

    internal static SwarmSurface Read(ref SwarmReader r) => new()
    {
        Flags = r.U32(),
        ResourceId = r.U64(),
        Bounce = r.FloatBE(),
        Slide = r.FloatBE(),
        CollisionRadius = r.FloatBE(),
        DeathProbability = r.FloatBE(),
        PinOffset = r.FloatBE(),
        Unknown1 = r.String(),
        Unknown2 = r.String(),
        Points = r.Vector3List("surface points"),
    };

    internal static SwarmSurface[] ReadList(ref SwarmReader r)
    {
        int n = r.Count(MinSize, "surfaces");
        var v = n == 0 ? [] : new SwarmSurface[n];
        for (int i = 0; i < n; i++) v[i] = Read(ref r);
        return v;
    }
}

/// <summary>A random walk (s3pi <c>RandomWalk</c>).</summary>
public sealed class SwarmRandomWalk
{
    /// <summary>Time range.</summary>
    public SwarmVector2 Time { get; init; }

    /// <summary>Strength range.</summary>
    public SwarmVector2 Strength { get; init; }

    /// <summary>Turn range.</summary>
    public float TurnRange { get; init; }

    /// <summary>Turn offset.</summary>
    public float TurnOffset { get; init; }

    /// <summary>Mix.</summary>
    public float Mix { get; init; }

    /// <summary>Turn offsets (big-endian floats).</summary>
    public IReadOnlyList<float> TurnOffsets { get; init; } = [];

    /// <summary>Walk loop type.</summary>
    public byte WalkLoopType { get; init; }

    internal static SwarmRandomWalk Read(ref SwarmReader r) => new()
    {
        Time = r.Vector2(),
        Strength = r.Vector2(),
        TurnRange = r.FloatBE(),
        TurnOffset = r.FloatBE(),
        Mix = r.FloatBE(),
        TurnOffsets = r.FloatList("random walk turn offsets"),
        WalkLoopType = r.U8(),
    };
}

/// <summary>One section header of a Swarm file.</summary>
/// <param name="Type">Section type: the component type, or the auxiliary type for <paramref name="IsAuxiliary"/>.</param>
/// <param name="Version">Section version.</param>
/// <param name="Count">Number of items.</param>
/// <param name="Offset">Offset of the first item from the start of the resource.</param>
/// <param name="IsAuxiliary">True for an auxiliary section (0 = maps, 1 = material).</param>
public readonly record struct SwarmSection(ushort Type, ushort Version, int Count, int Offset, bool IsAuxiliary);

/// <summary>One visual effect of a Swarm file: its index, its id (FNV-1 64 of the name) and its name.</summary>
/// <param name="Index">Index in <c>VisualEffects</c>.</param>
/// <param name="Iid">The effect id from the id table; it equals FNV-1 64 of <paramref name="Name"/> in all game data.</param>
/// <param name="Name">The effect name from the name table.</param>
public readonly record struct SwarmEffectName(int Index, ulong Iid, string Name)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Index}: 0x{Iid:X16} {Name}";
}

/// <summary>An entry of the id table of a Swarm file, in file order.</summary>
/// <param name="Index">Index of the visual effect.</param>
/// <param name="Iid">The effect id.</param>
public readonly record struct SwarmIdEntry(int Index, ulong Iid)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Index}: 0x{Iid:X16}";
}

/// <summary>An entry of the name table of a Swarm file, in file order.</summary>
/// <param name="Index">Index of the visual effect.</param>
/// <param name="Name">The effect name.</param>
public readonly record struct SwarmNameEntry(int Index, string Name)
{
    /// <inheritdoc/>
    public override string ToString() => $"{Index}: {Name}";
}

/// <summary>
/// A read-only list whose items are parsed on access from the original bytes. The resource validates every item when
/// it is created; this list only records where each item starts, so a large library costs little memory. Each access
/// parses a new copy of the item.
/// </summary>
/// <typeparam name="T">The item type.</typeparam>
public sealed class SwarmItemList<T> : IReadOnlyList<T>
{
    internal delegate T ItemReader(ref SwarmReader reader, ushort version);

    private readonly byte[] _raw;
    private readonly int[] _offsets;
    private readonly ItemReader? _read;
    private readonly string _name;

    internal SwarmItemList(byte[] raw, int[] offsets, ItemReader read, string name, ushort version)
    {
        _raw = raw;
        _offsets = offsets;
        _read = read;
        _name = name;
        Version = version;
    }

    private SwarmItemList()
    {
        _raw = [];
        _offsets = [];
        _name = string.Empty;
    }

    /// <summary>An empty list.</summary>
    internal static SwarmItemList<T> Empty { get; } = new();

    /// <summary>The section version of the items (0 for an empty list without a section).</summary>
    public ushort Version { get; }

    /// <summary>Number of items.</summary>
    public int Count => _offsets.Length;

    /// <summary>Parses and returns the item at <paramref name="index"/>.</summary>
    public T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _offsets.Length);
            var reader = new SwarmReader(_raw, _name, _offsets[index]);
            return _read!(ref reader, Version);
        }
    }

    /// <summary>Offset of item <paramref name="index"/> from the start of the resource.</summary>
    public int GetOffset(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _offsets.Length);
        return _offsets[index];
    }

    /// <inheritdoc/>
    public IEnumerator<T> GetEnumerator()
    {
        for (int i = 0; i < _offsets.Length; i++) yield return this[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
