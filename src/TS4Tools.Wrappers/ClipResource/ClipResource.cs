// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/ClipResource.cs

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Animation clip resource (CLIP).
/// Resource Type: 0x6B20C4F3
/// </summary>
/// <remarks>
/// Source: ClipResource.cs lines 27-280
/// Contains animation metadata, IK configuration, events, and S3CLIP codec data.
/// Supports the legacy versions 4-14 and the game-verified 16-18 (17+ with <see cref="PostEventsValue"/>).
/// Not sealed: <see cref="ClipHeaderResource"/> (CLHD, 0xBC4A5044) stores the same layout with a reduced codec block.
/// </remarks>
public class ClipResource : TypedResource
{
    /// <summary>Resource type identifier.</summary>
    public const uint TypeId = 0x6B20C4F3;

    private byte[] _rawData = [];

    // Data that did not parse is written back verbatim (see Serialize), so an edit would be silently lost: refuse it.
    private readonly UnparsedDataGuard _unparsed = new();

    private void ThrowIfUnparsed() => _unparsed.ThrowIfEditing(IsValid, _rawData.Length, GetType().Name);
    private readonly List<ClipEvent> _clipEvents = [];
    private readonly List<string> _explicitNamespaces = [];

    /// <summary>
    /// Clip format version (4-14 in legacy; 14 and 16-18 occur in the game).
    /// </summary>
    public uint Version { get; set { ThrowIfUnparsed(); field = value; } } = 14;

    /// <summary>
    /// Clip flags.
    /// </summary>
    public uint Flags { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Duration of the animation in seconds.
    /// </summary>
    public float Duration { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Initial rotation offset (quaternion: X, Y, Z, W).
    /// </summary>
    public (float X, float Y, float Z, float W) InitialOffsetQ { get; set { ThrowIfUnparsed(); field = value; } } = (0f, 0f, 0f, 1f);

    /// <summary>
    /// Initial translation offset (X, Y, Z).
    /// </summary>
    public (float X, float Y, float Z) InitialOffsetT { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Reference namespace hash (version 5+).
    /// </summary>
    public uint ReferenceNamespaceHash { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Surface namespace hash (version 10+).
    /// </summary>
    public uint SurfaceNamespaceHash { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Surface joint name hash (version 10+).
    /// </summary>
    public uint SurfaceJointNameHash { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Surface child namespace hash (version 11+).
    /// </summary>
    public uint SurfaceChildNamespaceHash { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Clip name (version 7+).
    /// </summary>
    public string ClipName { get; set { ThrowIfUnparsed(); field = value; } } = string.Empty;

    /// <summary>
    /// Rig namespace.
    /// </summary>
    public string RigNamespace { get; set { ThrowIfUnparsed(); field = value; } } = string.Empty;

    /// <summary>
    /// Explicit namespaces (version 4+).
    /// </summary>
    public IReadOnlyList<string> ExplicitNamespaces => _explicitNamespaces;

    /// <summary>
    /// IK slot assignments.
    /// </summary>
    public ClipIkConfiguration SlotAssignments { get; private set; } = new();

    /// <summary>
    /// Animation events.
    /// </summary>
    public IReadOnlyList<ClipEvent> ClipEvents => _clipEvents;

    /// <summary>
    /// S3CLIP codec data.
    /// </summary>
    public ClipCodecData CodecData { get; private set; } = new();

    /// <summary>
    /// First clip version with a 64-bit value between the clip events and the codec data length.
    /// </summary>
    /// <remarks>
    /// Not in legacy: ClipResource.cs lines 170-216 read the codec length directly after the events and
    /// UnParse defaults to version 14. In the game's packages every version-17 and version-18 clip (and no
    /// version-14 or version-16 clip) has exactly 8 bytes there, located by the "_pilC3S_" codec token; legacy
    /// would read part of them as the codec length and fail. Version 17 (only in GP12, 193 clips and their
    /// CLHD headers) was found after version 18 and has the value too; no version-15 clips were found.
    /// </remarks>
    public const uint PostEventsValueVersion = 17;

    /// <summary>
    /// Unknown 64-bit value stored after the clip events (version 17+, see <see cref="PostEventsValueVersion"/>).
    /// </summary>
    public ulong PostEventsValue { get; set { ThrowIfUnparsed(); field = value; } }

    /// <summary>
    /// Whether this resource was successfully parsed.
    /// </summary>
    public bool IsValid { get; private set; }

    /// <summary>
    /// Creates a new clip resource by parsing data.
    /// </summary>
    public ClipResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <summary>
    /// Creates a clip resource for a read of its name (ResourceNameReader): with <paramref name="codecStructure"/>
    /// false the codec data keeps its raw bytes and its header, and the channels and frames are not parsed.
    /// </summary>
    /// <remarks>
    /// Legacy has no counterpart: legacy always parses the whole clip (ClipResource.cs lines 170-216). The name of a
    /// clip with an empty name in its fixed fields is in the header of the codec data. The parse of the frames is the
    /// largest cost of a clip (a crafted clip of 1 MB took about 130 ms and 70 MB), and the name read of the
    /// application meets every clip of a package in the background (issue 268). The base constructor gets no data, so
    /// that the flag is set before the parse.
    /// </remarks>
    internal ClipResource(ResourceKey key, ReadOnlyMemory<byte> data, bool codecStructure) : base(key, ReadOnlyMemory<byte>.Empty)
    {
        _codecStructure = codecStructure;
        if (!data.IsEmpty)
            Parse(data.Span);
    }

    /// <summary>Whether the parse reads the channels and frames of the codec data (see the internal constructor).</summary>
    private readonly bool _codecStructure = true;

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        _unparsed.Parsing = true;
        try
        {
            _rawData = data.ToArray();
            _clipEvents.Clear();
            _explicitNamespaces.Clear();
            IsValid = false;

            if (data.Length < 36) // Minimum: version + flags + duration + quaternion + vector3
                return;

            try
            {
                int offset = 0;

                // Version and flags
                Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                offset += 4;

                Flags = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                offset += 4;

                // Duration
                Duration = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;

                // Initial offset quaternion (X, Y, Z, W)
                float qx = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                float qy = BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 4)..]);
                float qz = BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 8)..]);
                float qw = BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 12)..]);
                InitialOffsetQ = (qx, qy, qz, qw);
                offset += 16;

                // Initial offset translation (X, Y, Z)
                float tx = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                float ty = BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 4)..]);
                float tz = BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 8)..]);
                InitialOffsetT = (tx, ty, tz);
                offset += 12;

                // Version-specific fields
                if (Version >= 5)
                {
                    ReferenceNamespaceHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                    offset += 4;
                }

                if (Version >= 10)
                {
                    SurfaceNamespaceHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                    offset += 4;

                    SurfaceJointNameHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                    offset += 4;
                }

                if (Version >= 11)
                {
                    SurfaceChildNamespaceHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                    offset += 4;
                }

                if (Version >= 7)
                {
                    ClipName = ReadString32(data, ref offset);
                }

                // Rig namespace (always present)
                RigNamespace = ReadString32(data, ref offset);

                // Explicit namespaces (version 4+)
                if (Version >= 4)
                {
                    int nsCount = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
                    offset += 4;

                    for (int i = 0; i < nsCount; i++)
                    {
                        _explicitNamespaces.Add(ReadString32(data, ref offset));
                    }
                }

                // IK configuration
                SlotAssignments = ClipIkConfiguration.Parse(data, ref offset);

                // Clip events
                int eventCount = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
                offset += 4;

                for (int i = 0; i < eventCount; i++)
                {
                    var typeId = (ClipEventType)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                    offset += 4;

                    uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                    offset += 4;

                    var evt = ClipEvent.Create(typeId, size, data, offset);
                    _clipEvents.Add(evt);

                    offset += (int)size;
                }

                if (Version >= PostEventsValueVersion)
                {
                    PostEventsValue = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
                    offset += 8;
                }

                // Codec data length and content
                int codecDataLength = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
                offset += 4;

                if (codecDataLength < 0 || codecDataLength > data.Length - offset)
                    return; // Codec data runs past the end: keep the raw bytes (IsValid stays false)

                if (codecDataLength > 0)
                {
                    CodecData = ClipCodecData.Parse(data[offset..], codecDataLength, _codecStructure);
                }

                IsValid = true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                IsValid = false;
            }

        }
        finally
        {
            _unparsed.Parsing = false;
            // Also on the early returns above: remember the partly parsed state to detect nested edits later.
            if (!IsValid && _rawData.Length > 0)
                _unparsed.Capture(SerializeParsedState);
        }
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Data that did not parse is kept verbatim rather than replaced by the (partial) parsed state; an edit that
        // would be lost by that is refused.
        if (!IsValid && _rawData.Length > 0)
        {
            _unparsed.ThrowIfChanged(SerializeParsedState, GetType().Name);
            return _rawData;
        }

        // Versions below PostEventsValueVersion have no place for the value: refuse to drop it silently (e.g. after
        // lowering Version on a version 17/18 clip) rather than lose it on save.
        if (Version < PostEventsValueVersion && PostEventsValue != 0)
        {
            throw new InvalidOperationException(
                $"{GetType().Name} version {Version} cannot store PostEventsValue (0x{PostEventsValue:X16}); " +
                $"it exists from version {PostEventsValueVersion}. Set PostEventsValue to 0 or keep the version.");
        }

        return SerializeParsedState();
    }

    private ReadOnlyMemory<byte> SerializeParsedState()
    {
        using var ms = new MemoryStream();
        using var writer = new BinaryWriter(ms);

        // Version and flags
        writer.Write(Version);
        writer.Write(Flags);

        // Duration
        writer.Write(Duration);

        // Initial offset quaternion
        writer.Write(InitialOffsetQ.X);
        writer.Write(InitialOffsetQ.Y);
        writer.Write(InitialOffsetQ.Z);
        writer.Write(InitialOffsetQ.W);

        // Initial offset translation
        writer.Write(InitialOffsetT.X);
        writer.Write(InitialOffsetT.Y);
        writer.Write(InitialOffsetT.Z);

        // Version-specific fields
        if (Version >= 5)
            writer.Write(ReferenceNamespaceHash);

        if (Version >= 10)
        {
            writer.Write(SurfaceNamespaceHash);
            writer.Write(SurfaceJointNameHash);
        }

        if (Version >= 11)
            writer.Write(SurfaceChildNamespaceHash);

        if (Version >= 7)
            WriteString32(writer, ClipName);

        WriteString32(writer, RigNamespace);

        // Explicit namespaces (version 4+)
        if (Version >= 4)
        {
            writer.Write(_explicitNamespaces.Count);
            foreach (var ns in _explicitNamespaces)
            {
                WriteString32(writer, ns);
            }
        }

        // IK configuration
        SlotAssignments.Write(writer);

        // Clip events
        writer.Write(_clipEvents.Count);
        foreach (var evt in _clipEvents)
        {
            evt.Write(writer);
        }

        if (Version >= PostEventsValueVersion)
            writer.Write(PostEventsValue);

        // Codec data
        long codecLengthPos = ms.Position;
        writer.Write(0); // Placeholder for length

        long codecStart = ms.Position;
        CodecData.Write(writer);
        long codecEnd = ms.Position;

        // Patch codec data length
        int codecLength = (int)(codecEnd - codecStart);
        ms.Position = codecLengthPos;
        writer.Write(codecLength);

        return ms.ToArray();
    }

    /// <summary>
    /// Adds a clip event.
    /// </summary>
    public void AddEvent(ClipEvent evt)
    {
        ThrowIfUnparsed();
        _clipEvents.Add(evt);
    }

    /// <summary>
    /// Removes all clip events.
    /// </summary>
    public void ClearEvents()
    {
        ThrowIfUnparsed();
        _clipEvents.Clear();
    }

    /// <summary>
    /// Adds an explicit namespace.
    /// </summary>
    public void AddExplicitNamespace(string ns)
    {
        ThrowIfUnparsed();
        _explicitNamespaces.Add(ns);
    }

    /// <summary>
    /// Removes all explicit namespaces.
    /// </summary>
    public void ClearExplicitNamespaces()
    {
        ThrowIfUnparsed();
        _explicitNamespaces.Clear();
    }

    /// <summary>The longest clip name that <see cref="TryReadClipName"/> reads from the fixed fields.</summary>
    internal const int MaxClipNameLength = 1024;

    /// <summary>
    /// Reads the clip name of a CLIP or a CLHD without a full parse: only the fixed fields before the name are read.
    /// </summary>
    /// <param name="data">The data of the clip or the clip header (the two share this layout, see
    /// <see cref="ClipHeaderResource"/>).</param>
    /// <param name="name">The name; empty when the fields hold an empty name.</param>
    /// <returns>
    /// True when the version has its name in the fixed fields (7 to 14, and the game-verified 16 to 18) and the
    /// name fits in the data. False for a version that has no name there (below 7), a version with no verified
    /// layout (15 and above 18, see <see cref="ClipHeaderResource.IsSupportedVersion"/>), and data that is too short
    /// or holds a length that does not fit. The caller then parses the whole clip, or gives no name: it never guesses.
    /// </returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/ClipResource.cs lines 173-194, the same
    /// fields as <see cref="Parse"/> above: version, flags, duration (4 bytes each), the offset quaternion (16) and
    /// vector (12), the reference namespace hash (version 5+, so always here), the two surface hashes (10+), the surface
    /// child namespace hash (11+), then the name as a 32-bit length and ASCII bytes. Legacy has no counterpart for a
    /// read of the name alone; the Name column of the application uses it (GitHub issue 268).
    /// </remarks>
    internal static bool TryReadClipName(ReadOnlySpan<byte> data, [NotNullWhen(true)] out string? name)
    {
        name = null;
        if (data.Length < 4) return false;
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (version < 7 || !ClipHeaderResource.IsSupportedVersion(version)) return false;

        int offset = 4 + 4 + 4 + 16 + 12 + 4;
        if (version >= 10) offset += 8;
        if (version >= 11) offset += 4;
        if (data.Length - offset < 4) return false;
        int length = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;
        if (length < 0 || length > MaxClipNameLength || length > data.Length - offset) return false;
        name = Encoding.ASCII.GetString(data.Slice(offset, length));
        return true;
    }

    private static string ReadString32(ReadOnlySpan<byte> data, ref int offset)
    {
        int length = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        if (length <= 0)
            return string.Empty;

        if (offset + length > data.Length)
            throw new InvalidDataException($"String length {length} exceeds available data at offset {offset}");

        string result = Encoding.ASCII.GetString(data.Slice(offset, length));
        offset += length;
        return result;
    }

    private static void WriteString32(BinaryWriter writer, string value)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(value ?? string.Empty);
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }
}
