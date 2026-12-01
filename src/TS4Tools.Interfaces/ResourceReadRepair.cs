namespace TS4Tools;

/// <summary>The kinds of repair the reader can make to return data from a damaged ZLIB stream.</summary>
[Flags]
public enum ResourceRepairKinds
{
    /// <summary>A clean read.</summary>
    None = 0,

    /// <summary>
    /// The Adler-32 trailer of the stream could not be confirmed: it did not match the decoded data, or it was
    /// missing or cut short.
    /// </summary>
    ChecksumIgnored = 1,

    /// <summary>The stream held fewer bytes than the index MemorySize, and the missing bytes are zeros.</summary>
    ZeroPadded = 2,
}

/// <summary>
/// What the reader did to return data from a damaged ZLIB stream. The default value means a clean read.
/// </summary>
/// <remarks>
/// <para>
/// The reader returns such data because the game uses it (GitHub issue 149; see Decompressor.InflateLenient for
/// the legacy analysis). The data looks like any other data, so this value is the only trace of the repair.
/// Replacing the resource, changing its compression label (<c>SetCompression</c>), or <c>unpack</c> then
/// <c>pack</c>, stores the repaired data with a correct checksum and the padded size. A save that does not touch
/// the entry copies the damaged stream unchanged.
/// </para>
/// <para>
/// The type is in TS4Tools.Interfaces, next to <see cref="IPackage"/>, so every package implementation can
/// return it. A new kind of repair is a new <see cref="ResourceRepairKinds"/> flag, and its details a new
/// property and a new <see cref="Create"/> overload, so existing callers keep working.
/// </para>
/// </remarks>
public readonly record struct ResourceReadRepair
{
    private ResourceReadRepair(ResourceRepairKinds kinds, int paddedBytes)
    {
        Kinds = kinds;
        PaddedBytes = paddedBytes;
    }

    /// <summary>Every repair the reader made; <see cref="ResourceRepairKinds.None"/> for a clean read.</summary>
    public ResourceRepairKinds Kinds { get; }

    /// <summary>
    /// The number of zero bytes added because the stream held fewer bytes than the index MemorySize. It is above
    /// zero exactly when <see cref="Kinds"/> has <see cref="ResourceRepairKinds.ZeroPadded"/>.
    /// </summary>
    public int PaddedBytes { get; }

    /// <summary>True when <see cref="Kinds"/> has <see cref="ResourceRepairKinds.ChecksumIgnored"/>.</summary>
    public bool ChecksumIgnored => (Kinds & ResourceRepairKinds.ChecksumIgnored) != 0;

    /// <summary>True when the data is not exactly what a valid stream of the index size holds.</summary>
    public bool IsRepaired => Kinds != ResourceRepairKinds.None;

    /// <summary>
    /// Makes the value for a read. The padding flag follows from <paramref name="paddedBytes"/>, so the two
    /// cannot disagree. Public so that code outside the reader (another package implementation, a test of how a
    /// repair is shown) can make a value without a damaged package.
    /// </summary>
    /// <param name="checksumIgnored">Whether the checksum could not be confirmed.</param>
    /// <param name="paddedBytes">The number of zero bytes added; zero for none.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="paddedBytes"/> is negative.</exception>
    public static ResourceReadRepair Create(bool checksumIgnored, int paddedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(paddedBytes);
        var kinds = ResourceRepairKinds.None;
        if (checksumIgnored) kinds |= ResourceRepairKinds.ChecksumIgnored;
        if (paddedBytes > 0) kinds |= ResourceRepairKinds.ZeroPadded;
        return new ResourceReadRepair(kinds, paddedBytes);
    }

    /// <summary>A short description for reports and warnings, or an empty string for a clean read.</summary>
    public string Describe()
    {
        string padded = PaddedBytes > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{PaddedBytes} zero byte(s) added to reach the index size")
            : string.Empty;
        if (!ChecksumIgnored) return padded;
        return padded.Length == 0 ? "zlib checksum ignored" : "zlib checksum ignored, " + padded;
    }
}

/// <summary>Resource data together with what the reader did to get it.</summary>
/// <param name="Data">The resource data.</param>
/// <param name="Repair">The repair the reader made, or the default value for a clean read.</param>
public readonly record struct ResourceReadResult(ReadOnlyMemory<byte> Data, ResourceReadRepair Repair);
