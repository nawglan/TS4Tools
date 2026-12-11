using Avalonia.Controls;
using Avalonia.Interactivity;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.UI.Views.Dialogs;

public partial class HashCalculatorWindow : Window
{
    private readonly EventHandler<TextChangedEventArgs> _textChangedHandler;

    public HashCalculatorWindow()
    {
        InitializeComponent();

        _textChangedHandler = (_, _) => Calculate();

        InputTextBox.TextChanged += _textChangedHandler;
    }

    protected override void OnClosed(EventArgs e)
    {
        InputTextBox.TextChanged -= _textChangedHandler;
        base.OnClosed(e);
    }

    private void Calculate()
    {
        var input = InputTextBox.Text ?? string.Empty;

        if (string.IsNullOrEmpty(input))
        {
            ClearResults();
            return;
        }

        // Source: legacy_references/Sims4Tools/s4pe/Tools/FNVHashDialog.cs lines 38-44. Each string overload of
        // FnvHash hashes the lower-case text, as legacy does (CS System Classes/FNVHash.cs line 50).
        var fnv32 = FnvHash.Fnv32(input);
        var fnv64 = FnvHash.Fnv64(input);
        var fnv24 = FnvHash.Fnv24(input);

        Fnv32Result.Text = fnv32.ToString(CultureInfo.InvariantCulture);
        Fnv32HexResult.Text = $"0x{fnv32:X8}";
        Fnv64Result.Text = fnv64.ToString(CultureInfo.InvariantCulture);
        Fnv64HexResult.Text = $"0x{fnv64:X16}";
        // Source: legacy_references/Sims4Tools/s4pe/Tools/FNVHashDialog.cs line 42 (tbCLIPIID). Planned difference
        // from legacy: legacy shows FNV64CLIP.GetHash of the text, which is not the rule of the game. This is the
        // instance that the game gives a clip of the name: the same value as the FNV-64 row.
        ClipIidResult.Text = $"0x{AsmDocument.ClipInstancesOf(input).Hash:X16}";
        Fnv24Result.Text = fnv24.ToString(CultureInfo.InvariantCulture);
        Fnv24HexResult.Text = $"0x{fnv24:X6}";
    }

    private void ClearResults()
    {
        Fnv32Result.Text = string.Empty;
        Fnv32HexResult.Text = string.Empty;
        Fnv64Result.Text = string.Empty;
        Fnv64HexResult.Text = string.Empty;
        ClipIidResult.Text = string.Empty;
        Fnv24Result.Text = string.Empty;
        Fnv24HexResult.Text = string.Empty;
    }

    private void CalculateButton_Click(object? sender, RoutedEventArgs e)
    {
        Calculate();
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
