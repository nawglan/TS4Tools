// Source: no legacy counterpart. TS4 MorphMaker reports input that cannot give a morph with a MessageBox
// (legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 248-310, MakeBGEO.cs lines 132-229) or with an
// ApplicationException (OBJ.cs lines 442-443 and 464-465).
// Planned difference from legacy: a library has no dialog, so each such input gives this exception.

namespace TS4Tools.Morphs.Building;

/// <summary>
/// Input that a morph builder cannot make a morph from: for example a base mesh and a morph mesh with another
/// number of vertices, groups or faces, or a morph mesh with no normals.
/// </summary>
/// <remarks>
/// The numbers in the message follow the rule in the remarks of <see cref="Meshes.MeshFileException"/>. A null
/// argument, a null item of a list, a value outside the range of an option or a name that gives no unique instance
/// gives the argument exception of .NET, not this exception.
/// </remarks>
public sealed class MorphBuildException : Exception
{
    /// <summary>Creates the exception with no message.</summary>
    public MorphBuildException()
    {
    }

    /// <summary>Creates the exception with a message.</summary>
    /// <param name="message">Why the input gives no morph.</param>
    public MorphBuildException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the exception that caused it.</summary>
    /// <param name="message">Why the input gives no morph.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public MorphBuildException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
