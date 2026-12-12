// Source: legacy s4pi has no wrapper for type 0xD33C281E. It is only named in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 222 (0xD33C281E _BPI .bpi) and
// legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs lines 40 and 59 (the tray file extension
// "bpi"). The picture inside is the JFIF+ALFA layout of
// legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs lines 112-136 (TransformToPNG).
// The outer header and the obfuscation come from a survey of every resource of the type in the game install, not from
// legacy code (see the class remarks).
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Blueprint image (<c>_BPI</c>, <c>.bpi</c>): a picture of a pre-made lot or room of the game's library, stored as
/// an obfuscated JFIF+ALFA picture behind a 24-byte header.
/// Type ID: 0xD33C281E
/// </summary>
/// <remarks>
/// <para>The layout was worked out from game data: 449 non-empty resources in 16 packages (83 instances; the game
/// also ships 5 deleted entries). Every claim below holds for all 449. All integers are little-endian.</para>
/// <code>
/// uint32   PayloadLength   = resource length - 24 (checked)
/// uint32   Unknown1        0, except in GP05 (1200 and 2364)
/// uint64   Unknown2        0x3C0E789B4824FC8E in all game data
/// uint32   Unknown3        1 or 2
/// uint32   Unknown4        0, or a value from 0x017D4E6C to 0x01869414 (only when Unknown3 is 1)
/// byte[PayloadLength] payload, obfuscated
/// </code>
/// <para>Obfuscation: each whole 8-byte block of the payload is XORed with the fixed key
/// <c>41 25 E6 CD 47 BA B2 1A</c> (<see cref="ObfuscationKey"/>). The last <c>PayloadLength % 8</c> bytes are
/// stored as they are. The key was recovered with the JPEG header as known plain text. The partial block is proven to
/// be stored plain by the 194 resources whose picture runs to the last byte: with this rule each one ends with the
/// JPEG end marker and decodes, and XORing the partial block too would break all of them whose length is not a
/// multiple of 8. The relation of the key to <see cref="Unknown2"/> is not known.</para>
/// <para>The decoded payload is a baseline JFIF JPEG (<see cref="Picture"/>) followed by <see cref="Trailer"/>. In
/// game data the trailer is 0 bytes (194 resources, all with <see cref="Unknown3"/> 1 and a non-zero
/// <see cref="Unknown4"/>) or 8 bytes (255 resources) whose meaning is not known (it is not an MD5, SHA-1, SHA-256,
/// CRC-32 or FNV-1/FNV-1a 64 of the picture or of the header plus picture). Every picture has, right after its JFIF
/// APP0 segment, an APP0 segment <c>ALFA</c> with a big-endian uint32 length and a PNG whose red channel is the alpha
/// of the picture (the layout of <see cref="ThumbnailResource"/>). Every picture decodes with libjpeg and Pillow, and
/// every alpha PNG decodes to the size of its picture. Sims4Studio exports this type as a PNG picture with no field
/// list. Its exports of group 0x00000002 of the instances 0x03BC13C0CB9E01CB, 0x03BC13C0CBFD020A and 0x03BC13C0CC770252
/// (Data/Client/ClientDeltaBuild0.package) have the size of <see cref="Picture"/> and differ from it by about one
/// level of 255 for each color channel on average, which is the difference between two JPEG decoders.</para>
/// <para>The resource group appears to encode which picture this is: in game data a group <c>0x00000002</c> picture is
/// 300 x 200 pixels, and a group <c>0x0000NN03</c> picture is 591 x 394 pixels with NN from 0 to 5 (one instance has
/// up to six of them). Every instance is also the instance of a tray item (<c>0x2A8A5E22</c>) and, for 82 of the 83,
/// of a lot blueprint (<see cref="BlueprintResource"/>).</para>
/// <para>The wrapper is read-only and keeps the original bytes, which are written back unchanged. It refuses data
/// shorter than the header, a payload length that does not match, and a payload that does not decode to a JPEG
/// running from its start marker to an end marker. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class BlueprintImageResource : TypedResource
{
    /// <summary>Type ID for blueprint images.</summary>
    public const uint TypeId = 0xD33C281E;

    /// <summary>Size of the header before the obfuscated payload.</summary>
    public const int HeaderSize = 24;

    /// <summary>The 8-byte XOR key of the payload (the same in all game data).</summary>
    public static ReadOnlySpan<byte> ObfuscationKey => [0x41, 0x25, 0xE6, 0xCD, 0x47, 0xBA, 0xB2, 0x1A];

    private byte[] _raw = [];
    private byte[] _decoded = [];
    private int _pictureLength;
    private int _alphaPngOffset;
    private int _alphaPngLength;

    /// <summary>Creates a blueprint image resource by parsing data.</summary>
    public BlueprintImageResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Length of the resource data in bytes.</summary>
    public int Length => _raw.Length;

    /// <summary>The uint32 at offset 0: the payload length (the resource length minus 24).</summary>
    public uint PayloadLength { get; private set; }

    /// <summary>The uint32 at offset 4; 0 in all game data except six GP05 resources. Meaning unknown.</summary>
    public uint Unknown1 { get; private set; }

    /// <summary>The uint64 at offset 8; <c>0x3C0E789B4824FC8E</c> in all game data. Meaning unknown.</summary>
    public ulong Unknown2 { get; private set; }

    /// <summary>The uint32 at offset 16; 1 or 2 in game data. Meaning unknown.</summary>
    public uint Unknown3 { get; private set; }

    /// <summary>The uint32 at offset 20; 0 or a value near 0x0180_0000 in game data. Meaning unknown.</summary>
    public uint Unknown4 { get; private set; }

    /// <summary>The whole payload after de-obfuscation: <see cref="Picture"/> followed by <see cref="Trailer"/>.</summary>
    public ReadOnlyMemory<byte> DecodedPayload => _decoded;

    /// <summary>The picture: a JFIF JPEG from its start marker to its end marker (empty when the resource is empty).
    /// A JPEG decoder ignores the embedded ALFA segment.</summary>
    public ReadOnlyMemory<byte> Picture => _decoded.AsMemory(0, _pictureLength);

    /// <summary>The decoded bytes after the picture's end marker: 0 or 8 bytes in game data. Meaning unknown.</summary>
    public ReadOnlyMemory<byte> Trailer => _decoded.AsMemory(_pictureLength);

    /// <summary>True when the picture holds an ALFA segment with an alpha PNG.</summary>
    public bool HasEmbeddedAlpha => _alphaPngOffset > 0;

    /// <summary>The alpha PNG of the ALFA segment (its red channel is the alpha), or empty when there is none.</summary>
    public ReadOnlyMemory<byte> AlphaPngData =>
        HasEmbeddedAlpha ? _decoded.AsMemory(_alphaPngOffset, _alphaPngLength) : ReadOnlyMemory<byte>.Empty;

    /// <summary>
    /// Applies the payload obfuscation: XORs each whole 8-byte block with <see cref="ObfuscationKey"/> and copies the
    /// last <c>length % 8</c> bytes unchanged. The transform is its own inverse, so it both decodes and encodes.
    /// </summary>
    public static byte[] TransformPayload(ReadOnlySpan<byte> payload)
    {
        var result = payload.ToArray();
        var key = ObfuscationKey;
        int whole = result.Length & ~7;
        for (int i = 0; i < whole; i++)
            result[i] ^= key[i & 7];
        return result;
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout worked out from game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize)
            throw new ResourceFormatException($"Blueprint image data is only {data.Length} bytes");

        uint payloadLength = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (payloadLength != (uint)(data.Length - HeaderSize))
            throw new ResourceFormatException(
                $"Blueprint image declares {payloadLength} payload bytes but {data.Length - HeaderSize} follow");

        byte[] decoded = TransformPayload(data[HeaderSize..]);
        int pictureLength = FindPictureEnd(decoded, out int alphaOffset, out int alphaLength);

        _raw = data.ToArray();
        _decoded = decoded;
        _pictureLength = pictureLength;
        _alphaPngOffset = alphaOffset;
        _alphaPngLength = alphaLength;
        PayloadLength = payloadLength;
        Unknown1 = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        Unknown2 = BinaryPrimitives.ReadUInt64LittleEndian(data[8..]);
        Unknown3 = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        Unknown4 = BinaryPrimitives.ReadUInt32LittleEndian(data[20..]);
    }

    /// <summary>
    /// Walks the JPEG marker segments (and the entropy-coded data after each start of scan) to the end-of-image
    /// marker, and finds the ALFA segment on the way.
    /// </summary>
    /// <returns>The length of the JPEG, end marker included.</returns>
    /// <remarks>
    /// The marker syntax is the public JPEG one (ITU T.81, annex B). The ALFA segment is the one that
    /// legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs lines 119-123 reads: "ALFA",
    /// then a big-endian uint32 length, then the PNG.
    /// </remarks>
    private static int FindPictureEnd(ReadOnlySpan<byte> x, out int alphaOffset, out int alphaLength)
    {
        alphaOffset = 0;
        alphaLength = 0;
        if (x.Length < 4 || x[0] != 0xFF || x[1] != 0xD8)
            throw new ResourceFormatException("Blueprint image payload does not decode to a JPEG start marker");

        int pos = 2;
        while (true)
        {
            if (pos + 1 >= x.Length || x[pos] != 0xFF)
                throw new ResourceFormatException($"Blueprint image JPEG has no marker at offset {pos}");
            // Fill bytes (0xFF) may precede a marker.
            while (pos + 1 < x.Length && x[pos + 1] == 0xFF)
                pos++;
            if (pos + 1 >= x.Length)
                throw new ResourceFormatException("Blueprint image JPEG ends inside a marker");
            byte marker = x[pos + 1];
            if (marker == 0xD9)
                return pos + 2;
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                pos += 2; // markers without a length
                continue;
            }

            if (x.Length - pos < 4)
                throw new ResourceFormatException($"Blueprint image JPEG segment at offset {pos} is truncated");
            int segmentLength = BinaryPrimitives.ReadUInt16BigEndian(x[(pos + 2)..]);
            if (segmentLength < 2 || segmentLength > x.Length - pos - 2)
                throw new ResourceFormatException(
                    $"Blueprint image JPEG segment at offset {pos} has the bad length {segmentLength}");

            if (marker == 0xE0 && alphaOffset == 0 && segmentLength >= 10 && x.Slice(pos + 4, 4).SequenceEqual("ALFA"u8))
            {
                uint pngLength = BinaryPrimitives.ReadUInt32BigEndian(x[(pos + 8)..]);
                if (pngLength > (uint)(segmentLength - 10))
                    throw new ResourceFormatException(
                        $"Blueprint image ALFA length {pngLength} runs past its segment ({segmentLength - 10} bytes)");
                alphaOffset = pos + 12;
                alphaLength = (int)pngLength;
            }

            pos += 2 + segmentLength;
            if (marker != 0xDA)
                continue;

            // Entropy-coded data runs to the next marker that is not a stuffed 0xFF00 or a restart marker.
            while (true)
            {
                int ff = x[pos..].IndexOf((byte)0xFF);
                if (ff < 0 || pos + ff + 1 >= x.Length)
                    throw new ResourceFormatException("Blueprint image JPEG has no end marker");
                pos += ff;
                byte next = x[pos + 1];
                if (next == 0x00 || (next >= 0xD0 && next <= 0xD7))
                {
                    pos += 2;
                    continue;
                }

                if (next == 0xFF)
                {
                    pos++; // fill byte before a marker
                    continue;
                }

                break;
            }
        }
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
