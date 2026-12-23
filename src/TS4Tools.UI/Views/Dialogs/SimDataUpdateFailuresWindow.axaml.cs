using Avalonia.Controls;
using Avalonia.Interactivity;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// The list of the SimData that an update from tuning did not write, with the reasons (GitHub issue 347, point 1). The
/// logic is in <see cref="SimDataUpdateFailuresViewModel"/>; this view closes the window when the view model asks.
/// </summary>
/// <remarks>No legacy counterpart: s4pe does not compare a tuning with its SimData. The same pattern as
/// <see cref="SimDataUpdateWindow"/>.</remarks>
public partial class SimDataUpdateFailuresWindow : Window
{
    private SimDataUpdateFailuresViewModel? _viewModel;

    public SimDataUpdateFailuresWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Closed += OnClosed;
        CopyButton.Click += CopyButton_Click;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
        }

        _viewModel = DataContext as SimDataUpdateFailuresViewModel;
        if (_viewModel != null)
        {
            _viewModel.CloseRequested += OnCloseRequested;
        }
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    // A failure shows in the dialog (SimDataUpdateFailuresViewModel.CopyAsync never throws for a clipboard failure).
    private async void CopyButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_viewModel != null)
        {
            await _viewModel.CopyAsync(AvaloniaClipboardService.Of(this));
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
            _viewModel = null;
        }

        CopyButton.Click -= CopyButton_Click;
        DataContextChanged -= OnDataContextChanged;
        Closed -= OnClosed;
    }
}
