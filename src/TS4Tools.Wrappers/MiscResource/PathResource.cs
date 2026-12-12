using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// One entry of <see cref="PathResource.Items"/> (Sims4Studio <c>Items</c>): a position, a rotation quaternion
/// (x, y, z, w) and, from version 2, a uint32.
/// </summary>
/// <param name="PositionX">x of Sims4Studio <c>Position</c>.</param>
/// <param name="PositionY">y of Sims4Studio <c>Position</c>.</param>
/// <param name="PositionZ">z of Sims4Studio <c>Position</c>.</param>
/// <param name="RotationX">x of Sims4Studio <c>Rotation</c> (a quaternion).</param>
/// <param name="RotationY">y of Sims4Studio <c>Rotation</c>.</param>
/// <param name="RotationZ">z of Sims4Studio <c>Rotation</c>.</param>
/// <param name="RotationW">w of Sims4Studio <c>Rotation</c>.</param>
/// <param name="Unknown1">
/// Sims4Studio <c>U1</c>: the uint32 that version 2 adds (0, or one of 100-102, 110-112, 200-202, 210-212, 600 and 601
/// in game data; meaning not established); null in version 1.
/// </param>
public readonly record struct PathItem(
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
/// Path (Sims4Studio <c>PathResource</c>): a counted list of items, each a position and a rotation.
/// Type ID: 0x3A1E944E
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 46-61.</para>
/// <para>The layout was verified against every resource of this type in the game install (330 resources with data,
/// 153 distinct contents, 2 to 103 items; 2 more index entries are deleted). Every resource is exactly
/// 8 + count * itemSize bytes:</para>
/// <code>
/// uint32 version (1 or 2), uint32 count,
/// count times: float x3 position, float x4 rotation, then in version 2 only: uint32 unknown1
/// (item size 28 in version 1, 32 in version 2)
/// </code>
/// <para>The 25 resources that exist in both versions (version 1 in the EP04 full build, version 2 in its delta) hold
/// the same floats; version 2 only adds the uint32, which is 0 in all of them.</para>
/// <para>The names come from the Sims4Studio exports of 2 resources (version 2: <c>3A1E944E:00000000:03D2B1441A3084AD</c>
/// and <c>3A1E944E:00000000:45ED3B2C25F26626</c>). They confirm the position (x, y, z) and the rotation quaternion
/// (x, y, z, w; Sims4Studio shows (0, 0, 0, 1) as "Identity"). Sims4Studio labels the version 2 uint32 only <c>U1</c>,
/// and it is 0 in both exports.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class PathResource : TypedResource
{
    /// <summary>Type ID for paths.</summary>
    public const uint TypeId = 0x3A1E944E;

    /// <summary>The older version found in game data (28-byte items).</summary>
    public const uint Version1 = 1;

    /// <summary>The newer version found in game data (32-byte items).</summary>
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

    /// <summary>Sims4Studio <c>Items</c>: the items, in file order.</summary>
    public IReadOnlyList<PathItem> Items { get; private set; } = [];

    /// <inheritdoc/>
    public PathResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Path");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Path", version, MaxSupportedVersion);

        int itemSize = version == Version1 ? 28 : 32;
        int count = reader.CheckCount(reader.ReadUInt32(), itemSize, "items");
        var items = new PathItem[count];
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
            items[i] = new PathItem(px, py, pz, rx, ry, rz, rw, unknown1);
        }
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        Items = items;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
