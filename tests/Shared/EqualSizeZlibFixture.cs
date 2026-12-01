namespace TS4Tools.TestShared;

/// <summary>
/// An entry whose zlib stream is exactly as long as its data (seen in mods, GitHub issue 149). One copy, linked
/// into the Core, CLI and Compatibility tests.
/// </summary>
/// <remarks>
/// LEGACY ANALYSIS: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 659-666 return the stored bytes for
/// every entry whose two sizes are equal. The game reads these resources, so the port inflates them.
/// </remarks>
internal static class EqualSizeZlibFixture
{
    /// <summary>
    /// 18 bytes of data whose zlib stream is also 18 bytes. Made with Python:
    /// <c>p = bytes(random.Random(149).randrange(256) for _ in range(8)) + b"A" * 10</c>, then
    /// <c>zlib.compress(p, 9)</c> (header 78 DA). The search tried small payloads until the lengths matched.
    /// </summary>
    public static readonly byte[] Plain = Convert.FromHexString("243280C147451C0B41414141414141414141");

    /// <summary>The zlib stream of <see cref="Plain"/>, also 18 bytes.</summary>
    public static readonly byte[] SameLengthZlib = Convert.FromHexString("78DA53316A38E8EE2AC3ED080700305E04D5");

    /// <summary>
    /// Takes the bytes of a package that stores <see cref="SameLengthZlib"/> raw (label 0x0000, Unknown2 1) in
    /// exactly one entry, and returns them with that entry labelled ZLIB (0x5A42). The library never writes such
    /// an entry, so the index is patched.
    /// </summary>
    /// <exception cref="InvalidOperationException">The package does not hold exactly one such entry.</exception>
    public static byte[] WithZlibLabel(byte[] packageBytes)
    {
        // Index entry tail: FileSize | 0x80000000, MemSize, label 0x0000, Unknown2 1.
        byte[] tail = [0x12, 0, 0, 0x80, 0x12, 0, 0, 0, 0, 0, 1, 0];
        int at = packageBytes.AsSpan().IndexOf(tail);
        if (at <= 0 || packageBytes.AsSpan().LastIndexOf(tail) != at)
            throw new InvalidOperationException("Expected exactly one stored 18-byte entry with label 0x0000.");

        var patched = (byte[])packageBytes.Clone();
        BinaryPrimitives.WriteUInt16LittleEndian(patched.AsSpan(at + 8), 0x5A42);
        return patched;
    }
}
