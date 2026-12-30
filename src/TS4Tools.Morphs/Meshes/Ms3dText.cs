// Source: legacy_references/TS4MorphMaker/src/MS3D.cs lines 778, 821, 846, 854-855, 859, 879-880, 913-914,
// 971-972 (the name, texture and alpha map fields) and lines 1031-1055 (the comment text).
// Legacy reads a name as 32 chars of a UTF-8 BinaryReader (ReadChars(32)), so a name with a byte above 0x7F
// moves every later field; it writes the chars back through a UTF-8 BinaryWriter, so a new name with such a char
// writes more than 32 bytes (lines 799-808, 944-958). Legacy reads a comment as commentLength chars (line 1046)
// and writes comment.Length chars (lines 1053-1054), so the stored length is wrong for a non-ASCII comment.
// Planned difference from legacy: every text is bytes in the file. A name, a texture and an alpha map is a fixed
// field of 32 or 128 bytes that the model keeps as it is, and a comment is its stored number of bytes. The string
// view decodes UTF-8 (the encoding of the legacy reader, and ASCII for every name that MorphMaker writes) up to
// the first NUL of a field. This keeps the bytes of a file exactly, also bytes after the first NUL of a field.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// The text fields of an MS3D file: fixed byte fields for names and paths, and comment bytes.
/// </summary>
internal static class Ms3dText
{
    /// <summary>The size in bytes of a name field (group, material, joint and parent joint).</summary>
    public const int NameSize = 32;

    /// <summary>The size in bytes of the texture and alpha map fields of a material.</summary>
    public const int PathSize = 128;

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>The text of a fixed field: its bytes up to the first NUL (or all of them), decoded as UTF-8.</summary>
    public static string DecodeField(byte[] raw)
    {
        int end = Array.IndexOf(raw, (byte)0);
        return Encoding.UTF8.GetString(raw, 0, end < 0 ? raw.Length : end);
    }

    /// <summary>
    /// Encodes a text as a fixed field of <paramref name="size"/> bytes: the UTF-8 bytes, then NUL bytes.
    /// </summary>
    /// <exception cref="ArgumentException">The text has a NUL char, a lone surrogate, or more bytes than the field.</exception>
    public static byte[] EncodeField(string value, int size, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value, paramName);
        if (value.Contains('\0', StringComparison.Ordinal))
            throw new ArgumentException("The text has a NUL char, which ends the text of an MS3D field.", paramName);
        byte[] bytes = Encode(value, paramName);
        if (bytes.Length > size)
            throw new ArgumentException(
                $"The text has {bytes.Length} UTF-8 bytes, but the MS3D field holds {size}.", paramName);
        var raw = new byte[size];
        bytes.CopyTo(raw, 0);
        return raw;
    }

    /// <summary>A copy of the bytes of a fixed field.</summary>
    /// <exception cref="ArgumentException">The array does not have <paramref name="size"/> bytes.</exception>
    public static byte[] CopyField(byte[] value, int size, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value, paramName);
        if (value.Length != size)
            throw new ArgumentException($"The array has {value.Length} bytes, but the MS3D field has {size} bytes.", paramName);
        return (byte[])value.Clone();
    }

    /// <summary>
    /// The position of the first char of the text that is half of a surrogate pair with no other half, which
    /// UTF-8 cannot store, or -1 when there is none. The OBJ writer and the exports use it too, to refuse a name
    /// that UTF-8 would store as U+FFFD.
    /// </summary>
    public static int LoneSurrogateIndex(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (char.IsHighSurrogate(value[i]) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                i++;
            else if (char.IsSurrogate(value[i]))
                return i;
        }

        return -1;
    }

    /// <summary>The UTF-8 bytes of a text, with no byte order mark.</summary>
    /// <exception cref="ArgumentException">The text has a lone surrogate, which UTF-8 cannot store.</exception>
    public static byte[] Encode(string value, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value, paramName);
        try
        {
            return Strict.GetBytes(value);
        }
        catch (EncoderFallbackException e)
        {
            throw new ArgumentException(
                $"The text has half of a surrogate pair at char index {e.Index}, which UTF-8 cannot store.", paramName, e);
        }
    }
}
