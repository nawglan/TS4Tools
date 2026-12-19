using TS4Tools.Package;

namespace TS4Tools.TestShared;

/// <summary>
/// Changes the index entries of a saved package file, for tests of how a read meets a damaged or crafted entry. One
/// copy, linked into the Core and UI tests.
/// </summary>
internal static class PackageIndexPatch
{
    /// <summary>The fields of an index entry that a patch can change.</summary>
    public readonly record struct EntryFields(uint ChunkOffset, uint FileSize, uint MemorySize, ushort Compression);

    /// <summary>The fields of entry <paramref name="entry"/> (in index order) of the package file in <paramref name="package"/>.</summary>
    public static EntryFields ReadEntry(byte[] package, int entry)
    {
        int at = FieldsOf(package, entry);
        return new EntryFields(
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(at)),
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(at + 4)) & 0x7FFFFFFFu,
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(at + 8)),
            System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(package.AsSpan(at + 12)));
    }

    /// <summary>Writes the chunk offset, the sizes and the compression of entry <paramref name="entry"/> (in index order).</summary>
    public static void WriteEntry(byte[] package, int entry, EntryFields fields)
    {
        int at = FieldsOf(package, entry);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(package.AsSpan(at), fields.ChunkOffset);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(package.AsSpan(at + 4), 0x80000000u | fields.FileSize);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(package.AsSpan(at + 8), fields.MemorySize);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(package.AsSpan(at + 12), fields.Compression);
    }

    /// <summary>
    /// The position of the chunk offset of entry <paramref name="entry"/>. The header gives the index position (at
    /// 64, or at 40 when that is zero). The index starts with its flags. Each of the low three bits moves one field
    /// (type, group, high half of the instance) from the entry into the header of the index. An entry ends with the
    /// low half of the instance, the chunk offset, the stored size (bit 31 set), the size and the compression.
    /// </summary>
    private static int FieldsOf(byte[] package, int entry)
    {
        int index = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(package.AsSpan(64));
        if (index == 0) index = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(package.AsSpan(40));
        uint flags = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(package.AsSpan(index));
        int inHeader = (int)((flags & 1) + ((flags >> 1) & 1) + ((flags >> 2) & 1));
        int entrySize = 32 - 4 * inHeader;
        int first = index + 4 + inHeader * 4;
        return first + entry * entrySize + (3 - inHeader) * 4 + 4;
    }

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
            var bytes = await File.ReadAllBytesAsync(path);
            WriteEntry(bytes, 0, ReadEntry(bytes, 0) with { FileSize = fileSize });
            return bytes;
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
