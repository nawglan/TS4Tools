// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 246-375 (DMapGo_button_Click: the meshes, species,
// ages and genders, physique, size and the check boxes that the WinForms caller passes to MakeMap) and 811-816
// (DMapSize).
// Planned difference from legacy: MorphMaker reads these values from its form. A library takes them in this object.

using TS4Tools.Morphs.Meshes;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.Morphs.Deformers;

/// <summary>The size of a deformer map that <see cref="DeformerMapBuilder"/> makes.</summary>
/// <remarks>
/// Source: legacy_references/TS4MorphMaker/src/MakeDMAP.cs lines 447-482 and 811-816. MorphMaker also has a size Large
/// (1024 x 2048 for a human, 1024 x 1024 for a pet) in MakeMap, but its form offers only Small and Medium: the radio
/// button of Large is commented out (lines 359-363), so MorphMaker never makes such a map. This enum leaves it out,
/// so that the builder makes no map of a size that MorphMaker does not make (DECISIONS.md D-0026).
/// </remarks>
public enum DeformerMapSize
{
    /// <summary>MorphMaker's Small: 256 x 512 pixels for a human, 256 x 256 for a pet. Quick, for a test.</summary>
    Draft = 0,

    /// <summary>MorphMaker's Medium: 512 x 1024 pixels for a human, 512 x 512 for a pet.</summary>
    Final = 1,
}

/// <summary>The input of <see cref="DeformerMapBuilder.BuildAsync"/>: the meshes and the values of the maps.</summary>
/// <remarks>
/// The meshes are OBJ meshes that TS4 MorphMaker or a 3D program exported from the base mesh of the body (the
/// "base") and from the same mesh with the morph applied (the "morph"). The map is made in the texture space of the
/// first texture coordinates: a texture coordinate U of 0.5 to 1 is the left edge to the right edge of the map. The
/// builder does not change the meshes.
/// </remarks>
public sealed class DeformerMapBuildOptions
{
    /// <summary>The skin-tight base mesh. Every corner of its faces needs a texture coordinate and a normal.</summary>
    public required ObjMesh SkinBase { get; init; }

    /// <summary>The skin-tight mesh with the morph: the same vertices and faces as <see cref="SkinBase"/>, with normals.</summary>
    public required ObjMesh SkinMorph { get; init; }

    /// <summary>The robe base mesh, or null for a map with no robe data. Give both robe meshes or neither.</summary>
    public ObjMesh? RobeBase { get; init; }

    /// <summary>The robe mesh with the morph, or null. Give both robe meshes or neither.</summary>
    public ObjMesh? RobeMorph { get; init; }

    /// <summary>
    /// The species of the maps: <see cref="Species.Human"/> (the default), <see cref="Species.Dog"/>,
    /// <see cref="Species.Cat"/>, <see cref="Species.SmallDog"/> or <see cref="Species.Horse"/>, the species that
    /// MorphMaker offers (MakeDMAP.cs lines 331-336). A human map is twice as high as it is wide, the others square.
    /// </summary>
    public Species Species { get; init; } = Species.Human;

    /// <summary>
    /// The ages and genders of the maps, any combination of the flags of <see cref="AgeGenderFlags"/>. MorphMaker
    /// starts from <see cref="AgeGenderFlags.None"/> and sets the flags of its check boxes; its "Adult" box sets Teen,
    /// YoungAdult, Adult and Elder (MakeDMAP.cs lines 338-345). For a species other than Human, its form turns off
    /// the boxes Infant and Toddler (MakeDMAP.cs lines 224-244). The builder does not check that combination:
    /// <c>ts4tools morph dmap</c> refuses it.
    /// </summary>
    public AgeGenderFlags AgeGender { get; init; }

    /// <summary>The physique of the maps: a value from <see cref="Physiques.Heavy"/> to <see cref="Physiques.Ignore"/>, or <see cref="Physiques.Average"/>.</summary>
    public Physiques Physique { get; init; }

    /// <summary>The size of the maps.</summary>
    public DeformerMapSize Size { get; init; } = DeformerMapSize.Final;

    /// <summary>
    /// For a map with no robe meshes: true to mark the robe of the maps as a copy of the skin-tight data
    /// (<see cref="RobeChannel.IsCopy"/>), false to mark it as dropped (<see cref="RobeChannel.Dropped"/>, the default).
    /// It has no effect when the robe meshes are given.
    /// </summary>
    public bool RobeIsCopyOfSkin { get; init; }

    /// <summary>True to give the normals map no deltas (every pixel 0x80), as MorphMaker's "No normals" box does.</summary>
    public bool IgnoreNormals { get; init; }

    /// <summary>True to compress the scan lines of both maps (<see cref="DeformerMapResource.Compress"/>).</summary>
    public bool Compress { get; init; }

    /// <summary>
    /// The key of the shape map. MorphMaker saves a map as a file with no key, so there is no default: give the key
    /// that the package needs, for example with <see cref="DeformerMapResource.TypeId"/> as its type. It must differ
    /// from <see cref="NormalsKey"/>, because a package shows one resource for each key.
    /// </summary>
    public required ResourceKey ShapeKey { get; init; }

    /// <summary>The key of the normals map. It has no default and must differ from <see cref="ShapeKey"/>.</summary>
    public required ResourceKey NormalsKey { get; init; }
}
