// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: neither s4pi nor s4pe checks a state machine. The list of the problems
// of the checker is a TS4Tools addition.

using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>A problem of the state machine, as the list of problems shows it.</summary>
public sealed class AsmProblemViewModel
{
    internal AsmProblemViewModel(AsmSeverity severity, string rule, string message, IReadOnlyList<string> states)
    {
        Severity = severity;
        Rule = rule;
        Message = message;
        States = states;
        StateText = states.Count switch
        {
            0 => "",
            1 => $"state {states[0]}",
            _ => $"states {string.Join(", ", states)}",
        };
    }

    public AsmSeverity Severity { get; }

    /// <summary>The rule ID, for example <c>ASM010</c>.</summary>
    public string Rule { get; }

    public string Message { get; }

    /// <summary>The names of the states that the problem applies to. Empty for a problem of the whole document.</summary>
    public IReadOnlyList<string> States { get; }

    /// <summary><c>state Wave</c>, <c>states Wave, Bow</c>, or empty.</summary>
    public string StateText { get; }
}
