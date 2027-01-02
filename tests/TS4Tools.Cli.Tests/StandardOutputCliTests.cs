using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;
using static TS4Tools.Cli.Tests.SimDataXmlCliTests;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// <c>extract ... /dev/stdout</c> and the other commands with the standard output and the error output of the process:
/// a redirect of the shell, a pipe (also non-blocking), and a handle that is closed or open for reading only.
///
/// LEGACY ANALYSIS: no legacy equivalent. s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and has no standard
/// output. The expected behavior is that of release 0.5.0 where it worked, and an error line with exit 1 where it did not.
/// </summary>
public class StandardOutputCliTests
{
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
    public async Task Extract_ToALinkToStdout_WithALineEndInItsName_WritesTheLineToStderrAsOneLine()
    {
        // The "Extracted" line names the file. On stderr a name with a line end must not start a second line that
        // reads as an error of the tool, so the line follows the rule of the note lines there (CliContext.OneLine).
        Assert.SkipWhen(OperatingSystem.IsWindows(), "/dev/stdout is a path of Linux and macOS");
        using var scratch = new Scratch();
        string link = scratch.PathOf("out\nerror: forged\u001b[31m");
        File.CreateSymbolicLink(link, "/dev/stdout");

        var (exitCode, output, err) = await ChildProcess.RunToolAsync(scratch.Root, "extract", await SamplePackageAsync(scratch), KeyText, link);

        exitCode.Should().Be(0, ControlText.Shown(err));
        output.Should().StartWith("DATA");
        string[] lines = err.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Should().ContainSingle(ControlText.Shown(err));
        lines[0].Should().StartWith("Extracted ").And.EndWith("out\\nerror: forged\\u001B[31m");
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
        run.Err.Should().Be("error: writing output: " + expected + " (the output of the command is lost)" + Environment.NewLine);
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

    [Theory]
    [InlineData("<&- >&- 2>&-", 1)]
    [InlineData("2>&- 1</dev/null", 1)]
    [InlineData("2>&-", 0)]
    public async Task Info_WithAClosedErrorOutput_EndsWithTheExitCodeAndNoAbort(string redirect, int exitCode)
    {
        // A line to a closed stderr threw UnauthorizedAccessException (EBADF) in a catch clause, and the runtime
        // aborted (SIGABRT). With "2>&-" the runtime can also put a pipe of its own under handle 2.
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a redirect of sh");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" info \"$2\" " + redirect, ChildProcess.Host, ChildProcess.Tool, package]);

        run.ExitCode.Should().Be(exitCode);
        if (exitCode == 0)
            run.Out.Should().Contain("Resources:", "the normal output does not depend on stderr");
    }

    [Fact]
    public async Task Info_OfAMissingPackage_WithAClosedErrorOutput_IsExit1()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a redirect of sh");
        using var scratch = new Scratch();

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" info \"$2\" 2>&-", ChildProcess.Host, ChildProcess.Tool, scratch.PathOf("missing.package")]);

        run.ExitCode.Should().Be(1);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task AnErrorOutputThatFailsOnWrite_KeepsTheExitCode(bool missingPackage, int exitCode)
    {
        // A write to /dev/full fails with ENOSPC. The help text of a run with no arguments was written outside every
        // catch, so the runtime aborted. The exit code stays: 1 for the missing package, 2 (usage) for no arguments.
        Assert.SkipUnless(OperatingSystem.IsLinux(), "/dev/full is a device of Linux");
        using var scratch = new Scratch();
        string arguments = missingPackage ? "info \"$2\"" : "";

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" " + arguments + " 2>/dev/full", ChildProcess.Host, ChildProcess.Tool, scratch.PathOf("missing.package")]);

        run.ExitCode.Should().Be(exitCode);
    }

    [Fact]
    public async Task Info_WithAReadOnlyErrorOutput_GivesTheNormalOutput()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a redirect of sh");
        using var scratch = new Scratch();
        string package = await SamplePackageAsync(scratch);

        var run = await ChildProcess.RunAsync("sh",
            ["-c", "exec \"$0\" \"$1\" info \"$2\" 2</dev/null", ChildProcess.Host, ChildProcess.Tool, package]);

        run.ExitCode.Should().Be(0);
        run.Out.Should().Contain("Resources:");
    }
}
