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
    public void ForRun_CreatesTheFolder()
    {
        var fs = new MockFileSystemService();

        ExternalEditFolder.ForRun(fs).Should().Be(MockEditsFolder);

        fs.CreatedDirectories.Should().Contain(MockEditsFolder);
    }

    [Fact]
    public void ForRun_NoDocumentsFolder_IsTheTemporaryFolder()
    {
        var fs = new MockFileSystemService { DocumentsPath = "" };

        ExternalEditFolder.ForRun(fs).Should().Be("/tmp/mock");

        fs.CreatedDirectories.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(CreateErrors))]
    public void ForRun_TheFolderCannotBeCreated_IsTheTemporaryFolder(Exception error)
    {
        var fs = new MockFileSystemService { CreateDirectoryError = _ => error };

        ExternalEditFolder.ForRun(fs).Should().Be("/tmp/mock");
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
    public void RealFileSystem_TheFolderCannotBeCreated_IsTheTemporaryFolder()
    {
        // A file in the place of the TS4Tools folder: the create of Edits below it fails.
        var documents = Path.Combine(Path.GetTempPath(), "ts4tools-ui-documents-file-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(documents);
        File.WriteAllText(Path.Combine(documents, UserDataFolder.AppFolderName), "not a folder");
        UserDataFolder.UseDocumentsForTesting(documents);
        try
        {
            ExternalEditFolder.ForRun(FileSystemService.Instance).Should().Be(Path.GetTempPath());
        }
        finally
        {
            UserDataFolder.UseDocumentsForTesting(TestAssemblySetup.DocumentsFolder);
            Directory.Delete(documents, recursive: true);
        }
    }

    [Fact]
    public void RealFileSystem_ForRun_CreatesTheEditsFolder()
    {
        ExternalEditFolder.ForRun(FileSystemService.Instance).Should().Be(TestAssemblySetup.EditsFolder);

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

        Path.GetDirectoryName(editorFile).Should().Be(MockEditsFolder);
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

        arguments.Should().StartWith("\"/mock/One Drive/Documents/TS4Tools/Edits/S4_").And.EndWith(".txt\"");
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
        vm.StatusMessage.Should().Be($"Text editor error: the file is in use. The edited data was kept: {editorFile}");
        fs.BeforeReadBytes = null;
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_TheFolderExists_OpensIt_AndTheStatusHidesTheProfile()
    {
        var fs = new MockFileSystemService();
        fs.SetupDirectory(MockEditsFolder);
        var (vm, _) = await CreateAsync(fs);
        var opened = new List<string>();
        vm.OpenExternal = opened.Add;

        using (ErrorText.UseRedactor(new PathRedactor("/mock", null, PathRules.Current)))
        {
            await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);
        }

        opened.Should().Equal(MockEditsFolder);
        vm.StatusMessage.Should().Be(
            $"Opened the folder of kept edits: ~{MockEditsFolder["/mock".Length..]}");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_NoFolderYet_SaysSo_AndOpensNothing()
    {
        var (vm, fs) = await CreateAsync(new MockFileSystemService());
        var opened = new List<string>();
        vm.OpenExternal = opened.Add;

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().BeEmpty();
        vm.StatusMessage.Should().Be($"No edit was kept yet: the folder {MockEditsFolder} does not exist");
        fs.CreatedDirectories.Should().NotContain(MockEditsFolder, "the command does not create the folder");
        await vm.DisposeAsync();
    }

    [Fact]
    public async Task OpenKeptEditsFolder_NoDocumentsFolder_NamesTheTemporaryFolder()
    {
        var (vm, _) = await CreateAsync(new MockFileSystemService { DocumentsPath = "" });
        var opened = new List<string>();
        vm.OpenExternal = opened.Add;

        await vm.OpenKeptEditsFolderCommand.ExecuteAsync(null);

        opened.Should().BeEmpty();
        vm.StatusMessage.Should().Be(
            "The system gives no Documents folder, so kept edits are in the temporary folder: /tmp/mock");
        await vm.DisposeAsync();
    }
}
