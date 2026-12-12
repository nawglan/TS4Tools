using AwesomeAssertions;
using TS4Tools.Package;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// A package whose resources cannot be read: the resource is stored compressed (0x5A42) and the first two bytes of its
/// stored chunk are zero, which is neither the ZLIB nor the RefPack header, so a read throws a
/// <see cref="PackageFormatException"/>. This is the one place that makes such a fixture.
/// </summary>
internal static class DamagedPackage
{
    /// <summary>
    /// Writes a package to <paramref name="path"/> with one resource per key (400 bytes, each byte is the index of the
    /// key) and damages the resources whose index is in <paramref name="damaged"/>.
    /// </summary>
    public static async Task CreateAsync(string path, IReadOnlyList<ResourceKey> keys, params int[] damaged)
    {
        await using (var package = DbpfPackage.CreateNew())
        {
            for (var i = 0; i < keys.Count; i++)
            {
                var entry = package.AddResource(keys[i], Enumerable.Repeat((byte)i, 400).ToArray(), rejectDuplicates: false)!;
                if (damaged.Contains(i)) package.SetCompression(entry, 0x5A42);
            }
            await package.SaveAsAsync(path);
        }
        await BreakStoredHeadersAsync(path, damaged);
    }

    /// <summary>
    /// Sets the first two bytes of the stored chunk of each resource in <paramref name="indices"/> (indices into
    /// <c>Resources</c>) to zero. Each resource must be stored compressed.
    /// </summary>
    /// <returns>The offset of each damaged chunk, in the order of <paramref name="indices"/>.</returns>
    public static async Task<IReadOnlyList<uint>> BreakStoredHeadersAsync(string path, params int[] indices)
    {
        if (indices.Length == 0) return [];
        var offsets = new List<uint>();
        await using (var check = await DbpfPackage.OpenAsync(path))
        {
            foreach (var i in indices)
            {
                var entry = check.Resources[i];
                entry.FileSize.Should().BeLessThan(entry.MemorySize, "the fixture must be stored compressed");
                offsets.Add(entry.ChunkOffset);
            }
        }
        var bytes = await File.ReadAllBytesAsync(path);
        foreach (var offset in offsets)
        {
            bytes[offset] = 0;     // neither the ZLIB nor the RefPack header
            bytes[offset + 1] = 0;
        }
        await File.WriteAllBytesAsync(path, bytes);

        await using (var verify = await DbpfPackage.OpenAsync(path))
        {
            foreach (var i in indices)
            {
                var entry = verify.Resources[i];
                var read = async () => await verify.GetResourceDataAsync(entry);
                await read.Should().ThrowAsync<PackageFormatException>(
                    "the fixture must be unreadable: if the reader now repairs a zeroed header, this fixture no longer damages a resource and must change");
            }
        }
        return offsets;
    }
}
