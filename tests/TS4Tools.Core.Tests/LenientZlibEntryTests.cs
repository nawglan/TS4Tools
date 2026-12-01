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

    private static async Task<ResourceReadRepair> ReadRepairAsync(byte[] stored, int memSize)
    {
        var bytes = PackageSaveFidelityTests.BuildRawPackage(
            [(Key, stored, (uint)memSize, Compressor.ZlibCompressionType)]);
        await using var package = await DbpfPackage.OpenAsync(new MemoryStream(bytes), leaveOpen: false);
        return (await package.GetResourceDataWithRepairAsync(package.Find(Key)!)).Repair;
    }

    // The repaired data looks like clean data, so the read must say what it did (scan and unpack report it).

    [Fact]
    public async Task Repair_NormalEntry_IsNone()
    {
        var repair = await ReadRepairAsync(Zlib(Plain), Plain.Length);

        repair.Should().Be(default(ResourceReadRepair));
        repair.IsRepaired.Should().BeFalse();
        repair.Describe().Should().BeEmpty();
    }

    [Fact]
    public async Task Repair_BadAdlerFullSize_ReportsChecksumOnly()
    {
        var repair = await ReadRepairAsync(WithBadAdler(Zlib(Plain)), Plain.Length);

        repair.Should().Be(ResourceReadRepair.Create(checksumIgnored: true, paddedBytes: 0));
        repair.IsRepaired.Should().BeTrue();
        repair.Describe().Should().Be("zlib checksum ignored");
    }

    [Fact]
    public async Task Repair_BadAdlerShort_ReportsChecksumAndPadding()
    {
        var repair = await ReadRepairAsync(WithBadAdler(Zlib(Plain)), Plain.Length + 39);

        repair.Should().Be(ResourceReadRepair.Create(checksumIgnored: true, paddedBytes: 39));
        repair.Describe().Should().Be("zlib checksum ignored, 39 zero byte(s) added to reach the index size");
    }

    [Fact]
    public async Task Repair_GoodStreamShort_ReportsPaddingOnly()
    {
        var repair = await ReadRepairAsync(Zlib(Plain), Plain.Length + 100);

        repair.Should().Be(ResourceReadRepair.Create(checksumIgnored: false, paddedBytes: 100));
        repair.Describe().Should().Be("100 zero byte(s) added to reach the index size");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Repair_TrailerCutShort_OutputShort_ReportsChecksumAndPadding(int missing)
    {
        // Legacy waits for the four trailer bytes and throws "Unexpected EOF" (InflaterInputStream.cs lines
        // 503-513). .NET's ZLibStream returns 0 without an error, so the trailer must be checked from the data:
        // a checksum that was never checked must not be reported as good.
        var stream = Zlib(Plain);
        byte[] stored = stream[..^missing];

        var data = await ReadAsync(stored, Plain.Length + 10);
        var repair = await ReadRepairAsync(stored, Plain.Length + 10);

        data.AsSpan(0, Plain.Length).ToArray().Should().Equal(Plain);
        repair.Should().Be(ResourceReadRepair.Create(checksumIgnored: true, paddedBytes: 10));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(16)]
    public async Task Repair_GoodTrailerFollowedByOtherBytes_OutputShort_ReportsPaddingOnly(int extra)
    {
        // The stream is complete and its checksum is good; other bytes follow it (padding). Legacy reads the
        // trailer right after the last block (Inflater.cs lines 420-438), finds it good and zero-pads. The last
        // four stored bytes are not the trailer here, so the answer must come from ZLibStream's own check.
        byte[] stored = [.. Zlib(Plain), .. new byte[extra]];

        var repair = await ReadRepairAsync(stored, Plain.Length + 10);

        repair.Should().Be(ResourceReadRepair.Create(checksumIgnored: false, paddedBytes: 10));
        repair.Kinds.Should().Be(ResourceRepairKinds.ZeroPadded);
    }

    /// <summary>300 KB that do not compress: the stored stream spans many source buffers of the decoder.</summary>
    private static byte[] LargePlain()
    {
        var data = new byte[300_000];
        new Random(149).NextBytes(data);
        return data;
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(4, true)]
    public async Task Repair_LargeStream_OutputShort_TrailerStateIsRight(int missing, bool checksumIgnored)
    {
        // The end-of-input tracking must also hold when the decoder reads its source in several buffers.
        var plain = LargePlain();
        var stream = Zlib(plain);
        byte[] stored = stream[..^missing];

        var repair = await ReadRepairAsync(stored, plain.Length + 7);

        repair.Should().Be(ResourceReadRepair.Create(checksumIgnored, paddedBytes: 7));
    }

    /// <summary>Calls the method through the <see cref="IPackage"/> contract, as code that knows only the interface does.</summary>
    private static ValueTask<ResourceReadResult> ReadThroughContractAsync<TPackage>(TPackage package, IResourceIndexEntry entry)
        where TPackage : IPackage =>
        package.GetResourceDataWithRepairAsync(entry);

    [Fact]
    public async Task IPackage_ReadWithRepair_ReachesThePackageImplementation()
    {
        // The method is part of the package contract with a default body (no repair). A caller that holds the
        // interface must get DbpfPackage's own answer, not that default.
        var bytes = PackageSaveFidelityTests.BuildRawPackage(
            [(Key, WithBadAdler(Zlib(Plain)), (uint)Plain.Length, Compressor.ZlibCompressionType)]);
        await using var package = await DbpfPackage.OpenAsync(new MemoryStream(bytes), leaveOpen: false);

        var read = await ReadThroughContractAsync(package, package.Find(Key)!);

        read.Data.ToArray().Should().Equal(Plain);
        read.Repair.ChecksumIgnored.Should().BeTrue();
    }

    [Fact]
    public void Repair_Create_RejectsANegativePadding()
    {
        var act = () => ResourceReadRepair.Create(checksumIgnored: false, paddedBytes: -1);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Repair_Kinds_FollowTheValues()
    {
        default(ResourceReadRepair).Kinds.Should().Be(ResourceRepairKinds.None);
        ResourceReadRepair.Create(checksumIgnored: true, paddedBytes: 0).Kinds.Should().Be(ResourceRepairKinds.ChecksumIgnored);
        ResourceReadRepair.Create(checksumIgnored: true, paddedBytes: 3).Kinds
            .Should().Be(ResourceRepairKinds.ChecksumIgnored | ResourceRepairKinds.ZeroPadded);
        ResourceReadRepair.Create(checksumIgnored: false, paddedBytes: 0).Should().Be(default(ResourceReadRepair));
    }

    [Fact]
    public async Task Repair_TrailerMissing_FullSize_IsNoneLikeLegacy()
    {
        // The buffer fills before the trailer, so neither legacy nor ZLibStream reads it (Inflater.cs lines 771-773).
        var stream = Zlib(Plain);

        (await ReadRepairAsync(stream[..^4], Plain.Length)).IsRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Repair_OutputLongerThanMemorySize_IsNone(bool badAdler)
    {
        // The buffer fills before the trailer, so ZLibStream never checks it and nothing was repaired.
        var stream = Zlib(Plain);
        if (badAdler) stream = WithBadAdler(stream);

        (await ReadRepairAsync(stream, 4000)).IsRepaired.Should().BeFalse();
    }

    [Fact]
    public async Task Repair_DataReplacedInMemory_IsNone()
    {
        var bytes = PackageSaveFidelityTests.BuildRawPackage(
            [(Key, WithBadAdler(Zlib(Plain)), (uint)Plain.Length, Compressor.ZlibCompressionType)]);
        await using var package = await DbpfPackage.OpenAsync(new MemoryStream(bytes), leaveOpen: false);
        var entry = package.Find(Key)!;
        package.ReplaceResource(entry, new byte[] { 1, 2, 3 });

        (await package.GetResourceDataWithRepairAsync(entry)).Repair.IsRepaired.Should().BeFalse();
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
