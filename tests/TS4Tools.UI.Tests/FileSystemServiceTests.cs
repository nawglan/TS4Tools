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

    /// <summary>
    /// Issue #377: on Linux, <c>new FileInfo(path).Attributes</c> throws <see cref="UnauthorizedAccessException"/> for a
    /// path below a folder that the user cannot search (stat gives EACCES). Such a path can exist, so it is
    /// <see cref="PathKind.Inaccessible"/>, not <see cref="PathKind.None"/>. The folder itself can still be looked at.
    /// </summary>
    [Fact]
    public async Task FileSystemService_GetPathKindsAsync_APathBelowAFolderThatCannotBeSearched_IsInaccessible()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("the test takes the search permission of a folder, which Windows does not have");
            return;
        }
        var folder = NewTempFolder();
        var locked = Directory.CreateDirectory(Path.Combine(folder, "locked")).FullName;
        var inner = Directory.CreateDirectory(Path.Combine(locked, "Edits")).FullName;
        var file = Path.Combine(locked, "a.bin");
        await File.WriteAllBytesAsync(file, [1], TestContext.Current.CancellationToken);
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        try
        {
            if (Directory.Exists(inner)) Assert.Skip("the user of the test can search every folder (root)");

            var kinds = await FileSystemService.Instance.GetPathKindsAsync(
                [inner, file, Path.Combine(locked, "none"), locked]);

            kinds.Should().Equal(PathKind.Inaccessible, PathKind.Inaccessible, PathKind.Inaccessible, PathKind.Directory);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetPathKindsAsync_APathThatTheSystemRefusesAsAPath_IsNone()
    {
        var folder = NewTempFolder();
        try
        {
            // A name of 300 characters is longer than a name may be on the file systems of all three systems
            // (PathTooLongException on Linux and macOS, and on Windows the plain IOException of a name that the
            // system refuses: both still mean "no such path"), and a NUL character is in no path (ArgumentException).
            var kinds = await FileSystemService.Instance.GetPathKindsAsync(
                [Path.Combine(folder, new string('a', 300)), Path.Combine(folder, "a\0b")]);

            kinds.Should().Equal(PathKind.None, PathKind.None);

            if (OperatingSystem.IsWindows())
            {
                // Windows takes no '|' in a name, and reports it only when the query runs. On Linux and macOS such a
                // name is a valid one.
                (await FileSystemService.Instance.GetPathKindsAsync([Path.Combine(folder, "a|b")]))
                    .Should().Equal(PathKind.None);
                (await FileSystemService.Instance.GetFileNamesAsync(Path.Combine(folder, "a|b"), "*"))
                    .Should().BeEmpty("no folder can have this path");
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFileNamesAsync_GivesTheNamesOfTheMatchingFiles_AndNothingForAMissingFolder()
    {
        var folder = NewTempFolder();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, "S4_a.xml"), [1], TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(folder, "x.bin"), [1], TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(folder, "x.bin2"), [1], TestContext.Current.CancellationToken);
            Directory.CreateDirectory(Path.Combine(folder, "S4_folder"));
            Directory.CreateDirectory(Path.Combine(folder, "sub"));
            await File.WriteAllBytesAsync(Path.Combine(folder, "sub", "S4_b.xml"), [1], TestContext.Current.CancellationToken);

            (await FileSystemService.Instance.GetFileNamesAsync(folder, "S4_*")).Should().Equal("S4_a.xml");
            (await FileSystemService.Instance.GetFileNamesAsync(folder, "*.bin")).Should().Equal(
                ["x.bin"], "the match is simple: *.bin does not take x.bin2, as the Win32 match of Windows does");
            (await FileSystemService.Instance.GetFileNamesAsync(Path.Combine(folder, "none"), "*")).Should().BeEmpty();
            (await FileSystemService.Instance.GetFileNamesAsync(Path.Combine(folder, "x.bin"), "*")).Should().BeEmpty(
                "a file is no folder");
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

    /// <summary>Makes a named pipe in <paramref name="folder"/> (mkfifo) and returns its path.</summary>
    private static async Task<string> MakeFifoAsync(string folder)
    {
        var pipe = Path.Combine(folder, "pipe");
        using var mkfifo = Process.Start(new ProcessStartInfo("mkfifo", [pipe]) { UseShellExecute = false })!;
        await mkfifo.WaitForExitAsync(TestContext.Current.CancellationToken);
        mkfifo.ExitCode.Should().Be(0, "mkfifo makes the pipe");
        return pipe;
    }

    /// <summary>
    /// Calls <paramref name="call"/> on a thread of its own and waits up to 10 seconds for it to return its task. If
    /// the call blocked, the test thread is still free to open the other end of the pipe, so the test fails and does
    /// not hang.
    /// </summary>
    private static async Task<(bool ReturnedAtOnce, Task<T> Returned)> CallOnItsOwnThreadAsync<T>(Func<T> call)
    {
        var returned = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var caller = new Thread(() =>
        {
            try
            {
                returned.SetResult(call());
            }
            catch (Exception ex)
            {
                returned.SetException(ex);
            }
        })
        { IsBackground = true };
        caller.Start();
        var first = await Task.WhenAny(returned.Task, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        return (first == returned.Task, returned.Task);
    }

    /// <summary>
    /// Opens the end <paramref name="access"/> of the pipe with a time limit of 10 seconds. The open blocks until the
    /// other end is opened. If the call under test failed before it opened its end, no one comes: the test then opens
    /// the other end itself, which releases the open, and fails, so that it does not hang.
    /// </summary>
    private static async Task<FileStream> OpenEndAsync(string pipe, FileAccess access, string what)
    {
        var open = Task.Run(() => new FileStream(pipe, FileMode.Open, access));
        if (await Task.WhenAny(open, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)) == open)
        {
            return await open;
        }
        var other = access == FileAccess.Read ? FileAccess.Write : FileAccess.Read;
        await using (new FileStream(pipe, FileMode.Open, other))
        {
            await (await open).DisposeAsync();
        }
        Assert.Fail($"{what} never opened its end of the pipe");
        throw new UnreachableException();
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
            var pipe = await MakeFifoAsync(folder);

            var (returnedAtOnce, returned) = await CallOnItsOwnThreadAsync(
                () => FileSystemService.Instance.WriteAllBytesAsync(pipe, new byte[] { 1, 2, 3 }));
            var completedBeforeTheReader = returnedAtOnce && (await returned).IsCompleted;

            // Opens the reader in every case, so that a write that blocks the caller ends too.
            var read = new byte[4];
            int count;
            await using (var reader = await OpenEndAsync(pipe, FileAccess.Read, "the write"))
            {
                var write = await returned;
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

    [Fact]
    public async Task FileSystemService_ReadAllBytesAsync_TheOpenOfTheFileBlocks_TheCallReturnsAtOnce()
    {
        // File.ReadAllBytesAsync opens the file on the calling thread too. The open of a named pipe for reading blocks
        // until a writer opens it.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a named pipe in the file system (mkfifo) needs Linux or macOS");
        var folder = NewTempFolder();
        try
        {
            var pipe = await MakeFifoAsync(folder);

            var (returnedAtOnce, returned) = await CallOnItsOwnThreadAsync(
                () => FileSystemService.Instance.ReadAllBytesAsync(pipe));
            var completedBeforeTheWriter = returnedAtOnce && (await returned).IsCompleted;

            await using (var writer = await OpenEndAsync(pipe, FileAccess.Write, "the read"))
            {
                await writer.WriteAsync(new byte[] { 4, 5, 6 }, TestContext.Current.CancellationToken);
            }
            var read = await (await returned).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

            returnedAtOnce.Should().BeTrue("ReadAllBytesAsync must not open the file on the calling thread");
            completedBeforeTheWriter.Should().BeFalse("the read cannot end before a writer opened the pipe");
            read.Should().Equal(4, 5, 6);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_ReadAllTextAsync_AndWriteAllTextAsync_TheOpenOfTheFileBlocks_TheCallsReturnAtOnce()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a named pipe in the file system (mkfifo) needs Linux or macOS");
        var folder = NewTempFolder();
        try
        {
            var pipe = await MakeFifoAsync(folder);

            // The read of the text comes first: with no writer its open blocks, so a read that opens on the calling
            // thread fails here. Then the write of the text is the writer of the pipe. (A write that opens on the
            // calling thread would not block here, because the reader waits: the test of the threads covers it.)
            var (readReturned, read) = await CallOnItsOwnThreadAsync(
                () => FileSystemService.Instance.ReadAllTextAsync(pipe));
            var readCompletedAlone = readReturned && (await read).IsCompleted;
            var (writeReturned, write) = await CallOnItsOwnThreadAsync(
                () => FileSystemService.Instance.WriteAllTextAsync(pipe, "text"));
            if (!readReturned && !writeReturned)
            {
                // Cannot happen: the write pairs with the blocked read. Kept so that no change can make the test hang.
                await using var release = await OpenEndAsync(pipe, FileAccess.Write, "the release");
            }

            readReturned.Should().BeTrue("ReadAllTextAsync must not open the file on the calling thread");
            writeReturned.Should().BeTrue("WriteAllTextAsync must not block on the open of a pipe with a reader");
            readCompletedAlone.Should().BeFalse("the read cannot end before a writer opened the pipe");
            await (await write).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            (await (await read).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Should().Be("text");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_EveryAsyncCall_DoesItsWorkOffTheCallingThread()
    {
        // A stat (File.Exists, the attributes) cannot be blocked with a named pipe, so the seam of the service records
        // the thread of the work. The calls are made from a thread with a context of its own, as from the UI thread.
        var folder = NewTempFolder();
        using var ui = new SingleThreadSynchronizationContext();
        try
        {
            var file = Path.Combine(folder, "a.bin");
            await File.WriteAllBytesAsync(file, [1], TestContext.Current.CancellationToken);
            var threads = new ConcurrentBag<(string Call, int Thread)>();
            var service = new FileSystemService((call, _) => threads.Add((call, Environment.CurrentManagedThreadId)));

            await ui.RunAsync(async () =>
            {
                (await service.FileExistsAsync(file)).Should().BeTrue();
                (await service.GetPathKindsAsync([file, folder])).Should().Equal(PathKind.File, PathKind.Directory);
                await service.WriteAllTextAsync(Path.Combine(folder, "b.txt"), "b");
                (await service.ReadAllTextAsync(Path.Combine(folder, "b.txt"))).Should().Be("b");
                await service.WriteAllBytesAsync(Path.Combine(folder, "c.bin"), new byte[] { 2 });
                (await service.ReadAllBytesAsync(Path.Combine(folder, "c.bin"))).Should().Equal(2);
                await service.DeleteFileAsync(file);
                await service.CreateDirectoryAsync(Path.Combine(folder, "d", "e"));
                (await service.GetFileNamesAsync(folder, "*.txt")).Should().Equal("b.txt");
                (await service.GetFilesRecursiveAsync(Path.Combine(folder, "d"))).Should().BeEmpty();
            });

            Directory.Exists(Path.Combine(folder, "d", "e")).Should().BeTrue();
            threads.Select(t => t.Call).Distinct().Should().BeEquivalentTo(
                "FileExistsAsync", "GetPathKindsAsync", "WriteAllTextAsync", "ReadAllTextAsync", "WriteAllBytesAsync",
                "ReadAllBytesAsync", "DeleteFileAsync", "CreateDirectoryAsync", "GetFileNamesAsync", "GetFilesRecursiveAsync");
            threads.Should().OnlyContain(t => t.Thread != ui.ThreadId, "each call leaves the calling thread first");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetPathKindsAsync_ALinkToAFolderIsAFolder_ALinkToAFileOrABrokenLinkIsAFile()
    {
        // The same answers as Directory.Exists, then File.Exists (legacy ImportBatch), from one query per path.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link needs a privilege on Windows");
        var folder = NewTempFolder();
        try
        {
            var file = Path.Combine(folder, "a.bin");
            await File.WriteAllBytesAsync(file, [1], TestContext.Current.CancellationToken);
            var sub = Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName;
            var toFolder = Directory.CreateSymbolicLink(Path.Combine(folder, "to-folder"), sub).FullName;
            var toFile = File.CreateSymbolicLink(Path.Combine(folder, "to-file"), file).FullName;
            var broken = File.CreateSymbolicLink(Path.Combine(folder, "broken"), Path.Combine(folder, "gone")).FullName;
            // A separator at the end names a folder: a file, or a link to a file, is then nothing, as File.Exists says.
            var fileSlash = file + Path.DirectorySeparatorChar;
            var toFileSlash = toFile + Path.DirectorySeparatorChar;
            var toFolderSlash = toFolder + Path.DirectorySeparatorChar;
            string[] paths = [toFolder, toFile, broken, Path.Combine(folder, "none"), "bad\0name", fileSlash, toFileSlash, toFolderSlash];

            var kinds = await FileSystemService.Instance.GetPathKindsAsync(paths);

            kinds.Should().Equal(paths.Select(p => Directory.Exists(p) ? PathKind.Directory
                : File.Exists(p) ? PathKind.File : PathKind.None));
            kinds.Should().Equal(PathKind.Directory, PathKind.File, PathKind.File, PathKind.None, PathKind.None,
                PathKind.None, PathKind.None, PathKind.Directory);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetPathKindsAsync_ACancelBetweenTwoPaths_EndsTheCheckBeforeTheNextPath()
    {
        using var cancel = new CancellationTokenSource();
        var asked = new ConcurrentQueue<string>();
        var service = new FileSystemService((_, path) =>
        {
            asked.Enqueue(path);
            if (path == "/second") cancel.Cancel();
        });

        var check = () => service.GetPathKindsAsync(["/first", "/second", "/third"], null, cancel.Token);

        await check.Should().ThrowAsync<OperationCanceledException>();
        asked.Should().Equal("/first", "/second");
    }

    [Fact]
    public async Task FileSystemService_GetPathKindsAsync_ReportsTheCountEveryStep_AndAtTheEnd()
    {
        var counts = new ConcurrentQueue<int>();
        var step = FileSystemService.PathKindsProgressStep;
        var paths = Enumerable.Range(0, step * 2 + 3).Select(i => $"/none/{i}").ToArray();

        var kinds = await FileSystemService.Instance.GetPathKindsAsync(paths, new SyncProgress(counts.Enqueue));

        kinds.Should().HaveCount(paths.Length).And.OnlyContain(k => k == PathKind.None);
        counts.Should().Equal(step, step * 2, paths.Length);
    }

    // ---- GetFilesRecursiveAsync (GitHub issue 335) ----------------------------------------------------------------

    /// <summary>Writes an empty file at <paramref name="parts"/> below <paramref name="root"/>, with its folders.</summary>
    private static string WriteFile(string root, params string[] parts)
    {
        var file = Path.Combine([root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, []);
        return file;
    }

    /// <summary>Makes the links of a test, or skips the test where the system does not let it make a link.</summary>
    private static void MakeLinks(Action make)
    {
        try
        {
            make();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("this system does not let the test make a link");
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_ListsTheFilesOfTheFoldersOfAFolderFirst_EachInOrdinalOrder()
    {
        // Legacy GetFiles (s4pe/Import/Import.cs lines 652-665): the files of the folders of a folder, then its own
        // files. The names are in ordinal order, so that the list is the same on every system. A hidden file is listed.
        var root = NewTempFolder();
        try
        {
            var b = WriteFile(root, "b.txt");
            var a = WriteFile(root, "A.txt");
            var hidden = WriteFile(root, ".hidden");
            if (OperatingSystem.IsWindows()) File.SetAttributes(hidden, FileAttributes.Hidden);
            var x = WriteFile(root, "sub2", "x.txt");
            var y = WriteFile(root, "sub1", "deep", "y.txt");
            var z = WriteFile(root, "sub1", "z.txt");
            var w = WriteFile(root, "Sub0", "w.txt");
            Directory.CreateDirectory(Path.Combine(root, "empty"));

            var files = await FileSystemService.Instance.GetFilesRecursiveAsync(root);

            files.Should().Equal(w, y, z, x, hidden, a, b);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MockFileSystemService_GetFilesRecursiveAsync_GivesTheOrderOfTheRealService_AndFailsForAMissingFolder()
    {
        // The tests of the view models walk the mock: its order must be the order of the real service.
        var root = NewTempFolder();
        try
        {
            string[] files =
            [
                WriteFile(root, "b.txt"), WriteFile(root, "A.txt"), WriteFile(root, "sub2", "x.txt"),
                WriteFile(root, "sub1", "deep", "y.txt"), WriteFile(root, "sub1", "z.txt"), WriteFile(root, "Sub0", "w.txt"),
            ];
            var mock = new MockFileSystemService();
            foreach (var file in files) mock.SetupFile(file, []);
            mock.SetupFile(Path.Combine(Path.GetTempPath(), "outside.txt"), []);
            var counts = new ConcurrentQueue<int>();

            var fromMock = await mock.GetFilesRecursiveAsync(root, new SyncProgress(counts.Enqueue));

            fromMock.Should().Equal(await FileSystemService.Instance.GetFilesRecursiveAsync(root));
            counts.Should().Equal(files.Length);
            var missing = () => mock.GetFilesRecursiveAsync(Path.Combine(root, "none"));
            await missing.Should().ThrowAsync<DirectoryNotFoundException>();
            mock.SetupDirectory(Path.Combine(root, "none"));
            (await mock.GetFilesRecursiveAsync(Path.Combine(root, "none"))).Should().BeEmpty("a folder that is set up has no file");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_FollowsALinkToAFolder_AndReadsEachRealFolderOneTime()
    {
        // A link back to a parent folder would make the walk endless; a second way to a folder would list its files
        // twice. The first way in the order of the walk is the one that is read.
        var root = NewTempFolder();
        var other = NewTempFolder();
        try
        {
            WriteFile(root, "real", "a.txt");
            WriteFile(other, "o.txt");
            MakeLinks(() =>
            {
                Directory.CreateSymbolicLink(Path.Combine(root, "link-to-real"), Path.Combine(root, "real"));
                Directory.CreateSymbolicLink(Path.Combine(root, "real", "up"), "..");
                Directory.CreateSymbolicLink(Path.Combine(root, "link-out"), other);
            });

            var files = await FileSystemService.Instance.GetFilesRecursiveAsync(root);

            files.Should().Equal(Path.Combine(root, "link-out", "o.txt"), Path.Combine(root, "link-to-real", "a.txt"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
            Directory.Delete(other, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_ALinkThatLeadsNowhere_IsNotListed_AndIsNoFailure()
    {
        // Linux and macOS list such a link as a file, Windows lists a link to a folder as a folder whose listing
        // fails. The result is the same on each: the link is left out. A link to a file that exists is a file.
        var root = NewTempFolder();
        try
        {
            var file = WriteFile(root, "f.txt");
            MakeLinks(() =>
            {
                Directory.CreateSymbolicLink(Path.Combine(root, "to-gone"), Path.Combine(root, "gone"));
                Directory.CreateSymbolicLink(Path.Combine(root, "loop-a"), Path.Combine(root, "loop-b"));
                Directory.CreateSymbolicLink(Path.Combine(root, "loop-b"), Path.Combine(root, "loop-a"));
                File.CreateSymbolicLink(Path.Combine(root, "to-file"), file);

                // Two links that lead to each other through a name below them: the system cannot follow either to
                // an end ("too many links"), which is no error of access. They lead nowhere too.
                Directory.CreateSymbolicLink(Path.Combine(root, "mid-a"), Path.Combine(root, "mid-b", "x"));
                Directory.CreateSymbolicLink(Path.Combine(root, "mid-b"), Path.Combine(root, "mid-a", "y"));
            });

            var files = await FileSystemService.Instance.GetFilesRecursiveAsync(root);

            files.Should().Equal(file, Path.Combine(root, "to-file"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_ALinkWithDotDotBelowAFolderReachedThroughALink_IsListed()
    {
        // The Mods folder moved to another drive, and a link stands in its old place. A file in it is a link with a
        // target that starts with "..". The system counts ".." from the real folder (drive/Mods), not from the folder
        // as the walk names it (home/Mods). The walk must list the file, as the walk of the real folder does.
        var top = NewTempFolder();
        try
        {
            WriteFile(top, "drive", "shared", "cc.package");
            WriteFile(top, "drive", "Mods", "own.package");
            Directory.CreateDirectory(Path.Combine(top, "home"));
            var mods = Path.Combine(top, "home", "Mods");
            MakeLinks(() =>
            {
                Directory.CreateSymbolicLink(mods, Path.Combine(top, "drive", "Mods"));
                File.CreateSymbolicLink(Path.Combine(top, "drive", "Mods", "cc.package"), Path.Combine("..", "shared", "cc.package"));
            });

            var files = await FileSystemService.Instance.GetFilesRecursiveAsync(mods);

            files.Should().Equal(Path.Combine(mods, "cc.package"), Path.Combine(mods, "own.package"));
            (await FileSystemService.Instance.GetFilesRecursiveAsync(Path.Combine(top, "drive", "Mods")))
                .Should().HaveCount(2, "the walk of the real folder gives the same two files");
        }
        finally
        {
            Directory.Delete(top, recursive: true);
        }
    }

    /// <summary>
    /// A folder that exists and cannot be listed gives null, and not an empty list (issue #377): the caller must not
    /// take it for an empty folder. A path with no folder (missing, or a file) gives an empty list.
    /// </summary>
    [Fact]
    public async Task FileSystemService_GetFileNamesAsync_AFolderThatCannotBeListed_GivesNull()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("the test takes the permission away with a Unix file mode");
            return;
        }
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process can list any folder");
        var root = NewTempFolder();
        var locked = Path.Combine(root, "locked");
        try
        {
            WriteFile(root, "a.txt");
            WriteFile(root, "locked", "S4_b.txt");
            File.SetUnixFileMode(locked, UnixFileMode.None);

            (await FileSystemService.Instance.GetFileNamesAsync(locked, "S4_*")).Should().BeNull();
            (await FileSystemService.Instance.GetFileNamesAsync(Path.Combine(root, "none"), "*")).Should().BeEmpty();
            (await FileSystemService.Instance.GetFileNamesAsync(Path.Combine(root, "a.txt"), "*")).Should().BeEmpty();
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// A folder below a folder that the user cannot search gives null too: the system does not say if it exists, and
    /// it can hold files. Directory.Exists answers false for such a path, so an empty list would say "no file" for a
    /// folder that could not be listed.
    /// </summary>
    [Fact]
    public async Task FileSystemService_GetFileNamesAsync_AFolderBelowAFolderThatCannotBeSearched_GivesNull()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("the test takes the permission away with a Unix file mode");
            return;
        }
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process can search any folder");
        var root = NewTempFolder();
        var locked = Path.Combine(root, "locked");
        try
        {
            WriteFile(root, "locked", "inner", "S4_b.txt");
            File.SetUnixFileMode(locked, UnixFileMode.None);

            (await FileSystemService.Instance.GetFileNamesAsync(Path.Combine(locked, "inner"), "S4_*")).Should().BeNull();
            (await FileSystemService.Instance.GetFileNamesAsync(Path.Combine(locked, "none"), "S4_*")).Should().BeNull(
                "the system does not say that no folder has this path");
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_AFolderThatCannotBeListed_FailsTheWalk()
    {
        // All or nothing: one folder that cannot be listed fails the whole walk, so that no list is taken as complete.
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("the test takes the permission away with a Unix file mode");
            return;
        }
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process can list any folder");
        var root = NewTempFolder();
        var locked = Path.Combine(root, "locked");
        try
        {
            WriteFile(root, "a.txt");
            WriteFile(root, "locked", "b.txt");
            File.SetUnixFileMode(locked, UnixFileMode.None);

            var walk = () => FileSystemService.Instance.GetFilesRecursiveAsync(root);

            await walk.Should().ThrowAsync<UnauthorizedAccessException>();
            var missing = () => FileSystemService.Instance.GetFilesRecursiveAsync(Path.Combine(root, "none"));
            await missing.Should().ThrowAsync<DirectoryNotFoundException>("the folder itself must be there");
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_ALinkToAFolderThatCannotBeReached_FailsTheWalk()
    {
        // Linux and macOS list a link as a file when its target is below a folder that gives no access. The target is
        // not gone, so the link is no link to nowhere: the walk must fail, and not give a list without those files.
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("the test takes the permission away with a Unix file mode");
            return;
        }
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process can reach any folder");
        var root = NewTempFolder();
        var outside = NewTempFolder();
        try
        {
            WriteFile(root, "own.bin");
            WriteFile(outside, "target", "x.bin");
            var link = Path.Combine(root, "link");
            Directory.CreateSymbolicLink(link, Path.Combine(outside, "target"));
            File.SetUnixFileMode(outside, UnixFileMode.None);

            var walk = () => FileSystemService.Instance.GetFilesRecursiveAsync(root);

            (await walk.Should().ThrowAsync<UnauthorizedAccessException>())
                .Which.Message.Should().Contain(link, "the message names the link whose target cannot be read");
            FolderLinks.EndOfLink(new FileInfo(link)).Should().Be(LinkEnd.Unreachable);

            // With access again, the same link is a link to a folder, and the walk gives its file.
            File.SetUnixFileMode(outside, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            (await FileSystemService.Instance.GetFilesRecursiveAsync(root))
                .Should().Equal(Path.Combine(link, "x.bin"), Path.Combine(root, "own.bin"));
        }
        finally
        {
            File.SetUnixFileMode(outside, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(root, recursive: true);
            Directory.Delete(outside, recursive: true);
        }
    }

    /// <summary>
    /// A folder with <paramref name="count"/> folders, each with one file: the walk lists the folder, then the folders
    /// in order, so after n folders it found n - 1 files.
    /// </summary>
    private static string FolderOfFolders(int count)
    {
        var root = NewTempFolder();
        for (var i = 0; i < count; i++) WriteFile(root, $"f{i:D4}", "a.txt");
        return root;
    }

    /// <summary>
    /// A service whose clock moves by <paramref name="eachFolder"/> at each read. The walk reads it one time at its start
    /// and one time after each folder that it lists, so each folder seems to take that time.
    /// </summary>
    private static FileSystemService ServiceWithFolderTime(TimeSpan eachFolder) =>
        new(new ManualClock { AdvanceOnRead = eachFolder });

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_SlowFolders_ReportTheCountBeforeTheEnd()
    {
        // A slow tree with few folders (a slow share) must show its count during the walk. A rule by the number of
        // folders (a report each 64 folders) showed 0 for the whole walk of such a tree.
        var root = FolderOfFolders(3);
        try
        {
            var counts = new ConcurrentQueue<int>();
            var service = ServiceWithFolderTime(FileSystemService.FilesRecursiveProgressInterval);

            var files = await service.GetFilesRecursiveAsync(root, new SyncProgress(counts.Enqueue));

            files.Should().HaveCount(3);
            counts.Should().Equal([0, 1, 2, 3, 3], "each folder takes the interval: a report after each, and one at the end");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_ReportsWhenTheIntervalPassedSinceTheLastReport()
    {
        // Each folder takes half the interval: the first report comes when one interval passed since the start, each
        // other one when one interval passed since the report before.
        var root = FolderOfFolders(5);
        try
        {
            var counts = new ConcurrentQueue<int>();
            var service = ServiceWithFolderTime(FileSystemService.FilesRecursiveProgressInterval / 2);

            await service.GetFilesRecursiveAsync(root, new SyncProgress(counts.Enqueue));

            // Six listings (the folder and its five folders) at 1, 2, ... 6 half intervals after the start.
            counts.Should().Equal(1, 3, 5, 5);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_FastFoldersWithinOneInterval_GiveOnlyTheReportAtTheEnd()
    {
        // A fast disk must not flood the UI thread with a report for each folder.
        var root = FolderOfFolders(200);
        try
        {
            var counts = new ConcurrentQueue<int>();
            var service = ServiceWithFolderTime(TimeSpan.Zero);

            var files = await service.GetFilesRecursiveAsync(root, new SyncProgress(counts.Enqueue));

            files.Should().HaveCount(200);
            counts.Should().Equal(200);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_ACancelBetweenTwoFolders_EndsTheWalk()
    {
        // The cancel comes with the first report (after the folder itself); the walk must end before the next folder,
        // with no list. Without the check before each folder, the walk would end with the full list.
        var root = FolderOfFolders(5);
        try
        {
            using var cancel = new CancellationTokenSource();
            var counts = new ConcurrentQueue<int>();
            var progress = new SyncProgress(count =>
            {
                counts.Enqueue(count);
                cancel.Cancel();
            });
            var service = ServiceWithFolderTime(FileSystemService.FilesRecursiveProgressInterval);

            var walk = () => service.GetFilesRecursiveAsync(root, progress, cancel.Token);

            await walk.Should().ThrowAsync<OperationCanceledException>();
            counts.Should().Equal(0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task FileSystemService_GetFilesRecursiveAsync_TwoFoldersWhoseNamesDifferOnlyInLetterCase_EachGiveTheirFiles()
    {
        // On a file system that tells the case (Linux, a case-sensitive APFS volume of macOS, a case-sensitive folder
        // of Windows), Mods/CC and Mods/cc are two real folders. A set of seen folders that ignores case left the
        // second one out with no message.
        var root = NewTempFolder();
        try
        {
            var upper = WriteFile(root, "CC", "a.txt");
            Directory.CreateDirectory(Path.Combine(root, "cc"));
            if (File.Exists(Path.Combine(root, "cc", "a.txt")))
            {
                Assert.Skip("the file system of the temp folder ignores letter case");
                return;
            }
            var lower = WriteFile(root, "cc", "b.txt");

            var files = await FileSystemService.Instance.GetFilesRecursiveAsync(root);

            files.Should().Equal(upper, lower);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// The real service matches the pattern with MatchCasing.PlatformDefault: letter case counts on Linux and does not
    /// on Windows and macOS. One file and no second file that differs only in case: on a file system that ignores case
    /// that name cannot exist.
    /// </summary>
    [Fact]
    public async Task FileSystemService_GetFileNamesAsync_PatternCaseFollowsTheSystem()
    {
        var folder = NewTempFolder();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, "Edit.bin"), [1], TestContext.Current.CancellationToken);

            (await FileSystemService.Instance.GetFileNamesAsync(folder, "Edit.*")).Should().Equal("Edit.bin");
            // The rule is stated here from the system, and not taken from the mock: the test of the mock below
            // compares the mock with it.
            (await FileSystemService.Instance.GetFileNamesAsync(folder, "EDIT.*")).Should().Equal(
                OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? ["Edit.bin"] : []);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>The mock gives the same answer as <see cref="FileSystemService_GetFileNamesAsync_PatternCaseFollowsTheSystem"/>.</summary>
    [Fact]
    public async Task MockFileSystemService_GetFileNamesAsync_PatternCaseFollowsTheSystem()
    {
        var mock = new MockFileSystemService();
        mock.SetupFile("/mock/folder/Edit.bin", [1]);

        (await mock.GetFileNamesAsync("/mock/folder", "Edit.*")).Should().Equal("Edit.bin");
        (await mock.GetFileNamesAsync("/mock/folder", "EDIT.*")).Should().Equal(
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? ["Edit.bin"] : []);
    }

    /// <summary>A progress that reports on the thread of the work (<see cref="Progress{T}"/> would post).</summary>
    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
