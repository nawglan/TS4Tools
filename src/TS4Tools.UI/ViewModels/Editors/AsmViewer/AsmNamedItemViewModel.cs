// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text. The list of actors and
// parameters of the state machine editor is a TS4Tools addition.

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>One row of the list of actors and parameters.</summary>
/// <param name="Name">The name of the actor or parameter.</param>
/// <param name="Detail">The type of an actor (<c>Sim</c>), or the type of a parameter with its labels (<c>enum: child, teen, adult</c>).</param>
public sealed record AsmNamedItemViewModel(string Name, string Detail);
