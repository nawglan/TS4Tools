using AwesomeAssertions;
using TS4Tools.Compression;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Compressed entries whose zlib stream has a bad Adler-32 or holds fewer bytes than MemorySize (GitHub issue 149).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Compression.cs lines 62-75: one Read of memsize bytes into
///   <c>new byte[memsize]</c> through SharpZipLib's InflaterInputStream; the return value is ignored.
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Compression/Inflater.cs lines 420-438 (DecodeChksum),
///   461-470 (DECODE_CHKSUM after the last block) and 755-776 (Inflate returns once the buffer is full, lines
///   771-773, and gives no output while waiting for the checksum).
/// - So legacy returns the data when the output fills memsize (the trailer is never read), zero-pads a good stream
///   that is shorter than memsize, throws "Adler chksum doesn't match" for a short stream with a bad trailer, and
///   throws "Unexpected EOF" (InflaterInputStream.cs lines 503-513) when the input ends inside the deflate data.
/// - Deliberate difference: a short stream with a bad trailer is zero-padded instead of rejected. A mod CLIP had
///   one and the game played the animation from it (issue 149).
/// </summary>
[Collection(LibrarySettingsGroup.Name)]
public sealed class LenientZlibEntryTests
{
    private static readonly ResourceKey Key = new(0x6B20C4F3, 0, 0x149);

    /// <summary>5000 bytes that compress to a few hundred, with several distinct values.</summary>
    private static readonly byte[] Plain = [.. Enumerable.Range(0, 5000).Select(i => (byte)((i * 7 + i / 13) % 251))];

    private static byte[] Zlib(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(data);
        return ms.ToArray();
    }

    private static byte[] WithBadAdler(byte[] stream)
    {
        var copy = (byte[])stream.Clone();
        copy[^1] ^= 0x5A;
        return copy;
    }

    private static async Task<byte[]> ReadAsync(byte[] stored, int memSize)
    {
        var bytes = PackageSaveFidelityTests.BuildRawPackage(
            [(Key, stored, (uint)memSize, Compressor.ZlibCompressionType)]);
        await using var package = await DbpfPackage.OpenAsync(new MemoryStream(bytes), leaveOpen: false);
        return (await package.GetResourceDataAsync(package.Find(Key)!)).ToArray();
    }

    [Fact]
    public void Fixture_BadAdlerStream_IsRejectedByZLibStream()
    {
        // Guards the premise of these tests: .NET refuses the trailer, so the fallback path is what reads it.
        using var z = new ZLibStream(new MemoryStream(WithBadAdler(Zlib(Plain))), CompressionMode.Decompress);
        var act = () => z.CopyTo(Stream.Null);
        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public async Task BadAdler_FullSize_ReadsData()
    {
        // Legacy: the buffer fills before the trailer is read, so legacy returns the data too.
        (await ReadAsync(WithBadAdler(Zlib(Plain)), Plain.Length)).Should().Equal(Plain);
    }

    [Fact]
    public async Task BadAdler_ShorterThanMemorySize_ReadsDataThenZeros()
    {
        // Legacy throws "Adler chksum doesn't match" here; the port follows the game (issue 149).
        var data = await ReadAsync(WithBadAdler(Zlib(Plain)), Plain.Length + 39);

        data.Should().HaveCount(Plain.Length + 39);
        data.AsSpan(0, Plain.Length).ToArray().Should().Equal(Plain);
        data.AsSpan(Plain.Length).ToArray().Should().OnlyContain(b => b == 0);
    }

    [Fact]
    public async Task GoodStream_ShorterThanMemorySize_ReadsDataThenZerosLikeLegacy()
    {
        var data = await ReadAsync(Zlib(Plain), Plain.Length + 100);

        data.Should().HaveCount(Plain.Length + 100);
        data.AsSpan(0, Plain.Length).ToArray().Should().Equal(Plain);
        data.AsSpan(Plain.Length).ToArray().Should().OnlyContain(b => b == 0);
    }

    [Fact]
    public async Task GoodStream_ShorterThanMemorySize_PassesSizeCheckWhenCheckingIsOn()
    {
        // Legacy's size check (Compression.cs lines 83-86) compares the buffer length, which is always memsize.
        LibrarySettings.Checking.Should().BeTrue();
        (await ReadAsync(Zlib(Plain), Plain.Length + 1)).Should().HaveCount(Plain.Length + 1);
    }

    [Fact]
    public async Task DeflateDataDamagedInTheMiddle_Throws()
    {
        // zlib header 78 9C; a stored, non-final block of 5 bytes ("Hello"); then a final block with the reserved
        // block type 11 (bits 1, 11 -> 0x07), which no decoder accepts.
        byte[] stored = [0x78, 0x9C, 0x00, 0x05, 0x00, 0xFA, 0xFF, .. "Hello"u8, 0x07, 0x00, 0x00, 0x00, 0x00];

        var act = async () => await ReadAsync(stored, 64);

        (await act.Should().ThrowAsync<PackageFormatException>()).WithMessage("Corrupt ZLIB data after *");
    }

    [Fact]
    public async Task InputEndsInsideDeflateData_Throws()
    {
        var stream = Zlib(Plain);
        byte[] stored = stream[..(stream.Length / 2)];

        var act = async () => await ReadAsync(stored, Plain.Length);

        (await act.Should().ThrowAsync<PackageFormatException>()).WithMessage("Unexpected end of compressed data*");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OutputLongerThanMemorySize_ReturnsFirstMemorySizeBytes(bool badAdler)
    {
        // Unchanged behavior, and the same as legacy: the fixed buffer fills and the rest of the output is dropped.
        var stream = Zlib(Plain);
        if (badAdler) stream = WithBadAdler(stream);

        (await ReadAsync(stream, 4000)).Should().Equal(Plain[..4000]);
    }

    [Fact]
    public async Task NormalEntry_ReadsIdentically()
    {
        (await ReadAsync(Zlib(Plain), Plain.Length)).Should().Equal(Plain);
    }

    [Fact]
    public void Decompress_BadHeaderCheck_Throws()
    {
        // 78 00 fails the (CMF * 256 + FLG) % 31 check that legacy Inflater.DecodeHeader makes (Inflater.cs line 252).
        var stream = Zlib(Plain);
        stream[1] = 0x00;

        var act = () => Decompressor.Decompress(stream, Plain.Length);

        act.Should().Throw<PackageFormatException>().WithMessage("*invalid header*");
    }

    [Fact]
    public void TryInflateExact_BadAdler_StillRejected()
    {
        Decompressor.TryInflateExact(WithBadAdler(Zlib(Plain)), Plain.Length, out var inflated).Should().BeFalse();
        inflated.Should().BeNull();
    }
}
