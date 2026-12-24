using TS4Tools.Privacy;
using TS4Tools.UI.Services;
using Xunit;

// The UI tests share one process-wide Avalonia dispatcher. BitmapLifetimeTests starts a headless session that
// rebinds it to the session's thread; a test in another class touching Dispatcher.UIThread at that moment rebinds
// it elsewhere and the session setup fails with "The calling thread cannot access this object because a different
// thread owns it" (seen on the Windows CI runner). Running the classes one at a time removes the race; the whole
// suite takes about a second either way.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

// A hook of a fake that fails inside the product code fails its test (see Mocks/FakeFailures.cs). The fixture
// reports a failure that comes in after the last test.
[assembly: TS4Tools.UI.Tests.Mocks.FailsOnFakeFailure]
[assembly: Xunit.AssemblyFixture(typeof(TS4Tools.UI.Tests.Mocks.FakeFailuresAtTheEndOfTheRun))]

namespace TS4Tools.UI.Tests
{
    /// <summary>Process-wide settings of the UI test assembly, made before any test runs.</summary>
    internal static class TestAssemblySetup
    {
        /// <summary>
        /// Error text of the UI hides nothing in this assembly. Outside a test, it hides the real user profile, and
        /// the temp folder that the tests use is below the profile on Windows (and so is a checkout below the home
        /// folder): a test that asserts error text with a real path would change with the machine. Tests of the
        /// redaction use a fake profile with <see cref="ErrorText.UseRedactor"/>.
        /// </summary>
        // The scope is never disposed, on purpose: the fallback is None for the whole test process.
        [ModuleInitializer]
        internal static void Initialize()
        {
            _ = ErrorText.UseFallback(PathRedactor.None);
            UseTempApplicationDataFolder();
            UseTempDocumentsFolder();
            UseTempSettingsFile();
            UseTempCacheFolder();
        }

        /// <summary>
        /// The application-data folder of the user in this process (<see cref="UserDataFolder.ApplicationData"/>).
        /// </summary>
        internal static readonly string ApplicationDataFolder =
            Path.Combine(Path.GetTempPath(), "ts4tools-ui-tests-appdata-" + Guid.NewGuid().ToString("N"));

        /// <summary>
        /// Points the application-data folder at a temp folder before any test runs. The settings file has its own
        /// guard, but other files of the user are in the same folder. Without this, a view model that has the real
        /// file system reads (and writes) the real recent-files list, the crash log takes its default path there,
        /// and the default settings path points there.
        /// </summary>
        private static void UseTempApplicationDataFolder()
        {
            UserDataFolder.UseApplicationDataForTesting(ApplicationDataFolder);

            // Process lifetime: the handler is never removed, on purpose.
            AppDomain.CurrentDomain.ProcessExit += DeleteApplicationDataFolder;
        }

        private static void DeleteApplicationDataFolder(object? sender, EventArgs e)
        {
            try { Directory.Delete(ApplicationDataFolder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// The Documents folder of the user in this process (<see cref="UserDataFolder.Documents"/>).
        /// </summary>
        internal static readonly string DocumentsFolder =
            Path.Combine(Path.GetTempPath(), "ts4tools-ui-tests-documents-" + Guid.NewGuid().ToString("N"));

        /// <summary>
        /// The folder of kept edits in this process (<see cref="ExternalEditFolder"/>), where the real file system
        /// writes the files of the editors and the helpers.
        /// </summary>
        internal static string EditsFolder =>
            Path.Combine(DocumentsFolder, UserDataFolder.AppFolderName, ExternalEditFolder.FolderName);

        /// <summary>
        /// Points the Documents folder at a temp folder before any test runs. The files of external edits go to a
        /// folder below Documents, and no test may write to the real Documents folder of the user.
        /// </summary>
        private static void UseTempDocumentsFolder()
        {
            UserDataFolder.UseDocumentsForTesting(DocumentsFolder);

            // Process lifetime: the handler is never removed, on purpose.
            AppDomain.CurrentDomain.ProcessExit += DeleteDocumentsFolder;
        }

        private static void DeleteDocumentsFolder(object? sender, EventArgs e)
        {
            try { Directory.Delete(DocumentsFolder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// The cache folder of the tool in this process (<see cref="Wrappers.AsmTuningCache.FolderVariable"/>).
        /// </summary>
        internal static readonly string CacheFolder =
            Path.Combine(Path.GetTempPath(), "ts4tools-ui-tests-cache-" + Guid.NewGuid().ToString("N"));

        /// <summary>
        /// Points the cache folder of the tool at a temp folder before any test runs. A main window takes its tuning
        /// cache from <see cref="Wrappers.AsmTuningCache.DefaultFolder"/>, which is a folder of the user. With this,
        /// a test that opens a state machine editor and sets no cache of its own writes only to the temp folder.
        /// </summary>
        private static void UseTempCacheFolder()
        {
            Environment.SetEnvironmentVariable(Wrappers.AsmTuningCache.FolderVariable, CacheFolder);
            AppDomain.CurrentDomain.ProcessExit += DeleteCacheFolder;
        }

        private static void DeleteCacheFolder(object? sender, EventArgs e)
        {
            try { Directory.Delete(CacheFolder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>
        /// The folder of the settings file of <see cref="SettingsService.Instance"/> in this process.
        /// </summary>
        internal static readonly string SettingsFolder =
            Path.Combine(Path.GetTempPath(), "ts4tools-ui-tests-settings-" + Guid.NewGuid().ToString("N"));

        /// <summary>
        /// Points the process-wide <see cref="SettingsService.Instance"/> at a file in a temp folder before any test
        /// runs. Code of the application saves that instance (the close of the window, the settings dialogs, the
        /// bookmarks), and its default file is the user's real settings file. A test once wrote the defaults of the
        /// test process over that file: its view model had no settings of its own, and its close saved them. With
        /// this, a test that forgets to replace the save writes only to the temp folder.
        /// </summary>
        private static void UseTempSettingsFile()
        {
            SettingsService.UseInstanceForTesting(
                SettingsService.CreateForTesting(Path.Combine(SettingsFolder, "settings.json")));

            // Process lifetime: the handler is never removed, on purpose.
            AppDomain.CurrentDomain.ProcessExit += DeleteSettingsFolder;
        }

        private static void DeleteSettingsFolder(object? sender, EventArgs e)
        {
            try { Directory.Delete(SettingsFolder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
