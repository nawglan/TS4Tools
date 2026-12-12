using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>One entry of a <see cref="SyncPointSchemaResource"/>.</summary>
/// <param name="Target">Sims4Studio's <c>Target</c>: a 32-bit hash.</param>
/// <param name="Value">Sims4Studio's <c>Value</c>.</param>
/// <param name="Timecode">Sims4Studio's <c>Timecode</c>.</param>
public readonly record struct SyncPoint(uint Target, float Value, float Timecode)
{
    /// <summary>The target in hex, then the value and the timecode.</summary>
    public override string ToString() =>
        FormattableString.Invariant($"0x{Target:X8}: value {Value:R}, timecode {Timecode:R}");
}

/// <summary>
/// Sync point schema (Sims4Studio <c>SyncPointSchemaResource</c>): a counted list of points.
/// Type ID: 0x2D277213
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either).</para>
/// <para>The layout was verified against every resource of this type in the game install (34 resources, 15 distinct
/// contents, 1 to 11 points). Every resource is exactly 4 + 12 * count bytes:</para>
/// <code>
/// uint32 count, then count times: uint32 target, float value, float timecode
/// </code>
/// <para>There is no version field: the first uint32 is the count. The names come from Sims4Studio JSON exports of
/// <c>2D277213:00000000:2640942F73C87153</c> (1 point) and <c>2D277213:00000000:DCD89C60EB79522D</c> (11 points); every
/// value of both exports matches the bytes.</para>
/// <para>The original bytes are kept and written back unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class SyncPointSchemaResource : TypedResource
{
    /// <summary>Type ID for sync point schemas.</summary>
    public const uint TypeId = 0x2D277213;

    private const int PointSize = 12;

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>The points (Sims4Studio's <c>Points</c>), in file order.</summary>
    public IReadOnlyList<SyncPoint> Points { get; private set; } = [];

    /// <inheritdoc/>
    public SyncPointSchemaResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Sync point schema");
        int count = reader.CheckCount(reader.ReadUInt32(), PointSize, "points");
        var points = new SyncPoint[count];
        for (int i = 0; i < count; i++)
            points[i] = new SyncPoint(reader.ReadUInt32(), reader.ReadSingle(), reader.ReadSingle());
        reader.ExpectEnd();

        _raw = data.ToArray();
        Points = points;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
