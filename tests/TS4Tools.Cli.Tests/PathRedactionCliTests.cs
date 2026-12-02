using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// Testers paste the console output and the reports of the CLI into GitHub issues: the output must not show the
/// account name (GitHub issue 176). A fake profile folder below the scratch directory stands in for the user profile.
/// No legacy equivalent: s4pe has no CLI.
/// </summary>
public class PathRedactionCliTests
{
    private const string Marker = "MARKER_ACCOUNT";
    private const uint StblType = 0x220557DA;

    private static byte[] ValidStbl() =>
        ScanEngine.CreateRegistry().CreateNewResource(new ResourceKey(StblType, 0, 1)).Data.ToArray();

    private static (string Profile, PathRedactor Redactor) FakeProfile(Scratch scratch)
    {
        string profile = scratch.PathOf(Marker);
        Directory.CreateDirectory(profile);
        return (profile, new PathRedactor(profile, null, PathRules.Current));
    }

    /// <summary>A valid package below the fake profile, plus one that the test holds open so that the scan cannot open it.</summary>
    private static async Task<(string Ok, string Locked)> ModsAsync(string profile)
    {
        string mods = Path.Combine(profile, "Mods");
        Directory.CreateDirectory(mods);
        string ok = await TestPackages.CreateAsync(Path.Combine(mods, "ok.package"), [new(new ResourceKey(StblType, 0, 1), ValidStbl())]);
        string locked = await TestPackages.CreateAsync(Path.Combine(mods, "locked.package"), [new(new ResourceKey(StblType, 0, 2), ValidStbl())]);
        return (ok, locked);
    }

    private static async Task<(CliRun Run, string Json, string Markdown)> ScanLockedAsync(
        PathRedactor redactor, string locked, string root, string reportDir)
    {
        string json = Path.Combine(reportDir, "report.json");
        string md = Path.Combine(reportDir, "report.md");
        CliRun run;
        // FileShare.None makes the scan's open fail with a message that holds the full path (on Unix too, in-process).
        await using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            run = await CliRunner.RunAsync(redactor, "scan", root, "--json", json, "--markdown", md);
        return (run, await File.ReadAllTextAsync(json), await File.ReadAllTextAsync(md));
    }

    /// <summary>The profile token of this system: <c>~</c>, or <c>%USERPROFILE%</c> on Windows.</summary>
    private static string T => PathRules.Current.ProfileToken;

    private static void ShouldNotShowMarker(CliRun run, params string[] reports)
    {
        run.Out.Should().NotContain(Marker);
        run.Err.Should().NotContain(Marker);
        foreach (string report in reports) report.Should().NotContain(Marker);
    }

    [Fact]
    public async Task Scan_ModsFolderBelowTheProfile_HidesTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (_, locked) = await ModsAsync(profile);

        var (run, json, md) = await ScanLockedAsync(redactor, locked, Path.Combine(profile, "Mods"), Path.Combine(profile, "out"));

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        ShouldNotShowMarker(run, json, md);
        // The message held the path, and the path now starts with the root's display name.
        run.Out.Should().Contain("locked.package: IOException: ").And.Contain("'Mods/locked.package'".Replace('/', Path.DirectorySeparatorChar));
        run.Out.Should().Contain($"JSON report: {T}{Path.DirectorySeparatorChar}out{Path.DirectorySeparatorChar}report.json");
        run.Out.Should().Contain($"Markdown report: {T}{Path.DirectorySeparatorChar}out{Path.DirectorySeparatorChar}report.md");
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("roots")[0].GetString().Should().Be("Mods");
        doc.RootElement.GetProperty("failedPackages")[0].GetProperty("message").GetString()
            .Should().Contain("Mods" + Path.DirectorySeparatorChar + "locked.package");
    }

    [Fact]
    public async Task Scan_RootIsAnAncestorOfTheProfile_PackagePathsStartWithTilde()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (_, locked) = await ModsAsync(profile);

        var (run, json, md) = await ScanLockedAsync(redactor, locked, scratch.Root, scratch.PathOf("out"));

        ShouldNotShowMarker(run, json, md);
        run.Out.Should().Contain($"  {T}/Mods/locked.package: IOException: ");
        run.Out.Should().Contain($"'{T}{Path.DirectorySeparatorChar}Mods{Path.DirectorySeparatorChar}locked.package'");
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("failedPackages")[0].GetProperty("package").GetString().Should().Be($"{T}/Mods/locked.package");
        md.Should().Contain($"- `{T}/Mods/locked.package`: IOException: ");
    }

    [Fact]
    public async Task Scan_RootIsTheProfile_RootShowsAsTilde()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (_, locked) = await ModsAsync(profile);

        var (run, json, md) = await ScanLockedAsync(redactor, locked, profile, scratch.PathOf("out"));

        ShouldNotShowMarker(run, json, md);
        using var doc = JsonDocument.Parse(json);
        doc.RootElement.GetProperty("roots")[0].GetString().Should().Be(T);
        doc.RootElement.GetProperty("failedPackages")[0].GetProperty("package").GetString().Should().Be("Mods/locked.package");
        md.Should().Contain($"over: `{T}`.");
    }

    [Fact]
    public async Task Scan_TwoRootsBelowTheProfile_HideTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (ok, _) = await ModsAsync(profile);

        var run = await CliRunner.RunAsync(redactor, "scan", profile, ok, "--quiet", "--all");

        ShouldNotShowMarker(run);
        run.ExitCode.Should().Be(0, run.Out + run.Err);
    }

    [Fact]
    public async Task Scan_PathNotFound_HidesTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);

        var run = await CliRunner.RunAsync(redactor, "scan", Path.Combine(profile, "nope"), "--quiet");

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"error: path not found: {T}{Path.DirectorySeparatorChar}nope");
        ShouldNotShowMarker(run);
    }

    [Fact]
    public async Task Info_MissingFile_ErrorLineHidesTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);

        var run = await CliRunner.RunAsync(redactor, "info", Path.Combine(profile, "missing.package"));

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"{T}{Path.DirectorySeparatorChar}missing.package");
        ShouldNotShowMarker(run);
    }

    [Fact]
    public async Task Info_LockedFile_ExceptionMessageHidesTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (_, locked) = await ModsAsync(profile);

        CliRun run;
        await using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            run = await CliRunner.RunAsync(redactor, "info", locked);

        run.ExitCode.Should().Be(1);
        run.Err.Should().StartWith("error: ").And.Contain($"'{T}{Path.DirectorySeparatorChar}Mods{Path.DirectorySeparatorChar}locked.package'");
        ShouldNotShowMarker(run);
    }

    [Fact]
    public async Task Info_InvalidPackage_CliExceptionHidesTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        string bad = Path.Combine(profile, "bad.package");
        await File.WriteAllTextAsync(bad, "not a package");

        var run = await CliRunner.RunAsync(redactor, "info", bad);

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"{T}{Path.DirectorySeparatorChar}bad.package: not a valid package: ");
        ShouldNotShowMarker(run);
    }

    [Fact]
    public async Task UsageError_EchoedArgumentHidesTheAccountName()
    {
        // A path given where the key goes: the usage error repeats the argument.
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (ok, _) = await ModsAsync(profile);
        string notAKey = Path.Combine(profile, "stbl.bin");

        var run = await CliRunner.RunAsync(redactor, "extract", ok, notAKey, Path.Combine(profile, "out.bin"));

        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().Contain($"error: invalid resource key '{T}{Path.DirectorySeparatorChar}stbl.bin'");
        ShouldNotShowMarker(run);
    }

    [Fact]
    public async Task UnknownCommand_PathAsCommandName_HidesTheAccountName()
    {
        // A package dragged onto ts4tools.exe, or a path typed without a command: the path is the command name.
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);

        var run = await CliRunner.RunAsync(redactor, Path.Combine(profile, "a.package"));

        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().Contain($"error: unknown command '{T}{Path.DirectorySeparatorChar}a.package'");
        ShouldNotShowMarker(run);
    }

    [Fact]
    public async Task UnknownCommand_HelpWithPath_HidesTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);

        var run = await CliRunner.RunAsync(redactor, "help", Path.Combine(profile, "a.package"));

        run.ExitCode.Should().Be(ExitCodes.Usage, run.Err);
        run.Err.Should().Contain($"error: unknown command '{T}{Path.DirectorySeparatorChar}a.package'");
        ShouldNotShowMarker(run);
    }

    [Fact]
    public async Task UnexpectedException_ErrorLineHidesTheAccountName()
    {
        // An exception of a type that CliApp does not expect (here from the output writer) goes to the last catch.
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (ok, _) = await ModsAsync(profile);
        string outFile = Path.Combine(profile, "out.txt");
        using var stdout = new ThrowingWriter(new InvalidOperationException($"cannot write to '{outFile}'"));
        using var stderr = new StringWriter();

        int code = await CliApp.RunAsync(["info", ok], stdout, stderr, redactor);

        code.Should().Be(ExitCodes.Failure);
        stderr.ToString().Should().Contain(
            $"error: InvalidOperationException: cannot write to '{T}{Path.DirectorySeparatorChar}out.txt'");
        stderr.ToString().Should().NotContain(Marker);
    }

    /// <summary>A writer that throws <paramref name="error"/> on every write.</summary>
    private sealed class ThrowingWriter(Exception error) : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value) => throw error;

        public override void Write(string? value) => throw error;

        public override void WriteLine(string? value) => throw error;

        public override Task WriteAsync(string? value) => throw error;

        public override Task WriteLineAsync(string? value) => throw error;
    }

    [Fact]
    public async Task Unpack_WarningLinesHideTheAccountName()
    {
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        string package = await RepairedReadCliTests.CreateAsync(scratch);
        string outDir = Path.Combine(profile, "work");

        var run = await CliRunner.RunAsync(redactor, "unpack", package, outDir);

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain($"warning: {T}{Path.DirectorySeparatorChar}work{Path.DirectorySeparatorChar}repaired-reads.txt lists");
        run.Err.Should().NotContain(Marker);
        // The normal output keeps the path: scripts read it.
        run.Out.Should().Contain(outDir);
    }

    [Fact]
    public async Task Extract_NormalOutputIsNotRedacted()
    {
        // Scripts read the normal output of the other commands: only error and warning lines change.
        using var scratch = new Scratch();
        var (profile, redactor) = FakeProfile(scratch);
        var (ok, _) = await ModsAsync(profile);
        string file = Path.Combine(profile, "stbl.bin");

        var run = await CliRunner.RunAsync(redactor, "extract", ok, "220557DA:00000000:0000000000000001", file);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Contain("to " + file);
    }

    [Fact]
    public void Describe_RedactsBeforeTruncating()
    {
        string profile = "/home/" + Marker + "_WITH_A_LONG_NAME";
        var redactor = new PathRedactor(profile, null, PathRules.Unix);
        // The profile path crosses character 200: cut first, it would no longer match.
        var ex = new IOException(new string('x', 180) + " '" + profile + "/Mods/a.package' is locked");

        string described = ScanEngine.Describe(ex, redactor);

        described.Should().NotContain(Marker).And.Contain(" '~/Mods/a.package' ").And.EndWith("...");
    }

    [Fact]
    public void Describe_StillTruncatesLongMessages()
    {
        var ex = new IOException(new string('x', 300));
        ScanEngine.Describe(ex, PathRedactor.None).Should().Be("IOException: " + new string('x', 200) + "...");
    }

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/home/al", "~")]
    [InlineData("/home/al/", "~")]
    [InlineData("/home/al/Mods", "Mods")]
    [InlineData("/home", "home")]
    [InlineData("/data/x.package", "x.package")]
    public void RootDisplayName_Unix(string root, string expected) =>
        ScanPaths.RootDisplayName(new PathRedactor("/home/al", null, PathRules.Unix), root).Should().Be(expected);

    [Theory]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"c:\users\AL", "%USERPROFILE%")]
    [InlineData(@"D:\Docs\al", "{Documents}")]
    public void RootDisplayName_Windows(string root, string expected) =>
        ScanPaths.RootDisplayName(new PathRedactor(@"C:\Users\al", @"D:\Docs\al", PathRules.Windows), root).Should().Be(expected);

    [Theory]
    [InlineData("/", "/home/al/Mods/a.package", "", "~/Mods/a.package")]
    [InlineData("/", "/srv/a.package", "", "srv/a.package")]
    [InlineData("/home", "/home/al/Mods/a.package", "home/", "~/Mods/a.package")]
    [InlineData("/home", "/home/bob/a.package", "home/", "home/bob/a.package")]
    [InlineData("/home/al", "/home/al/Mods/a.package", "", "Mods/a.package")]
    [InlineData("/home/al", "/home/al/Mods/a.package", "~/", "~/Mods/a.package")]
    public void PackageDisplayPath_Unix(string root, string file, string prefix, string expected) =>
        ScanPaths.PackageDisplayPath(new PathRedactor("/home/al", null, PathRules.Unix), root, file, prefix).Should().Be(expected);

    [Theory]
    [InlineData(@"C:\Users", @"C:\Users\al\Mods\a.package", "Users/", "%USERPROFILE%/Mods/a.package")]
    [InlineData(@"C:\", @"c:\users\AL\Mods\a.package", "", "%USERPROFILE%/Mods/a.package")]
    [InlineData(@"C:\Users", @"C:\Users\bob\a.package", "", "bob/a.package")]
    public void PackageDisplayPath_Windows_RootAboveTheProfile(string root, string file, string prefix, string expected) =>
        ScanPaths.PackageDisplayPath(new PathRedactor(@"C:\Users\al", null, PathRules.Windows), root, file, prefix).Should().Be(expected);

    [Fact]
    public void RootsAndMessages_Windows_ProfileRootShowsAsUserProfileVariable()
    {
        var redactor = new PathRedactor(@"C:\Users\al", null, PathRules.Windows);
        ScanPaths.Prefix(redactor, @"C:\Users\al\").Should().Be("%USERPROFILE%/");
        ScanPaths.RootDisplayName(redactor, @"C:\Users\al").Should().Be("%USERPROFILE%");
        var messages = ScanPaths.WithRoots(redactor, [@"C:\Users\al"]);
        messages.Redact(@"Access to the path 'C:\Users\al\Mods\a.package' is denied.")
            .Should().Be(@"Access to the path '%USERPROFILE%\Mods\a.package' is denied.");
    }

    [Fact]
    public void PackageDisplayPath_Windows_RootAncestorOfRedirectedDocuments() =>
        ScanPaths.PackageDisplayPath(new PathRedactor(@"C:\Users\al", @"D:\Docs\al", PathRules.Windows),
                @"D:\", @"D:\Docs\al\Electronic Arts\Mods\a.package", "")
            .Should().Be("{Documents}/Electronic Arts/Mods/a.package");

    [Fact]
    public async Task Markdown_MessageWithTwoTildePaths_IsNotStrikethrough()
    {
        using var scratch = new Scratch();
        var report = new ScanReport();
        report.Roots.Add("~");
        report.FailedPackages.Add(new ScanPackageFailure("~/a.package", "IOException: '~/a.package' and '~/b.package'"));
        report.FailedPackages.Add(new ScanPackageFailure("c.package", "InvalidDataException: bad | header"));
        string md = scratch.PathOf("r.md");

        await ScanOutput.WriteMarkdownAsync(report, md, CancellationToken.None);

        string text = await File.ReadAllTextAsync(md);
        text.Should().Contain(@"- `~/a.package`: IOException: '\~/a.package' and '\~/b.package'");
        // Text without a tilde is written as before.
        text.Should().Contain(@"- `c.package`: InvalidDataException: bad \| header");
    }

    [Fact]
    public async Task Markdown_WindowsProfileToken_IsWrittenAsItIs()
    {
        using var scratch = new Scratch();
        var report = new ScanReport();
        report.Roots.Add("%USERPROFILE%");
        report.FailedPackages.Add(new ScanPackageFailure("%USERPROFILE%/a.package",
            @"IOException: '%USERPROFILE%\a.package' and '%USERPROFILE%\b.package'"));
        string md = scratch.PathOf("r.md");

        await ScanOutput.WriteMarkdownAsync(report, md, CancellationToken.None);

        string text = await File.ReadAllTextAsync(md);
        text.Should().Contain(@"- `%USERPROFILE%/a.package`: IOException: '%USERPROFILE%\a.package' and '%USERPROFILE%\b.package'");
    }
}
