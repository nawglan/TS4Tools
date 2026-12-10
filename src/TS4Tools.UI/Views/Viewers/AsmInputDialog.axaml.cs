// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it shows a Sims 4 animation state machine as text and cannot edit it.
// The input dialog of the state machine editor is a TS4Tools addition.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using TS4Tools.Wrappers;

namespace TS4Tools.UI.Views.Viewers;

/// <summary>What a field of <see cref="AsmInputDialog"/> holds, and so how it is checked.</summary>
public enum AsmInputKind
{
    /// <summary>A text. Empty is refused unless the field is optional.</summary>
    Text,

    /// <summary>A new name: not empty and not one of <see cref="AsmInputField.Taken"/>.</summary>
    Name,

    /// <summary>Values with commas between them. A value that is in the list two times is refused.</summary>
    List,

    /// <summary>One of <see cref="AsmInputField.Options"/>.</summary>
    Choice,

    /// <summary>Yes or no: the value is <c>true</c> or <c>false</c>.</summary>
    Check,

    /// <summary>A clip name (the rule of <see cref="AsmDocument.IsClipName"/>), with a button that opens the clip picker.</summary>
    Clip,
}

/// <summary>A field of <see cref="AsmInputDialog"/>: its label, its kind and its first value.</summary>
/// <param name="Label">The text above the field (beside a check box).</param>
/// <param name="Kind">What the field holds.</param>
/// <param name="Value">The first value: a text, an option, or <c>true</c> or <c>false</c>.</param>
public sealed record AsmInputField(string Label, AsmInputKind Kind, string Value = "")
{
    /// <summary>The options of a <see cref="AsmInputKind.Choice"/>.</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>The names that a <see cref="AsmInputKind.Name"/> cannot have, because they exist already.</summary>
    public IReadOnlyCollection<string> Taken { get; init; } = [];

    /// <summary>True when the field can stay empty.</summary>
    public bool Optional { get; init; }

    /// <summary>A short help text below the field, or null.</summary>
    public string? Hint { get; init; }
}

/// <summary>
/// A small dialog that asks for the fields of an edit. It checks each field as far as it can, says what is wrong
/// beside the field, and enables OK only when no field has a problem. The library makes the final check.
/// </summary>
public partial class AsmInputDialog : Window
{
    private readonly IReadOnlyList<AsmInputField> _fields = [];
    private readonly List<Func<string>> _values = [];
    private readonly List<TextBlock> _problems = [];
    private readonly Func<string, Task<string?>>? _pickClip;
    private Control? _firstInput;

    public AsmInputDialog()
    {
        InitializeComponent();
        OkButton.Click += OnOk;
        CancelButton.Click += OnCancel;
    }

    /// <param name="title">The title of the dialog.</param>
    /// <param name="fields">The fields, from top to bottom.</param>
    /// <param name="pickClip">Opens the clip picker with the text of a clip field and gives the chosen clip, or null.</param>
    public AsmInputDialog(string title, IReadOnlyList<AsmInputField> fields, Func<string, Task<string?>>? pickClip = null)
        : this()
    {
        ArgumentNullException.ThrowIfNull(fields);
        Title = title;
        _fields = fields;
        _pickClip = pickClip;
        foreach (var field in fields)
            FieldsPanel.Children.Add(BuildField(field));
        Check();
    }

    /// <summary>The value of each field, in the order of the fields.</summary>
    public IReadOnlyList<string> Values => [.. _values.Select(value => value())];

    /// <summary>Shows the dialog, owned by <paramref name="owner"/>. Returns the values, or null when the user cancelled.</summary>
    public async Task<IReadOnlyList<string>?> AskAsync(Window owner) => await ShowDialog<bool>(owner) ? Values : null;

    /// <summary>The values of a <see cref="AsmInputKind.List"/>: the parts between the commas, without space, without the empty ones.</summary>
    public static IReadOnlyList<string> SplitList(string text) =>
        [.. text.Split(',').Select(part => part.Trim()).Where(part => part.Length > 0)];

    /// <summary>What is wrong with <paramref name="value"/> in <paramref name="field"/>, or null.</summary>
    public static string? ProblemOf(AsmInputField field, string value)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(value);
        switch (field.Kind)
        {
            case AsmInputKind.Name:
                if (value.Trim().Length == 0)
                    return "Enter a name.";
                return field.Taken.Contains(value, StringComparer.Ordinal) ? $"'{value}' exists already." : null;
            case AsmInputKind.Text:
                return value.Length == 0 && !field.Optional ? "Enter a value." : null;
            case AsmInputKind.List:
                var values = SplitList(value);
                if (values.Count == 0)
                    return field.Optional ? null : "Enter at least one value.";
                return values.GroupBy(v => v, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice
                    ? $"'{twice.Key}' is in the list two times."
                    : null;
            case AsmInputKind.Clip:
                if (value.Length == 0)
                    return field.Optional ? null : "Enter a clip name.";
                return AsmDocument.IsClipName(value) ? null : $"'{value}' is not a valid clip name.";
            default:
                return null;
        }
    }

    private StackPanel BuildField(AsmInputField field)
    {
        var row = new StackPanel { Spacing = 4 };
        var problem = new TextBlock { IsVisible = false };
        problem.Classes.Add("problem");
        _problems.Add(problem);

        switch (field.Kind)
        {
            case AsmInputKind.Check:
                var check = new CheckBox { Content = field.Label, IsChecked = field.Value == "true" };
                _values.Add(() => check.IsChecked == true ? "true" : "false");
                _firstInput ??= check;
                row.Children.Add(check);
                break;
            case AsmInputKind.Choice:
                var combo = new ComboBox
                {
                    ItemsSource = field.Options,
                    SelectedIndex = Math.Max(0, field.Options.ToList().IndexOf(field.Value)),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                AutomationLabel(combo, field.Label);
                _values.Add(() => combo.SelectedItem as string ?? "");
                _firstInput ??= combo;
                row.Children.Add(new TextBlock { Text = field.Label });
                row.Children.Add(combo);
                break;
            default:
                var box = new TextBox { Text = field.Value };
                AutomationLabel(box, field.Label);
                // At once on each change: TextChanged comes later, through the dispatcher.
                box.PropertyChanged += (_, e) =>
                {
                    if (e.Property == TextBox.TextProperty)
                        Check();
                };
                _values.Add(() => box.Text ?? "");
                _firstInput ??= box;
                row.Children.Add(new TextBlock { Text = field.Label });
                if (field.Kind == AsmInputKind.Clip && _pickClip is { } pick)
                {
                    var pickButton = new Button { Content = "Choose…", Margin = new Thickness(6, 0, 0, 0) };
                    pickButton.Click += async (_, _) =>
                    {
                        if (await pick(box.Text ?? "") is { Length: > 0 } clip)
                            box.Text = clip;
                    };
                    var line = new DockPanel();
                    DockPanel.SetDock(pickButton, Dock.Right);
                    line.Children.Add(pickButton);
                    line.Children.Add(box);
                    row.Children.Add(line);
                }
                else
                {
                    row.Children.Add(box);
                }
                break;
        }
        if (field.Hint is { } hint)
        {
            var text = new TextBlock { Text = hint };
            text.Classes.Add("hint");
            row.Children.Add(text);
        }
        row.Children.Add(problem);
        return row;
    }

    private static void AutomationLabel(Control control, string label) =>
        Avalonia.Automation.AutomationProperties.SetName(control, label);

    /// <summary>Shows the problem of each field, and enables OK when there is none.</summary>
    private void Check()
    {
        bool ok = true;
        for (int i = 0; i < _fields.Count; i++)
        {
            string? problem = ProblemOf(_fields[i], _values[i]());
            _problems[i].Text = problem;
            _problems[i].IsVisible = problem is not null;
            ok &= problem is null;
        }
        OkButton.IsEnabled = ok;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _firstInput?.Focus();
    }

    private void OnOk(object? sender, RoutedEventArgs e)
    {
        if (OkButton.IsEnabled)
            Close(true);
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);
}
