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

    private Func<string, Task<string?>> _openWithSystem = SystemOpener.Instance.OpenAsync;

    /// <summary>
    /// Opens a folder, a file or a URL with the program of the system and returns null, or returns the cause when it
    /// failed (replaceable for tests). It can wait up to <see cref="SystemOpener.ExitWait"/> for the answer of the
    /// system, off the UI thread. Each open of the view model goes through it, and the caller shows a failure in the
    /// status bar (<see cref="OpenAndReportAsync"/>).
    /// </summary>
    internal Func<string, Task<string?>> OpenWithSystem
    {
        get => _openWithSystem;
        set => _openWithSystem = value ?? SystemOpener.Instance.OpenAsync;
    }

    /// <summary>Checks for an update at start up (replaceable for tests).</summary>
    internal Func<CancellationToken, Task<UpdateCheckResult?>> StartupUpdateCheck { get; set; }
        = ct => UpdateCheckerService.Instance.DailyCheckAsync(ct);

    /// <summary>
    /// Opens <paramref name="target"/> (<see cref="OpenWithSystem"/>) and shows the result in the status bar: the
    /// status of <paramref name="failed"/> with the cause when the open failed, else <paramref name="success"/> (null
    /// keeps the status as it is).
    /// </summary>
    /// <remarks>
    /// The open can wait up to <see cref="SystemOpener.ExitWait"/>. It holds no busy state: an open does not touch the
    /// package, and the commands that open are allowed while another operation holds the state (BusyStateTests). The
    /// user can start other work during the wait, and that work can write a status. So <paramref name="success"/> is
    /// written only when the status bar still shows the text from the start of the wait: a status that other code
    /// wrote during the wait is about later work, and it stays. A failure is written always: the user asked for the
    /// open, nothing opened, and the status is the only place that says so and gives what to do instead.
    /// </remarks>
    private async Task OpenAndReportAsync(string target, string? success, Func<string, string> failed)
    {
        var before = StatusMessage;
        if (await OpenWithSystem(target) is { } error)
        {
            StatusMessage = failed(error);
        }
        else if (success != null && StatusMessage == before)
        {
            StatusMessage = success;
        }
    }

    /// <summary>
    /// The status of an open that failed: "Could not open {what} {target}: {cause}. {advice}". The cause loses a dot at
    /// its end, because a sentence follows it. <paramref name="shownTarget"/> is redacted by the caller when it is a
    /// local path, and shown as it is when it is a URL.
    /// </summary>
    internal static string OpenFailedMessage(string what, string shownTarget, string error, string advice) =>
        $"Could not open {what} {shownTarget}: {ErrorText.Redact(error).TrimEnd().TrimEnd('.')}. {advice}";

    /// <summary>What the user can do when a page or a file did not open in a browser.</summary>
    internal const string OpenInBrowserAdvice = "Open it in a web browser";

    /// <summary>
    /// The text for a licence page that did not open, with the URL and the cause. Help > Licence shows it as a status,
    /// and the licence button of the settings window as a message, so the two cannot differ.
    /// </summary>
    internal static string LicenceNotOpenedMessage(string error) =>
        OpenFailedMessage("the licence", LicenceUrl, error, OpenInBrowserAdvice);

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

    /// <summary>
    /// Gives what Help > Contents opens: <see cref="ResolveHelpContents"/> for the folder of the application
    /// (replaceable for tests, which have no HelpFiles folder).
    /// </summary>
    internal Func<string> HelpContentsTarget { get; set; } = () => ResolveHelpContents(
        AppContext.BaseDirectory,
        CultureInfo.CurrentUICulture.Name,
        Directory.Exists,
        File.Exists);

    /// <summary>
    /// Opens the help contents. The status says "Opened help", or names what did not open (a local file redacted, the
    /// URL of the online manual as it is) with the cause (<see cref="OpenAndReportAsync"/>).
    /// </summary>
    [RelayCommand]
    private async Task HelpContentsAsync()
    {
        var target = HelpContentsTarget();
        var shown = target == HelpUrl ? target : ErrorText.Redact(target);
        await OpenAndReportAsync(target, "Opened help",
            error => OpenFailedMessage("the help", shown, error, OpenInBrowserAdvice));
    }

    /// <summary>Shows the warranty disclaimer.</summary>
    [RelayCommand]
    private async Task HelpWarrantyAsync() => await ShowTextAsync("Warranty", WarrantyText);

    /// <summary>Shows the licence and offers to open its full text (<see cref="OpenLicenceAsync"/>).</summary>
    [RelayCommand]
    private async Task HelpLicenceAsync()
    {
        if (await ShowTextAsync("Licence", LicenceText, yesNo: true))
        {
            await OpenLicenceAsync();
        }
    }

    /// <summary>
    /// Opens the full text of the licence. An open that fails gives a status with the URL and the cause
    /// (<see cref="OpenAndReportAsync"/>); one that works writes no status.
    /// </summary>
    internal Task OpenLicenceAsync() => OpenAndReportAsync(LicenceUrl, null, LicenceNotOpenedMessage);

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
    /// <item>The folder of kept edits exists: the command opens it. The status says how many files of external edits
    /// it holds, also when it holds none, and adds the count of such files in the temporary folder when there are
    /// some. The application deletes a file of the folder only when the file holds nothing to keep, after its run
    /// and again when the window closes (<see cref="ExternalEditFileCleanup"/>). It never deletes a file that stays,
    /// for example a kept edit or the file of a run that did not end (DECISIONS.md, D-0013 and D-0021: it offers no
    /// cleanup). The summary of <see cref="ExternalEditFolder"/> lists the files that stay, and the count shows the
    /// user all of them. For a
    /// folder that exists and cannot be listed, the status says that the application could not list its files, and
    /// the same for the temporary folder (<see cref="CountExternalEditFilesAsync"/>).</item>
    /// <item>No folder of kept edits (or no Documents folder), and such files in the temporary folder: the command
    /// opens the temporary folder and says how many such files it holds.</item>
    /// <item>No folder of kept edits and no such file: the command opens nothing, and the status says where it
    /// looked. It says why the folder of kept edits was not looked at: it does not exist, a file has its path (the
    /// writes then go to the temporary folder, DECISIONS.md D-0013 "Later facts"), or the system did not answer the
    /// query (<see cref="PathKind.Inaccessible"/>).</item>
    /// </list>
    /// <para>
    /// An open that fails gives a status that names the folder and the cause (<see cref="OpenAndReportAsync"/>, which
    /// also says how a status that other code writes during the wait for the open is handled).
    /// </para>
    /// </remarks>
    [RelayCommand]
    private async Task OpenKeptEditsFolderAsync()
    {
        var temp = _fileSystem.GetTempPath();
        var inTemp = await CountExternalEditFilesAsync(temp);
        var folder = ExternalEditFolder.Of(_fileSystem);
        var kind = folder == null ? PathKind.None : (await _fileSystem.GetPathKindsAsync([folder]))[0];

        // What the status says about a temporary folder that could not be listed: its files are not known, so the
        // status must not say that it holds none.
        var tempNotListed = $"The application could not list the temporary folder {ErrorText.Redact(temp)}";

        if (folder != null && kind == PathKind.Directory)
        {
            var inFolder = await CountExternalEditFilesAsync(folder);
            var opened = $"Opened the folder of kept edits: {ErrorText.Redact(folder)}. "
                + (inFolder is { } count ? $"It holds {FilesOfEdits(count)}" : "The application could not list its files")
                + inTemp switch
                {
                    null => $". {tempNotListed}",
                    > 0 => $". The temporary folder {ErrorText.Redact(temp)} holds {FilesOfEdits(inTemp.Value)} too",
                    _ => "",
                };
            await OpenAndReportAsync(folder, opened, error => OpenFolderFailedMessage(folder, error));
            return;
        }

        if (inTemp > 0)
        {
            var opened = $"Opened the temporary folder {ErrorText.Redact(temp)}. It holds {FilesOfEdits(inTemp.Value)}. "
                + (inTemp == 1 ? "Its name starts" : "Their names start") + " with S4_ or ts4tools_";
            await OpenAndReportAsync(temp, opened, error => OpenFolderFailedMessage(temp, error));
            return;
        }

        var inTempText = inTemp == null
            ? tempNotListed
            : $"No file of an external edit is in the temporary folder {ErrorText.Redact(temp)}";
        StatusMessage = folder == null
            ? $"{inTempText}. The system gives no Documents folder"
            : kind switch
            {
                PathKind.File => $"{inTempText}. {ErrorText.Redact(folder)} is a file, not a folder",
                PathKind.Inaccessible => $"{inTempText}. The application could not look at {ErrorText.Redact(folder)}",
                _ when inTemp == null => $"No file of an external edit is in {ErrorText.Redact(folder)} (it does not "
                    + $"exist). {tempNotListed}",
                _ => $"No file of an external edit is in {ErrorText.Redact(folder)} (it does not exist) or in the "
                    + $"temporary folder {ErrorText.Redact(temp)}",
            };
    }

    /// <summary>"no file of an external edit", "1 file of an external edit" or "N files of external edits".</summary>
    private static string FilesOfEdits(int count) => count switch
    {
        0 => "no file of an external edit",
        1 => "1 file of an external edit",
        _ => $"{count} files of external edits",
    };

    /// <summary>The status of an open of a folder that failed (<see cref="OpenFailedMessage"/>).</summary>
    private static string OpenFolderFailedMessage(string folder, string error) =>
        OpenFailedMessage("the folder", ErrorText.Redact(folder), error, "Open it in the file manager");

    /// <summary>
    /// The number of files of external edits directly in <paramref name="folder"/>
    /// (<see cref="ExternalEditFile.IsExternalEditFileName"/>), listed off the UI thread. A folder that is missing
    /// counts 0. A folder that exists and cannot be listed gives null: the count is not known
    /// (<see cref="IFileSystemService.GetFileNamesAsync"/>).
    /// </summary>
    private async Task<int?> CountExternalEditFilesAsync(string folder)
    {
        if (await _fileSystem.GetFileNamesAsync(folder, "S4_*") is not { } resourceFiles) return null;
        if (await _fileSystem.GetFileNamesAsync(folder, ExternalEditFile.PropertyHexEditPrefix + "*.bin")
            is not { } rowFiles)
        {
            return null;
        }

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
    /// <remarks>Source: legacy_references/Sims4Tools/s4pe/Settings/UpdateChecker.cs line 119</remarks>
    public const string UpdateAvailableText = "New version available\nDo you want to visit the download site now?";

    /// <summary>
    /// Runs the automatic check if enabled; when an update is available asks whether to visit the download site.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pe/Settings/UpdateChecker.cs lines 68-129 (DailyCheck, GetUpdate)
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
                // Source: UpdateChecker.cs lines 131-139 (ShowErrorMessage: "... - will try again later")
                StatusMessage = "Problem checking for update - will try again later";
                await ResourceOpsDialogs.ShowMessageAsync(
                    $"Problem checking for update - will try again later\n{result.ErrorMessage}", UpdateDialogTitle);
                return;
            }

            if (result.UpdateAvailable)
            {
                StatusMessage = $"Update available: version {result.LatestVersion}";

                // Source: UpdateChecker.cs lines 117-127 (Yes opens the download page)
                var choice = await ResourceOpsDialogs.AskChoiceAsync(UpdateAvailableText, UpdateDialogTitle,
                    ["Yes", "No"], defaultIndex: 0, cancelIndex: 1);
                if (choice == 0)
                {
                    await OpenDownloadSiteAsync(result);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TS4Tools] Startup update check failed: {ErrorText.Of(ex)}");
        }
    }

    /// <summary>
    /// Opens the download site of an update: its download URL, else <see cref="UpdateCheckerService.DownloadPage"/>.
    /// An open that works keeps the status as it is; one that fails gives a status with the URL and the cause
    /// (<see cref="OpenAndReportAsync"/>).
    /// </summary>
    private async Task OpenDownloadSiteAsync(UpdateCheckResult result)
    {
        var url = string.IsNullOrEmpty(result.DownloadUrl) ? UpdateCheckerService.DownloadPage : result.DownloadUrl;
        await OpenAndReportAsync(url, null,
            error => OpenFailedMessage("the download site", url, error, OpenInBrowserAdvice));
    }
}
