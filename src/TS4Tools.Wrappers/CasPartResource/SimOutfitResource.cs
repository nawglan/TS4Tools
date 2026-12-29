using TS4Tools.Resources;
using TS4Tools.Wrappers.CatalogResource;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Sim Outfit resource (0x025ED6F4, "SIMO"; Sims 4 Studio calls it SimInfoResource).
/// Contains sim outfit data with slider references, TGI lists, and customization data.
///
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SimOutfitResource.cs lines 30-523
/// (single layout, no version branches; real game data at versions 0x12 and 0x14 matches it).
///
/// Versions 0x15-0x26 have no legacy code. Their layouts are derived from the Sims 4 Studio SimInfoResource
/// field names plus byte analysis, and each version branch was verified by walking every distinct resource of
/// that version in the installed game to the exact start of its TGI list (unique resources per version:
/// 0x15: 311, 0x16: 381, 0x17: 27, 0x18: 216, 0x1B: 1698, 0x1C: 443, 0x20: 456, 0x21: 198, 0x25: 58,
/// 0x26: 5449). Each version adds to the previous one (positions are relative to the legacy fields):
/// <list type="bullet">
/// <item>0x15: <see cref="Species"/> (uint32) after <see cref="Gender"/>.</item>
/// <item>0x16: <see cref="U2"/> (uint32) after <see cref="Species"/>.</item>
/// <item>0x17: <see cref="OutfitUnknownReference.OutfitFlagsHigh"/> (uint64) after each outfit's flags.</item>
/// <item>0x18 (and 0x1B, same layout): <see cref="PeltLayers"/> (byte count) after <see cref="SkinToneReference"/>.</item>
/// <item>0x1C: <see cref="SkinToneValShift"/> (float) after <see cref="SkinToneReference"/>;
/// <see cref="OutfitUnknownReference2.ColorShift"/> (uint64) on each outfit part.</item>
/// <item>0x20: <see cref="Pronouns"/> after <see cref="U2"/>; <see cref="GrowthParts"/> after the genetic parts;
/// the flags byte at the end of <see cref="Unknown13"/> widens to uint32 (12-byte blob).</item>
/// <item>0x21: <see cref="OutfitUnknownReference2.ObjectId"/> (uint64) on each outfit part.</item>
/// <item>0x25: <see cref="AgedFaceModifiers"/>/<see cref="AgedBodyModifiers"/> after <see cref="SliderReferences2"/>;
/// <see cref="OutfitUnknownReference2.LayerId"/> (byte) on each outfit part; genetic parts gain a color-shift mask
/// and a byte (<see cref="GeneticParts"/> replaces <see cref="SliderReferences5"/>).</item>
/// <item>0x26: each outfit's two flag words become a uint32-counted list (<see cref="OutfitUnknownReference.OutfitFlagsArray"/>).</item>
/// </list>
/// Versions not present in the game (0x19, 0x1A, 0x1D-0x1F, 0x22-0x24) and anything above 0x26 are refused.
/// <para>The legacy layout versions that no game file has (0x00-0x11 and 0x13) are kept only: they are read, and a
/// resource that was loaded with one of them is written with it, but the writer refuses them for any other resource
/// (see <see cref="Version"/>).</para>
/// </summary>
public sealed class SimOutfitResource : TypedResource
{
    /// <summary>
    /// Type ID for Sim Outfit resources.
    /// </summary>
    public const uint TypeId = 0x025ED6F4;

    /// <summary>
    /// Highest version this wrapper parses. Versions up to <see cref="LegacyMaxVersion"/> use the legacy layout;
    /// newer ones are only accepted when they are one of the verified versions listed on the class.
    /// </summary>
    public const uint MaxSupportedVersion = 0x26;

    /// <summary>Highest version that has the legacy s4pi layout (SimOutfitResource.cs lines 66-123).</summary>
    public const uint LegacyMaxVersion = 0x14;

    // First version that has each field (see the class summary for how they were verified).
    internal const uint VersionSpecies = 0x15;
    internal const uint VersionU2 = 0x16;
    internal const uint VersionOutfitFlagsHigh = 0x17;
    internal const uint VersionPeltLayers = 0x18;
    internal const uint VersionColorShift = 0x1C;
    internal const uint VersionPronouns = 0x20;
    internal const uint VersionObjectId = 0x21;
    internal const uint VersionAgedModifiers = 0x25;
    internal const uint VersionOutfitFlagsArray = 0x26;

    private const int MaxPronounLength = 1024;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    #region Properties

    /// <summary>
    /// Resource version.
    /// </summary>
    /// <remarks>
    /// <para>The game has the versions 0x12, 0x14, 0x15 to 0x18, 0x1B, 0x1C, 0x20, 0x21, 0x25 and 0x26. TS4 MorphMaker
    /// makes no sim outfit (its SIMO class is empty, legacy_references/TS4MorphMaker/src/SIMO.cs lines 25-27), so the
    /// game alone decides. The other versions of the legacy layout (0x00 to 0x11 and 0x13) are kept only: a resource
    /// that was loaded with one of them keeps it, gives back its bytes and can be edited and saved with it, or set to a
    /// version of the game and back. The setter takes any value, so the order of the edits does not matter
    /// (DECISIONS.md D-0025). The writer refuses, when <see cref="TypedResource.Data"/> is read, a version that has no
    /// layout, and a kept-only version that the resource was not loaded with (a new resource was loaded with none),
    /// with <see cref="InvalidOperationException"/>.</para>
    /// <para>A new resource has the version 0x14, the newest version of the legacy layout.</para>
    /// </remarks>
    public uint Version { get; set; }

    // The version that the reader gave, or null for a new resource. A kept-only version is written only when it is
    // this one (DECISIONS.md D-0026).
    private uint? _loadedVersion;

    /// <summary>
    /// Unknown float value 1.
    /// </summary>
    public float Unknown1 { get; set; }

    /// <summary>
    /// Unknown float value 2.
    /// </summary>
    public float Unknown2 { get; set; }

    /// <summary>
    /// Unknown float value 3.
    /// </summary>
    public float Unknown3 { get; set; }

    /// <summary>
    /// Unknown float value 4.
    /// </summary>
    public float Unknown4 { get; set; }

    /// <summary>
    /// Unknown float value 5.
    /// </summary>
    public float Unknown5 { get; set; }

    /// <summary>
    /// Unknown float value 6.
    /// </summary>
    public float Unknown6 { get; set; }

    /// <summary>
    /// Unknown float value 7.
    /// </summary>
    public float Unknown7 { get; set; }

    /// <summary>
    /// Unknown float value 8.
    /// </summary>
    public float Unknown8 { get; set; }

    /// <summary>
    /// Age flags.
    /// </summary>
    public AgeGenderFlags Age { get; set; }

    /// <summary>
    /// Gender flags.
    /// </summary>
    public AgeGenderFlags Gender { get; set; }

    /// <summary>
    /// Species (S4S "Species"; game data holds 1-6). Serialized from version 0x15. Version 0x15 has a single
    /// uint32 here and it is taken to be this field because it is the first of the two from 0x16 on; every 0x15
    /// resource in the game holds 1, so the two interpretations cannot be told apart there.
    /// </summary>
    public Species Species { get; set; }

    /// <summary>
    /// The occult type of the outfit's sim (S4S "U2"; game <c>OccultType</c> flags). Serialized from version 0x16.
    /// </summary>
    /// <remarks>
    /// The type follows <c>OccultType</c> in <c>sims/occult/occult_enums.pyc</c> (<c>Data/Simulation/Gameplay/simulation.zip</c>).
    /// A survey of the game install (17,916 outfits of version 0x16 or later, 3,171 packages) found only single bits:
    /// 1 (Human) in 17,566, 2 (Alien) in 72, 4 (Vampire) in 100, 8 (Mermaid) in 16, 16 (Witch) in 26,
    /// 32 (Werewolf) in 76 and 64 (Fairy) in 60. Every pet outfit holds 1. Each occult bit appears only in the pack
    /// that adds that occult: Alien in EP01, Vampire in GP04, Mermaid in EP07, Witch in GP08 and EP17, Werewolf in GP12
    /// and Fairy in EP19. All 72 Alien outfits use the alien skin tone, and 80 of the 100 Vampire outfits use the
    /// vampire skin tone. Resources older than 0x16 have no such field and read as <see cref="OccultType.None"/>.
    /// </remarks>
    public OccultType U2 { get; set; }

    /// <summary>
    /// Pronoun strings (S4S "Pronouns"; uint32 count, then per entry a uint32 byte length and the bytes, ASCII in
    /// game data, read as UTF-8). Serialized from version 0x20.
    /// </summary>
    public List<string> Pronouns { get; set; } = [];

    /// <summary>
    /// Skin tone reference instance ID.
    /// </summary>
    public ulong SkinToneReference { get; set; }

    /// <summary>
    /// Skin tone value shift (S4S "SkinToneValShift"). Serialized from version 0x1C.
    /// </summary>
    public float SkinToneValShift { get; set; }

    /// <summary>
    /// Pelt layers (S4S "PeltLayers"; byte count, 12 bytes each). Serialized from version 0x18.
    /// </summary>
    public List<PeltLayer> PeltLayers { get; set; } = [];

    /// <summary>
    /// Unknown TGI index list.
    /// </summary>
    public List<byte> Unknown9 { get; set; } = [];

    /// <summary>
    /// Unknown byte list.
    /// </summary>
    public List<byte> UnknownByteList { get; set; } = [];

    /// <summary>
    /// Slider references list 1.
    /// </summary>
    public List<SliderReference> SliderReferences1 { get; set; } = [];

    /// <summary>
    /// Slider references list 2.
    /// </summary>
    public List<SliderReference> SliderReferences2 { get; set; } = [];

    /// <summary>
    /// Aged face modifiers (S4S "AgedFaceModifiers"; same element layout as <see cref="SliderReferences1"/>).
    /// Serialized from version 0x25.
    /// </summary>
    public List<SliderReference> AgedFaceModifiers { get; set; } = [];

    /// <summary>
    /// Aged body modifiers (S4S "AgedBodyModifiers"; same element layout as <see cref="SliderReferences2"/>).
    /// Serialized from version 0x25.
    /// </summary>
    public List<SliderReference> AgedBodyModifiers { get; set; } = [];

    /// <summary>
    /// Unknown data blob 10 (24 bytes).
    /// </summary>
    public byte[] Unknown10 { get; set; } = new byte[24];

    /// <summary>
    /// Unknown block list 11.
    /// </summary>
    public List<OutfitUnknownBlock> Unknown11 { get; set; } = [];

    /// <summary>
    /// Slider references list 3.
    /// </summary>
    public List<SliderReference> SliderReferences3 { get; set; } = [];

    /// <summary>
    /// Slider references list 4.
    /// </summary>
    public List<SliderReference> SliderReferences4 { get; set; } = [];

    /// <summary>
    /// Unknown data blob 12 (16 bytes).
    /// </summary>
    public byte[] Unknown12 { get; set; } = new byte[16];

    /// <summary>
    /// Slider references list 5. Serialized for versions below 0x25; from 0x25 on the elements are longer and are
    /// held in <see cref="GeneticParts"/> instead.
    /// </summary>
    public List<SliderReference> SliderReferences5 { get; set; } = [];

    /// <summary>
    /// Genetic parts (S4S "GeneticData.Parts"; byte count, then TGI index, body type, color-shift mask and a byte
    /// per entry). Serialized from version 0x25 in place of <see cref="SliderReferences5"/>.
    /// </summary>
    public List<GeneticPartReference> GeneticParts { get; set; } = [];

    /// <summary>
    /// Growth parts (S4S "GeneticData.GrowthParts"; byte count, then TGI index and body type per entry).
    /// Serialized from version 0x20.
    /// </summary>
    public List<OutfitUnknownReference2> GrowthParts { get; set; } = [];

    /// <summary>
    /// Unknown data blob 13: 9 bytes, or 12 bytes from version 0x20 (its last field widens from a byte to a
    /// uint32; S4S reads the blob as genetic VoiceActor, VoicePitch and Flags).
    /// </summary>
    public byte[] Unknown13 { get; set; } = new byte[9];

    /// <summary>
    /// CASP reference instance ID.
    /// </summary>
    public ulong CaspReference { get; set; }

    /// <summary>
    /// Data reference list (instance IDs).
    /// </summary>
    public List<ulong> DataReferenceList { get; set; } = [];

    /// <summary>
    /// TGI block list (stored at end of resource in IGT order).
    /// </summary>
    public List<TgiReference> TgiList { get; set; } = [];

    #endregion

    /// <summary>
    /// Creates a new Sim Outfit resource.
    /// </summary>
    public SimOutfitResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }

    /// <summary>
    /// Whether <paramref name="version"/> is parsed: every legacy-layout version, plus the newer versions verified
    /// against the installed game.
    /// </summary>
    public static bool IsSupportedVersion(uint version) =>
        version <= LegacyMaxVersion || version is 0x15 or 0x16 or 0x17 or 0x18 or 0x1B or 0x1C or 0x20 or 0x21 or 0x25 or 0x26;

    // The versions of the game: 0x12, 0x14 and every newer version that the wrapper reads. The other legacy layout
    // versions (0x00-0x11, 0x13) are kept only (DECISIONS.md D-0026).
    private static bool IsGameVersion(uint version) =>
        version is 0x12 or 0x14 || (version > LegacyMaxVersion && IsSupportedVersion(version));

    /// <summary>Size of <see cref="Unknown13"/> for a version.</summary>
    internal static int Unknown13Size(uint version) => version >= VersionPronouns ? 12 : 9;

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            InitializeDefaults();
            return;
        }

        int offset = 0;

        // Source: SimOutfitResource.cs lines 70-71
        Version = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        _loadedVersion = Version;
        offset += 4;
        if (!IsSupportedVersion(Version))
            throw new UnsupportedResourceVersionException("SimOutfit", Version, MaxSupportedVersion);
        uint version = Version;

        uint tgiOffset = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]) + 8;
        offset += 4;

        // Parse TGI list at tgiOffset first (needed for index references)
        // Source: SimOutfitResource.cs lines 74-79
        int tgiListOffset = (int)tgiOffset;
        if (tgiListOffset < data.Length)
        {
            int tgiCount = data[tgiListOffset++];
            TgiList = new List<TgiReference>(tgiCount);
            for (int i = 0; i < tgiCount; i++)
            {
                // IGT order: Instance (8), Group (4), Type (4)
                ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[tgiListOffset..]);
                tgiListOffset += 8;
                uint group = BinaryPrimitives.ReadUInt32LittleEndian(data[tgiListOffset..]);
                tgiListOffset += 4;
                uint type = BinaryPrimitives.ReadUInt32LittleEndian(data[tgiListOffset..]);
                tgiListOffset += 4;
                TgiList.Add(new TgiReference(instance, type, group));
            }
        }

        // Source: SimOutfitResource.cs lines 81-88
        Unknown1 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        Unknown2 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        Unknown3 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        Unknown4 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        Unknown5 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        Unknown6 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        Unknown7 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        Unknown8 = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;

        // Source: SimOutfitResource.cs lines 90-92
        Age = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]); offset += 4;
        Gender = (AgeGenderFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]); offset += 4;

        // Versions 0x15+ (no legacy code; see the class summary)
        if (version >= VersionSpecies)
        {
            Species = (Species)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]); offset += 4;
        }
        if (version >= VersionU2)
        {
            U2 = (OccultType)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]); offset += 4;
        }
        if (version >= VersionPronouns)
            Pronouns = ParsePronouns(data, ref offset);

        SkinToneReference = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]); offset += 8;

        if (version >= VersionColorShift)
        {
            SkinToneValShift = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]); offset += 4;
        }
        if (version >= VersionPeltLayers)
        {
            int peltCount = data[offset++];
            PeltLayers = new List<PeltLayer>(peltCount);
            for (int i = 0; i < peltCount; i++)
            {
                ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]); offset += 8;
                uint color = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]); offset += 4;
                PeltLayers.Add(new PeltLayer(instance, color));
            }
        }

        // Source: SimOutfitResource.cs lines 94-96
        int unknown9Count = data[offset++];
        Unknown9 = new List<byte>(unknown9Count);
        for (int i = 0; i < unknown9Count; i++)
            Unknown9.Add(data[offset++]);

        // Source: SimOutfitResource.cs lines 98-99
        SliderReferences1 = ParseSliderReferenceList(data, ref offset);
        SliderReferences2 = ParseSliderReferenceList(data, ref offset);

        if (version >= VersionAgedModifiers)
        {
            AgedFaceModifiers = ParseSliderReferenceList(data, ref offset);
            AgedBodyModifiers = ParseSliderReferenceList(data, ref offset);
        }

        // Source: SimOutfitResource.cs lines 101-102
        Unknown10 = data.Slice(offset, 24).ToArray();
        offset += 24;
        Unknown11 = ParseUnknownBlockList(data, ref offset, version);

        // Source: SimOutfitResource.cs lines 104-109
        int byteListCount = data[offset++];
        UnknownByteList = new List<byte>(byteListCount);
        for (int i = 0; i < byteListCount; i++)
            UnknownByteList.Add(data[offset++]);

        // Source: SimOutfitResource.cs lines 111-112
        SliderReferences3 = ParseSliderReferenceList(data, ref offset);
        SliderReferences4 = ParseSliderReferenceList(data, ref offset);

        // Source: SimOutfitResource.cs lines 114-116
        Unknown12 = data.Slice(offset, 16).ToArray();
        offset += 16;
        if (version >= VersionAgedModifiers)
            GeneticParts = ParseGeneticParts(data, ref offset);
        else
            SliderReferences5 = ParseSliderReferenceList(data, ref offset);

        if (version >= VersionPronouns)
            GrowthParts = ParseGrowthParts(data, ref offset);

        int unknown13Size = Unknown13Size(version);
        Unknown13 = data.Slice(offset, unknown13Size).ToArray();
        offset += unknown13Size;

        // Source: SimOutfitResource.cs lines 117-121
        CaspReference = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]); offset += 8;
        int dataRefCount = data[offset++];
        DataReferenceList = new List<ulong>(dataRefCount);
        for (int i = 0; i < dataRefCount; i++)
        {
            DataReferenceList.Add(BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]));
            offset += 8;
        }

        // The newer layouts were verified to end exactly where the TGI list starts; anything else means the
        // data does not have the layout this version is believed to have, so refuse it instead of misreading it.
        if (version > LegacyMaxVersion && offset != tgiOffset)
            throw new ResourceFormatException(
                $"SimOutfit version 0x{version:X} data ends at 0x{offset:X}, but its TGI list starts at 0x{tgiOffset:X}.");
    }

    private static List<SliderReference> ParseSliderReferenceList(ReadOnlySpan<byte> data, ref int offset)
    {
        int count = data[offset++];
        var list = new List<SliderReference>(count);
        for (int i = 0; i < count; i++)
        {
            byte index = data[offset++];
            float value = BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
            offset += 4;
            list.Add(new SliderReference(index, value));
        }
        return list;
    }

    private static List<string> ParsePronouns(ReadOnlySpan<byte> data, ref int offset)
    {
        int count = ReadCount(data, ref offset, 4);
        var list = new List<string>(count);
        for (int i = 0; i < count; i++)
        {
            int length = ReadCount(data, ref offset, 1);
            if (length > MaxPronounLength)
                throw new ResourceFormatException($"SimOutfit pronoun length {length} exceeds {MaxPronounLength}.");
            try
            {
                list.Add(StrictUtf8.GetString(data.Slice(offset, length)));
            }
            catch (DecoderFallbackException ex)
            {
                throw new ResourceFormatException($"SimOutfit pronoun {i} is not valid UTF-8.", ex);
            }
            offset += length;
        }
        return list;
    }

    private static List<GeneticPartReference> ParseGeneticParts(ReadOnlySpan<byte> data, ref int offset)
    {
        int count = data[offset++];
        var list = new List<GeneticPartReference>(count);
        for (int i = 0; i < count; i++)
        {
            byte index = data[offset++];
            var bodyType = (BodyType)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]); offset += 4;
            ulong colorShift = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]); offset += 8;
            byte b1 = data[offset++];
            list.Add(new GeneticPartReference(index, bodyType, colorShift, b1));
        }
        return list;
    }

    private static List<OutfitUnknownReference2> ParseGrowthParts(ReadOnlySpan<byte> data, ref int offset)
    {
        int count = data[offset++];
        var list = new List<OutfitUnknownReference2>(count);
        for (int i = 0; i < count; i++)
        {
            byte index = data[offset++];
            var bodyType = (BodyType)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]); offset += 4;
            list.Add(new OutfitUnknownReference2(index, bodyType));
        }
        return list;
    }

    /// <summary>
    /// Reads an int32 element count and rejects one that cannot fit in the remaining data, so a misread count
    /// cannot trigger a multi-gigabyte list allocation (legacy reads it unchecked, SimOutfitResource.cs lines 66-123).
    /// </summary>
    /// <exception cref="ResourceFormatException">Negative count, or more elements than bytes remain for.</exception>
    internal static int ReadCount(ReadOnlySpan<byte> data, ref int offset, int minElementSize)
    {
        int count = BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
        offset += 4;
        if (count < 0 || count > (data.Length - offset) / minElementSize)
            throw new ResourceFormatException($"SimOutfit list count {count} exceeds the remaining {data.Length - offset} bytes.");
        return count;
    }

    private static List<OutfitUnknownBlock> ParseUnknownBlockList(ReadOnlySpan<byte> data, ref int offset, uint version)
    {
        int count = ReadCount(data, ref offset, OutfitUnknownBlock.MinSize);
        var list = new List<OutfitUnknownBlock>(count);
        for (int i = 0; i < count; i++)
        {
            var block = OutfitUnknownBlock.Parse(data, ref offset, version);
            list.Add(block);
        }
        return list;
    }

    // Same limits as the parser (strict UTF-8, at most MaxPronounLength bytes), so a pronoun that is written can be
    // read back.
    private void ValidatePronounsForWrite()
    {
        foreach (var pronoun in Pronouns)
        {
            int length;
            try
            {
                length = StrictUtf8.GetByteCount(pronoun);
            }
            catch (EncoderFallbackException ex)
            {
                throw new InvalidOperationException("SimOutfit pronoun is not valid Unicode text and cannot be written.", ex);
            }

            if (length > MaxPronounLength)
                throw new InvalidOperationException(
                    $"SimOutfit pronoun is {length} bytes in UTF-8; at most {MaxPronounLength} can be written.");
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version is not supported, or a list or blob does not fit the
    /// layout of <see cref="Version"/>.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        uint version = Version;
        if (!IsSupportedVersion(version))
            throw new InvalidOperationException($"SimOutfit version 0x{version:X} has no known layout and cannot be written.");
        // Planned difference from legacy: s4pi (SimOutfitResource.cs lines 129 and 461) writes any version with its one
        // layout, and TS4 MorphMaker writes no sim outfit (SIMO.cs lines 25-27). This writer refuses a version of the
        // legacy layout that no game file has, unless the resource was loaded with it, because TS4Tools does not write
        // a form that neither the game nor TS4 MorphMaker makes (DECISIONS.md D-0026).
        if (!IsGameVersion(version) && version != _loadedVersion)
            throw new InvalidOperationException(
                $"SimOutfit: Version is 0x{version:X}. The game has sim outfits of version 0x12, 0x14, 0x15 to 0x18, 0x1B, 0x1C, 0x20, 0x21, 0x25 and 0x26, and TS4 MorphMaker makes no sim outfit. Version 0x{version:X} is written only for a sim outfit that was loaded with it. Set Version to one of the versions of the game, for example 0x14 (the same layout).");
        if (version >= VersionPronouns)
            ValidatePronounsForWrite();
        int unknown13Size = Unknown13Size(version);
        if (Unknown13.Length != unknown13Size)
            throw new InvalidOperationException($"Unknown13 must be exactly {unknown13Size} bytes for SimOutfit version 0x{version:X}, got {Unknown13.Length}");

        int size = GetSerializedSize();
        var buffer = new byte[size];
        int offset = 0;

        // Write version
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), version);
        offset += 4;

        // Write tgiOffset placeholder (will be filled in later)
        int tgiOffsetPosition = offset;
        offset += 4;

        // Source: SimOutfitResource.cs lines 132-142
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown1); offset += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown2); offset += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown3); offset += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown4); offset += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown5); offset += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown6); offset += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown7); offset += 4;
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), Unknown8); offset += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)Age); offset += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)Gender); offset += 4;

        if (version >= VersionSpecies)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)Species); offset += 4;
        }
        if (version >= VersionU2)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)U2); offset += 4;
        }
        if (version >= VersionPronouns)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset), Pronouns.Count); offset += 4;
            foreach (var pronoun in Pronouns)
            {
                int length = StrictUtf8.GetBytes(pronoun, buffer.AsSpan(offset + 4));
                BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(offset), length);
                offset += 4 + length;
            }
        }

        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), SkinToneReference); offset += 8;

        if (version >= VersionColorShift)
        {
            BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), SkinToneValShift); offset += 4;
        }
        if (version >= VersionPeltLayers)
        {
            buffer[offset++] = CountByte(PeltLayers.Count, nameof(PeltLayers));
            foreach (var layer in PeltLayers)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), layer.LayerId); offset += 8;
                BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), layer.Color); offset += 4;
            }
        }

        // Unknown9
        buffer[offset++] = CountByte(Unknown9.Count, "Unknown9");
        foreach (var b in Unknown9)
            buffer[offset++] = b;

        // SliderReferences1, SliderReferences2
        WriteSliderReferenceList(buffer.AsSpan(), ref offset, SliderReferences1);
        WriteSliderReferenceList(buffer.AsSpan(), ref offset, SliderReferences2);

        if (version >= VersionAgedModifiers)
        {
            WriteSliderReferenceList(buffer.AsSpan(), ref offset, AgedFaceModifiers);
            WriteSliderReferenceList(buffer.AsSpan(), ref offset, AgedBodyModifiers);
        }

        // Unknown10
        WriteFixed(buffer.AsSpan(), ref offset, Unknown10, 24, "Unknown10");

        // Unknown11
        WriteUnknownBlockList(buffer.AsSpan(), ref offset, Unknown11, version);

        // UnknownByteList
        buffer[offset++] = CountByte(UnknownByteList.Count, "UnknownByteList");
        foreach (var b in UnknownByteList)
            buffer[offset++] = b;

        // SliderReferences3, SliderReferences4
        WriteSliderReferenceList(buffer.AsSpan(), ref offset, SliderReferences3);
        WriteSliderReferenceList(buffer.AsSpan(), ref offset, SliderReferences4);

        // Unknown12
        WriteFixed(buffer.AsSpan(), ref offset, Unknown12, 16, "Unknown12");

        // SliderReferences5 (genetic parts from 0x25)
        if (version >= VersionAgedModifiers)
        {
            buffer[offset++] = CountByte(GeneticParts.Count, nameof(GeneticParts));
            foreach (var part in GeneticParts)
            {
                buffer[offset++] = part.TgiIndex;
                BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)part.BodyType); offset += 4;
                BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), part.ColorShiftMask); offset += 8;
                buffer[offset++] = part.B1;
            }
        }
        else
        {
            WriteSliderReferenceList(buffer.AsSpan(), ref offset, SliderReferences5);
        }

        if (version >= VersionPronouns)
        {
            buffer[offset++] = CountByte(GrowthParts.Count, nameof(GrowthParts));
            foreach (var part in GrowthParts)
            {
                buffer[offset++] = part.TgiIndex;
                BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), (uint)part.BodyType); offset += 4;
            }
        }

        // Unknown13
        WriteFixed(buffer.AsSpan(), ref offset, Unknown13, unknown13Size, "Unknown13");

        // CaspReference and DataReferenceList
        BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), CaspReference); offset += 8;
        buffer[offset++] = CountByte(DataReferenceList.Count, "DataReferenceList");
        foreach (var dataRef in DataReferenceList)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), dataRef);
            offset += 8;
        }

        // Write tgiOffset (offset - 8 as per legacy: line 166)
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(tgiOffsetPosition), (uint)(offset - 8));

        // Write TGI list at end (IGT order: Instance, Group, Type)
        // Source: SimOutfitResource.cs lines 168-174
        buffer[offset++] = CountByte(TgiList.Count, "TgiList");
        foreach (var tgi in TgiList)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer.AsSpan(offset), tgi.Instance);
            offset += 8;
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), tgi.Group);
            offset += 4;
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), tgi.Type);
            offset += 4;
        }

        return buffer;
    }

    /// <summary>
    /// Returns a list count for a one-byte count field. Writing a truncated count would make the output misparse,
    /// so larger lists are refused (as CasPartResource does for its byte-counted lists).
    /// </summary>
    private static byte CountByte(int count, string what) => count <= byte.MaxValue
        ? (byte)count
        : throw new InvalidOperationException($"{what} has {count} entries; the format allows at most 255");

    /// <summary>
    /// Writes a fixed-length field. A value of the wrong length would shift or overwrite the following fields.
    /// </summary>
    private static void WriteFixed(Span<byte> buffer, ref int offset, byte[] value, int length, string what)
    {
        if (value.Length != length)
            throw new InvalidOperationException($"{what} must be exactly {length} bytes, got {value.Length}");
        value.CopyTo(buffer[offset..]);
        offset += length;
    }

    private static void WriteSliderReferenceList(Span<byte> buffer, ref int offset, List<SliderReference> list)
    {
        buffer[offset++] = CountByte(list.Count, "slider reference list");
        foreach (var slider in list)
        {
            buffer[offset++] = slider.Index;
            BinaryPrimitives.WriteSingleLittleEndian(buffer[offset..], slider.Value);
            offset += 4;
        }
    }

    private static void WriteUnknownBlockList(Span<byte> buffer, ref int offset, List<OutfitUnknownBlock> list, uint version)
    {
        BinaryPrimitives.WriteInt32LittleEndian(buffer[offset..], list.Count);
        offset += 4;
        foreach (var block in list)
        {
            block.WriteTo(buffer, ref offset, version);
        }
    }

    private int GetSerializedSize()
    {
        uint version = Version;
        int size = 4 + 4; // version + tgiOffset
        size += 4 * 8; // Unknown1-8
        size += 4 + 4 + 8; // Age + Gender + SkinToneReference
        if (version >= VersionSpecies) size += 4;
        if (version >= VersionU2) size += 4;
        if (version >= VersionPronouns)
        {
            size += 4;
            foreach (var pronoun in Pronouns)
                size += 4 + StrictUtf8.GetByteCount(pronoun);
        }
        if (version >= VersionColorShift) size += 4; // SkinToneValShift
        if (version >= VersionPeltLayers) size += 1 + (PeltLayers.Count * PeltLayer.SerializedSize);
        size += 1 + Unknown9.Count; // Unknown9
        size += GetSliderListSize(SliderReferences1);
        size += GetSliderListSize(SliderReferences2);
        if (version >= VersionAgedModifiers)
        {
            size += GetSliderListSize(AgedFaceModifiers);
            size += GetSliderListSize(AgedBodyModifiers);
        }
        size += 24; // Unknown10
        size += GetUnknownBlockListSize(Unknown11, version);
        size += 1 + UnknownByteList.Count;
        size += GetSliderListSize(SliderReferences3);
        size += GetSliderListSize(SliderReferences4);
        size += 16; // Unknown12
        size += version >= VersionAgedModifiers
            ? 1 + (GeneticParts.Count * GeneticPartReference.SerializedSize)
            : GetSliderListSize(SliderReferences5);
        if (version >= VersionPronouns) size += 1 + (GrowthParts.Count * OutfitUnknownReference2.SerializedSize);
        size += Unknown13Size(version); // Unknown13
        size += 8 + 1 + (DataReferenceList.Count * 8); // CaspReference + count + refs
        size += 1 + (TgiList.Count * 16); // TGI list (count + entries)
        return size;
    }

    private static int GetSliderListSize(List<SliderReference> list)
    {
        return 1 + (list.Count * 5); // count byte + (index byte + float value per entry)
    }

    private static int GetUnknownBlockListSize(List<OutfitUnknownBlock> list, uint version)
    {
        int size = 4; // count
        foreach (var block in list)
        {
            size += block.GetSerializedSize(version);
        }
        return size;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Planned difference from legacy: s4pi gives a new resource the version 0 (SimOutfitResource.cs lines 32 and 63),
    /// and TS4Tools 0.7.0 gave it 1. No game file has either version, and the writer refuses both for a resource that
    /// was not loaded with them (DECISIONS.md D-0026), so a new resource has 0x14: the newest version of the same
    /// legacy layout, which the game has.
    /// </remarks>
    protected override void InitializeDefaults()
    {
        Version = LegacyMaxVersion;
        _loadedVersion = null;
        Unknown10 = new byte[24];
        Unknown12 = new byte[16];
        Unknown13 = new byte[9];
    }
}

/// <summary>
/// A slider reference with TGI index and value.
/// Source: SimOutfitResource.cs lines 182-219
/// </summary>
public readonly record struct SliderReference(byte Index, float Value)
{
    /// <summary>
    /// Serialized size: 1 (index) + 4 (value) = 5 bytes.
    /// </summary>
    public const int SerializedSize = 5;
}

/// <summary>
/// A pelt layer (game <c>PeltLayerData</c> in the protocolbuffers/Outfits_pb2 module: <c>layer_id</c>, <c>color</c>; S4S
/// "PeltLayers"), version 0x18+. No legacy code; the 12-byte layout (uint64 then uint32) was
/// verified against the installed game (versions 0x18-0x26). The first field is the instance ID of a pelt layer
/// resource (the game's <c>layer_id</c>), the second ARGB colours with an 0xFF alpha byte. This <see cref="LayerId"/> is
/// not <see cref="OutfitUnknownReference2.LayerId"/>: that one is the <c>layer_id</c> of a <c>PartData</c> (a uint32
/// that the outfit stores in one byte), not the instance of a pelt layer resource.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SimOutfitResource.cs lines 66-123 (baseline layout)
/// </summary>
public readonly record struct PeltLayer(ulong LayerId, uint Color)
{
    /// <summary>Serialized size: 8 (layer ID) + 4 (colour) = 12 bytes.</summary>
    public const int SerializedSize = 12;
}

/// <summary>
/// A genetic part (game <c>PartData</c> in the protocolbuffers/Outfits_pb2 module; S4S "GeneticData.Parts"), version
/// 0x25+: TGI index, body type, colour-shift mask and an unknown byte (S4S "B1"). Before 0x25 these entries are 5 bytes and are read into
/// <see cref="SimOutfitResource.SliderReferences5"/>. No legacy code; verified against the installed game
/// (versions 0x25 and 0x26).
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SimOutfitResource.cs lines 114-116 (baseline list)
/// </summary>
public readonly record struct GeneticPartReference(byte TgiIndex, BodyType BodyType, ulong ColorShiftMask, byte B1)
{
    /// <summary>Serialized size: 1 + 4 + 8 + 1 = 14 bytes.</summary>
    public const int SerializedSize = 14;
}

/// <summary>
/// Unknown reference with index and value: an outfit part (game <c>PartData</c> in the protocolbuffers/Outfits_pb2
/// module; S4S "PartDataList": TGI index of the part key and <c>body_type</c>, here <see cref="BodyType"/>). From version 0x1C a part also has <see cref="ColorShift"/>, from 0x21 <see cref="ObjectId"/> and from 0x25
/// <see cref="LayerId"/>; these are not serialized for older versions. <see cref="LayerId"/> is the game's
/// <c>PartData.layer_id</c> (field 5, a uint32, default 0), stored here in one byte. It is not
/// <see cref="PeltLayer.LayerId"/>, which is the instance of a pelt layer resource.
/// Source: SimOutfitResource.cs lines 283-320 (newer fields derived from S4S field names and verified against the
/// installed game, see <see cref="SimOutfitResource"/>)
/// </summary>
public readonly record struct OutfitUnknownReference2(byte TgiIndex, BodyType BodyType, ulong ColorShift = 0, ulong ObjectId = 0, byte LayerId = 0)
{
    /// <summary>
    /// Serialized size of the legacy layout: 1 (index) + 4 (value) = 5 bytes.
    /// </summary>
    public const int SerializedSize = 5;

    /// <summary>Serialized size of an outfit part for a version.</summary>
    public static int SerializedSizeFor(uint version) =>
        SerializedSize
        + (version >= SimOutfitResource.VersionColorShift ? 8 : 0)
        + (version >= SimOutfitResource.VersionObjectId ? 8 : 0)
        + (version >= SimOutfitResource.VersionAgedModifiers ? 1 : 0);
}

/// <summary>
/// Unknown reference block containing a data blob and list of unknown reference 2: an outfit (S4S "Outfits").
/// The legacy 17-byte blob is the outfit ID, the outfit flags and the match-hair-style byte; they are held in
/// typed properties and <see cref="UnknownBlob"/> composes them. Version 0x17 adds <see cref="OutfitFlagsHigh"/>
/// after the flags; version 0x26 replaces both flag words with the counted <see cref="OutfitFlagsArray"/>.
/// Source: SimOutfitResource.cs lines 247-281 (newer fields derived from S4S field names and verified against the
/// installed game, see <see cref="SimOutfitResource"/>)
/// </summary>
public sealed class OutfitUnknownReference
{
    /// <summary>Smallest serialized size of the legacy layout: 17-byte blob + int32 count.</summary>
    internal const int MinSize = 21;

    /// <summary>Smallest serialized size of any version (0x26: ID + list count + byte + part count).</summary>
    internal const int MinSizeAnyVersion = 17;

    /// <summary>Outfit ID (S4S "OutfitID"; bytes 0-7 of the legacy blob).</summary>
    public ulong OutfitId { get; set; }

    /// <summary>Outfit flags (S4S "OutfitFlags"; bytes 8-15 of the legacy blob). Not serialized from version 0x26.</summary>
    public ulong OutfitFlags { get; set; }

    /// <summary>
    /// Second outfit flags word (game <c>OutfitData.outfit_flags_high</c> in the protocolbuffers/Outfits_pb2 module; S4S
    /// "OutfitFlags2"). Serialized for versions 0x17-0x25.
    /// </summary>
    public ulong OutfitFlagsHigh { get; set; }

    /// <summary>
    /// Outfit flag words (game <c>OutfitData.outfitflags_array</c> in the protocolbuffers/Outfits_pb2 module; S4S
    /// "OutfitFlagsList"; uint32 count then uint64 each, three in game data). Serialized
    /// from version 0x26 in place of <see cref="OutfitFlags"/> and <see cref="OutfitFlagsHigh"/>.
    /// </summary>
    public List<ulong> OutfitFlagsArray { get; set; } = [];

    /// <summary>Match-hair-style byte (S4S "MatchHairStyle"; byte 16 of the legacy blob).</summary>
    public byte MatchHairStyle { get; set; }

    /// <summary>
    /// Unknown data blob (17 bytes): the legacy view of <see cref="OutfitId"/>, <see cref="OutfitFlags"/> and
    /// <see cref="MatchHairStyle"/>. Getting it returns a new array; setting it updates those properties.
    /// </summary>
    /// <exception cref="ArgumentException">The value set is not 17 bytes long.</exception>
    public byte[] UnknownBlob
    {
        get
        {
            var blob = new byte[17];
            BinaryPrimitives.WriteUInt64LittleEndian(blob, OutfitId);
            BinaryPrimitives.WriteUInt64LittleEndian(blob.AsSpan(8), OutfitFlags);
            blob[16] = MatchHairStyle;
            return blob;
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Length != 17)
                throw new ArgumentException("The outfit blob must be 17 bytes.", nameof(value));
            OutfitId = BinaryPrimitives.ReadUInt64LittleEndian(value);
            OutfitFlags = BinaryPrimitives.ReadUInt64LittleEndian(value.AsSpan(8));
            MatchHairStyle = value[16];
        }
    }

    /// <summary>
    /// List of unknown reference 2.
    /// </summary>
    public List<OutfitUnknownReference2> UnknownReference2List { get; set; } = [];

    /// <summary>
    /// Parses from binary data with the legacy layout.
    /// </summary>
    public static OutfitUnknownReference Parse(ReadOnlySpan<byte> data, ref int offset) =>
        Parse(data, ref offset, SimOutfitResource.LegacyMaxVersion);

    /// <summary>
    /// Parses from binary data with the layout of <paramref name="version"/>.
    /// </summary>
    public static OutfitUnknownReference Parse(ReadOnlySpan<byte> data, ref int offset, uint version)
    {
        var result = new OutfitUnknownReference();

        // Source: SimOutfitResource.cs lines 255-260 (17-byte blob; split into its fields here)
        result.OutfitId = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
        offset += 8;
        if (version >= SimOutfitResource.VersionOutfitFlagsArray)
        {
            int flagCount = SimOutfitResource.ReadCount(data, ref offset, 8);
            result.OutfitFlagsArray = new List<ulong>(flagCount);
            for (int i = 0; i < flagCount; i++)
            {
                result.OutfitFlagsArray.Add(BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]));
                offset += 8;
            }
        }
        else
        {
            result.OutfitFlags = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
            offset += 8;
            if (version >= SimOutfitResource.VersionOutfitFlagsHigh)
            {
                result.OutfitFlagsHigh = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
                offset += 8;
            }
        }
        result.MatchHairStyle = data[offset++];

        int partSize = OutfitUnknownReference2.SerializedSizeFor(version);
        int count = SimOutfitResource.ReadCount(data, ref offset, partSize);

        result.UnknownReference2List = new List<OutfitUnknownReference2>(count);
        for (int i = 0; i < count; i++)
        {
            byte index = data[offset++];
            var bodyType = (BodyType)BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
            offset += 4;
            ulong colorShift = 0, objectId = 0;
            byte layerId = 0;
            if (version >= SimOutfitResource.VersionColorShift)
            {
                colorShift = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
                offset += 8;
            }
            if (version >= SimOutfitResource.VersionObjectId)
            {
                objectId = BinaryPrimitives.ReadUInt64LittleEndian(data[offset..]);
                offset += 8;
            }
            if (version >= SimOutfitResource.VersionAgedModifiers)
                layerId = data[offset++];
            result.UnknownReference2List.Add(new OutfitUnknownReference2(index, bodyType, colorShift, objectId, layerId));
        }

        return result;
    }

    /// <summary>
    /// Writes to buffer with the legacy layout.
    /// </summary>
    public void WriteTo(Span<byte> buffer, ref int offset) => WriteTo(buffer, ref offset, SimOutfitResource.LegacyMaxVersion);

    /// <summary>
    /// Writes to buffer with the layout of <paramref name="version"/>.
    /// </summary>
    public void WriteTo(Span<byte> buffer, ref int offset, uint version)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], OutfitId);
        offset += 8;
        if (version >= SimOutfitResource.VersionOutfitFlagsArray)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer[offset..], OutfitFlagsArray.Count);
            offset += 4;
            foreach (var flags in OutfitFlagsArray)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], flags);
                offset += 8;
            }
        }
        else
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], OutfitFlags);
            offset += 8;
            if (version >= SimOutfitResource.VersionOutfitFlagsHigh)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], OutfitFlagsHigh);
                offset += 8;
            }
        }
        buffer[offset++] = MatchHairStyle;

        BinaryPrimitives.WriteInt32LittleEndian(buffer[offset..], UnknownReference2List.Count);
        offset += 4;

        foreach (var ref2 in UnknownReference2List)
        {
            buffer[offset++] = ref2.TgiIndex;
            BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], (uint)ref2.BodyType);
            offset += 4;
            if (version >= SimOutfitResource.VersionColorShift)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], ref2.ColorShift);
                offset += 8;
            }
            if (version >= SimOutfitResource.VersionObjectId)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(buffer[offset..], ref2.ObjectId);
                offset += 8;
            }
            if (version >= SimOutfitResource.VersionAgedModifiers)
                buffer[offset++] = ref2.LayerId;
        }
    }

    /// <summary>
    /// Gets serialized size with the legacy layout.
    /// </summary>
    public int GetSerializedSize() => GetSerializedSize(SimOutfitResource.LegacyMaxVersion);

    /// <summary>
    /// Gets serialized size with the layout of <paramref name="version"/>.
    /// </summary>
    public int GetSerializedSize(uint version)
    {
        int header = version >= SimOutfitResource.VersionOutfitFlagsArray
            ? 8 + 4 + (OutfitFlagsArray.Count * 8)
            : version >= SimOutfitResource.VersionOutfitFlagsHigh ? 24 : 16;
        return header + 1 + 4 + (UnknownReference2List.Count * OutfitUnknownReference2.SerializedSizeFor(version));
    }
}

/// <summary>
/// Unknown block containing block index, value, and reference list: an outfit category (S4S "Outfits":
/// Category, U and the outfits).
/// Source: SimOutfitResource.cs lines 322-370
/// </summary>
public sealed class OutfitUnknownBlock
{
    /// <summary>Smallest serialized size: index byte + uint32 + int32 count.</summary>
    internal const int MinSize = 9;

    /// <summary>
    /// Block index (TGI index).
    /// </summary>
    public byte BlockIndex { get; set; }

    /// <summary>
    /// Unknown value.
    /// </summary>
    public uint Unknown1 { get; set; }

    /// <summary>
    /// List of unknown references.
    /// </summary>
    public List<OutfitUnknownReference> UnknownReferenceList { get; set; } = [];

    /// <summary>
    /// Parses from binary data with the legacy layout.
    /// Source: SimOutfitResource.cs lines 333-339
    /// </summary>
    public static OutfitUnknownBlock Parse(ReadOnlySpan<byte> data, ref int offset) =>
        Parse(data, ref offset, SimOutfitResource.LegacyMaxVersion);

    /// <summary>
    /// Parses from binary data with the layout of <paramref name="version"/>.
    /// Source: SimOutfitResource.cs lines 333-339
    /// </summary>
    public static OutfitUnknownBlock Parse(ReadOnlySpan<byte> data, ref int offset, uint version)
    {
        var block = new OutfitUnknownBlock();
        block.BlockIndex = data[offset++];
        block.Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;

        int minReferenceSize = version > SimOutfitResource.LegacyMaxVersion
            ? OutfitUnknownReference.MinSizeAnyVersion
            : OutfitUnknownReference.MinSize;
        int count = SimOutfitResource.ReadCount(data, ref offset, minReferenceSize);

        block.UnknownReferenceList = new List<OutfitUnknownReference>(count);
        for (int i = 0; i < count; i++)
        {
            var reference = OutfitUnknownReference.Parse(data, ref offset, version);
            block.UnknownReferenceList.Add(reference);
        }

        return block;
    }

    /// <summary>
    /// Writes to buffer with the legacy layout.
    /// Source: SimOutfitResource.cs lines 341-347
    /// </summary>
    public void WriteTo(Span<byte> buffer, ref int offset) => WriteTo(buffer, ref offset, SimOutfitResource.LegacyMaxVersion);

    /// <summary>
    /// Writes to buffer with the layout of <paramref name="version"/>.
    /// Source: SimOutfitResource.cs lines 341-347
    /// </summary>
    public void WriteTo(Span<byte> buffer, ref int offset, uint version)
    {
        buffer[offset++] = BlockIndex;
        BinaryPrimitives.WriteUInt32LittleEndian(buffer[offset..], Unknown1);
        offset += 4;

        BinaryPrimitives.WriteInt32LittleEndian(buffer[offset..], UnknownReferenceList.Count);
        offset += 4;

        foreach (var reference in UnknownReferenceList)
        {
            reference.WriteTo(buffer, ref offset, version);
        }
    }

    /// <summary>
    /// Gets serialized size with the legacy layout.
    /// </summary>
    public int GetSerializedSize() => GetSerializedSize(SimOutfitResource.LegacyMaxVersion);

    /// <summary>
    /// Gets serialized size with the layout of <paramref name="version"/>.
    /// </summary>
    public int GetSerializedSize(uint version)
    {
        int size = 1 + 4 + 4; // BlockIndex + Unknown1 + count
        foreach (var reference in UnknownReferenceList)
        {
            size += reference.GetSerializedSize(version);
        }
        return size;
    }
}
