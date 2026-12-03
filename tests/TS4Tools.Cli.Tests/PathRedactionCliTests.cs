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
    public async Task Scan_TwoRootsWithTheSameFolderName_EachRootHasItsOwnName()
    {
        // GitHub issue 188: before, both roots showed as "Mods" in roots, in the package paths and in the messages.
        using var scratch = new Scratch();
        string a = scratch.PathOf("a", "Mods"), b = scratch.PathOf("b", "Mods");
        Directory.CreateDirectory(a);
        Directory.CreateDirectory(b);
        string lockedA = await TestPackages.CreateAsync(Path.Combine(a, "one.package"), [new(new ResourceKey(StblType, 0, 1), ValidStbl())]);
        string lockedB = await TestPackages.CreateAsync(Path.Combine(b, "two.package"), [new(new ResourceKey(StblType, 0, 2), ValidStbl())]);
        string json = scratch.PathOf("report.json");
        char sep = Path.DirectorySeparatorChar;

        CliRun run;
        await using (new FileStream(lockedA, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        await using (new FileStream(lockedB, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            run = await CliRunner.RunAsync("scan", a, b, "--json", json);

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        run.Out.Should().Contain($"  Mods/one.package: IOException: ").And.Contain($"'Mods{sep}one.package'");
        run.Out.Should().Contain($"  Mods#2/two.package: IOException: ").And.Contain($"'Mods#2{sep}two.package'");
        run.Out.Should().NotContain(scratch.PathOf("a")).And.NotContain(scratch.PathOf("b"));
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        doc.RootElement.GetProperty("roots").EnumerateArray().Select(r => r.GetString()).Should().Equal("Mods", "Mods#2");
        var failed = doc.RootElement.GetProperty("failedPackages").EnumerateArray()
            .Select(f => (f.GetProperty("package").GetString(), f.GetProperty("message").GetString())).ToList();
        failed.Should().HaveCount(2);
        failed[0].Item1.Should().Be("Mods#2/two.package");
        failed[0].Item2.Should().Contain($"'Mods#2{sep}two.package'").And.NotContain($"'Mods{sep}");
        failed[1].Item1.Should().Be("Mods/one.package");
        failed[1].Item2.Should().Contain($"'Mods{sep}one.package'");
    }

    [Fact]
    public async Task Scan_TwoPackageFilesWithTheSameName_EachRootHasItsOwnName()
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("a"));
        Directory.CreateDirectory(scratch.PathOf("b"));
        string lockedA = await TestPackages.CreateAsync(scratch.PathOf("a", "x.package"), [new(new ResourceKey(StblType, 0, 1), ValidStbl())]);
        string lockedB = await TestPackages.CreateAsync(scratch.PathOf("b", "x.package"), [new(new ResourceKey(StblType, 0, 2), ValidStbl())]);
        string json = scratch.PathOf("report.json");

        CliRun run;
        await using (new FileStream(lockedA, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        await using (new FileStream(lockedB, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            run = await CliRunner.RunAsync("scan", lockedA, lockedB, "--json", json);

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        run.Out.Should().NotContain(scratch.PathOf("a")).And.NotContain(scratch.PathOf("b"));
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        doc.RootElement.GetProperty("roots").EnumerateArray().Select(r => r.GetString()).Should().Equal("x.package", "x#2.package");
        var failed = doc.RootElement.GetProperty("failedPackages").EnumerateArray()
            .Select(f => (f.GetProperty("package").GetString(), f.GetProperty("message").GetString())).ToList();
        failed.Select(f => f.Item1).Should().BeEquivalentTo("x.package", "x#2.package");
        failed.Single(f => f.Item1 == "x.package").Item2.Should().Contain("'x.package'");
        failed.Single(f => f.Item1 == "x#2.package").Item2.Should().Contain("'x#2.package'");
    }

    [Fact]
    public async Task Scan_SameRootTwice_IsOneRoot()
    {
        using var scratch = new Scratch();
        var (profile, _) = FakeProfile(scratch);
        var (_, locked) = await ModsAsync(profile);
        string mods = Path.Combine(profile, "Mods");
        string json = scratch.PathOf("report.json");

        CliRun run;
        await using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            run = await CliRunner.RunAsync("scan", mods, mods + Path.DirectorySeparatorChar, "--json", json);

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        doc.RootElement.GetProperty("roots").EnumerateArray().Select(r => r.GetString()).Should().Equal("Mods");
        doc.RootElement.GetProperty("packagesScanned").GetInt32().Should().Be(2);
        // The same output as a scan of the root given once: no prefix on the package paths.
        doc.RootElement.GetProperty("failedPackages")[0].GetProperty("package").GetString().Should().Be("locked.package");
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
    [InlineData(@"D:\Games\Mods\", "Mods")]
    [InlineData(@"D:/Games/x.package", "x.package")]
    // A network share shows as its share name, not as the full \\server\share path.
    [InlineData(@"\\nas\mods", "mods")]
    [InlineData(@"\\nas\mods\", "mods")]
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
        var roots = Named(redactor, @"C:\Users\al\");
        ScanPaths.Prefix(redactor, roots[0].Name).Should().Be("%USERPROFILE%/");
        ScanPaths.RootDisplayName(redactor, @"C:\Users\al").Should().Be("%USERPROFILE%");
        var messages = ScanPaths.WithRoots(redactor, Named(redactor, @"C:\Users\al"));
        messages.Redact(@"Access to the path 'C:\Users\al\Mods\a.package' is denied.")
            .Should().Be(@"Access to the path '%USERPROFILE%\Mods\a.package' is denied.");
    }

    /// <summary>The roots in <paramref name="roots"/> (full paths separated by <c>|</c>), named as the scan names them.</summary>
    private static List<ScanRoot> Named(PathRedactor redactor, string roots) =>
        ScanPaths.NameRoots(redactor, roots.Split('|').Select(r => (r, r, redactor.Rules.IsRootOrEmpty(r) ? r : redactor.Rules.TrimSeparators(r))));

    // GitHub issue 188: roots with the same name get a suffix, in command-line order, so they can be told apart.
    [Theory]
    [InlineData("/a/Mods", "Mods")]
    [InlineData("/a/Mods|/b/Other", "Mods|Other")]
    [InlineData("/a/Mods|/b/Mods", "Mods|Mods#2")]
    [InlineData("/a/Mods|/b/Mods|/c/Mods", "Mods|Mods#2|Mods#3")]
    // A real root name is never changed: the generated name skips it.
    [InlineData("/a/Mods|/b/Mods|/c/Mods#2", "Mods|Mods#3|Mods#2")]
    [InlineData("/a/Mods#2|/b/Mods|/c/Mods", "Mods#2|Mods|Mods#3")]
    // Names that differ only in case get a suffix too (different folders under the Unix rules).
    [InlineData("/a/Mods|/a/mods", "Mods|mods#2")]
    // A package file keeps its extension at the end of the name (GitHub issue 193).
    [InlineData("/a/x.package|/b/x.package", "x.package|x#2.package")]
    [InlineData("/home/al|/a/Mods", "~|Mods")]
    [InlineData("/a|/a/Mods", "a|Mods")]
    [InlineData("/|/home", "/|home")]
    // The same root given more than once is one root, not a name clash.
    [InlineData("/a/Mods|/a/Mods", "Mods")]
    [InlineData("/a/Mods|/a/Mods/|/b/Mods", "Mods|Mods#2")]
    [InlineData("/home/al|/home/al/", "~")]
    public void NameRoots_Unix(string roots, string expected)
    {
        var named = Named(new PathRedactor("/home/al", null, PathRules.Unix), roots);
        string.Join("|", named.Select(r => r.Name)).Should().Be(expected);
    }

    [Theory]
    [InlineData(@"C:\a\Mods|D:\b\Mods", "Mods|Mods#2")]
    [InlineData(@"C:\a\Mods|D:\b\mods", "Mods|mods#2")]
    // Only the same path text (apart from separators at the end) is one root. Another spelling is another root, even
    // when the Windows rules ignore case: a folder can be case-sensitive.
    [InlineData(@"C:\a\Mods|C:\a\Mods\", "Mods")]
    [InlineData(@"C:\a\Mods|c:\A\mods\", "Mods|mods#2")]
    [InlineData(@"C:\Users\al|c:\users\AL\", "%USERPROFILE%|%USERPROFILE%#2")]
    [InlineData(@"C:\a\x.package|C:\b\X.PACKAGE", "x.package|X#2.PACKAGE")]
    public void NameRoots_Windows(string roots, string expected)
    {
        var named = Named(new PathRedactor(@"C:\Users\al", null, PathRules.Windows), roots);
        string.Join("|", named.Select(r => r.Name)).Should().Be(expected);
    }

    // The macOS rules ignore case, but a macOS volume can be case-sensitive: /v/Mods and /v/mods are then two folders.
    [Theory]
    [InlineData("/v/Mods|/v/mods", "Mods|mods#2")]
    [InlineData("/v/Mods|/v/Mods/", "Mods")]
    [InlineData("/v/Mods|/v/MODS/|/v/Mods", "Mods|MODS#2")]
    [InlineData("/Users/al|/users/AL/", "~|~#2")]
    public void NameRoots_MacOS(string roots, string expected)
    {
        var named = Named(new PathRedactor("/Users/al", null, PathRules.MacOS), roots);
        string.Join("|", named.Select(r => r.Name)).Should().Be(expected);
    }

    [Fact]
    public async Task ScanAsync_MacOSRules_FoldersThatDifferOnlyInCase_AreBothScanned()
    {
        // The macOS rules ignore case. Before, the second folder was taken for the first one and was not scanned.
        using var scratch = new Scratch();
        string upper = scratch.PathOf("Mods"), lower = scratch.PathOf("mods");
        Directory.CreateDirectory(upper);
        Directory.CreateDirectory(lower);
        await TestPackages.CreateAsync(Path.Combine(upper, "one.package"), [new(new ResourceKey(StblType, 0, 1), ValidStbl())]);
        // On a file system that folds case, "mods" is "Mods", and the folder now holds both packages.
        Assert.SkipWhen(File.Exists(Path.Combine(lower, "one.package")), "temp directory is on a case-insensitive file system");
        await TestPackages.CreateAsync(Path.Combine(lower, "two.package"), [new(new ResourceKey(StblType, 0, 2), ValidStbl())]);
        var redactor = new PathRedactor(scratch.PathOf("profile"), null, PathRules.MacOS);

        var report = await ScanEngine.ScanAsync([upper, lower], new ScanOptions(false, 1, null), ScanEngine.CreateRegistry(),
            redactor, null, CancellationToken.None);

        report.PackagesScanned.Should().Be(2);
        report.Roots.Should().Equal("Mods", "mods#2");
    }

    [Fact]
    public void NameRoots_KeepsTheFirstSpellingOfARoot()
    {
        var named = Named(new PathRedactor("/home/al", null, PathRules.Unix), "/a/Mods/|/a/Mods");
        named.Should().ContainSingle().Which.FullPath.Should().Be("/a/Mods/");
    }

    [Fact]
    public void WithRoots_TwoRootsWithTheSameName_EachMessageShowsItsOwnRoot()
    {
        var redactor = new PathRedactor("/home/al", null, PathRules.Unix);
        var messages = ScanPaths.WithRoots(redactor, Named(redactor, "/a/Mods|/b/Mods"));
        messages.Redact("'/a/Mods/x.package' and '/b/Mods/y.package'")
            .Should().Be("'Mods/x.package' and 'Mods#2/y.package'");
    }

    [Fact]
    public void WithRoots_FolderNamedLikeTheProfileToken_MessagesShowItsOwnName()
    {
        // GitHub issue 195: the profile root keeps "~" in any order, and the real folder "/tmp/~" gets "~#2".
        var redactor = new PathRedactor("/home/al", null, PathRules.Unix);
        var roots = Named(redactor, "/tmp/~|/home/al");
        roots.Select(r => r.Name).Should().Equal("~#2", "~");
        var messages = ScanPaths.WithRoots(redactor, roots);
        messages.Redact("'/home/al/Mods/a.package' and '/tmp/~/b.package'")
            .Should().Be("'~/Mods/a.package' and '~#2/b.package'");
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
