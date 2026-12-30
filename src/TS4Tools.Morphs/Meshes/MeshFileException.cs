// Source: no legacy counterpart. TS4 MorphMaker reports a mesh file that it cannot read with a MessageBox
// (legacy_references/TS4MorphMaker/src/OBJ.cs lines 209-211, 224-226, 240-242, 255-257, 312-314) or with the
// exception of the runtime (MS3D.cs lines 236-341).
// Planned difference from legacy: a library has no dialog, so each such file gives this exception.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// A mesh file (OBJ or MS3D) that cannot be read, mesh data that cannot be written as such a file, or a mesh that
/// <see cref="MorphMeshImporter"/> cannot import.
/// </summary>
/// <remarks>
/// <para>Only the readers set <see cref="Line"/> (<see cref="ObjReader"/>) and <see cref="Offset"/>
/// (<see cref="Ms3dReader"/>). The writers and <see cref="MorphMeshImporter"/> work on data in memory and set
/// neither.</para>
/// <para>Numbers in the messages: a group, a GEOM of a group, a triangle, a vertex,
/// a rig bone and an OBJ element (position, texture coordinate, normal) are counted from 1, in the order of the
/// caller's list or of the file, so "group 1" is the first group. A message about a group of a mesh, a model or an
/// export always gives its number. A quote of a name or a field of more than 40 characters keeps its first 20 and
/// last 17 characters around "...". A value that the data stores as an index (an OBJ corner index, an MS3D group,
/// triangle or joint index, the vertex index of a GEOM face, a parent bone index), a char index in a text, and a
/// property path such as <c>Triangles[3]</c> keep the base of the data, and the message calls them an index.</para>
/// </remarks>
public sealed class MeshFileException : Exception
{
    /// <summary>Creates the exception with no message.</summary>
    public MeshFileException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">What is wrong with the file.</param>
    public MeshFileException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the exception that caused it.</summary>
    /// <param name="message">What is wrong with the file.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public MeshFileException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The 1-based line of a text file (OBJ) that the message is about, or null when no file was read.</summary>
    public int? Line { get; init; }

    /// <summary>The byte offset in a binary file (MS3D) that the message is about, or null when no file was read.</summary>
    public long? Offset { get; init; }
}
