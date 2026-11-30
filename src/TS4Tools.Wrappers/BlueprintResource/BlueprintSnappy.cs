using TS4Tools.Resources;

namespace TS4Tools.Wrappers.Blueprint;

/// <summary>
/// Decoder for the raw (unframed) Snappy block format that compresses the body of a blueprint (<c>_BPT</c>).
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no blueprint wrapper and no Snappy decoder; the type is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 102 and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs line 39 ("blueprint" -> 0x3924de26).
/// This decoder is written from the public Snappy block format description (no code taken from any
/// implementation): a varint uncompressed length, then elements whose tag byte's low 2 bits select a literal (0), a
/// copy with a 1-byte offset (1), a 2-byte offset (2) or a 4-byte offset (3).</para>
/// <para>Verified against all 88 game blueprints: each decodes to exactly its declared length and consumes exactly
/// every input byte.</para>
/// </remarks>
internal static class BlueprintSnappy
{
    /// <summary>
    /// Upper bound on the decompressed size; the largest game blueprint decompresses to 1.9 MB. The bound limits how
    /// much memory a small hostile resource can make the decoder allocate.
    /// </summary>
    internal const int MaxDecompressedLength = 64 * 1024 * 1024;

    /// <summary>
    /// A copy element emits at most 64 bytes for 3 input bytes, so no valid stream expands more than this factor.
    /// </summary>
    private const int MaxExpansion = 32;

    /// <summary>Decompresses a whole raw Snappy block; refuses any stream that is not exactly consumed.</summary>
    public static byte[] Decompress(ReadOnlySpan<byte> src)
    {
        int pos = 0;
        ulong declared = 0;
        for (int shift = 0; ; shift += 7)
        {
            if (pos >= src.Length || shift > 28)
                throw new ResourceFormatException("Blueprint Snappy length is truncated or too long");
            byte b = src[pos++];
            declared |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;
        }

        if (declared > MaxDecompressedLength || declared > (ulong)src.Length * MaxExpansion)
            throw new ResourceFormatException($"Blueprint Snappy declares an implausible length of {declared} bytes");

        var output = new byte[(int)declared];
        int outPos = 0;
        while (pos < src.Length)
        {
            byte tag = src[pos++];
            long length;
            long offset;
            switch (tag & 3)
            {
                case 0:
                    length = tag >> 2;
                    if (length >= 60)
                    {
                        int extra = (int)length - 59;
                        if (src.Length - pos < extra)
                            throw new ResourceFormatException("Blueprint Snappy literal length is truncated");
                        length = 0;
                        for (int i = 0; i < extra; i++)
                            length |= (long)src[pos + i] << (8 * i);
                        pos += extra;
                    }
                    length++;
                    if (length > src.Length - pos || length > output.Length - outPos)
                        throw new ResourceFormatException("Blueprint Snappy literal runs past the data");
                    src.Slice(pos, (int)length).CopyTo(output.AsSpan(outPos));
                    pos += (int)length;
                    outPos += (int)length;
                    continue;
                case 1:
                    if (src.Length - pos < 1)
                        throw new ResourceFormatException("Blueprint Snappy copy is truncated");
                    length = ((tag >> 2) & 7) + 4;
                    offset = ((tag >> 5) << 8) | src[pos];
                    pos += 1;
                    break;
                case 2:
                    if (src.Length - pos < 2)
                        throw new ResourceFormatException("Blueprint Snappy copy is truncated");
                    length = (tag >> 2) + 1;
                    offset = BinaryPrimitives.ReadUInt16LittleEndian(src[pos..]);
                    pos += 2;
                    break;
                default:
                    if (src.Length - pos < 4)
                        throw new ResourceFormatException("Blueprint Snappy copy is truncated");
                    length = (tag >> 2) + 1;
                    offset = BinaryPrimitives.ReadUInt32LittleEndian(src[pos..]);
                    pos += 4;
                    break;
            }

            if (offset == 0 || offset > outPos)
                throw new ResourceFormatException($"Blueprint Snappy copy offset {offset} is outside the output");
            if (length > output.Length - outPos)
                throw new ResourceFormatException("Blueprint Snappy copy runs past the declared length");

            // Copies may overlap their own output (offset < length), so copy byte by byte.
            int from = outPos - (int)offset;
            for (int i = 0; i < length; i++)
                output[outPos + i] = output[from + i];
            outPos += (int)length;
        }

        if (outPos != output.Length)
            throw new ResourceFormatException(
                $"Blueprint Snappy data decodes to {outPos} bytes but declares {output.Length}");
        return output;
    }
}
