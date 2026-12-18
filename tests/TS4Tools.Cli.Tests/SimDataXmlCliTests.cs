using AwesomeAssertions;
using TS4Tools.Cli.Commands;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The conversion of SimData between the binary form of the game and the XML form of Sims 4 Studio in
/// <c>unpack</c>, <c>pack</c>, <c>extract</c> and <c>replace</c>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pe/Import/Import.cs lines 810-826 (ImportStream imports any bytes for any
///   type) and s4pe/MainForm.cs lines 1866-1880 (ExportFile writes the decompressed bytes). Legacy has no XML form of
///   SimData; the expected bytes come from the golden sample of SimDataXmlTests, which matches the game data.
/// </summary>
public class SimDataXmlCliTests
{
    private static readonly ResourceKey SimDataKey = new(0x545AC67A, 0x005FDD0C, 0x3518A);

    private const string KeyText = "545AC67A:005FDD0C:000000000003518A";

    private const string XmlName = "545AC67A!005FDD0C!000000000003518A.sample.SimData.xml";

    /// <summary>A copy of <c>SimDataXmlTests.SampleXml</c>: the XML that <c>ToXml</c> writes for <see cref="SampleHex"/>.</summary>
    private const string SampleXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <SimData version="0x00000101" u="0x00000000">
          <Instances>
            <I name="sample" schema="Sample" type="Object">
              <T name="label">Hi</T>
              <L name="numbers">
                <T type="Int64">5</T>
                <T type="Int64">-1</T>
              </L>
              <V name="pick" variant="0x00000010" schema="Flags">
                <T name="a">1</T>
                <T name="b">0</T>
                <T name="c">1</T>
              </V>
              <T name="size">0.1</T>
            </I>
          </Instances>
          <Schemas>
            <Schema name="Sample" schema_hash="0x11111111">
              <Columns>
                <Column name="label" type="String" flags="0x00000000"/>
                <Column name="numbers" type="Vector" flags="0x00000000"/>
                <Column name="pick" type="Variant" flags="0x00000000"/>
                <Column name="size" type="Single" flags="0x00000000"/>
              </Columns>
            </Schema>
            <Schema name="Flags" schema_hash="0x22222222">
              <Columns>
                <Column name="a" type="Boolean" flags="0x00000000"/>
                <Column name="b" type="Boolean" flags="0x00000000"/>
                <Column name="c" type="Boolean" flags="0x00000000"/>
              </Columns>
            </Schema>
          </Schemas>
        </SimData>
        """;

    /// <summary>A copy of <c>SimDataXmlTests.SampleHex</c>.</summary>
    private const string SampleHex =
        "44415441010100001800000004000000E0000000020000000000000000000000" +
        "B7010000FF98DA23C80000000D000000180000006C0000000100000000000080" +
        "C59D1C81C40000000D00000003000000700000000100000000000080C59D1C81" +
        "000000800100000001000000640000000300000000000080C59D1C8100000080" +
        "0800000008000000580000000200000000000000000000000000000000000000" +
        "300000003C000000020000001400000010000000CDCCCC3D0000000000000000" +
        "0100010000000000000000000000000048690000000000000000000000000000" +
        "0500000000000000FFFFFFFFFFFFFFFFD4000000FF98DA231111111118000000" +
        "2000000004000000C900000032F6CD6822222222030000005800000003000000" +
        "9F000000729FFE230A00000014000000000000807E0000006D0864660E000000" +
        "0400000000000080720000006633E780150000000C0000000000008050000000" +
        "7D7A86E10B00000000000000000000805F0000007C5D0C050000000002000000" +
        "00000080490000007D5D0C05000000000100000000000080330000007E5D0C05" +
        "0000000000000000000000806C6162656C006E756D62657273007069636B0073" +
        "697A650053616D706C6500610062006300466C6167730073616D706C6500";

    // A checkout on Windows can turn the line ends of this file into \r\n. The text must not depend on that.
    private static string Sample => SampleXml.ReplaceLineEndings("\n") + "\n";

    private static byte[] SampleData => Convert.FromHexString(SampleHex);

    private static Task<string> SamplePackageAsync(Scratch scratch, byte[]? data = null) =>
        TestPackages.CreateAsync(scratch.PathOf("in.package"), [new TestResource(SimDataKey, data ?? SampleData)]);

    private static async Task<string> UnpackAsync(Scratch scratch, string package, params string[] options)
    {
        string dir = scratch.PathOf("out");
        var run = await CliRunner.RunAsync(["unpack", package, dir, .. options]);
        run.ExitCode.Should().Be(0, run.Err);
        return dir;
    }

    /// <summary>The decompressed bytes of the SimData resource of <paramref name="package"/>.</summary>
    private static async Task<byte[]> ResourceOfAsync(Scratch scratch, string package)
    {
        string file = scratch.PathOf(Guid.NewGuid().ToString("N") + ".bin");
        var run = await CliRunner.RunAsync("extract", package, KeyText, file);
        run.ExitCode.Should().Be(0, run.Err);
        return await File.ReadAllBytesAsync(file);
    }

    [Fact]
    public async Task Unpack_S4sNames_WritesSimDataXml_AndPackGivesItBack()
    {
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        string dir = await UnpackAsync(scratch, package, "--use-s4s-filenames");

        string file = Directory.GetFiles(Path.Combine(dir, "resources")).Should().ContainSingle().Subject;
        Path.GetFileName(file).Should().Be(XmlName);
        (await File.ReadAllTextAsync(file)).Should().Be(Sample);

        using (var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir, "manifest.json"))))
        {
            manifest.RootElement.GetProperty("formatVersion").GetInt32().Should().Be(2);
            var entry = manifest.RootElement.GetProperty("resources")[0];
            entry.GetProperty("form").GetString().Should().Be("simdata-xml");
            entry.GetProperty("memSize").GetInt64().Should().Be(SampleData.Length, "memSize is the size of the resource");
            entry.GetProperty("sha256").GetString().Should()
                .Be(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Sample))), "the hash covers the file");
        }

        string repacked = scratch.PathOf("repacked.package");
        var pack = await CliRunner.RunAsync("pack", dir, repacked);
        pack.ExitCode.Should().Be(0, pack.Err);
        pack.Out.Should().Contain("0 edited");
        pack.Err.Should().Contain("note: converted 1 SimData file(s) from XML");

        var compare = await CliRunner.RunAsync("compare", package, repacked);
        compare.ExitCode.Should().Be(0, compare.Out + compare.Err);
    }

    [Fact]
    public async Task Unpack_WithoutTheOption_KeepsBinary_AndManifestVersion1()
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch));

        string file = Directory.GetFiles(Path.Combine(dir, "resources")).Should().ContainSingle().Subject;
        (await File.ReadAllBytesAsync(file)).Should().Equal(SampleData);
        string manifest = await File.ReadAllTextAsync(Path.Combine(dir, "manifest.json"));
        manifest.Should().Contain("\"formatVersion\": 1").And.NotContain("form\"");
    }

    [Fact]
    public async Task Unpack_SimDataThatDoesNotComeBack_StaysBinary()
    {
        using var scratch = new Scratch();
        byte[] data = [.. SampleData, 0];
        string package = await SamplePackageAsync(scratch, data);
        string dir = scratch.PathOf("out");
        var run = await CliRunner.RunAsync("unpack", package, dir, "--use-s4s-filenames");
        run.ExitCode.Should().Be(0, run.Err);

        string file = Directory.GetFiles(Path.Combine(dir, "resources")).Should().ContainSingle().Subject;
        Path.GetFileName(file).Should().Be("545AC67A!005FDD0C!000000000003518A.sample.SimData.data");
        (await File.ReadAllBytesAsync(file)).Should().Equal(data);
        string listPath = Path.Combine(dir, UnpackCommand.BinarySimDataFileName);
        run.Err.ReplaceLineEndings("\n").Split('\n').Where(l => l.StartsWith("note: ", StringComparison.Ordinal)).Should().ContainSingle()
            .Which.Should().Be($"note: 1 SimData file(s) keep the data of the package (.SimData.data), because they have no XML form that gives back the same bytes; {listPath} lists each with the reason");
        (await File.ReadAllLinesAsync(listPath)).Should().Equal(
            "resources/545AC67A!005FDD0C!000000000003518A.sample.SimData.data: the XML does not give back the same bytes");
        (await File.ReadAllTextAsync(Path.Combine(dir, "manifest.json"))).Should().Contain("\"formatVersion\": 1");

        // pack does not read the list, and a second unpack with --force replaces it.
        string repacked = scratch.PathOf("repacked.package");
        var pack = await CliRunner.RunAsync("pack", dir, repacked);
        pack.ExitCode.Should().Be(0);
        pack.Err.Should().NotContain(UnpackCommand.BinarySimDataFileName);
        (await ResourceOfAsync(scratch, repacked)).Should().Equal(data);

        (await CliRunner.RunAsync("unpack", await SamplePackageAsync(scratch), dir, "--use-s4s-filenames", "--force"))
            .ExitCode.Should().Be(0);
        File.Exists(listPath).Should().BeFalse();
    }

    [Fact]
    public async Task Unpack_SimDataThatIsNotValid_ListsTheMessageOfTheDecoder()
    {
        using var scratch = new Scratch();
        byte[] data = SampleData;
        data[4] = 0x02; // version 0x102
        string dir = scratch.PathOf("out");
        var run = await CliRunner.RunAsync("unpack", await SamplePackageAsync(scratch, data), dir, "--use-s4s-filenames");
        run.ExitCode.Should().Be(0, run.Err);

        var line = (await File.ReadAllLinesAsync(Path.Combine(dir, UnpackCommand.BinarySimDataFileName))).Should().ContainSingle().Subject;
        line.Should().StartWith("resources/545AC67A!005FDD0C!000000000003518A.").And.Contain(".SimData.data: The SimData version is 0x00000102.");
    }

    [Fact]
    public async Task Unpack_ControlCharactersOfAName_GiveOneLineWithNoControlCharacter()
    {
        using var scratch = new Scratch();
        // The column name "label" becomes ESC, CR, LF, "ab", and its type the unknown 99.
        byte[] data = SampleData;
        int position = data.AsSpan().IndexOf("label\0"u8);
        "\u001B\r\nab"u8.CopyTo(data.AsSpan(position));
        for (int entry = 0; entry + 20 <= data.Length; entry += 4)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entry)) + entry == position)
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(entry + 8), 99);
        }
        string dir = scratch.PathOf("out");
        var run = await CliRunner.RunAsync("unpack", await SamplePackageAsync(scratch, data), dir, "--use-s4s-filenames");
        run.ExitCode.Should().Be(0, run.Err);

        // The list has the line ends of the system, so it is read as lines.
        string line = (await File.ReadAllLinesAsync(Path.Combine(dir, UnpackCommand.BinarySimDataFileName))).Should().ContainSingle().Subject;
        line.Any(char.IsControl).Should().BeFalse(line);
        line.Should().Contain("The column '\\u001B\\r\\nab' of the schema 'Sample' has the unknown type 99.");
        run.Err.Should().NotContain("\u001B");
    }

    [Fact]
    public async Task Unpack_WithoutS4sNames_WritesNoList()
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch, [.. SampleData, 0]));
        File.Exists(Path.Combine(dir, UnpackCommand.BinarySimDataFileName)).Should().BeFalse();
    }

    [Fact]
    public async Task Unpack_LargeSimData_WaitsForTheGate()
    {
        // A SimData above the threshold is converted only while this unpack holds the gate. The test holds the gate,
        // so the unpack cannot finish until the test releases it.
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch, new byte[UnpackCommand.LargeSimDataBytes + 1]);
        string dir = scratch.PathOf("out");

        Task<CliRun> run;
        await UnpackCommand.LargeSimDataGate.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            run = Task.Run(() => CliRunner.RunAsync("unpack", package, dir, "--use-s4s-filenames"),
                TestContext.Current.CancellationToken);
            await Task.Delay(500, TestContext.Current.CancellationToken);
            run.IsCompleted.Should().BeFalse("the conversion waits for the gate");
        }
        finally
        {
            UnpackCommand.LargeSimDataGate.Release();
        }

        var result = await run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        result.ExitCode.Should().Be(0, result.Err);
        Directory.GetFiles(Path.Combine(dir, "resources")).Should().ContainSingle()
            .Which.Should().EndWith(".SimData.data");
    }

    [Fact]
    public async Task Unpack_SmallSimData_DoesNotWaitForTheGate()
    {
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        await UnpackCommand.LargeSimDataGate.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            var run = await CliRunner.RunAsync("unpack", package, scratch.PathOf("out"), "--use-s4s-filenames")
                .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            run.ExitCode.Should().Be(0, run.Err);
        }
        finally
        {
            UnpackCommand.LargeSimDataGate.Release();
        }
    }

    [Fact]
    public async Task Replace_FailedSave_PrintsNoNote()
    {
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch, [.. SampleData, 0]);
        string xml = scratch.PathOf(XmlName);
        await File.WriteAllTextAsync(xml, Sample);

        var run = await CliRunner.RunAsync("replace", package, XmlName, xml, "--output", scratch.PathOf("missing", "new.package"));

        run.ExitCode.Should().NotBe(0);
        run.Err.Should().NotContain("note:");
    }

    [Fact]
    public async Task Extract_FailedWrite_LeavesNoFile()
    {
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        // The output is a folder: the write cannot put the file there.
        string output = scratch.PathOf("taken");
        Directory.CreateDirectory(output);

        var run = await CliRunner.RunAsync("extract", package, KeyText, output);

        run.ExitCode.Should().NotBe(0);
        Directory.GetFileSystemEntries(scratch.PathOf()).Should().BeEquivalentTo([package, output]);
        Directory.GetFileSystemEntries(output).Should().BeEmpty();
    }

    // ---- extract writes a <file> that the user names as the released tool does ----

    [Fact]
    public async Task Extract_ToDevStdout_WritesTheDataToStandardOutput()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no /dev/stdout");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        var (exitCode, output, err) = await ChildProcess.RunToolAsync(scratch.Root, "extract", package, KeyText, "/dev/stdout");

        exitCode.Should().Be(0, err);
        output.Should().StartWith("DATA").And.NotContain("Extracted ", "the line goes to stderr, so that a pipe gets the data only");
        err.Should().Contain("Extracted ");
    }

    [Fact]
    public async Task Extract_ToDevStdout_WritesTheDataToTheStandardOutputStream_AndTheLineToStderr()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "/dev/stdout is a path of Linux and macOS");
        using var scratch = new Scratch();

        // The data goes to the stream of the run, not to a new open of the path /dev/stdout (which would be the
        // standard output of the test host).
        var run = await CliRunner.RunAsync("extract", await SamplePackageAsync(scratch), KeyText, "/dev/stdout");

        run.ExitCode.Should().Be(0, run.Err);
        run.Data.Should().Equal(SampleData);
        run.Out.Should().BeEmpty();
        run.Err.Should().StartWith("Extracted ");
    }

    [Fact]
    public async Task Extract_ToDevStdout_AReaderThatClosesThePipe_IsAnError()
    {
        // 4 MiB do not fit in a pipe (64 KiB), so the write is still going when the reader ends after 4 bytes: the
        // write fails with EPIPE. 0.5.0 gave an error there; the console stream of .NET would give exit 0.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a pipe of sh");
        using var scratch = new Scratch();
        var data = new byte[4 << 20];
        new Random(5).NextBytes(data);
        string package = await TestPackages.CreateAsync(scratch.PathOf("big.package"), [new TestResource(SimDataKey, data, Compression: 0)]);
        string code = scratch.PathOf("code");

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "{ \"$0\" \"$1\" extract \"$2\" \"$3\" /dev/stdout; echo $? > \"$4\"; } | head -c 4 > /dev/null",
                ChildProcess.Host, ChildProcess.Tool, package, KeyText, code]);

        run.ExitCode.Should().Be(0, run.Err);
        (await File.ReadAllTextAsync(code, TestContext.Current.CancellationToken)).Trim().Should().Be("1");
        run.Err.Should().StartWith("error: ").And.NotContain("Extracted");
    }

    /// <summary>
    /// Starts the tool with a pipe as its standard output whose end is non-blocking (O_NONBLOCK), as a parent on libuv
    /// (Node.js) gives it, reads nothing for 1.5 s and then reads slowly to the end. Python 3 is on the Linux and macOS
    /// runners of CI; the test skips where it is not.
    /// </summary>
    private const string NonBlockingPipeReader = """
        import os, subprocess, sys, time
        r, w = os.pipe()
        os.set_blocking(w, False)
        child = subprocess.Popen(sys.argv[1:-1], stdout=w)
        os.close(w)
        time.sleep(1.5)
        parts = []
        while True:
            part = os.read(r, 65536)
            if not part:
                break
            parts.append(part)
            time.sleep(0.001)
        with open(sys.argv[-1], "wb") as out:
            out.write(b"".join(parts))
        sys.exit(child.wait())
        """;

    [Fact]
    public async Task Extract_ToDevStdout_ANonBlockingPipeWithASlowReader_GetsEveryByte()
    {
        // A write to a full non-blocking pipe fails with EAGAIN. A file stream of .NET threw there, and the tool gave
        // exit 1 with "The process cannot access the file because it is being used by another process" after 64 KiB.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "O_NONBLOCK on a pipe");
        string python = PythonOrSkip();
        using var scratch = new Scratch();
        var data = new byte[6 << 20];
        new Random(6).NextBytes(data);
        string package = await TestPackages.CreateAsync(scratch.PathOf("big.package"), [new TestResource(SimDataKey, data, Compression: 0)]);
        string received = scratch.PathOf("received.bin");

        var run = await ChildProcess.RunAsync(python,
            ["-c", NonBlockingPipeReader, ChildProcess.Host, ChildProcess.Tool, "extract", package, KeyText, "/dev/stdout", received]);

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().StartWith("Extracted ");
        (await File.ReadAllBytesAsync(received, TestContext.Current.CancellationToken)).AsSpan().SequenceEqual(data)
            .Should().BeTrue("every byte arrives, in order");
    }

    [Theory]
    [InlineData(">&-", false, "the standard output is closed")]
    [InlineData(">&-", true, "the standard output is closed")]
    [InlineData("<&- >&-", false, "the standard output is closed")]
    [InlineData("1</dev/null", false, "the standard output is not open for writing")]
    public async Task Extract_ToDevStdout_AClosedOrReadOnlyStandardOutput_SaysSo(string redirect, bool empty, string message)
    {
        // With ">&-" the runtime opens a pipe of its own under handle 1, so the tool must not trust the number: with
        // "<&- >&-" handle 1 was the write end of that pipe, and the tool wrote the resource into it and hung. A
        // resource of 0 bytes gave exit 0, and ">&-" gave "Access to the path is denied.".
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a redirect of sh");
        using var scratch = new Scratch();
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"),
            [new TestResource(new ResourceKey(0x03B33DDF, 0, 1), empty ? [] : new byte[1 << 20], Compression: 0)]);

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" extract \"$2\" 03B33DDF:00000000:0000000000000001 /dev/stdout " + redirect,
                ChildProcess.Host, ChildProcess.Tool, package]);

        run.ExitCode.Should().Be(1, run.Err);
        run.Err.Should().Be("error: " + message + Environment.NewLine);
    }

    [Theory]
    [InlineData(">&-")]
    [InlineData("<&- >&-")]
    [InlineData("1</dev/null")]
    public async Task Info_ToAClosedStandardOutput_IsOneErrorAndExit1(string redirect)
    {
        // With ">&-" the final flush of the output threw UnauthorizedAccessException, which no code caught: the
        // runtime aborted (SIGABRT, exit 134) and wrote a core dump.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a redirect of sh");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" info \"$2\" " + redirect, ChildProcess.Host, ChildProcess.Tool, package]);

        run.ExitCode.Should().Be(1, run.Err);
        string expected = redirect == "1</dev/null" ? "the standard output is not open for writing" : "the standard output is closed";
        run.Err.Should().Be("error: writing output: " + expected + Environment.NewLine);
    }

    /// <summary>The path of <c>python3</c> on PATH; the test skips when there is none.</summary>
    private static string PythonOrSkip()
    {
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = Path.Combine(folder, "python3");
            if (File.Exists(candidate))
                return candidate;
        }
        Assert.Skip("python3 is not on PATH");
        return "";
    }

    [Theory]
    [InlineData(">")]
    [InlineData(">>")]
    [InlineData("> FILE 2>&1")]
    [InlineData(">> FILE 2>&1")]
    public async Task Extract_ToDevStdout_WithARedirectOfTheShell_KeepsAllData(string redirect)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a redirect of sh");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        string outFile = scratch.PathOf("out.bin");
        byte[] earlier = Encoding.ASCII.GetBytes("earlier content\n");
        await File.WriteAllBytesAsync(outFile, earlier, TestContext.Current.CancellationToken);
        string shell = redirect.Contains("FILE", StringComparison.Ordinal)
            ? redirect.Replace("FILE", "\"$4\"", StringComparison.Ordinal)
            : redirect + " \"$4\"";

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" extract \"$2\" \"$3\" /dev/stdout " + shell, ChildProcess.Host, ChildProcess.Tool, package, KeyText, outFile]);

        run.ExitCode.Should().Be(0, run.Err);
        byte[] expected = redirect.StartsWith(">>", StringComparison.Ordinal) ? [.. earlier, .. SampleData] : SampleData;
        byte[] content = await File.ReadAllBytesAsync(outFile, TestContext.Current.CancellationToken);
        if (redirect.EndsWith("2>&1", StringComparison.Ordinal))
        {
            // The lines of stderr follow the data, in order, with nothing lost.
            content.Take(expected.Length).Should().Equal(expected);
            Encoding.UTF8.GetString(content.AsSpan(expected.Length)).Should().StartWith("Extracted ").And.EndWith("to /dev/stdout\n");
        }
        else
        {
            content.Should().Equal(expected);
            run.Err.Should().StartWith("Extracted ");
        }
    }

    [Theory]
    [InlineData("/dev/stdout")]
    [InlineData("/dev/fd/1")]
    [InlineData("/proc/self/fd/1")]
    [InlineData("link")]
    public async Task Extract_ToTheStandardOutput_RedirectedToAFile_GivesTheDataOnly(string output)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows() || !Directory.Exists("/proc/self/fd"), "a path of the standard output is a path of Linux");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        if (output == "link")
        {
            // A symbolic link of the user to the standard output.
            output = scratch.PathOf("to-stdout");
            File.CreateSymbolicLink(output, "/dev/stdout");
        }

        // The shell opens out.bin as the standard output: the data must not share it with the line "Extracted".
        string outFile = scratch.PathOf("out.bin");
        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" extract \"$2\" \"$3\" \"$4\" > \"$5\"", ChildProcess.Host, ChildProcess.Tool, package, KeyText, output, outFile]);

        run.ExitCode.Should().Be(0, run.Err);
        (await File.ReadAllBytesAsync(outFile, TestContext.Current.CancellationToken)).Should().Equal(SampleData);
        run.Err.Should().Contain("Extracted ");
    }

    [Fact]
    public async Task Extract_ToAnotherFile_WritesTheLineToStandardOutput()
    {
        using var scratch = new Scratch();
        var run = await CliRunner.RunAsync("extract", await SamplePackageAsync(scratch), KeyText, scratch.PathOf("x.bin"));

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().StartWith("Extracted ");
        run.Err.Should().BeEmpty();
    }

    [Fact]
    public async Task Extract_ToAFifo_GivesTheReaderTheData()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no FIFO in the file system");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        string fifo = scratch.PathOf("fifo");
        using (var mkfifo = Process.Start("mkfifo", [fifo]))
        {
            await mkfifo.WaitForExitAsync(TestContext.Current.CancellationToken);
            mkfifo.ExitCode.Should().Be(0);
        }

        // The reader is another program, as in a shell: a reader of .NET would lock the FIFO. The extract runs in a
        // process of its own too: if the reader dies before it opens the FIFO, the open of the writer waits for ever,
        // and only a process can be killed.
        using var cat = Process.Start(new ProcessStartInfo("cat", [fifo]) { RedirectStandardOutput = true, UseShellExecute = false })!;
        try
        {
            var read = new MemoryStream();
            var reader = cat.StandardOutput.BaseStream.CopyToAsync(read, TestContext.Current.CancellationToken);
            var run = await ChildProcess.RunToolAsync(scratch.Root, "extract", package, KeyText, fifo);

            run.ExitCode.Should().Be(0, run.Err);
            await reader.WaitAsync(ChildProcess.Limit, TestContext.Current.CancellationToken);
            read.ToArray().Should().Equal(SampleData);
        }
        finally
        {
            // A reader that never gets a writer would wait for ever.
            if (!cat.HasExited)
                cat.Kill(entireProcessTree: true);
        }

        new FileInfo(fifo).Length.Should().Be(0, "the FIFO stays a FIFO and is not replaced by a file with the data");
    }

    [Fact]
    public async Task Extract_ToASymbolicLink_WritesTheTarget_AndKeepsTheLink()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link needs a privilege on Windows");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        string target = scratch.PathOf("target.bin");
        await File.WriteAllTextAsync(target, "old", TestContext.Current.CancellationToken);
        string link = scratch.PathOf("link.bin");
        File.CreateSymbolicLink(link, target);

        var run = await CliRunner.RunAsync("extract", package, KeyText, link);

        run.ExitCode.Should().Be(0, run.Err);
        new FileInfo(link).LinkTarget.Should().Be(target);
        (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(SampleData);
    }

    [Fact]
    public async Task Extract_OverAnExistingFile_KeepsItsMode()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no Unix file mode");
            return;
        }

        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);
        string output = scratch.PathOf("out.bin");
        await File.WriteAllTextAsync(output, "old", TestContext.Current.CancellationToken);
        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
        File.SetUnixFileMode(output, mode);

        var run = await CliRunner.RunAsync("extract", package, KeyText, output);

        run.ExitCode.Should().Be(0, run.Err);
        File.GetUnixFileMode(output).Should().Be(mode);
        (await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken)).Should().Equal(SampleData);
    }

    [Fact]
    public async Task Extract_S4sNameOf255Bytes_IsWritten()
    {
        using var scratch = new Scratch();
        // A tuning name long enough that the S4S name is cut to the limit of 255 bytes.
        var key = new ResourceKey(0x6017E896, 0, 0x2027);
        string xml = $"<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<I c=\"Buff\" i=\"buff\" m=\"buffs.buff_tuning\" n=\"{new string('b', 400)}\" s=\"8231\"/>\n";
        string package = await TestPackages.CreateAsync(scratch.PathOf("in.package"), [new TestResource(key, Encoding.UTF8.GetBytes(xml))]);
        string outDir = scratch.PathOf("out");
        Directory.CreateDirectory(outDir);
        FileSystemTestSetups.LongNameOrSkip(outDir, new string('b', 255));

        var (exitCode, _, err) = await ChildProcess.RunToolAsync(outDir, "extract", package, "6017E896:00000000:0000000000002027", "--use-s4s-filenames");

        exitCode.Should().Be(0, err);
        string file = Directory.GetFiles(outDir).Should().ContainSingle().Subject;
        Encoding.UTF8.GetByteCount(Path.GetFileName(file)).Should().Be(S4sName.MaxFileNameBytes);
        (await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken)).Should().Be(xml);
    }

    [Fact]
    public async Task Unpack_EmptySimData_StaysEmpty_WithoutANote()
    {
        using var scratch = new Scratch();
        // A delta build of the game holds deletion records: SimData entries with no data.
        string package = await SamplePackageAsync(scratch, []);
        string dir = scratch.PathOf("out");
        var run = await CliRunner.RunAsync("unpack", package, dir, "--use-s4s-filenames");
        run.ExitCode.Should().Be(0, run.Err);

        string file = Directory.GetFiles(Path.Combine(dir, "resources")).Should().ContainSingle().Subject;
        Path.GetFileName(file).Should().Be("545AC67A!005FDD0C!000000000003518A.SimData.data");
        new FileInfo(file).Length.Should().Be(0);
        run.Err.Should().NotContain("note:");
    }

    [Fact]
    public async Task Pack_EditedXml_ChangesTheValue()
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch), "--use-s4s-filenames");
        string file = Path.Combine(dir, "resources", XmlName);
        string edited = (await File.ReadAllTextAsync(file)).Replace(">5<", ">7<", StringComparison.Ordinal);
        await File.WriteAllTextAsync(file, edited);

        string repacked = scratch.PathOf("repacked.package");
        var pack = await CliRunner.RunAsync("pack", dir, repacked);
        pack.ExitCode.Should().Be(0, pack.Err);
        pack.Out.Should().Contain("1 edited");

        var expected = SimDataXml.FromXml(Encoding.UTF8.GetBytes(edited));
        expected.Should().NotEqual(SampleData);
        (await ResourceOfAsync(scratch, repacked)).Should().Equal(expected);
    }

    [Fact]
    public async Task Pack_XmlFileReplacedByBinary_IsStoredAsItIs()
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch), "--use-s4s-filenames");
        byte[] binary = [.. SampleData, 0];
        await File.WriteAllBytesAsync(Path.Combine(dir, "resources", XmlName), binary);

        string repacked = scratch.PathOf("repacked.package");
        var pack = await CliRunner.RunAsync("pack", dir, repacked);
        pack.ExitCode.Should().Be(0, pack.Err);
        pack.Err.Should().NotContain("note:");
        (await ResourceOfAsync(scratch, repacked)).Should().Equal(binary);
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("")]
    [InlineData("SimData version=\"0x00000101\"")]
    public async Task Pack_ConvertedEntryWithNeitherXmlNorBinary_IsRefused_AndWritesNoPackage(string text)
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch), "--use-s4s-filenames");
        await File.WriteAllTextAsync(Path.Combine(dir, "resources", XmlName), text);

        string output = scratch.PathOf("new.package");
        var run = await CliRunner.RunAsync("pack", dir, output);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("resources/" + XmlName + ": ").And.Contain("SimData XML").And.Contain("DATA");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_BrokenXml_NamesFileAndLine_AndWritesNoPackage()
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch), "--use-s4s-filenames");
        string file = Path.Combine(dir, "resources", XmlName);
        var lines = (await File.ReadAllTextAsync(file)).Split('\n');
        int line = Array.FindIndex(lines, l => l.Contains(">5<", StringComparison.Ordinal)) + 1;
        await File.WriteAllTextAsync(file, string.Join('\n', lines).Replace(">5<", ">five<", StringComparison.Ordinal));

        string output = scratch.PathOf("new.package");
        var run = await CliRunner.RunAsync("pack", dir, output);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("resources/" + XmlName + ": ").And.Contain("line " + line.ToString(CultureInfo.InvariantCulture));
        File.Exists(output).Should().BeFalse();

        // An existing output stays as it was.
        await File.WriteAllBytesAsync(output, [1, 2, 3]);
        (await CliRunner.RunAsync("pack", dir, output, "--force")).ExitCode.Should().Be(1);
        (await File.ReadAllBytesAsync(output)).Should().Equal(1, 2, 3);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    public async Task Pack_S4sFileAdded_IsConverted(string encodingName)
    {
        using var scratch = new Scratch();
        string resources = scratch.PathOf("work", "resources");
        Directory.CreateDirectory(resources);
        var encoding = Encoding.GetEncoding(encodingName);
        string text = Sample.Replace("encoding=\"utf-8\"", $"encoding=\"{encodingName}\"", StringComparison.Ordinal);
        await File.WriteAllBytesAsync(Path.Combine(resources, XmlName), [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);

        string output = scratch.PathOf("out.package");
        var run = await CliRunner.RunAsync("pack", scratch.PathOf("work"), output);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("note: converted 1 SimData file(s) from XML");
        (await ResourceOfAsync(scratch, output)).Should().Equal(SampleData);
    }

    [Fact]
    public async Task Pack_ManifestVersion3_IsRefused()
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch), "--use-s4s-filenames");
        string manifestPath = Path.Combine(dir, "manifest.json");
        string json = await File.ReadAllTextAsync(manifestPath);
        json.Should().Contain("\"formatVersion\": 2");
        await File.WriteAllTextAsync(manifestPath, json.Replace("\"formatVersion\": 2", "\"formatVersion\": 3", StringComparison.Ordinal));

        string output = scratch.PathOf("out.package");
        var run = await CliRunner.RunAsync("pack", dir, output);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("formatVersion 3");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Pack_ManifestWithAnUnknownForm_IsRefused()
    {
        using var scratch = new Scratch();
        string dir = await UnpackAsync(scratch, await SamplePackageAsync(scratch), "--use-s4s-filenames");
        string manifestPath = Path.Combine(dir, "manifest.json");
        string json = await File.ReadAllTextAsync(manifestPath);
        await File.WriteAllTextAsync(manifestPath, json.Replace("\"simdata-xml\"", "\"yaml\"", StringComparison.Ordinal));

        string output = scratch.PathOf("out.package");
        var run = await CliRunner.RunAsync("pack", dir, output);
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain(XmlName).And.Contain("'yaml'");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Replace_Xml_IsConverted()
    {
        using var scratch = new Scratch();
        byte[] other = [.. SampleData, 0];
        string package = await SamplePackageAsync(scratch, other);
        string xml = scratch.PathOf(XmlName);
        await File.WriteAllTextAsync(xml, Sample);

        string output = scratch.PathOf("new.package");
        var run = await CliRunner.RunAsync("replace", package, XmlName, xml, "--output", output);
        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("note: converted");
        (await ResourceOfAsync(scratch, output)).Should().Equal(SampleData);

        // XML that does not convert leaves the package as it was.
        await File.WriteAllTextAsync(xml, Sample.Replace(">5<", ">five<", StringComparison.Ordinal));
        byte[] before = await File.ReadAllBytesAsync(package);
        var broken = await CliRunner.RunAsync("replace", package, XmlName, xml);
        broken.ExitCode.Should().Be(1);
        broken.Err.Should().Contain(xml + ": ");
        (await File.ReadAllBytesAsync(package)).Should().Equal(before);
    }

    [Fact]
    public async Task Extract_S4sName_WritesXml_AndExtractToAFile_WritesBinary()
    {
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);

        // The output goes to the working directory, which belongs to the process, and the tests run in parallel. So
        // this half runs the real program in its own process.
        string outDir = scratch.PathOf("out");
        Directory.CreateDirectory(outDir);
        var run = await ChildProcess.RunToolAsync(outDir, "extract", package, KeyText, "--use-s4s-filenames");
        run.ExitCode.Should().Be(0, run.Err);
        string file = Directory.GetFiles(outDir).Should().ContainSingle().Subject;
        Path.GetFileName(file).Should().Be(XmlName);
        (await File.ReadAllTextAsync(file)).Should().Be(Sample);

        (await ResourceOfAsync(scratch, package)).Should().Equal(SampleData);

        // A SimData that stays binary: the note gives the reason.
        string other = await TestPackages.CreateAsync(scratch.PathOf("other.package"), [new TestResource(SimDataKey, [.. SampleData, 0])]);
        string otherDir = scratch.PathOf("other");
        Directory.CreateDirectory(otherDir);
        var binary = await ChildProcess.RunToolAsync(otherDir, "extract", other, KeyText, "--use-s4s-filenames");
        binary.ExitCode.Should().Be(0, binary.Err);
        binary.Err.Should().Contain("note: the SimData keeps the data of the package (.SimData.data): the XML does not give back the same bytes");
        Path.GetFileName(Directory.GetFiles(otherDir).Should().ContainSingle().Subject).Should().EndWith(".SimData.data");
    }
}
