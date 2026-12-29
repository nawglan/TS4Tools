namespace TS4Tools.Wrappers.MeshChunks;

/// <summary>
/// Represents a triangle face with three vertex indices.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 931-995;
/// legacy_references/TS4MorphMaker/src/GEOM.cs lines 2736-2777 (Face: 1-, 2- or 4-byte indices)
/// </summary>
/// <remarks>
/// Planned difference from legacy: s4pi stores each index as a <see cref="ushort"/>, because its reader takes only
/// 2-byte face indices. TS4 MorphMaker reads and writes 1-, 2- and 4-byte indices and keeps each index as a
/// <see cref="uint"/>, and it wins where the two references disagree and no game data decides (every game and sample
/// mod GEOM of December 2026 uses 2-byte indices). So each index is a <see cref="uint"/> here, and a 4-byte index above
/// 65,535 keeps its value.
/// </remarks>
public readonly struct GeomFace : IEquatable<GeomFace>
{
    /// <summary>Size in bytes of a face with 2-byte indices (3 x 2 = 6 bytes), the size of every game GEOM.</summary>
    public const int Size = 6;

    /// <summary>Index of the first vertex.</summary>
    public uint VertexIndex0 { get; }

    /// <summary>Index of the second vertex.</summary>
    public uint VertexIndex1 { get; }

    /// <summary>Index of the third vertex.</summary>
    public uint VertexIndex2 { get; }

    /// <summary>
    /// Creates a new face with the specified vertex indices.
    /// </summary>
    public GeomFace(uint v0, uint v1, uint v2)
    {
        VertexIndex0 = v0;
        VertexIndex1 = v1;
        VertexIndex2 = v2;
    }

    /// <summary>
    /// Reads a face with 2-byte indices from the span.
    /// Source: GEOM.cs Face.Parse lines 953-959
    /// </summary>
    public static GeomFace Read(ReadOnlySpan<byte> data, ref int position) => Read(data, ref position, 2);

    /// <summary>
    /// Reads a face whose indices have <paramref name="indexSize"/> bytes each (1, 2 or 4).
    /// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2736-2756
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is not 1, 2 or 4.</exception>
    public static GeomFace Read(ReadOnlySpan<byte> data, ref int position, int indexSize)
    {
        GeomFaceIndexSize.Check(indexSize);
        var face = new GeomFace(
            ReadIndex(data, position, indexSize),
            ReadIndex(data, position + indexSize, indexSize),
            ReadIndex(data, position + (2 * indexSize), indexSize));
        position += 3 * indexSize;
        return face;
    }

    private static uint ReadIndex(ReadOnlySpan<byte> data, int position, int indexSize) => indexSize switch
    {
        1 => data[position],
        2 => BinaryPrimitives.ReadUInt16LittleEndian(data[position..]),
        _ => BinaryPrimitives.ReadUInt32LittleEndian(data[position..]),
    };

    /// <summary>
    /// Writes the face with 2-byte indices.
    /// Source: GEOM.cs Face.UnParse lines 960-966
    /// </summary>
    /// <exception cref="InvalidOperationException">An index is above 65,535.</exception>
    public void Write(BinaryWriter writer) => Write(writer, 2);

    /// <summary>
    /// Writes the face with indices of <paramref name="indexSize"/> bytes each (1, 2 or 4).
    /// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2757-2777
    /// </summary>
    /// <remarks>
    /// Planned difference from TS4 MorphMaker: its writer casts an index that does not fit the size, so the file holds
    /// another index than the face. This writer refuses such an index, because the reader would read another face
    /// (DECISIONS.md D-0025).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The size is not 1, 2 or 4.</exception>
    /// <exception cref="InvalidOperationException">An index does not fit in <paramref name="indexSize"/> bytes.</exception>
    public void Write(BinaryWriter writer, int indexSize)
    {
        GeomFaceIndexSize.Check(indexSize);
        uint max = GeomFaceIndexSize.MaxIndex(indexSize);
        // The way out names only a step that works. A larger size than 2 is kept only (DECISIONS.md D-0026), and
        // GeomFaceList has no command that removes a face. A 4-byte index always fits, so indexSize is 1 or 2 here.
        if (VertexIndex0 > max || VertexIndex1 > max || VertexIndex2 > max)
            throw new InvalidOperationException(
                $"GEOM face {this} has an index above {max}, the largest that {indexSize}-byte face indices store. " +
                (indexSize == 1
                    ? $"Set GeomBlock.FaceIndexSize to 2, which stores an index up to {ushort.MaxValue}."
                    : "Only a block that was loaded with 4-byte face indices, in a GEOM that was loaded with them, stores a larger index: set GeomBlock.FaceIndexSize back to 4 there. " +
                      "For every other block, load the resource again, because a face cannot be removed: do not add such a face, and do not put a block that holds one into a GEOM that was not loaded with 4-byte indices."));
        WriteIndex(writer, VertexIndex0, indexSize);
        WriteIndex(writer, VertexIndex1, indexSize);
        WriteIndex(writer, VertexIndex2, indexSize);
    }

    private static void WriteIndex(BinaryWriter writer, uint index, int indexSize)
    {
        switch (indexSize)
        {
            case 1: writer.Write((byte)index); break;
            case 2: writer.Write((ushort)index); break;
            default: writer.Write(index); break;
        }
    }

    /// <summary>
    /// Compares this face with another for equality.
    /// </summary>
    public bool Equals(GeomFace other)
    {
        return VertexIndex0 == other.VertexIndex0
            && VertexIndex1 == other.VertexIndex1
            && VertexIndex2 == other.VertexIndex2;
    }

    /// <summary>
    /// Compares this face with an object for equality.
    /// </summary>
    public override bool Equals(object? obj) => obj is GeomFace other && Equals(other);

    /// <summary>
    /// Gets a hash code for this face.
    /// </summary>
    public override int GetHashCode() =>
        HashCode.Combine(VertexIndex0, VertexIndex1, VertexIndex2);

    /// <summary>
    /// Compares two faces for equality.
    /// </summary>
    public static bool operator ==(GeomFace left, GeomFace right) => left.Equals(right);

    /// <summary>
    /// Compares two faces for inequality.
    /// </summary>
    public static bool operator !=(GeomFace left, GeomFace right) => !left.Equals(right);

    /// <summary>
    /// Returns a string representation of this face.
    /// </summary>
    public override string ToString() => $"Face({VertexIndex0}, {VertexIndex1}, {VertexIndex2})";
}

/// <summary>
/// A list of faces in a GEOM block.
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs lines 996-1010
/// </summary>
public sealed class GeomFaceList
{
    private readonly List<GeomFace> _faces = [];

    /// <summary>The faces in this list.</summary>
    public IReadOnlyList<GeomFace> Faces => _faces;

    /// <summary>Number of faces.</summary>
    public int Count => _faces.Count;

    /// <summary>
    /// Creates an empty face list.
    /// </summary>
    public GeomFaceList()
    {
    }

    /// <summary>
    /// Creates a face list from existing faces.
    /// </summary>
    public GeomFaceList(IEnumerable<GeomFace> faces)
    {
        _faces.AddRange(faces);
    }

    /// <summary>
    /// Reads the face list with 2-byte indices from the span.
    /// Note: The count in the file is the number of indices (faces * 3), not the number of faces.
    /// Source: GEOM.cs FaceList.ReadCount line 1004
    /// </summary>
    public static GeomFaceList Read(ReadOnlySpan<byte> data, ref int position) => Read(data, ref position, 2);

    /// <summary>
    /// Reads the face list whose indices have <paramref name="indexSize"/> bytes each (1, 2 or 4).
    /// Note: The count in the file is the number of indices (faces * 3), not the number of faces.
    /// Source: GEOM.cs FaceList.ReadCount line 1004; legacy_references/TS4MorphMaker/src/GEOM.cs lines 1331-1336
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is not 1, 2 or 4.</exception>
    public static GeomFaceList Read(ReadOnlySpan<byte> data, ref int position, int indexSize)
    {
        GeomFaceIndexSize.Check(indexSize);

        // Read the index count (number of face indices, which is faces * 3), checked against the bytes that remain
        int indexCount = GeomReadGuard.ReadCount(data, ref position, indexSize, "face index");
        // Planned difference from legacy: s4pi (GEOM.cs line 1004) reads count / 3 faces with no check, so one or two
        // indices that do not make a face stay in the stream and are read as the next field, and the writer then stores
        // count * 3 (line 1006), which drops them. This reader refuses such a count, because no read of it is right
        // and a save would change the data. TS4 MorphMaker (GEOM.cs lines 1332-1336) reads count / 3 faces too and
        // writes the count back, so the indices that do not make a face are read as the next field there as well. No
        // game or sample mod GEOM has such a count (a scan of both reads every GEOM).
        if (indexCount % 3 != 0)
            throw new InvalidDataException($"Invalid GEOM face index count: {indexCount} is not a multiple of 3");

        int faceCount = indexCount / 3;

        var list = new GeomFaceList();
        for (int i = 0; i < faceCount; i++)
        {
            list._faces.Add(GeomFace.Read(data, ref position, indexSize));
        }

        return list;
    }

    /// <summary>
    /// Writes the face list with 2-byte indices.
    /// Note: The count written is the number of indices (faces * 3), not the number of faces.
    /// Source: GEOM.cs FaceList.WriteCount line 1006
    /// </summary>
    /// <exception cref="InvalidOperationException">An index is above 65,535.</exception>
    public void Write(BinaryWriter writer) => Write(writer, 2);

    /// <summary>
    /// Writes the face list with indices of <paramref name="indexSize"/> bytes each (1, 2 or 4).
    /// Note: The count written is the number of indices (faces * 3), not the number of faces.
    /// Source: GEOM.cs FaceList.WriteCount line 1006; legacy_references/TS4MorphMaker/src/GEOM.cs lines 1485-1489
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is not 1, 2 or 4.</exception>
    /// <exception cref="InvalidOperationException">An index does not fit in <paramref name="indexSize"/> bytes.</exception>
    public void Write(BinaryWriter writer, int indexSize)
    {
        GeomFaceIndexSize.Check(indexSize);

        // Write the index count (number of face indices, which is faces * 3)
        writer.Write(_faces.Count * 3);

        foreach (var face in _faces)
        {
            face.Write(writer, indexSize);
        }
    }

    /// <summary>
    /// Gets a face by index.
    /// </summary>
    public GeomFace this[int index] => _faces[index];

    /// <summary>
    /// Adds a face to the list.
    /// </summary>
    public void Add(GeomFace face) => _faces.Add(face);
}

/// <summary>
/// The sizes of a GEOM face index that the reader and the writer take.
/// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 2736-2777 (Face reads and writes 1, 2 and 4 bytes)
/// </summary>
internal static class GeomFaceIndexSize
{
    /// <summary>
    /// The size that <see cref="GeomBlock.FaceIndexSize"/> accepts for every block: the size of all game GEOM and of
    /// a GEOM that TS4 MorphMaker makes (legacy_references/TS4MorphMaker/src/GEOM.cs line 1122).
    /// </summary>
    public const byte Allowed = 2;

    /// <summary>Whether <paramref name="size"/> is 1, 2 or 4.</summary>
    public static bool IsValid(int size) => size is 1 or 2 or 4;

    /// <summary>The largest index that <paramref name="size"/> bytes store.</summary>
    public static uint MaxIndex(int size) => size switch
    {
        1 => byte.MaxValue,
        2 => ushort.MaxValue,
        _ => uint.MaxValue,
    };

    /// <summary>
    /// The message for a kept-only size (1 or 4) that a block or a GEOM was not loaded with (DECISIONS.md D-0026). The
    /// setter of <see cref="GeomBlock.FaceIndexSize"/> refuses by the size that the block was loaded with
    /// (<paramref name="block"/> true), and the writer of <see cref="RcolResource"/> by the size that the GEOM was
    /// loaded with. Both use this text, so that a search finds one text.
    /// </summary>
    public static string KeptOnlyMessage(byte size, bool block) =>
        $"GEOM: FaceIndexSize is {size}. All GEOM resources of the game have face index size 2, and TS4 MorphMaker makes size 2. " +
        (block
            ? $"A block takes size {size} only when it was loaded with it, and size {size} is written only for a GEOM that was loaded with it"
            : $"Size {size} is written only for a GEOM that was loaded with it") +
        (size == 4 ? " (the game tore a mesh with 4-byte indices in a test, because it read them as 2 bytes)" : "") +
        (size == 1 ? " (the game stopped responding on a mesh with 1-byte indices in a test)" : "") +
        ". Set FaceIndexSize to 2." +
        // A block that came from a GEOM with 4-byte indices can hold an index that size 2 does not store. The face
        // check then refuses the block, and no size stores it here, so the message says that before the caller tries.
        (size == 4 && !block ? " Size 2 stores an index up to 65535: a block with a larger index is written only in a GEOM that was loaded with 4-byte indices." : "");

    /// <exception cref="ArgumentOutOfRangeException">The size is not 1, 2 or 4.</exception>
    public static void Check(int size)
    {
        if (!IsValid(size))
            throw new ArgumentOutOfRangeException(nameof(size), size, "A GEOM face index has 1, 2 or 4 bytes.");
    }
}
