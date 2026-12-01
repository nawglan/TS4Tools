namespace TS4Tools.Package;

/// <summary>
/// What the reader did to return data from a damaged ZLIB stream. The default value means a clean read.
/// </summary>
/// <remarks>
/// The reader returns such data because the game uses it (GitHub issue 149; see Decompressor.InflateLenient for
/// the legacy analysis). The data looks like any other data, so this value is the only trace of the repair. A
/// caller that saves the data again stores it with a correct checksum and the padded size.
/// </remarks>
/// <param name="ChecksumIgnored">
/// The Adler-32 trailer of the stream could not be confirmed: it did not match the decoded data, or it was
/// missing or cut short.
/// </param>
/// <param name="PaddedBytes">
/// The number of zero bytes added because the stream held fewer bytes than the index MemorySize.
/// </param>
public readonly record struct ResourceReadRepair(bool ChecksumIgnored, int PaddedBytes)
{
    /// <summary>True when the data is not exactly what a valid stream of the index size holds.</summary>
    public bool IsRepaired => ChecksumIgnored || PaddedBytes > 0;

    /// <summary>A short description for reports and warnings, or an empty string for a clean read.</summary>
    public string Describe() => (ChecksumIgnored, PaddedBytes > 0) switch
    {
        (true, true) => string.Create(CultureInfo.InvariantCulture,
            $"zlib checksum ignored, {PaddedBytes} zero byte(s) added to reach the index size"),
        (true, false) => "zlib checksum ignored",
        (false, true) => string.Create(CultureInfo.InvariantCulture,
            $"{PaddedBytes} zero byte(s) added to reach the index size"),
        _ => string.Empty,
    };
}

/// <summary>Resource data together with what the reader did to get it.</summary>
/// <param name="Data">The resource data.</param>
/// <param name="Repair">The repair the reader made, or the default value for a clean read.</param>
public readonly record struct ResourceReadResult(ReadOnlyMemory<byte> Data, ResourceReadRepair Repair);
