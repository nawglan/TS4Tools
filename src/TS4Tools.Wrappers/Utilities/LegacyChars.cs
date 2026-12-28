// Source: legacy BinaryReader.ReadChars / BinaryWriter.Write(char[]) with the default UTF-8 encoding, as used by
// legacy_references/Sims4Tools/s4pi Wrappers/NameMapResource/NameMapResource.cs line 61 and
// legacy_references/Sims4Tools/s4pi Wrappers/TxtcResource/TxtcResource.cs lines 473, 1000.
// Source: the writers legacy_references/Sims4Tools/s4pi Wrappers/RigResource/RigResource.cs lines 142-143 and 230-231
// and legacy_references/Sims4Tools/s4pi Wrappers/NameMapResource/NameMapResource.cs lines 75-77.

namespace TS4Tools.Wrappers;

/// <summary>
/// Reads strings stored as a count of chars followed by their UTF-8 bytes (legacy <c>BinaryReader.ReadChars</c>), and
/// checks a string before a writer stores it in that form.
/// </summary>
internal static class LegacyChars
{
    /// <summary>
    /// Reads <paramref name="charCount"/> UTF-8 encoded chars starting at <paramref name="offset"/>.
    /// </summary>
    /// <remarks>
    /// A byte that is not valid UTF-8 gives U+FFFD, as the legacy <c>ReadChars</c> with its default UTF-8 encoding does.
    /// A writer that encodes the string again (for example RIG and NameMap) then stores the bytes EF BF BD in its place.
    /// The result never holds a lone surrogate (see <see cref="CheckNoLoneSurrogate"/>).
    /// </remarks>
    /// <param name="data">The data.</param>
    /// <param name="offset">Position of the first byte; advanced past the bytes read.</param>
    /// <param name="charCount">Number of UTF-16 chars to read (a surrogate pair counts as two).</param>
    /// <param name="what">What is being read, for error messages.</param>
    /// <exception cref="ResourceFormatException">The data ends first, or the last char is half a surrogate pair.</exception>
    public static string ReadUtf8Chars(ReadOnlySpan<byte> data, ref int offset, int charCount, string what)
    {
        if (charCount == 0)
            return string.Empty;
        // Each char takes at least one UTF-8 byte.
        CountGuard.Check(charCount, data.Length - offset, 1, what + " char");

        var decoder = Encoding.UTF8.GetDecoder();
        var chars = new char[charCount];
        int produced = 0;
        Span<char> one = stackalloc char[2];
        while (produced < charCount)
        {
            if (offset >= data.Length)
                throw new ResourceFormatException($"Unexpected end of data in {what}");

            int n = decoder.GetChars(data.Slice(offset++, 1), one, flush: false);
            if (produced + n > charCount)
                throw new ResourceFormatException($"{what} ends inside a surrogate pair");
            one[..n].CopyTo(chars.AsSpan(produced));
            produced += n;
        }

        return new string(chars);
    }

    /// <summary>
    /// Refuses a string that holds a lone surrogate: a high surrogate with no low surrogate after it, or a low
    /// surrogate with no high surrogate before it. UTF-8 cannot store such a char.
    /// </summary>
    /// <remarks>
    /// Planned difference from legacy: the s4pi writers (legacy_references/Sims4Tools/s4pi
    /// Wrappers/RigResource/RigResource.cs lines 131, 142-143, 222, 230-231 and 394, and
    /// legacy_references/Sims4Tools/s4pi Wrappers/NameMapResource/NameMapResource.cs lines 70 and 75-77) write the
    /// chars with <c>BinaryWriter.Write(char[])</c> on a <c>new BinaryWriter(stream)</c>. s4pi targets .NET Framework 4.0.
    /// There that constructor uses <c>new UTF8Encoding(false, true)</c>, which throws <c>EncoderFallbackException</c> for
    /// a lone surrogate, so s4pi does not save such a name either. This check agrees with s4pi in that the name is not
    /// saved. The difference is the exception: this check throws <see cref="InvalidOperationException"/> with the name,
    /// the position and the code of the char, and s4pi throws <c>EncoderFallbackException</c> with no context. The
    /// modern .NET <c>BinaryWriter</c> would store the replacement bytes EF BF BD instead, as TS4Tools 0.7.0 did, and
    /// the name would read back with U+FFFD without notice.
    /// The writers of RIG and NameMap call this check, so that a save never changes a name.
    /// <see cref="ReadUtf8Chars"/> never gives a lone surrogate: it replaces bytes that are not valid UTF-8 with
    /// U+FFFD, and it refuses data that ends inside a surrogate pair. So no name that was read is refused.
    /// </remarks>
    /// <param name="value">The string to check. Null passes.</param>
    /// <param name="what">What the string is, for the message (for example "RIG bone 3 name").</param>
    /// <exception cref="InvalidOperationException">The string holds a lone surrogate.</exception>
    public static void CheckNoLoneSurrogate(string? value, string what)
    {
        if (value is null)
            return;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
                continue;
            }

            if (char.IsSurrogate(c))
                throw new InvalidOperationException(
                    $"{what} holds half of a surrogate pair, U+{(int)c:X4} at char {i}. UTF-8 cannot store it, and the name would read back with U+FFFD. Remove the char or complete the surrogate pair.");
        }
    }
}
