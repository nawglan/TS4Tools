// Source: legacy has no counterpart. TS4 MorphMaker does not check a corner index when it writes an OBJ file
// (legacy_references/TS4MorphMaker/src/OBJ.cs lines 394-435), and the import throws an IndexOutOfRangeException for a
// corner without a normal (OBJ.cs lines 135-168, GEOM.cs lines 1149-1179). Planned difference from legacy: ObjWriter
// and MorphMeshImporter refuse such a corner with a MeshFileException, and this class gives both the same text for the
// triangle and for the rule of the index.

namespace TS4Tools.Morphs.Meshes;

/// <summary>The parts of the messages about an OBJ corner that <see cref="ObjWriter"/> and
/// <see cref="MorphMeshImporter"/> share. Each part is built only on the path of the error.</summary>
internal static class ObjMessageText
{
    /// <summary>The element that a corner index names, and whether 0 (none) is allowed for it.</summary>
    internal enum CornerKind
    {
        /// <summary>A position index: 1 to the number of positions.</summary>
        Position,

        /// <summary>A texture coordinate index: 0 (none), or 1 to the number of texture coordinates (the writer).</summary>
        OptionalTextureCoordinate,

        /// <summary>A normal index: 0 (none), or 1 to the number of normals (the writer).</summary>
        OptionalNormal,

        /// <summary>A normal index that must name a normal: 1 to the number of normals (the import).</summary>
        Normal,
    }

    /// <summary>
    /// The text for a corner index that names no element: the index and the rule that it breaks, true for an index
    /// below the range and for one above it. For example "triangle 1 of group 1 ('a') (...) has the position index 0,
    /// but it must be from 1 to 3 (the mesh has 3 positions)".
    /// </summary>
    /// <param name="subject">The triangle, from <see cref="TriangleText"/>.</param>
    /// <param name="kind">The element and whether 0 is allowed.</param>
    /// <param name="index">The index of the corner.</param>
    /// <param name="count">The number of elements of that kind in the mesh.</param>
    internal static string CornerIndexText(string subject, CornerKind kind, int index, int count)
    {
        var (one, many, optional) = kind switch
        {
            CornerKind.Position => ("position", "positions", false),
            CornerKind.OptionalTextureCoordinate => ("texture coordinate", "texture coordinates", true),
            CornerKind.OptionalNormal => ("normal", "normals", true),
            _ => ("normal", "normals", false),
        };
        string prefix = MessageText.Format($"{subject} has the {one} index {index}, but ");
        if (count == 0)
        {
            return optional
                ? MessageText.Format($"{prefix}it must be 0 (none), because the mesh has no {many}")
                : MessageText.Format($"{prefix}the mesh has no {many}");
        }

        string range = MessageText.Format($"from 1 to {count} (the mesh has {MessageText.Count(count, one, many)})");
        return optional
            ? MessageText.Format($"{prefix}it must be 0 (none) or {range}")
            : MessageText.Format($"{prefix}it must be {range}");
    }

    /// <summary>
    /// Names an entry of <see cref="ObjGroup.Faces"/> for an error message. An entry is a triangle: the reader
    /// stores a face with four corners as two entries, so the number is not the number of the <c>f</c> line.
    /// </summary>
    /// <param name="faceIndex">The 0-based index in <see cref="ObjGroup.Faces"/>; the message counts from 1.</param>
    /// <param name="groupNumber">The number of the group in <see cref="ObjMesh.Groups"/>, counted from 1.</param>
    /// <param name="groupName">The name of the group.</param>
    internal static string TriangleText(int faceIndex, int groupNumber, string groupName) =>
        MessageText.Format(
            $"triangle {faceIndex + 1} of {MessageText.Group(groupNumber, groupName)} (a face with four corners counts as two triangles)");
}
