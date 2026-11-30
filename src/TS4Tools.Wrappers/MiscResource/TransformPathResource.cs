using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// One point of a <see cref="TransformPathResource"/>: three floats that read as a position, four floats that read as
/// a rotation quaternion (x, y, z, w) and, from version 2, a uint32.
/// </summary>
/// <param name="PositionX">First float. Inferred from the values, not confirmed: position x.</param>
/// <param name="PositionY">Second float. Inferred from the values, not confirmed: position y.</param>
/// <param name="PositionZ">Third float. Inferred from the values, not confirmed: position z.</param>
/// <param name="RotationX">Fourth float. Inferred from the values, not confirmed: rotation x.</param>
/// <param name="RotationY">Fifth float. Inferred from the values, not confirmed: rotation y.</param>
/// <param name="RotationZ">Sixth float. Inferred from the values, not confirmed: rotation z.</param>
/// <param name="RotationW">Seventh float. Inferred from the values, not confirmed: rotation w.</param>
/// <param name="Unknown1">
/// The uint32 that version 2 adds (0, or one of 100-102, 110-112, 200-202, 210-212, 600 and 601 in game data; meaning
/// not established); null in version 1.
/// </param>
public readonly record struct TransformPathPoint(
    float PositionX, float PositionY, float PositionZ,
    float RotationX, float RotationY, float RotationZ, float RotationW,
    uint? Unknown1)
{
    /// <summary>The position, the rotation and, when present, the version 2 value.</summary>
    public override string ToString() => FormattableString.Invariant(
        $"({PositionX:R}, {PositionY:R}, {PositionZ:R}) ({RotationX:R}, {RotationY:R}, {RotationZ:R}, {RotationW:R})")
        + (Unknown1 is { } u ? FormattableString.Invariant($" {u}") : "");
}

/// <summary>
/// A counted list of points, each a position and a rotation: a path of transforms.
/// Type ID: 0x3A1E944E
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 46-61.</para>
/// <para>The layout was verified against every resource of this type in the game install (330 resources with data,
/// 153 distinct contents, 2 to 103 points; 2 more index entries are deleted). Every resource is exactly
/// 8 + count * pointSize bytes:</para>
/// <code>
/// uint32 version (1 or 2), uint32 count,
/// count times: float x3, float x4, then in version 2 only: uint32 unknown1
/// (point size 28 in version 1, 32 in version 2)
/// </code>
/// <para>The 25 resources that exist in both versions (version 1 in the EP04 full build, version 2 in its delta) hold
/// the same floats; version 2 only adds the uint32, which is 0 in all of them.</para>
/// <para>The field names are inferred, not confirmed: the first point is (0, 0, 0) (0, 0, 0, 1) in 112 of 330
/// resources, the third float grows steadily along the long paths, and the four floats have a length between 0.71 and
/// 1.0 (most are 1.0), which fits a rotation quaternion stored as x, y, z, w. No other resource type shares the
/// instance ids, so nothing names the type. The version 2 uint32 has a neutral name.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class TransformPathResource : TypedResource
{
    /// <summary>Type ID for transform paths.</summary>
    public const uint TypeId = 0x3A1E944E;

    /// <summary>The older version found in game data (28-byte points).</summary>
    public const uint Version1 = 1;

    /// <summary>The newer version found in game data (32-byte points).</summary>
    public const uint Version2 = 2;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version2;

    /// <summary>The versions the wrapper reads, in ascending order.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version1, Version2];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (1 or 2); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>The points, in file order.</summary>
    public IReadOnlyList<TransformPathPoint> Points { get; private set; } = [];

    /// <inheritdoc/>
    public TransformPathResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Transform path");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Transform path", version, MaxSupportedVersion);

        int pointSize = version == Version1 ? 28 : 32;
        int count = reader.CheckCount(reader.ReadUInt32(), pointSize, "points");
        var points = new TransformPathPoint[count];
        for (int i = 0; i < count; i++)
        {
            float px = reader.ReadSingle();
            float py = reader.ReadSingle();
            float pz = reader.ReadSingle();
            float rx = reader.ReadSingle();
            float ry = reader.ReadSingle();
            float rz = reader.ReadSingle();
            float rw = reader.ReadSingle();
            uint? unknown1 = version == Version2 ? reader.ReadUInt32() : null;
            points[i] = new TransformPathPoint(px, py, pz, rx, ry, rz, rw, unknown1);
        }
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        Points = points;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
