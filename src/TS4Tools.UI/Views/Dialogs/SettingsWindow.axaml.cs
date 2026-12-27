using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// Settings dialog for application configuration.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Properties/Settings.settings
/// Source: legacy_references/Sims4Tools/s4pe/Settings/ExternalProgramsDialog.cs
/// </remarks>
public partial class SettingsWindow : Window
{
    private AppSettings _settings;
    private readonly List<string> _bookmarks = [];
    private readonly List<HelperSettingItem> _helperItems = [];
    private readonly ManageWrappersViewModel _wrappersViewModel = new();

    public SettingsWindow()
    {
        InitializeComponent();
        _settings = SettingsService.Instance.Settings;

        LoadSettings();
        LoadHelpers();
        WrappersView.DataContext = _wrappersViewModel;

        OkButton.Click += OkButton_Click;
        CancelButton.Click += CancelButton_Click;
        ResetButton.Click += ResetButton_Click;
        BrowseHexEditorButton.Click += BrowseHexEditorButton_Click;
        BrowseTextEditorButton.Click += BrowseTextEditorButton_Click;
        BrowseGameFolderButton.Click += BrowseGameFolderButton_Click;
        AddBookmarkButton.Click += AddBookmarkButton_Click;
        RemoveBookmarkButton.Click += RemoveBookmarkButton_Click;
        BookmarksListBox.SelectionChanged += BookmarksListBox_SelectionChanged;
        ReloadHelpersButton.Click += ReloadHelpersButton_Click;
        LicenseButton.Click += LicenseButton_Click;

        // Show settings path
        SettingsPathTextBox.Text = SettingsService.Instance.SettingsPath;

        // Show helpers folder location
        var helpersPath = Path.Combine(AppContext.BaseDirectory, "Helpers");
        HelpersLocationTextBlock.Text = $"Helpers folder: {helpersPath}";
    }

    private void LoadSettings()
    {
        // Display options
        UseNamesCheckBox.IsChecked = _settings.UseNames;
        UseTagsCheckBox.IsChecked = _settings.UseTags;
        HexOnlyCheckBox.IsChecked = _settings.HexOnly;
        ForceHexViewCheckBox.IsChecked = _settings.ForceHexView;
        EnableDDSPreviewCheckBox.IsChecked = _settings.EnableDDSPreview;
        EnableTextPreviewCheckBox.IsChecked = _settings.EnableFallbackTextPreview;
        EnableHexPreviewCheckBox.IsChecked = _settings.EnableFallbackHexPreview;
        PrettyPrintXmlCheckBox.IsChecked = _settings.PrettyPrintXml;
        HexRowSizeNumeric.Value = _settings.HexRowSize;
        PreviewZoomNumeric.Value = (decimal)_settings.PreviewZoomFactor;

        // Import options
        // Source: legacy_references/Sims4Tools/s4pe/Properties/Settings.settings AskDBCAutoSave
        PromptDbcAutosaveCheckBox.IsChecked = _settings.PromptDbcAutosave;

        // Editing (issue #295, no legacy counterpart)
        CheckSimDataAfterCommitCheckBox.IsChecked = _settings.CheckSimDataAfterCommit;

        // Updates
        // Source: legacy_references/Sims4Tools/s4pe/Settings/UpdateChecker.cs lines 68-80
        AutoCheckForUpdatesCheckBox.IsChecked = _settings.AutoCheckForUpdates;

        // External editors
        HexEditorCommandTextBox.Text = _settings.HexEditorCommand ?? "";
        HexEditorIgnoreTSCheckBox.IsChecked = _settings.HexEditorIgnoreTimestamp;
        HexEditorQuotesCheckBox.IsChecked = _settings.HexEditorWantsQuotes;
        TextEditorCommandTextBox.Text = _settings.TextEditorCommand ?? "";
        TextEditorIgnoreTSCheckBox.IsChecked = _settings.TextEditorIgnoreTimestamp;
        TextEditorQuotesCheckBox.IsChecked = _settings.TextEditorWantsQuotes;
        GameFolderTextBox.Text = _settings.GameInstallFolder ?? "";

        // Bookmarks
        _bookmarks.Clear();
        _bookmarks.AddRange(_settings.Bookmarks);
        BookmarksListBox.ItemsSource = null;
        BookmarksListBox.ItemsSource = _bookmarks;
    }

    internal async Task SaveSettingsAsync()
    {
        string? gameFolder = _settings.GameInstallFolder;

        // Display options
        _settings.UseNames = UseNamesCheckBox.IsChecked == true;
        _settings.UseTags = UseTagsCheckBox.IsChecked == true;
        _settings.HexOnly = HexOnlyCheckBox.IsChecked == true;
        _settings.ForceHexView = ForceHexViewCheckBox.IsChecked == true;
        _settings.EnableDDSPreview = EnableDDSPreviewCheckBox.IsChecked == true;
        _settings.EnableFallbackTextPreview = EnableTextPreviewCheckBox.IsChecked == true;
        _settings.EnableFallbackHexPreview = EnableHexPreviewCheckBox.IsChecked == true;
        _settings.PrettyPrintXml = PrettyPrintXmlCheckBox.IsChecked == true;
        _settings.HexRowSize = (int)(HexRowSizeNumeric.Value ?? 16);
        _settings.PreviewZoomFactor = (float)(PreviewZoomNumeric.Value ?? 1.0m);

        // Import options
        _settings.PromptDbcAutosave = PromptDbcAutosaveCheckBox.IsChecked == true;

        // Editing
        _settings.CheckSimDataAfterCommit = CheckSimDataAfterCommitCheckBox.IsChecked == true;

        // Updates
        _settings.AutoCheckForUpdates = AutoCheckForUpdatesCheckBox.IsChecked == true;

        // External editors
        _settings.HexEditorCommand = string.IsNullOrWhiteSpace(HexEditorCommandTextBox.Text) ? null : HexEditorCommandTextBox.Text;
        _settings.HexEditorIgnoreTimestamp = HexEditorIgnoreTSCheckBox.IsChecked == true;
        _settings.HexEditorWantsQuotes = HexEditorQuotesCheckBox.IsChecked == true;
        _settings.TextEditorCommand = string.IsNullOrWhiteSpace(TextEditorCommandTextBox.Text) ? null : TextEditorCommandTextBox.Text;
        _settings.TextEditorIgnoreTimestamp = TextEditorIgnoreTSCheckBox.IsChecked == true;
        _settings.TextEditorWantsQuotes = TextEditorQuotesCheckBox.IsChecked == true;
        _settings.GameInstallFolder = string.IsNullOrWhiteSpace(GameFolderTextBox.Text) ? null : GameFolderTextBox.Text.Trim();

        // Bookmarks
        _settings.Bookmarks = [.. _bookmarks];

        // Helpers
        SaveHelperSettings();

        // Wrappers - applied to the live registry, persisted as "0xTTTTTTTT:Full.Type.Name"
        // Source: legacy_references/Sims4Tools/s4pe/Settings/ManageWrappersDialog.cs lines 140-145
        _wrappersViewModel.Apply(_settings);

        await SettingsService.Instance.SaveAsync();

        // The next state machine viewer scans the new game folder. A viewer that is open keeps its result.
        if (!string.Equals(gameFolder, _settings.GameInstallFolder, StringComparison.Ordinal))
            AsmGameClipScan.ResetShared();
    }

    private async void OkButton_Click(object? sender, RoutedEventArgs e)
    {
        await SaveSettingsAsync();
        Close(true);
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(false);
    }

    private async void ResetButton_Click(object? sender, RoutedEventArgs e)
    {
        string? gameFolder = _settings.GameInstallFolder;
        await SettingsService.Instance.ResetAsync();

        // Reset installs a new settings object; show and edit that one from now on.
        _settings = SettingsService.Instance.Settings;
        LoadSettings();
        if (!string.Equals(gameFolder, _settings.GameInstallFolder, StringComparison.Ordinal))
            AsmGameClipScan.ResetShared();
    }

    private async void BrowseHexEditorButton_Click(object? sender, RoutedEventArgs e)
    {
        var path = await BrowseForExecutableAsync("Select Hex Editor");
        if (!string.IsNullOrEmpty(path))
        {
            HexEditorCommandTextBox.Text = path;
        }
    }

    private async void BrowseTextEditorButton_Click(object? sender, RoutedEventArgs e)
    {
        var path = await BrowseForExecutableAsync("Select Text Editor");
        if (!string.IsNullOrEmpty(path))
        {
            TextEditorCommandTextBox.Text = path;
        }
    }

    private async void BrowseGameFolderButton_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select Game Folder",
            AllowMultiple = false
        });

        if (folders.Count == 1 && folders[0].TryGetLocalPath() is { } path)
        {
            GameFolderTextBox.Text = path;
        }
    }

    private async Task<string?> BrowseForExecutableAsync(string title)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return null;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = ExecutableFileTypes(OperatingSystem.IsWindows())
        });

        return files.Count == 1 ? files[0].TryGetLocalPath() : null;
    }

    /// <summary>
    /// The file type filters of the picker for the hex editor and the text editor: "Executable" (<c>*.exe</c>) and
    /// "All Files" on Windows, and only "All Files" on the other systems.
    /// </summary>
    /// <param name="isWindows">True for the filters of Windows.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/ExternalProgramsDialog.Designer.cs lines 183-184 (the one
    /// filter "Program files|*.exe"). Planned difference from legacy: a program on macOS and Linux has no
    /// <c>.exe</c> extension, so those systems get no "Executable" filter. A filter with the patterns <c>*.exe</c>
    /// and <c>*</c> shows every file on Linux, but the file dialog of macOS filters by extension and lets the user
    /// select no program at all (seen on macOS 27.2 in the test of issue #376). Windows also gets "All Files", for
    /// a <c>.cmd</c> or <c>.bat</c> file.
    /// </remarks>
    internal static IReadOnlyList<FilePickerFileType> ExecutableFileTypes(bool isWindows)
    {
        var allFiles = new FilePickerFileType("All Files") { Patterns = ["*"] };
        return isWindows
            ? [new FilePickerFileType("Executable") { Patterns = ["*.exe"] }, allFiles]
            : [allFiles];
    }

    private async void AddBookmarkButton_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Add Bookmark Folder",
            AllowMultiple = false
        });

        if (folders.Count == 1 && folders[0].TryGetLocalPath() is { } path)
        {
            if (!_bookmarks.Contains(path))
            {
                _bookmarks.Add(path);
                BookmarksListBox.ItemsSource = null;
                BookmarksListBox.ItemsSource = _bookmarks;
            }
        }
    }

    private void RemoveBookmarkButton_Click(object? sender, RoutedEventArgs e)
    {
        if (BookmarksListBox.SelectedItem is string selectedPath)
        {
            _bookmarks.Remove(selectedPath);
            BookmarksListBox.ItemsSource = null;
            BookmarksListBox.ItemsSource = _bookmarks;
        }
    }

    private void BookmarksListBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        RemoveBookmarkButton.IsEnabled = BookmarksListBox.SelectedItem != null;
    }

    /// <summary>
    /// Opens the GPLv3 license in the default browser.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs HelpLicence() lines 2541-2561. Planned difference from
    /// legacy: legacy does not look at the result of the start. Here an open that fails gives a message with the URL
    /// and the cause (<see cref="SystemOpener"/>, issue #377), so that the user can open the page in a browser. This
    /// window has no status bar, so the message is a dialog.
    /// </remarks>
    private async void LicenseButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            await OpenLicenceAsync();
        }
        catch (Exception ex)
        {
            // An event handler must not end the application: the page did not open, and the user can open it by hand.
            Debug.WriteLine($"[TS4Tools] Could not open the licence: {ErrorText.Of(ex)}");
        }
    }

    /// <summary>Opens the licence page, and shows <see cref="LicenceNotOpenedMessage"/> when that failed.</summary>
    internal async Task OpenLicenceAsync()
    {
        if (await OpenLicence(MainWindowViewModel.LicenceUrl) is { } error)
        {
            await ButtonsDialog.ShowMessageAsync(this, LicenceNotOpenedMessage(error), "Licence");
        }
    }

    /// <summary>Opens the licence page; null for success, else the cause (replaceable for tests).</summary>
    internal Func<string, Task<string?>> OpenLicence { get; set; } = SystemOpener.Instance.OpenAsync;

    /// <summary>
    /// The message for a licence page that did not open: the URL, the cause and what the user can do. The cause loses
    /// a dot at its end, because a sentence follows it.
    /// </summary>
    internal static string LicenceNotOpenedMessage(string error) =>
        $"Could not open the licence {MainWindowViewModel.LicenceUrl}: "
        + $"{ErrorText.Redact(error).TrimEnd().TrimEnd('.')}. Open it in a web browser.";

    /// <summary>
    /// Loads helper definitions and creates UI items.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/ExternalProgramsDialog.cs lines 76-96
    /// </remarks>
    private void LoadHelpers()
    {
        _helperItems.Clear();

        foreach (var helper in HelperManager.Instance.AllHelpers)
        {
            var item = new HelperSettingItem
            {
                Id = helper.Id,
                Label = !string.IsNullOrEmpty(helper.Label) ? helper.Label : helper.Id,
                Description = helper.Description,
                Command = helper.Command,
                IsDisabled = _settings.DisabledHelpers.Contains(helper.Id)
            };
            _helperItems.Add(item);
        }

        HelpersItemsControl.ItemsSource = null;
        HelpersItemsControl.ItemsSource = _helperItems;
    }

    private void ReloadHelpersButton_Click(object? sender, RoutedEventArgs e)
    {
        HelperManager.Instance.Reload();
        LoadHelpers();
    }

    // async void: an event handler. It awaits the window, so that a fault reaches the handler of the dispatcher and is
    // not lost with a task that nothing reads.
    private async void HelperInfoButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HelperSettingItem item })
        {
            await ShowHelperInfoAsync(item);
        }
    }

    /// <summary>
    /// Shows information about a helper program.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/ExternalProgramsDialog.cs lines 117-131
    /// </remarks>
    internal async Task ShowHelperInfoAsync(HelperSettingItem item)
    {
        var info = $"ID: {item.Id}\n";
        info += $"Label: {item.Label}\n";
        info += $"Description: {item.Description}\n";
        info += $"Command: {item.Command}";

        // The text can be selected and copied (issue #263), as legacy: CopyableMessageBox (legacy_references/
        // Sims4Tools/s4pi Extras/CustomForms/CopyableMessageBox/CopyableMessageBoxInternal.designer.cs lines 95-103).
        await ButtonsDialog.ShowMessageAsync(this, info, $"Helper: {item.Label}");
    }

    private void SaveHelperSettings()
    {
        _settings.DisabledHelpers.Clear();
        foreach (var item in _helperItems)
        {
            if (item.IsDisabled)
            {
                _settings.DisabledHelpers.Add(item.Id);
            }
        }
    }
}

/// <summary>
/// View model item for helper settings.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/Settings/ExternalProgramsDialog.cs lines 37-73
/// </remarks>
public partial class HelperSettingItem : ObservableObject
{
    public required string Id { get; init; }
    public required string Label { get; init; }
    public string Description { get; init; } = "";
    public string Command { get; init; } = "";

    [ObservableProperty]
    private bool _isDisabled;
}
