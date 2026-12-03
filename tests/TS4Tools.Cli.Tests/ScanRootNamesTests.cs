using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Privacy;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>
/// The names of the scan roots: a token stays with its hidden folder (GitHub issue 195), and the report says what each
/// root name stands for (GitHub issue 193). No legacy equivalent: s4pe has no scan command.
/// </summary>
public class ScanRootNamesTests
{
    private const uint StblType = 0x220557DA;

    private static readonly PathRedactor Unix = new("/home/al", null, PathRules.Unix);
    private static readonly PathRedactor Windows = new(@"C:\Users\al", @"D:\Docs\al", PathRules.Windows);

    private static byte[] ValidStbl() =>
        ScanEngine.CreateRegistry().CreateNewResource(new ResourceKey(StblType, 0, 1)).Data.ToArray();

    /// <summary>The roots in <paramref name="roots"/> (full paths separated by <c>|</c>), named as the scan names them.</summary>
    private static List<ScanRoot> Named(PathRedactor redactor, string roots) =>
        ScanPaths.NameRoots(redactor, roots.Split('|').Select(r => (r, r, ScanPaths.Identity(redactor, r))));

    private static string Names(PathRedactor redactor, string roots) =>
        string.Join("|", Named(redactor, roots).Select(r => r.Name));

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
        string.Join("|", Named(Unix, roots).Select(r => r.GeneratedName)).Should().Be(expected);

    [Fact]
    public void NameRoots_SameIdentity_KeepsTheFirstSpellingWithBothArguments()
    {
        // NameRoots takes the identity as input, so a later file-system check (GitHub issue 194) can join spellings.
        var named = ScanPaths.NameRoots(Unix, [("a/Mods", "/x/a/Mods", "id1"), ("/c", "/c", "id2"), ("b/mods", "/y/b/mods", "id1")]);

        named.Should().HaveCount(2);
        named[0].Given.Should().Be("a/Mods");
        named[0].FullPath.Should().Be("/x/a/Mods");
        named[0].Name.Should().Be("Mods");
        named[0].Arguments.Should().Equal(1, 3);
        named[1].Name.Should().Be("c");
        named[1].Arguments.Should().Equal(2);
    }

    [Fact]
    public void NameRoots_SamePathTextButOtherIdentities_AreTwoRoots() =>
        ScanPaths.NameRoots(Unix, [("/a/Mods", "/a/Mods", "id1"), ("/a/Mods", "/a/Mods", "id2")])
            .Select(r => r.Name).Should().Equal("Mods", "Mods#2");

    [Theory]
    [InlineData("/a/Mods", "/a/Mods")]
    [InlineData("/a/Mods/", "/a/Mods")]
    [InlineData("/", "/")]
    public void Identity_IsTheFullPathWithoutSeparatorsAtTheEnd(string fullPath, string expected) =>
        ScanPaths.Identity(Unix, fullPath).Should().Be(expected);

    /// <summary>
    /// For each package, as <see cref="ScanEngine.FindPackages"/> finds it (below the first root that holds it): the
    /// package path and the message start with the same name, and each name stands for one folder only.
    /// </summary>
    private static void PathsAndMessagesAgree(PathRedactor redactor, string roots, char separator, params string[] files)
    {
        var named = Named(redactor, roots);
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

        var messages = ScanPaths.WithRoots(redactor, named);
        foreach (string file in files)
        {
            var root = named.First(r => rules.TryGetRelativePath(file, r.FullPath, out _));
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

    [Fact]
    public void PackageDisplayPathAndWithRoots_IssueExampleThree_ExactText()
    {
        var named = Named(Unix, "/home|/tmp/~|/home/al");
        var messages = ScanPaths.WithRoots(Unix, named);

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
        var before = new ScanReport();
        before.Roots.AddRange(["Mods", "Other"]);
        var after = new ScanReport();
        after.Roots.AddRange(["Mods", "Other"]);
        after.RootDetails.AddRange([new ScanRootDetail("Mods", [1], false), new ScanRootDetail("Other", [2], false)]);

        await ScanOutput.WriteMarkdownAsync(before, scratch.PathOf("before.md"), CancellationToken.None);
        await ScanOutput.WriteMarkdownAsync(after, scratch.PathOf("after.md"), CancellationToken.None);

        (await File.ReadAllBytesAsync(scratch.PathOf("after.md"))).Should().Equal(await File.ReadAllBytesAsync(scratch.PathOf("before.md")));
    }

    private static async Task<string> PackageAsync(string path, ulong instance)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return await TestPackages.CreateAsync(path, [new(new ResourceKey(StblType, 0, instance), ValidStbl())]);
    }

    private static async Task<(CliRun Run, JsonElement Json, string Markdown)> ScanAsync(
        Scratch scratch, PathRedactor redactor, params string[] args)
    {
        string json = scratch.PathOf("out", "report.json"), md = scratch.PathOf("out", "report.md");
        var run = await CliRunner.RunAsync(redactor, ["scan", .. args, "--json", json, "--markdown", md]);
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(json));
        return (run, doc.RootElement.Clone(), await File.ReadAllTextAsync(md));
    }

    private static List<(string Name, int[] Arguments, bool Generated)> RootDetails(JsonElement json) =>
        json.GetProperty("rootDetails").EnumerateArray()
            .Select(d => (d.GetProperty("name").GetString()!,
                d.GetProperty("arguments").EnumerateArray().Select(a => a.GetInt32()).ToArray(),
                d.GetProperty("generatedName").GetBoolean()))
            .ToList();

    private static string[] Roots(JsonElement json) =>
        json.GetProperty("roots").EnumerateArray().Select(r => r.GetString()!).ToArray();

    [Fact]
    public async Task Scan_TwoFoldersWithTheSameName_ReportSaysWhatTheNamesStandFor()
    {
        using var scratch = new Scratch();
        string a = scratch.PathOf("a", "Mods"), b = scratch.PathOf("b", "Mods");
        await PackageAsync(Path.Combine(a, "one.package"), 1);
        await PackageAsync(Path.Combine(b, "two.package"), 2);

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, a, b, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        run.Err.Should().BeEmpty();
        Roots(json).Should().Equal("Mods", "Mods#2");
        var details = RootDetails(json);
        details.Select(d => (d.Name, d.Generated)).Should().Equal(("Mods", false), ("Mods#2", true));
        details[0].Arguments.Should().Equal(1);
        details[1].Arguments.Should().Equal(2);
        md.Should().Contain("Package paths are relative to the scanned folder. Regenerate with `scripts/scan-unsupported.sh`."
            + Environment.NewLine + ScanOutput.GeneratedNamesSentence + Environment.NewLine);
    }

    [Fact]
    public async Task Scan_RootsWithDifferentNames_NoSentenceAndNoGeneratedName()
    {
        using var scratch = new Scratch();
        string a = scratch.PathOf("a", "Mods"), b = scratch.PathOf("b", "Other");
        await PackageAsync(Path.Combine(a, "one.package"), 1);
        await PackageAsync(Path.Combine(b, "two.package"), 2);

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
        await PackageAsync(Path.Combine(a, "one.package"), 1);

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, a, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        var detail = RootDetails(json).Should().ContainSingle().Subject;
        detail.Name.Should().Be("Mods");
        detail.Generated.Should().BeFalse();
        detail.Arguments.Should().Equal(1);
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
        await PackageAsync(Path.Combine(mods, "one.package"), 1);
        string dotted = scratch.Root + sep + "." + sep + "Mods";
        string trailing = mods + sep;
        string[] extra = quiet ? ["--quiet"] : [];

        var (run, json, md) = await ScanAsync(scratch, PathRedactor.None, [mods, dotted, trailing, .. extra]);

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        json.GetProperty("packagesScanned").GetInt32().Should().Be(1);
        Roots(json).Should().Equal("Mods");
        var detail = RootDetails(json).Should().ContainSingle().Subject;
        detail.Arguments.Should().Equal(1, 2, 3);
        detail.Generated.Should().BeFalse();
        md.Should().NotContain(ScanOutput.GeneratedNamesSentence);
        var warnings = run.Err.Split(Environment.NewLine).Where(l => l.StartsWith("warning: ", StringComparison.Ordinal)).ToList();
        warnings.Should().Equal(
            $"warning: scan: '{dotted}' is the same path as '{mods}' and is scanned one time",
            $"warning: scan: '{trailing}' is the same path as '{mods}' and is scanned one time");
        if (quiet) run.Err.Should().NotContain("packages");
    }

    [Fact]
    public async Task Scan_RootGivenTwoTimes_WarningHidesTheProfile()
    {
        using var scratch = new Scratch();
        string profile = scratch.PathOf("MARKER_ACCOUNT");
        string mods = Path.Combine(profile, "Mods");
        await PackageAsync(Path.Combine(mods, "one.package"), 1);
        var redactor = new PathRedactor(profile, null, PathRules.Current);
        char sep = Path.DirectorySeparatorChar;
        string token = PathRules.Current.ProfileToken;

        var (run, _, _) = await ScanAsync(scratch, redactor, mods, mods + sep, "--quiet");

        run.Err.Should().Contain($"warning: scan: '{token}{sep}Mods{sep}' is the same path as '{token}{sep}Mods' and is scanned one time");
        run.Err.Should().NotContain("MARKER_ACCOUNT");
    }

    [Fact]
    public async Task Scan_TwoPackageFilesWithTheSameName_SecondKeepsItsExtension()
    {
        using var scratch = new Scratch();
        string a = await PackageAsync(scratch.PathOf("a", "x.package"), 1);
        string b = await PackageAsync(scratch.PathOf("b", "x.package"), 2);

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
        await PackageAsync(Path.Combine(folder, "one.package"), 1);
        var redactor = new PathRedactor(scratch.PathOf("profile"), null, PathRules.Current);

        var (run, json, md) = await ScanAsync(scratch, redactor, folder, "--quiet");

        run.ExitCode.Should().Be(0, run.Out + run.Err);
        Roots(json).Should().Equal(token + "#2");
        var detail = RootDetails(json).Should().ContainSingle().Subject;
        detail.Generated.Should().BeTrue();
        detail.Arguments.Should().Equal(1);
        md.Should().Contain(ScanOutput.GeneratedNamesSentence);
    }
}
