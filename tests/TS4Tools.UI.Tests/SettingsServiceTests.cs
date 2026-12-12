using AwesomeAssertions;
using TS4Tools.UI.Services;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// SettingsService saves (legacy_references/Sims4Tools/s4pe/Properties/Settings.settings is saved in place by .NET;
/// here a save goes to a temp file that is moved into place). Uses a temp settings path, never the user's file.
/// </summary>
public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ts4tools-settings-" + Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(_dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
    }

    private string[] TempFiles() => Directory.GetFiles(_dir, "settings.json.tmp*");

    [Fact]
    public async Task OverlappingSaves_AllSucceed_AndLeaveValidJsonAndNoTempFiles()
    {
        var service = SettingsService.CreateForTesting(SettingsPath);
        var failures = new List<Exception>();
        service.SaveFailed += (_, e) => { lock (failures) failures.Add(e); };

        var saves = new List<Task>();
        for (int i = 0; i < 20; i++)
        {
            service.Settings.Bookmarks.Add($"bookmark{i}");
            saves.Add(service.SaveAsync());
        }
        await Task.WhenAll(saves);

        failures.Should().BeEmpty("overlapping saves must not collide on a shared temp file");
        TempFiles().Should().BeEmpty();
        var reloaded = SettingsService.CreateForTesting(SettingsPath);
        await reloaded.LoadForTestingAsync();
        reloaded.Settings.Bookmarks.Should().HaveCount(20, "the last save wrote the newest snapshot");
    }

    [Fact]
    public async Task CancelledSave_LeavesNoTempFile_AndKeepsExistingFile()
    {
        var service = SettingsService.CreateForTesting(SettingsPath);
        service.Settings.Bookmarks.Add("kept");
        await service.SaveAsync();
        var before = await File.ReadAllTextAsync(SettingsPath);

        service.Settings.Bookmarks.Add("not saved");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var act = async () => await service.SaveAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        TempFiles().Should().BeEmpty();
        (await File.ReadAllTextAsync(SettingsPath)).Should().Be(before);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task UnwritableFolder_RaisesSaveFailed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        var service = SettingsService.CreateForTesting(SettingsPath);
        File.SetUnixFileMode(_dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        bool canWrite;
        try { File.WriteAllText(Path.Combine(_dir, "probe"), "x"); canWrite = true; }
        catch (UnauthorizedAccessException) { canWrite = false; }
        Assert.SkipWhen(canWrite, "the folder is still writable (running as root?)");

        Exception? failure = null;
        service.SaveFailed += (_, e) => failure = e;
        await service.SaveAsync();

        failure.Should().NotBeNull();
        File.Exists(SettingsPath).Should().BeFalse();
    }

    [Fact]
    public async Task Load_RemovesTempFilesLeftByInterruptedSaves()
    {
        var service = SettingsService.CreateForTesting(SettingsPath);
        service.Settings.Bookmarks.Add("saved");
        await service.SaveAsync();
        string stale = SettingsPath + ".tmp-deadbeef";
        await File.WriteAllTextAsync(stale, "{ partial");
        string unrelated = Path.Combine(_dir, "other.json.tmp-deadbeef");
        await File.WriteAllTextAsync(unrelated, "keep");

        var reloaded = SettingsService.CreateForTesting(SettingsPath);
        await reloaded.LoadForTestingAsync();

        File.Exists(stale).Should().BeFalse();
        File.Exists(unrelated).Should().BeTrue("only this settings file's temp files are removed");
        reloaded.Settings.Bookmarks.Should().Equal("saved");
    }

    [Fact]
    public async Task Instance_InTheTestProcess_SavesToATempFolder_NotToTheUsersSettingsFile()
    {
        // TestAssemblySetup installs the instance before any test runs. Without it, a test whose code saves the
        // instance (the close of the window, a settings dialog) writes the user's real settings file.
        var path = Path.GetFullPath(SettingsService.Instance.SettingsPath);
        var temp = Path.GetFullPath(Path.GetTempPath());
        var appData = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

        path.Should().StartWith(Path.TrimEndingDirectorySeparator(temp) + Path.DirectorySeparatorChar);
        path.Should().NotStartWith(Path.TrimEndingDirectorySeparator(appData) + Path.DirectorySeparatorChar);
        Path.GetDirectoryName(path).Should().Be(Path.GetFullPath(TestAssemblySetup.SettingsFolder));

        await SettingsService.Instance.SaveAsync();

        File.Exists(path).Should().BeTrue("the save writes the file of the instance");
    }

    [Fact]
    public async Task InitializeAsync_WithAnInstance_LoadsTheFileOfThatInstance()
    {
        // InitializeAsync must read the file of the installed instance and keep that instance. It must not fall
        // back to the default path. The test installs an instance of its own over a file in its own temp folder: it
        // writes no file whose path comes from the guard of the test process, so a broken guard cannot make it
        // write or delete the settings file of the user.
        var installed = SettingsService.Instance;
        var own = SettingsService.CreateForTesting(SettingsPath);
        await File.WriteAllTextAsync(SettingsPath,
            JsonSerializer.Serialize(new AppSettings { Bookmarks = ["initialize-marker"] }));
        SettingsService.UseInstanceForTesting(own);
        try
        {
            await SettingsService.InitializeAsync();

            SettingsService.Instance.Should().BeSameAs(own);
            own.Settings.Bookmarks.Should().Equal(["initialize-marker"],
                "InitializeAsync reads the file of the installed instance, and not the file at the default path");
        }
        finally
        {
            SettingsService.UseInstanceForTesting(installed);
        }
    }

    /// <summary>
    /// Runs <paramref name="test"/> with no instance in the process, as the application is before
    /// <see cref="SettingsService.InitializeAsync"/>, and then puts the instance of the test process back. The
    /// default settings path of this process is in a temp folder (TestAssemblySetup), so an instance that the test
    /// makes is no file of the user.
    /// </summary>
    private static void WithNoInstance(Action test)
    {
        var installed = SettingsService.Instance;
        SettingsService.UseInstanceForTesting(null);
        try
        {
            test();
        }
        finally
        {
            SettingsService.UseInstanceForTesting(installed);
        }
    }

    [Fact]
    public void InstallLoadedSettings_NoInstance_InstallsOneForTheFile()
    {
        var loaded = new AppSettings { Bookmarks = ["loaded"] };

        WithNoInstance(() =>
        {
            SettingsService.InstallLoadedSettings(SettingsPath, loaded);

            SettingsService.Instance.SettingsPath.Should().Be(SettingsPath);
            SettingsService.Instance.Settings.Should().BeSameAs(loaded);
        });
    }

    [Fact]
    public void InstallLoadedSettings_TheGetterMadeAnInstanceDuringTheLoad_ThatInstanceGetsTheSettings()
    {
        // The Instance getter makes an instance with defaults for the default file when there is none. If code reads
        // Instance while InitializeAsync loads that file, the loaded settings must go into that instance. Otherwise
        // the application runs on defaults, and its next save writes them over the settings file of the user.
        var loaded = new AppSettings { Bookmarks = ["loaded"] };

        WithNoInstance(() =>
        {
            var madeByTheGetter = SettingsService.Instance;

            SettingsService.InstallLoadedSettings(madeByTheGetter.SettingsPath, loaded);

            SettingsService.Instance.Should().BeSameAs(madeByTheGetter);
            madeByTheGetter.Settings.Should().BeSameAs(loaded);
        });
    }

    [Fact]
    public void InstallLoadedSettings_AnInstanceOfAnotherFileWasInstalledDuringTheLoad_ItKeepsItsSettings()
    {
        var loaded = new AppSettings { Bookmarks = ["loaded from the first file"] };
        var other = SettingsService.CreateForTesting(Path.Combine(_dir, "other.json"), new AppSettings { Bookmarks = ["other"] });

        WithNoInstance(() =>
        {
            SettingsService.UseInstanceForTesting(other);

            SettingsService.InstallLoadedSettings(SettingsPath, loaded);

            SettingsService.Instance.Should().BeSameAs(other);
            other.Settings.Bookmarks.Should().Equal("other");
        });
    }
}
