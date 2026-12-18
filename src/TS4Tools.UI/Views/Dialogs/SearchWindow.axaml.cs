using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// Search dialog for finding resources in a package.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs
/// </remarks>
public partial class SearchWindow : Window, IDisposable
{
    private readonly DbpfPackage _package;
    private readonly IReadOnlyList<ResourceItemViewModel> _resources;
    private readonly List<ResourceItemViewModel> _results = [];
    private CancellationTokenSource? _searchCts;
    private bool _isSearching;
    private bool _disposed;

    /// <summary>
    /// Gets the selected resource when user clicks "Go to".
    /// </summary>
    public ResourceItemViewModel? SelectedResult { get; private set; }

    public SearchWindow()
    {
        InitializeComponent();
        _package = null!;
        _resources = [];
    }

    public SearchWindow(DbpfPackage package, IReadOnlyList<ResourceItemViewModel> resources)
    {
        InitializeComponent();
        _package = package;
        _resources = resources;

        SearchButton.Click += SearchButton_Click;
        GoToButton.Click += GoToButton_Click;
        CopyKeysButton.Click += CopyKeysButton_Click;
        ResultsListBox.SelectionChanged += ResultsListBox_SelectionChanged;
        ResultsListBox.DoubleTapped += ResultsListBox_DoubleTapped;
        SearchTextBox.KeyDown += SearchTextBox_KeyDown;
    }

    private void SearchTextBox_KeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Enter)
        {
            SearchButton_Click(sender, e);
        }
    }

    private async void SearchButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_isSearching)
        {
            // Cancel current search
            _searchCts?.Cancel();
            return;
        }

        var searchText = SearchTextBox.Text?.Trim();
        if (string.IsNullOrEmpty(searchText))
        {
            StatusText.Text = "Enter search text";
            return;
        }

        _isSearching = true;
        SearchButton.Content = "_Stop";
        _searchCts = new CancellationTokenSource();
        _results.Clear();
        ResultsListBox.ItemsSource = null;

        try
        {
            var searchMode = SearchModeCombo.SelectedIndex;
            var useRegex = UseRegexCheckBox.IsChecked == true;
            var filterByType = FilterByTypeCheckBox.IsChecked == true;
            var isBigEndian = EndiannessCombo.SelectedIndex == 1;
            uint? typeFilter = null;

            if (filterByType && !string.IsNullOrEmpty(TypeFilterTextBox.Text))
            {
                if (uint.TryParse(TypeFilterTextBox.Text.Trim(), System.Globalization.NumberStyles.HexNumber, null, out var parsedType))
                {
                    typeFilter = parsedType;
                }
            }

            StatusText.Text = "Searching...";

            await Task.Run(async () =>
            {
                var matches = new List<ResourceItemViewModel>();
                var token = _searchCts.Token;
                var total = _resources.Count;
                var processed = 0;

                System.Text.RegularExpressions.Regex? regex = null;
                if (useRegex)
                {
                    try
                    {
                        regex = new System.Text.RegularExpressions.Regex(searchText, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    }
                    catch
                    {
                        await Dispatcher.UIThread.InvokeAsync(() => StatusText.Text = "Invalid regex pattern");
                        return;
                    }
                }

                foreach (var resource in _resources)
                {
                    token.ThrowIfCancellationRequested();

                    // Apply type filter
                    if (typeFilter.HasValue && resource.Key.ResourceType != typeFilter.Value)
                    {
                        processed++;
                        continue;
                    }

                    // Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 102-146
                    bool isMatch = searchMode switch
                    {
                        0 => MatchResourceKey(resource, searchText, regex),
                        1 => MatchResourceName(resource, searchText, regex),
                        2 => await MatchHexBytesAsync(resource, searchText, isBigEndian, token), // Hex bytes
                        3 => await MatchAsciiStringAsync(resource, searchText, token), // ASCII string
                        4 => await MatchUnicodeStringAsync(resource, searchText, isBigEndian, token), // Unicode string
                        _ => false
                    };

                    if (isMatch)
                    {
                        matches.Add(resource);
                    }

                    processed++;
                    if (processed % 100 == 0)
                    {
                        var pct = processed * 100 / total;
                        await Dispatcher.UIThread.InvokeAsync(() => StatusText.Text = $"Searching... {pct}% ({matches.Count} found)");
                    }
                }

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    _results.AddRange(matches);
                    ResultsListBox.ItemsSource = _results;
                    ResultsCount.Text = $"{_results.Count} result{(_results.Count != 1 ? "s" : "")}";
                    StatusText.Text = $"Search complete";
                });
            }, _searchCts.Token);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Search cancelled";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Error: {ErrorText.Of(ex)}";
        }
        finally
        {
            _isSearching = false;
            SearchButton.Content = "_Search";
            _searchCts?.Dispose();
            _searchCts = null;
        }
    }

    // Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 64-89
    private static bool MatchResourceKey(ResourceItemViewModel resource, string searchText, System.Text.RegularExpressions.Regex? regex)
    {
        var displayKey = resource.DisplayKey;
        var typeName = resource.TypeName;

        if (regex != null)
        {
            return regex.IsMatch(displayKey) || regex.IsMatch(typeName);
        }

        return displayKey.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
               typeName.Contains(searchText, StringComparison.OrdinalIgnoreCase);
    }

    private static bool MatchResourceName(ResourceItemViewModel resource, string searchText, System.Text.RegularExpressions.Regex? regex)
    {
        // The name that the Name column shows: the name map name, else the name read from the resource (issue #268).
        var name = resource.ShownName;
        if (string.IsNullOrEmpty(name)) return false;

        if (regex != null)
        {
            return regex.IsMatch(name);
        }

        return name.Contains(searchText, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Searches for hex byte pattern in resource content.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 119-127, 279-291
    /// </remarks>
    private async Task<bool> MatchHexBytesAsync(ResourceItemViewModel resource, string hexPattern, bool bigEndian, CancellationToken token)
    {
        var pattern = ParseHexBytes(hexPattern, bigEndian);
        if (pattern == null || pattern.Length == 0) return false;

        return await SearchBytesAsync(resource, pattern, token);
    }

    /// <summary>
    /// Searches for ASCII string in resource content.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 113-118
    /// </remarks>
    private async Task<bool> MatchAsciiStringAsync(ResourceItemViewModel resource, string searchText, CancellationToken token)
    {
        var pattern = Encoding.ASCII.GetBytes(searchText);
        return await SearchBytesAsync(resource, pattern, token);
    }

    /// <summary>
    /// Searches for Unicode string in resource content.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 103-112
    /// </remarks>
    private async Task<bool> MatchUnicodeStringAsync(ResourceItemViewModel resource, string searchText, bool bigEndian, CancellationToken token)
    {
        var encoding = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
        var pattern = encoding.GetBytes(searchText);
        return await SearchBytesAsync(resource, pattern, token);
    }

    /// <summary>
    /// Searches for byte pattern in resource content.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 279-291 (search method)
    /// </remarks>
    private Task<bool> SearchBytesAsync(ResourceItemViewModel resource, byte[] pattern, CancellationToken token) =>
        ResourceContainsAsync(_package, resource, pattern, token);

    /// <summary>
    /// Reports whether the resource behind a browser row contains <paramref name="pattern"/>.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 279-291 (search reads the
    /// row's own IResourceIndexEntry). The row's entry is used rather than a key lookup so resources
    /// that share a key (duplicates) are each searched; key lookup is only the fallback for rows not
    /// backed by an index entry.
    /// </remarks>
    internal static async Task<bool> ResourceContainsAsync(
        DbpfPackage package, ResourceItemViewModel resource, byte[] pattern, CancellationToken token)
    {
        var entry = resource.Entry ?? package.Find(resource.Key);
        if (entry == null || entry.IsDeleted) return false;

        try
        {
            var data = await package.GetResourceDataAsync(entry, token);
            var bytes = data.Span;

            // Simple byte pattern search
            for (int i = 0; i <= bytes.Length - pattern.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                bool match = true;
                for (int j = 0; j < pattern.Length; j++)
                {
                    if (bytes[i + j] != pattern[j])
                    {
                        match = false;
                        break;
                    }
                }
                if (match) return true;
            }
        }
        catch
        {
            // Ignore read errors
        }

        return false;
    }

    /// <summary>
    /// Parses hex byte input with endianness support.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 119-146
    /// Supports formats:
    /// - Space-separated hex: "A0 B1 C2"
    /// - Hex string: "A0B1C2" or "0xA0B1C2"
    /// </remarks>
    private static byte[]? ParseHexBytes(string input, bool bigEndian)
    {
        input = input.Trim();

        // Handle space-separated hex bytes
        if (input.Contains(' '))
        {
            var parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var bytes = new byte[parts.Length];

            if (bigEndian)
            {
                // Big endian: reverse the order
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!byte.TryParse(parts[parts.Length - 1 - i], System.Globalization.NumberStyles.HexNumber, null, out bytes[i]))
                        return null;
                }
            }
            else
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    if (!byte.TryParse(parts[i], System.Globalization.NumberStyles.HexNumber, null, out bytes[i]))
                        return null;
                }
            }
            return bytes;
        }

        // Handle 0x prefix or plain hex
        var hex = input.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? input[2..]
            : input;

        if (hex.Length % 2 != 0)
            hex = "0" + hex;

        try
        {
            var bytes = new byte[hex.Length / 2];
            if (bigEndian)
            {
                // Big endian: reverse byte order
                for (int i = 0; i < bytes.Length; i++)
                    bytes[i] = Convert.ToByte(hex.Substring(hex.Length - 2 - (2 * i), 2), 16);
            }
            else
            {
                for (int i = 0; i < bytes.Length; i++)
                    bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }
            return bytes;
        }
        catch
        {
            return null;
        }
    }

    private void ResultsListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var hasSelection = ResultsListBox.SelectedItems?.Count > 0;
        GoToButton.IsEnabled = ResultsListBox.SelectedItem != null;
        CopyKeysButton.IsEnabled = hasSelection;
    }

    private void ResultsListBox_DoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        GoToButton_Click(sender, e);
    }

    private void GoToButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ResultsListBox.SelectedItem is ResourceItemViewModel selected)
        {
            SelectedResult = selected;
            Close(true);
        }
    }

    // Source: legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs lines 334-339
    private async void CopyKeysButton_Click(object? sender, RoutedEventArgs e)
    {
        if (ResultsListBox.SelectedItems == null) return;

        var keys = ResultsListBox.SelectedItems
            .OfType<ResourceItemViewModel>()
            .Select(r => $"S4_{r.Key.ResourceType:X8}_{r.Key.ResourceGroup:X8}_{r.Key.Instance:X16}");

        var text = string.Join(Environment.NewLine, keys);

        var count = ResultsListBox.SelectedItems.Count;

        var failure = await ClipboardCall.TryAsync(() => AvaloniaClipboardService.Of(this).SetTextAsync(text));
        StatusText.Text = CopyKeysStatus(count, failure);
    }

    /// <summary>The status line of the dialog after Copy Keys.</summary>
    /// <param name="count">How many keys the copy took.</param>
    /// <param name="failure">What the clipboard call threw; null when the copy ran.</param>
    /// <remarks>
    /// Planned difference from legacy: btnCopy_Click (legacy_references/Sims4Tools/s4pe/Tools/SearchForm.cs line 338)
    /// calls Clipboard.SetText with no catch. A copy that cannot run (no clipboard, or the clipboard throws) says so in
    /// the status line of this dialog, where a copy that worked says "Copied" (issue #257).
    /// </remarks>
    internal static string CopyKeysStatus(int count, Exception? failure) =>
        failure == null ? $"Copied {count} key(s)" : ClipboardCall.CopyFailed("The keys", failure);

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        _searchCts?.Cancel();
        Close(false);
    }

    protected override void OnClosed(EventArgs e)
    {
        Dispose();
        base.OnClosed(e);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _searchCts?.Cancel();
        _searchCts?.Dispose();
        _searchCts = null;
        GC.SuppressFinalize(this);
    }
}
