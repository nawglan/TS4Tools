// Source: legacy_references/Sims4Tools/s4pi Wrappers/RigResource/RigResource.cs lines 295-520
// Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 450-471

namespace TS4Tools.Wrappers;

/// <summary>
/// Represents an IK (Inverse Kinematics) chain in a skeleton rig.
/// Contains bone indices and node references for IK solving.
/// </summary>
public sealed class IkChain : IEquatable<IkChain>
{
    /// <summary>Number of info node indices (version 4+).</summary>
    public const int InfoNodeCount = 11;

    /// <summary>The largest bone count of a chain that the reader accepts.</summary>
    internal const int MaxBoneCount = 1000;

    /// <summary>List of bone indices in this IK chain.</summary>
    public List<int> Bones { get; } = [];

    /// <summary>
    /// Info node indices (11 values, only present in version 4+).
    /// Indices 0-10 are stored in legacy as infoNode0Index through infoNodeAIndex.
    /// </summary>
    /// <remarks>
    /// A caller changes the array in place, so no setter sees a change. The data holds the info nodes only when
    /// <see cref="RigResource.Major"/> is 4 and <see cref="RigResource.Layout"/> is <see cref="RigLayout.Extended"/>.
    /// In any other case the writer refuses a value other than 0 when
    /// <see cref="TS4Tools.Resources.TypedResource.Data"/> of the rig is read (for example by
    /// <c>package.ReplaceResource</c>), with <see cref="InvalidOperationException"/>. The message names the index and
    /// the way out: the value 0, and for a rig that was loaded with <see cref="RigLayout.Extended"/> also the version
    /// and layout that store the value (DECISIONS.md D-0026).
    /// </remarks>
    public int[] InfoNodeIndices { get; } = new int[InfoNodeCount];

    /// <summary>Pole vector bone index.</summary>
    public int PoleVectorIndex { get; set; }

    /// <summary>
    /// Slot info bone index (version 4+ only). The setter takes any value. The data holds it only when
    /// <see cref="RigResource.Major"/> is 4 and <see cref="RigResource.Layout"/> is <see cref="RigLayout.Extended"/>.
    /// In any other case the writer refuses a value other than 0 when
    /// <see cref="TS4Tools.Resources.TypedResource.Data"/> of the rig is read, with
    /// <see cref="InvalidOperationException"/>. The message names the property and the way out: SlotInfoIndex 0,
    /// and for a rig that was loaded with <see cref="RigLayout.Extended"/> also the version and layout that store the
    /// value (DECISIONS.md D-0026).
    /// </summary>
    public int SlotInfoIndex { get; set; }

    /// <summary>Slot offset bone index.</summary>
    public int SlotOffsetIndex { get; set; }

    /// <summary>Root bone index.</summary>
    public int RootIndex { get; set; }

    /// <summary>
    /// Creates a new empty IK chain.
    /// </summary>
    public IkChain()
    {
    }

    /// <summary>
    /// Reads an IK chain from the data span.
    /// Source: RigResource.cs IKElement.Parse() lines 365-390
    /// </summary>
    /// <param name="data">The data span to read from.</param>
    /// <param name="position">Current position, updated after reading.</param>
    /// <param name="majorVersion">The rig major version. From 4 the chain has the long form of the
    /// <see cref="RigLayout.Extended"/> layout, as s4pi reads it.</param>
    public static IkChain Read(ReadOnlySpan<byte> data, ref int position, uint majorVersion) =>
        Read(data, ref position, longForm: majorVersion >= 4);

    /// <summary>
    /// Reads an IK chain in the long form (with the 11 info nodes and the slot info index) or the short form.
    /// </summary>
    internal static IkChain Read(ReadOnlySpan<byte> data, ref int position, bool longForm)
    {
        // Planned difference from legacy: s4pi (RigResource.cs lines 365-390) and MorphMaker (RIG.cs lines 459-471)
        // read with a BinaryReader. This code checks the bone count and each read against the bytes that remain and
        // throws ResourceFormatException.
        // s4pi reads the long form for major 4, and MorphMaker always reads the short form. RigResource.ParseClear
        // chooses the form that the data fits.
        var chain = new IkChain();
        var reader = new BoundedSpanReader(data, "RIG IK chain") { Position = position };

        // Read bone list (count-prefixed int list)
        int boneCount = reader.ReadInt32();
        CountGuard.Check(boneCount, reader.Remaining, 4, "RIG IK chain bone");
        // The limit is a planned difference from legacy. RigResource explains it.
        if (boneCount > MaxBoneCount)
            throw new ResourceFormatException($"Invalid RIG IK chain bone count: {boneCount}");

        for (int i = 0; i < boneCount; i++)
            chain.Bones.Add(reader.ReadInt32());

        // Read info node indices (long form only)
        if (longForm)
        {
            for (int i = 0; i < InfoNodeCount; i++)
                chain.InfoNodeIndices[i] = reader.ReadInt32();
        }

        // Read pole vector index (all versions)
        chain.PoleVectorIndex = reader.ReadInt32();

        // Read slot info index (long form only)
        if (longForm)
            chain.SlotInfoIndex = reader.ReadInt32();

        // Read slot offset and root indices (all versions)
        chain.SlotOffsetIndex = reader.ReadInt32();
        chain.RootIndex = reader.ReadInt32();

        position = reader.Position;
        return chain;
    }

    /// <summary>
    /// Writes the IK chain to the buffer.
    /// Source: RigResource.cs IKElement.UnParse() lines 392-418
    /// </summary>
    /// <param name="buffer">The buffer to write to.</param>
    /// <param name="position">Current position, updated after writing.</param>
    /// <param name="majorVersion">The rig major version. From 4 the chain has the long form of the
    /// <see cref="RigLayout.Extended"/> layout.</param>
    public void Write(Span<byte> buffer, ref int position, uint majorVersion) =>
        Write(buffer, ref position, longForm: majorVersion >= 4);

    /// <summary>
    /// Writes the IK chain in the long form (with the 11 info nodes and the slot info index) or the short form.
    /// </summary>
    internal void Write(Span<byte> buffer, ref int position, bool longForm)
    {
        // Write bone list
        BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], Bones.Count);
        position += 4;

        foreach (int boneIndex in Bones)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], boneIndex);
            position += 4;
        }

        // Write info node indices (long form only)
        if (longForm)
        {
            for (int i = 0; i < InfoNodeCount; i++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], InfoNodeIndices[i]);
                position += 4;
            }
        }

        // Write pole vector index
        BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], PoleVectorIndex);
        position += 4;

        // Write slot info index (long form only)
        if (longForm)
        {
            BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], SlotInfoIndex);
            position += 4;
        }

        // Write slot offset and root indices
        BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], SlotOffsetIndex);
        position += 4;

        BinaryPrimitives.WriteInt32LittleEndian(buffer[position..], RootIndex);
        position += 4;
    }

    /// <summary>
    /// The smallest size of a chain with no bones in bytes: 16 for the short form (bone count, pole vector, slot
    /// offset, root) and 64 for the long form (plus 11 info nodes and the slot info index).
    /// </summary>
    internal static int GetMinSerializedSize(bool longForm) =>
        longForm ? 4 + (InfoNodeCount * 4) + 4 + 4 + 4 + 4 : 16;

    /// <summary>
    /// Calculates the serialized size of this IK chain.
    /// </summary>
    /// <param name="majorVersion">The rig major version. From 4 the chain has the long form of the
    /// <see cref="RigLayout.Extended"/> layout.</param>
    /// <returns>The total size in bytes when serialized.</returns>
    public int GetSerializedSize(uint majorVersion) => GetSerializedSize(longForm: majorVersion >= 4);

    /// <summary>
    /// Calculates the serialized size of this IK chain in the long form or the short form.
    /// </summary>
    internal int GetSerializedSize(bool longForm)
    {
        int size = 4 + (Bones.Count * 4); // Bone list

        if (longForm)
        {
            size += InfoNodeCount * 4; // Info node indices
            size += 4; // Slot info index
        }

        size += 4; // Pole vector index
        size += 4; // Slot offset index
        size += 4; // Root index

        return size;
    }

    /// <summary>
    /// Determines whether this IK chain is equal to another IK chain.
    /// </summary>
    /// <param name="other">The IK chain to compare with.</param>
    /// <returns>True if the IK chains are equal; otherwise, false.</returns>
    public bool Equals(IkChain? other)
    {
        if (other is null) return false;
        if (Bones.Count != other.Bones.Count) return false;
        for (int i = 0; i < Bones.Count; i++)
        {
            if (Bones[i] != other.Bones[i]) return false;
        }
        for (int i = 0; i < InfoNodeCount; i++)
        {
            if (InfoNodeIndices[i] != other.InfoNodeIndices[i]) return false;
        }
        return PoleVectorIndex == other.PoleVectorIndex
            && SlotInfoIndex == other.SlotInfoIndex
            && SlotOffsetIndex == other.SlotOffsetIndex
            && RootIndex == other.RootIndex;
    }

    /// <summary>
    /// Determines whether this IK chain is equal to the specified object.
    /// </summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns>True if the objects are equal; otherwise, false.</returns>
    public override bool Equals(object? obj) => obj is IkChain other && Equals(other);

    /// <summary>
    /// Returns a hash code for this IK chain.
    /// </summary>
    /// <returns>A hash code for the current IK chain.</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Bones.Count);
        foreach (var bone in Bones) hash.Add(bone);
        foreach (var node in InfoNodeIndices) hash.Add(node);
        hash.Add(PoleVectorIndex);
        hash.Add(SlotInfoIndex);
        hash.Add(SlotOffsetIndex);
        hash.Add(RootIndex);
        return hash.ToHashCode();
    }

    /// <summary>
    /// Returns a string representation of this IK chain.
    /// </summary>
    /// <returns>A string describing the IK chain.</returns>
    public override string ToString() => $"IkChain ({Bones.Count} bones)";
}
