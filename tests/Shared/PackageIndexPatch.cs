using TS4Tools.Package;

namespace TS4Tools.TestShared;

/// <summary>
/// Makes a package file with a damaged index entry, for tests of how a read meets it. One copy, linked into the Core
/// and UI tests.
/// </summary>
internal static class PackageIndexPatch
{
    /// <summary>A saved package with one resource whose index entry claims <paramref name="fileSize"/> stored bytes.</summary>
    public static async Task<byte[]> WithFileSizeAsync(ResourceKey key, byte[] data, uint fileSize)
    {
        var dir = Path.Combine(Path.GetTempPath(), "ts4tools-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "a.package");
            using (var created = DbpfPackage.CreateNew())
            {
                created.AddResource(key, data);
                await created.SaveAsAsync(path);
            }
            int indexPosition;
            await using (var opened = await DbpfPackage.OpenAsync(path))
                indexPosition = opened.HeaderIndexPosition;
            var bytes = await File.ReadAllBytesAsync(path);

            // The index starts with its flags. Each of the low three bits moves one field (type, group, high half of
            // the instance) from the entry into the header of the index.
            uint flags = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(indexPosition));
            int inHeader = (int)((flags & 1) + ((flags >> 1) & 1) + ((flags >> 2) & 1));
            int entry = indexPosition + 4 + inHeader * 4;
            int fileSizeAt = entry + (3 - inHeader) * 4 + 4 + 4;   // the fields before it, the low half of the instance, the offset
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fileSizeAt), 0x80000000u | fileSize);
            return bytes;
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
