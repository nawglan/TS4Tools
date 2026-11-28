using TS4Tools.Resources;
using TS4Tools.Wrappers.Attributes;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// CAS Part resource (0x034AEECB) - defines Create-A-Sim clothing and accessory parts.
/// Supports every version branch of the active legacy implementation (0x1B and later,
/// including 0x1C, 0x1E, 0x1F, 0x20, 34+, 36+ and 37 = 0x25), plus the newer game versions
/// 0x28, 0x29, 0x2A, 0x2B, 0x2E, 0x31, 0x32, 0x33 and 0x34. The version that was read is the
/// version that is written back.
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/CASPartResource.cs
/// Parse: lines 115-226, UnParse: lines 228-352 (layout up to version 0x25).
/// Versions 0x28-0x34 have no legacy code: their layout is derived from Sims 4 Studio field names
/// plus byte analysis of the installed game, and verified by walking every CASP of each version in
/// the installed game to its exact end (unique resource payloads verified: 0x28: 3232, 0x29: 426,
/// 0x2A: 17975, 0x2B: 8876, 0x2E: 17056, 0x31: 10495, 0x32: 3991, 0x33: 105855, 0x34: 5600).
/// The versions in between (0x26, 0x27, 0x2C, 0x2D, 0x2F, 0x30) do not occur in game data and are
/// still refused, as is anything above 0x34.
/// </summary>
public sealed class CasPartResource : TypedResource
{
    /// <summary>
    /// Resource type ID for CAS Part resources.
    /// </summary>
    public const uint TypeId = 0x034AEECB;

    /// <summary>
    /// Default version for new resources.
    /// </summary>
    public const uint DefaultVersion = 0x1C; // 28

    #region Version Constants

    /// <summary>Version threshold for sharedUVMapSpace field (v27+).</summary>
    private const uint VersionSharedUvMapSpace = 0x1B; // 27

    /// <summary>Version threshold for voiceEffectHash field (v28+).</summary>
    private const uint VersionVoiceEffectHash = 0x1C; // 28

    /// <summary>Version threshold for usedMaterialCount / material set hashes / emissionMapKey (v30+).</summary>
    private const uint VersionMaterialSets = 0x1E; // 30

    /// <summary>Version threshold for hideForOccultFlags (v31+).</summary>
    private const uint VersionHideForOccult = 0x1F; // 31

    /// <summary>Version threshold for reserved1 (v32+).</summary>
    private const uint VersionReserved1 = 0x20; // 32

    /// <summary>Version threshold for packID / packFlags / reserved2 (v34+).</summary>
    private const uint VersionPackInfo = 34;

    /// <summary>Version threshold for 64-bit excludeModifierRegionFlags (v36+).</summary>
    private const uint VersionExcludeModifierRegion64 = 36;

    /// <summary>Version threshold for 32-bit flag list values (v37+).</summary>
    private const uint VersionFlag32 = 37;

    /// <summary>Highest version with a legacy layout (CASPartResource.cs line 137: version &gt;= 37).</summary>
    public const uint MaxLegacyVersion = VersionFlag32;

    // Versions newer than legacy. Each threshold is the first version observed in game data that has
    // the field; the layouts were verified against every CASP of that version in the installed game.

    /// <summary>parmFlags2 byte, oppositeGenderPart and fallbackPart (0x28+).</summary>
    private const uint VersionParmFlags2 = 0x28;

    /// <summary>excludePartFlags2 (0x29+; replaced by the exclude part flags list from 0x33).</summary>
    private const uint VersionExcludePartFlags2 = 0x29;

    /// <summary>blendGeometryKey (0x2A+).</summary>
    private const uint VersionBlendGeometry = 0x2A;

    /// <summary>gameplayLockedDescriptionKey (0x2B+).</summary>
    private const uint VersionGameplayLockedDescription = 0x2B;

    /// <summary>U1/U2 occult flags, the eleven swatch slider values and the linked parts list (0x2E+).</summary>
    private const uint VersionSliders = 0x2E;

    /// <summary>colorShiftMaskKey (0x31+).</summary>
    private const uint VersionColorShiftMask = 0x31;

    /// <summary>Unknown1 16-bit value after parmFlags2 (0x32+).</summary>
    private const uint VersionUnknown1 = 0x32;

    /// <summary>Count-prefixed exclude part flags list replacing excludePartFlags/excludePartFlags2 (0x33+).</summary>
    private const uint VersionExcludePartFlagsList = 0x33;

    /// <summary>sheenMapKey (0x34+).</summary>
    private const uint VersionSheenMap = 0x34;

    /// <summary>Highest supported version (newest verified game version).</summary>
    public const uint MaxSupportedVersion = VersionSheenMap;

    /// <summary>Length of the reserved2 block (v34+).</summary>
    private const int Reserved2Length = 9;

    /// <summary>Upper bound for the exclude part flags list count (game data always has 3).</summary>
    private const uint MaxExcludePartFlagsListCount = 64;

    /// <summary>
    /// True for every version whose layout is known: all legacy versions (up to 0x25) and the newer
    /// versions verified against game data. Unverified versions in between are refused.
    /// </summary>
    public static bool IsSupportedVersion(uint version) =>
        version <= MaxLegacyVersion
        || version is 0x28 or 0x29 or 0x2A or 0x2B or 0x2E or 0x31 or 0x32 or 0x33 or 0x34;

    #endregion

    #region Properties

    /// <summary>Resource format version.</summary>
    public uint Version { get; set; } = DefaultVersion;

    /// <summary>Preset count (should always be 0).</summary>
    public uint PresetCount { get; set; }

    /// <summary>Display name of the CAS part.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Sort priority for display ordering.</summary>
    public float SortPriority { get; set; }

    /// <summary>Secondary sort index.</summary>
    public ushort SecondarySortIndex { get; set; }

    /// <summary>Property ID.</summary>
    public uint PropertyId { get; set; }

    /// <summary>Aural material hash for sound effects.</summary>
    public uint AuralMaterialHash { get; set; }

    /// <summary>Parameter flags controlling visibility and behavior.</summary>
    public ParmFlag ParmFlags { get; set; }

    /// <summary>Second parameter flag byte (0x28+; S4S "PartFlags2").</summary>
    public byte ParmFlags2 { get; set; }

    /// <summary>
    /// Unknown 16-bit value after <see cref="ParmFlags2"/> (0x32+). Game data only holds 0 or 1; the
    /// S4S dumps do not identify it, so it is kept verbatim under a neutral name.
    /// </summary>
    public ushort Unknown1 { get; set; }

    /// <summary>Body part exclusion flags (before 0x33; from 0x33 see <see cref="ExcludePartFlagsList"/>).</summary>
    public ExcludePartFlag ExcludePartFlags { get; set; }

    /// <summary>Second body part exclusion flags (0x29-0x32; S4S "ExcludePartFlags2").</summary>
    public ulong ExcludePartFlags2 { get; set; }

    /// <summary>
    /// Count-prefixed body part exclusion flags (0x33+; S4S "ExcludePartFlagsList", whose first two
    /// entries S4S also shows as ExcludePartFlags and ExcludePartFlags2). Replaces
    /// <see cref="ExcludePartFlags"/> and <see cref="ExcludePartFlags2"/> from 0x33.
    /// </summary>
    public List<ulong> ExcludePartFlagsList { get; set; } = [];

    /// <summary>Modifier region exclusion flags (32-bit before v36, 64-bit from v36).</summary>
    public ulong ExcludeModifierRegionFlags { get; set; }

    /// <summary>List of catalog tag flags (16-bit values before v37, 32-bit values from v37).</summary>
    public CaspFlagList FlagList { get; set; } = new();

    /// <summary>Deprecated price field.</summary>
    public uint DeprecatedPrice { get; set; }

    /// <summary>String table key for part title.</summary>
    public uint PartTitleKey { get; set; }

    /// <summary>String table key for part description.</summary>
    public uint PartDescriptionKey { get; set; }

    /// <summary>String table key for the gameplay-locked description (0x2B+).</summary>
    public uint GameplayLockedDescriptionKey { get; set; }

    /// <summary>Unique texture space flag.</summary>
    public byte UniqueTextureSpace { get; set; }

    /// <summary>Body type for this CAS part.</summary>
    public BodyType BodyType { get; set; }

    /// <summary>Body sub-type.</summary>
    public int BodySubType { get; set; }

    /// <summary>Age and gender flags.</summary>
    public AgeGenderFlags AgeGender { get; set; }

    /// <summary>Reserved value (v32+, normally 1).</summary>
    public uint Reserved1 { get; set; }

    /// <summary>Pack ID (v34+).</summary>
    public short PackId { get; set; }

    /// <summary>Pack flags (v34+).</summary>
    public PackFlag PackFlags { get; set; }

    /// <summary>Nine reserved bytes (v34+, normally zero). Always exactly 9 bytes.</summary>
    public byte[] Reserved2 { get; set; } = new byte[Reserved2Length];

    /// <summary>Unused byte 2 (only before v34).</summary>
    public byte Unused2 { get; set; }

    /// <summary>Unused byte 3 (only before v34, and only present if Unused2 > 0).</summary>
    public byte Unused3 { get; set; }

    /// <summary>Swatch colors for this part.</summary>
    public SwatchColorList SwatchColors { get; set; } = new();

    /// <summary>TGI index for buff resource.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte BuffResKey { get; set; }

    /// <summary>TGI index for variant thumbnail.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte VariantThumbnailKey { get; set; }

    /// <summary>Voice effect hash (v28+).</summary>
    public ulong VoiceEffectHash { get; set; }

    /// <summary>Number of used materials (v30+). The three material set hashes exist only when this is greater than 0.</summary>
    public byte UsedMaterialCount { get; set; }

    /// <summary>Upper body material set hash (v30+, when UsedMaterialCount greater than 0).</summary>
    public uint MaterialSetUpperBodyHash { get; set; }

    /// <summary>Lower body material set hash (v30+, when UsedMaterialCount greater than 0).</summary>
    public uint MaterialSetLowerBodyHash { get; set; }

    /// <summary>Shoes material set hash (v30+, when UsedMaterialCount greater than 0).</summary>
    public uint MaterialSetShoesHash { get; set; }

    /// <summary>Occult types for which this part is hidden (v31+).</summary>
    public OccultTypesDisabled HideForOccultFlags { get; set; }

    /// <summary>
    /// First additional occult flag set (0x2E+; S4S "U1", shown as occult flags). Meaning unknown.
    /// S4S names U1/U2 but the dumps cannot tell their order apart (their values are always equal there).
    /// </summary>
    public OccultTypesDisabled U1 { get; set; }

    /// <summary>Second additional occult flag set (0x2E+; S4S "U2"). Meaning unknown.</summary>
    public OccultTypesDisabled U2 { get; set; }

    /// <summary>Instance of the opposite-gender CAS part (0x28+).</summary>
    public ulong OppositeGenderPart { get; set; }

    /// <summary>Instance of the fallback CAS part (0x28+).</summary>
    public ulong FallbackPart { get; set; }

    /// <summary>Swatch opacity slider minimum (0x2E+).</summary>
    public float SliderOpacityMinimumValue { get; set; }

    /// <summary>Swatch opacity slider step (0x2E+).</summary>
    public float SliderOpacityStepValue { get; set; }

    /// <summary>Swatch hue slider minimum (0x2E+).</summary>
    public float SliderHueMinimumValue { get; set; }

    /// <summary>Swatch hue slider maximum (0x2E+).</summary>
    public float SliderHueMaximumValue { get; set; }

    /// <summary>Swatch hue slider step (0x2E+).</summary>
    public float SliderHueStepValue { get; set; }

    /// <summary>Swatch saturation slider minimum (0x2E+).</summary>
    public float SliderSaturationMinimumValue { get; set; }

    /// <summary>Swatch saturation slider maximum (0x2E+).</summary>
    public float SliderSaturationMaximumValue { get; set; }

    /// <summary>Swatch saturation slider step (0x2E+).</summary>
    public float SliderSaturationStepValue { get; set; }

    /// <summary>Swatch brightness slider minimum (0x2E+).</summary>
    public float SliderBrightnessMinimumValue { get; set; }

    /// <summary>Swatch brightness slider maximum (0x2E+).</summary>
    public float SliderBrightnessMaximumValue { get; set; }

    /// <summary>Swatch brightness slider step (0x2E+).</summary>
    public float SliderBrightnessStepValue { get; set; }

    /// <summary>TGI indices of linked CAS parts (0x2E+; byte count prefix; entries reference CASP keys).</summary>
    public List<byte> LinkedParts { get; set; } = [];

    /// <summary>TGI index for naked layer.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte NakedKey { get; set; }

    /// <summary>TGI index for parent part.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte ParentKey { get; set; }

    /// <summary>Sort layer for rendering order.</summary>
    public int SortLayer { get; set; }

    /// <summary>LOD block list.</summary>
    public LodBlockList LodBlocks { get; set; } = new();

    /// <summary>Slot key indices.</summary>
    public List<byte> SlotKeys { get; set; } = [];

    /// <summary>TGI index for diffuse shadow.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte DiffuseShadowKey { get; set; }

    /// <summary>TGI index for shadow.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte ShadowKey { get; set; }

    /// <summary>Composition method.</summary>
    public byte CompositionMethod { get; set; }

    /// <summary>TGI index for region map.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte RegionMapKey { get; set; }

    /// <summary>Region/layer overrides.</summary>
    public CaspOverrideList Overrides { get; set; } = new();

    /// <summary>TGI index for normal map.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte NormalMapKey { get; set; }

    /// <summary>TGI index for specular map.</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte SpecularMapKey { get; set; }

    /// <summary>Shared UV map space (v27+).</summary>
    public uint SharedUvMapSpace { get; set; }

    /// <summary>TGI index for emission map (v30+).</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte EmissionMapKey { get; set; }

    /// <summary>TGI index for blend geometry (0x2A+; references BGEO 0x067CAA11 in game data).</summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte BlendGeometryKey { get; set; }

    /// <summary>
    /// TGI index for the color shift mask (0x31+; references RLE2 images in game data). Named after the
    /// S4S field set; no dump had a non-null value to confirm the name.
    /// </summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte ColorShiftMaskKey { get; set; }

    /// <summary>
    /// TGI index for the sheen map (0x34+; references DDS images in game data). Named after the S4S
    /// field set; no dump had a non-null value to confirm the name.
    /// </summary>
    [TgiBlockIndex(nameof(TgiBlocks))]
    public byte SheenMapKey { get; set; }

    /// <summary>TGI block list for referenced resources.</summary>
    public CaspTgiBlockList TgiBlocks { get; set; } = new();

    #endregion

    /// <summary>
    /// Creates a new CasPartResource.
    /// </summary>
    public CasPartResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        try
        {
            ParseCore(data);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IndexOutOfRangeException)
        {
            throw new InvalidDataException("CAS Part data is truncated or malformed.", ex);
        }
    }

    // Source: CASPartResource.cs lines 115-226
    private void ParseCore(ReadOnlySpan<byte> data)
    {
        int offset = 0;

        // Header
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Legacy's newest branch is version 37 (CASPartResource.cs lines 134-137, 253; ContentFields line 1064).
        // The newer game versions handled below were verified against the installed game; any other
        // version (the unobserved gaps 0x26/0x27/0x2C/0x2D/0x2F/0x30, or anything above 0x34) has an
        // unknown layout and is refused rather than misparsed.
        if (!IsSupportedVersion(Version))
            throw new UnsupportedResourceVersionException("CASP", Version, MaxSupportedVersion);

        // TGI offset - stored as (actualOffset - 8)
        uint tgiOffsetRaw = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        int tgiOffset = (int)(tgiOffsetRaw + 8);
        offset += 4;

        PresetCount = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        if (PresetCount != 0)
        {
            throw new InvalidDataException($"CAS Part preset count must be 0, found {PresetCount}");
        }

        // Name (BigEndianUnicode string)
        Name = BigEndianUnicodeString.Read(data[offset..], out int nameBytes);
        offset += nameBytes;

        // Basic properties
        SortPriority = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        offset += 4;

        SecondarySortIndex = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
        offset += 2;

        PropertyId = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        AuralMaterialHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        ParmFlags = (ParmFlag)data[offset++];

        // Newer than legacy (CASPartResource.cs lines 132-133 is the baseline: parmFlags, excludePartFlags).
        // Layout derived from S4S field names plus byte analysis, verified against every game CASP of
        // versions 0x28-0x34 (see class summary for counts).
        if (Version >= VersionParmFlags2)
        {
            ParmFlags2 = data[offset++];
        }

        if (Version >= VersionUnknown1)
        {
            Unknown1 = BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
            offset += 2;
        }

        if (Version >= VersionExcludePartFlagsList)
        {
            // 0x33+: uint32 count + count * uint64 (count is 3 in all 111,455 distinct game CASP payloads of 0x33/0x34)
            uint excludeCount = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
            if (excludeCount > MaxExcludePartFlagsListCount || offset + (long)excludeCount * 8 > data.Length)
            {
                throw new InvalidDataException($"Invalid exclude part flags count: {excludeCount}");
            }

            ExcludePartFlagsList = new List<ulong>((int)excludeCount);
            for (int i = 0; i < excludeCount; i++)
            {
                ExcludePartFlagsList.Add(BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]));
                offset += 8;
            }
        }
        else
        {
            ExcludePartFlags = (ExcludePartFlag)BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;

            if (Version >= VersionExcludePartFlags2)
            {
                ExcludePartFlags2 = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
                offset += 8;
            }
        }

        // CASPartResource.cs lines 138-139: 64-bit from v36, otherwise 32-bit
        if (Version >= VersionExcludeModifierRegion64)
        {
            ExcludeModifierRegionFlags = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;
        }
        else
        {
            ExcludeModifierRegionFlags = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        // CASPartResource.cs lines 141-146: 32-bit flag values from v37, otherwise 16-bit
        FlagList = CaspFlagList.Parse(data, ref offset, Version >= VersionFlag32);

        // More basic properties
        DeprecatedPrice = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        PartTitleKey = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        PartDescriptionKey = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // Newer than legacy (baseline CASPartResource.cs lines 144-146); verified against game data 0x2B+.
        if (Version >= VersionGameplayLockedDescription)
        {
            GameplayLockedDescriptionKey = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        UniqueTextureSpace = data[offset++];

        BodyType = (BodyType)BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        BodySubType = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        AgeGender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        // CASPartResource.cs lines 158-161
        if (Version >= VersionReserved1)
        {
            Reserved1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        // CASPartResource.cs lines 162-174
        if (Version >= VersionPackInfo)
        {
            PackId = BinaryPrimitives.ReadInt16LittleEndian(data[offset..]);
            offset += 2;
            PackFlags = (PackFlag)data[offset++];
            Reserved2 = data.Slice(offset, Reserved2Length).ToArray();
            offset += Reserved2Length;
        }
        else
        {
            Unused2 = data[offset++];
            if (Unused2 > 0)
            {
                Unused3 = data[offset++];
            }
        }

        // Swatch colors
        SwatchColors = SwatchColorList.Parse(data[offset..], out int swatchBytes);
        offset += swatchBytes;

        BuffResKey = data[offset++];
        VariantThumbnailKey = data[offset++];

        // Version-gated: voiceEffectHash (v28+)
        if (Version >= VersionVoiceEffectHash)
        {
            VoiceEffectHash = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;
        }

        // CASPartResource.cs lines 181-189
        if (Version >= VersionMaterialSets)
        {
            UsedMaterialCount = data[offset++];
            if (UsedMaterialCount > 0)
            {
                MaterialSetUpperBodyHash = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
                MaterialSetLowerBodyHash = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]);
                MaterialSetShoesHash = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 8)..]);
                offset += 12;
            }
        }

        // CASPartResource.cs lines 190-193
        if (Version >= VersionHideForOccult)
        {
            HideForOccultFlags = (OccultTypesDisabled)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        // Newer than legacy (baseline CASPartResource.cs lines 186-190: hideForOccultFlags, then nakedKey).
        // Verified against game data 0x28+ / 0x2E+.
        if (Version >= VersionSliders)
        {
            U1 = (OccultTypesDisabled)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            U2 = (OccultTypesDisabled)BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]);
            offset += 8;
        }

        if (Version >= VersionParmFlags2)
        {
            OppositeGenderPart = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            FallbackPart = BinaryPrimitives.ReadUInt64LittleEndian(data[(offset + 8)..]);
            offset += 16;
        }

        if (Version >= VersionSliders)
        {
            SliderOpacityMinimumValue = ReadSingle(data, ref offset);
            SliderOpacityStepValue = ReadSingle(data, ref offset);
            SliderHueMinimumValue = ReadSingle(data, ref offset);
            SliderHueMaximumValue = ReadSingle(data, ref offset);
            SliderHueStepValue = ReadSingle(data, ref offset);
            SliderSaturationMinimumValue = ReadSingle(data, ref offset);
            SliderSaturationMaximumValue = ReadSingle(data, ref offset);
            SliderSaturationStepValue = ReadSingle(data, ref offset);
            SliderBrightnessMinimumValue = ReadSingle(data, ref offset);
            SliderBrightnessMaximumValue = ReadSingle(data, ref offset);
            SliderBrightnessStepValue = ReadSingle(data, ref offset);

            byte linkedCount = data[offset++];
            if (offset + linkedCount > data.Length)
            {
                throw new InvalidDataException($"Truncated linked part data: {linkedCount} keys");
            }

            LinkedParts = new List<byte>(linkedCount);
            for (int i = 0; i < linkedCount; i++)
            {
                LinkedParts.Add(data[offset++]);
            }
        }

        NakedKey = data[offset++];
        ParentKey = data[offset++];

        SortLayer = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;

        // Critical: Parse TGI block list BEFORE LOD blocks
        // LOD blocks reference TGI indices, so we need TGI list first
        // Save current position, jump to TGI offset, parse, then return
        int savedOffset = offset;

        if (tgiOffset < offset || tgiOffset >= data.Length)
        {
            throw new InvalidDataException($"TGI offset {tgiOffset} exceeds data length {data.Length}");
        }

        TgiBlocks = CaspTgiBlockList.Parse(data[tgiOffset..], out _);

        // Return to saved position and continue parsing
        offset = savedOffset;

        // LOD blocks
        LodBlocks = LodBlockList.Parse(data[offset..], out int lodBytes);
        offset += lodBytes;

        // Slot keys
        byte slotKeyCount = data[offset++];
        SlotKeys = new List<byte>(slotKeyCount);
        if (offset + slotKeyCount > data.Length)
        {
            throw new InvalidDataException($"Truncated slot key data: {slotKeyCount} keys");
        }
        for (int i = 0; i < slotKeyCount; i++)
        {
            SlotKeys.Add(data[offset++]);
        }

        DiffuseShadowKey = data[offset++];
        ShadowKey = data[offset++];
        CompositionMethod = data[offset++];
        RegionMapKey = data[offset++];

        // CASPartResource.cs line 214: OverrideList (byte count + region/layer entries)
        Overrides = CaspOverrideList.Parse(data, ref offset);

        NormalMapKey = data[offset++];
        SpecularMapKey = data[offset++];

        // Version-gated: sharedUVMapSpace (v27+)
        if (Version >= VersionSharedUvMapSpace)
        {
            SharedUvMapSpace = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
        }

        // CASPartResource.cs lines 221-224
        if (Version >= VersionMaterialSets)
        {
            EmissionMapKey = data[offset++];
        }

        // Newer than legacy (baseline CASPartResource.cs lines 222-224: emissionMapKey is the last field).
        // Verified against game data 0x2A+ / 0x31+ / 0x34+.
        if (Version >= VersionBlendGeometry)
        {
            BlendGeometryKey = data[offset++];
        }

        if (Version >= VersionColorShiftMask)
        {
            ColorShiftMaskKey = data[offset++];
        }

        if (Version >= VersionSheenMap)
        {
            SheenMapKey = data[offset++];
        }
    }

    // Exclude part flags block (baseline CASPartResource.cs line 242: excludePartFlags; 0x29 adds
    // excludePartFlags2, 0x33 replaces both with a count-prefixed list). Layout derived from S4S field
    // names plus byte analysis, verified against every game CASP of 0x29-0x34.
    private void WriteExcludePartFlags(Span<byte> span, ref int offset)
    {
        if (Version >= VersionExcludePartFlagsList)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)ExcludePartFlagsList.Count);
            offset += 4;
            foreach (ulong flags in ExcludePartFlagsList)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], flags);
                offset += 8;
            }
        }
        else
        {
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], (ulong)ExcludePartFlags);
            offset += 8;

            if (Version >= VersionExcludePartFlags2)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], ExcludePartFlags2);
                offset += 8;
            }
        }
    }

    // Fields after hideForOccultFlags and before nakedKey (baseline CASPartResource.cs lines 305-310);
    // 0x28: oppositeGenderPart/fallbackPart, 0x2E: U1/U2, sliders and linked parts.
    private void WriteNewerPartFields(Span<byte> span, ref int offset)
    {
        if (Version >= VersionSliders)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)U1);
            BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 4)..], (uint)U2);
            offset += 8;
        }

        if (Version >= VersionParmFlags2)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], OppositeGenderPart);
            BinaryPrimitives.WriteUInt64LittleEndian(span[(offset + 8)..], FallbackPart);
            offset += 16;
        }

        if (Version >= VersionSliders)
        {
            WriteSingle(span, ref offset, SliderOpacityMinimumValue);
            WriteSingle(span, ref offset, SliderOpacityStepValue);
            WriteSingle(span, ref offset, SliderHueMinimumValue);
            WriteSingle(span, ref offset, SliderHueMaximumValue);
            WriteSingle(span, ref offset, SliderHueStepValue);
            WriteSingle(span, ref offset, SliderSaturationMinimumValue);
            WriteSingle(span, ref offset, SliderSaturationMaximumValue);
            WriteSingle(span, ref offset, SliderSaturationStepValue);
            WriteSingle(span, ref offset, SliderBrightnessMinimumValue);
            WriteSingle(span, ref offset, SliderBrightnessMaximumValue);
            WriteSingle(span, ref offset, SliderBrightnessStepValue);

            if (LinkedParts.Count > 255)
            {
                throw new InvalidOperationException($"LinkedParts count {LinkedParts.Count} exceeds byte max (255)");
            }

            span[offset++] = (byte)LinkedParts.Count;
            foreach (byte key in LinkedParts)
            {
                span[offset++] = key;
            }
        }
    }

    private static float ReadSingle(ReadOnlySpan<byte> data, ref int offset)
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
        offset += 4;
        return value;
    }

    private static void WriteSingle(Span<byte> span, ref int offset, float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(span[offset..], value);
        offset += 4;
    }

    /// <inheritdoc/>
    // Source: CASPartResource.cs lines 228-352
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Same gate as ParseCore: a version with no known layout would be written with a neighbouring layout
        // and then refused on the next load.
        if (!IsSupportedVersion(Version))
            throw new InvalidOperationException($"CASP version 0x{Version:X} has no known layout and cannot be written.");

        // The exclusion flags have two representations and only the one for this version is stored. Refuse to
        // drop a value held in the other one rather than lose it silently.
        if (Version >= VersionExcludePartFlagsList)
        {
            if (ExcludePartFlags != 0 || ExcludePartFlags2 != 0)
                throw new InvalidOperationException(
                    $"CASP version 0x{Version:X} stores exclusion flags in ExcludePartFlagsList; ExcludePartFlags/ExcludePartFlags2 are set and would be lost. Move them into the list and clear them.");
        }
        else if (ExcludePartFlagsList.Count > 0)
        {
            throw new InvalidOperationException(
                $"CASP version 0x{Version:X} stores exclusion flags in ExcludePartFlags{(Version >= VersionExcludePartFlags2 ? "/ExcludePartFlags2" : "")}; ExcludePartFlagsList has entries that would be lost. Move them and clear the list.");
        }
        else if (Version < VersionExcludePartFlags2 && ExcludePartFlags2 != 0)
        {
            throw new InvalidOperationException(
                $"CASP version 0x{Version:X} does not store ExcludePartFlags2 (needs 0x{VersionExcludePartFlags2:X} or newer); its value would be lost.");
        }

        // Same limit as the parser, so a list that is written can be read back.
        if (Version >= VersionExcludePartFlagsList && ExcludePartFlagsList.Count > MaxExcludePartFlagsListCount)
            throw new InvalidOperationException(
                $"CASP exclude part flags list has {ExcludePartFlagsList.Count} entries; at most {MaxExcludePartFlagsListCount} can be written.");

        int size = CalculateSerializedSize();
        var buffer = new byte[size];
        var span = buffer.AsSpan();
        int offset = 0;

        // Header
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Version);
        offset += 4;

        // TGI offset placeholder (will be patched later)
        int tgiOffsetPosition = offset;
        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], 0);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], PresetCount);
        offset += 4;

        offset += BigEndianUnicodeString.Write(span[offset..], Name);

        BinaryPrimitives.WriteSingleLittleEndian(span[offset..], SortPriority);
        offset += 4;

        BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], SecondarySortIndex);
        offset += 2;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], PropertyId);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], AuralMaterialHash);
        offset += 4;

        span[offset++] = (byte)ParmFlags;

        if (Version >= VersionParmFlags2)
        {
            span[offset++] = ParmFlags2;
        }

        if (Version >= VersionUnknown1)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(span[offset..], Unknown1);
            offset += 2;
        }

        WriteExcludePartFlags(span, ref offset);

        if (Version >= VersionExcludeModifierRegion64)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], ExcludeModifierRegionFlags);
            offset += 8;
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)ExcludeModifierRegionFlags);
            offset += 4;
        }

        FlagList.Serialize(span, ref offset, Version >= VersionFlag32);

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], DeprecatedPrice);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], PartTitleKey);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], PartDescriptionKey);
        offset += 4;

        if (Version >= VersionGameplayLockedDescription)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], GameplayLockedDescriptionKey);
            offset += 4;
        }

        span[offset++] = UniqueTextureSpace;

        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], (int)BodyType);
        offset += 4;

        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], BodySubType);
        offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)AgeGender);
        offset += 4;

        if (Version >= VersionReserved1)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], Reserved1);
            offset += 4;
        }

        if (Version >= VersionPackInfo)
        {
            BinaryPrimitives.WriteInt16LittleEndian(span[offset..], PackId);
            offset += 2;
            span[offset++] = (byte)PackFlags;
            var reserved2 = Reserved2;
            if (reserved2 is null || reserved2.Length != Reserved2Length)
            {
                throw new InvalidOperationException($"Reserved2 must be exactly {Reserved2Length} bytes");
            }
            reserved2.CopyTo(span[offset..]);
            offset += Reserved2Length;
        }
        else
        {
            span[offset++] = Unused2;
            if (Unused2 > 0)
            {
                span[offset++] = Unused3;
            }
        }

        offset += SwatchColors.WriteTo(span[offset..]);

        span[offset++] = BuffResKey;
        span[offset++] = VariantThumbnailKey;

        // Version-gated: voiceEffectHash (v28+)
        if (Version >= VersionVoiceEffectHash)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(span[offset..], VoiceEffectHash);
            offset += 8;
        }

        if (Version >= VersionMaterialSets)
        {
            span[offset++] = UsedMaterialCount;
            if (UsedMaterialCount > 0)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], MaterialSetUpperBodyHash);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 4)..], MaterialSetLowerBodyHash);
                BinaryPrimitives.WriteUInt32LittleEndian(span[(offset + 8)..], MaterialSetShoesHash);
                offset += 12;
            }
        }

        if (Version >= VersionHideForOccult)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], (uint)HideForOccultFlags);
            offset += 4;
        }

        WriteNewerPartFields(span, ref offset);

        span[offset++] = NakedKey;
        span[offset++] = ParentKey;

        BinaryPrimitives.WriteInt32LittleEndian(span[offset..], SortLayer);
        offset += 4;

        offset += LodBlocks.WriteTo(span[offset..]);

        if (SlotKeys.Count > 255)
        {
            throw new InvalidOperationException($"SlotKeys count {SlotKeys.Count} exceeds byte max (255)");
        }

        span[offset++] = (byte)SlotKeys.Count;
        foreach (byte key in SlotKeys)
        {
            span[offset++] = key;
        }

        span[offset++] = DiffuseShadowKey;
        span[offset++] = ShadowKey;
        span[offset++] = CompositionMethod;
        span[offset++] = RegionMapKey;

        offset += Overrides.WriteTo(span[offset..]);

        span[offset++] = NormalMapKey;
        span[offset++] = SpecularMapKey;

        // Version-gated: sharedUVMapSpace (v27+)
        if (Version >= VersionSharedUvMapSpace)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(span[offset..], SharedUvMapSpace);
            offset += 4;
        }

        if (Version >= VersionMaterialSets)
        {
            span[offset++] = EmissionMapKey;
        }

        if (Version >= VersionBlendGeometry) span[offset++] = BlendGeometryKey;
        if (Version >= VersionColorShiftMask) span[offset++] = ColorShiftMaskKey;
        if (Version >= VersionSheenMap) span[offset++] = SheenMapKey;

        // Now patch the TGI offset
        // TGI offset is stored as (actualPosition - 8)
        int tgiPosition = offset;
        BinaryPrimitives.WriteUInt32LittleEndian(span[tgiOffsetPosition..], (uint)(tgiPosition - 8));

        // Write TGI blocks
        offset += TgiBlocks.WriteTo(span[offset..]);

        return buffer.AsMemory(0, offset);
    }

    /// <inheritdoc/>
    protected override void InitializeDefaults()
    {
        Version = DefaultVersion;
        PresetCount = 0;
        Name = string.Empty;
        FlagList = new CaspFlagList();
        SwatchColors = new SwatchColorList();
        LodBlocks = new LodBlockList();
        SlotKeys = [];
        Overrides = new CaspOverrideList();
        ExcludePartFlagsList = [];
        LinkedParts = [];
        Reserved2 = new byte[Reserved2Length];
        TgiBlocks = new CaspTgiBlockList();
    }

    private int CalculateSerializedSize()
    {
        int size = 0;

        // Header: version (4) + tgiOffset (4) + presetCount (4)
        size += 12;

        // Name
        size += BigEndianUnicodeString.GetSerializedSize(Name);

        // Basic properties through excludePartFlags
        // sortPriority(4) + secondarySortIndex(2) + propertyId(4) + auralMaterialHash(4)
        // + parmFlags(1) + excludePartFlags(8)
        size += 23;

        if (Version >= VersionParmFlags2) size += 1; // parmFlags2
        if (Version >= VersionUnknown1) size += 2;
        if (Version >= VersionExcludePartFlagsList)
        {
            // replaces excludePartFlags (already counted above) and excludePartFlags2
            size += -8 + 4 + (ExcludePartFlagsList.Count * 8);
        }
        else if (Version >= VersionExcludePartFlags2)
        {
            size += 8;
        }

        // excludeModifierRegionFlags (32-bit, 64-bit from v36)
        size += Version >= VersionExcludeModifierRegion64 ? 8 : 4;

        // Flag list (16-bit values, 32-bit from v37)
        size += FlagList.GetSerializedSize(Version >= VersionFlag32);

        // deprecatedPrice(4) + partTitleKey(4) + partDescriptionKey(4)
        // + uniqueTextureSpace(1) + bodyType(4) + bodySubType(4) + ageGender(4)
        size += 25;

        if (Version >= VersionGameplayLockedDescription) size += 4;
        if (Version >= VersionReserved1) size += 4;
        if (Version >= VersionPackInfo)
        {
            size += 2 + 1 + Reserved2Length;
        }
        else
        {
            size += 1; // unused2
            if (Unused2 > 0) size += 1; // unused3
        }

        // Swatch colors
        size += SwatchColors.GetSerializedSize();

        // buffResKey + variantThumbnailKey
        size += 2;

        // Version-gated voiceEffectHash (v28+)
        if (Version >= VersionVoiceEffectHash)
        {
            size += 8;
        }

        if (Version >= VersionMaterialSets)
        {
            size += 1 + (UsedMaterialCount > 0 ? 12 : 0);
        }

        if (Version >= VersionHideForOccult) size += 4;

        // U1 + U2, 11 slider floats, linked parts (0x2E+); oppositeGenderPart + fallbackPart (0x28+)
        if (Version >= VersionSliders) size += 8 + (11 * 4) + 1 + LinkedParts.Count;
        if (Version >= VersionParmFlags2) size += 16;

        // nakedKey + parentKey + sortLayer
        size += 2 + 4;

        // LOD blocks
        size += LodBlocks.GetSerializedSize();

        // Slot keys
        size += 1 + SlotKeys.Count;

        // diffuseShadowKey + shadowKey + compositionMethod + regionMapKey
        size += 4;

        size += Overrides.GetSerializedSize();

        // normalMapKey + specularMapKey
        size += 2;

        // Version-gated sharedUVMapSpace (v27+)
        if (Version >= VersionSharedUvMapSpace)
        {
            size += 4;
        }

        if (Version >= VersionMaterialSets) size += 1;
        if (Version >= VersionBlendGeometry) size += 1;
        if (Version >= VersionColorShiftMask) size += 1;
        if (Version >= VersionSheenMap) size += 1;

        // TGI blocks
        size += TgiBlocks.GetSerializedSize();

        return size;
    }
}
