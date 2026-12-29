// Source: legacy_references/Sims4Tools/s4pi Wrappers/RigResource/RigResource.cs lines 87-97, 365-390
// Source: legacy_references/TS4MorphMaker/src/RIG.cs lines 169-186, 459-471

namespace TS4Tools.Wrappers;

/// <summary>
/// The layout of a Clear format rig of <see cref="RigResource.Major"/> 4. Below major 4 both layouts are the same
/// (no skeleton name, short IK chains), so the value changes nothing there.
/// </summary>
/// <remarks>
/// The two references disagree about major 4, and no rig of major 4 is known (all 19,206 non-empty game rigs are 3.1).
/// s4pi reads <see cref="Extended"/>, and TS4 MorphMaker reads <see cref="Compact"/> for every version. MorphMaker is
/// the first reference for the formats that it reads, so <see cref="Compact"/> comes first: the reader takes it when
/// it reads the data to the end, and takes <see cref="Extended"/> only for data that the compact layout does not read
/// (see <see cref="RigResource.Layout"/>).
/// </remarks>
public enum RigLayout
{
    /// <summary>
    /// The layout that s4pi reads for major 4 (RigResource.cs lines 93-96 and 365-390): a skeleton name after the
    /// bones, and 11 info nodes and a slot info index in each IK chain. The reader gives this value only for a rig
    /// that the compact layout does not read. No game rig has it, so it is kept only (DECISIONS.md D-0026): at major 4
    /// the writer takes it only for a rig that the reader gave this layout.
    /// </summary>
    Extended,

    /// <summary>
    /// The layout that TS4 MorphMaker reads for every version (RIG.cs lines 169-186 and 459-471): no skeleton name,
    /// and IK chains with only bones, pole vector, slot offset and root. This is the layout of every game rig (3.1),
    /// and the value of a new rig.
    /// </summary>
    Compact,
}
