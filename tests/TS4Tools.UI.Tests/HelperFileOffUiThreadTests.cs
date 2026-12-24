using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests that a helper run makes each call on its file off the UI thread (GitHub issue 374). The file is in the folder
/// of kept edits below the Documents folder, which can be a network share.
/// </summary>
/// <remarks>
/// Legacy s4pe makes these calls on the UI thread (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines
/// 176-205 and 239-250); this behaviour is new in TS4Tools. A <see cref="SingleThreadSynchronizationContext"/> stands
/// in for the UI thread. The helper instance gets a real <see cref="FileSystemService"/> whose test seam blocks one
/// call on the file of the run in a <see cref="CallGate"/>, as a dropped network share does. The test then runs a
/// callback on the "UI thread" and expects it to run while the call is still blocked. Without the change, the call
/// blocks the "UI thread" and the callback times out. The helpers are shell commands, so the tests skip on Windows,
/// as the tests of helper runs in <see cref="ShellHelperTests"/> do. The files go to the Documents folder of the
/// tests (<see cref="TestAssemblySetup.EditsFolder"/>), never to the real one of the user.
/// </remarks>
public sealed class HelperFileOffUiThreadTests : IDisposable
{
    /// <summary>The longest wait for something that must happen. A test that waits longer fails with a message.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>The key of the helpers that <see cref="Instance"/> makes.</summary>
    private static readonly ResourceKey HelperKey = new(0x220557DA, 0, 1);

    /// <summary>Appends a line "y" to the file.</summary>
    private const string AppendLine = "-c \"echo y >> \\\"$0\\\"\" \"{}\"";

    /// <summary>Changes nothing.</summary>
    private const string DoNothing = "-c \"exit 0\" \"{}\"";

    /// <summary>Changes nothing and exits 3.</summary>
    private const string FailWithNoChange = "-c \"exit 3\" \"{}\"";

    /// <summary>Appends a line "y" to the file and exits 3.</summary>
    private const string AppendLineAndFail = "-c \"echo y >> \\\"$0\\\"; exit 3\" \"{}\"";

    /// <summary>
    /// Appends a line "y" to the file, sets the write time back to the time before, and exits 3. For a helper that
    /// ignores the write time, only the comparison shows the change.
    /// </summary>
    private const string AppendLineKeepTimeAndFail =
        "-c \"cp -p \\\"$0\\\" \\\"$0.t\\\"; echo y >> \\\"$0\\\"; touch -r \\\"$0.t\\\" \\\"$0\\\"; " +
        "rm \\\"$0.t\\\"; exit 3\" \"{}\"";

    /// <summary>
    /// Overwrites the first byte of the file with "z" in place, so its length stays, sets the write time back to the
    /// time before, and exits 3.
    /// </summary>
    private const string OverwriteFirstByteKeepTimeAndFail =
        "-c \"cp -p \\\"$0\\\" \\\"$0.t\\\"; printf z | dd of=\\\"$0\\\" bs=1 count=1 conv=notrunc 2>/dev/null; " +
        "touch -r \\\"$0.t\\\" \\\"$0\\\"; rm \\\"$0.t\\\"; exit 3\" \"{}\"";

    private readonly SingleThreadSynchronizationContext _ui = new();
    private readonly CallGate _gate = new(Timeout);
    private readonly string _resourceName = "offui-" + Guid.NewGuid().ToString("N");

    public void Dispose()
    {
        _gate.Dispose();
        _ui.Dispose();
        foreach (var file in HelperFiles())
        {
            try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// The files that the runs of this test left in the folder of kept edits. Every test uses a resource name of its
    /// own, so tests do not see the files of each other.
    /// </summary>
    private string[] HelperFiles() =>
        Directory.Exists(TestAssemblySetup.EditsFolder)
            ? Directory.GetFiles(TestAssemblySetup.EditsFolder, $"{ExternalEditFile.Stem(HelperKey)}_*_{_resourceName}*")
            : [];

    /// <summary>
    /// A helper that runs <c>sh</c> with <paramref name="arguments"/>, with a real file system whose seam blocks call
    /// number <paramref name="occurrence"/> (counted from 1) of <paramref name="call"/> on the file of the run in the
    /// gate.
    /// </summary>
    private HelperInstance Instance(string arguments, string call, int occurrence, bool ignoreTs = false)
    {
        var count = 0;
        return new HelperInstance(
            new HelperDefinition
            {
                Id = "test",
                Command = "sh",
                Arguments = arguments,
                IgnoreWriteTimestamp = ignoreTs
            },
            HelperKey.ResourceType,
            HelperKey.ResourceGroup,
            HelperKey.Instance)
        {
            FileSystem = new FileSystemService((name, path) =>
            {
                if (name == call && path.Contains(_resourceName, StringComparison.Ordinal)
                    && Interlocked.Increment(ref count) == occurrence)
                {
                    _gate.Block();
                }
            })
        };
    }

    /// <summary>Awaits <paramref name="task"/>; fails the test with <paramref name="what"/> after <see cref="Timeout"/>.</summary>
    private static async Task Within(Task task, string what)
    {
        if (await Task.WhenAny(task, Task.Delay(Timeout)) != task)
        {
            Assert.Fail($"Timed out after {Timeout.TotalSeconds:N0} s waiting until {what}.");
        }
        await task;
    }

    /// <summary>
    /// Runs <paramref name="helper"/> on the "UI thread" with <paramref name="data"/>, waits until the gate blocks
    /// <paramref name="call"/>, checks that the "UI thread" runs a posted callback meanwhile and that the blocked call
    /// is not on it, then releases the gate and returns the result of the run.
    /// </summary>
    private async Task<HelperExecutionResult> RunWithBlockedCallAsync(HelperInstance helper, string call, byte[] data,
        Action? nothingToApply = null, Action? whileBlocked = null)
    {
        var run = _ui.RunAsync(() => helper.ExecuteAsync(data, _resourceName, nothingToApply: nothingToApply));
        try
        {
            await _gate.WaitEnteredAsync($"the helper run calls {call}");

            var ranOnUi = false;
            await Within(_ui.InvokeAsync(() => ranOnUi = _ui.IsCurrent),
                $"the UI thread runs a posted callback while {call} is blocked (it must not block the UI thread)");
            ranOnUi.Should().BeTrue();
            _gate.Thread.Should().NotBe(_ui.ThreadId, $"{call} must not be called on the UI thread");
            whileBlocked?.Invoke();
        }
        finally
        {
            _gate.Release();
        }
        await Within(run, "the helper run ends after the gate was released");
        return await run;
    }

    [Fact]
    public async Task WriteTimeAfterTheWriteOfTheFile_IsReadOffTheUiThread()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(AppendLine, nameof(FileSystemService.GetLastWriteTimeUtcAsync), occurrence: 1);

        var result = await RunWithBlockedCallAsync(helper, "the read of the write time after the write", "x\n"u8.ToArray());

        result.Success.Should().BeTrue(result.ErrorMessage);
        Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
    }

    [Fact]
    public async Task ExistsCheckAfterTheExit_IsOffTheUiThread()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(AppendLine, nameof(FileSystemService.FileExistsAsync), occurrence: 1);

        var result = await RunWithBlockedCallAsync(helper, "the check that the file exists after the exit",
            "x\n"u8.ToArray());

        result.Success.Should().BeTrue(result.ErrorMessage);
        Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
    }

    [Fact]
    public async Task WriteTimeAfterTheExit_IsReadOffTheUiThread()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(AppendLine, nameof(FileSystemService.GetLastWriteTimeUtcAsync), occurrence: 2);

        var result = await RunWithBlockedCallAsync(helper, "the read of the write time after the exit",
            "x\n"u8.ToArray());

        result.Success.Should().BeTrue(result.ErrorMessage);
        Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
    }

    [Fact]
    public async Task ReadOfTheChangedFile_IsOffTheUiThread()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(AppendLine, nameof(FileSystemService.ReadAllBytesAsync), occurrence: 1);

        var nothingToApply = 0;

        var result = await RunWithBlockedCallAsync(helper, "the read of the changed file", "x\n"u8.ToArray(),
            () => nothingToApply++);

        result.Success.Should().BeTrue(result.ErrorMessage);
        Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
        nothingToApply.Should().Be(0, "the caller still has to apply the data that the run returns");
        HelperFiles().Should().BeEmpty("the data was read, so the file is deleted");
    }

    [Fact]
    public async Task ExistsCheckOfTheFileToKeep_AfterAnErrorExit_IsOffTheUiThread()
    {
        // The first check is the one after the exit, the second the one before the file is kept.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(AppendLineAndFail, nameof(FileSystemService.FileExistsAsync), occurrence: 2);

        var result = await RunWithBlockedCallAsync(helper, "the check that the file to keep exists",
            "x\n"u8.ToArray());

        result.Success.Should().BeFalse();
        result.UnreadFile.Should().NotBeNull();
        result.UnreadFile!.Changed.Should().BeTrue();
        File.ReadAllText(result.UnreadFile.Path).Should().Be("x\ny\n");
    }

    [Fact]
    public async Task LengthForTheComparison_AfterAnErrorExit_IsReadOffTheUiThread()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(AppendLineKeepTimeAndFail, nameof(FileSystemService.GetFileLengthAsync), occurrence: 1,
            ignoreTs: true);

        var result = await RunWithBlockedCallAsync(helper, "the read of the length for the comparison",
            "x\n"u8.ToArray());

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Be("Helper process exited with code 3");
        result.UnreadFile.Should().NotBeNull();
        result.UnreadFile!.Changed.Should().BeTrue("the length differs");
        File.ReadAllText(result.UnreadFile.Path).Should().Be("x\ny\n");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ContentForTheComparison_AfterAnErrorExit_IsReadOffTheUiThread(bool change)
    {
        // The same length, so only the content shows a change.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(change ? OverwriteFirstByteKeepTimeAndFail : FailWithNoChange,
            nameof(FileSystemService.ReadAllBytesAsync), occurrence: 1, ignoreTs: true);

        var result = await RunWithBlockedCallAsync(helper, "the read of the content for the comparison",
            "x\n"u8.ToArray());

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Be("Helper process exited with code 3");
        if (change)
        {
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeTrue("the content is known to differ");
            File.ReadAllText(result.UnreadFile.Path).Should().Be("z\n");
        }
        else
        {
            result.UnreadFile.Should().BeNull("the file holds the data that the helper received");
            HelperFiles().Should().BeEmpty();
        }
    }

    [Fact]
    public async Task DeleteOfTheFileAtTheEnd_IsOffTheUiThread()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance(DoNothing, nameof(FileSystemService.DeleteFileAsync), occurrence: 1);
        var calls = new List<int>();

        var result = await RunWithBlockedCallAsync(helper, "the delete of the file", [1],
            () => calls.Add(Environment.CurrentManagedThreadId),
            // The delete can wait for a share. The caller already knows that nothing is left to apply, so it does not
            // count the edit as pending meanwhile.
            () => calls.Should().Equal([_ui.ThreadId], "the callback ran on the UI thread, before the delete"));

        calls.Should().ContainSingle();
        result.Success.Should().BeTrue(result.ErrorMessage);
        result.ModifiedData.Should().BeNull("the helper changed nothing");
        HelperFiles().Should().BeEmpty("the file holds nothing to keep, so it is deleted");
    }
}
