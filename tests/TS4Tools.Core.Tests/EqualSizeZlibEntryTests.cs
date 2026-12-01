using AwesomeAssertions;
using TS4Tools.Compression;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Index entries whose FileSize equals MemorySize but whose stored bytes are a zlib stream (GitHub issue 149).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 659-666: an entry with
///   Filesize == Memsize is read as stored bytes, whatever its compression label.
/// - Some mods hold a zlib stream exactly as long as its data, labelled 0x5A42. The game reads these
///   resources (issue 149), so the port deliberately inflates such an entry when the bytes are one complete
///   zlib stream of exactly MemorySize bytes. Every other equal-size entry still reads as stored, as in legacy.
/// </summary>
public sealed class EqualSizeZlibEntryTests
{
    private const uint StblType = 0x220557DA;
    private static readonly ResourceKey Key = new(StblType, 0, 0x149);

    private static readonly byte[] Plain = EqualSizeZlibFixture.Plain;
    private static readonly byte[] SameLengthZlib = EqualSizeZlibFixture.SameLengthZlib;

    private static async Task<DbpfPackage> OpenAsync(byte[] stored, ushort compression)
    {
        var bytes = PackageSaveFidelityTests.BuildRawPackage([(Key, stored, (uint)stored.Length, compression)]);
        return await DbpfPackage.OpenAsync(new MemoryStream(bytes), leaveOpen: false);
    }

    [Fact]
    public void Fixture_IsASameLengthZlibStreamOfThePlainData()
    {
        SameLengthZlib.Length.Should().Be(Plain.Length);
        Decompressor.Decompress(SameLengthZlib, Plain.Length).Should().Equal(Plain);
    }

    [Fact]
    public async Task EqualSizes_ZlibLabel_CompleteStream_ReadsInflatedData()
    {
        await using var package = await OpenAsync(SameLengthZlib, Compressor.ZlibCompressionType);
        var entry = package.Find(Key)!;

        entry.IsCompressed.Should().BeFalse("IsCompressed stays size-based");
        (await package.GetResourceDataAsync(entry)).ToArray().Should().Equal(Plain);
    }

    [Fact]
    public async Task EqualSizes_ZlibLabel_RawData_ReadsStoredBytes()
    {
        byte[] raw = [.. "STBL"u8, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        await using var package = await OpenAsync(raw, Compressor.ZlibCompressionType);

        (await package.GetResourceDataAsync(package.Find(Key)!)).ToArray().Should().Equal(raw);
    }

    public static TheoryData<string, string> NotAnExactStream => new()
    {
        // zlib header, then bytes that are not valid deflate data.
        { "header then garbage", "789C" + "FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF" },
        // The valid stream with its Adler-32 trailer changed.
        { "bad checksum", "78DA53316A38E8EE2AC3ED080700305E04D4" },
        // A valid zlib stream of 9 bytes ("AAAAAAAAA") padded to 18 stored bytes: it inflates to 9, not 18.
        { "stream too short", Convert.ToHexString(ZlibOf("AAAAAAAAA"u8.ToArray(), 18)) },
    };

    [Theory]
    [MemberData(nameof(NotAnExactStream))]
    public async Task EqualSizes_ZlibLabel_NotAnExactStream_ReadsStoredBytes(string because, string hex)
    {
        byte[] stored = Convert.FromHexString(hex);
        stored[0].Should().Be(0x78);
        await using var package = await OpenAsync(stored, Compressor.ZlibCompressionType);

        (await package.GetResourceDataAsync(package.Find(Key)!)).ToArray().Should().Equal(stored, because);
    }

    [Fact]
    public async Task EqualSizes_ZlibLabel_HeaderOtherThan78_ReadsStoredBytes()
    {
        // The same stream with CMF 0x68 (a 4K window; FLG 0xDE keeps (CMF * 256 + FLG) % 31 == 0). It is a valid
        // zlib stream of exactly MemorySize bytes, but the reader takes only CMF 0x78 as zlib on every path, as
        // legacy's format detection does (legacy_references/Sims4Tools/s4pi/Package/Compression.cs lines 49-60).
        // An entry must read the same way whether its sizes are equal or not, so this one is returned stored.
        byte[] stored = [0x68, 0xDE, .. SameLengthZlib.AsSpan(2)];
        using (var z = new ZLibStream(new MemoryStream(stored), CompressionMode.Decompress))
        {
            using var inflated = new MemoryStream();
            z.CopyTo(inflated);
            inflated.ToArray().Should().Equal(Plain, "the fixture must be a valid zlib stream");
        }

        Decompressor.TryInflateExact(stored, Plain.Length, out _).Should().BeFalse();
        await using var package = await OpenAsync(stored, Compressor.ZlibCompressionType);
        (await package.GetResourceDataAsync(package.Find(Key)!)).ToArray().Should().Equal(stored);
    }

    [Fact]
    public async Task EqualSizes_NoCompressionLabel_ZlibStream_ReadsStoredBytes()
    {
        await using var package = await OpenAsync(SameLengthZlib, Compressor.NoCompression);

        (await package.GetResourceDataAsync(package.Find(Key)!)).ToArray()
            .Should().Equal(SameLengthZlib, "the label says the chunk is stored");
    }

    [Fact]
    public async Task Save_Untouched_CopiesChunkSizesAndLabelVerbatim()
    {
        await using var package = await OpenAsync(SameLengthZlib, Compressor.ZlibCompressionType);
        (await package.GetResourceDataAsync(package.Find(Key)!)).ToArray().Should().Equal(Plain);

        using var output = new MemoryStream();
        await package.SaveToStreamAsync(output);

        output.Position = 0;
        await using var reloaded = await DbpfPackage.OpenAsync(output, leaveOpen: true);
        var entry = (ResourceIndexEntry)reloaded.Find(Key)!;
        entry.CompressionType.Should().Be(Compressor.ZlibCompressionType);
        entry.FileSize.Should().Be((uint)SameLengthZlib.Length);
        entry.MemorySize.Should().Be((uint)Plain.Length);
        output.ToArray().AsSpan((int)entry.ChunkOffset, (int)entry.FileSize).ToArray().Should().Equal(SameLengthZlib);
        (await reloaded.GetResourceDataAsync(entry)).ToArray().Should().Equal(Plain);
    }

    [Fact]
    public async Task Save_AfterReplaceWithReadData_WritesNormalEntryWithSameData()
    {
        await using var package = await OpenAsync(SameLengthZlib, Compressor.ZlibCompressionType);
        var entry = package.Find(Key)!;
        var data = (await package.GetResourceDataAsync(entry)).ToArray();
        package.ReplaceResource(entry, data);

        using var output = new MemoryStream();
        await package.SaveToStreamAsync(output);

        output.Position = 0;
        await using var reloaded = await DbpfPackage.OpenAsync(output, leaveOpen: true);
        var saved = reloaded.Find(Key)!;
        saved.MemorySize.Should().Be((uint)Plain.Length);
        // The writer keeps compressed data only when it is smaller, so an equal-size stream is never written.
        (saved.IsCompressed || saved.CompressionType == Compressor.NoCompression).Should().BeTrue();
        (await reloaded.GetResourceDataAsync(saved)).ToArray().Should().Equal(Plain);
    }

    [Fact]
    public async Task Save_AfterCompressionChangeOnly_InflatesThenWritesNormalEntry()
    {
        await using var package = await OpenAsync(SameLengthZlib, Compressor.ZlibCompressionType);
        var entry = package.Find(Key)!;
        package.SetCompression(entry, Compressor.NoCompression); // dirty without new data: re-read on save

        using var output = new MemoryStream();
        await package.SaveToStreamAsync(output);

        output.Position = 0;
        await using var reloaded = await DbpfPackage.OpenAsync(output, leaveOpen: true);
        var saved = reloaded.Find(Key)!;
        saved.CompressionType.Should().Be(Compressor.NoCompression);
        (await reloaded.GetResourceDataAsync(saved)).ToArray().Should().Equal(Plain);
    }

    [Fact]
    public async Task StoredLabelDecides_NotALabelSetSinceOpening()
    {
        await using var package = await OpenAsync(SameLengthZlib, Compressor.NoCompression);
        var entry = package.Find(Key)!;
        package.SetCompression(entry, Compressor.ZlibCompressionType);

        (await package.GetResourceDataAsync(entry)).ToArray()
            .Should().Equal(SameLengthZlib, "the chunk was stored with label 0x0000");
    }

    [Fact]
    public void TryInflateExact_RejectsTooLargeExpectedSize()
    {
        Decompressor.TryInflateExact(SameLengthZlib, PackageLimits.MaxResourceSize + 1, out var inflated)
            .Should().BeFalse();
        inflated.Should().BeNull();
    }

    [Fact]
    public void TryInflateExact_StreamWithTrailingBytes_IsRejected()
    {
        byte[] stored = [.. ZlibOf(Plain, 0), 0x00];
        Decompressor.TryInflateExact(stored, Plain.Length, out _).Should().BeFalse();
    }

    /// <summary>zlib stream of <paramref name="data"/>, zero-padded to <paramref name="padTo"/> bytes when longer.</summary>
    private static byte[] ZlibOf(byte[] data, int padTo)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(data);
        var bytes = ms.ToArray();
        if (bytes.Length >= padTo) return bytes;
        var padded = new byte[padTo];
        bytes.CopyTo(padded, 0);
        return padded;
    }
}
