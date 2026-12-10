// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot edit it.
// The clip picker of the state machine editor is a TS4Tools addition.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using TS4Tools.UI.ViewModels.Editors.AsmViewer;

namespace TS4Tools.UI.Views.Viewers;

/// <summary>
/// The clip picker: a search in the clips that the editor knows, and a field for the clip with where it was found
/// (<see cref="AsmClipPickerViewModel"/>).
/// </summary>
public partial class AsmClipPickerDialog : Window
{
    public AsmClipPickerDialog()
    {
        InitializeComponent();
        OkButton.Click += OnOk;
        CancelButton.Click += OnCancel;
        ClipList.SelectionChanged += OnClipListSelectionChanged;
        ClipList.DoubleTapped += OnClipListDoubleTapped;
    }

    public AsmClipPickerDialog(AsmClipPickerViewModel picker)
        : this()
    {
        DataContext = picker ?? throw new ArgumentNullException(nameof(picker));
    }

    private AsmClipPickerViewModel? Picker => DataContext as AsmClipPickerViewModel;

    /// <summary>Shows the picker, owned by <paramref name="owner"/>. Returns the chosen clip, or null when the user cancelled.</summary>
    public async Task<string?> PickAsync(Window owner) =>
        await ShowDialog<bool>(owner) && Picker is { CanAccept: true } picker ? picker.Typed : null;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        SearchBox.Focus();
    }

    private void OnClipListSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ClipList.SelectedItem is string clip && Picker is { } picker)
            picker.Typed = clip;
    }

    private void OnClipListDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (ClipList.SelectedItem is string && Picker is { CanAccept: true })
            Close(true);
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        if (Picker is { CanAccept: true })
            Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
