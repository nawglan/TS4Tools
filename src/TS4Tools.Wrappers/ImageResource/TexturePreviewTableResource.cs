// Source: legacy s4pi has no wrapper for type 0xC71CA490. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 217 ("0xC71CA490  UNKN   .bnry"). The layout
// comes from a survey of every resource of the type in the game install (167 resources, 300,501 records, 0
// exceptions). The format codes match the texture headers of legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/
// DDS.cs lines 30-35 (FourCC DST1/DST3/DST5 and DXT1/DXT3/DXT5), and the blobs hold the blocks that
// DSTResource.cs lines 197-270 (Unshuffle) restores: standard BC1/BC2/BC3 blocks, not DST-shuffled.

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Texture preview table: one per pack, with one record per DDS/DST texture (0x00B2D882) of the pack. Each record
/// gives the texture's size, mip count and pixel format, and points to a copy of its first mip level whose larger side
/// is 16 pixels or less. The game probably shows it while the full texture streams in (inferred).
/// Type ID: 0xC71CA490
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type. It only names it in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 217 ("0xC71CA490  UNKN   .bnry"). The layout
/// comes from a survey of every resource of the type in the game install: 167 resources (key
/// <c>C71CA490:00000000:905BE3F9F06EDEAD</c> in each ClientFullBuild0 and ClientDeltaBuild0 package), 8 to 4,636,312
/// bytes, up to 41,336 records, 0 exceptions. The format codes and block sizes are those of the DST/DXT textures of
/// legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/DDS.cs lines 30-35; the BC blocks are stored unshuffled,
/// as DSTResource.cs lines 197-270 restores them. The previews were compared with the mip data of 6 textures.</para>
/// <code>
/// uint32 version (1), uint32 count
/// count records of 24 bytes: uint64 instance, uint32 blobOffset (from byte 8), uint16 width, uint16 height,
///                            uint8 mipCount, uint8 format, uint8 mipIndex, uint8 levelCount, uint32 reserved (0)
/// blob area: the previews, from byte 8 + 24 * count up to the end
/// </code>
/// <para>The preview size comes from the width, height and format (see <see cref="TexturePreviewFormat"/>), never from
/// the mip index. Records can share a preview, and one stale record in the game (GP12) has a preview that runs into
/// the next one, so the wrapper checks only that each preview lies in the blob area; it does not require the previews
/// to fill the area without gaps or overlaps. A format code that is not in game data makes the preview size unknown
/// and is refused. Versions other than 1 are refused. The original bytes are kept and written back unchanged. A
/// resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class TexturePreviewTableResource : TypedResource
{
    /// <summary>Type ID for texture preview tables.</summary>
    public const uint TypeId = 0xC71CA490;

    /// <summary>The highest (and only) version found in game data.</summary>
    public const uint MaxSupportedVersion = 1;

    /// <summary>The versions the wrapper reads: 1, the only one in game data.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [MaxSupportedVersion];

    /// <summary>The size of the header (version and count) in bytes; blob offsets count from here.</summary>
    public const int HeaderSize = 8;

    private const string Name = "Texture preview table";

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (1); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>The records in file order (not sorted by instance).</summary>
    public IReadOnlyList<TexturePreview> Previews { get; private set; } = [];

    /// <inheritdoc/>
    public TexturePreviewTableResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"{Name}: {data.Length} bytes are less than the {HeaderSize} header bytes");
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        if (count > (uint)((data.Length - HeaderSize) / TexturePreview.SerializedSize))
            throw new ResourceFormatException(
                $"{Name}: {count} records are declared, but only {data.Length - HeaderSize} bytes follow the header");

        var raw = data.ToArray();
        int n = (int)count;
        // Blobs start after the record table and end at the resource end (offsets are relative to HeaderSize).
        long blobAreaStart = (long)n * TexturePreview.SerializedSize;
        long blobAreaEnd = raw.Length - HeaderSize;
        var previews = new TexturePreview[n];
        for (int i = 0; i < n; i++)
        {
            var rec = raw.AsSpan(HeaderSize + (i * TexturePreview.SerializedSize), TexturePreview.SerializedSize);
            ulong instance = BinaryPrimitives.ReadUInt64LittleEndian(rec);
            uint blobOffset = BinaryPrimitives.ReadUInt32LittleEndian(rec[8..]);
            ushort width = BinaryPrimitives.ReadUInt16LittleEndian(rec[12..]);
            ushort height = BinaryPrimitives.ReadUInt16LittleEndian(rec[14..]);
            byte mipCount = rec[16];
            var format = (TexturePreviewFormat)rec[17];
            byte mipIndex = rec[18];
            byte levelCount = rec[19];
            uint reserved = BinaryPrimitives.ReadUInt32LittleEndian(rec[20..]);

            int size = TexturePreview.BlobSize(format, width, height)
                ?? throw new ResourceFormatException(
                    $"{Name}: record {i} (instance 0x{instance:X16}) has unknown format {(byte)format}, so its preview size is unknown");
            if (blobOffset < blobAreaStart || blobOffset + (long)size > blobAreaEnd)
                throw new ResourceFormatException(
                    $"{Name}: record {i} (instance 0x{instance:X16}) has a {size}-byte preview at offset {blobOffset}, " +
                    $"outside the blob area [{blobAreaStart}, {blobAreaEnd})");

            previews[i] = new TexturePreview(instance, blobOffset, width, height, mipCount, format, mipIndex, levelCount,
                reserved, raw.AsMemory(HeaderSize + (int)blobOffset, size));
        }

        _raw = raw;
        Version = version;
        Previews = previews;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
