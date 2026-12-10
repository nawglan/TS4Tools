// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot edit it. The
// clip picker of the state machine editor is a TS4Tools addition.

using CommunityToolkit.Mvvm.ComponentModel;
using TS4Tools.UI.Services;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>
/// The clip picker: a search in the clips that the editor knows (those of the state machine and of the open package),
/// and a typed name with where it was found. A name that is found nowhere can be used too.
/// </summary>
public sealed partial class AsmClipPickerViewModel : ObservableObject
{
    private readonly IReadOnlyList<string> _knownClips;
    private readonly AsmClipIndex _clips;

    /// <summary>The text that filters <see cref="Matches"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Matches))]
    private string _search = "";

    /// <summary>The clip name to use.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FoundText))]
    [NotifyPropertyChangedFor(nameof(CanAccept))]
    private string _typed;

    /// <param name="knownClips">The clip names to list. A name that is twice (in any letter case) is listed one time.</param>
    /// <param name="clips">The clip check of the viewer, which says where a typed name is.</param>
    /// <param name="current">The clip that the item plays now, the first value of <see cref="Typed"/>; or null.</param>
    public AsmClipPickerViewModel(IReadOnlyList<string> knownClips, AsmClipIndex clips, string? current)
    {
        ArgumentNullException.ThrowIfNull(knownClips);
        ArgumentNullException.ThrowIfNull(clips);
        _knownClips = [.. knownClips.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
        _clips = clips;
        _typed = current ?? "";
    }

    /// <summary>The known clips that contain <see cref="Search"/>, without letter case, in the order of their names.</summary>
    public IReadOnlyList<string> Matches =>
        string.IsNullOrEmpty(Search) ? _knownClips : [.. _knownClips.Where(c => c.Contains(Search, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Where <see cref="Typed"/> was found, or that it is not a valid clip name.</summary>
    public string FoundText
    {
        get
        {
            if (!CanAccept)
                return "not a valid clip name";
            var (source, pack) = _clips.Find(Typed);
            return source switch
            {
                AsmClipSource.Package => "in this package",
                AsmClipSource.Game => $"in the game: {pack}",
                _ => _clips.GameChecked ? "not found in this package or in the game" : "not in this package (the game is not checked)",
            };
        }
    }

    /// <summary>True when <see cref="Typed"/> is a valid clip name (the rule of the library).</summary>
    public bool CanAccept => Typed is { } typed && AsmDocument.IsClipName(typed);
}
