using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests for <see cref="DbpfPackage"/>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs
/// - DBPF (Database Packed File) format specification:
///   - Magic: "DBPF" (0x46504244 little-endian)
///   - Major Version: 2 (uint32)
///   - Minor Version: 1 (uint32)
///   - Header size: 96 bytes
///   - Index position: stored at offset 64 (uint32)
///   - Index count: at offset 36 (int32)
///   - Index size: at offset 44 (int32)
/// - The 4GB limit is due to 32-bit offsets in the index
/// - Resource index entry size varies based on index type flags:
///   - Full entry: 32 bytes (Type, Group, InstanceHigh, InstanceLow, ChunkOffset, FileSize, MemSize, Compressed, Unknown2)
///   - Optimized: shared Type/Group/InstanceHigh in header
/// - FileSize bit 31 is always set (mask with 0x7FFFFFFF)
/// </summary>
public class DbpfPackageTests
{
    [Fact]
    public void CreateNew_CreatesEmptyPackage()
    {
        using var package = DbpfPackage.CreateNew();

        package.ResourceCount.Should().Be(0);
        package.IsDirty.Should().BeFalse();
        package.IsReadOnly.Should().BeFalse();
        package.MajorVersion.Should().Be(2);
        package.MinorVersion.Should().Be(1);
    }

    [Fact]
    public void AddResource_IncreasesCount()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(0x00B2D882, 0, 0x00000000001234FF);
        var data = new byte[] { 1, 2, 3, 4, 5 };

        var entry = package.AddResource(key, data);

        entry.Should().NotBeNull();
        package.ResourceCount.Should().Be(1);
        package.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void AddResource_DuplicateKey_ReturnsNull()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(1, 2, 3);
        var data = new byte[] { 1, 2, 3 };

        package.AddResource(key, data);
        var duplicate = package.AddResource(key, data);

        duplicate.Should().BeNull();
        package.ResourceCount.Should().Be(1);
    }

    [Fact]
    public void AddResource_DuplicateKeyAllowed_AddsEntry()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(1, 2, 3);
        var data = new byte[] { 1, 2, 3 };

        package.AddResource(key, data);
        var second = package.AddResource(key, data, rejectDuplicates: false);

        second.Should().NotBeNull();
        package.ResourceCount.Should().Be(2);
    }

    [Fact]
    public void Find_ExistingKey_ReturnsEntry()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(1, 2, 3);
        package.AddResource(key, new byte[] { 1, 2, 3 });

        var found = package.Find(key);

        found.Should().NotBeNull();
        found!.Key.Should().Be(key);
    }

    [Fact]
    public void Find_NonExistingKey_ReturnsNull()
    {
        using var package = DbpfPackage.CreateNew();

        var found = package.Find(new ResourceKey(1, 2, 3));

        found.Should().BeNull();
    }

    [Fact]
    public async Task GetResourceDataAsync_ReturnsData()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(1, 2, 3);
        var data = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF };
        var entry = package.AddResource(key, data);

        var retrieved = await package.GetResourceDataAsync(entry!);

        retrieved.ToArray().Should().BeEquivalentTo(data);
    }

    [Fact]
    public void DeleteResource_MarksAsDeleted()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(1, 2, 3);
        var entry = package.AddResource(key, new byte[] { 1, 2, 3 });

        package.DeleteResource(entry!);
        var found = package.Find(key);

        found.Should().BeNull(); // Deleted resources are not found
    }

    [Fact]
    public void ReplaceResource_UpdatesData()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(1, 2, 3);
        var entry = package.AddResource(key, new byte[] { 1, 2, 3 });
        var newData = new byte[] { 4, 5, 6, 7 };

        package.ReplaceResource(entry!, newData);

        entry!.MemorySize.Should().Be(4);
    }

    [Fact]
    public async Task SaveAndReload_PreservesData()
    {
        var key = new ResourceKey(0x00B2D882, 0x00000001, 0x00000000FFFFFFFF);
        var data = new byte[] { 0x48, 0x65, 0x6C, 0x6C, 0x6F }; // "Hello"

        using var stream = new MemoryStream();

        // Create and save
        using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(key, data);
            await package.SaveToStreamAsync(stream);
        }

        // Reload
        stream.Position = 0;
        await using var reloaded = await DbpfPackage.OpenAsync(stream, leaveOpen: true);

        reloaded.ResourceCount.Should().Be(1);
        var entry = reloaded.Find(key);
        entry.Should().NotBeNull();

        var retrievedData = await reloaded.GetResourceDataAsync(entry!);
        retrievedData.ToArray().Should().BeEquivalentTo(data);
    }

    [Fact]
    public async Task SaveAndReload_WithMultipleResources_PreservesAll()
    {
        var resources = new Dictionary<ResourceKey, byte[]>
        {
            { new ResourceKey(1, 0, 100), new byte[] { 1, 2, 3 } },
            { new ResourceKey(1, 0, 200), new byte[] { 4, 5, 6, 7 } },
            { new ResourceKey(2, 1, 100), new byte[] { 8, 9 } },
            { new ResourceKey(3, 2, 300), GenerateTestData(1000) }, // Larger to test compression
        };

        using var stream = new MemoryStream();

        // Create and save
        using (var package = DbpfPackage.CreateNew())
        {
            foreach (var (key, data) in resources)
            {
                package.AddResource(key, data);
            }
            await package.SaveToStreamAsync(stream);
        }

        // Reload and verify
        stream.Position = 0;
        await using var reloaded = await DbpfPackage.OpenAsync(stream, leaveOpen: true);

        reloaded.ResourceCount.Should().Be(resources.Count);

        foreach (var (key, expectedData) in resources)
        {
            var entry = reloaded.Find(key);
            entry.Should().NotBeNull($"Resource {key} should exist");

            var actualData = await reloaded.GetResourceDataAsync(entry!);
            actualData.ToArray().Should().BeEquivalentTo(expectedData);
        }
    }

    [Fact]
    public async Task OpenAsync_InvalidMagic_ThrowsException()
    {
        var badData = new byte[96];
        Array.Fill(badData, (byte)0xFF);

        using var stream = new MemoryStream(badData);

        var act = async () => await DbpfPackage.OpenAsync(stream);

        await act.Should().ThrowAsync<PackageFormatException>()
            .WithMessage("*magic*");
    }

    [Fact]
    public async Task OpenAsync_TruncatedHeader_ThrowsException()
    {
        var shortData = new byte[50]; // Less than 96-byte header

        using var stream = new MemoryStream(shortData);

        var act = async () => await DbpfPackage.OpenAsync(stream);

        await act.Should().ThrowAsync<PackageFormatException>()
            .WithMessage("*end of file*header*");
    }

    [Fact]
    public async Task OpenAsync_OversizedIndexSize_ThrowsPackageFormatException()
    {
        // Create a package header with an invalid index size (> MaxResourceSize)
        var header = CreateHeaderWithIndexSize(PackageLimits.MaxResourceSize + 1, indexCount: 1);
        using var stream = new MemoryStream(header);

        var act = async () => await DbpfPackage.OpenAsync(stream);

        await act.Should().ThrowAsync<PackageFormatException>()
            .WithMessage("*index size*");
    }

    [Fact]
    public async Task OpenAsync_IndexSizeExceedsFileLength_ThrowsPackageFormatException()
    {
        // Create a package header where index size claims more bytes than file contains
        // Header is 96 bytes, index position is at 96, but we claim 1000 bytes
        var header = CreateHeaderWithIndexSize(1000, indexCount: 1);
        using var stream = new MemoryStream(header);

        var act = async () => await DbpfPackage.OpenAsync(stream);

        await act.Should().ThrowAsync<PackageFormatException>()
            .WithMessage("*exceeds*");
    }

    private static byte[] GenerateTestData(int size)
    {
        var data = new byte[size];
        // Fill with repeating pattern (good for compression)
        for (int i = 0; i < size; i++)
        {
            data[i] = (byte)(i % 256);
        }
        return data;
    }

    /// <summary>
    /// Creates a valid DBPF header with a specified index size for testing validation.
    /// </summary>
    private static byte[] CreateHeaderWithIndexSize(int indexSize, int indexCount)
    {
        var header = new byte[PackageLimits.HeaderSize];

        // DBPF magic
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0), PackageLimits.Magic);

        // Version 2.1
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), 1);

        // Index count at offset 36
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(36), indexCount);

        // Index size at offset 44
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(44), indexSize);

        // Index type flags at offset 60
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(60), 3);

        // Index position at offset 64 (right after header)
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(64), PackageLimits.HeaderSize);

        return header;
    }

    private sealed class ForeignEntry : IResourceIndexEntry
    {
        public ResourceKey Key => default;
        public uint ChunkOffset => 0;
        public uint FileSize => 0;
        public uint MemorySize => 0;
        public bool IsCompressed => false;
        public ushort CompressionType => 0;
        public bool IsDeleted => false;
    }

    [Fact]
    public async Task IsChangedInMemory_FollowsReadReplaceAddAndSave()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ts4tools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "a.package");
            var key1 = new ResourceKey(0x220557DA, 0, 1);
            var key2 = new ResourceKey(0x220557DA, 0, 2);
            var key3 = new ResourceKey(0x220557DA, 0, 3);
            using (var created = DbpfPackage.CreateNew())
            {
                created.AddResource(key1, new byte[] { 1, 2, 3 });
                created.AddResource(key2, new byte[] { 4, 5, 6 });
                await created.SaveAsAsync(path);
            }

            await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
            var first = package.Find(key1)!;
            var second = package.Find(key2)!;
            package.IsChangedInMemory(first).Should().BeFalse();
            package.IsChangedInMemory(second).Should().BeFalse();

            package.ReplaceResource(first, new byte[] { 9, 9 });
            var added = package.AddResource(key3, new byte[] { 7 })!;
            package.IsChangedInMemory(first).Should().BeTrue();
            package.IsChangedInMemory(second).Should().BeFalse();
            package.IsChangedInMemory(added).Should().BeTrue();

            // A save re-reads the index, so the entries are new objects: ask for them again by key.
            await package.SaveAsync();
            package.IsChangedInMemory(package.Find(key1)!).Should().BeFalse();
            package.IsChangedInMemory(package.Find(key2)!).Should().BeFalse();
            package.IsChangedInMemory(package.Find(key3)!).Should().BeFalse();
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public async Task IsChangedInMemory_FollowsReadReplaceAddKeyChangeCompressionDeleteAndSave()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ts4tools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "a.package");
            var key1 = new ResourceKey(0x220557DA, 0, 1);
            var key2 = new ResourceKey(0x220557DA, 0, 2);
            var key3 = new ResourceKey(0x220557DA, 0, 3);
            var key4 = new ResourceKey(0x220557DA, 0, 4);
            var key5 = new ResourceKey(0x220557DA, 0, 5);
            var moved = new ResourceKey(0x220557DA, 9, 99);
            using (var created = DbpfPackage.CreateNew())
            {
                foreach (var key in new[] { key1, key2, key3, key4 })
                    created.AddResource(key, new byte[] { 1, 2, 3 });
                await created.SaveAsAsync(path);
            }

            await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
            var replaced = package.Find(key1)!;
            var rekeyed = package.Find(key2)!;
            var compressed = package.Find(key3)!;
            var deleted = package.Find(key4)!;
            package.IsChangedInMemory(replaced).Should().BeFalse();
            package.IsChangedInMemory(rekeyed).Should().BeFalse();

            package.ReplaceResource(replaced, new byte[] { 9, 9 });
            var added = package.AddResource(key5, new byte[] { 7 })!;
            package.IsChangedInMemory(replaced).Should().BeTrue();
            package.IsChangedInMemory(added).Should().BeTrue();

            ((IMutableResourceIndexEntry)rekeyed).Key = moved;
            package.IsChangedInMemory(rekeyed).Should().BeTrue();
            ((IMutableResourceIndexEntry)rekeyed).Key = key2;
            package.IsChangedInMemory(rekeyed).Should().BeFalse();

            package.SetCompression(compressed, 0x5A42);
            package.IsChangedInMemory(compressed).Should().BeFalse();
            package.DeleteResource(deleted);
            package.IsChangedInMemory(deleted).Should().BeFalse();

            await package.SaveAsync();
            foreach (var key in new[] { key1, key2, key3, key5 })
                package.IsChangedInMemory(package.Find(key)!).Should().BeFalse();
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void IsChangedInMemory_ThrowsForAnEntryThatIsNotFromThisPackageType()
    {
        using var package = DbpfPackage.CreateNew();
        var act = () => package.IsChangedInMemory(new ForeignEntry());
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task GetResourceDataAsync_EntryBeyondTheEndOfTheFile_FailsBeforeItAllocatesTheData()
    {
        // A damaged index entry that claims 90 MiB of data in a small file. The read allocated the zero-filled buffer
        // before it checked the length of the file: 90 MiB of memory and time on the thread of the caller for
        // nothing (review of issue 268, where the application reads names in the background).
        var key = new ResourceKey(0x03B33DDF, 0, 1);
        var bytes = await PackageIndexPatch.WithFileSizeAsync(key, "<I n=\"x\" />"u8.ToArray(), 90u * 1024 * 1024);
        await using var package = await DbpfPackage.OpenAsync(new MemoryStream(bytes));
        var entry = package.Resources.Single();
        entry.FileSize.Should().Be(90u * 1024 * 1024);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var read = package.GetResourceDataAsync(entry).AsTask();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await read.Invoking(async t => await t).Should().ThrowAsync<PackageFormatException>().WithMessage("*beyond end of file*");
        allocated.Should().BeLessThan(1024 * 1024);
    }

    [Fact]
    public async Task OpenFileStamp_GivesTheStampOfTheOpenFile_AlsoAfterASaveInPlace()
    {
        // Review of issue 268: the name read of the application bounds its reads by this length.
        using (var inMemory = DbpfPackage.CreateNew())
            inMemory.OpenFileStamp().Should().BeNull("a package with no file has no stamp");

        string dir = Path.Combine(Path.GetTempPath(), "ts4tools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "a.package");
            using (var created = DbpfPackage.CreateNew())
            {
                created.AddResource(new ResourceKey(0x03B33DDF, 0, 1), "<I n=\"x\" />"u8.ToArray());
                await created.SaveAsAsync(path);
            }
            await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
            package.OpenFileStamp()!.Value.Length.Should().Be(new FileInfo(path).Length);

            package.AddResource(new ResourceKey(0x03B33DDF, 0, 2), new byte[10_000]);
            await package.SaveAsync();
            package.OpenFileStamp()!.Value.Length.Should().Be(new FileInfo(path).Length).And.BeGreaterThan(10_000);
            await package.DisposeAsync();
            package.Invoking(p => p.OpenFileStamp()).Should().Throw<ObjectDisposedException>();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void HasDataInMemory_IsTrueOnlyForDataHeldInMemory_AndChecksItsArgument()
    {
        using var package = DbpfPackage.CreateNew();
        var added = package.AddResource(new ResourceKey(0x03B33DDF, 0, 1), "<I n=\"x\" />"u8.ToArray())!;
        package.HasDataInMemory(added).Should().BeTrue();
        package.Invoking(p => p.HasDataInMemory(null!)).Should().Throw<ArgumentNullException>();
        package.Invoking(p => p.HasDataInMemory(new ForeignEntry())).Should().Throw<ArgumentException>();
        package.Dispose();
        package.Invoking(p => p.HasDataInMemory(added)).Should().Throw<ObjectDisposedException>();
    }
}
