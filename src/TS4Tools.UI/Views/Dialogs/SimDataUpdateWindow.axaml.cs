using Avalonia.Controls;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// The review of an update of SimData from tuning (GitHub issue 295, step 4). The logic is in
/// <see cref="SimDataUpdateReviewViewModel"/>; this view closes the window when the view model asks.
/// </summary>
/// <remarks>No legacy counterpart: s4pe does not compare a tuning with its SimData.</remarks>
public partial class SimDataUpdateWindow : Window
{
    private SimDataUpdateReviewViewModel? _viewModel;

    public SimDataUpdateWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Closed += OnClosed;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
        }

        _viewModel = DataContext as SimDataUpdateReviewViewModel;
        if (_viewModel != null)
        {
            _viewModel.CloseRequested += OnCloseRequested;
        }
    }

    private void OnCloseRequested(object? sender, bool update) => Close(update);

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_viewModel != null)
        {
            _viewModel.CloseRequested -= OnCloseRequested;
            _viewModel = null;
        }

        DataContextChanged -= OnDataContextChanged;
        Closed -= OnClosed;
    }
}
