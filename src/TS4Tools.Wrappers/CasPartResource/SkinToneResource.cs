using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Skin Tone Resource for sim skin tone definitions.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SkinToneResource.cs
/// Type ID: 0x0354796A
/// </summary>
public sealed class SkinToneResource : TypedResource
{
    /// <summary>Type ID for Skin Tone resources.</summary>
    public const uint TypeId = 0x0354796A;

    private const int MaxOverlays = 1000;

    /// <summary>
    /// Highest supported version. Legacy knows two layouts, version 6 and "&gt; 6" (SkinToneResource.cs
    /// lines 85-92), used here for versions up to 9. Versions 0x0A and 0x0C use the tan-state layout (see
    /// <see cref="TanFlags"/>), derived from Sims 4 Studio field names plus byte analysis and verified
    /// against the installed game: all 18 version 0x0A and all 561 version 0x0C skin tones walk to their
    /// exact end. Version 0x0B does not occur in the game and is refused.
    /// </summary>
    public const uint MaxSupportedVersion = 0x0C;

    /// <summary>First version with the tan-state layout.</summary>
    private const uint Version0A = 0x0A;

    /// <summary>Unverified version between the two verified tan-state layouts; refused.</summary>
    private const uint Version0B = 0x0B;

    /// <summary>First version with the UI group, slider and F1-F3 fields.</summary>
    private const uint Version0C = 0x0C;

    /// <summary>Size of one serialized <see cref="SkinToneTanState"/> (two uint64 + three float32).</summary>
    private const int TanStateSize = 28;

    /// <summary>Resource version.</summary>
    public uint Version { get; set; } = 7;

    /// <summary>
    /// Reference to the RLE texture instance. Versions 0x0A+ do not store it here; the texture is part of
    /// <see cref="NoTan"/> (<see cref="SkinToneTanState.OverlayTexture"/>).
    /// </summary>
    public ulong TextureInstance { get; set; }

    /// <summary>
    /// Tan flags byte (version 0x0A+, S4S "TanFlags"). It is 3 in every game resource; three tan states
    /// always follow it (verified for versions 0x0A and 0x0C; whether other values change the number of
    /// states cannot be told from game data).
    /// </summary>
    public byte TanFlags { get; set; }

    /// <summary>Untanned state (version 0x0A+, S4S "NoTan").</summary>
    public SkinToneTanState NoTan { get; set; }

    /// <summary>Deep tan state (version 0x0A+, S4S "DeepTan").</summary>
    public SkinToneTanState DeepTan { get; set; }

    /// <summary>Sunburned state (version 0x0A+, S4S "Sunburned").</summary>
    public SkinToneTanState Sunburned { get; set; }

    /// <summary>
    /// Occult skin tone tuning instance (version 0x0A+, S4S "CASOccultSkintoneTuningInstanceId"),
    /// stored after <see cref="SortOrder"/>.
    /// </summary>
    public ulong OccultSkintoneTuningInstance { get; set; }

    /// <summary>
    /// UI group (version 0x0C+, S4S "UIGroup"): the skin tone filter of the CAS skin tone panel. Stored as uint16;
    /// the high byte is 0 in every game resource. S4S also reports a "HasColor" value whose position could not be
    /// identified, so whether this is one uint16 or two bytes is unverified (round-trip is exact either way).
    /// </summary>
    /// <remarks>
    /// The values are those of <c>CASSkinToneType</c> in <c>cas/cas_enums.pyc</c> (<c>Data/Simulation/Gameplay/simulation.zip</c>),
    /// which <c>CASTuning.CAS_SKINTONE_TYPE_FILTERS</c> uses for the filter buttons. In the 181 version 0x0C+ skin
    /// tones of the game install the values are 1 (Warm) in 45, 2 (Neutral) in 45, 3 (Cool) in 45 and 4 (Misc) in 46;
    /// 0 (All) does not occur because it is the filter that shows everything. All 135 ordinary human tones fill
    /// Warm, Neutral and Cool in equal numbers. Every alien, vampire, mermaid and fairy tone is Misc, as are
    /// the human tones with the special occult tuning.
    /// <para>
    /// The <see cref="SkinToneType"/> type assumes that the field is one uint16 whose high byte is 0. If the field
    /// turns out to be two bytes (UIGroup and the S4S "HasColor"), the property type changes again. A resource with a
    /// non-zero high byte reads as an undefined <see cref="SkinToneType"/> value, for example 0x0104, and writes the
    /// same two bytes back.
    /// </para>
    /// </remarks>
    public SkinToneType UIGroup { get; set; }

    /// <summary>Slider colour minimum (version 0x0C+, S4S "SliderColorMinimumValue").</summary>
    public float SliderColorMinimumValue { get; set; }

    /// <summary>Slider colour maximum (version 0x0C+, S4S "SliderColorMaximumValue").</summary>
    public float SliderColorMaximumValue { get; set; }

    /// <summary>Slider colour step (version 0x0C+, S4S "SliderColorStepValue").</summary>
    public float SliderColorStepValue { get; set; }

    /// <summary>Unknown float (version 0x0C+, S4S "F1").</summary>
    public float F1 { get; set; }

    /// <summary>Unknown float (version 0x0C+, S4S "F2").</summary>
    public float F2 { get; set; }

    /// <summary>Unknown float (version 0x0C+, S4S "F3").</summary>
    public float F3 { get; set; }

    /// <summary>List of overlay references for different age/gender combinations.</summary>
    public List<OverlayReference> OverlayList { get; set; } = [];

    /// <summary>Colorize saturation value.</summary>
    public ushort ColorizeSaturation { get; set; }

    /// <summary>Colorize hue value.</summary>
    public ushort ColorizeHue { get; set; }

    /// <summary>Colorize opacity value.</summary>
    public uint ColorizeOpacity { get; set; }

    /// <summary>Flag list containing CASP-style flags.</summary>
    public CaspFlagList FlagList { get; set; } = new();

    /// <summary>Makeup opacity value. Not stored in versions 0x0A+ (each tan state has its own).</summary>
    public float MakeupOpacity { get; set; }

    /// <summary>List of swatch colors.</summary>
    public SwatchColorList SwatchList { get; set; } = new();

    /// <summary>Sort order for UI display.</summary>
    public float SortOrder { get; set; }

    /// <summary>Secondary makeup opacity value. Not stored in versions 0x0A+ (each tan state has its own).</summary>
    public float MakeupOpacity2 { get; set; }

    /// <inheritdoc/>
    public SkinToneResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return;
        }

        if (data.Length < 20) // Minimum size
            throw new InvalidDataException($"SkinToneResource data too short: {data.Length} bytes");

        int offset = 0;
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        if (!IsSupportedVersion(Version))
            throw new UnsupportedResourceVersionException("SkinTone", Version, MaxSupportedVersion);

        if (IsTanLayout)
        {
            // Version 0x0A+: tan flags + three tan states replace the texture instance. No legacy
            // equivalent; derived from S4S field names plus byte analysis, verified against all 18 version
            // 0x0A and 561 version 0x0C skin tones in the installed game.
            if (offset + 1 + (3 * TanStateSize) > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing tan states");
            TanFlags = data[offset++];
            NoTan = ReadTanState(data, ref offset);
            DeepTan = ReadTanState(data, ref offset);
            Sunburned = ReadTanState(data, ref offset);
        }
        else
        {
            TextureInstance = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;
        }

        if (offset + 4 > data.Length)
            throw new InvalidDataException("Unexpected end of data while parsing overlay count");

        // Parse overlay list
        int overlayCount = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        if (overlayCount < 0 || overlayCount > MaxOverlays)
            throw new InvalidDataException($"Invalid overlay count: {overlayCount}");

        OverlayList.Clear();
        for (int i = 0; i < overlayCount; i++)
        {
            if (offset + 12 > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing overlays");

            var ageGender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
            var textureRef = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            OverlayList.Add(new OverlayReference(ageGender, textureRef));
        }

        if (offset + 8 > data.Length)
            throw new InvalidDataException("Unexpected end of data while parsing colorize data");

        ColorizeSaturation = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
        offset += 2;
        ColorizeHue = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
        offset += 2;
        ColorizeOpacity = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Parse flag list - version > 6 uses 32-bit flags, otherwise 16-bit
        FlagList = CaspFlagList.Parse(data, ref offset, Version > 6);

        if (!IsTanLayout)
        {
            if (offset + 4 > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing makeup opacity");

            MakeupOpacity = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;
        }

        // Parse swatch list
        if (offset + 1 > data.Length)
            throw new InvalidDataException("Unexpected end of data while parsing swatch list");
        SwatchList = SwatchColorList.ParseAt(data, ref offset);

        if (IsTanLayout)
        {
            // Version 0x0A+: sort order, then the occult tuning instance (replaces MakeupOpacity2).
            if (offset + 12 > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing sort order");

            SortOrder = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;
            OccultSkintoneTuningInstance = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            if (Version >= Version0C)
            {
                // Version 0x0C+: UI group and slider/F1-F3 floats (verified against 561 game resources).
                if (offset + 26 > data.Length)
                    throw new InvalidDataException("Unexpected end of data while parsing slider values");

                UIGroup = (SkinToneType)BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
                offset += 2;
                SliderColorMinimumValue = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
                SliderColorMaximumValue = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
                SliderColorStepValue = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
                F1 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
                F2 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
                F3 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
                offset += 4;
            }
        }
        else
        {
            if (offset + 8 > data.Length)
                throw new InvalidDataException("Unexpected end of data while parsing sort order");

            SortOrder = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;
            MakeupOpacity2 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;
        }
    }

    /// <summary>Whether this version uses the tan-state layout (0x0A+).</summary>
    private bool IsTanLayout => Version >= Version0A;

    /// <summary>
    /// True for every version whose layout is known: all versions up to <see cref="MaxSupportedVersion"/> except
    /// the unverified 0x0B.
    /// </summary>
    public static bool IsSupportedVersion(uint version) => version <= MaxSupportedVersion && version != Version0B;

    private static SkinToneTanState ReadTanState(ReadOnlySpan<byte> data, ref int offset)
    {
        var state = new SkinToneTanState(
            BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]),
            BinaryPrimitives.ReadUInt64LittleEndian(data[(offset + 8)..]),
            BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 16)..]),
            BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 20)..]),
            BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 24)..]));
        offset += TanStateSize;
        return state;
    }

    private static void WriteTanState(Span<byte> span, ref int offset, SkinToneTanState state)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], state.OverlayTexture);
        BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + 8)..], state.BurnOverlayTexture);
        BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 16)..], state.Unknown);
        BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 20)..], state.MakeupOpacity);
        BinaryPrimitives.WriteSingleLittleEndian(span[(offset + 24)..], state.MakeupOpacity2);
        offset += TanStateSize;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Same gate as Parse: a version with no known layout would be written with a neighbouring layout and then
        // refused on the next load.
        if (!IsSupportedVersion(Version))
            throw new InvalidOperationException($"SkinTone version 0x{Version:X} has no known layout and cannot be written.");

        // The tan layout (0x0A+) does not store these; each tan state has its own texture and opacities. Refuse
        // to drop a value rather than lose it silently.
        if (IsTanLayout && (TextureInstance != 0 || MakeupOpacity != 0 || MakeupOpacity2 != 0))
            throw new InvalidOperationException(
                $"SkinTone version 0x{Version:X} does not store TextureInstance, MakeupOpacity or MakeupOpacity2 (they belong to the tan states); a set value would be lost. Move it to NoTan and clear it.");

        int size = GetSerializedSize();
        var buffer = new byte[size];
        var span = buffer.AsSpan();

        int offset = 0;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Version);
        offset += 4;
        if (IsTanLayout)
        {
            span[offset++] = TanFlags;
            WriteTanState(span, ref offset, NoTan);
            WriteTanState(span, ref offset, DeepTan);
            WriteTanState(span, ref offset, Sunburned);
        }
        else
        {
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], TextureInstance);
            offset += 8;
        }

        // Write overlay list
        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], OverlayList.Count);
        offset += 4;

        foreach (var overlay in OverlayList)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)overlay.AgeGender);
            offset += 4;
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], overlay.TextureReference);
            offset += 8;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], ColorizeSaturation);
        offset += 2;
        BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], ColorizeHue);
        offset += 2;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], ColorizeOpacity);
        offset += 4;

        // Write flag list - version > 6 uses 32-bit flags
        FlagList.Serialize(span, ref offset, Version > 6);

        if (!IsTanLayout)
        {
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], MakeupOpacity);
            offset += 4;
        }

        SwatchList.Serialize(span, ref offset);

        BinaryPrimitives.WriteSingleLittleEndian(span[offset..], SortOrder);
        offset += 4;
        if (IsTanLayout)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], OccultSkintoneTuningInstance);
            offset += 8;

            if (Version >= Version0C)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], (ushort)UIGroup);
                offset += 2;
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], SliderColorMinimumValue);
                offset += 4;
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], SliderColorMaximumValue);
                offset += 4;
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], SliderColorStepValue);
                offset += 4;
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], F1);
                offset += 4;
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], F2);
                offset += 4;
                BinaryPrimitives.WriteSingleLittleEndian(span[offset..], F3);
                offset += 4;
            }
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(span[offset..], MakeupOpacity2);
            offset += 4;
        }

        return buffer;
    }

    private int GetSerializedSize()
    {
        // version(4) + textureInstance(8) + overlayCount(4) + overlays(12 each)
        // + colorizeSaturation(2) + colorizeHue(2) + colorizeOpacity(4)
        // + flagList + makeupOpacity(4) + swatchList + sortOrder(4) + makeupOpacity2(4)
        // Version 0x0A+ replaces textureInstance(8) with tanFlags(1) + 3 tan states, drops both makeup
        // opacities and adds occultTuning(8); 0x0C adds uiGroup(2) + six floats(24).
        int size = 4 + (IsTanLayout ? 1 + (3 * TanStateSize) : 8) + 4 + (OverlayList.Count * 12) + 2 + 2 + 4;
        size += FlagList.GetSerializedSize(Version > 6);
        if (!IsTanLayout)
            size += 4; // makeupOpacity
        size += SwatchList.GetSerializedSize();
        size += 4; // sortOrder
        size += IsTanLayout ? 8 : 4; // occultTuning or makeupOpacity2
        if (Version >= Version0C)
            size += 2 + (6 * 4); // uiGroup + slider min/max/step + F1-F3
        return size;
    }
}

/// <summary>
/// One tan state of a version 0x0A+ skin tone (S4S "NoTan"/"DeepTan"/"Sunburned").
/// Source: no legacy equivalent (legacy SkinToneResource.cs lines 74-97 only know versions up to 9); layout
/// derived from S4S field names plus byte analysis, verified against all 18 version 0x0A and 561 version 0x0C
/// skin tones in the installed game.
/// </summary>
/// <param name="OverlayTexture">Overlay texture instance (for NoTan, the former texture instance).</param>
/// <param name="BurnOverlayTexture">Burn overlay texture instance.</param>
/// <param name="Unknown">Unknown float (S4S "Unknown"; 1.0 or 0.8 in the game).</param>
/// <param name="MakeupOpacity">Makeup opacity for this state.</param>
/// <param name="MakeupOpacity2">Secondary makeup opacity for this state.</param>
public readonly record struct SkinToneTanState(
    ulong OverlayTexture,
    ulong BurnOverlayTexture,
    float Unknown,
    float MakeupOpacity,
    float MakeupOpacity2);

/// <summary>
/// Reference to an overlay texture for a specific age/gender combination.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SkinToneResource.cs lines 138-212
/// </summary>
/// <param name="AgeGender">Age and gender flags for this overlay.</param>
/// <param name="TextureReference">Reference to the texture instance.</param>
public readonly record struct OverlayReference(AgeGenderFlags AgeGender, ulong TextureReference);
