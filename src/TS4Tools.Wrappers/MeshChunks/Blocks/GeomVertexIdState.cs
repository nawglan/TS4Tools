// Source: legacy_references/TS4MorphMaker/src/GEOM.cs lines 246-249 (isBase), 265-271 (hasVertexIDs) and 1960-2014
// (AddIDNumbers and insertVertexIDinFormatList). MorphMaker has no such value: AddIDNumbers throws or goes on. s4pi
// (legacy_references/Sims4Tools/s4pi Wrappers/MeshChunks/GEOM.cs) has no vertex-ID tool. The states name the cases of
// GeomBlock.GetVertexIdState, which lists each with its legacy lines.

namespace TS4Tools.Wrappers.MeshChunks;

/// <summary>
/// What the vertex-ID tool of TS4 MorphMaker can do with a GEOM: <see cref="GeomBlock.GetVertexIdState"/> gives it.
/// Each value has one stable code, <see cref="GeomVertexIdStates.Code"/>, for a program that writes or reads the
/// state as text.
/// </summary>
/// <remarks>
/// The values have fixed numbers, so that a program that was built against one version reads the same state from a
/// later one. A new value needs a new number, a code in <see cref="GeomVertexIdStates.Code"/>, a sentence in
/// <see cref="GeomBlock.DescribeVertexIdState"/> and a line in docs/agent-guide.md, "Mesh files (OBJ and MS3D)".
/// </remarks>
public enum GeomVertexIdState
{
    /// <summary>
    /// Refused: the GEOM has no vertex format list or no vertex list, as a new <see cref="GeomBlock"/>. Code
    /// <c>no-vertex-formats</c>.
    /// </summary>
    NoVertexFormats = 0,

    /// <summary>
    /// Refused: the GEOM has 3 vertex formats or fewer, so it is not a base mesh. This is the state also when the
    /// GEOM has a VertexID entry, as a morph mesh (position, normal and vertex ID) has. Code <c>not-base-mesh</c>.
    /// </summary>
    NotBaseMesh = 1,

    /// <summary>
    /// Refused: the GEOM has no VertexID entry and two or more weights entries, for which the vertex-ID tool of
    /// MorphMaker fails. Code <c>several-weights-entries</c>.
    /// </summary>
    SeveralWeightsEntries = 2,

    /// <summary>
    /// Taken: a base mesh with a VertexID entry. The vertex-ID tool gives every vertex a new ID in the entry, and
    /// <see cref="GeomBlock.AddVertexIds"/> refuses the GEOM, because it adds the entry only to a GEOM with none.
    /// Code <c>has-vertex-id-entry</c>.
    /// </summary>
    HasVertexIdEntry = 3,

    /// <summary>
    /// Taken: a base mesh with no VertexID entry and at most one weights entry. <see cref="GeomBlock.AddVertexIds"/>
    /// adds the entry, and the vertex-ID tool adds it and numbers the vertices. Code <c>can-add-vertex-id-entry</c>.
    /// </summary>
    CanAddVertexIdEntry = 4,
}

/// <summary>The stable code of each <see cref="GeomVertexIdState"/>, and which states the vertex-ID tool takes.</summary>
public static class GeomVertexIdStates
{
    /// <summary>
    /// The stable code of a state, for example <c>not-base-mesh</c>. The codes are a contract for a program that
    /// writes or reads the state as text: a rename of a member must not change them. A new member needs a code here.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The code: lower-case words joined by <c>-</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of the enum.</exception>
    public static string Code(GeomVertexIdState state) => state switch
    {
        GeomVertexIdState.NoVertexFormats => "no-vertex-formats",
        GeomVertexIdState.NotBaseMesh => "not-base-mesh",
        GeomVertexIdState.SeveralWeightsEntries => "several-weights-entries",
        GeomVertexIdState.HasVertexIdEntry => "has-vertex-id-entry",
        GeomVertexIdState.CanAddVertexIdEntry => "can-add-vertex-id-entry",
        _ => throw NotAState(state),
    };

    /// <summary>
    /// True for a state that the vertex-ID tool takes (<see cref="GeomVertexIdState.HasVertexIdEntry"/> and
    /// <see cref="GeomVertexIdState.CanAddVertexIdEntry"/>), false for a state that it refuses.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>True when the tool can number a GEOM in this state.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of the enum.</exception>
    public static bool CanNumber(GeomVertexIdState state) => state switch
    {
        GeomVertexIdState.HasVertexIdEntry or GeomVertexIdState.CanAddVertexIdEntry => true,
        GeomVertexIdState.NoVertexFormats or GeomVertexIdState.NotBaseMesh or GeomVertexIdState.SeveralWeightsEntries
            => false,
        _ => throw NotAState(state),
    };

    // No actual-value argument: .NET would append "Actual value was ..." in the current culture (U+2212 for a minus
    // in sv-SE). The number goes into the message in the invariant culture.
    private static ArgumentOutOfRangeException NotAState(GeomVertexIdState state) => new(
        nameof(state),
        string.Create(CultureInfo.InvariantCulture, $"The value {(int)state} is not a GeomVertexIdState."));
}
