using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for command line handling, the start up update check and the Help menu.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 401-545 (command line),
/// lines 201-226 (MainForm_Shown opens the package), lines 2455-2565 (Help menu) and
/// Settings/UpdateChecker.cs lines 68-80.
/// </remarks>
public sealed class ShellStartupTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            try { File.Delete(file); } catch (IOException) { }
        }
    }

    private string WritePackage()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ts4tools-shell-{Guid.NewGuid():N}.package");
        _tempFiles.Add(path);
        var package = DbpfPackage.CreateNew();
        package.AddResource(new ResourceKey(0x220557DA, 0, 1), new byte[] { 1, 2, 3 });
        package.SaveAsAsync(path).AsTask().GetAwaiter().GetResult();
        package.Dispose();
        return path;
    }

    private static MainWindowViewModel CreateViewModel(AppSettings? settings = null)
        => new(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = settings ?? new AppSettings(),
            StartupUpdateCheck = _ => Task.FromResult<UpdateCheckResult?>(null)
        };

    [Fact]
    public void CommandLine_PackageArgument_IsTheFileToOpen()
    {
        var options = CommandLineOptions.Parse(["/tmp/a.package"], _ => true);

        options.PackagePath.Should().Be("/tmp/a.package", "an absolute POSIX path is not an option");
        options.Errors.Should().BeEmpty();
    }

    [Fact]
    public void CommandLine_MissingFile_IsAnError()
    {
        var options = CommandLineOptions.Parse(["missing.package"], _ => false);

        options.PackagePath.Should().BeNull();
        options.Errors.Should().ContainSingle().Which.Should().Contain("File not found").And.Contain("missing.package");
    }

    [Fact]
    public void CommandLine_SecondPackage_IsAnError()
    {
        var options = CommandLineOptions.Parse(["a.package", "b.package"], _ => true);

        options.PackagePath.Should().Be("a.package");
        options.Errors.Should().ContainSingle().Which.Should().Be("Can only accept one package on command line");
    }

    [Fact]
    public void CommandLine_Options_AreRecognised_WithDashOrSlash()
    {
        var options = CommandLineOptions.Parse(["-test", "/help", "-HELP"], _ => false);

        options.Test.Should().BeTrue();
        options.ShowHelp.Should().BeTrue();
        options.Errors.Should().BeEmpty();
    }

    [Fact]
    public void CommandLine_UnknownOption_IsAnError()
    {
        var options = CommandLineOptions.Parse(["-frobnicate"], _ => true);

        options.Errors.Should().ContainSingle().Which.Should().Be("Invalid command line option: 'frobnicate'");
    }

    [Fact]
    public void CommandLine_Import_CollectsFilesUpToTheNextOption()
    {
        var options = CommandLineOptions.Parse(["-import", "a.bin", "b.bin", "-test"], _ => true);

        options.ImportFiles.Should().Equal("a.bin", "b.bin");
        options.Test.Should().BeTrue();
        options.PackagePath.Should().BeNull();
    }

    [Fact]
    public void CommandLine_ImportWithoutFiles_IsAnError()
    {
        CommandLineOptions.Parse(["-import"], _ => true).Errors.Should().ContainSingle()
            .Which.Should().Be("-import requires one or more files");
    }

    [Fact]
    public async Task Startup_OpensThePackageFromTheCommandLine()
    {
        var path = WritePackage();
        var vm = CreateViewModel();

        await vm.RunStartupAsync([path]);

        vm.HasOpenPackage.Should().BeTrue();
        vm.PackagePath.Should().Be(path);
        vm.Resources.Should().HaveCount(1);
        vm.PackageInfo.Rows.Should().Contain(r => r.Field == "Magic" && r.Value == "DBPF");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task Startup_WithoutArguments_OpensNothing()
    {
        var vm = CreateViewModel();

        await vm.RunStartupAsync([]);

        vm.HasOpenPackage.Should().BeFalse();
    }

    [Fact]
    public async Task Startup_MissingFile_ReportsTheProblemAndOpensNothing()
    {
        var vm = CreateViewModel();

        await vm.RunStartupAsync([Path.Combine(Path.GetTempPath(), "no-such-" + Guid.NewGuid().ToString("N") + ".package")]);

        vm.HasOpenPackage.Should().BeFalse();
        vm.StatusMessage.Should().Contain("File not found");
    }

    private static UpdateCheckResult NewVersion() => new()
    {
        Success = true,
        UpdateAvailable = true,
        LatestVersion = "9.9.9",
        DownloadUrl = "https://example.test/download"
    };

    [Fact]
    public async Task Startup_ChecksForUpdates_WhenEnabled_AndAsksToVisitTheDownloadSite()
    {
        var calls = 0;
        var ops = new FakeResourceOpsDialogService { ChoiceAnswer = 0 };
        var opened = new List<string>();
        var vm = CreateViewModel(new AppSettings { AutoCheckForUpdates = true });
        vm.ResourceOpsDialogs = ops;
        vm.OpenWithSystem = target =>
        {
            opened.Add(target);
            return Task.FromResult<string?>(null);
        };
        vm.StartupUpdateCheck = _ =>
        {
            calls++;
            return Task.FromResult<UpdateCheckResult?>(NewVersion());
        };

        await vm.RunStartupAsync([]);

        // Source: UpdateChecker.cs lines 105-114
        calls.Should().Be(1);
        vm.StatusMessage.Should().Be("Update available: version 9.9.9", "an open that works keeps the status");
        ops.Messages.Should().ContainSingle().Which.Should().Be(MainWindowViewModel.UpdateAvailableText);
        opened.Should().Equal("https://example.test/download");
    }

    [Fact]
    public async Task Startup_UpdateAvailable_No_DoesNotOpenTheDownloadSite()
    {
        var ops = new FakeResourceOpsDialogService { ChoiceAnswer = 1 };
        var opened = new List<string>();
        var vm = CreateViewModel(new AppSettings { AutoCheckForUpdates = true });
        vm.ResourceOpsDialogs = ops;
        vm.OpenWithSystem = target =>
        {
            opened.Add(target);
            return Task.FromResult<string?>(null);
        };
        vm.StartupUpdateCheck = _ => Task.FromResult<UpdateCheckResult?>(NewVersion());

        await vm.RunStartupAsync([]);

        ops.Messages.Should().ContainSingle();
        opened.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://example.test/download", "https://example.test/download")]
    [InlineData("", "https://github.com/nawglan/TS4Tools/releases")]
    public async Task Startup_UpdateAvailable_TheOpenFails_GivesTheUrlAndTheCause(string downloadUrl, string url)
    {
        var ops = new FakeResourceOpsDialogService { ChoiceAnswer = 0 };
        var vm = CreateViewModel(new AppSettings { AutoCheckForUpdates = true });
        vm.ResourceOpsDialogs = ops;
        var opened = new List<string>();
        vm.OpenWithSystem = target =>
        {
            opened.Add(target);
            return Task.FromResult<string?>("The program that opens it ended with code 4");
        };
        vm.StartupUpdateCheck = _ => Task.FromResult<UpdateCheckResult?>(new UpdateCheckResult
        {
            Success = true,
            UpdateAvailable = true,
            LatestVersion = "9.9.9",
            DownloadUrl = downloadUrl
        });

        await vm.RunStartupAsync([]);

        opened.Should().Equal(url);
        vm.StatusMessage.Should().Be($"Could not open the download site {url}: The program that opens it ended with "
            + "code 4. Open it in a web browser");
    }

    [Fact]
    public async Task Startup_UpToDateOrNotDue_ShowsNoDialog()
    {
        var ops = new FakeResourceOpsDialogService();
        var vm = CreateViewModel(new AppSettings { AutoCheckForUpdates = true });
        vm.ResourceOpsDialogs = ops;
        vm.StartupUpdateCheck = _ => Task.FromResult<UpdateCheckResult?>(new UpdateCheckResult { Success = true });

        await vm.RunStartupAsync([]);

        ops.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Startup_FailedCheck_ReportsTheProblem()
    {
        var ops = new FakeResourceOpsDialogService();
        var vm = CreateViewModel(new AppSettings { AutoCheckForUpdates = true });
        vm.ResourceOpsDialogs = ops;
        vm.StartupUpdateCheck = _ => Task.FromResult<UpdateCheckResult?>(new UpdateCheckResult { Success = false, ErrorMessage = "offline" });

        await vm.RunStartupAsync([]);

        // Source: UpdateChecker.cs lines 117-127
        ops.Messages.Should().ContainSingle().Which.Should().Contain("will try again later").And.Contain("offline");
    }

    [Fact]
    public async Task Startup_DoesNotCheckForUpdates_WhenDisabled()
    {
        var calls = 0;
        var vm = CreateViewModel(new AppSettings { AutoCheckForUpdates = false });
        vm.StartupUpdateCheck = _ =>
        {
            calls++;
            return Task.FromResult<UpdateCheckResult?>(null);
        };

        await vm.RunStartupAsync([]);

        calls.Should().Be(0);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Startup_HelpersFolderCannotBeListed_StillChecksForUpdates()
    {
        // Issue 231: the preload of the helpers threw for such a folder, so the startup stopped before the check.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        var folder = Path.Combine(Path.GetTempPath(), "ts4tools-startup-helpers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var calls = 0;
        var vm = CreateViewModel(new AppSettings { AutoCheckForUpdates = true });
        vm.HelperPrograms = new HelperManager(folder);
        vm.StartupUpdateCheck = _ =>
        {
            calls++;
            return Task.FromResult<UpdateCheckResult?>(null);
        };
        try
        {
            File.SetUnixFileMode(folder, UnixFileMode.None);

            // Without this, the test passes with no test of the fix when the folder can still be listed (a
            // privileged process, or a file system that ignores the mode): the preload then has nothing to catch.
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            await vm.Invoking(v => v.RunStartupAsync([])).Should().NotThrowAsync();
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(folder);
        }

        calls.Should().Be(1);
    }

    [Fact]
    public async Task Startup_FailingUpdateCheck_DoesNotThrow()
    {
        var vm = CreateViewModel();
        vm.StartupUpdateCheck = _ => throw new InvalidOperationException("offline");

        await vm.Invoking(v => v.RunStartupAsync([])).Should().NotThrowAsync();
    }

    [Fact]
    public void HelpContents_UsesBundledFilesForTheCulture_ElseTheOnlineManual()
    {
        var baseDir = Path.Combine("app");
        var folders = new HashSet<string>
        {
            Path.Combine(baseDir, "HelpFiles"),
            Path.Combine(baseDir, "HelpFiles", "de")
        };
        var files = new HashSet<string> { Path.Combine(baseDir, "HelpFiles", "de", "Contents.htm") };

        MainWindowViewModel.ResolveHelpContents(baseDir, "de-DE", folders.Contains, files.Contains)
            .Should().Be(Path.Combine(baseDir, "HelpFiles", "de", "Contents.htm"));
        MainWindowViewModel.ResolveHelpContents(baseDir, "fr-FR", folders.Contains, files.Contains)
            .Should().Be(MainWindowViewModel.HelpUrl, "no Contents.htm in the base folder");
        MainWindowViewModel.ResolveHelpContents(baseDir, "en-US", _ => false, _ => false)
            .Should().Be(MainWindowViewModel.HelpUrl);
    }

    [Fact]
    public async Task HelpContentsCommand_OpensTheHelp()
    {
        var vm = CreateViewModel();
        string? opened = null;
        vm.OpenWithSystem = target =>
        {
            opened = target;
            return Task.FromResult<string?>(null);
        };

        await vm.HelpContentsCommand.ExecuteAsync(null);

        opened.Should().NotBeNull();
        (opened == MainWindowViewModel.HelpUrl || opened!.EndsWith("Contents.htm", StringComparison.Ordinal)).Should().BeTrue();
        vm.StatusMessage.Should().Be("Opened help");
    }

    [Fact]
    public async Task HelpContentsCommand_TheOpenFails_NamesWhatDidNotOpen_AndTheCause()
    {
        // Issue #377: the open of the help sees a failure of the system. The online manual is shown as it is.
        var vm = CreateViewModel();
        vm.HelpContentsTarget = () => MainWindowViewModel.HelpUrl;
        string? opened = null;
        vm.OpenWithSystem = target =>
        {
            opened = target;
            return Task.FromResult<string?>("The program that opens it ended with code 3.");
        };

        await vm.HelpContentsCommand.ExecuteAsync(null);

        opened.Should().Be(MainWindowViewModel.HelpUrl);
        vm.StatusMessage.Should().Be("Could not open the help https://github.com/nawglan/TS4Tools#readme: The program "
            + "that opens it ended with code 3. Open it in a web browser");
    }

    [Fact]
    public async Task HelpContentsCommand_TheOpenOfABundledFileFails_TheStatusHidesTheProfile()
    {
        // The bundled Contents.htm is a local file, and the application can be installed below the user profile: the
        // status shows the path with the profile folder hidden, and the system gets the real path.
        var vm = CreateViewModel();
        vm.HelpContentsTarget = () => "/home/john/TS4Tools/HelpFiles/Contents.htm";
        string? opened = null;
        vm.OpenWithSystem = target =>
        {
            opened = target;
            return Task.FromResult<string?>("The program that opens it ended with code 3.");
        };

        // The rules of Unix on every system: the token of the profile is then "~" also on Windows.
        using (TS4Tools.UI.ErrorText.UseRedactor(new TS4Tools.Privacy.PathRedactor("/home/john", null, TS4Tools.Privacy.PathRules.Unix)))
        {
            await vm.HelpContentsCommand.ExecuteAsync(null);
        }

        opened.Should().Be("/home/john/TS4Tools/HelpFiles/Contents.htm");
        vm.StatusMessage.Should().Be("Could not open the help ~/TS4Tools/HelpFiles/Contents.htm: The program that opens "
            + "it ended with code 3. Open it in a web browser");
    }

    [Fact]
    public async Task OpenLicence_Success_WritesNoStatus_AndAFailureGivesTheUrlAndTheCause()
    {
        var vm = CreateViewModel();
        vm.StatusMessage = "Before";
        var opened = new List<string>();
        string? error = null;
        vm.OpenWithSystem = target =>
        {
            opened.Add(target);
            return Task.FromResult(error);
        };

        await vm.OpenLicenceAsync();
        vm.StatusMessage.Should().Be("Before");

        error = "No application is associated with the file.";
        await vm.OpenLicenceAsync();

        opened.Should().Equal(MainWindowViewModel.LicenceUrl, MainWindowViewModel.LicenceUrl);
        vm.StatusMessage.Should().Be($"Could not open the licence {MainWindowViewModel.LicenceUrl}: No application is "
            + "associated with the file. Open it in a web browser");
    }

    [Fact]
    public void HelpTexts_MatchLegacy()
    {
        MainWindowViewModel.WarrantyText.Should().Contain("Disclaimer of Warranty.")
            .And.Contain("THERE IS NO WARRANTY FOR THE PROGRAM")
            .And.Contain("Limitation of Liability.");
        MainWindowViewModel.LicenceText.Should().Contain("GNU General Public Licence version 3");
        MainWindowViewModel.LicenceUrl.Should().Be("https://www.gnu.org/licenses/gpl-3.0.html");
        CommandLineOptions.HelpText.Should().Contain("import").And.Contain("test").And.Contain("help");
    }
}
