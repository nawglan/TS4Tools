using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using TS4Tools.UI.Services;
using TS4Tools.UI.Views.Dialogs;

namespace TS4Tools.UI.ViewModels;

/// <summary>
/// Help menu, command line handling and the work done when the window first opens.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2425-2565 (Help menu),
/// lines 401-545 (command line) and lines 201-226 (MainForm_Shown).
/// </remarks>
public partial class MainWindowViewModel
{
    /// <summary>Where the manual lives online (README of the project).</summary>
    public const string HelpUrl = "https://github.com/nawglan/TS4Tools#readme";

    /// <summary>Where the full text of the licence can be read.</summary>
    /// <remarks>Source: MainForm.cs lines 2541-2565 (HelpLicence)</remarks>
    public const string LicenceUrl = "https://www.gnu.org/licenses/gpl-3.0.html";

    /// <summary>The warranty disclaimer.</summary>
    /// <remarks>Source: MainForm.cs lines 2509-2538 (HelpWarranty)</remarks>
    public const string WarrantyText =
        "Disclaimer of Warranty.\n\n" +
        "THERE IS NO WARRANTY FOR THE PROGRAM, TO THE EXTENT PERMITTED BY APPLICABLE LAW." +
        " EXCEPT WHEN OTHERWISE STATED IN WRITING THE COPYRIGHT HOLDERS AND/OR OTHER" +
        " PARTIES PROVIDE THE PROGRAM \"AS IS\" WITHOUT WARRANTY OF ANY KIND," +
        " EITHER EXPRESSED OR IMPLIED, INCLUDING, BUT NOT LIMITED TO," +
        " THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE." +
        " THE ENTIRE RISK AS TO THE QUALITY AND PERFORMANCE OF THE PROGRAM IS WITH YOU." +
        " SHOULD THE PROGRAM PROVE DEFECTIVE, YOU ASSUME THE COST OF ALL NECESSARY SERVICING, REPAIR OR CORRECTION.\n\n\n" +
        "Limitation of Liability.\n\n" +
        "IN NO EVENT UNLESS REQUIRED BY APPLICABLE LAW OR AGREED TO IN WRITING WILL ANY COPYRIGHT HOLDER," +
        " OR ANY OTHER PARTY WHO MODIFIES AND/OR CONVEYS THE PROGRAM AS PERMITTED ABOVE," +
        " BE LIABLE TO YOU FOR DAMAGES, INCLUDING ANY GENERAL, SPECIAL, INCIDENTAL OR CONSEQUENTIAL DAMAGES" +
        " ARISING OUT OF THE USE OR INABILITY TO USE THE PROGRAM" +
        " (INCLUDING BUT NOT LIMITED TO LOSS OF DATA OR DATA BEING RENDERED INACCURATE" +
        " OR LOSSES SUSTAINED BY YOU OR THIRD PARTIES OR A FAILURE OF THE PROGRAM TO OPERATE WITH ANY OTHER PROGRAMS)," +
        " EVEN IF SUCH HOLDER OR OTHER PARTY HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH DAMAGES.";

    /// <summary>The licence summary and the question that offers to open the full text.</summary>
    /// <remarks>Source: MainForm.cs lines 2541-2565 (HelpLicence)</remarks>
    public const string LicenceText =
        "This program is distributed under the terms of the\nGNU General Public Licence version 3.\n\n" +
        "If you wish to see the full text of the licence,\nplease visit " + LicenceUrl + ".\n\n" +
        "Do you wish to visit this site now?";

    private Action<string> _openExternal = OpenWithShell;

    /// <summary>Opens a URL or file with the operating system (replaceable for tests).</summary>
    internal Action<string> OpenExternal
    {
        get => _openExternal;
        set => _openExternal = value ?? OpenWithShell;
    }

    /// <summary>Checks for an update at start up (replaceable for tests).</summary>
    internal Func<CancellationToken, Task<UpdateCheckResult?>> StartupUpdateCheck { get; set; }
        = ct => UpdateCheckerService.Instance.DailyCheckAsync(ct);

    private static void OpenWithShell(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] Could not open {target}: {ErrorText.Of(ex)}");
        }
    }

    /// <summary>
    /// Finds what Help > Contents should open: the bundled HelpFiles/Contents.htm (preferring a
    /// folder for the UI culture, then its two letter language) or the online manual.
    /// </summary>
    /// <remarks>Source: MainForm.cs lines 2455-2470 (HelpContents)</remarks>
    internal static string ResolveHelpContents(string baseDirectory, string culture, Func<string, bool> directoryExists, Func<string, bool> fileExists)
    {
        var folder = Path.Combine(baseDirectory, "HelpFiles");
        if (!directoryExists(folder)) return HelpUrl;

        if (culture.Length > 0 && directoryExists(Path.Combine(folder, culture)))
        {
            folder = Path.Combine(folder, culture);
        }
        else if (culture.Length >= 2 && directoryExists(Path.Combine(folder, culture[..2])))
        {
            folder = Path.Combine(folder, culture[..2]);
        }

        var contents = Path.Combine(folder, "Contents.htm");
        return fileExists(contents) ? contents : HelpUrl;
    }

    /// <summary>Opens the help contents.</summary>
    [RelayCommand]
    private void HelpContents()
    {
        var target = ResolveHelpContents(
            AppContext.BaseDirectory,
            CultureInfo.CurrentUICulture.Name,
            Directory.Exists,
            File.Exists);
        OpenExternal(target);
        StatusMessage = "Opened help";
    }

    /// <summary>Shows the warranty disclaimer.</summary>
    [RelayCommand]
    private async Task HelpWarrantyAsync() => await ShowTextAsync("Warranty", WarrantyText);

    /// <summary>Shows the licence and offers to open its full text.</summary>
    [RelayCommand]
    private async Task HelpLicenceAsync()
    {
        if (await ShowTextAsync("Licence", LicenceText, yesNo: true))
        {
            OpenExternal(LicenceUrl);
        }
    }

    private Func<string, string?> _openFolder = TryOpenWithShell;

    /// <summary>
    /// Opens a folder in the file manager of the system and returns null, or returns the error text when the start
    /// failed (replaceable for tests). Unlike <see cref="OpenExternal"/>, the caller sees the failure.
    /// </summary>
    internal Func<string, string?> OpenFolder
    {
        get => _openFolder;
        set => _openFolder = value ?? TryOpenWithShell;
    }

    private static string? TryOpenWithShell(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return ErrorText.Of(ex);
        }
    }

    /// <summary>
    /// Tools > Open Kept Edits Folder: opens the folder of kept edits (<see cref="ExternalEditFolder"/>) in the file
    /// manager of the system. The status bar names a kept file only until the next status message, so this is the way
    /// back to such a file (issue #179).
    /// </summary>
    /// <remarks>
    /// <para>
    /// No legacy counterpart: s4pe keeps no file of an external edit. The command looks at the disk each time, so its
    /// answer is also right after a restart. It does not create the folder. It counts the files of external edits in
    /// the temporary folder (<see cref="ExternalEditFile.IsExternalEditFileName"/>): a write falls back to that folder
    /// when the folder of kept edits takes no file, and 0.6.2 and earlier kept their files there.
    /// </para>
    /// <list type="bullet">
    /// <item>The folder of kept edits exists: the command opens it. The status adds the count of such files in the
    /// temporary folder when there are some.</item>
    /// <item>No folder of kept edits (or no Documents folder), and such files in the temporary folder: the command
    /// opens the temporary folder and says how many such files it holds.</item>
    /// <item>No folder of kept edits and no such file: the command opens nothing, and the status says where it
    /// looked.</item>
    /// </list>
    /// <para>
    /// A start of the file manager that fails gives a status that names the folder and the cause
    /// (<see cref="OpenFolder"/>).
    /// </para>
    /// </remarks>
    [RelayCommand]
    private async Task OpenKeptEditsFolderAsync()
    {
        var temp = _fileSystem.GetTempPath();
        var inTemp = await CountExternalEditFilesAsync(temp);
        var folder = ExternalEditFolder.Of(_fileSystem);
        var exists = folder != null && (await _fileSystem.GetPathKindsAsync([folder]))[0] == PathKind.Directory;

        if (folder != null && exists)
        {
            if (OpenFolder(folder) is { } error)
            {
                StatusMessage = OpenFolderFailedMessage(folder, error);
                return;
            }

            StatusMessage = $"Opened the folder of kept edits: {ErrorText.Redact(folder)}"
                + (inTemp > 0 ? $". The temporary folder {ErrorText.Redact(temp)} holds {FilesOfEdits(inTemp)} too" : "");
            return;
        }

        if (inTemp > 0)
        {
            if (OpenFolder(temp) is { } error)
            {
                StatusMessage = OpenFolderFailedMessage(temp, error);
                return;
            }

            StatusMessage = $"Opened the temporary folder {ErrorText.Redact(temp)}. It holds {FilesOfEdits(inTemp)}. "
                + (inTemp == 1 ? "Its name starts" : "Their names start") + " with S4_ or ts4tools_";
            return;
        }

        StatusMessage = folder == null
            ? $"No file of an external edit is in the temporary folder {ErrorText.Redact(temp)}. The system gives no "
                + "Documents folder"
            : $"No file of an external edit is in {ErrorText.Redact(folder)} (it does not exist) or in the temporary "
                + $"folder {ErrorText.Redact(temp)}";
    }

    /// <summary>"1 file of an external edit" or "N files of external edits".</summary>
    private static string FilesOfEdits(int count) =>
        count == 1 ? "1 file of an external edit" : $"{count} files of external edits";

    /// <summary>
    /// The status of a start of the file manager that failed. The error loses a dot at its end, because a sentence
    /// follows it.
    /// </summary>
    private static string OpenFolderFailedMessage(string folder, string error) =>
        $"Could not open the folder {ErrorText.Redact(folder)}: {ErrorText.Redact(error).TrimEnd().TrimEnd('.')}. "
        + "Open it in the file manager";

    /// <summary>
    /// The number of files of external edits directly in <paramref name="folder"/>
    /// (<see cref="ExternalEditFile.IsExternalEditFileName"/>), listed off the UI thread. A folder that cannot be read
    /// counts 0.
    /// </summary>
    private async Task<int> CountExternalEditFilesAsync(string folder)
    {
        var resourceFiles = await _fileSystem.GetFileNamesAsync(folder, "S4_*");
        var rowFiles = await _fileSystem.GetFileNamesAsync(folder, ExternalEditFile.PropertyHexEditPrefix + "*.bin");
        return resourceFiles.Concat(rowFiles).Distinct(StringComparer.Ordinal)
            .Count(ExternalEditFile.IsExternalEditFileName);
    }

    /// <summary>
    /// Shows a text dialog over the main window. Returns whether Yes (or OK) was chosen; false
    /// when there is no window to show it over.
    /// </summary>
    private async Task<bool> ShowTextAsync(string title, string text, bool yesNo = false)
    {
        if (GetTopLevel() is not Window window) return false;

        var dialog = new TextMessageWindow(title, text, yesNo);
        return await dialog.ShowDialog<bool>(window);
    }

    /// <summary>
    /// Handles the command line, then checks for updates.
    /// </summary>
    /// <param name="args">The program arguments.</param>
    /// <remarks>
    /// Source: MainForm.cs lines 201-226 (MainForm_Shown opens the package named on the command line)
    /// and lines 2224-2227 / UpdateChecker.cs lines 68-80 (daily update check).
    /// </remarks>
    public async Task RunStartupAsync(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        // Read the Helpers folder on a worker thread now, rather than on the UI thread at the
        // first resource selection.
        var helpersLoaded = HelperPrograms.PreloadAsync();

        var options = CommandLineOptions.Parse(args);
        await OpenFromCommandLineAsync(options);
        await helpersLoaded;
        await CheckForUpdateAtStartupAsync();
    }

    /// <summary>Opens the package named on the command line and reports command line problems.</summary>
    public async Task OpenFromCommandLineAsync(CommandLineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.ShowHelp)
        {
            await ShowTextAsync("Command line options", CommandLineOptions.HelpText);
        }

        if (options.Errors.Count > 0)
        {
            // A "File not found" error names the path that was given, which can be below the user profile.
            var message = ErrorText.Redact(string.Join("\n", options.Errors));
            StatusMessage = message.Replace('\n', ' ');
            await ShowTextAsync("Command line", message);
        }

        if (options.PackagePath != null)
        {
            // A Stop of this open also ends the command line: the import below does not run. The user asked to stop,
            // and an import would then go into a new package that the user did not ask for. Legacy has no Stop here.
            // An open that fails does not end it: legacy imports into a new package then (MainForm.cs lines 209-226),
            // and so does this code.
            if (await LoadPackageWithResultAsync(options.PackagePath, readOnly: false) == PackageLoad.Stopped) return;
        }

        // Source: MainForm.cs lines 214-226 (MainForm_Shown: ImportBatch(cmdLineBatch, "-import"),
        // which creates a new package when none is open)
        if (options.ImportFiles.Count > 0)
        {
            await ImportBatchFilesAsync(options.ImportFiles, "-import");
        }
    }

    private const string UpdateDialogTitle = "TS4Tools AutoUpdate";

    /// <summary>The question shown when an update is available.</summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Settings/UpdateChecker.cs line 105</remarks>
    public const string UpdateAvailableText = "New version available\nDo you want to visit the download site now?";

    /// <summary>
    /// Runs the automatic check if enabled; when an update is available asks whether to visit the download site.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/UpdateChecker.cs lines 68-115 (DailyCheck, GetUpdate)
    /// </remarks>
    internal async Task CheckForUpdateAtStartupAsync()
    {
        if (!ShellSettings.AutoCheckForUpdates) return;

        try
        {
            var result = await StartupUpdateCheck(CancellationToken.None);
            if (result == null) return;

            if (!result.Success)
            {
                // Source: UpdateChecker.cs lines 117-127 (ShowErrorMessage: "... - will try again later")
                StatusMessage = "Problem checking for update - will try again later";
                await ResourceOpsDialogs.ShowMessageAsync(
                    $"Problem checking for update - will try again later\n{result.ErrorMessage}", UpdateDialogTitle);
                return;
            }

            if (result.UpdateAvailable)
            {
                StatusMessage = $"Update available: version {result.LatestVersion}";

                // Source: UpdateChecker.cs lines 105-114 (Yes opens the download page)
                var choice = await ResourceOpsDialogs.AskChoiceAsync(UpdateAvailableText, UpdateDialogTitle,
                    ["Yes", "No"], defaultIndex: 0, cancelIndex: 1);
                if (choice == 0)
                {
                    OpenExternal(string.IsNullOrEmpty(result.DownloadUrl) ? UpdateCheckerService.DownloadPage : result.DownloadUrl);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] Startup update check failed: {ErrorText.Of(ex)}");
        }
    }
}
