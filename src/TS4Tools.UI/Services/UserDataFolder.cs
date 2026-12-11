// Source: no s4pi/s4pe equivalent. Legacy s4pe kept its settings through Properties/Settings.settings and has no
//         counterpart of this class; it names the folder of the files that this application writes for the user.

namespace TS4Tools.UI.Services;

/// <summary>
/// The one place that says where the files of the user are: settings.json, recent.json and crash.log. The UI tests
/// replace the folder one time, so that no test reaches the real application-data folder of the user.
/// </summary>
/// <remarks>
/// The settings service and the crash log take <see cref="AppFolder"/>. The recent-files list of the main window
/// takes <see cref="ApplicationData"/> through <see cref="IFileSystemService.GetApplicationDataPath"/>, which a test
/// can replace with a mock, and adds <see cref="AppFolderName"/>.
/// </remarks>
internal static class UserDataFolder
{
    /// <summary>The name of the folder of the application in the application-data folder of the user.</summary>
    internal const string AppFolderName = "TS4Tools";

    private static string? _applicationDataForTesting;

    /// <summary>The application-data folder of the user. The files of the application are in its TS4Tools folder.</summary>
    internal static string ApplicationData =>
        _applicationDataForTesting ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>The folder of the files of the application: <see cref="AppFolderName"/> in <see cref="ApplicationData"/>.</summary>
    internal static string AppFolder => Path.Combine(ApplicationData, AppFolderName);

    /// <summary>
    /// Makes <paramref name="folder"/> the application-data folder for this process. The UI tests call it before any
    /// test runs. Every reader takes the folder at the time of use, so the change reaches all of them.
    /// </summary>
    internal static void UseApplicationDataForTesting(string folder) => _applicationDataForTesting = folder;
}
