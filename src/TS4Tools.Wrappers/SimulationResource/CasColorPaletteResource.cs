using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>One entry of <see cref="CasColorPaletteResource.Colors"/>: two colors, each read as a uint32 (0xAARRGGBB).</summary>
/// <param name="Color1">Sims4Studio's <c>Color1</c>; stored as the bytes B, G, R, A.</param>
/// <param name="Color2">Sims4Studio's <c>Color2</c>; stored as the bytes B, G, R, A.</param>
public readonly record struct CasColorPair(uint Color1, uint Color2)
{
    /// <summary>Both colors as <c>#AARRGGBB</c>, the form Sims4Studio shows.</summary>
    public override string ToString() => $"#{Color1:X8} #{Color2:X8}";
}

/// <summary>One entry of <see cref="CasColorPaletteResource.Tags"/>.</summary>
/// <param name="Category">Sims4Studio's <c>CategoryNumber</c>.</param>
/// <param name="Value">Sims4Studio's <c>TagValueNumber</c>.</param>
public readonly record struct CasColorPaletteTag(ushort Category, uint Value)
{
    /// <summary>Category and value in hex.</summary>
    public override string ToString() => $"0x{Category:X4}: 0x{Value:X8}";
}

/// <summary>
/// CAS color palette (Sims4Studio <c>CASColorPaletteResource</c>): a counted list of color pairs and a tag list.
/// Type ID: 0xA7815676
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either).</para>
/// <para>The layout was verified against every resource of this type in the game install (16 resources, 8 distinct
/// contents). All are version 3 with 36 color pairs; 5 contents have no tag (305 bytes) and 3 have one (311 bytes):</para>
/// <code>
/// uint32 version (3), uint32 unknown1, uint8 unknown2,
/// uint32 colorCount, then colorCount times: uint32 color1, uint32 color2,
/// uint32 tagCount,   then tagCount times:   uint16 category, uint32 value
/// </code>
/// <para>The names come from Sims4Studio JSON exports of <c>A7815676:00000000:0000000000025004</c> and
/// <c>A7815676:00000000:000000000006F734</c>. The colors and the tag (category 0x6D, value 0x51E) of both exports match
/// the bytes. Sims4Studio shows a color as <c>#AARRGGBB</c>, which is the stored uint32. Sims4Studio labels the two
/// header values only <c>U1</c> and <c>B1</c>, so they have neutral names here: <see cref="Unknown1"/> is "U1" (2, 8,
/// 20, 32 or 64 in game data) and <see cref="Unknown2"/> is "B1" (always 1).</para>
/// <para>In every game resource the second half of the color data repeats most of the first half. The data can also be
/// read as two lists of colorCount colors; the wrapper follows the Sims4Studio grouping in pairs.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
public sealed class CasColorPaletteResource : TypedResource
{
    /// <summary>Type ID for CAS color palettes.</summary>
    public const uint TypeId = 0xA7815676;

    /// <summary>The only version found in game data.</summary>
    public const uint SupportedVersion = 3;

    private const int PairSize = 8;
    private const int TagSize = 6;

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (3); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio "U1": second header value (2, 8, 20, 32 or 64 in game data; meaning not established).</summary>
    public uint Unknown1 { get; private set; }

    /// <summary>Sims4Studio "B1": header byte (1 in all game data; meaning not established).</summary>
    public byte Unknown2 { get; private set; }

    /// <summary>The color pairs (Sims4Studio's <c>Colors</c>), in file order; 36 in all game data.</summary>
    public IReadOnlyList<CasColorPair> Colors { get; private set; } = [];

    /// <summary>The tags (Sims4Studio's <c>Tags</c>), in file order.</summary>
    public IReadOnlyList<CasColorPaletteTag> Tags { get; private set; } = [];

    /// <inheritdoc/>
    public CasColorPaletteResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new SimulationDataReader(data, "CAS color palette");
        uint version = reader.ReadUInt32();
        if (version != SupportedVersion)
            throw new UnsupportedResourceVersionException("CAS color palette", version, SupportedVersion);

        uint unknown1 = reader.ReadUInt32();
        byte unknown2 = reader.ReadByte();

        int colorCount = reader.CheckCount(reader.ReadUInt32(), PairSize, "color pairs");
        var colors = new CasColorPair[colorCount];
        for (int i = 0; i < colorCount; i++)
            colors[i] = new CasColorPair(reader.ReadUInt32(), reader.ReadUInt32());

        int tagCount = reader.CheckCount(reader.ReadUInt32(), TagSize, "tags");
        var tags = new CasColorPaletteTag[tagCount];
        for (int i = 0; i < tagCount; i++)
            tags[i] = new CasColorPaletteTag(reader.ReadUInt16(), reader.ReadUInt32());
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Colors = colors;
        Tags = tags;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
