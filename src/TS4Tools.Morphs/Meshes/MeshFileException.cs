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
/// <para>Numbers in messages. This is the one statement of the rule. It holds for every message of the library:
/// this exception, and the <see cref="ArgumentException"/> and <see cref="ArgumentOutOfRangeException"/> that its
/// methods throw. The messages of the vertex-ID methods of <c>GeomBlock</c> (TS4Tools.Wrappers) follow it too. Every
/// number is written in the invariant culture, so a message has the same digits and signs on every system.</para>
/// <list type="bullet">
/// <item><description>Counted from 1, in the order of the caller's list or of the file, so "group 1" is the first
/// group: a group of a mesh, a model or an export; a GEOM of a group; a face of a GEOM; a vertex of a GEOM or of an
/// MS3D model; a triangle of an MS3D model, or of an OBJ group (a face with four corners counts as two triangles);
/// an MS3D vertex extra; an MS3D group, material or joint comment; a rig bone; an OBJ element (position, texture
/// coordinate, normal); and a line of an OBJ file.</description></item>
/// <item><description>Kept in the base that the data or the API gives it, and called an index: an OBJ corner index
/// (from 1, or back from -1 for the last element); in MS3D the vertex index of a triangle, the group index of a
/// triangle, the triangle index of a group, the material index of a group (-1 is none), a joint index (255 is none)
/// and the index of a comment; the vertex index of a GEOM face; the parent bone index of a rig bone; the UV set index
/// of an export (0 is the first set); the vertex index of <see cref="Ms3dModel.GetBones"/> and
/// <see cref="Ms3dModel.GetBoneWeights"/> (from 0); the index of an entry in the vertex format list of a GEOM (from
/// 0); and a char index in a text (from 0). A property path of <see cref="Ms3dWriter"/> such as
/// <c>Triangles[3]</c> has the C# form of an index and counts from 0, as the list does. A property name such as
/// <c>Bone1</c> is a name.</description></item>
/// <item><description>Not counted: a count, a size in bytes, the byte offset in an MS3D file (from 0, as
/// <see cref="Offset"/>), a version or a subversion, and a value of the data (a vertex ID, a flag, a start
/// number).</description></item>
/// </list>
/// <para>A message about one group of a mesh, a model or an export gives its number (a message of
/// <see cref="Ms3dWriter"/> gives its property path, such as <c>Groups[2]</c>), with one exception: the two messages
/// of the <see cref="GeomMeshGroup"/> constructor give none, because that group is in no list yet; one names it by
/// its quoted name. A message of <see cref="Ms3dReader"/> or of the MS3D import about a group of the model gives its
/// number and not its name. A quote of a name or a field of more than 40 characters keeps its first 20 and last 17
/// characters around "...", one fewer at a cut that would split a surrogate pair.</para>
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
