using AwesomeAssertions;
using TS4Tools.Compression;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// <see cref="DbpfPackage.AddStoredCopy"/>: an entry of a new package that takes the stored chunk of an entry of
/// another package file as it is (used by <c>ts4tools pack</c> for the resources that <c>unpack --type</c> did not
/// write).
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 418-424: s4pe imports a resource of another
///   package as its decompressed data, and the save compresses it again (s4pi/Package/Package.cs lines 559-573).
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 574-583: a clean chunk of the own file is
///   copied as it is. The stored copy does the same for a chunk of another file (a planned difference from legacy
///   import, which keeps RefPack chunks that no compressor can write again).
/// </summary>
public sealed class StoredCopyTests : IDisposable
{
    private const uint TypeA = 0x220557DA;
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ts4tools-tests-" + Guid.NewGuid().ToString("N"));

    public StoredCopyTests() => Directory.CreateDirectory(_tempDir);

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // RefPack chunk: type byte 0x10, marker 0xFB, 3-byte BE size (8), plain-text run 0xE1 (8 literals), end marker 0xFC.
    private static readonly byte[] RefPackPlain = "REFPACK!"u8.ToArray();
    private static readonly byte[] RefPackStored = [0x10, 0xFB, 0x00, 0x00, 0x08, 0xE1, .. RefPackPlain, 0xFC];

    private string WriteSource()
    {
        byte[] zlibPlain = Enumerable.Range(0, 3000).Select(i => (byte)(i % 4)).ToArray();
        var (zlibStored, _) = Compressor.Compress(zlibPlain);
        byte[] bytes = PackageSaveFidelityTests.BuildRawPackage(
        [
            (new ResourceKey(TypeA, 1, 10), RefPackStored, (uint)RefPackPlain.Length, 0xFFFF),
            (new ResourceKey(TypeA, 2, 20), zlibStored, (uint)zlibPlain.Length, Compressor.ZlibCompressionType),
            (new ResourceKey(TypeA, 3, 30), [1, 2, 3], 3, Compressor.NoCompression),
        ]);
        string path = Path.Combine(_tempDir, "source.package");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public async Task Save_KeepsStoredBytesLabelsAndUnknown2()
    {
        string sourcePath = WriteSource();
        await using var source = await DbpfPackage.OpenAsync(sourcePath);
        using var target = DbpfPackage.CreateNew();
        // In reverse order, to show that the copy takes the place that the caller gives it.
        for (int i = source.ResourceCount - 1; i >= 0; i--)
            target.AddStoredCopy(source, source.Resources[i]);
        string outPath = Path.Combine(_tempDir, "out.package");
        await target.SaveAsAsync(outPath);

        await using var result = await DbpfPackage.OpenAsync(outPath);
        result.ResourceCount.Should().Be(3);
        byte[] outBytes = await File.ReadAllBytesAsync(outPath);
        byte[] srcBytes = await File.ReadAllBytesAsync(sourcePath);
        for (int i = 0; i < 3; i++)
        {
            var copy = (ResourceIndexEntry)result.Resources[i];
            var original = (ResourceIndexEntry)source.Resources[2 - i];
            copy.Key.Should().Be(original.Key);
            copy.CompressionType.Should().Be(original.CompressionType);
            copy.FileSize.Should().Be(original.FileSize);
            copy.MemorySize.Should().Be(original.MemorySize);
            copy.Unknown2.Should().Be(original.Unknown2);
            outBytes.AsSpan((int)copy.ChunkOffset, (int)copy.FileSize).ToArray()
                .Should().Equal(srcBytes.AsSpan((int)original.ChunkOffset, (int)original.FileSize).ToArray());
            (await result.GetResourceDataAsync(copy)).ToArray()
                .Should().Equal((await source.GetResourceDataAsync(original)).ToArray());
        }
        result.Resources[2].CompressionType.Should().Be(0xFFFF);
    }

    [Fact]
    public async Task Read_BeforeSave_ReadsTheSourceFile()
    {
        await using var source = await DbpfPackage.OpenAsync(WriteSource());
        using var target = DbpfPackage.CreateNew();
        var copy = target.AddStoredCopy(source, source.Resources[0]);

        (await target.GetResourceDataAsync(copy)).ToArray().Should().Equal(RefPackPlain);
        target.IsDirty.Should().BeTrue();
    }

    [Fact]
    public async Task SetCompression_OnACopy_EncodesTheDataOfTheSource()
    {
        await using var source = await DbpfPackage.OpenAsync(WriteSource());
        using var target = DbpfPackage.CreateNew();
        var copy = target.AddStoredCopy(source, source.Resources[0]);
        target.SetCompression(copy, Compressor.NoCompression);
        string outPath = Path.Combine(_tempDir, "stored.package");
        await target.SaveAsAsync(outPath);

        await using var result = await DbpfPackage.OpenAsync(outPath);
        result.Resources[0].CompressionType.Should().Be(Compressor.NoCompression);
        (await result.GetResourceDataAsync(result.Resources[0])).ToArray().Should().Equal(RefPackPlain);
    }

    [Fact]
    public async Task AddStoredCopy_ToAPackageWithAFile_IsRefused()
    {
        string sourcePath = WriteSource();
        string otherPath = Path.Combine(_tempDir, "other.package");
        File.Copy(sourcePath, otherPath);
        await using var source = await DbpfPackage.OpenAsync(sourcePath);
        await using var other = await DbpfPackage.OpenAsync(otherPath, readWrite: true);

        var act = () => other.AddStoredCopy(source, source.Resources[0]);
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task AddStoredCopy_OfAnEntryChangedInMemory_IsRefused()
    {
        string sourcePath = WriteSource();
        await using var source = await DbpfPackage.OpenAsync(sourcePath, readWrite: true);
        source.ReplaceResource(source.Resources[0], new byte[] { 9 });
        using var target = DbpfPackage.CreateNew();

        var act = () => target.AddStoredCopy(source, source.Resources[0]);
        act.Should().Throw<ArgumentException>();
    }
    [Fact]
    public async Task Save_WhenTheSourceIsClosed_ThrowsStoredCopyReadException()
    {
        var source = await DbpfPackage.OpenAsync(WriteSource());
        using var target = DbpfPackage.CreateNew();
        target.AddStoredCopy(source, source.Resources[1]);
        await source.DisposeAsync();

        var act = async () => await target.SaveToStreamAsync(new MemoryStream());
        (await act.Should().ThrowAsync<StoredCopyReadException>()).Which.Key.Should().Be(new ResourceKey(TypeA, 2, 20));
    }

    [Fact]
    public async Task Save_WhenTheSourceWasCut_ThrowsStoredCopyReadException()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("the package file is open, and Windows does not let another handle cut it");
            return;
        }
        string sourcePath = WriteSource();
        await using var source = await DbpfPackage.OpenAsync(sourcePath);
        using var target = DbpfPackage.CreateNew();
        target.AddStoredCopy(source, source.Resources[1]);
        await using (var cut = new FileStream(sourcePath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            cut.SetLength(PackageLimits.HeaderSize);

        var act = async () => await target.SaveToStreamAsync(new MemoryStream());
        (await act.Should().ThrowAsync<StoredCopyReadException>()).WithInnerException<PackageFormatException>();
    }
}
