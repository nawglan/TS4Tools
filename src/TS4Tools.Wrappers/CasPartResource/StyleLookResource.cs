// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/StyleLookResource.cs

using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Wrappers;

/// <summary>
/// Style Look resource containing outfit style definitions.
/// Resource Type: 0x71BDB8A2
/// </summary>
/// <remarks>
/// Source: StyleLookResource.cs lines 33-162
/// Contains references to sim outfits, textures, animations, colors, and flags
/// that define a complete look style in CAS.
/// </remarks>
public sealed class StyleLookResource : TypedResource
{
    /// <summary>Resource type identifier.</summary>
    public const uint TypeId = 0x71BDB8A2;

    private const int MinimumSize = 87; // Minimum header without variable-length strings
    private const int UnknownBlobSize = 14;

    private readonly UnparsedDataGuard _unparsed = new();
    private byte[] _rawData = [];
    private byte[] _unknownBlob = new byte[UnknownBlobSize];
    private byte[] _trailingData = [];

    /// <summary>
    /// Highest supported version. Legacy has no version branches (StyleLookResource.cs lines 61-82) and reads
    /// flags with 32-bit values. Version 0x0B has the legacy layout. The versions below 0x0B store flags with
    /// 16-bit values (see <see cref="UsesWideFlags"/>). Version 0x0C inserts one byte after
    /// <see cref="Unknown1"/> (see <see cref="Unknown4"/>). The 0x0C layout is derived from Sims 4 Studio field
    /// names plus byte analysis and was verified against the installed game: each of the 11,970 version 0x0C
    /// entries ends one byte after its flag list (see <see cref="TrailingData"/>). The counts in this file are
    /// entries of all packages of the install. Most looks are in more than one package.
    /// </summary>
    public const uint MaxSupportedVersion = 0x0C;

    /// <summary>First version with 32-bit flag values.</summary>
    private const uint Version0B = 0x0B;

    /// <summary>First version with the extra header byte.</summary>
    private const uint Version0C = 0x0C;

    /// <summary>Resource version.</summary>
    public uint Version { get; set; }

    /// <summary>Age and gender flags for this style.</summary>
    public AgeGenderFlags AgeGender { get; set; }

    /// <summary>Grouping identifier.</summary>
    public ulong GroupingId { get; set; }

    /// <summary>Unknown byte value.</summary>
    public byte Unknown1 { get; set; }

    /// <summary>
    /// Unknown byte that version 0x0C inserts directly after <see cref="Unknown1"/> (1 in 11,906 of the
    /// 11,970 version 0x0C entries of the game, 0 in the rest). Not present (and not written) before 0x0C.
    /// Sims 4 Studio exposes three unnamed bytes B1/B2/B3 for this resource; by value this one is most
    /// likely its B3, but the mapping is not certain, so a neutral name is used.
    /// </summary>
    public byte Unknown4 { get; set; }

    /// <summary>Reference to sim outfit resource (instance ID).</summary>
    public ulong SimOutfitReference { get; set; }

    /// <summary>Reference to texture resource (instance ID).</summary>
    public ulong TextureReference { get; set; }

    /// <summary>Reference to sim data resource (instance ID).</summary>
    public ulong SimDataReference { get; set; }

    /// <summary>Name string hash.</summary>
    public uint NameHash { get; set; }

    /// <summary>Description string hash.</summary>
    public uint DescHash { get; set; }

    /// <summary>14-byte unknown data blob.</summary>
    public ReadOnlySpan<byte> UnknownBlob => _unknownBlob;

    /// <summary>Unknown uint32 value.</summary>
    public uint Unknown3 { get; set; }

    /// <summary>First animation reference (instance ID).</summary>
    public ulong AnimationReference1 { get; set; }

    /// <summary>First animation state name.</summary>
    public string AnimationStateName1 { get; set; } = string.Empty;

    /// <summary>Second animation reference (instance ID).</summary>
    public ulong AnimationReference2 { get; set; }

    /// <summary>Second animation state name.</summary>
    public string AnimationStateName2 { get; set; } = string.Empty;

    /// <summary>List of swatch colors.</summary>
    public SwatchColorList ColorList { get; private set; } = [];

    /// <summary>List of CAS part flags.</summary>
    public CaspFlagList FlagList { get; private set; } = [];

    /// <summary>
    /// Bytes after the flag list. Legacy stops reading after the flag list (StyleLookResource.cs line 81)
    /// and so drops them on UnParse; every look of the game (versions 0x0A, 0x0B and 0x0C) has one such byte.
    /// They are kept and written back so unmodified looks round-trip byte-identically.
    /// </summary>
    public ReadOnlySpan<byte> TrailingData => _trailingData;

    /// <summary>Whether this resource was successfully parsed.</summary>
    public bool IsValid { get; private set; }

    /// <summary>
    /// Creates a new StyleLookResource by parsing data.
    /// </summary>
    public StyleLookResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        ParseFields(data);

        // Data that did not parse is written back as stored (Serialize). The setters of the fields are plain, so
        // the state of the fields is remembered here, and an edit of it is refused when the data is written
        // (issue #264: until then the edit was lost with no message).
        if (!IsValid && _rawData.Length > 0)
            _unparsed.Capture(SerializeParsedState);
    }

    private void ParseFields(ReadOnlySpan<byte> data)
    {
        _rawData = data.ToArray();
        IsValid = false;

        _trailingData = [];

        if (data.Length < MinimumSize)
            return;

        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (version > MaxSupportedVersion)
            throw new UnsupportedResourceVersionException("StyleLook", version, MaxSupportedVersion);

        try
        {
            int offset = 0;

            // Read header fields
            // Source: StyleLookResource.cs lines 65-75
            Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;

            AgeGender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;

            GroupingId = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            Unknown1 = data[offset++];

            // Version 0x0C extra byte. No legacy equivalent; derived from S4S field names plus byte
            // analysis, verified against all 11,970 version 0x0C entries in the installed game.
            Unknown4 = 0;
            if (Version >= Version0C)
                Unknown4 = data[offset++];

            SimOutfitReference = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            TextureReference = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            SimDataReference = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            NameHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;

            DescHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;

            // Read 14-byte unknown blob
            // Source: StyleLookResource.cs line 74
            if (offset + UnknownBlobSize > data.Length)
                return;
            data.Slice(offset, UnknownBlobSize).CopyTo(_unknownBlob);
            offset += UnknownBlobSize;

            Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;

            // Read first animation reference and state name
            // Source: StyleLookResource.cs lines 76-77
            AnimationReference1 = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            AnimationStateName1 = ReadLengthPrefixedString(data, ref offset);

            // Read second animation reference and state name
            // Source: StyleLookResource.cs lines 78-79
            AnimationReference2 = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            AnimationStateName2 = ReadLengthPrefixedString(data, ref offset);

            // Read color list
            // Source: StyleLookResource.cs line 80
            ColorList = SwatchColorList.Parse(data[offset..], out int colorBytesRead);
            offset += colorBytesRead;

            // Read flag list
            // Source: StyleLookResource.cs line 81. From version 0x0B a flag has a 32-bit value (6 bytes per
            // flag); see UsesWideFlags.
            FlagList = CaspFlagList.Parse(data, ref offset, UsesWideFlags);

            _trailingData = data[offset..].ToArray();

            IsValid = true;
        }
        catch
        {
            IsValid = false;
        }
    }

    /// <summary>
    /// Whether a flag has a 32-bit value (6 bytes per flag): from version 0x0B. The versions below 0x0B store
    /// 16-bit values (4 bytes per flag).
    /// </summary>
    /// <remarks>
    /// Legacy reads 6 bytes per flag in every version: StyleLookResource.cs line 81 makes a FlagList, whose
    /// Parse (Lists/FlagList.cs lines 44-52) reads each Flag as a uint16 category and a uint32 value
    /// (Handlers/Flag.cs lines 39-46). Versions 0x0B and 0x0C follow legacy.
    /// Planned difference from legacy: the versions below 0x0B read and write 4 bytes per flag (a uint16
    /// value). The game has only version 0x0A of them, and it stores its flags so. No look of a lower version
    /// was seen, so nothing but version 0x0A supports the 4 bytes there.
    /// Evidence from the installed game, counted as entries of all packages (most looks are in more than one
    /// package): with 4-byte flags, each of the 1,204 version 0x0A entries (602 looks) ends one byte after its
    /// flag list. With 6-byte flags, each of the 562 version 0x0B entries (281 looks) and of the 11,970 version
    /// 0x0C entries (3,818 looks) ends one byte after its flag list too. A version 0x0A look with one flag has
    /// 5 bytes after the flag count, too few for one 6-byte flag.
    /// Until issue #325 this code read version 0x0B with 4 bytes per flag. A version 0x0B look then left 2
    /// bytes per flag plus that byte, and an edit of the flag list wrote 4-byte flags in front of those bytes,
    /// a layout that the game does not have. Each of the 281 version 0x0B looks is also in the game as a
    /// version 0x0C look with the same instance, and its flags are flags of that look, in the same order. No
    /// flag of the game has a value above 0xFFFF.
    /// Sims 4 Studio shows the same flags as this code for the two version 0x0B looks that were compared
    /// (instances 0x1B770 of EP02 and 0x1FFF7 of SP07, each from its ClientFullBuild0.package).
    /// </remarks>
    private bool UsesWideFlags => Version >= Version0B;

    /// <summary>
    /// Reads a length-prefixed ASCII string.
    /// Source: StyleLookResource.cs line 77
    /// </summary>
    private static string ReadLengthPrefixedString(ReadOnlySpan<byte> data, ref int offset)
    {
        if (offset + 4 > data.Length)
            throw new InvalidDataException("Truncated string length");

        int length = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        if (length < 0 || length > 10000)
            throw new InvalidDataException($"Invalid string length: {length}");

        if (length == 0)
            return string.Empty;

        if (offset + length > data.Length)
            throw new InvalidDataException("Truncated string data");

        var result = Encoding.ASCII.GetString(data.Slice(offset, length));
        offset += length;
        return result;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Data that did not parse is kept verbatim rather than replaced by a default layout; an edit that would be
        // lost by that is refused.
        if (!IsValid && _rawData.Length > 0)
        {
            _unparsed.ThrowIfChanged(SerializeParsedState, GetType().Name);
            return _rawData;
        }

        return SerializeParsedState();
    }

    private ReadOnlyMemory<byte> SerializeParsedState()
    {
        // Same gate as Parse: a version above the verified maximum would be written with the newest known layout
        // and then refused on the next load.
        if (Version > MaxSupportedVersion)
            throw new InvalidOperationException($"StyleLook version 0x{Version:X} has no known layout and cannot be written.");

        // Calculate total size
        int totalSize = CalculateSerializedSize();
        byte[] buffer = new byte[totalSize];
        Span<byte> span = buffer;
        int offset = 0;

        // Write header fields
        // Source: StyleLookResource.cs lines 88-96
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Version);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)AgeGender);
        offset += 4;

        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], GroupingId);
        offset += 8;

        span[offset++] = Unknown1;

        if (Version >= Version0C)
            span[offset++] = Unknown4;

        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], SimOutfitReference);
        offset += 8;

        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], TextureReference);
        offset += 8;

        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], SimDataReference);
        offset += 8;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], NameHash);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], DescHash);
        offset += 4;

        // Write unknown blob
        // Source: StyleLookResource.cs line 97
        _unknownBlob.CopyTo(span[offset..]);
        offset += UnknownBlobSize;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Unknown3);
        offset += 4;

        // Write first animation reference and state name
        // Source: StyleLookResource.cs lines 99-101
        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], AnimationReference1);
        offset += 8;

        WriteLengthPrefixedString(span, ref offset, AnimationStateName1);

        // Write second animation reference and state name
        // Source: StyleLookResource.cs lines 102-104
        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], AnimationReference2);
        offset += 8;

        WriteLengthPrefixedString(span, ref offset, AnimationStateName2);

        // Write color list
        // Source: StyleLookResource.cs lines 105-106
        offset += ColorList.WriteTo(span[offset..]);

        // Write flag list
        // Source: StyleLookResource.cs lines 107-108
        FlagList.Serialize(span, ref offset, UsesWideFlags);

        _trailingData.CopyTo(span[offset..]);

        return buffer;
    }

    /// <summary>
    /// Writes a length-prefixed ASCII string.
    /// Source: StyleLookResource.cs line 100-101
    /// </summary>
    private static void WriteLengthPrefixedString(Span<byte> span, ref int offset, string value)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(value ?? string.Empty);
        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], bytes.Length);
        offset += 4;

        if (bytes.Length > 0)
        {
            bytes.CopyTo(span[offset..]);
            offset += bytes.Length;
        }
    }

    /// <summary>
    /// Calculates the total serialized size.
    /// </summary>
    private int CalculateSerializedSize()
    {
        return 4 // Version
            + 4 // AgeGender
            + 8 // GroupingId
            + 1 // Unknown1
            + (Version >= Version0C ? 1 : 0) // Unknown4 (version 0x0C+)
            + 8 // SimOutfitReference
            + 8 // TextureReference
            + 8 // SimDataReference
            + 4 // NameHash
            + 4 // DescHash
            + UnknownBlobSize // UnknownBlob
            + 4 // Unknown3
            + 8 // AnimationReference1
            + 4 + Encoding.ASCII.GetByteCount(AnimationStateName1 ?? string.Empty) // AnimationStateName1
            + 8 // AnimationReference2
            + 4 + Encoding.ASCII.GetByteCount(AnimationStateName2 ?? string.Empty) // AnimationStateName2
            + ColorList.GetSerializedSize()
            + FlagList.GetSerializedSize(UsesWideFlags)
            + _trailingData.Length;
    }

    /// <summary>
    /// Sets the unknown blob data.
    /// </summary>
    public void SetUnknownBlob(ReadOnlySpan<byte> data)
    {
        if (data.Length != UnknownBlobSize)
            throw new ArgumentException($"Unknown blob must be exactly {UnknownBlobSize} bytes", nameof(data));
        data.CopyTo(_unknownBlob);
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        _rawData = [];
        _unknownBlob = new byte[UnknownBlobSize];
        _trailingData = [];
        Version = 0;
        AgeGender = AgeGenderFlags.None;
        GroupingId = 0;
        Unknown1 = 0;
        Unknown4 = 0;
        SimOutfitReference = 0;
        TextureReference = 0;
        SimDataReference = 0;
        NameHash = 0;
        DescHash = 0;
        Unknown3 = 0;
        AnimationReference1 = 0;
        AnimationStateName1 = string.Empty;
        AnimationReference2 = 0;
        AnimationStateName2 = string.Empty;
        ColorList = [];
        FlagList = [];
        IsValid = false;
    }
}
