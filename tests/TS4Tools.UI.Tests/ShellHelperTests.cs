using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for helper programs: .helper parsing, matching, command line expansion with resource
/// properties, and the clipboard exchange used when the command line has no {}.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 20-205
/// (ReadConfig, HelperManager, execHelper) and 252-279 (Execute), and
/// legacy_references/Sims4Tools/s4pe/Helpers/Helpers.txt (file format).
/// </remarks>
public sealed class ShellHelperTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ts4tools-helpers-" + Guid.NewGuid().ToString("N"));

    public ShellHelperTests()
    {
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private HelperManager LoadManager(string fileName, string content)
    {
        File.WriteAllText(Path.Combine(_folder, fileName), content);
        return new HelperManager(_folder);
    }

    /// <summary>A clipboard on which the helper leaves <paramref name="result"/>.</summary>
    private static FakeClipboardService HelperClipboard(byte[]? result) => new() { HelperResult = result };

    private sealed class SampleResource
    {
        public string Title { get; set; } = "My Title";

        public int Count { get; set; } = 7;

        public bool Enabled { get; set; } = true;

        public byte[] Data { get; set; } = [1, 2, 3];

        public int this[int index] => index;

        public List<string> Items { get; } = ["a"];
    }

    private static HelperInstance Instance(string command, string arguments, bool readOnly = false, bool ignoreTs = false)
        => new(
            new HelperDefinition
            {
                Id = "test",
                Command = command,
                Arguments = arguments,
                IsReadOnly = readOnly,
                IgnoreWriteTimestamp = ignoreTs
            },
            HelperKey.ResourceType,
            HelperKey.ResourceGroup,
            HelperKey.Instance);

    [Fact]
    public void Parse_ReadsKeywordsAndIgnoresComments()
    {
        var manager = LoadManager("sample.helper", """
            # a comment
            ResourceType: 0x220557DA 0x0166038C ; trailing comment
            /* block
               comment */
            Label: Sample
            Desc: A description // note
            Command: notepad
            Arguments: "{}" "-title:{title}"
            """);

        var helper = manager.AllHelpers.Should().ContainSingle().Subject;
        helper.Id.Should().Be("sample");
        helper.Label.Should().Be("Sample");
        helper.Description.Should().Be("A description");
        helper.Command.Should().Be("notepad");
        helper.Arguments.Should().Be("\"{}\" \"-title:{title}\"");
        helper.ResourceTypes.Should().Equal("0x220557DA", "0x0166038C");
    }

    [Fact]
    public void Parse_ReadOnlyAndIgnoreTimestamp_NeedAValue()
    {
        var manager = LoadManager("flags.helper", "Wrapper: *\nCommand: x\nReadOnly:\nIgnoreWriteTimestamp: whatever\n");

        var helper = manager.AllHelpers.Single();
        helper.IsReadOnly.Should().BeFalse("legacy treats an empty value as not set");
        helper.IgnoreWriteTimestamp.Should().BeTrue();

        File.WriteAllText(Path.Combine(_folder, "flags.helper"), "Wrapper: *\nCommand: x\nReadOnly: yes\n");
        manager.Reload();
        manager.AllHelpers.Single().IsReadOnly.Should().BeTrue();
    }

    [Fact]
    public void Parse_FileWithoutCommand_IsIgnored()
    {
        var manager = LoadManager("nocommand.helper", "ResourceType: 0x1\nLabel: x\n");

        manager.AllHelpers.Should().BeEmpty();
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void FolderThatCannotBeListed_HasNoHelpers_IsNotReadAgain_AndReloadFindsThem()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the listing is blocked with a Unix folder mode");
        File.WriteAllText(Path.Combine(_folder, "a.helper"), "ResourceType: *\nCommand: c\n");
        var manager = new HelperManager(_folder);
        var original = File.GetUnixFileMode(_folder);
        try
        {
            File.SetUnixFileMode(_folder, UnixFileMode.None);
            FileSystemTestSetups.SkipUnlessUnlistable(_folder);

            manager.GetHelpersForResource(1, 0, 1, null).Should().BeEmpty();

            File.SetUnixFileMode(_folder, original);
            manager.GetHelpersForResource(1, 0, 1, null).Should().BeEmpty("the folder is not read again until Reload");

            manager.Reload();
            manager.GetHelpersForResource(1, 0, 1, null).Select(h => h.Id).Should().Equal("a");
        }
        finally
        {
            File.SetUnixFileMode(_folder, original);
        }
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void Reload_OfFolderThatCannotBeListed_DoesNotThrow_AndStaysLoaded()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the listing is blocked with a Unix folder mode");
        File.WriteAllText(Path.Combine(_folder, "a.helper"), "ResourceType: *\nCommand: c\n");
        var manager = new HelperManager(_folder);
        var original = File.GetUnixFileMode(_folder);
        try
        {
            File.SetUnixFileMode(_folder, UnixFileMode.None);
            FileSystemTestSetups.SkipUnlessUnlistable(_folder);

            manager.Reload();
            File.SetUnixFileMode(_folder, original);

            manager.AllHelpers.Should().BeEmpty("Reload ended with the folder marked as loaded");
        }
        finally
        {
            File.SetUnixFileMode(_folder, original);
        }
    }

    [Fact]
    public void Matching_ByTypeWrapperAndAny()
    {
        File.WriteAllText(Path.Combine(_folder, "type.helper"), "ResourceType: 0x220557DA\nCommand: a\n");
        File.WriteAllText(Path.Combine(_folder, "wrapper.helper"), "Wrapper: StblResource\nCommand: b\n");
        File.WriteAllText(Path.Combine(_folder, "any.helper"), "ResourceType: *\nCommand: c\n");
        File.WriteAllText(Path.Combine(_folder, "other.helper"), "ResourceType: 0x00000001\nCommand: d\n");
        var manager = new HelperManager(_folder);

        manager.GetHelpersForResource(0x220557DA, 0, 1, "StblResource").Select(h => h.Id)
            .Should().BeEquivalentTo("type", "wrapper", "any");
        manager.GetHelpersForResource(0x220557DA, 0, 1, "OtherResource").Select(h => h.Id)
            .Should().BeEquivalentTo("type", "any");
    }

    [Fact]
    public void Expand_ReplacesBraceBraceInCommandAndArguments()
    {
        var (command, args) = Instance("{}", "\"{}\" x").ExpandCommandLine("/tmp/file.bin");

        command.Should().Be("/tmp/file.bin");
        args.Should().Be("\"/tmp/file.bin\" x");
    }

    [Fact]
    public void Expand_ReplacesResourcePropertiesInArgumentsOnly()
    {
        var properties = HelperProperties.From(new SampleResource());
        var helper = Instance("run-{title}", "\"-load:{}\" \"-title:{title}\" -n {count} {enabled} {missing}");

        var (command, args) = helper.ExpandCommandLine("/tmp/f", properties);

        command.Should().Be("run-{title}", "properties are only expanded in the arguments");
        args.Should().Be("\"-load:/tmp/f\" \"-title:My Title\" -n 7 True {missing}");
    }

    [Fact]
    public void ExpandArgumentList_HostilePropertyValue_CannotInjectArguments()
    {
        // Resource field values come from untrusted package files.
        var properties = new Dictionary<string, string>
        {
            ["title"] = "x\" --evil \"y\n--also-evil",
        };
        var helper = Instance("tool", "\"-load:{}\" -t {title} end");

        var (command, args) = helper.ExpandArgumentList("/tmp/a b.bin", properties);

        command.Should().Be("tool");
        args.Should().Equal("-load:/tmp/a b.bin", "-t", "x\" --evil \"y--also-evil", "end");
    }

    [Fact]
    public void TokenizeArguments_HonoursQuotesAndEscapedQuotes()
    {
        HelperInstance.TokenizeArguments("a \"b c\" d\\\"e  \"\"").Should().Equal("a", "b c", "d\"e", "");
    }

    [Fact]
    public void Expand_WithoutFile_LeavesBraceBraceAlone_AndStillExpandsProperties()
    {
        var helper = Instance("tool", "-t {title}");

        var (_, args) = helper.ExpandCommandLine(null, HelperProperties.From(new SampleResource()));

        args.Should().Be("-t My Title");
    }

    [Fact]
    public void Properties_AreTheSimplePublicFieldsByLowerCaseName()
    {
        var properties = HelperProperties.From(new SampleResource());

        properties.Keys.Should().BeEquivalentTo("title", "count", "enabled");
        properties["Title"].Should().Be("My Title", "lookup is case-insensitive");
        HelperProperties.From(null).Should().BeEmpty();
    }

    [Fact]
    public void UsesFileExport_DependsOnBraceBrace()
    {
        Instance("a", "{}").UsesFileExport.Should().BeTrue();
        Instance("{}", "").UsesFileExport.Should().BeTrue();
        Instance("a", "-x").UsesFileExport.Should().BeFalse();
        Instance("a", "-x", ignoreTs: true).IgnoreWriteTimestamp.Should().BeFalse("only file helpers have a timestamp to ignore");
        Instance("a", "{}", ignoreTs: true).IgnoreWriteTimestamp.Should().BeTrue();
    }

    [Fact]
    public async Task ClipboardHelper_GetsTheResource_AndReturnsWhatItLeavesOnTheClipboard()
    {
        if (OperatingSystem.IsWindows()) return;
        var edited = new byte[] { 9, 9 };
        var clipboard = HelperClipboard(edited);

        var result = await Instance("sh", "-c \"exit 0\"").ExecuteAsync(new byte[] { 1, 2, 3 }, clipboard: clipboard);

        result.Success.Should().BeTrue();
        clipboard.HelperDataSet.Should().Equal(1, 2, 3);
        result.ModifiedData.Should().Equal(edited);
    }

    [Fact]
    public async Task ClipboardHelper_LeavingNothingOnTheClipboard_ChangesNothing()
    {
        if (OperatingSystem.IsWindows()) return;

        var result = await Instance("sh", "-c \"exit 0\"").ExecuteAsync(new byte[] { 1 }, clipboard: HelperClipboard(null));

        result.Success.Should().BeTrue();
        result.ModifiedData.Should().BeNull();
    }

    [Fact]
    public async Task ClipboardHelper_ReadOnly_NeverReadsTheClipboardBack()
    {
        if (OperatingSystem.IsWindows()) return;

        var result = await Instance("sh", "-c \"exit 0\"", readOnly: true)
            .ExecuteAsync(new byte[] { 1 }, clipboard: HelperClipboard(new byte[] { 5 }));

        result.Success.Should().BeTrue();
        result.ModifiedData.Should().BeNull();
    }

    [Fact]
    public async Task ClipboardHelper_NonZeroExit_Fails()
    {
        if (OperatingSystem.IsWindows()) return;

        var result = await Instance("sh", "-c \"exit 3\"").ExecuteAsync(new byte[] { 1 }, clipboard: HelperClipboard(new byte[] { 5 }));

        result.Success.Should().BeFalse();
        result.ModifiedData.Should().BeNull();
        result.ErrorMessage.Should().Be("Helper process exited with code 3");
    }

    [Fact]
    public async Task FileHelper_NonZeroExit_TheMessageGivesTheCode()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var name = UniqueResourceName("exit-code-text");
        try
        {
            var result = await Instance("sh", "-c \"exit 42\" \"{}\"").ExecuteAsync(new byte[] { 1 }, name);

            result.ErrorMessage.Should().Be("Helper process exited with code 42");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Theory]
    [InlineData(1, "Helper process exited with code 1")]
    [InlineData(255, "Helper process exited with code 255")]
    [InlineData(-1073741819, "Helper process exited with code -1073741819 (0xC0000005)")]
    [InlineData(-1, "Helper process exited with code -1 (0xFFFFFFFF)")]
    public void ExitCodeMessage_GivesTheCode_AndTheHexFormOfANegativeCode(int code, string expected)
    {
        // Legacy Execute gives only whether the code is 0 (Helpers.cs line 278). A negative code is a Windows crash
        // code, which Windows documents in hex.
        HelperInstance.ExitCodeMessage(code).Should().Be(expected);
    }

    [Fact]
    public async Task ClipboardHelper_WithoutClipboard_Fails()
    {
        var result = await Instance("sh", "-c \"exit 0\"").ExecuteAsync(new byte[] { 1 });

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("clipboard");
    }

    [Fact]
    public async Task FileHelper_ExpandsPropertiesAndDetectsChanges()
    {
        if (OperatingSystem.IsWindows()) return;

        // The helper appends a line to the file it is given and gets the resource's title as an argument.
        var helper = Instance("sh", "-c \"echo {title} >> \\\"$0\\\"\" \"{}\"");

        var result = await helper.ExecuteAsync(
            new byte[] { (byte)'x', (byte)'\n' },
            "name",
            new Dictionary<string, string> { ["title"] = "hello" });

        result.Success.Should().BeTrue(result.ErrorMessage);
        System.Text.Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\nhello\n");
    }

    [Fact]
    public async Task FileHelper_ReadOnly_ReportsNoChanges()
    {
        if (OperatingSystem.IsWindows()) return;

        var result = await Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"", readOnly: true).ExecuteAsync(new byte[] { 1 }, "ro");

        result.Success.Should().BeTrue(result.ErrorMessage);
        result.ModifiedData.Should().BeNull();
    }

    // A helper that changes its file and then takes away the right to read it: the read after its exit fails.
    internal const string ChangeAndBlockRead = "-c \"echo y >> \\\"$0\\\"; chmod 000 \\\"$0\\\"\" \"{}\"";

    // A helper that takes away the right to read its file and does not change it.
    internal const string BlockRead = "-c \"chmod 000 \\\"$0\\\"\" \"{}\"";

    /// <summary>
    /// Skips the test where a file mode cannot block a read: on Windows, and for a user that reads every file
    /// (root, for example).
    /// </summary>
    internal static void SkipUnlessReadCanBeBlocked()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the read is blocked with a Unix file mode");
        var probe = Path.Combine(Path.GetTempPath(), $"ts4tools-read-probe-{Guid.NewGuid():N}");
        bool canRead;
        try
        {
            File.WriteAllText(probe, "x");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(probe, UnixFileMode.None);
            try { File.ReadAllBytes(probe); canRead = true; }
            catch (UnauthorizedAccessException) { canRead = false; }
        }
        finally
        {
            File.Delete(probe);
        }
        Assert.SkipWhen(canRead, "a file with no read permission is still readable (running as root?)");
    }

    // The files that runs of a helper left in the folder of kept edits for a resource name. Every test uses a name of
    // its own, so test runs at the same time do not see the files of each other.
    private static string[] HelperFiles(string resourceName) =>
        Directory.Exists(TestAssemblySetup.EditsFolder)
            ? Directory.GetFiles(TestAssemblySetup.EditsFolder, $"{ExternalEditFile.Stem(HelperKey)}_*_{resourceName}*")
            : [];

    // The key of the helpers that Instance makes.
    private static readonly ResourceKey HelperKey = new(0x220557DA, 0, 1);

    private static string UniqueResourceName(string purpose) => $"{purpose}-{Guid.NewGuid():N}";

    private static void DeleteHelperFiles(string resourceName)
    {
        foreach (var file in HelperFiles(resourceName)) File.Delete(file);
    }

    private static byte[] ReadKeptFile(string path)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return File.ReadAllBytes(path);
    }

    [Fact]
    public async Task FileHelper_ReadOfTheChangedFileFails_KeepsTheFile()
    {
        SkipUnlessReadCanBeBlocked();

        // The file is the only copy of the changes of the helper: a read that fails must not delete it.
        var helper = Instance("sh", ChangeAndBlockRead);
        var name = UniqueResourceName("unread-changed");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeTrue();
            HelperFiles(name).Should().Equal(result.UnreadFile.Path);
            Encoding.UTF8.GetString(ReadKeptFile(result.UnreadFile.Path)).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_LaterRunForTheSameResource_DoesNotTouchTheKeptFile()
    {
        SkipUnlessReadCanBeBlocked();

        // The user runs the helper again after the error. The second run must not write over the kept file or
        // delete it: every run has a file of its own.
        var name = UniqueResourceName("unread-then-rerun");
        var first = Instance("sh", ChangeAndBlockRead);
        try
        {
            var kept = (await first.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name)).UnreadFile!.Path;

            var second = await Instance("sh", "-c \"echo z >> \\\"$0\\\"\" \"{}\"")
                .ExecuteAsync(new byte[] { (byte)'o', (byte)'\n' }, name);

            second.Success.Should().BeTrue(second.ErrorMessage);
            Encoding.UTF8.GetString(second.ModifiedData!).Should().Be("o\nz\n");
            HelperFiles(name).Should().Equal([kept], "the second run deleted its own file only");
            Encoding.UTF8.GetString(ReadKeptFile(kept)).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_IgnoresWriteTime_ReadOfTheFileFails_KeepsTheFile_AndDoesNotCallItChanged()
    {
        SkipUnlessReadCanBeBlocked();

        var helper = Instance("sh", BlockRead, ignoreTs: true);
        var name = UniqueResourceName("unread-maybe");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 7 }, name);

            result.Success.Should().BeFalse();
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeFalse("the write time did not change");
            ReadKeptFile(result.UnreadFile.Path).Should().Equal(7);
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_Fails_WithNoUnreadChanges_DeletesItsFile()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");

        var helper = Instance("sh", "-c \"exit 3\" \"{}\"");
        var name = UniqueResourceName("failed");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 1 }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().BeNull();
            HelperFiles(name).Should().BeEmpty();
        }
        finally
        {
            // A run that fails the assertions must not leave its file in the temporary folder.
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public void NewRunFileName_EndsInTheExtensionOfTheType()
    {
        // Legacy gives the helper file the extension of the type (TGIN.cs lines 160-181), so that the helper
        // program knows the kind of the file. The extension comes after the part that differs for every run.
        var name = Instance("tool", "{}").NewRunFileName("My Strings");

        name.Should().MatchRegex(
            $"^S4_220557DA_00000000_0000000000000001_{ExternalEditFile.RunSuffixPattern}_My Strings\\.stbl$");
        Instance("tool", "{}").NewRunFileName("My Strings").Should().NotBe(name, "every run has a file of its own");
    }

    [Fact]
    public async Task FileHelper_FileIsInTheKeptEditsFolder()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");

        // Issue #179: the file of a helper run is in Documents/TS4Tools/Edits, not in the temporary folder, so that a
        // kept file is not lost when the system clears that folder. The helper writes the path it got to a probe.
        var probe = Path.Combine(_folder, "path.txt");
        Directory.CreateDirectory(_folder);
        var helper = Instance("sh", $"-c \"printf '%s' \\\"$0\\\" > '{probe}'\" \"{{}}\"");

        var result = await helper.ExecuteAsync(new byte[] { 1 }, UniqueResourceName("where"));

        result.Success.Should().BeTrue();
        Path.GetDirectoryName(File.ReadAllText(probe)).Should().Be(TestAssemblySetup.EditsFolder);
    }

    [Fact]
    public async Task FileHelper_LongResourceName_StillRuns()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");

        // Issue #179: with a name of about 190 bytes or more, the file name was longer than the 255 bytes that a
        // file system takes, and the write of the file threw.
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        var start = UniqueResourceName("long");
        var name = start + new string('n', 300);
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeTrue(result.ErrorMessage);
            Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
        }
        finally
        {
            // The name in the file is cut, so the files are found by the start of the name.
            DeleteHelperFiles(start);
        }
    }

    [Fact]
    public async Task ProcessExited_ClipboardHelper_IsCalledOneTimeAfterTheExit_BeforeTheClipboardIsRead()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var clipboard = HelperClipboard([9]);
        var calls = 0;
        var readBeforeTheCall = false;

        var result = await Instance("sh", "-c \"exit 0\"").ExecuteAsync(new byte[] { 1 }, clipboard: clipboard,
            processExited: () =>
            {
                calls++;
                readBeforeTheCall = clipboard.HelperDataReads > 0;
            });

        result.ModifiedData.Should().Equal(9);
        calls.Should().Be(1);
        readBeforeTheCall.Should().BeFalse("the caller must know that the program ended before its result is read");
    }

    [Fact]
    public async Task ProcessExited_IsCalledAfterAnExitCodeThatIsNotZero()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var clipboardCalls = 0;
        var fileCalls = 0;
        var fileHelper = Instance("sh", "-c \"exit 3\" \"{}\"");
        var name = UniqueResourceName("exit-code");
        try
        {
            var clipboardResult = await Instance("sh", "-c \"exit 3\"").ExecuteAsync(
                new byte[] { 1 }, clipboard: HelperClipboard([9]), processExited: () => clipboardCalls++);
            var fileResult = await fileHelper.ExecuteAsync(new byte[] { 1 }, name, processExited: () => fileCalls++);

            clipboardResult.Success.Should().BeFalse();
            fileResult.Success.Should().BeFalse();
            clipboardCalls.Should().Be(1);
            fileCalls.Should().Be(1);
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task ProcessExited_IsNotCalledIfTheProgramDoesNotStart()
    {
        // No program ran, so no result is pending: the caller must not keep its window open for one.
        var missing = Path.Combine(_folder, "no-such-program-" + Guid.NewGuid().ToString("N"));
        var calls = 0;
        var fileHelper = Instance(missing, "{}");
        var name = UniqueResourceName("no-start");
        try
        {
            var clipboardResult = await Instance(missing, "-x").ExecuteAsync(
                new byte[] { 1 }, clipboard: HelperClipboard([9]), processExited: () => calls++);
            var fileResult = await fileHelper.ExecuteAsync(new byte[] { 1 }, name, processExited: () => calls++);

            clipboardResult.Success.Should().BeFalse();
            fileResult.Success.Should().BeFalse();
            calls.Should().Be(0);
            HelperFiles(name).Should().BeEmpty("a helper that did not start leaves no file");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task ProcessExited_FileHelper_IsCalledOneTimeAfterTheExit_WhileTheFileIsStillThere()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        var name = UniqueResourceName("exited");
        var calls = 0;
        string[] filesAtTheCall = [];
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name, processExited: () =>
            {
                calls++;
                filesAtTheCall = HelperFiles(name);
            });

            result.Success.Should().BeTrue(result.ErrorMessage);
            calls.Should().Be(1);
            filesAtTheCall.Should().ContainSingle("the file is read and deleted after the call");
            File.Exists(filesAtTheCall.Single()).Should().BeFalse("the file is deleted after the read");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task ProcessExited_CodeAfterTheExitRunsOnAnotherThread_IsSentToTheContextOfTheCaller()
    {
        // Issue #179: the view model counts a pending edit in this callback with a field that only the UI thread
        // may change. This context posts its continuations to the thread pool, so the code after the exit of the
        // helper runs on a thread that is not the context: the call must go through Send, before the result is read.
        // The fake clipboard yields when it gets the data, so that the code after it always continues through the
        // posting context, also when the program has already ended when its exit is awaited.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var context = new PoolPostingContext();
        var clipboard = HelperClipboard([9]);
        clipboard.OnSetHelperData = async _ => await Task.Yield();
        var calls = 0;
        var sent = false;
        var readBeforeTheCall = true;
        var previous = SynchronizationContext.Current;
        Task<HelperExecutionResult> run;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            run = Instance("sh", "-c \"exit 0\"").ExecuteAsync(new byte[] { 1 }, clipboard: clipboard,
                processExited: () =>
                {
                    calls++;
                    sent = context.InSend;
                    readBeforeTheCall = clipboard.HelperDataReads > 0;
                });
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        var result = await run;

        result.ModifiedData.Should().Equal(9);
        calls.Should().Be(1);
        sent.Should().BeTrue("the call must run on the context of the caller");
        readBeforeTheCall.Should().BeFalse("the call ends before the result is read");
    }

    [Fact]
    public async Task OnCallerContext_RunsTheCallbackWhereItIsCalled_OnTheContextOrWithNoContext()
    {
        HelperInstance.OnCallerContext(null).Should().BeNull();

        // With no context there is nothing to send to: the callback is the same delegate.
        var previous = SynchronizationContext.Current;
        Action callback = () => { };
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            HelperInstance.OnCallerContext(callback).Should().BeSameAs(callback);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        // When the current context is the captured object, the callback runs at once, with no Send (a shortcut: in
        // the application the context object can differ on the UI thread, and the Send of Avalonia then runs the
        // callback in place). From another thread it is sent.
        var context = new PoolPostingContext();
        var sentFlags = new List<bool>();
        Action? wrapped;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            wrapped = HelperInstance.OnCallerContext(() => sentFlags.Add(context.InSend));
            wrapped!();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await Task.Run(() => wrapped());

        sentFlags.Should().Equal(false, true);
    }

    [Fact]
    public async Task ProcessExited_Throws_TheFileWithTheChangesOfTheHelperIsKept_AndTheResultNamesIt()
    {
        // Issue #179: the callback ran inside the try block before the file was marked as unread, so a throw made
        // the finally block delete the file, which held the changes of the helper.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        var name = UniqueResourceName("exit-throws");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name,
                processExited: () => throw new InvalidOperationException("the window is gone"));

            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Contain("the window is gone");
            result.UnreadFile.Should().NotBeNull();
            var kept = result.UnreadFile!;
            kept.Changed.Should().BeTrue("the helper changed its file");
            HelperFiles(name).Should().ContainSingle().Which.Should().Be(kept.Path);
            File.ReadAllText(kept.Path).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    /// <summary>
    /// A synchronization context that posts to the thread pool, where it is not the current context, and that runs a
    /// send on the calling thread with itself as the current context, and records that it is in a send.
    /// </summary>
    private sealed class PoolPostingContext : SynchronizationContext
    {
        public bool InSend { get; private set; }

        public override void Post(SendOrPostCallback d, object? state) =>
            ThreadPool.QueueUserWorkItem(_ => d(state));

        public override void Send(SendOrPostCallback d, object? state)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            InSend = true;
            try
            {
                d(state);
            }
            finally
            {
                InSend = false;
                SetSynchronizationContext(previous);
            }
        }
    }

    // Issue #179: one rule for a helper file that can hold changes that nothing read (HelperInstance.CheckFileAsync).

    [Fact]
    public async Task FileHelper_ExitsWithAnErrorCode_AfterItChangedItsFile_KeepsTheFile_AndTheResultNamesIt()
    {
        // Legacy deletes the file after an exit code that is not zero, and with it the change of the helper.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"; exit 3\" \"{}\"");
        var name = UniqueResourceName("error-changed");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull("the helper did not finish, so its data is not applied");
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeTrue();
            HelperFiles(name).Should().ContainSingle().Which.Should().Be(result.UnreadFile.Path);
            File.ReadAllText(result.UnreadFile.Path).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_IgnoresWriteTime_ExitsWithAnErrorCode_FileUnchanged_DeletesTheFile()
    {
        // The write time cannot tell, so the content is compared with the data that the helper received. Without the
        // comparison each error exit of such a helper left a full copy of the resource in the temporary folder.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"exit 3\" \"{}\"", ignoreTs: true);
        var name = UniqueResourceName("error-ignore-same");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 1 }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().BeNull("the file holds the data that the helper received");
            HelperFiles(name).Should().BeEmpty();
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_IgnoresWriteTime_ExitsWithAnErrorCode_ContentChangedWithTheSameWriteTime_KeepsTheFile()
    {
        // The helper sets the write time back after its change, so only the content shows the change.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh",
            "-c \"cp -p \\\"$0\\\" \\\"$0.t\\\"; echo y >> \\\"$0\\\"; touch -r \\\"$0.t\\\" \\\"$0\\\"; rm \\\"$0.t\\\"; exit 3\" \"{}\"",
            ignoreTs: true);
        var name = UniqueResourceName("error-ignore-changed");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeTrue("the content is known to differ");
            File.ReadAllText(result.UnreadFile.Path).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FileHelper_WriteTimeCannotBeRead_ExitsWithAnErrorCode_KeepsTheFileOnlyIfTheContentChanged(bool change)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", change ? "-c \"echo y >> \\\"$0\\\"; exit 3\" \"{}\"" : "-c \"exit 3\" \"{}\"");
        helper.WriteTimeReader = _ => throw new IOException("no time");
        var name = UniqueResourceName("error-no-time");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            if (change)
            {
                result.UnreadFile.Should().NotBeNull();
                result.UnreadFile!.Changed.Should().BeTrue();
                File.ReadAllText(result.UnreadFile.Path).Should().Be("x\ny\n");
            }
            else
            {
                result.UnreadFile.Should().BeNull();
                HelperFiles(name).Should().BeEmpty();
            }
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_RemovesItsFile_ExitsWithAnErrorCode_NamesNoFile()
    {
        // The write time of a missing file reads as the year 1601 with no exception, which looks like a change.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"rm \\\"$0\\\"; exit 3\" \"{}\"");
        var name = UniqueResourceName("error-gone");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 1 }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().BeNull("there is no file to keep");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    // Issue #179: every exception from the read of the write time counts as "can hold changes", not only an
    // IOException or an UnauthorizedAccessException.

    [Fact]
    public async Task FileHelper_WriteTimeReadThrowsAnotherException_AfterANormalExit_ReadsTheFile()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        helper.WriteTimeReader = _ => throw new NotSupportedException("no time here");
        var name = UniqueResourceName("other-normal");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeTrue(result.ErrorMessage);
            Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_WriteTimeReadThrowsAnotherException_ErrorExitWithAChange_KeepsTheFile()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"; exit 3\" \"{}\"");
        helper.WriteTimeReader = _ => throw new NotSupportedException("no time here");
        var name = UniqueResourceName("other-error");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().NotBeNull();
            File.ReadAllText(result.UnreadFile!.Path).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_WriteTimeReadThrowsAnotherException_ExitCallbackThrows_KeepsTheFile_AndReturnsAResult()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        helper.WriteTimeReader = _ => throw new NotSupportedException("no time here");
        var name = UniqueResourceName("other-callback");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name,
                processExited: () => throw new InvalidOperationException("the window is gone"));

            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Contain("the window is gone");
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeFalse("the time is not known and the content was not compared");
            File.ReadAllText(result.UnreadFile.Path).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_IgnoresWriteTime_ErrorExit_TheContentReadThrowsAnotherException_KeepsTheFile()
    {
        // The comparison of the content cannot run, so the file can hold changes. An exception that left the
        // comparison made the run delete the file.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"exit 3\" \"{}\"", ignoreTs: true);
        helper.ContentReader = _ => throw new NotSupportedException("no content here");
        var name = UniqueResourceName("other-content");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 1 }, name);

            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Be("Helper process exited with code 3");
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeFalse("the content is not known");
            File.Exists(result.UnreadFile.Path).Should().BeTrue();
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    // Issue #179: a file that goes away after the check of its state, or during the comparison of its content, is
    // not kept. A result that named it sent the user to a file that does not exist.

    [Fact]
    public async Task FileHelper_ErrorExit_TheFileGoesAwayAfterTheCheckOfItsState_KeepsNoFile()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"exit 3\" \"{}\"");
        helper.WriteTimeReader = path =>
        {
            File.Delete(path);
            return Task.FromResult(DateTime.MinValue); // another time than the written one: the state is Changed
        };
        var name = UniqueResourceName("gone-after-check");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 1 }, name);

            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Be("Helper process exited with code 3");
            result.UnreadFile.Should().BeNull("the file does not exist");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_IgnoresWriteTime_ErrorExit_TheFileGoesAwayDuringTheComparison_KeepsNoFile()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"exit 3\" \"{}\"", ignoreTs: true);
        helper.ContentReader = path =>
        {
            File.Delete(path);
            throw new FileNotFoundException("the file is gone", path);
        };
        var name = UniqueResourceName("gone-in-comparison");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 1 }, name);

            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Be("Helper process exited with code 3");
            result.UnreadFile.Should().BeNull("the file does not exist");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    // Issue #179, review round 4: a change that keeps the length of the file. The length check cannot see it, so only
    // the comparison of the content does.

    /// <summary>Overwrites the first byte of the file with "z" in place, so its length stays, and exits 3.</summary>
    private const string OverwriteFirstByteAndFail =
        "-c \"printf z | dd of=\\\"$0\\\" bs=1 count=1 conv=notrunc 2>/dev/null; exit 3\" \"{}\"";

    /// <summary>As <see cref="OverwriteFirstByteAndFail"/>, and sets the write time back to the time before.</summary>
    private const string OverwriteFirstByteKeepTimeAndFail =
        "-c \"cp -p \\\"$0\\\" \\\"$0.t\\\"; printf z | dd of=\\\"$0\\\" bs=1 count=1 conv=notrunc 2>/dev/null; " +
        "touch -r \\\"$0.t\\\" \\\"$0\\\"; rm \\\"$0.t\\\"; exit 3\" \"{}\"";

    [Fact]
    public async Task FileHelper_IgnoresWriteTime_ErrorExit_SameLengthDifferentContent_KeepsTheFileAsChanged()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", OverwriteFirstByteKeepTimeAndFail, ignoreTs: true);
        var name = UniqueResourceName("same-length-ignore");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeTrue("the content is known to differ");
            File.ReadAllText(result.UnreadFile.Path).Should().Be("z\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task FileHelper_WriteTimeCannotBeRead_ErrorExit_SameLengthDifferentContent_KeepsTheFileAsChanged()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", OverwriteFirstByteAndFail);
        helper.WriteTimeReader = _ => throw new IOException("no time");
        var name = UniqueResourceName("same-length-no-time");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeFalse();
            result.ModifiedData.Should().BeNull();
            result.UnreadFile.Should().NotBeNull();
            result.UnreadFile!.Changed.Should().BeTrue("the content is known to differ");
            File.ReadAllText(result.UnreadFile.Path).Should().Be("z\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task CheckFile_FileIsGone_GivesGone()
    {
        var file = Path.Combine(_folder, "gone-" + Guid.NewGuid().ToString("N"));

        (await Instance("tool", "{}").CheckFileAsync(file, DateTime.UtcNow)).Should().Be(HelperInstance.HelperFileState.Gone);
    }

    [Fact]
    public async Task FileHelper_WriteTimeCannotBeReadAfterTheExit_ReadsTheFile()
    {
        // The time cannot say that the file is unchanged, so the file can hold changes and is read. Before the one
        // rule the exception ended the run and the file was deleted.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        helper.WriteTimeReader = _ => throw new IOException("no time");
        var name = UniqueResourceName("no-time");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name);

            result.Success.Should().BeTrue(result.ErrorMessage);
            Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
            HelperFiles(name).Should().BeEmpty("the data was read, so the file is deleted");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    // Issue #179: a helper run through the view model, for the cases of the review that had no test.

    private static readonly ResourceKey StblKey = new(0x220557DA, 0, 0x1111);

    private static async Task<(MainWindowViewModel Vm, MockFileSystemService Fs, FakeDialogService Dialogs)>
        CreateViewModelAsync()
    {
        var package = DbpfPackage.CreateNew();
        var stbl = new StblResource(StblKey, ReadOnlyMemory<byte>.Empty);
        stbl.Add(0x10, "Hello");
        package.AddResource(StblKey, stbl.Data);
        var fs = new MockFileSystemService();
        var dialogs = new FakeDialogService();
        var vm = new MainWindowViewModel(fs, dialogs, model => new Border { DataContext = model })
        {
            Clipboard = new FakeClipboardService(),
            ProcessLauncher = new FakeLauncher()
        };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single();
        await vm.PendingSelectionTask;
        return (vm, fs, dialogs);
    }

    /// <summary>A file helper with a key of its own, so that a test finds only the files of its own runs.</summary>
    private static (HelperInstance Helper, string Stem) FileHelperWithOwnKey(string command, string arguments)
    {
        var key = new ResourceKey(0x220557DA, 0x7E57, (ulong)Random.Shared.NextInt64(1, long.MaxValue));
        var helper = new HelperInstance(
            new HelperDefinition { Id = "test", Label = "Test helper", Command = command, Arguments = arguments },
            key.ResourceType, key.ResourceGroup, key.Instance);
        return (helper, ExternalEditFile.Stem(key));
    }

    private static string[] FilesWithStem(string stem) => Directory.Exists(TestAssemblySetup.EditsFolder)
        ? Directory.GetFiles(TestAssemblySetup.EditsFolder, stem + "_*")
        : [];

    [Fact]
    public async Task ViewModel_HelperFailsToStart_SaysSo_LeavesNoFile_AndNothingIsPending()
    {
        var (vm, _, dialogs) = await CreateViewModelAsync();
        var missing = Path.Combine(_folder, "no-such-program-" + Guid.NewGuid().ToString("N"));
        var (helper, stem) = FileHelperWithOwnKey(missing, "{}");
        try
        {
            await vm.ExecuteHelperAsync(helper);

            vm.StatusMessage.Should().StartWith("Helper error: Failed to start ").And.NotContain("kept");
            FilesWithStem(stem).Should().BeEmpty();
            vm.ExternalEditsPendingForTesting.Should().Be(0);
            vm.IsPackageDirty.Should().BeFalse();
            dialogs.CommitPrompts.Should().BeEmpty();
        }
        finally
        {
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_HelperExitsWithAnErrorCode_FileUnchanged_DeletesTheFile_AndSaysOnlyThatItFailed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, _, dialogs) = await CreateViewModelAsync();
        var (helper, stem) = FileHelperWithOwnKey("sh", "-c \"exit 3\" \"{}\"");
        try
        {
            await vm.ExecuteHelperAsync(helper);

            vm.StatusMessage.Should().Be("Helper error: Helper process exited with code 3");
            FilesWithStem(stem).Should().BeEmpty();
            vm.ExternalEditsPendingForTesting.Should().Be(0);
            vm.IsPackageDirty.Should().BeFalse();
            dialogs.CommitPrompts.Should().BeEmpty();
        }
        finally
        {
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_HelperRemovesItsFileAndExitsWithAnErrorCode_TheStatusNamesNoFile()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, _, dialogs) = await CreateViewModelAsync();
        var (helper, stem) = FileHelperWithOwnKey("sh", "-c \"rm \\\"$0\\\"; exit 3\" \"{}\"");
        try
        {
            await vm.ExecuteHelperAsync(helper);

            vm.StatusMessage.Should().Be("Helper error: Helper process exited with code 3");
            vm.ExternalEditsPendingForTesting.Should().Be(0);
            dialogs.CommitPrompts.Should().BeEmpty();
        }
        finally
        {
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_HelperExitsWithAnErrorCode_AfterItChangedItsFile_KeepsAndNamesTheFile_AndAppliesNothing()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, _, dialogs) = await CreateViewModelAsync();
        var (helper, stem) = FileHelperWithOwnKey("sh", "-c \"echo y >> \\\"$0\\\"; exit 3\" \"{}\"");
        try
        {
            await vm.ExecuteHelperAsync(helper);

            var kept = FilesWithStem(stem).Should().ContainSingle().Subject;
            vm.StatusMessage.Should().Be(
                "Helper error: Helper process exited with code 3. The edited data was kept: "
                + TS4Tools.UI.ErrorText.Redact(kept) + ". " + ExternalEditFolder.KeptFileHint);
            File.ReadAllText(kept).Should().EndWith("y\n");
            vm.ExternalEditsPendingForTesting.Should().Be(0);
            vm.IsPackageDirty.Should().BeFalse("the data of a helper that failed is not applied");
            dialogs.CommitPrompts.Should().BeEmpty();
        }
        finally
        {
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_IgnoreTimeHelper_ErrorExit_SameLengthDifferentContent_TheStatusSaysTheDataWasKept()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, _, dialogs) = await CreateViewModelAsync();
        var key = new ResourceKey(0x220557DA, 0x7E57, (ulong)Random.Shared.NextInt64(1, long.MaxValue));
        var helper = new HelperInstance(
            new HelperDefinition
            {
                Id = "test",
                Label = "Test helper",
                Command = "sh",
                Arguments = OverwriteFirstByteKeepTimeAndFail,
                IgnoreWriteTimestamp = true
            },
            key.ResourceType, key.ResourceGroup, key.Instance);
        var stem = ExternalEditFile.Stem(key);
        try
        {
            await vm.ExecuteHelperAsync(helper);

            var kept = FilesWithStem(stem).Should().ContainSingle().Subject;
            vm.StatusMessage.Should().Be(
                "Helper error: Helper process exited with code 3. The edited data was kept: "
                + TS4Tools.UI.ErrorText.Redact(kept) + ". " + ExternalEditFolder.KeptFileHint);
            File.ReadAllBytes(kept)[0].Should().Be((byte)'z');
            vm.IsPackageDirty.Should().BeFalse();
            dialogs.CommitPrompts.Should().BeEmpty();
        }
        finally
        {
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_HelperApplyStepThrowsBeforeTheCommit_KeepsTheData_AndAnotherEditCanStart()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, fs, dialogs) = await CreateViewModelAsync();
        var (helper, stem) = FileHelperWithOwnKey("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        dialogs.CommitAnswers.Enqueue(CommitPromptResult.Commit);
        try
        {
            vm.OutsideChangeStartingForTesting = () => throw new InvalidOperationException("before the commit");
            await vm.ExecuteHelperAsync(helper);

            const string Marker = "Helper error: before the commit. The edited data was kept: ";
            vm.StatusMessage.Should().StartWith(Marker).And.EndWith($". {ExternalEditFolder.KeptFileHint}");
            var kept = vm.StatusMessage[Marker.Length..^(ExternalEditFolder.KeptFileHint.Length + 2)];
            fs.FileExists(kept).Should().BeTrue("the status must give the file with the data");
            fs.WrittenFiles[kept].Should().EndWith("y\n"u8.ToArray());
            vm.ExternalEditsPendingForTesting.Should().Be(0);
            vm.IsPackageDirty.Should().BeFalse();

            vm.OutsideChangeStartingForTesting = null;
            await vm.ExecuteHelperAsync(helper);

            vm.StatusMessage.Should().Be("Resource updated by Test helper");
            vm.ExternalEditsPendingForTesting.Should().Be(0);
        }
        finally
        {
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    // Issue #324: the window closes while a helper is still open.

    /// <summary>Waits until the view model records <paramref name="count"/> running programs.</summary>
    private static async Task WaitForRunningAsync(MainWindowViewModel vm, int count)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (vm.ExternalProgramsRunningForTesting != count)
        {
            if (DateTime.UtcNow > until) throw new TimeoutException($"{count} running programs were expected");
            await Task.Delay(10);
        }
    }

    /// <summary>A shell command that waits until the file <c>$1</c> exists; <c>$0</c> is the file of the helper.</summary>
    private static string WaitForGate(string gate, bool clipboard = false) => clipboard
        ? $"-c \"while [ ! -e \\\"$0\\\" ]; do sleep 0.02; done\" \"{gate}\""
        : $"-c \"while [ ! -e \\\"$1\\\" ]; do sleep 0.02; done\" \"{{}}\" \"{gate}\"";

    private static HelperInstance HeldHelper(ResourceKey key, string arguments, bool readOnly = false) => new(
        new HelperDefinition
        {
            Id = "test",
            Label = "Test helper",
            Command = "sh",
            Arguments = arguments,
            IsReadOnly = readOnly
        },
        key.ResourceType, key.ResourceGroup, key.Instance);

    private static async Task<(MainWindowViewModel Vm, FakeResourceOpsDialogService Ops, string Resource)>
        CreateViewModelWithQuestionAsync()
    {
        var (vm, _, _) = await CreateViewModelAsync();
        var ops = new FakeResourceOpsDialogService { ChoiceAnswer = MainWindowViewModel.KeepOpenAnswer };
        vm.ResourceOpsDialogs = ops;
        var item = vm.Resources.Single();
        var resource = !string.IsNullOrEmpty(item.ShownName)
            ? item.ShownName
            : $"TGI {item.Key.ResourceType:X8}-{item.Key.ResourceGroup:X8}-{item.Key.Instance:X16}";
        return (vm, ops, resource);
    }

    [Fact]
    public async Task ViewModel_FileHelperRunning_WindowClose_AsksAndNamesTheFile_KeepOpenRefuses()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, ops, resource) = await CreateViewModelWithQuestionAsync();
        var gate = Path.Combine(_folder, "gate");
        var key = new ResourceKey(0x220557DA, 0x7E57, (ulong)Random.Shared.NextInt64(1, long.MaxValue));
        var stem = ExternalEditFile.Stem(key);
        var run = vm.ExecuteHelperAsync(HeldHelper(key, WaitForGate(gate)));
        try
        {
            await WaitForRunningAsync(vm, 1);
            var file = FilesWithStem(stem).Should().ContainSingle().Subject;

            var canClose = await vm.PrepareWindowCloseAsync();

            canClose.Should().BeFalse();
            ops.Choices.Should().ContainSingle().Which.Message.Should()
                .Contain($"Test helper for {resource}: {TS4Tools.UI.ErrorText.Redact(file)}");
            vm.StatusMessage.Should().Be($"The window stays open. Still open: Test helper for {resource}");
        }
        finally
        {
            File.WriteAllText(gate, "");
            await run;
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }

        vm.ExternalProgramsRunningForTesting.Should().Be(0);
    }

    [Fact]
    public async Task ViewModel_ClipboardHelperRunning_WindowClose_AsksAndSaysThatTheResultStaysOnTheClipboard()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, ops, resource) = await CreateViewModelWithQuestionAsync();
        var gate = Path.Combine(_folder, "gate");
        var run = vm.ExecuteHelperAsync(HeldHelper(StblKey, WaitForGate(gate, clipboard: true)));
        try
        {
            await WaitForRunningAsync(vm, 1);

            var canClose = await vm.PrepareWindowCloseAsync();

            canClose.Should().BeFalse();
            var message = ops.Choices.Should().ContainSingle().Subject.Message;
            message.Should().Contain($"Test helper for {resource} (it uses the clipboard)")
                .And.Contain("leaves its result on the clipboard")
                .And.NotContain("import");
        }
        finally
        {
            File.WriteAllText(gate, "");
            await run;
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_ReadOnlyHelperRunning_WindowClose_DoesNotAsk()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, ops, _) = await CreateViewModelWithQuestionAsync();
        var gate = Path.Combine(_folder, "gate");
        var key = new ResourceKey(0x220557DA, 0x7E57, (ulong)Random.Shared.NextInt64(1, long.MaxValue));
        var stem = ExternalEditFile.Stem(key);
        var run = vm.ExecuteHelperAsync(HeldHelper(key, WaitForGate(gate), readOnly: true));
        try
        {
            // The file of the helper exists once it was written, right before the start.
            var until = DateTime.UtcNow.AddSeconds(30);
            while (FilesWithStem(stem).Length == 0 && DateTime.UtcNow < until) await Task.Delay(10);
            FilesWithStem(stem).Should().ContainSingle();

            var canClose = await vm.PrepareWindowCloseAsync();

            canClose.Should().BeTrue("a read-only helper cannot return an edit");
            ops.Choices.Should().BeEmpty();
            vm.ExternalProgramsRunningForTesting.Should().Be(0);
        }
        finally
        {
            File.WriteAllText(gate, "");
            await run;
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_HelperRunning_CloseAnyway_TheWindowCloses()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, ops, _) = await CreateViewModelWithQuestionAsync();
        ops.ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer;
        var gate = Path.Combine(_folder, "gate");
        var run = vm.ExecuteHelperAsync(HeldHelper(StblKey, WaitForGate(gate, clipboard: true)));
        try
        {
            await WaitForRunningAsync(vm, 1);

            (await vm.PrepareWindowCloseAsync()).Should().BeTrue();
            ops.Choices.Should().ContainSingle();
        }
        finally
        {
            File.WriteAllText(gate, "");
            await run;
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ViewModel_FileHelperExitsDuringTheQuestion_CancelAtTheCommitPrompt_CloseAnyway_TheWindowStaysOpen()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var (vm, fs, dialogs) = await CreateViewModelAsync();
        var ops = new FakeResourceOpsDialogService { ChoiceAnswer = MainWindowViewModel.CloseAnywayAnswer };
        vm.ResourceOpsDialogs = ops;
        var item = vm.Resources.Single();
        var resource = !string.IsNullOrEmpty(item.ShownName)
            ? item.ShownName
            : $"TGI {item.Key.ResourceType:X8}-{item.Key.ResourceGroup:X8}-{item.Key.Instance:X16}";
        var gate = Path.Combine(_folder, "gate");
        var key = new ResourceKey(0x220557DA, 0x7E57, (ulong)Random.Shared.NextInt64(1, long.MaxValue));
        var stem = ExternalEditFile.Stem(key);
        // The helper waits for the gate, then changes its file and exits.
        var run = vm.ExecuteHelperAsync(HeldHelper(
            key, $"-c \"while [ ! -e \\\"$1\\\" ]; do sleep 0.02; done; echo y >> \\\"$0\\\"\" \"{{}}\" \"{gate}\""));
        try
        {
            await WaitForRunningAsync(vm, 1);
            var helperFile = FilesWithStem(stem).Should().ContainSingle().Subject;
            ops.WhileChoiceIsShown = async () =>
            {
                // The user saves in the helper and closes it, and answers Cancel at the commit prompt: the helper
                // file is deleted, and the data goes to a new file that only the status names.
                dialogs.CommitAnswers.Enqueue(CommitPromptResult.Cancel);
                File.WriteAllText(gate, "");
                await run;
            };

            var canClose = await vm.PrepareWindowCloseAsync();

            canClose.Should().BeFalse("the question named a helper that closed while it was open");
            File.Exists(helperFile).Should().BeFalse("the helper run deleted the file that the question named");
            const string Marker = ". The edited data was kept: ";
            vm.StatusMessage.Should().StartWith(
                $"The window stays open, because Test helper for {resource} closed while the question was open. "
                + "Close the window again. ").And.Contain(Marker);
            vm.StatusMessage.Should().EndWith($". {ExternalEditFolder.KeptFileHint}");
            var kept = vm.StatusMessage[(vm.StatusMessage.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length)..^(ExternalEditFolder.KeptFileHint.Length + 2)];
            fs.FileExists(kept).Should().BeTrue("the status must still name the file with the data");
            fs.WrittenFiles[kept].Should().EndWith("y\n"u8.ToArray());
        }
        finally
        {
            File.WriteAllText(gate, "");
            await run;
            foreach (var file in FilesWithStem(stem)) File.Delete(file);
            await vm.DisposeAsync();
        }
    }

    [Fact]
    public async Task ProcessStarted_GetsTheFileOfAFileHelper_BeforeTheProcessStarts()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var helper = Instance("sh", "-c \"echo y >> \\\"$0\\\"\" \"{}\"");
        var name = UniqueResourceName("started");
        string? started = null;
        string? contentAtStart = null;
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { (byte)'x', (byte)'\n' }, name, processStarted: file =>
            {
                started = file;
                contentAtStart = File.ReadAllText(file!);
            });

            result.Success.Should().BeTrue(result.ErrorMessage);
            started.Should().NotBeNull().And.Contain(name);
            contentAtStart.Should().Be("x\n", "the helper did not run yet");
            Encoding.UTF8.GetString(result.ModifiedData!).Should().Be("x\ny\n");
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task ProcessStarted_GetsNullForAClipboardHelper_BeforeTheProcessStarts()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var marker = Path.Combine(_folder, "ran");
        var helper = Instance("sh", $"-c \"echo y > \\\"$0\\\"\" \"{marker}\"");
        var calls = 0;
        var ranAtStart = true;

        var result = await helper.ExecuteAsync(new byte[] { 1 }, clipboard: HelperClipboard([2]), processStarted: file =>
        {
            calls++;
            file.Should().BeNull();
            ranAtStart = File.Exists(marker);
        });

        result.Success.Should().BeTrue(result.ErrorMessage);
        calls.Should().Be(1);
        ranAtStart.Should().BeFalse("the callback comes before the start");
        File.Exists(marker).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProcessStarted_Throws_TheHelperDoesNotStart_AndLeavesNoFile(bool clipboard)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the helper is a shell command");
        var marker = Path.Combine(_folder, "ran");
        var helper = Instance("sh", clipboard
            ? $"-c \"echo y > \\\"$0\\\"\" \"{marker}\""
            : $"-c \"echo y > \\\"$1\\\"\" \"{{}}\" \"{marker}\"");
        var name = UniqueResourceName("start-throws");
        try
        {
            var result = await helper.ExecuteAsync(new byte[] { 1 }, name, clipboard: HelperClipboard([2]),
                processStarted: _ => throw new InvalidOperationException("no start"));

            result.Success.Should().BeFalse();
            result.ErrorMessage.Should().Be("no start");
            result.UnreadFile.Should().BeNull();
            File.Exists(marker).Should().BeFalse("the helper must not start");
            HelperFiles(name).Should().BeEmpty();
        }
        finally
        {
            DeleteHelperFiles(name);
        }
    }

    [Fact]
    public async Task HelperMenuItem_ExecuteCommand_IsCachedAndRunsTheHelper()
    {
        var helper = new HelperInstance(
            new HelperDefinition { Id = "h", Label = "Helper", Command = "true" }, 0x220557DA, 0, 1);
        var runs = 0;
        HelperInstance? ran = null;
        var item = new TS4Tools.UI.ViewModels.HelperMenuItemViewModel(helper, h =>
        {
            runs++;
            ran = h;
            return Task.CompletedTask;
        });

        item.ExecuteCommand.Should().BeSameAs(item.ExecuteCommand);

        await item.ExecuteCommand.ExecuteAsync(null);

        runs.Should().Be(1);
        ran.Should().BeSameAs(helper);
    }
}
