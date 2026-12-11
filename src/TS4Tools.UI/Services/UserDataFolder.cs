// Source: no s4pi/s4pe equivalent. Legacy s4pe kept its settings through Properties/Settings.settings and has no
//         counterpart of this class; it names the folder of the files that this application writes for the user.

namespace TS4Tools.UI.Services;

/// <summary>
/// The one place that says where the files of the user are: settings.json, recent.json and crash.log. The settings
/// service, the crash log, the recent-files list and the settings window all take the folder from here. The UI tests
/// replace it once, so that no test reaches the real application-data folder of the user.
/// </summary>
internal static class UserDataFolder
{
    private static string? _applicationDataForTesting;

    /// <summary>The application-data folder of the user. The files of the application are in its TS4Tools folder.</summary>
    internal static string ApplicationData =>
        _applicationDataForTesting ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    /// <summary>The folder of the files of the application: the TS4Tools folder in <see cref="ApplicationData"/>.</summary>
    internal static string AppFolder => Path.Combine(ApplicationData, "TS4Tools");

    /// <summary>
    /// Makes <paramref name="folder"/> the application-data folder for this process. The UI tests call it before any
    /// test runs. Every reader takes the folder at the time of use, so the change reaches all of them.
    /// </summary>
    internal static void UseApplicationDataForTesting(string folder) => _applicationDataForTesting = folder;
}
