// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text. The content tree of a
// state is a TS4Tools addition.

using CommunityToolkit.Mvvm.ComponentModel;

namespace TS4Tools.UI.ViewModels.Editors.AsmViewer;

/// <summary>What an item of the content tree stands for.</summary>
public enum AsmTreeItemKind
{
    /// <summary>A <c>ParameterSelector</c>, a <c>PostureSelector</c> or a <c>RandomSelector</c>.</summary>
    Selector,

    /// <summary>A <c>Choice</c> of a selector.</summary>
    Choice,

    /// <summary>A <c>Controller</c>: a clip or an expression that plays on an actor.</summary>
    Controller,

    /// <summary>A <c>Reference</c> to the content with a <c>unique_id</c>.</summary>
    Reference,

    /// <summary>Another element: a body of a state, or an element with a <c>unique_id</c> or with items below it.</summary>
    Element,
}

/// <summary>An item of the content tree of the selected state.</summary>
public sealed partial class AsmTreeItemViewModel : ObservableObject
{
    /// <summary>
    /// For a controller with a clip name: where the clip was found. It changes when the scan of the game ends.
    /// </summary>
    [ObservableProperty]
    private string? _toolTip;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isSelected;

    internal AsmTreeItemViewModel(AsmTreeItemKind kind, string text, string? sharedText, XElement element,
        IReadOnlyList<AsmTreeItemViewModel> children, string? toolTip = null)
    {
        Kind = kind;
        Text = text;
        SharedText = sharedText;
        Element = element;
        Children = children;
        _toolTip = toolTip;
    }

    public AsmTreeItemKind Kind { get; }

    /// <summary>The text of the item, for example <c>ParameterSelector x:age  (id 3)</c>.</summary>
    public string Text { get; }

    /// <summary><c>shared by N</c> when N references of the document point at the element, or null.</summary>
    public string? SharedText { get; }

    /// <summary>The XML element of the item.</summary>
    public XElement Element { get; }

    public IReadOnlyList<AsmTreeItemViewModel> Children { get; }

    // Which edit commands the item offers. All are false in a view model for viewing only.

    /// <summary>"Set clip…": a choice, or a controller with a clip name that is not in a choice.</summary>
    public bool CanSetClip { get; internal init; }

    /// <summary>"Remove": a choice.</summary>
    public bool CanRemove { get; internal init; }

    /// <summary>"Own copy": a choice that plays content through a <c>Reference</c>.</summary>
    public bool CanUnshare { get; internal init; }

    /// <summary>"+ Choice": a selector.</summary>
    public bool CanAddChoice { get; internal init; }
}
