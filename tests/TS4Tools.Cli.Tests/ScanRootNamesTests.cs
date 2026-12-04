using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The names of the scan roots: a token stays with its hidden folder (GitHub issue 195), and the report says what each
/// root name stands for (GitHub issue 193). No legacy equivalent: s4pe has no scan command.
/// </summary>
public class ScanRootNamesTests
{
    private static readonly PathRedactor Unix = new("/home/al", null, PathRules.Unix);
    private static readonly PathRedactor Windows = new(@"C:\Users\al", @"D:\Docs\al", PathRules.Windows);

    /// <summary>Every fake path is a folder, so <c>ScanEngine.DroppedRoots</c> does not read the disk.</summary>
    private static ScanRootKind Folder(string fullPath) => ScanRootKind.Folder;

    private static string Names(PathRedactor redactor, string roots) =>
        string.Join("|", ScanRoots.Named(redactor, roots).Select(r => r.Name));

    [Theory]
    // The three examples of GitHub issue 195 (profile /home/al).
    [InlineData("/home|/tmp/~", "home|~#2")]
    [InlineData("/tmp/~|/home/al", "~#2|~")]
    [InlineData("/home|/tmp/~|/home/al", "home|~#2|~")]
    // A message can still show the profile as "~", so a folder named "~" gets a number when it is the only root.
    [InlineData("/tmp/~", "~#2")]
    [InlineData("/tmp/~|/srv/~", "~#2|~#3")]
    [InlineData("/tmp/~|/srv/~#2", "~#3|~#2")]
    [InlineData("/home/al|/tmp/~|/home/al/", "~|~#2")]
    // Not a token under the Unix rules.
    [InlineData("/tmp/%USERPROFILE%", "%USERPROFILE%")]
    public void NameRoots_Unix_TokenStaysWithItsHiddenFolder(string roots, string expected) =>
        Names(Unix, roots).Should().Be(expected);

    [Theory]
    [InlineData(@"D:\x\%USERPROFILE%|C:\Users\al", "%USERPROFILE%#2|%USERPROFILE%")]
    [InlineData(@"D:\x\%userprofile%", "%userprofile%#2")]
    [InlineData(@"E:\{Documents}|D:\Docs\al", "{Documents}#2|{Documents}")]
    [InlineData(@"D:\Docs\al|E:\{documents}", "{Documents}|{documents}#2")]
    [InlineData(@"C:\a\x.package|C:\b\x.package|C:\c\x#2.package", "x.package|x#3.package|x#2.package")]
    public void NameRoots_Windows_TokenStaysWithItsHiddenFolder(string roots, string expected) =>
        Names(Windows, roots).Should().Be(expected);

    [Theory]
    [InlineData("/a/x.package|/b/x.package|/c/x.package", "x.package|x#2.package|x#3.package")]
    [InlineData("/a/x.PACKAGE|/b/X.package", "x.PACKAGE|X#2.package")]
    // A generated name never takes a real name, also one with the extension at the end.
    [InlineData("/a/x.package|/b/x.package|/c/x#2.package", "x.package|x#3.package|x#2.package")]
    // Only the .package extension moves the number.
    [InlineData("/a/Mods.old|/b/Mods.old", "Mods.old|Mods.old#2")]
    [InlineData("/a/.package|/b/.package", ".package|.package#2")]
    public void NameRoots_PackageFileKeepsItsExtension(string roots, string expected) =>
        Names(Unix, roots).Should().Be(expected);

    [Theory]
    [InlineData("/a/Mods|/b/Mods", "False|True")]
    [InlineData("/a/Mods|/b/Other", "False|False")]
    [InlineData("/tmp/~|/home/al", "True|False")]
    [InlineData("/home/al|/home/al/", "False")]
    public void NameRoots_GeneratedName(string roots, string expected) =>
        string.Join("|", ScanRoots.Named(Unix, roots).Select(r => r.GeneratedName)).Should().Be(expected);

    [Fact]
    public void NameRoots_SameIdentity_KeepsTheFirstSpellingWithBothArguments()
    {
        // NameRoots takes the identity as input, so a later file-system check (GitHub issue 194) can join spellings.
        var named = ScanPaths.NameRoots(Unix, [("a/Mods", "/x/a/Mods", "id1"), ("/c", "/c", "id2"), ("b/mods", "/y/b/mods", "id1")], []);

        named.Should().HaveCount(2);
        named[0].Given.Should().Be("a/Mods");
        named[0].FullPath.Should().Be("/x/a/Mods");
        named[0].Name.Should().Be("Mods");
        named[0].GivenPosition.Should().Be(1);
        named[0].PathArguments.Should().Equal(1, 3);
        named[1].Name.Should().Be("c");
        named[1].PathArguments.Should().Equal(2);
        ScanEngine.DroppedRoots(named, Folder).Should().Equal(new ScanDroppedRoot(3, 1, "Mods", false));
    }

    [Fact]
    public void NameRoots_ProfileGivenAfterAnotherSpelling_KeepsTheProfileSpellingAndTheToken()
    {
        // GitHub issue 195: a link to the profile comes first, and the root still takes "~", not the name of the link.
        var named = ScanPaths.NameRoots(Unix, [("/tmp/home-link", "/tmp/home-link", "id"), ("/home/al", "/home/al", "id")], []);

        var root = named.Should().ContainSingle().Subject;
        root.Name.Should().Be("~");
        root.GeneratedName.Should().BeFalse();
        root.Given.Should().Be("/home/al");
        root.GivenPosition.Should().Be(2);
        root.PathArguments.Should().Equal(1, 2);
        ScanEngine.DroppedRoots(named, Folder).Should().Equal(new ScanDroppedRoot(1, 2, "~", false));
    }

    [Fact]
    public void NameRoots_ProfileGivenBeforeAnotherSpelling_KeepsTheProfileSpellingAndTheToken()
    {
        var named = ScanPaths.NameRoots(Unix, [("/home/al", "/home/al", "id"), ("/tmp/home-link", "/tmp/home-link", "id")], []);

        var root = named.Should().ContainSingle().Subject;
        root.Name.Should().Be("~");
        root.Given.Should().Be("/home/al");
        root.GivenPosition.Should().Be(1);
        root.PathArguments.Should().Equal(1, 2);
        ScanEngine.DroppedRoots(named, Folder).Should().Equal(new ScanDroppedRoot(2, 1, "~", false));
    }

    [Fact]
    public void NameRoots_ProfileUnderTwoSpellingsAfterAFolderNamedTilde_TokenStaysWithTheProfile()
    {
        // The account name "al" never becomes a root name, and the real folder "~" gets a number.
        var named = ScanPaths.NameRoots(Unix,
            [("/tmp/~", "/tmp/~", "id1"), ("/var/home/al", "/var/home/al", "id2"), ("/home/al", "/home/al", "id2")], []);

        named.Select(r => r.Name).Should().Equal("~#2", "~");
        named[1].GivenPosition.Should().Be(3);
        named[1].PathArguments.Should().Equal(2, 3);
    }

    [Theory]
    // A link to /home comes first or second: the root keeps /home, so the package paths start with "~", not "al".
    [InlineData("/tmp/alias", "/home", 2, 1)]
    [InlineData("/home", "/tmp/alias", 1, 2)]
    public void NameRoots_SpellingAboveTheProfile_IsKeptOverALink(string first, string second, int kept, int dropped)
    {
        var named = ScanPaths.NameRoots(Unix, [(first, first, "id"), (second, second, "id")], []);

        var root = named.Should().ContainSingle().Subject;
        root.Given.Should().Be("/home");
        root.FullPath.Should().Be("/home");
        root.Name.Should().Be("home");
        root.GeneratedName.Should().BeFalse();
        root.GivenPosition.Should().Be(kept);
        root.PathArguments.Should().Equal(1, 2);
        ScanEngine.DroppedRoots(named, Folder).Should().Equal(new ScanDroppedRoot(dropped, kept, "home", false));
        ScanPaths.PackageDisplayPath(Unix, root.FullPath, "/home/al/Mods/a.package", string.Empty)
            .Should().Be("~/Mods/a.package");
    }

    [Fact]
    public void NameRoots_Windows_SpellingAboveTheProfile_IsKeptOverALink()
    {
        var named = ScanPaths.NameRoots(Windows, [(@"D:\link", @"D:\link", "id"), (@"C:\Users", @"C:\Users", "id")], []);

        var root = named.Should().ContainSingle().Subject;
        root.Given.Should().Be(@"C:\Users");
        root.Name.Should().Be("Users");
        root.GivenPosition.Should().Be(2);
        root.PathArguments.Should().Equal(1, 2);
        ScanPaths.PackageDisplayPath(Windows, root.FullPath, @"C:\Users\al\Mods\a.package", string.Empty)
            .Should().Be("%USERPROFILE%/Mods/a.package");
    }

    [Fact]
    public void NameRoots_HiddenFolderComesBeforeASpellingAboveAHiddenFolder()
    {
        // One identity cannot hold both in practice, but the test fixes the order of the rules.
        var named = ScanPaths.NameRoots(Unix, [("/home", "/home", "id"), ("/home/al", "/home/al", "id")], []);

        var root = named.Should().ContainSingle().Subject;
        root.Name.Should().Be("~");
        root.GivenPosition.Should().Be(2);
    }

    [Fact]
    public void NameRoots_IdentityIsAHiddenFolder_TakesTheToken()
    {
        // A link /tmp/p to the profile: no spelling is the profile by its text, but its identity is.
        var named = ScanPaths.NameRoots(Unix, [("/tmp/x", "/tmp/x", "/srv/x"), ("/tmp/p", "/tmp/p", "/home/al")],
            [new HiddenFolder("/home/al", "~")]);

        named.Select(r => r.Name).Should().Equal("x", "~");
        named[1].GeneratedName.Should().BeFalse();
        named[1].FullPath.Should().Be("/tmp/p");
    }

    [Fact]
    public void NameRoots_Windows_IdentityIsAHiddenFolder_TakesTheTokenOverAFolderNamedLikeIt()
    {
        var named = ScanPaths.NameRoots(Windows,
            [(@"E:\%USERPROFILE%", @"E:\%USERPROFILE%", @"E:\%USERPROFILE%"), (@"D:\p", @"D:\p", @"C:\USERS\AL")],
            [new HiddenFolder(@"C:\Users\al", "%USERPROFILE%")]);

        named.Select(r => r.Name).Should().Equal("%USERPROFILE%#2", "%USERPROFILE%");
    }

    [Theory]
    // Below or above the hidden folder by identity: the root keeps its own name.
    [InlineData("/home/al/Mods")]
    [InlineData("/home")]
    public void NameRoots_IdentityIsNotTheHiddenFolder_KeepsItsOwnName(string identity) =>
        ScanPaths.NameRoots(Unix, [("/tmp/p", "/tmp/p", identity)], [new HiddenFolder("/home/al", "~")])
            .Single().Name.Should().Be("p");

    [Fact]
    public void ScanRootAndDetail_PathArguments_IsACopy()
    {
        var positions = new List<int> { 1, 2 };
        var root = new ScanRoot("a", 1, "/a", "id", "a", false, positions);
        var detail = new ScanRootDetail("a", positions, false);
        positions.Add(3);

        root.PathArguments.Should().Equal(1, 2);
        detail.PathArguments.Should().Equal(1, 2);
    }

    [Fact]
    public void NameRoots_SamePathTextButOtherIdentities_AreTwoRoots() =>
        ScanPaths.NameRoots(Unix, [("/a/Mods", "/a/Mods", "id1"), ("/a/Mods", "/a/Mods", "id2")], [])
            .Select(r => r.Name).Should().Equal("Mods", "Mods#2");

    /// <summary>
    /// For each package, given to the deepest root that holds it: the package path and the message start with the same
    /// name, and each name stands for one folder only. These cases test <see cref="ScanPaths.WithRoots"/> and
    /// <see cref="ScanPaths.PackageDisplayPath"/> under the path rules of other systems. The helper picks the root
    /// itself. <see cref="ScanNestedRootsTests"/> tests how <see cref="ScanEngine.FindPackages"/> picks it.
    /// </summary>
    private static void PathsAndMessagesAgree(PathRedactor redactor, string roots, char separator, params string[] files)
    {
        var set = ScanRoots.Set(redactor, roots);
        var named = set.Roots;
        var rules = redactor.Rules;
        // Each name stands for one folder: a root name for its root, a token for its hidden folder.
        var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in named) folders.Add(r.Name, rules.TrimSeparators(r.FullPath));
        foreach (var hidden in redactor.Replacements)
        {
            if (folders.TryGetValue(hidden.Replacement, out string? folder))
                rules.PathEquals(folder, hidden.Path).Should().BeTrue($"{hidden.Replacement} stands for {folder} and {hidden.Path}");
            else
                folders.Add(hidden.Replacement, hidden.Path);
        }

        var messages = ScanPaths.WithRoots(set);
        foreach (string file in files)
        {
            // The identities of these roots are their path text, so the longest one is the deepest root.
            var holders = named.Where(r => rules.TryGetRelativePath(file, r.FullPath, out _)).ToList();
            holders.Should().NotBeEmpty($"a root must hold {file}");
            var root = holders.MaxBy(r => r.Identity.Length)!;
            string prefix = named.Count > 1 ? ScanPaths.Prefix(redactor, root.Name) : string.Empty;
            string display = ScanPaths.PackageDisplayPath(redactor, root.FullPath, file, prefix);
            string message = messages.Redact(file);

            string first = display[..display.IndexOf('/', StringComparison.Ordinal)];
            message.Should().StartWith(first + separator, $"the package path is {display}");
            string rest = display[(first.Length + 1)..].Replace('/', separator);
            (folders[first] + separator + rest).Should().Be(file, $"{first} stands for {folders[first]}");
        }
    }

    [Theory]
    [InlineData("/home|/tmp/~")]
    [InlineData("/tmp/~|/home/al")]
    [InlineData("/home|/tmp/~|/home/al")]
    public void PackageDisplayPathAndWithRoots_Unix_IssueExamples_ShowTheSameRootName(string roots) =>
        PathsAndMessagesAgree(Unix, roots, '/', "/home/al/Mods/a.package", "/tmp/~/Mods/b.package");

    [Theory]
    [InlineData(@"C:\Users|D:\x\%USERPROFILE%")]
    [InlineData(@"D:\x\%USERPROFILE%|C:\Users\al")]
    [InlineData(@"C:\Users|D:\x\%USERPROFILE%|C:\Users\al")]
    public void PackageDisplayPathAndWithRoots_Windows_ProfileToken_ShowTheSameRootName(string roots) =>
        PathsAndMessagesAgree(Windows, roots, '\\', @"C:\Users\al\Mods\a.package", @"D:\x\%USERPROFILE%\Mods\b.package");

    [Theory]
    [InlineData(@"D:\|E:\{Documents}")]
    [InlineData(@"E:\{Documents}|D:\Docs\al")]
    [InlineData(@"D:\|E:\{Documents}|D:\Docs\al")]
    public void PackageDisplayPathAndWithRoots_Windows_DocumentsToken_ShowTheSameRootName(string roots) =>
        PathsAndMessagesAgree(Windows, roots, '\\', @"D:\Docs\al\Mods\a.package", @"E:\{Documents}\Mods\b.package");

    [Theory]
    // GitHub issue 206: one root below another root, in both orders.
    [InlineData("/a|/a/Mods", "/a/Mods/x.package")]
    [InlineData("/a/Mods|/a", "/a/Mods/x.package")]
    [InlineData("/home|/home/al/Mods", "/home/al/Mods/x.package")]
    [InlineData("/home/al/Mods|/home", "/home/al/Mods/x.package")]
    [InlineData("/home|/home/al|/home/al/Mods", "/home/al/Mods/x.package")]
    public void PackageDisplayPathAndWithRoots_Unix_NestedRoots_ShowTheSameRootName(string roots, string file) =>
        PathsAndMessagesAgree(Unix, roots, '/', file);

    [Theory]
    [InlineData(@"C:\Users|C:\Users\al\Mods", @"C:\Users\al\Mods\x.package")]
    [InlineData(@"C:\Users\al\Mods|C:\Users", @"C:\Users\al\Mods\x.package")]
    [InlineData(@"D:\|D:\Docs\al\Mods", @"D:\Docs\al\Mods\x.package")]
    public void PackageDisplayPathAndWithRoots_Windows_NestedRoots_ShowTheSameRootName(string roots, string file) =>
        PathsAndMessagesAgree(Windows, roots, '\\', file);

    [Fact]
    public void PackageDisplayPathAndWithRoots_IssueExampleThree_ExactText()
    {
        var set = ScanRoots.Set(Unix, "/home|/tmp/~|/home/al");
        var named = set.Roots;
        var messages = ScanPaths.WithRoots(set);

        ScanPaths.PackageDisplayPath(Unix, "/home", "/home/al/Mods/a.package", ScanPaths.Prefix(Unix, named[0].Name))
            .Should().Be("~/Mods/a.package");
        messages.Redact("'/home/al/Mods/a.package'").Should().Be("'~/Mods/a.package'");
        ScanPaths.PackageDisplayPath(Unix, "/tmp/~", "/tmp/~/Mods/b.package", ScanPaths.Prefix(Unix, named[1].Name))
            .Should().Be("~#2/Mods/b.package");
        messages.Redact("'/tmp/~/Mods/b.package'").Should().Be("'~#2/Mods/b.package'");
    }

    [Fact]
    public async Task Markdown_NoGeneratedName_IsTheSameAsBefore()
    {
        using var scratch = new Scratch();
        var report = new ScanReport();
        report.RootDetails.AddRange([new ScanRootDetail("Mods", [1], false), new ScanRootDetail("Other", [2], false)]);
        string path = scratch.PathOf("report.md");

        await ScanOutput.WriteMarkdownAsync(report, path, CancellationToken.None);

        // The text of 0.5.0 for these roots, without the line that holds the date.
        string[] lines = await File.ReadAllLinesAsync(path);
        lines[2].Should().StartWith("Generated by `ts4tools scan` on ").And.EndWith(" (UTC) over: `Mods`, `Other`.");
        lines[3].Should().Be("Package paths are relative to the scanned folder. Regenerate with `scripts/scan-unsupported.sh`.");
        lines[4].Should().BeEmpty();
        lines[5].Should().StartWith("Classes: ");
    }

    private static async Task<(CliRun Run, JsonElement Json, string Markdown)> ScanAsync(
        Scratch scratch, PathRedactor redactor, params string[] args)
    {
        string json = scratch.PathOf("out", "report.json"), md = scratch.PathOf("out", "report.md");
        var run = await CliRunner.RunAsync(redactor, ["scan", .. args, "--json", json, "--markdown", md]);
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        return (run, doc.RootElement.Clone(), await File.ReadAllTextAsync(md));
    }

    private static List<(string Name, int[] PathArguments, bool Generated)> RootDetails(JsonElement json) =>
        json.GetProperty("rootDetails").EnumerateArray()
            .Select(d => (d.GetProperty("name").GetString()!,
                d.GetProperty("pathArguments").EnumerateArray().Select(a => a.GetInt32()).ToArray(),
                d.GetProperty("generatedName").GetBoolean()))
            .ToList();

    private static string[] Roots(JsonElement json) =>
        json.GetProperty("roots").EnumerateArray().Select(r => r.GetString()!).ToArray();

    [Fact]
    public async Task Scan_TwoFoldersWithTheSameName_ReportSaysWhatTheNamesStandFor()
    {
        using var scratch = new Scratch();
        string a = scratch.PathOf("a", "Mods"), b = scratch.PathOf("b", "Mods");
        await TestPackages.StblPackageAsync(Path.Combine(a, "one.package"), 1);
        await TestPackages.StblPackageAsync(Path.Combine(b, "two.package"), 2);

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, a, b, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Err.Should().BeEmpty();
        Roots(json).Should().Equal("Mods", "Mods#2");
        var details = RootDetails(json);
        details.Select(d => (d.Name, d.Generated)).Should().Equal(("Mods", false), ("Mods#2", true));
        details[0].PathArguments.Should().Equal(1);
        details[1].PathArguments.Should().Equal(2);
        md.Should().Contain("Package paths are relative to the scanned folder. Regenerate with `scripts/scan-unsupported.sh`."
            + Environment.NewLine + ScanOutput.GeneratedNamesSentence + Environment.NewLine);
    }

    [Fact]
    public async Task Scan_RootsWithDifferentNames_NoSentenceAndNoGeneratedName()
    {
        using var scratch = new Scratch();
        string a = scratch.PathOf("a", "Mods"), b = scratch.PathOf("b", "Other");
        await TestPackages.StblPackageAsync(Path.Combine(a, "one.package"), 1);
        await TestPackages.StblPackageAsync(Path.Combine(b, "two.package"), 2);

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, a, b, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        RootDetails(json).Select(d => (d.Name, d.Generated)).Should().Equal(("Mods", false), ("Other", false));
        md.Should().NotContain(ScanOutput.GeneratedNamesSentence).And.NotContain("command-line order");
    }

    [Fact]
    public async Task Scan_OneRoot_NoSentenceAndNoGeneratedName()
    {
        using var scratch = new Scratch();
        string a = scratch.PathOf("a", "Mods");
        await TestPackages.StblPackageAsync(Path.Combine(a, "one.package"), 1);

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, a, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        var detail = RootDetails(json).Should().ContainSingle().Subject;
        detail.Name.Should().Be("Mods");
        detail.Generated.Should().BeFalse();
        detail.PathArguments.Should().Equal(1);
        md.Should().NotContain(ScanOutput.GeneratedNamesSentence);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scan_RootGivenTwoTimes_ScannedOneTimeWithAWarning(bool quiet)
    {
        using var scratch = new Scratch();
        char sep = Path.DirectorySeparatorChar;
        string mods = scratch.PathOf("Mods");
        await TestPackages.StblPackageAsync(Path.Combine(mods, "one.package"), 1);
        string dotted = scratch.Root + sep + "." + sep + "Mods";
        string trailing = mods + sep;
        string[] extra = quiet ? ["--quiet"] : [];

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, [mods, dotted, trailing, .. extra]);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        json.GetProperty("packagesScanned").GetInt32().Should().Be(1);
        Roots(json).Should().Equal("Mods");
        var detail = RootDetails(json).Should().ContainSingle().Subject;
        detail.PathArguments.Should().Equal(1, 2, 3);
        detail.Generated.Should().BeFalse();
        md.Should().NotContain(ScanOutput.GeneratedNamesSentence);
        var warnings = run.Err.Split(Environment.NewLine).Where(l => l.StartsWith("warning: ", StringComparison.Ordinal)).ToList();
        warnings.Should().Equal(
            "warning: scan: path 2 is the same folder as path 1 (root 'Mods') and is scanned one time",
            "warning: scan: path 3 is the same folder as path 1 (root 'Mods') and is scanned one time");
        if (quiet) run.Err.Should().NotContain("packages");
    }

    [Fact]
    public async Task Scan_RootGivenTwoTimes_WarningHidesTheProfile()
    {
        using var scratch = new Scratch();
        string profile = scratch.PathOf("MARKER_ACCOUNT");
        string mods = Path.Combine(profile, "Mods");
        await TestPackages.StblPackageAsync(Path.Combine(mods, "one.package"), 1);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        char sep = Path.DirectorySeparatorChar;
        string token = PathRules.Current.ProfileToken;

        var (run, _, _) = await ScanAsync(scratch, redactor, mods, mods + sep, "--quiet");

        run.Err.Should().Contain("warning: scan: path 2 is the same folder as path 1 (root 'Mods') and is scanned one time");
        run.Err.Should().NotContain("MARKER_ACCOUNT").And.NotContain(token + sep);
    }

    [Fact]
    public async Task Scan_RootGivenTwoTimesThenAPathThatDoesNotExist_WarnsBeforeTheError()
    {
        using var scratch = new Scratch();
        string mods = scratch.PathOf("Mods");
        await TestPackages.StblPackageAsync(Path.Combine(mods, "one.package"), 1);

        var run = await CliRunner.RunAsync("scan", "--types", "0x220557DA", mods, mods + Path.DirectorySeparatorChar,
            scratch.PathOf("nope"), "--quiet");

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        var lines = run.Err.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        // The positions count the path arguments only: the option and its value do not count.
        lines[0].Should().Be("warning: scan: path 2 is the same folder as path 1 (root 'Mods') and is scanned one time");
        lines[1].Should().StartWith("error: path not found: ").And.EndWith("nope");
    }

    [Fact]
    public async Task Scan_PathThatDoesNotExistGivenTwoTimes_NoWarningOnlyTheError()
    {
        using var scratch = new Scratch();
        char sep = Path.DirectorySeparatorChar;
        string nope = scratch.PathOf("nope");

        var run = await CliRunner.RunAsync("scan", nope, scratch.Root + sep + "." + sep + "nope", "--quiet");

        run.ExitCode.Should().Be(1, run.Out + run.Err);
        var lines = run.Err.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        lines.Should().ContainSingle().Which.Should().StartWith("error: path not found: ").And.EndWith("nope");
    }

    [Fact]
    public async Task Scan_TwoPackageFilesWithTheSameName_SecondKeepsItsExtension()
    {
        using var scratch = new Scratch();
        string a = await TestPackages.StblPackageAsync(scratch.PathOf("a", "x.package"), 1);
        string b = await TestPackages.StblPackageAsync(scratch.PathOf("b", "x.package"), 2);

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, a, b, "--quiet", "--roundtrip");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        Roots(json).Should().Equal("x.package", "x#2.package");
        RootDetails(json).Select(d => d.Generated).Should().Equal(false, true);
        md.Should().Contain(ScanOutput.GeneratedNamesSentence);
    }

    [Fact]
    public async Task Scan_FolderNamedLikeTheProfileToken_OnlyRoot_GetsANumber()
    {
        using var scratch = new Scratch();
        string token = PathRules.Current.ProfileToken;
        string folder = scratch.PathOf(token);
        await TestPackages.StblPackageAsync(Path.Combine(folder, "one.package"), 1);
        var redactor = new PathRedactor(scratch.PathOf("profile"), null, PathRules.Current);

        var (run, json, md) = await ScanAsync(scratch, redactor, folder, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        Roots(json).Should().Equal(token + "#2");
        var detail = RootDetails(json).Should().ContainSingle().Subject;
        detail.Generated.Should().BeTrue();
        detail.PathArguments.Should().Equal(1);
        md.Should().Contain(ScanOutput.GeneratedNamesSentence);
    }
}
