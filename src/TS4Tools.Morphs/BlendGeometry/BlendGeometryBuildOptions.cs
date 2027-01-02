// Source: legacy_references/TS4MorphMaker/src/MakeBGEO.cs lines 137-141, 238 and 282 (the morph name box, the
// mirror check box BGEOmirror_checkBox and the check box NoNormalsBGEO_checkBox of the BGEO page).
// Planned difference from legacy: MorphMaker reads the three values from controls of the form; a library takes them
// in this value.
// Planned difference from legacy: MorphMaker always names the morph and so always gives the key of the name (group 0,
// MakeBGEO.cs lines 316-317). These options can take the key itself, of any group and instance, so that a new blend
// geometry can take the place of one of the game (or of a mod) with the key that it has, for a test in the game.

using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Morphs.BlendGeometry;

/// <summary>What <see cref="BlendGeometryBuilder"/> needs besides the two meshes: the name of the morph or the key of
/// the blend geometry, and the options.</summary>
public sealed record BlendGeometryBuildOptions
{
    /// <summary>Options for a blend geometry with the key of a name (see <see cref="MorphName"/>).</summary>
    /// <param name="morphName">The unique name of the morph.</param>
    public BlendGeometryBuildOptions(string morphName) => MorphName = morphName;

    /// <summary>Options for a blend geometry with a key that the caller gives (see <see cref="Key"/>).</summary>
    /// <param name="key">The key of the blend geometry.</param>
    public BlendGeometryBuildOptions(ResourceKey key) => Key = key;

    /// <summary>
    /// The unique name of the morph, or null when <see cref="Key"/> gives the key. The instance of the blend geometry
    /// is the FNV-64 hash of the lower-case name with the high bit set, and the group is 0. It must not be empty or
    /// only white space, and it has only printable ASCII chars (U+0020 to U+007E): the hash does not keep a char above
    /// U+007F (it reads it as '?', and U+212A as 'k'), and a control char does not show in a name.
    /// <see cref="BlendGeometryBuilder.BuildAsync"/> gives an <see cref="ArgumentException"/> for another name.
    /// </summary>
    public string? MorphName { get; }

    /// <summary>
    /// The key of the blend geometry as it is, or null when <see cref="MorphName"/> gives the key. The type must be
    /// <see cref="BlendGeometryResource.TypeId"/> (0x067CAA11); the group and the instance can be any value.
    /// <see cref="BlendGeometryBuilder.BuildAsync"/> gives an <see cref="ArgumentException"/> for another type. The
    /// resource stores its key as its one public key, so the data has this key too.
    /// </summary>
    public ResourceKey? Key { get; }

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
