// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 130-160 and 208-209 (the morph name box, the
// mirror check box BGEOmirror_checkBox and the check box NoNormalsBGEO_checkBox of the BGEO page).
// Planned difference from legacy: MorphMaker reads the three values from controls of the form; a library takes them
// in this value.

namespace TS4Tools.Morphs.BlendGeometry;

/// <summary>What <see cref="BlendGeometryBuilder"/> needs besides the two meshes.</summary>
/// <param name="MorphName">The unique name of the morph. The instance of the blend geometry is the FNV-64 hash of the
/// lower-case name with the high bit set. It must not be empty or only white space, and it has only printable ASCII chars
/// (U+0020 to U+007E): the hash does not keep a char above U+007F (it reads it as '?', and U+212A as 'k'), and a control char does
/// not show in a name. <see cref="BlendGeometryBuilder.BuildAsync"/> gives an
/// <see cref="ArgumentException"/> for another name.</param>
public sealed record BlendGeometryBuildOptions(string MorphName)
{
    /// <summary>
    /// True to take the change of each vertex on the negative X side from its mirror vertex on the positive X side,
    /// so that the morph is made on the right half of the mesh only (the check box "mirror right to left" of
    /// MorphMaker). A vertex of the base mesh with an X below 0 takes the morph of the vertex at the same position with
    /// the sign of X changed (within 0.00005 on each axis), and of that vertex the X of the position and of the
    /// normal change sign.
    /// </summary>
    public bool MirrorRightToLeft { get; init; }

    /// <summary>True to write no normal deltas: only the position of a vertex can change.</summary>
    public bool IgnoreNormals { get; init; }
}
