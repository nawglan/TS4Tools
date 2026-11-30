// Source: legacy s4pi has no wrapper for type 0xC71CA490. It only names it in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 217 ("0xC71CA490  UNKN   .bnry"). The layout
// comes from a survey of every resource of the type in the game install (167 resources, 300,501 records, 0
// exceptions). The format codes match the texture headers of legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/
// DDS.cs lines 30-35 (FourCC DST1/DST3/DST5 and DXT1/DXT3/DXT5), and the blobs hold the blocks that
// DSTResource.cs lines 197-270 (Unshuffle) restores: standard BC1/BC2/BC3 blocks, not DST-shuffled.

namespace TS4Tools.Wrappers;

/// <summary>
/// The pixel format of a texture preview (<see cref="TexturePreview.Format"/>). These are the only codes in game data;
/// the wrapper refuses any other code, because the preview size depends on it.
/// </summary>
public enum TexturePreviewFormat : byte
{
    /// <summary>BC1 (DXT1) blocks, 8 bytes per 4x4 block; the texture is <c>DST1</c>.</summary>
    Bc1 = 2,

    /// <summary>BC2 (DXT3) blocks, 16 bytes per 4x4 block; the texture is <c>DST3</c>.</summary>
    Bc2 = 6,

    /// <summary>BC3 (DXT5) blocks, 16 bytes per 4x4 block; the texture is <c>DST5</c>.</summary>
    Bc3 = 10,

    /// <summary>Uncompressed A8R8G8B8 pixels (bytes B, G, R, A), 4 bytes per pixel.</summary>
    A8R8G8B8 = 62,

    /// <summary>
    /// No preview is stored (the texture is 16-bit luminance and alpha). Width, height, mip fields and level count
    /// are 0 and the preview is empty.
    /// </summary>
    None = 159,
}

/// <summary>
/// One record of a <see cref="TexturePreviewTableResource"/>: a texture (0x00B2D882, group 0) of the pack and a copy
/// of its first mip level whose larger side is 16 pixels or less.
/// </summary>
/// <param name="Instance">Instance of the 0x00B2D882 texture (group 0) in the same pack.</param>
/// <param name="BlobOffset">Offset of the preview bytes, relative to byte 8 (the start of the record table).</param>
/// <param name="Width">Texture width in pixels (DDS <c>dwWidth</c>); 0 for <see cref="TexturePreviewFormat.None"/>.</param>
/// <param name="Height">Texture height in pixels (DDS <c>dwHeight</c>); 0 for <see cref="TexturePreviewFormat.None"/>.</param>
/// <param name="MipCount">Texture mip count (DDS <c>dwMipMapCount</c>).</param>
/// <param name="Format">Pixel format of the preview.</param>
/// <param name="MipIndex">
/// Usually the index of the stored mip level; for textures with an aspect ratio of 8:1 or more often one lower
/// (meaning inferred). The preview size does not use it.
/// </param>
/// <param name="LevelCount">1, or 0 for <see cref="TexturePreviewFormat.None"/> (inferred: number of stored levels).</param>
/// <param name="Reserved">0 in all game data; kept, not checked.</param>
/// <param name="Preview">The preview bytes: a slice of the resource's original bytes (no copy). Several records can share them.</param>
public readonly record struct TexturePreview(
    ulong Instance,
    uint BlobOffset,
    ushort Width,
    ushort Height,
    byte MipCount,
    TexturePreviewFormat Format,
    byte MipIndex,
    byte LevelCount,
    uint Reserved,
    ReadOnlyMemory<byte> Preview)
{
    /// <summary>The size of a record in bytes.</summary>
    public const int SerializedSize = 24;

    /// <summary>The resource type of the texture the record describes (DDS/DST image).</summary>
    public const uint TextureTypeId = 0x00B2D882;

    /// <summary>The key of the texture the record describes (type 0x00B2D882, group 0).</summary>
    public ResourceKey TextureKey => new(TextureTypeId, 0, Instance);

    /// <summary>Width of the stored mip level in pixels; 0 for <see cref="TexturePreviewFormat.None"/>.</summary>
    public int PreviewWidth => PreviewSize(Width, Height).Width;

    /// <summary>Height of the stored mip level in pixels; 0 for <see cref="TexturePreviewFormat.None"/>.</summary>
    public int PreviewHeight => PreviewSize(Width, Height).Height;

    /// <inheritdoc/>
    public override string ToString() =>
        $"0x{Instance:X16} {Width}x{Height} mips {MipCount} {Format} mip {MipIndex} levels {LevelCount} " +
        $"offset 0x{BlobOffset:X} preview {PreviewWidth}x{PreviewHeight} ({Preview.Length} bytes)";

    /// <summary>
    /// The dimensions of the first mip level whose larger side is 16 or less: halve both sides (each at least 1)
    /// while the larger side is over 16. A side of 0 stays 0.
    /// </summary>
    internal static (int Width, int Height) PreviewSize(int width, int height)
    {
        while (Math.Max(width, height) > 16)
        {
            width = Math.Max(1, width >> 1);
            height = Math.Max(1, height >> 1);
        }
        return (width, height);
    }

    /// <summary>
    /// The byte size of a preview: 0 for <see cref="TexturePreviewFormat.None"/>, 4 bytes per pixel for
    /// <see cref="TexturePreviewFormat.A8R8G8B8"/>, and 8 or 16 bytes per 4x4 block for BC1 or BC2/BC3. Null for a
    /// format code that is not in game data. The result is at most 1,024.
    /// </summary>
    internal static int? BlobSize(TexturePreviewFormat format, int width, int height)
    {
        if (format == TexturePreviewFormat.None)
            return 0;
        var (w, h) = PreviewSize(width, height);
        int blocks = ((w + 3) / 4) * ((h + 3) / 4);
        return format switch
        {
            TexturePreviewFormat.Bc1 => 8 * blocks,
            TexturePreviewFormat.Bc2 or TexturePreviewFormat.Bc3 => 16 * blocks,
            TexturePreviewFormat.A8R8G8B8 => 4 * w * h,
            _ => null,
        };
    }
}
