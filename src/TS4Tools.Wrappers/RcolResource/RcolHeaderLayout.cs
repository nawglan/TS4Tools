// Source: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/GenericRCOLResource.cs lines 71-98, 104-140
// Source: legacy_references/TS4MorphMaker/src/BOND.cs lines 66-88, 96-119

namespace TS4Tools.Wrappers;

/// <summary>
/// The layout of the header of an RCOL resource, as <see cref="RcolResource.HeaderLayout"/> gives it. Only a BOND
/// resource (type 0x0355E0A6) can have <see cref="ContextData"/>. Every other RCOL resource has <see cref="Rcol"/>.
/// </summary>
/// <remarks>
/// The two references read the header of a BOND resource in different ways. s4pi reads it as every RCOL. TS4 MorphMaker
/// reads it as a ContexData header, the header of the SMOD and the sculpt. All 2,036 BOND resources of the game and all
/// sample mods hold the counts 3, 1, 0, 0, 1, which both layouts read in the same way. MorphMaker is the first
/// reference for the formats that it reads (DECISIONS.md D-0024), so the reader takes <see cref="ContextData"/> first,
/// and takes <see cref="Rcol"/> only for a BOND that the ContexData layout does not read. In a test in the game
/// (version 1.130.87.1220, 2026-12-29) the game read a BOND with one external key in the ContexData layout. For a BOND,
/// <see cref="Rcol"/> is kept only (DECISIONS.md D-0026): the writer refuses it unless the resource was loaded with it.
/// </remarks>
public enum RcolHeaderLayout
{
    /// <summary>
    /// The layout of s4pi (GenericRCOLResource.cs lines 75-85): version, public chunk count, an unused field, external
    /// resource count and chunk count, then one key for each chunk, the external keys, and the position and length of
    /// each chunk. A BOND has this layout only when the ContexData layout does not read it, and the writer writes this
    /// layout for a BOND only when the resource was loaded with it.
    /// </summary>
    Rcol,

    /// <summary>
    /// The layout of TS4 MorphMaker (BOND.cs lines 66-80): version, public key count, external key count, delay-load
    /// key count and object count, then the public, external and delay-load keys, and the position and length of the
    /// object. <see cref="RcolResource"/> holds it with one chunk whose key is the one public key,
    /// <see cref="RcolResource.Unused"/> as the number of external keys, and
    /// <see cref="RcolResource.ExternalResources"/> as the external keys followed by the delay-load keys. This is the
    /// layout of every BOND of the game and of a new BOND.
    /// </summary>
    ContextData,
}
