using AwesomeAssertions;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="IFileSystemService"/> abstraction and its usage in ViewModels.
/// </summary>
public class FileSystemServiceTests
{
    [Fact]
    public void FileSystemService_Instance_IsSingleton()
    {
        // Act
        var instance1 = FileSystemService.Instance;
        var instance2 = FileSystemService.Instance;

        // Assert
        instance1.Should().BeSameAs(instance2);
    }

    [Fact]
    public void FileSystemService_CombinePath_CombinesPaths()
    {
        // Arrange
        var service = FileSystemService.Instance;

        // Act
        var result = service.CombinePath("foo", "bar", "baz");

        // Assert
        result.Should().Contain("foo");
        result.Should().Contain("bar");
        result.Should().Contain("baz");
    }

    [Fact]
    public void FileSystemService_GetFileName_ExtractsFileName()
    {
        // Arrange
        var service = FileSystemService.Instance;

        // Act
        var result = service.GetFileName("/path/to/file.txt");

        // Assert
        result.Should().Be("file.txt");
    }

    [Fact]
    public void FileSystemService_GetDirectoryName_ExtractsDirectory()
    {
        // Arrange
        var service = FileSystemService.Instance;

        // Act
        var result = service.GetDirectoryName("/path/to/file.txt");

        // Assert
        result.Should().Contain("path");
        result.Should().Contain("to");
    }

    [Fact]
    public void FileSystemService_GetTempPath_ReturnsPath()
    {
        // Arrange
        var service = FileSystemService.Instance;

        // Act
        var result = service.GetTempPath();

        // Assert
        result.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void FileSystemService_GetApplicationDataPath_ReturnsPath()
    {
        // Arrange
        var service = FileSystemService.Instance;

        // Act
        var result = service.GetApplicationDataPath();

        // Assert
        result.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void MockFileSystemService_FileExists_ReturnsFalseForNonExistentFile()
    {
        // Arrange
        var mock = new MockFileSystemService();

        // Act
        var result = mock.FileExists("/nonexistent/file.txt");

        // Assert
        result.Should().BeFalse();
        mock.OperationLog.Should().Contain("FileExists: /nonexistent/file.txt");
    }

    [Fact]
    public void MockFileSystemService_FileExists_ReturnsTrueForSetupFile()
    {
        // Arrange
        var mock = new MockFileSystemService();
        mock.SetupFile("/test/file.bin", [0x01, 0x02, 0x03]);

        // Act
        var result = mock.FileExists("/test/file.bin");

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task MockFileSystemService_ReadAllBytesAsync_ReturnsSetupContent()
    {
        // Arrange
        var mock = new MockFileSystemService();
        byte[] expected = [0xDE, 0xAD, 0xBE, 0xEF];
        mock.SetupFile("/test/data.bin", expected);

        // Act
        var result = await mock.ReadAllBytesAsync("/test/data.bin");

        // Assert
        result.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public async Task MockFileSystemService_ReadAllBytesAsync_ThrowsForNonExistentFile()
    {
        // Arrange
        var mock = new MockFileSystemService();

        // Act & Assert
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            mock.ReadAllBytesAsync("/nonexistent/file.bin"));
    }

    [Fact]
    public async Task MockFileSystemService_WriteAllBytesAsync_StoresContent()
    {
        // Arrange
        var mock = new MockFileSystemService();
        byte[] content = [0x01, 0x02, 0x03, 0x04];

        // Act
        await mock.WriteAllBytesAsync("/output/file.bin", content);

        // Assert
        mock.WrittenFiles.Should().ContainKey("/output/file.bin");
        mock.WrittenFiles["/output/file.bin"].Should().BeEquivalentTo(content);
    }

    [Fact]
    public async Task MockFileSystemService_ReadAllTextAsync_ReturnsSetupContent()
    {
        // Arrange
        var mock = new MockFileSystemService();
        mock.SetupTextFile("/test/config.json", "{\"key\": \"value\"}");

        // Act
        var result = await mock.ReadAllTextAsync("/test/config.json");

        // Assert
        result.Should().Be("{\"key\": \"value\"}");
    }

    [Fact]
    public async Task MockFileSystemService_WriteAllTextAsync_StoresContent()
    {
        // Arrange
        var mock = new MockFileSystemService();

        // Act
        await mock.WriteAllTextAsync("/output/file.txt", "Hello, World!");

        // Assert
        mock.WrittenTextFiles.Should().ContainKey("/output/file.txt");
        mock.WrittenTextFiles["/output/file.txt"].Should().Be("Hello, World!");
    }

    [Fact]
    public void MockFileSystemService_CreateDirectory_TracksCreation()
    {
        // Arrange
        var mock = new MockFileSystemService();

        // Act
        mock.CreateDirectory("/new/directory");

        // Assert
        mock.CreatedDirectories.Should().Contain("/new/directory");
        mock.OperationLog.Should().Contain("CreateDirectory: /new/directory");
    }

    [Fact]
    public void MockFileSystemService_DeleteFile_RemovesFile()
    {
        // Arrange
        var mock = new MockFileSystemService();
        mock.SetupFile("/test/file.bin", [0x01]);

        // Act
        mock.DeleteFile("/test/file.bin");

        // Assert
        mock.FileExists("/test/file.bin").Should().BeFalse();
    }

    [Fact]
    public void MockFileSystemService_GetLastWriteTimeUtc_ReturnsSetTime()
    {
        // Arrange
        var mock = new MockFileSystemService();
        var expectedTime = new DateTime(2025, 1, 15, 10, 30, 0, DateTimeKind.Utc);
        mock.SetupLastWriteTime("/test/file.bin", expectedTime);

        // Act
        var result = mock.GetLastWriteTimeUtc("/test/file.bin");

        // Assert
        result.Should().Be(expectedTime);
    }

    [Fact]
    public void MainWindowViewModel_Constructor_AcceptsMockFileSystem()
    {
        // Arrange
        var mockFileSystem = new MockFileSystemService();

        // Act
        var vm = new MainWindowViewModel(mockFileSystem);

        // Assert
        vm.Should().NotBeNull();
        vm.Title.Should().Be("TS4Tools");
    }

    [Fact]
    public void MainWindowViewModel_WithMockFileSystem_RecentFilesPathUsesAppData()
    {
        // Arrange
        var mockFileSystem = new MockFileSystemService();
        mockFileSystem.SetupTextFile(
            mockFileSystem.CombinePath(mockFileSystem.GetApplicationDataPath(), "TS4Tools", "recent.json"),
            "[\"/test/package1.package\", \"/test/package2.package\"]");

        // Act
        var vm = new MainWindowViewModel(mockFileSystem);

        // Assert
        vm.RecentFiles.Should().HaveCount(2);
        mockFileSystem.OperationLog.Should().Contain(op => op.StartsWith("FileExists:"));
    }

    [Fact]
    public void MainWindowViewModel_WithMockFileSystem_NoRecentFilesWhenFileNotExists()
    {
        // Arrange
        var mockFileSystem = new MockFileSystemService();
        // Don't set up any recent files

        // Act
        var vm = new MainWindowViewModel(mockFileSystem);

        // Assert
        vm.RecentFiles.Should().BeEmpty();
    }

    [Fact]
    public void MainWindowViewModel_DefaultConstructor_UsesRealFileSystem()
    {
        // Act - should not throw
        var vm = new MainWindowViewModel();

        // Assert
        vm.Should().NotBeNull();
    }

    [Fact]
    public void GetApplicationDataPath_InTheTestProcess_IsATempFolder_NotTheUsersFolder()
    {
        // TestAssemblySetup replaces the folder before any test runs. Without it, a view model that has the real
        // file system reads the recent-files list of the user.
        var path = Path.GetFullPath(FileSystemService.Instance.GetApplicationDataPath());
        var real = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

        path.Should().Be(Path.GetFullPath(TestAssemblySetup.ApplicationDataFolder));
        path.Should().NotBe(real);
    }

    [Fact]
    public void CrashLogDefaultPath_InTheTestProcess_IsBelowTheTempApplicationDataFolder()
    {
        var path = Path.GetFullPath(CrashLog.DefaultPath);
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(TestAssemblySetup.ApplicationDataFolder));

        path.Should().StartWith(folder + Path.DirectorySeparatorChar);
    }

    [Fact]
    public async Task MainWindowViewModel_DefaultConstructor_ReadsRecentFilesFromTheTempFolder()
    {
        // The folder comes from the temp folder of the test assembly, and not from UserDataFolder.AppFolder: if the
        // guard is broken, this test must not write and delete the real recent.json of the developer.
        var folder = Path.Combine(TestAssemblySetup.ApplicationDataFolder, UserDataFolder.AppFolderName);
        var file = Path.Combine(folder, "recent.json");
        Directory.CreateDirectory(folder);
        var recent = Path.Combine(Path.GetTempPath(), "ts4tools-recent-marker.package");
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(new[] { recent }));
        try
        {
            // The constructor starts the load and does not await it: poll until the entry appears.
            await using var vm = new MainWindowViewModel();
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (vm.RecentFiles.Count == 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(10);
            }

            vm.RecentFiles.Should().ContainSingle().Which.Path.Should().Be(recent);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void DeleteFile_WhenTheDeleteFails_DoesNotThrow()
    {
        // The export relies on this rule (see IFileSystemService.DeleteFile). Only the catch of the real service
        // holds it. On Windows the file is held open. Elsewhere the folder loses its write permission.
        var folder = Path.Combine(Path.GetTempPath(), "ts4tools-delete-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "locked.tmp");
        File.WriteAllText(file, "x");
        FileStream? held = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
            }
            else
            {
                Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process can delete in any folder");
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            }

            // The setup must make a plain delete fail, or the test would pass where nothing fails.
            var plain = () => File.Delete(file);
            var failure = plain.Should().Throw<Exception>().Which;
            (failure is IOException or UnauthorizedAccessException).Should().BeTrue("the delete fails: {0}", failure);

            var act = () => FileSystemService.Instance.DeleteFile(file);

            act.Should().NotThrow();
            File.Exists(file).Should().BeTrue();
        }
        finally
        {
            held?.Dispose();
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A temporary folder for one test, deleted by the caller.</summary>
    private static string NewTempFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ts4tools-ui-fs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public async Task FileSystemService_FileExistsAsync_TellsAFileFromAFolderAndNothing()
    {
        var folder = NewTempFolder();
        try
        {
            var file = Path.Combine(folder, "a.bin");
            await File.WriteAllBytesAsync(file, [1], TestContext.Current.CancellationToken);

            (await FileSystemService.Instance.FileExistsAsync(file)).Should().BeTrue();
            (await FileSystemService.Instance.FileExistsAsync(folder)).Should().BeFalse("a folder is no file");
            (await FileSystemService.Instance.FileExistsAsync(Path.Combine(folder, "none.bin"))).Should().BeFalse();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetPathKindsAsync_GivesTheKindOfEachPathInOrder()
    {
        var folder = NewTempFolder();
        try
        {
            var file = Path.Combine(folder, "a.bin");
            await File.WriteAllBytesAsync(file, [1], TestContext.Current.CancellationToken);
            var sub = Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName;

            var kinds = await FileSystemService.Instance.GetPathKindsAsync([file, Path.Combine(folder, "none"), sub, file]);

            kinds.Should().Equal(PathKind.File, PathKind.None, PathKind.Directory, PathKind.File);
            (await FileSystemService.Instance.GetPathKindsAsync([])).Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_DeleteFileAsync_DeletesTheFile_AndDoesNothingWhenThereIsNone()
    {
        var folder = NewTempFolder();
        try
        {
            var file = Path.Combine(folder, "a.bin");
            await File.WriteAllBytesAsync(file, [1], TestContext.Current.CancellationToken);

            await FileSystemService.Instance.DeleteFileAsync(file);
            File.Exists(file).Should().BeFalse();

            var again = () => FileSystemService.Instance.DeleteFileAsync(file);
            await again.Should().NotThrowAsync();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_WriteAllBytesAsync_TheOpenOfTheFileBlocks_TheCallReturnsAtOnce()
    {
        // File.WriteAllBytesAsync opens the file on the calling thread before it returns its task (GitHub issue 204).
        // The open of a named pipe for writing blocks until a reader opens it, as an open on a dropped share blocks:
        // the call must return its task before that open, and the write must end when a reader comes.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a named pipe in the file system (mkfifo) needs Linux or macOS");
        var folder = NewTempFolder();
        try
        {
            var pipe = Path.Combine(folder, "pipe");
            using (var mkfifo = Process.Start(new ProcessStartInfo("mkfifo", [pipe]) { UseShellExecute = false })!)
            {
                await mkfifo.WaitForExitAsync(TestContext.Current.CancellationToken);
                mkfifo.ExitCode.Should().Be(0, "mkfifo makes the pipe");
            }

            // The call is made on a thread of its own: if it blocked, the test thread would still be free to open the
            // reader that releases it, so the test fails and does not hang.
            var returned = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
            var caller = new Thread(() =>
            {
                try
                {
                    returned.SetResult(FileSystemService.Instance.WriteAllBytesAsync(pipe, new byte[] { 1, 2, 3 }));
                }
                catch (Exception ex)
                {
                    returned.SetException(ex);
                }
            })
            { IsBackground = true };
            caller.Start();

            var first = await Task.WhenAny(returned.Task, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            var returnedAtOnce = first == returned.Task;
            var completedBeforeTheReader = returnedAtOnce && (await returned.Task).IsCompleted;

            // Opens the reader in every case, so that a write that blocks the caller ends too.
            var read = new byte[4];
            int count;
            await using (var reader = new FileStream(pipe, FileMode.Open, FileAccess.Read))
            {
                var write = await returned.Task;
                await write.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
                count = await reader.ReadAsync(read, TestContext.Current.CancellationToken);
            }

            returnedAtOnce.Should().BeTrue("WriteAllBytesAsync must not open the file on the calling thread");
            completedBeforeTheReader.Should().BeFalse("the write cannot end before a reader opened the pipe");
            read[..count].Should().Equal(1, 2, 3);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
