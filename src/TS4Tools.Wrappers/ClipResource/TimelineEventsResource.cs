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
/// The payload of a "Sound" or "UnmuteLocomotionSoundEvent" timeline event (Sims4Studio <c>U3</c>): one uint32 value.
/// The meaning of the value is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
public readonly record struct TimelineSoundEvent(uint Unknown3);

/// <summary>
/// The payload of a "Script" timeline event (Sims4Studio <c>U3</c> to <c>U5</c>): two uint32 values and a float.
/// The meaning of the values is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Unknown4">Sims4Studio <c>U4</c>.</param>
/// <param name="Unknown5">Sims4Studio <c>U5</c>: a float (for example 20).</param>
public readonly record struct TimelineScriptEvent(uint Unknown3, uint Unknown4, float Unknown5);

/// <summary>
/// The payload of an "EnableLocomotionVFXEvent" timeline event (Sims4Studio <c>U3</c> to <c>U5</c>): two uint32 values
/// and a uint16. The meaning of the values is not established.
/// </summary>
/// <param name="Unknown3">Sims4Studio <c>U3</c>.</param>
/// <param name="Unknown4">Sims4Studio <c>U4</c>.</param>
/// <param name="Unknown5">Sims4Studio <c>U5</c>: a uint16.</param>
public readonly record struct TimelineEnableLocomotionVfxEvent(uint Unknown3, uint Unknown4, ushort Unknown5);

/// <summary>
/// One entry of <see cref="TimelineEventsResource.EventData"/> (Sims4Studio <c>EventData</c>): an event type, two header
/// values and a payload whose length depends on the type.
/// </summary>
/// <remarks>
/// Sims4Studio shows the payload of the event types it names as the fields <c>U3</c> to <c>U7</c>. The wrapper gives
/// them through one typed property for each named type: <see cref="Parent"/>, <see cref="Unparent"/>,
/// <see cref="Sound"/>, <see cref="Script"/>, <see cref="UnmuteLocomotionSound"/> and
/// <see cref="EnableLocomotionVfx"/>. Each one is null for an event of another type. The payload of the other types
/// stays raw in <see cref="Payload"/>.
/// </remarks>
/// <param name="Type">
/// Sims4Studio <c>Type</c>: the event type. Sims4Studio names <see cref="ParentType"/>, <see cref="UnparentType"/>,
/// <see cref="SoundType"/>, <see cref="ScriptType"/>, <see cref="UnmuteLocomotionSoundEventType"/> and
/// <see cref="EnableLocomotionVfxEventType"/>. The other values in game data (see the class remarks) have no name in an
/// export.
/// </param>
/// <param name="Unknown1">Sims4Studio <c>U1</c>: first header value after the type (meaning not established).</param>
/// <param name="Unknown2">
/// Sims4Studio <c>U2</c>: second header value after the type (0, 1, 2 or 4 in game data; meaning not established).
/// </param>
/// <param name="Payload">The bytes after the header; the length is fixed for each type.</param>
public readonly record struct TimelineEvent(uint Type, uint Unknown1, uint Unknown2, ReadOnlyMemory<byte> Payload)
{
    /// <summary>The event type that Sims4Studio shows as "Parent" (20-byte payload: five uint32).</summary>
    public const uint ParentType = 1;

    /// <summary>The event type that Sims4Studio shows as "Unparent" (20-byte payload: five uint32).</summary>
    public const uint UnparentType = 2;

    /// <summary>The event type that Sims4Studio shows as "Sound" (4-byte payload: one uint32).</summary>
    public const uint SoundType = 3;

    /// <summary>The event type that Sims4Studio shows as "Script" (12-byte payload: two uint32 and a float).</summary>
    public const uint ScriptType = 4;

    /// <summary>
    /// The event type that Sims4Studio shows as "UnmuteLocomotionSoundEvent" (4-byte payload: one uint32).
    /// </summary>
    public const uint UnmuteLocomotionSoundEventType = 0x07807B9D;

    /// <summary>
    /// The event type that Sims4Studio shows as "EnableLocomotionVFXEvent" (10-byte payload: two uint32 and a uint16).
    /// </summary>
    public const uint EnableLocomotionVfxEventType = 0xF6D864D1;

    /// <summary>The fields of a "Parent" event; null for another type.</summary>
    public TimelineParentEvent? Parent => Type == ParentType ? ReadParent() : null;

    /// <summary>The fields of an "Unparent" event; null for another type.</summary>
    public TimelineParentEvent? Unparent => Type == UnparentType ? ReadParent() : null;

    /// <summary>The field of a "Sound" event; null for another type.</summary>
    public TimelineSoundEvent? Sound => Type == SoundType ? ReadSound() : null;

    /// <summary>The fields of a "Script" event; null for another type.</summary>
    public TimelineScriptEvent? Script =>
        Type == ScriptType && Payload.Length >= 12
            ? new TimelineScriptEvent(Word(0), Word(4), BinaryPrimitives.ReadSingleLittleEndian(Payload.Span[8..]))
            : null;

    /// <summary>The field of an "UnmuteLocomotionSoundEvent" event; null for another type.</summary>
    public TimelineSoundEvent? UnmuteLocomotionSound => Type == UnmuteLocomotionSoundEventType ? ReadSound() : null;

    /// <summary>The fields of an "EnableLocomotionVFXEvent" event; null for another type.</summary>
    public TimelineEnableLocomotionVfxEvent? EnableLocomotionVfx =>
        Type == EnableLocomotionVfxEventType && Payload.Length >= 10
            ? new TimelineEnableLocomotionVfxEvent(
                Word(0), Word(4), BinaryPrimitives.ReadUInt16LittleEndian(Payload.Span[8..]))
            : null;

    // A parsed event has the payload length of its type (TimelineEventsResource.PayloadSizes); an event built by hand
    // may be shorter, so a typed property whose fields do not fit is null.
    private TimelineParentEvent? ReadParent() =>
        Payload.Length >= 20 ? new TimelineParentEvent(Word(0), Word(4), Word(8), Word(12), Word(16)) : null;

    private TimelineSoundEvent? ReadSound() => Payload.Length >= 4 ? new TimelineSoundEvent(Word(0)) : null;

    private uint Word(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(Payload.Span[offset..]);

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

    /// <summary>The type in hex, the two header values, then the typed fields or the payload in hex.</summary>
    public override string ToString()
    {
        string fields = Type switch
        {
            ParentType when Parent is { } v => $"Parent {v}",
            UnparentType when Unparent is { } v => $"Unparent {v}",
            SoundType when Sound is { } v => $"Sound {v}",
            ScriptType when Script is { } v => $"Script {v}",
            UnmuteLocomotionSoundEventType when UnmuteLocomotionSound is { } v => $"UnmuteLocomotionSoundEvent {v}",
            EnableLocomotionVfxEventType when EnableLocomotionVfx is { } v => $"EnableLocomotionVFXEvent {v}",
            _ => $"payload {Convert.ToHexString(Payload.Span)}",
        };
        return $"0x{Type:X8}: {Unknown1}, {Unknown2}, {fields}";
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
/// <para>The type and property names come from the Sims4Studio exports of 3 resources (version 6:
/// <c>06AC244F:00000000:0048178E2BE00F76</c>, <c>06AC244F:00000000:00A61BB6B5C9CAC4</c> and
/// <c>06AC244F:00000000:0599623C4B13EC9D</c>). They show the header values as <c>U1</c> and <c>U2</c> and split the
/// payload of the six types they name into the fields <c>U3</c> to <c>U7</c>, which match the payload lengths above
/// (<see cref="TimelineEvent"/> has one typed property for each of these types):
/// "Parent" (1) and "Unparent" (2) five uint32 (<c>U3</c> to <c>U7</c>); "Sound" (3) and "UnmuteLocomotionSoundEvent"
/// (0x07807B9D) one uint32 (<c>U3</c>); "Script" (4) two uint32 and a float (<c>U3</c>, <c>U4</c>, <c>U5</c>, for example
/// 20); "EnableLocomotionVFXEvent" (0xF6D864D1) two uint32 and a uint16 (<c>U3</c>, <c>U4</c>, <c>U5</c>). The display
/// name that Sims4Studio shows is the name of the clip and is not in the resource.</para>
/// <para>What is confirmed: the instance id of every resource of this type is also the instance id of an animation
/// clip (0x6B20C4F3) or clip header (0xBC4A5044). Every non-zero schema id is the instance id of a sync point schema
/// (0x2D277213) and the points repeat the targets and timecodes of that schema, with values for this clip (for
/// example <c>06AC244F:00000000:2C68A2109419B0DF</c> refers to schema <c>2640942F73C87153</c>). The 24 resources with a
/// schema id of 0 (EP19) end right after the id, so the point list is present only for a non-zero id.</para>
/// <para>What is not established: the names of the other event types (no export shows them; they look like FNV-32
/// hashes), the meaning of the header values and of the <c>U</c> fields, and the payloads of the other types, which
/// stay raw bytes.</para>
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
    public const uint VersionDependentType = 0x986E1E25;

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
        [0x0D65A114] = 10,
        [TimelineEvent.EnableLocomotionVfxEventType] = 10,
        [TimelineEvent.UnmuteLocomotionSoundEventType] = 4,
        [0x9E5AD1C2] = 4,
        [0xCEA6378A] = 4,
        [0xF76B94F7] = 4,
        [0x10336F8F] = 4,
        [0x2D48E903] = 8,
        [0x5B2DEF72] = 80,
        [0x0AF0DDAA] = 0,
        [0xBA1EC054] = 0,
        [0xCA72D6FB] = 0,
        [0xCCA299FB] = 0,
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
