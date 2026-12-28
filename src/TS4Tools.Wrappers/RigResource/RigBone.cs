// Source: legacy_references/Sims4Tools/s4pi Wrappers/RigResource/RigResource.cs lines 163-283
// Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 254-264, 310-334

using TS4Tools.Wrappers.MeshChunks;

namespace TS4Tools.Wrappers;

/// <summary>
/// Represents a bone in a skeleton rig.
/// Contains position, orientation, scaling, name, and parent/opposing bone indices.
/// </summary>
public sealed class RigBone : IEquatable<RigBone>
{
    /// <summary>The smallest size of a bone in bytes: 3 vectors (40), the name length (4) and 4 integers (16).</summary>
    internal const int MinSerializedSize = 12 + 16 + 12 + 4 + 16;

    /// <summary>Position in local space (3 floats).</summary>
    public MeshVector3 Position { get; set; }

    /// <summary>Orientation quaternion (4 floats: X, Y, Z, W).</summary>
    public MeshVector4 Orientation { get; set; }

    /// <summary>Scaling factor (3 floats).</summary>
    public MeshVector3 Scaling { get; set; }

    /// <summary>
    /// Bone name (length-prefixed string). When <see cref="TS4Tools.Resources.TypedResource.Data"/> of the rig is
    /// read, the writer refuses (<see cref="InvalidOperationException"/>) a name of more than 1,024 UTF-16 chars and a
    /// name that holds half of a surrogate pair, because UTF-8 cannot store that char.
    /// </summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// Index of the opposing bone. For a mirrored bone (left and right) it is the index of the other side. A bone
    /// with no mirror bone holds its own index (MorphMaker RIG.cs line 260). In the game data this is so for
    /// 197,157 of 218,530 bones.
    /// </summary>
    public int OpposingBoneIndex { get; set; }

    /// <summary>Index of the parent bone (-1 for root).</summary>
    public int ParentBoneIndex { get; set; }

    /// <summary>FNV32 hash of the bone name.</summary>
    public uint Hash { get; set; }

    /// <summary>
    /// The flags of the bone. MorphMaker calls this field <c>flags</c> (RIG.cs lines 263 and 332). The meaning of the
    /// bits is not known. The value is kept as it is. The name stays for compatibility.
    /// </summary>
    public uint Unknown2 { get; set; }

    /// <summary>
    /// Creates a new empty bone with identity transform.
    /// </summary>
    public RigBone()
    {
        Position = MeshVector3.Zero;
        Orientation = new MeshVector4(0, 0, 0, 1); // Identity quaternion
        Scaling = MeshVector3.One;
    }

    /// <summary>
    /// Reads a bone from the data span.
    /// Source: RigResource.cs Bone.Parse() lines 207-218
    /// </summary>
    /// <param name="data">The data span to read from.</param>
    /// <param name="position">Current position, updated after reading.</param>
    /// <returns>The parsed bone.</returns>
    public static RigBone Read(ReadOnlySpan<byte> data, ref int position)
    {
        // Planned difference from legacy: s4pi (RigResource.cs lines 207-218) and MorphMaker (RIG.cs lines 310-334)
        // read with a BinaryReader. This code checks each read against the bytes that remain and throws
        // ResourceFormatException for a truncated bone.
        var reader = new BoundedSpanReader(data, "RIG bone") { Position = position };
        var bone = new RigBone
        {
            Position = new MeshVector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
            Orientation = new MeshVector4(
                reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
            Scaling = new MeshVector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle())
        };

        // Read length-prefixed string
        int nameLength = reader.ReadInt32();

        // The limit is a planned difference from legacy. RigResource explains it.
        if (nameLength < 0 || nameLength > RigResource.MaxNameLength)
            throw new ResourceFormatException($"Invalid RIG bone name length: {nameLength}");

        // Legacy RigResource.cs line 213: new String(r.ReadChars(r.ReadInt32())) - a char count, UTF-8 chars
        if (nameLength > 0)
        {
            int namePosition = reader.Position;
            bone.Name = LegacyChars.ReadUtf8Chars(data, ref namePosition, nameLength, "RIG bone name");
            reader.Position = namePosition;
        }

        bone.OpposingBoneIndex = reader.ReadInt32();
        bone.ParentBoneIndex = reader.ReadInt32();
        bone.Hash = reader.ReadUInt32();
        bone.Unknown2 = reader.ReadUInt32();

        position = reader.Position;
        return bone;
    }

    /// <summary>
    /// Writes the bone to the buffer.
    /// Source: RigResource.cs Bone.UnParse() lines 220-236
    /// </summary>
    /// <param name="buffer">The buffer to write to.</param>
    /// <param name="position">Current position, updated after writing.</param>
    public void Write(Span<byte> buffer, ref int position)
    {
        Position.Write(buffer, ref position);
        Orientation.Write(buffer, ref position);
        Scaling.Write(buffer, ref position);

        // Write length-prefixed string
        // Legacy RigResource.cs lines 230-231: char count, then the chars as UTF-8
        byte[] nameBytes = Encoding.UTF8.GetBytes(Name ?? "");
        BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], (Name ?? "").Length);
        position += 4;

        if (nameBytes.Length > 0)
        {
            nameBytes.CopyTo(buffer[position..]);
            position += nameBytes.Length;
        }

        BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], OpposingBoneIndex);
        position += 4;

        BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], ParentBoneIndex);
        position += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[position..], Hash);
        position += 4;

        BinaryPrimitives.WriteUInt32LittleEndian(buffer[position..], Unknown2);
        position += 4;
    }

    /// <summary>
    /// Calculates the serialized size of this bone.
    /// </summary>
    /// <returns>The total size in bytes when serialized.</returns>
    public int GetSerializedSize()
    {
        // Position(12) + Orientation(16) + Scaling(12) + NameLength(4) + Name + indices(16)
        int nameBytes = Encoding.UTF8.GetByteCount(Name ?? "");
        return 12 + 16 + 12 + 4 + nameBytes + 16;
    }

    /// <summary>
    /// Determines whether this bone is equal to another bone.
    /// </summary>
    /// <param name="other">The bone to compare with.</param>
    /// <returns>True if the bones are equal; otherwise, false.</returns>
    public bool Equals(RigBone? other)
    {
        if (other is null) return false;
        return Position == other.Position
            && Orientation == other.Orientation
            && Scaling == other.Scaling
            && Name == other.Name
            && OpposingBoneIndex == other.OpposingBoneIndex
            && ParentBoneIndex == other.ParentBoneIndex
            && Hash == other.Hash
            && Unknown2 == other.Unknown2;
    }

    /// <summary>
    /// Determines whether this bone is equal to the specified object.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>True if the objects are equal; otherwise, false.</returns>
    public override bool Equals(object? obj) => obj is RigBone other && Equals(other);

    /// <summary>
    /// Returns a hash code for this bone.
    /// </summary>
    /// <returns>A hash code for the current bone.</returns>
    public override int GetHashCode() =>
        HashCode.Combine(Position, Orientation, Scaling, Name, OpposingBoneIndex, ParentBoneIndex, Hash, Unknown2);

    /// <summary>
    /// Returns a string representation of this bone.
    /// </summary>
    /// <returns>A string describing the bone.</returns>
    public override string ToString() => $"Bone '{Name}' (0x{Hash:X8})";
}
