using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>One entry of <see cref="HotspotControlResource.Sliders"/>: four sim modifiers and their settings.</summary>
/// <remarks>
/// The name "slider" is inferred: the entry is a group of four sim modifier ids with two floats, which fits the
/// controls that dragging a hotspot moves. It is not confirmed by a tool or an export.
/// </remarks>
/// <param name="Unknown1">
/// First byte (1 to 63 in game data; meaning not established). The common values 7, 24, 32 and 63 suggest bit flags,
/// perhaps of camera views.
/// </param>
/// <param name="Unknown2">Second byte (0 or 1 in game data; meaning not established).</param>
/// <param name="Unknown3">First float (1 in most game data; meaning not established).</param>
/// <param name="Unknown4">Second float (1 in most game data; meaning not established).</param>
/// <param name="Modifier1">Instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="Modifier2">Instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="Modifier3">Instance id of a sim modifier (0xC5F6763E), or 0.</param>
/// <param name="Modifier4">Instance id of a sim modifier (0xC5F6763E), or 0.</param>
public readonly record struct HotspotSlider(
    byte Unknown1,
    byte Unknown2,
    float Unknown3,
    float Unknown4,
    ulong Modifier1,
    ulong Modifier2,
    ulong Modifier3,
    ulong Modifier4)
{
    /// <summary>Serialized size in bytes.</summary>
    public const int Size = 42;
}

/// <summary>
/// Hotspot control: one clickable area of a sim in Create a Sim, with the sim modifiers that dragging it applies.
/// Type ID: 0x8B18FF6E
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 163 lists it only as <c>UNKN .bnry</c>. Community tools call it a hotspot control; the content
/// agrees: it names an image (0x00B2D882) and lists sim modifier (0xC5F6763E) instance ids in groups of four.</para>
/// <para>The layout was verified against every resource of this type in the game install (2,226 resources, 839
/// distinct contents, none empty). Three versions exist:</para>
/// <code>
/// uint32 version (11, 14 or 15), uint32 ageGender,
/// version 14 and 15: uint32 unknown1,
/// version 15 only:   uint32 unknown2,
/// uint8 unknown3, uint8 unknown4, uint8 unknown5, uint32 region,
/// version 14 and 15: uint32 unknown6, uint8 unknown7,
/// uint64 texture, uint32 unknown8,
/// uint8 sliderCount, sliderCount times: uint8, uint8, float, float, uint64 modifier x 4 (42 bytes)
/// </code>
/// <para>Confirmed from game data: the age and gender flags and the instance ids (every non-zero texture is the
/// instance of a 0x00B2D882 image and every non-zero modifier the instance of a sim modifier). The position of the
/// fields that versions 14 and 15 add comes from resources that exist in two versions with otherwise equal values.
/// <see cref="Region"/> is inferred: its values (0 to 31) match the face and body regions of the game, like
/// <see cref="CasPresetResource.Region"/>. All other values have neutral names. <see cref="Unknown4"/> is a multiple of
/// 10 from 10 to 250, perhaps the shade of the area in the texture.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class HotspotControlResource : TypedResource
{
    /// <summary>Type ID for hotspot controls.</summary>
    public const uint TypeId = 0x8B18FF6E;

    /// <summary>The oldest version found in game data.</summary>
    public const uint Version11 = 11;

    /// <summary>The middle version found in game data.</summary>
    public const uint Version14 = 14;

    /// <summary>The newest version found in game data.</summary>
    public const uint Version15 = 15;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version15;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version11, Version14, Version15];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (11, 14 or 15); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>The ages and genders the hotspot is for.</summary>
    public AgeGenderFlags AgeGender { get; private set; }

    /// <summary>Version 14 and 15: 1 to 6 in game data (meaning not established); null in version 11.</summary>
    public uint? Unknown1 { get; private set; }

    /// <summary>Version 15 only: 0 or 32 in game data (meaning not established); null in versions 11 and 14.</summary>
    public uint? Unknown2 { get; private set; }

    /// <summary>0, 1 or 2 in game data (meaning not established).</summary>
    public byte Unknown3 { get; private set; }

    /// <summary>A multiple of 10 from 10 to 250 in game data (meaning not established, see remarks).</summary>
    public byte Unknown4 { get; private set; }

    /// <summary>0 to 5 in game data (meaning not established).</summary>
    public byte Unknown5 { get; private set; }

    /// <summary>The face or body region of the hotspot (inferred, see remarks).</summary>
    public uint Region { get; private set; }

    /// <summary>Version 14 and 15: 0 to 6 in game data (meaning not established); null in version 11.</summary>
    public uint? Unknown6 { get; private set; }

    /// <summary>Version 14 and 15: 0, 1 or 2 in game data (meaning not established); null in version 11.</summary>
    public byte? Unknown7 { get; private set; }

    /// <summary>Instance id of an image (0x00B2D882), or 0.</summary>
    public ulong TextureInstance { get; private set; }

    /// <summary>0 to 30 in game data (meaning not established).</summary>
    public uint Unknown8 { get; private set; }

    /// <summary>The sliders, in file order (0 to 4 in game data).</summary>
    /// <remarks>
    /// The name "slider" is inferred (a group of four sim modifiers with two floats). The type name "hotspot control"
    /// comes from community tools, not from the game.
    /// </remarks>
    public IReadOnlyList<HotspotSlider> Sliders { get; private set; } = [];

    /// <inheritdoc/>
    public HotspotControlResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Hotspot control");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Hotspot control", version, MaxSupportedVersion);

        var ageGender = (AgeGenderFlags)reader.ReadUInt32();
        uint? unknown1 = version >= Version14 ? reader.ReadUInt32() : null;
        uint? unknown2 = version >= Version15 ? reader.ReadUInt32() : null;
        byte unknown3 = reader.ReadByte();
        byte unknown4 = reader.ReadByte();
        byte unknown5 = reader.ReadByte();
        uint region = reader.ReadUInt32();
        uint? unknown6 = null;
        byte? unknown7 = null;
        if (version >= Version14)
        {
            unknown6 = reader.ReadUInt32();
            unknown7 = reader.ReadByte();
        }
        ulong texture = reader.ReadUInt64();
        uint unknown8 = reader.ReadUInt32();

        int sliderCount = reader.CheckCount(reader.ReadByte(), HotspotSlider.Size, "sliders");
        var sliders = new HotspotSlider[sliderCount];
        for (int i = 0; i < sliderCount; i++)
        {
            sliders[i] = new HotspotSlider(
                reader.ReadByte(),
                reader.ReadByte(),
                reader.ReadSingle(),
                reader.ReadSingle(),
                reader.ReadUInt64(),
                reader.ReadUInt64(),
                reader.ReadUInt64(),
                reader.ReadUInt64());
        }
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        AgeGender = ageGender;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        Unknown5 = unknown5;
        Region = region;
        Unknown6 = unknown6;
        Unknown7 = unknown7;
        TextureInstance = texture;
        Unknown8 = unknown8;
        Sliders = sliders;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
