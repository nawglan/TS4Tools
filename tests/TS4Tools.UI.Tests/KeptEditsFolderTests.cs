using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests of the folder of kept edits, <c>Documents/TS4Tools/Edits</c> (<see cref="ExternalEditFolder"/>, issue #179):
/// the files of the text editor, the hex editor and the helpers go there, the folder is created when it is needed,
/// the temporary folder is the fallback, and Tools > Open Kept Edits Folder opens it.
/// </summary>
/// <remarks>
/// Planned difference from legacy: s4pe writes these files to the temporary folder
/// (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 126 and 209). No test writes to the real
/// Documents folder: the mock gives <c>/mock/documents</c>, and the real file system gives the folder of
/// <see cref="TestAssemblySetup.DocumentsFolder"/>.
/// </remarks>
public sealed class KeptEditsFolderTests
{
    private static readonly ResourceKey TextKey = new(0x03B33DDF, 0, 0x3333);

    /// <summary>The folder of kept edits of <see cref="MockFileSystemService"/>.</summary>
    private static readonly string MockEditsFolder = Path.Combine("/mock/documents", "TS4Tools", "Edits");

    /// <summary>The temporary folder of <see cref="MockFileSystemService"/>, as a folder of a path.</summary>
    private static readonly string MockTempFolder = Path.GetDirectoryName(Path.Combine("/tmp/mock", "x"))!;

    // The folder of kept edits of the mock as Path.GetDirectoryName gives it for a file in it. On Windows that
    // method writes each separator as "\", and MockEditsFolder starts with "/".
    private static readonly string MockEditsFolderOfAFile = Path.GetDirectoryName(Path.Combine(MockEditsFolder, "x"))!;

    [Fact]
    public void Of_IsTheEditsFolderOfTheApplicationBelowDocuments()
    {
        ExternalEditFolder.Of(new MockFileSystemService()).Should().Be(MockEditsFolder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Of_NoDocumentsFolder_IsNull(string documents)
    {
        ExternalEditFolder.Of(new MockFileSystemService { DocumentsPath = documents }).Should().BeNull();
    }

    [Fact]
    public async Task ForRun_CreatesTheFolder()
    {
        var fs = new MockFileSystemService();

        (await ExternalEditFolder.ForRunAsync(fs)).Should().Be(MockEditsFolder);

        fs.CreatedDirectories.Should().Contain(MockEditsFolder);
    }

    [Fact]
    public async Task ForRun_NoDocumentsFolder_IsTheTemporaryFolder()
    {
        var fs = new MockFileSystemService { DocumentsPath = "" };

        (await ExternalEditFolder.ForRunAsync(fs)).Should().Be("/tmp/mock");

        fs.CreatedDirectories.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(CreateErrors))]
    public async Task ForRun_TheFolderCannotBeCreated_IsTheTemporaryFolder(Exception error)
    {
        var fs = new MockFileSystemService { CreateDirectoryError = _ => error };

        (await ExternalEditFolder.ForRunAsync(fs)).Should().Be("/tmp/mock");
    }

    public static TheoryData<Exception> CreateErrors() =>
    [
        new IOException("a file has the name of the folder"),
        new UnauthorizedAccessException("controlled folder access"),
        new NotSupportedException("bad path"),
    ];

    [Fact]
    public async Task WriteNewFile_WritesInTheEditsFolder()
    {
        var fs = new MockFileSystemService();

        var path = await ExternalEditFolder.WriteNewFileAsync(fs, "S4_x.txt", new byte[] { 1, 2 });

        path.Should().Be(Path.Combine(MockEditsFolder, "S4_x.txt"));
        fs.WrittenFiles[path].Should().Equal(1, 2);
    }

    [Fact]
    public async Task WriteNewFile_TheEditsFolderTakesNoFile_WritesInTemp_AndDeletesThePart()
    {
        var fs = new MockFileSystemService
        {
            WriteBytesError = file => file.StartsWith(MockEditsFolder, StringComparison.Ordinal)
                ? new UnauthorizedAccessException("no permission")
                : null,
            FailedWriteLeavesPartialFile = true,
        };
        var paths = new List<string>();

        var path = await ExternalEditFolder.WriteNewFileAsync(fs, "S4_x.txt", new byte[] { 1, 2 }, paths.Add);

        path.Should().Be(Path.Combine("/tmp/mock", "S4_x.txt"));
        fs.WrittenFiles.Keys.Should().Equal(path);
        paths.Should().Equal(Path.Combine(MockEditsFolder, "S4_x.txt"), path);
    }

    [Fact]
    public async Task WriteNewFile_TempFailsToo_Throws()
    {
        var fs = new MockFileSystemService { WriteBytesError = _ => new IOException("the drive is full") };

        var write = () => ExternalEditFolder.WriteNewFileAsync(fs, "S4_x.txt", new byte[] { 1 });

        await write.Should().ThrowAsync<IOException>();
    }

    [Fact]
    public void RealFileSystem_DocumentsIsTheFolderOfTheTests()
    {
        // The guard of the whole test assembly: no test reaches the real Documents folder of the user.
        FileSystemService.Instance.GetDocumentsPath().Should().Be(TestAssemblySetup.DocumentsFolder);
    }

    [Fact]
    public async Task RealFileSystem_TheFolderCannotBeCreated_IsTheTemporaryFolder()
    {
        // A file in the place of the TS4Tools folder: the create of Edits below it fails.
        var documents = Path.Combine(Path.GetTempPath(), "ts4tools-ui-documents-file-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(documents);
        File.WriteAllText(Path.Combine(documents, UserDataFolder.AppFolderName), "not a folder");
        UserDataFolder.UseDocumentsForTesting(documents);
        try
        {
            (await ExternalEditFolder.ForRunAsync(FileSystemService.Instance)).Should().Be(Path.GetTempPath());
        }
        finally
        {
            UserDataFolder.UseDocumentsForTesting(TestAssemblySetup.DocumentsFolder);
            Directory.Delete(documents, recursive: true);
        }
    }

    [Fact]
    public async Task RealFileSystem_ForRun_CreatesTheEditsFolder()
    {
        (await ExternalEditFolder.ForRunAsync(FileSystemService.Instance)).Should().Be(TestAssemblySetup.EditsFolder);

        Directory.Exists(TestAssemblySetup.EditsFolder).Should().BeTrue();
    }

    private static async Task<(MainWindowViewModel Vm, MockFileSystemService Fs)> CreateAsync(
        MockFileSystemService fs, IProcessLauncher? launcher = null)
    {
        var vm = new MainWindowViewModel(fs, new FakeDialogService(), model => new Border { DataContext = model })
        {
            ShellSettings = new AppSettings { TextEditorCommand = "ed" },
            SaveSettingsAsync = MainWindowViewModel.NoSettingsSave,
            ProcessLauncher = launcher ?? new FakeLauncher(),
        };
        var package = DbpfPackage.CreateNew();
        var text = new TextResource(TextKey, ReadOnlyMemory<byte>.Empty) { Text = "line one" };
        package.AddResource(TextKey, text.Data);
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == TextKey);
        await vm.PendingSelectionTask;
        return (vm, fs);
    }

    [Fact]
    public async Task EditInTextEditor_TheFileIsInTheEditsFolder_WhichIsCreated_AndAFileWithNoEditIsDeleted()
    {
        string? editorFile = null;
        var launcher = new FakeLauncher(args =>
        {
            editorFile = args;
            return Task.CompletedTask;
        });
        var (vm, fs) = await CreateAsync(new MockFileSystemService(), launcher);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        Path.GetDirectoryName(editorFile).Should().Be(MockEditsFolderOfAFile);
        fs.CreatedDirectories.Should().Contain(MockEditsFolder);
        fs.WrittenFiles.Should().NotContainKey(editorFile!, "a file that holds no edit is deleted as before");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A Documents folder often has a space in its path on Windows. With the "wants quotes" setting off, such a
    /// path still reaches the editor as one argument.
    /// </summary>
    [Fact]
    public async Task EditInTextEditor_TheDocumentsPathHasASpace_ThePathIsInQuotes_AlsoWithTheSettingOff()
    {
        string? arguments = null;
        var launcher = new FakeLauncher(args =>
        {
            arguments = args;
            return Task.CompletedTask;
        });
        var (vm, _) = await CreateAsync(new MockFileSystemService { DocumentsPath = "/mock/One Drive/Documents" }, launcher);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        arguments.Should().StartWith("\"" + Path.Combine("/mock/One Drive/Documents", "TS4Tools", "Edits", "S4_"))
            .And.EndWith(".txt\"");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData("/tmp/a.txt", false, "/tmp/a.txt")]
    [InlineData("/tmp/a.txt", true, "\"/tmp/a.txt\"")]
    [InlineData("/home/a b/a.txt", false, "\"/home/a b/a.txt\"")]
    [InlineData("/home/a b/a.txt", true, "\"/home/a b/a.txt\"")]
    [InlineData("/home/a\tb/a.txt", false, "\"/home/a\tb/a.txt\"")]
    public void PathArgument_QuotesWhenTheSettingAsks_OrThePathHasWhiteSpace(string path, bool wantsQuotes, string expected)
    {
        ProcessLauncher.PathArgument(path, wantsQuotes).Should().Be(expected);
    }

    [Fact]
    public async Task EditInTextEditor_NoDocumentsFolder_TheFileIsInTemp()
    {
        string? editorFile = null;
        var launcher = new FakeLauncher(args =>
        {
            editorFile = args;
            return Task.CompletedTask;
        });
        var (vm, _) = await CreateAsync(new MockFileSystemService { DocumentsPath = "" }, launcher);

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        Path.GetDirectoryName(editorFile).Should().Be(MockTempFolder);
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task EditInTextEditor_TheEditsFolderTakesNoFile_TheEditorGetsAFileInTemp_AndTheKeptFileIsNamed()
    {
        // The write in the folder of kept edits fails: the editor gets a file in the temporary folder, and a kept
        // edit names that file. The part that the failed write left is deleted.
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fileSystem = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async args =>
        {
            editorFile = args;
            await fileSystem!.WriteAllBytesAsync(args, edited);
        });
        var fs = new MockFileSystemService
        {
            WriteBytesError = file => file.StartsWith(MockEditsFolder, StringComparison.Ordinal)
                ? new IOException("the drive is full")
                : null,
            FailedWriteLeavesPartialFile = true,
        };
        fileSystem = fs;
        var (vm, _) = await CreateAsync(fs, launcher);
        fs.BeforeReadBytes = _ => throw new IOException("the file is in use");

        await vm.EditInTextEditorCommand.ExecuteAsync(null);

        Path.GetDirectoryName(editorFile).Should().Be(MockTempFolder);
        fs.WrittenFiles.Keys.Should().NotContain(f => f.StartsWith(MockEditsFolder, StringComparison.Ordinal));
        vm.StatusMessage.Should().Be($"Text editor error: the file is in use. The edited data was kept: {editorFile}. Find it later with Tools > Open Kept Edits Folder");
        fs.BeforeReadBytes = null;
        await vm.DisposeAsync();
    }

    /// <summary>A name of a file of an external edit of a resource (<see cref="ExternalEditFile.NewName"/>).</summary>
    private const string RunFile = "S4_03B33DDF_00000000_0000000000003333_20261224-101500-123Z_0a1b2c3d_my_name.xml";

    /// <summary>The name of a file of the hex editor of a row (<see cref="ExternalEditFile.PropertyHexEditName"/>).</summary>
    private const string RowFile = "ts4tools_Data_0123456789abcdef0123456789abcdef.bin";

    [Theory]
    [InlineData(RunFile)]
    [InlineData("S4_03B33DDF_00000000_0000000000003333_20261224-101500-123Z_0a1b2c3d.xml")]
    [InlineData("S4_03B33DDF_00000000_0000000000003333_20261224-101500-123Z_0a1b2c3d")]
    [InlineData("S4_03B33DDF_00000000_0000000000003333_20261224-101500-123Z_0a1b2c3d_a.b")]
    [InlineData("S4_220557DA_80000000_0123456789ABCDEF_20261224-101500-123Z_0a1b2c3d.stbl")]
    [InlineData("S4_03B33DDF_00000000_0000000000003333_20251224-101500_0a1b2c3d.xml")]
    [InlineData(RowFile)]
    [InlineData("ts4tools_[0]_0123456789abcdef0123456789abcdef.bin")]
    public void IsExternalEditFileName_TakesTheNamesOfTheFilesOfExternalEdits(string name)
    {
        ExternalEditFile.IsExternalEditFileName(name).Should().BeTrue();
    }

    [Theory]
    [InlineData("S4_03B33DDF_00000000_0000000000003333_name.xml")]
    [InlineData("S4_03B33DDF_00000000_0000000000003333.xml")]
    [InlineData("S4_03B33DDF_00000000_0000000000003333_20261224-101500-123Z_0a1b2c3dname.xml")]
    [InlineData("S4_03B33DDF_00000000_333_20261224-101500-123Z_0a1b2c3d.xml")]
    [InlineData("S4_03B33DDF_00000000_0000000000003333_my_name_20251224-101500_0a1b2c3d")]
    [InlineData("ts4tools-0123456789abcdef0123456789abcdef.txt")]
    [InlineData("ts4tools-3f2504e0-4f89-11d3-9a0c-0305e82c3301.txt")]
    [InlineData("ts4tools_Data_0123456789abcdef0123456789abcdef.txt")]
    [InlineData("ts4tools_Data_0123456789ABCDEF0123456789ABCDEF.bin")]
    [InlineData("ts4tools__0123456789abcdef0123456789abcde.bin")]
    [InlineData("other.txt")]
    public void IsExternalEditFileName_RefusesOtherNames(string name)
    {
        ExternalEditFile.IsExternalEditFileName(name).Should().BeFalse();
    }

    [Fact]
    public void IsExternalEditFileName_TakesTheNamesThatTheWritersMake()
    {
        ExternalEditFile.IsExternalEditFileName(ExternalEditFile.NewName(TextKey, ".xml", "a:name/with.dots"))
            .Should().BeTrue();
        ExternalEditFile.IsExternalEditFileName(ExternalEditFile.NewName(TextKey, "")).Should().BeTrue();
        ExternalEditFile.IsExternalEditFileName(ExternalEditFile.PropertyHexEditName("Data")).Should().BeTrue();
    }

    /// <summary>A view model of <see cref="CreateAsync"/> whose open of a folder is recorded in <paramref name="opened"/>.</summary>
    private static async Task<MainWindowViewModel> CreateForOpenAsync(MockFileSystemService fs, List<string> opened,
        string? openError = null)
    {
        var (vm, _) = await CreateAsync(fs);
        vm.OpenWithSystem = folder =>
        {
            opened.Add(folder);
            return Task.FromResult(openError);
        };
        return vm;
    }

    [Fact]
    public async Task OpenKeptEditsFolder_TheFolderExists_OpensIt_AndTheStatusHidesTheProfile()
    {
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        fs.SetupFile(Path.Combine("/tmp/mock", "S4_03B33DDF_00000000_0000000000003333_name.xml"), [1]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        // The rules of Unix on every system: the token of the profile is then "~" also on Windows, where the rules of
        // the system give "%USERPROFILE%".
        using (ErrorText.UseRedactor(new PathRedactor("/mock", null, PathRules.Unix)))
        {
            await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);
        }

        opened.Should().Equal(MockEditsFolder);
        vm.StatusMessage.Should().Be(
            $"Opened the folder of kept edits: ~{MockEditsFolder["/mock".Length..]}. It holds no file of an external edit",
            "an export name in the temporary folder is no file of an external edit");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(1, "1 file of an external edit")]
    [InlineData(2, "2 files of external edits")]
    public async Task OpenKeptEditsFolder_TheFolderExists_AndTempHoldsFilesOfEdits_SaysHowMany(int count, string files)
    {
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [1]);
        if (count > 1) fs.SetupFile(Path.Combine("/tmp/mock", RowFile), [2]);
        fs.SetupFile(Path.Combine("/tmp/mock", "ts4tools-0123456789abcdef0123456789abcdef.txt"), [3]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().Equal(MockEditsFolder);
        vm.StatusMessage.Should().Be($"Opened the folder of kept edits: {MockEditsFolder}. It holds no file of an "
            + $"external edit. The temporary folder /tmp/mock holds {files} too");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData("/mock/documents", 1, "It holds 1 file of an external edit. Its name starts")]
    [InlineData("/mock/documents", 2, "It holds 2 files of external edits. Their names start")]
    [InlineData("", 2, "It holds 2 files of external edits. Their names start")]
    public async Task OpenKeptEditsFolder_NoFolder_AndTempHoldsFilesOfEdits_OpensTemp(string documents, int count,
        string holds)
    {
        var fs = new MockFileSystemService { DocumentsPath = documents };
        fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [1]);
        if (count > 1) fs.SetupFile(Path.Combine("/tmp/mock", RowFile), [2]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().Equal("/tmp/mock");
        vm.StatusMessage.Should().Be($"Opened the temporary folder /tmp/mock. {holds} with S4_ or ts4tools_");
        fs.CreatedDirectories.Should().NotContain(MockEditsFolder, "the command does not create the folder");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_NoFolder_AndNoFileOfAnEdit_SaysWhereItLooked_AndOpensNothing()
    {
        var fs = new MockFileSystemService();
        fs.SetupFile(Path.Combine("/tmp/mock", "S4_03B33DDF_00000000_0000000000003333_name.xml"), [1]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            $"No file of an external edit is in {MockEditsFolder} (it does not exist) or in the temporary folder /tmp/mock");
        fs.CreatedDirectories.Should().NotContain(MockEditsFolder, "the command does not create the folder");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_NoDocumentsFolder_AndNoFileOfAnEdit_SaysWhereItLooked_AndOpensNothing()
    {
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(new MockFileSystemService { DocumentsPath = "" }, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            "No file of an external edit is in the temporary folder /tmp/mock. The system gives no Documents folder");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenKeptEditsFolder_TheOpenFails_SaysSo_AndNamesTheFolderAndTheCause(bool folderExists)
    {
        var fs = new MockFileSystemService();
        if (folderExists) fs.SetupDirectory(MockEditsFolder);
        else fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [1]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened, "No application is associated with the file.");

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        var folder = folderExists ? MockEditsFolder : "/tmp/mock";
        opened.Should().Equal(folder);
        vm.StatusMessage.Should().Be($"Could not open the folder {folder}: No application is associated with the "
            + "file. Open it in the file manager");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_AfterAnEditWhoseFolderCannotBeCreated_OpensTemp_AndCountsTheKeptFile()
    {
        // The folder of kept edits cannot be created (Controlled folder access): the edit goes to the temporary
        // folder, and the data that the editor saved cannot be read, so the file is kept there. The command then
        // finds it in the temporary folder.
        var edited = "<I n=\"edited\"/>"u8.ToArray();
        MockFileSystemService? fileSystem = null;
        string? editorFile = null;
        var launcher = new FakeLauncher(async args =>
        {
            editorFile = args;
            await fileSystem!.WriteAllBytesAsync(args, edited);
        });
        var fs = new MockFileSystemService { CreateDirectoryError = _ => new UnauthorizedAccessException("protected") };
        fileSystem = fs;
        var (vm, _) = await CreateAsync(fs, launcher);
        fs.BeforeReadBytes = _ => throw new IOException("the file is in use");
        await vm.EditInTextEditorCommand.ExecuteAsync(null);
        fs.BeforeReadBytes = null;
        Path.GetDirectoryName(editorFile).Should().Be(MockTempFolder);
        fs.WrittenFiles.Should().ContainKey(editorFile!, "the file holds an edit that was not applied");
        var opened = new List<string>();
        vm.OpenWithSystem = folder =>
        {
            opened.Add(folder);
            return Task.FromResult<string?>(null);
        };

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().Equal("/tmp/mock");
        vm.StatusMessage.Should().Be(
            "Opened the temporary folder /tmp/mock. It holds 1 file of an external edit. Its name starts with S4_ or ts4tools_");
        await vm.DisposeAsync();
    }
    [Theory]
    [InlineData(1, 0, "It holds 1 file of an external edit")]
    [InlineData(2, 0, "It holds 2 files of external edits")]
    [InlineData(1, 1, "It holds 1 file of an external edit. The temporary folder /tmp/mock holds 1 file of an "
        + "external edit too")]
    public async Task OpenKeptEditsFolder_TheFolderHoldsFilesOfEdits_SaysHowMany(int inFolder, int inTemp,
        string holds)
    {
        // Issue #377: the application offers no cleanup of the files that a crash left in the folder, so the status
        // shows how many there are. Other files of the folder do not count.
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        fs.SetupFile(Path.Combine(MockEditsFolder, RunFile), [1]);
        if (inFolder > 1) fs.SetupFile(Path.Combine(MockEditsFolder, RowFile), [2]);
        fs.SetupFile(Path.Combine(MockEditsFolder, "notes.txt"), [3]);
        if (inTemp > 0) fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [4]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().Equal(MockEditsFolder);
        vm.StatusMessage.Should().Be($"Opened the folder of kept edits: {MockEditsFolder}. {holds}");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_AFileHasThePathOfTheFolder_SaysSo_AndOpensNothing()
    {
        // DECISIONS.md D-0013 "Later facts": with a plain file in the place of the folder, the files of the edits go
        // to the temporary folder.
        var fs = new MockFileSystemService();
        fs.SetupFile(MockEditsFolder, [1]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            $"No file of an external edit is in the temporary folder /tmp/mock. {MockEditsFolder} is a file, not a folder");
        await vm.DisposeAsync();
    }

    /// <summary>
    /// A folder that exists and cannot be listed has no known count (issue #377): the status must not say that it
    /// holds no file.
    /// </summary>
    [Theory]
    [InlineData(true, false, "The application could not list its files")]
    [InlineData(false, true, "It holds no file of an external edit. The application could not list the temporary folder /tmp/mock")]
    [InlineData(true, true, "The application could not list its files. The application could not list the temporary folder /tmp/mock")]
    public async Task OpenKeptEditsFolder_AFolderCannotBeListed_SaysSo_AndGivesNoCount(bool edits, bool temp, string end)
    {
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        // A folder that cannot be listed holds a file of an edit: the status must not count it, and must not say "no file".
        if (edits)
        {
            fs.SetupFile(Path.Combine(MockEditsFolder, RunFile), [1]);
            fs.SetupUnlistable(MockEditsFolder);
        }

        if (temp)
        {
            fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [2]);
            fs.SetupUnlistable("/tmp/mock");
        }

        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().Equal(MockEditsFolder);
        vm.StatusMessage.Should().Be($"Opened the folder of kept edits: {MockEditsFolder}. {end}");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_TheSystemDoesNotAnswerForTheTempFolder_SaysThatItCouldNotListIt()
    {
        // The temporary folder is below a folder that the user cannot search, for example: a folder with files can
        // be there, so the status must not say that it holds no file.
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [2]);
        fs.SetupInaccessible("/tmp/mock");
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().Equal(MockEditsFolder);
        vm.StatusMessage.Should().Be($"Opened the folder of kept edits: {MockEditsFolder}. "
            + "It holds no file of an external edit. The application could not list the temporary folder /tmp/mock");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData("none", "No file of an external edit is in {0} (it does not exist). The application could not list the temporary folder /tmp/mock")]
    [InlineData("file", "The application could not list the temporary folder /tmp/mock. {0} is a file, not a folder")]
    [InlineData("inaccessible", "The application could not list the temporary folder /tmp/mock. The application could not look at {0}")]
    public async Task OpenKeptEditsFolder_NoFolder_AndTempCannotBeListed_SaysSo_AndOpensNothing(string kind, string status)
    {
        var fs = new MockFileSystemService();
        if (kind == "file") fs.SetupFile(MockEditsFolder, [1]);
        if (kind == "inaccessible") fs.SetupInaccessible(MockEditsFolder);
        fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [2]);
        fs.SetupUnlistable("/tmp/mock");
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().BeEmpty();
        vm.StatusMessage.Should().Be(string.Format(CultureInfo.InvariantCulture, status, MockEditsFolder));
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_TheSystemDoesNotAnswerForTheFolder_SaysSo_AndOpensNothing()
    {
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        fs.SetupInaccessible(MockEditsFolder);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            $"No file of an external edit is in the temporary folder /tmp/mock. The application could not look at {MockEditsFolder}");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpenKeptEditsFolder_TheFolderIsNoFolder_AndTempHoldsAFileOfAnEdit_OpensTemp(bool inaccessible)
    {
        var fs = new MockFileSystemService();
        if (inaccessible) fs.SetupInaccessible(MockEditsFolder);
        else fs.SetupFile(MockEditsFolder, [1]);
        fs.SetupFile(Path.Combine("/tmp/mock", RunFile), [2]);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened);

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().Equal("/tmp/mock");
        vm.StatusMessage.Should().Be(
            "Opened the temporary folder /tmp/mock. It holds 1 file of an external edit. Its name starts with S4_ or ts4tools_");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_TheOpenerEndsWithACode_SaysSo_AndNamesTheFolder()
    {
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        var opened = new List<string>();
        var vm = await CreateForOpenAsync(fs, opened, "The program that opens it ended with code 3");

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        vm.StatusMessage.Should().Be($"Could not open the folder {MockEditsFolder}: The program that opens it ended "
            + "with code 3. Open it in the file manager");
        await vm.DisposeAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("The program that opens it ended with code 4")]
    public async Task OpenKeptEditsFolder_AStatusOfOtherCodeDuringTheWait_StaysOverASuccess_ButNotOverAFailure(
        string? openError)
    {
        // The open waits up to two seconds for the answer of the system, and holds no busy state: other work can
        // write a status then. That status is about later work, so a success does not replace it. A failure does: it
        // is the only place that says that nothing opened.
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        var (vm, _) = await CreateAsync(fs);
        var called = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.OpenWithSystem = _ =>
        {
            called.SetResult();
            return answer.Task;
        };

        var command = vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);
        await called.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        vm.StatusMessage = "Status of other work";
        answer.SetResult(openError);
        await command;

        vm.StatusMessage.Should().Be(openError == null
            ? "Status of other work"
            : $"Could not open the folder {MockEditsFolder}: {openError}. Open it in the file manager");
        await vm.DisposeAsync();
    }
}
