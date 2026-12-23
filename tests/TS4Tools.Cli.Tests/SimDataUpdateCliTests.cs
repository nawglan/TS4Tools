// No legacy equivalent: s4pe has no CLI and does not write a SimData value from its tuning (GitHub issue 295, step 3).
// The rule has its own tests in TS4Tools.Wrappers.Tests (SimDataTuningUpdateTests); these test the command around it.

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Cli.Tests;

public class SimDataUpdateCliTests
{
    private const uint TuningType = 0x6017E896; // buff tuning
    private const uint BuffGroup = 0x0017E8F6;  // FNV-24 of "buff"

    private static readonly string NL = Environment.NewLine;

    private static string Q(string text) => Commands.SimDataCommand.Quote(text);

    /// <summary>A path as a summary or error line of the run shows it (each backslash doubled, on Windows).</summary>
    private static string P(string text) => Commands.SimDataCommand.Printable(text);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static byte[] Tuning(string name, ulong instance, string members) =>
        Encoding.UTF8.GetBytes($"""<?xml version="1.0" encoding="utf-8"?><I c="Buff" i="buff" m="buffs.buff" n="{name}" s="{instance}">{members}</I>""");

    private static byte[] SimData(string name, int moodWeight, string icon = "00B2D882-00000000-0000000000000ABC") =>
        SimDataXml.FromXml(Encoding.UTF8.GetBytes($"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="{name}" schema="Buff" type="Object">
                  <T name="icon">{icon}</T>
                  <T name="mood_weight">{moodWeight}</T>
                  <L name="tags">
                    <T type="Int64">5</T>
                    <T type="Int64">6</T>
                  </L>
                </I>
              </Instances>
              <Schemas>
                <Schema name="Buff" schema_hash="0xDCE584D3">
                  <Columns>
                    <Column name="icon" type="ResourceKey" flags="0x00000000"/>
                    <Column name="mood_weight" type="Int32" flags="0x00000000"/>
                    <Column name="tags" type="Vector" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """));

    private static string Members(int moodWeight = 3, string icon = "0000000000000abc") =>
        $"<T n=\"icon\">2f7d0004:00000000:{icon}</T><T n=\"mood_weight\">{moodWeight}</T><L n=\"tags\"><E>A</E><E>B</E></L>";

    private static ResourceKey SimDataKey(ulong instance) => new(SimDataTuningCheck.SimDataTypeId, BuffGroup, instance);

    private static string Source(string package, ulong instance) => $"{package}:545AC67A:0017E8F6:{instance:X16}";

    /// <summary>A package with two buffs: buff_a agrees, buff_b holds an old mood weight (20, the tuning has 3).</summary>
    private static Task<string> PackageAsync(Scratch scratch, int moodB = 20, string iconB = "0000000000000abc", string name = "mod.package") =>
        TestPackages.CreateAsync(scratch.PathOf(name),
        [
            new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members())),
            new(SimDataKey(1), SimData("buff_a", 3)),
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members(icon: iconB))),
            new(SimDataKey(2), SimData("buff_b", moodB), Compression: 0x0000),
        ]);

    private static async Task<List<(ResourceKey Key, ushort Compression, byte[] Data)>> ContentAsync(string path)
    {
        await using var package = await DbpfPackage.OpenAsync(path, cancellationToken: Ct);
        var list = new List<(ResourceKey, ushort, byte[])>();
        foreach (var e in package.Resources)
            list.Add((e.Key, e.CompressionType, (await package.GetResourceDataAsync(e, Ct)).ToArray()));
        return list;
    }

    private static string[] TempFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f).Contains(".tmp-", StringComparison.Ordinal)).ToArray();

    // ---- a package ----

    [Fact]
    public async Task Package_WritesTheOutput_WithOnlyTheUpdatedSimDataChanged()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        var before = await File.ReadAllBytesAsync(package, Ct);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be($"updated {Q(Source(package, 2))} buff_b mood_weight tuning=3 old=20 new=3{NL}");
        run.Err.Should().Contain("Read 2 SimData resource(s) with tuning in 1 input(s): 1 with differences, 1 to update (1 cell(s)), 0 cell(s) refused, errors: 0, warnings: 0");
        run.Err.Should().Contain("Not compared: 4 cell(s) (enum 4). The update does not write them, and they can still differ from the tuning.");
        run.Err.Should().Contain($"Wrote {P(output)} with 1 updated SimData resource(s)");
        (await File.ReadAllBytesAsync(package, Ct)).Should().Equal(before, "the input package is never written");

        var a = await ContentAsync(package);
        var b = await ContentAsync(output);
        b.Select(r => (r.Key, r.Compression)).Should().Equal(a.Select(r => (r.Key, r.Compression)), "the order and the labels stay");
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Key == SimDataKey(2))
                b[i].Data.Should().Equal(SimData("buff_b", 3));
            else
                b[i].Data.Should().Equal(a[i].Data);
        }

        (await CliRunner.RunAsync("simdata", "check", output)).ExitCode.Should().Be(0);
        TempFiles(scratch.Root).Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Package_WithNoDifference_WritesACopy(bool existingOutput)
    {
        // Exit code 0 of a package run means that --output holds the result, also when no SimData needed an update. An
        // old output (with --force) must not stay in place.
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, moodB: 3);
        string output = scratch.PathOf("out.package");
        if (existingOutput)
            await File.WriteAllTextAsync(output, "an older result", Ct);

        var run = existingOutput
            ? await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--force")
            : await CliRunner.RunAsync("simdata", "update", package, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().BeEmpty();
        run.Err.Should().Contain($"Wrote {P(output)}: a copy, no SimData needed an update");
        (await File.ReadAllBytesAsync(output, Ct)).Should().Equal(await File.ReadAllBytesAsync(package, Ct));
        TempFiles(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task Package_WithNoDifference_AndDryRun_WritesNothing()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, moodB: 3);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--dry-run");

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("Wrote nothing: --dry-run");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task TuningWithNoSimData_GetsNone()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
            [new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members()))]);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("Read 0 SimData resource(s)");
        var content = await ContentAsync(output);
        content.Should().ContainSingle("the output is a copy, and the update makes no SimData");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refusal_WritesNothing_UnlessPartial(bool partial)
    {
        using var scratch = new Scratch();
        // buff_b: the tuning names another icon (a resource key, which the update refuses) and another mood weight.
        var package = await PackageAsync(scratch, iconB: "0000000000000abd");
        string output = scratch.PathOf("out.package");

        var run = partial
            ? await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--partial")
            : await CliRunner.RunAsync("simdata", "update", package, "--output", output);

        run.ExitCode.Should().Be(1);
        string source = Q(Source(package, 2));
        run.Out.Should().Be(
            $"{(partial ? "updated" : "would-update")} {source} buff_b mood_weight tuning=3 old=20 new=3{NL}"
            + $"refused {source} buff_b icon tuning=2f7d0004:00000000:0000000000000abd simdata=00B2D882-00000000-0000000000000ABC reason=resource-key text=\"the update does not write a resource key\"{NL}");
        File.Exists(output).Should().Be(partial);
        if (partial)
        {
            run.Err.Should().Contain($"Wrote {P(output)} with 1 updated SimData resource(s)");
            var simData = (await ContentAsync(output)).Single(r => r.Key == SimDataKey(2)).Data;
            simData.Should().Equal(SimData("buff_b", 3));
        }
        else
        {
            run.Err.Should().Contain("Wrote nothing: 1 difference(s) refused (--partial writes the SimData that can be updated)");
        }

        run.Err.Should().Contain("Refused: 1 cell(s) (resource-key 1)");
    }

    [Fact]
    public async Task Refusal_WithAnExistingOutput_SaysThatTheOutputWasNotChanged()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, iconB: "0000000000000abd");
        string output = scratch.PathOf("out.package");
        await File.WriteAllTextAsync(output, "an older result", Ct);

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--force");

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"Wrote nothing: 1 difference(s) refused (--partial writes the SimData that can be updated). The existing {P(output)} was not changed: it holds an older result");
        (await File.ReadAllTextAsync(output, Ct)).Should().Be("an older result");
    }

    [Fact]
    public async Task DryRun_WritesNothing_AndExitsAsTheRunThatWrites()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--dry-run");

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be($"would-update {Q(Source(package, 2))} buff_b mood_weight tuning=3 old=20 new=3{NL}");
        run.Err.Should().Contain("Wrote nothing: --dry-run");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task Key_LimitsTheUpdate_AndAKeyWithNoSimDataIsAnError()
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
        [
            new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members())),
            new(SimDataKey(1), SimData("buff_a", 7)),
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members())),
            new(SimDataKey(2), SimData("buff_b", 20)),
        ]);
        string output = scratch.PathOf("out.package");

        // The S4S file name form of the key of buff_b.
        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--key", "545AC67A!0017E8F6!0000000000000002");

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be($"updated {Q(Source(package, 2))} buff_b mood_weight tuning=3 old=20 new=3{NL}");
        var content = await ContentAsync(output);
        content.Single(r => r.Key == SimDataKey(1)).Data.Should().Equal(SimData("buff_a", 7), "a SimData that --key does not name stays");

        var none = await CliRunner.RunAsync("simdata", "update", package, "--output", scratch.PathOf("o2.package"),
            "--key", "545AC67A:0017E8F6:0000000000000002,545AC67A:0017E8F6:0000000000000009");
        none.ExitCode.Should().Be(1);
        none.Err.Should().Contain("error: --key 545AC67A:0017E8F6:0000000000000009 matches no SimData of the input");
        File.Exists(scratch.PathOf("o2.package")).Should().BeFalse();
    }

    [Fact]
    public async Task Output_Rules()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string folder = scratch.PathOf("work");
        (await CliRunner.RunAsync("unpack", package, folder)).ExitCode.Should().Be(0);
        string existing = scratch.PathOf("existing.package");
        await File.WriteAllTextAsync(existing, "old", Ct);

        (await CliRunner.RunAsync("simdata", "update", package)).ExitCode.Should().Be(2, "a package needs --output");
        (await CliRunner.RunAsync("simdata", "update", package, "--output", package)).ExitCode.Should().Be(2, "the output is the input");
        (await CliRunner.RunAsync("simdata", "update", folder, "--output", scratch.PathOf("o.package"))).ExitCode.Should().Be(2,
            "--output with no package");
        (await CliRunner.RunAsync("simdata", "update", package, folder, "--output", scratch.PathOf("o.package"))).ExitCode.Should().Be(2,
            "a package is the only path");
        (await CliRunner.RunAsync("simdata", "update", package, "--all", "--output", scratch.PathOf("o.package"))).ExitCode.Should().Be(2);
        (await CliRunner.RunAsync("simdata", "check", package, "--dry-run")).ExitCode.Should().Be(2);

        var refused = await CliRunner.RunAsync("simdata", "update", package, "--output", existing);
        refused.ExitCode.Should().Be(1);
        refused.Err.Should().Contain("output package exists");
        (await File.ReadAllTextAsync(existing, Ct)).Should().Be("old");

        var forced = await CliRunner.RunAsync("simdata", "update", package, "--output", existing, "--force");
        forced.ExitCode.Should().Be(0, forced.Err);
        (await ContentAsync(existing)).Should().HaveCount(4);
    }

    [Fact]
    public async Task OutputLink_ToTheInput_IsRefused()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link needs a privilege on Windows");
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string link = scratch.PathOf("link.package");
        File.CreateSymbolicLink(link, package);

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", link, "--force");

        run.ExitCode.Should().Be(2);
        run.Err.Should().Contain("--output is the same file as the package");
    }

    [Fact]
    public async Task OutputInAFolderThatDoesNotExist_IsAnErrorBeforeTheRead()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string folder = scratch.PathOf("missing-folder");
        string output = Path.Combine(folder, "out.package");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output);

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"error: the folder of the output does not exist: {folder}");
        run.Out.Should().BeEmpty("the run stops before it reads the package");
        TempFiles(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task OutputThatIsAFolder_IsAnErrorBeforeTheRead()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string output = scratch.PathOf("out.package");
        Directory.CreateDirectory(output);

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--force");

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain($"error: the output is a folder: {output}");
        run.Err.Should().NotContain(".tmp-");
        run.Out.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RenameThatFails_ReportsEachCellAsNotWritten(bool asJson)
    {
        // A folder takes the place of the output after the read, so the rename at the end of the write fails. No cell
        // may then be reported as updated.
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string output = scratch.PathOf("out.package");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        string[] args = asJson ? ["simdata", "update", package, "--output", output, "--json"] : ["simdata", "update", package, "--output", output];

        int code = await CliApp.RunAsync(args, stdout, stderr, TS4Tools.Privacy.PathRedactor.None, AsmTuningCache.None, null, null, Ct,
            afterSimDataRead: _ => Directory.CreateDirectory(Path.Combine(output, "x")));

        code.Should().Be(1);
        stderr.ToString().Should().Contain("error: the write failed");
        if (asJson)
        {
            using var doc = JsonDocument.Parse(stdout.ToString());
            doc.RootElement.GetProperty("findings").EnumerateArray().Select(f => f.GetProperty("status").GetString())
                .Should().Equal("would-update");
            doc.RootElement.GetProperty("summary").GetProperty("written").GetString().Should().StartWith("Wrote nothing: the write failed");
        }
        else
        {
            stdout.ToString().Should().Be($"would-update {Q(Source(package, 2))} buff_b mood_weight tuning=3 old=20 new=3{NL}");
            stderr.ToString().Should().Contain("Wrote nothing: the write failed");
        }

        TempFiles(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task PackageReplacedAfterTheRead_WritesNothing()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows does not let another program write the open source package");
        }

        // Another package (with a tuning of 50) is moved over the input after the read. The run must not write data that
        // it computed from the old package into a copy of the new one.
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string other = await TestPackages.CreateAsync(scratch.PathOf("other.package"),
        [
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members(moodWeight: 50))),
            new(SimDataKey(2), SimData("buff_b", 20)),
        ]);
        string output = scratch.PathOf("out.package");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        bool moved = false;

        int code = await CliApp.RunAsync(["simdata", "update", package, "--output", output], stdout, stderr,
            TS4Tools.Privacy.PathRedactor.None, AsmTuningCache.None, null, null, Ct,
            afterSimDataRead: _ =>
            {
                if (!moved)
                {
                    File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddMinutes(1));
                    File.Move(other, package, overwrite: true);
                    moved = true;
                }
            });

        code.Should().Be(1);
        stderr.ToString().Should().Contain($"the package {P(package)} changed after 'simdata update' read it. Nothing was written.");
        stdout.ToString().Should().StartWith("would-update ");
        File.Exists(output).Should().BeFalse();
        TempFiles(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task PackageChangedBeforeTheCopy_WritesNoCopy()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows does not let another program write the open source package");
        }

        // The copy path (no SimData needs an update) checks the package too.
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, moodB: 3);
        string output = scratch.PathOf("out.package");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int code = await CliApp.RunAsync(["simdata", "update", package, "--output", output], stdout, stderr,
            TS4Tools.Privacy.PathRedactor.None, AsmTuningCache.None, null, null, Ct,
            beforeSourceCheck: path => File.AppendAllText(path, "changed"));

        code.Should().Be(1);
        stderr.ToString().Should().Contain($"the package {P(package)} changed after 'simdata update' read it. Nothing was written.");
        File.Exists(output).Should().BeFalse();
        TempFiles(scratch.Root).Should().BeEmpty();
    }

    [Fact]
    public async Task PackageThatCannotBeRead_IsTheErrorOfCheck()
    {
        if (OperatingSystem.IsWindows())
            Assert.Skip("the test takes the read permission of a file away");
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string output = scratch.PathOf("o.package");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(package, UnixFileMode.None);
        try
        {
            bool readable;
            try
            {
                using (File.OpenRead(package)) { }
                readable = true;
            }
            catch (UnauthorizedAccessException)
            {
                readable = false;
            }

            Assert.SkipWhen(readable, "the user reads a file with no permission (root)");
            var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output);
            var check = await CliRunner.RunAsync("simdata", "check", package);

            run.ExitCode.Should().Be(1, run.Err);
            check.ExitCode.Should().Be(1);
            string start = $"error: {Q(package)}: cannot be read: ";
            check.Err.Should().Contain(start);
            run.Err.Should().Contain(start);
            run.Err.Should().NotContain("--output is for a package");
            run.Err.Should().NotContain("--partial", "--partial cannot write anything");
            File.Exists(output).Should().BeFalse();
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(package, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    // ---- a package given through a link ----

    /// <summary>Makes a symbolic link, or skips the test where the system does not make one (Windows needs a privilege).</summary>
    private static void Link(string link, string target, bool folder = false)
    {
        if (OperatingSystem.IsWindows())
            Assert.Skip("a symbolic link needs a privilege on Windows");
        if (folder)
            Directory.CreateSymbolicLink(link, target);
        else
            File.CreateSymbolicLink(link, target);
    }

    public static TheoryData<string> LinkForms => ["absolute", "relative", "chain", "parent-folder", "dot-dot-below-linked-folder"];

    /// <summary>The path to give for <paramref name="package"/> in the link form <paramref name="form"/>.</summary>
    private static string Through(Scratch scratch, string package, string form)
    {
        switch (form)
        {
            case "absolute":
                Link(scratch.PathOf("link.package"), package);
                return scratch.PathOf("link.package");
            case "relative":
                Link(scratch.PathOf("link.package"), Path.GetRelativePath(scratch.Root, package));
                return scratch.PathOf("link.package");
            case "chain":
                Link(scratch.PathOf("first.package"), package);
                Link(scratch.PathOf("link.package"), scratch.PathOf("first.package"));
                return scratch.PathOf("link.package");
            case "dot-dot-below-linked-folder":
                // lk/alias -> data/sub, data/sub/rel.package -> ../mod.package. The system resolves '..' in the real
                // folder (data), not in the text of the path (lk).
                Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(package)!, "sub"));
                Directory.CreateDirectory(scratch.PathOf("lk"));
                Link(Path.Combine(Path.GetDirectoryName(package)!, "sub", "rel.package"), Path.Combine("..", Path.GetFileName(package)));
                Link(scratch.PathOf(Path.Combine("lk", "alias")), Path.Combine(Path.GetDirectoryName(package)!, "sub"), folder: true);
                return scratch.PathOf(Path.Combine("lk", "alias", "rel.package"));
            default:
                Link(scratch.PathOf("linked-folder"), Path.GetDirectoryName(package)!, folder: true);
                return Path.Combine(scratch.PathOf("linked-folder"), Path.GetFileName(package));
        }
    }

    [Theory]
    [MemberData(nameof(LinkForms))]
    public async Task PackageThroughALink_IsUpdated(string form)
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("data"));
        var package = await PackageAsync(scratch, name: Path.Combine("data", "mod.package"));
        string path = Through(scratch, package, form);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", path, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().StartWith("updated ");
        (await ContentAsync(output)).Single(r => r.Key == SimDataKey(2)).Data.Should().Equal(SimData("buff_b", 3));
    }

    [Theory]
    [MemberData(nameof(LinkForms))]
    public async Task PackageThroughALink_WithNoDifference_IsCopied(string form)
    {
        using var scratch = new Scratch();
        Directory.CreateDirectory(scratch.PathOf("data"));
        var package = await PackageAsync(scratch, moodB: 3, name: Path.Combine("data", "mod.package"));
        string path = Through(scratch, package, form);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", path, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("a copy, no SimData needed an update");
        (await File.ReadAllBytesAsync(output, Ct)).Should().Equal(await File.ReadAllBytesAsync(package, Ct));
    }

    [Fact]
    public async Task RelativePathToALinkWithARelativeTarget_IsUpdated()
    {
        // The tool runs in the folder of the link, so the path and the target of the link are both relative.
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        Link(scratch.PathOf("link.package"), Path.GetFileName(package));

        var run = await ChildProcess.RunToolAsync(scratch.Root, "simdata", "update", "link.package", "--output", "out.package");

        run.ExitCode.Should().Be(0, run.Err);
        (await ContentAsync(scratch.PathOf("out.package"))).Single(r => r.Key == SimDataKey(2)).Data.Should().Equal(SimData("buff_b", 3));
    }

    [Fact]
    public async Task PackageThroughAHardLink_IsUpdated()
    {
        if (OperatingSystem.IsWindows())
            Assert.Skip("the test makes a hard link with ln");
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string path = scratch.PathOf("hard.package");
        var made = await ChildProcess.RunAsync("ln", [package, path], scratch.Root);
        Assert.SkipWhen(made.ExitCode != 0, "ln cannot make a hard link here");

        var run = await CliRunner.RunAsync("simdata", "update", path, "--output", scratch.PathOf("out.package"));

        run.ExitCode.Should().Be(0, run.Err);
    }

    [Fact]
    public async Task LinkThatIsRetargetedAfterTheRead_IsAChange()
    {
        // The other package has a SimData value of 30 in place of 20, the same length and the same write time, so only
        // its bytes tell it apart: the test does not depend on the clock of the file system.
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string other = await PackageAsync(scratch, moodB: 30, name: "other.package");
        new FileInfo(other).Length.Should().Be(new FileInfo(package).Length, "the test needs two files of one length");
        File.SetLastWriteTimeUtc(other, File.GetLastWriteTimeUtc(package));
        string link = scratch.PathOf("link.package");
        Link(link, package);
        string output = scratch.PathOf("out.package");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        bool retargeted = false;

        int code = await CliApp.RunAsync(["simdata", "update", link, "--output", output], stdout, stderr,
            TS4Tools.Privacy.PathRedactor.None, AsmTuningCache.None, null, null, Ct,
            afterSimDataRead: _ =>
            {
                if (!retargeted)
                {
                    File.Delete(link);
                    File.CreateSymbolicLink(link, other);
                    retargeted = true;
                }
            });

        code.Should().Be(1);
        stderr.ToString().Should().Contain($"the package {P(link)} changed after 'simdata update' read it. Nothing was written.");
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public async Task FileWithTheSameLengthAndWriteTimeMovedOverThePackage_IsAChange()
    {
        // A tuning of 4 in place of 3 keeps the length. The write time is set to the one of the input, so only the
        // bytes tell the files apart.
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows does not let another program write the open source package");
        }

        using var scratch = new Scratch();
        Task<string> Stored(string name, int moodWeight) => TestPackages.CreateAsync(scratch.PathOf(name),
        [
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members(moodWeight: moodWeight)), Compression: 0x0000),
            new(SimDataKey(2), SimData("buff_b", 20), Compression: 0x0000),
        ]);
        var package = await Stored("mod.package", 3);
        string other = await Stored("other.package", 4);
        new FileInfo(other).Length.Should().Be(new FileInfo(package).Length, "the test needs two files of one length");
        File.SetLastWriteTimeUtc(other, File.GetLastWriteTimeUtc(package));
        string output = scratch.PathOf("out.package");
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        bool moved = false;

        int code = await CliApp.RunAsync(["simdata", "update", package, "--output", output], stdout, stderr,
            TS4Tools.Privacy.PathRedactor.None, AsmTuningCache.None, null, null, Ct,
            afterSimDataRead: _ =>
            {
                if (!moved)
                {
                    File.Move(other, package, overwrite: true);
                    moved = true;
                }
            });

        code.Should().Be(1);
        stderr.ToString().Should().Contain($"the package {P(package)} changed after 'simdata update' read it. Nothing was written.");
        File.Exists(output).Should().BeFalse();
    }

    // ---- a damaged package ----

    public static TheoryData<string> DamagedForms => ["cut", "garbage"];

    private static async Task<string> DamagedAsync(Scratch scratch, string form)
    {
        string path = scratch.PathOf("damaged.package");
        if (form == "cut")
        {
            var whole = await File.ReadAllBytesAsync(await PackageAsync(scratch, name: "whole.package"), Ct);
            await File.WriteAllBytesAsync(path, whole[..300], Ct);
        }
        else
        {
            await File.WriteAllTextAsync(path, "DBPFgarbagegarbagegarbage", Ct);
        }

        return path;
    }

    [Theory]
    [MemberData(nameof(DamagedForms))]
    public async Task DamagedPackage_WithOutput_IsTheErrorOfCheck(string form)
    {
        using var scratch = new Scratch();
        string damaged = await DamagedAsync(scratch, form);
        string output = scratch.PathOf("o.package");

        var run = await CliRunner.RunAsync("simdata", "update", damaged, "--output", output);
        var check = await CliRunner.RunAsync("simdata", "check", damaged);

        run.ExitCode.Should().Be(1);
        string line = check.Err.Split('\n').Single(l => l.StartsWith("error: ", StringComparison.Ordinal)).TrimEnd('\r');
        line.Should().Contain("cannot be read: ");
        run.Err.Split('\n').Select(l => l.TrimEnd('\r')).Should().Contain(line);
        run.Err.Should().Contain("Read 0 SimData resource(s) with tuning in 1 input(s)").And.Contain("errors: 1");
        File.Exists(output).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(DamagedForms))]
    public async Task DamagedPackage_WithOutputAndJson_HasAnErrorFinding(string form)
    {
        using var scratch = new Scratch();
        string damaged = await DamagedAsync(scratch, form);

        var run = await CliRunner.RunAsync("simdata", "update", damaged, "--output", scratch.PathOf("o.package"), "--json");
        var check = await CliRunner.RunAsync("simdata", "check", damaged, "--json");

        run.ExitCode.Should().Be(1);
        using var doc = JsonDocument.Parse(run.Out);
        using var checkDoc = JsonDocument.Parse(check.Out);
        var finding = doc.RootElement.GetProperty("findings").EnumerateArray().Should().ContainSingle().Which;
        var checkFinding = checkDoc.RootElement.GetProperty("findings").EnumerateArray().Single();
        finding.GetProperty("status").GetString().Should().Be("error");
        finding.GetProperty("source").GetString().Should().Be(damaged);
        finding.GetProperty("text").GetString().Should().Be(checkFinding.GetProperty("text").GetString());
        var summary = doc.RootElement.GetProperty("summary");
        summary.GetProperty("complete").GetBoolean().Should().BeTrue();
        summary.GetProperty("inputs").GetInt32().Should().Be(1);
        summary.GetProperty("errors").GetInt32().Should().Be(1);
    }

    [Theory]
    [InlineData("not a package")]
    [InlineData("")]
    public async Task FileWithThePackageNameAndNoMagic_WithOutput_IsTheUsageError(string content)
    {
        // The docs state it: a <path> that is a file that is no package, given with --output, is a usage error.
        using var scratch = new Scratch();
        string path = scratch.PathOf("fake.package");
        await File.WriteAllTextAsync(path, content, Ct);

        var run = await CliRunner.RunAsync("simdata", "update", path, "--output", scratch.PathOf("o.package"));

        run.ExitCode.Should().Be(2);
        run.Err.Should().Contain($"error: {Q(path)}: the file is no package (it does not start with DBPF), and --output is for a package");
    }

    // ---- an unpack folder and files ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnpackFolder_ChangesTheFileInPlace_InItsForm(bool s4sNames)
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string folder = scratch.PathOf("work");
        var unpack = s4sNames
            ? await CliRunner.RunAsync("unpack", package, folder, "--use-s4s-filenames")
            : await CliRunner.RunAsync("unpack", package, folder);
        unpack.ExitCode.Should().Be(0);
        string resources = Path.Combine(folder, "resources");
        string file = Directory.EnumerateFiles(resources, s4sNames ? "545AC67A!0017E8F6!0000000000000002*" : "545AC67A_0017E8F6_0000000000000002*").Single();
        string other = Directory.EnumerateFiles(resources, s4sNames ? "545AC67A!0017E8F6!0000000000000001*" : "545AC67A_0017E8F6_0000000000000001*").Single();
        var otherTime = File.GetLastWriteTimeUtc(other);

        var run = await CliRunner.RunAsync("simdata", "update", folder);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be($"updated {Q(file)} buff_b mood_weight tuning=3 old=20 new=3{NL}");
        run.Err.Should().Contain("Wrote 1 SimData file(s) in place");
        var bytes = await File.ReadAllBytesAsync(file, Ct);
        if (s4sNames)
        {
            ((char)bytes[0]).Should().Be('<', "a file of SimData XML stays XML");
            SimDataXml.FromXml(bytes).Should().Equal(SimData("buff_b", 3));
        }
        else
        {
            bytes.Should().Equal(SimData("buff_b", 3), "a binary file stays binary");
        }

        File.GetLastWriteTimeUtc(other).Should().Be(otherTime, "a SimData with no difference is not written");
        TempFiles(scratch.Root).Should().BeEmpty();
        (await CliRunner.RunAsync("simdata", "check", folder)).ExitCode.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditedTuning_UpdatedAndPacked_GivesAPackageWithNoDifference(bool s4sNames)
    {
        // The workflow of issue 295: an author changes a tuning, updates its SimData, and packs the folder.
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, moodB: 3);
        string folder = scratch.PathOf("work");
        var unpack = s4sNames
            ? await CliRunner.RunAsync("unpack", package, folder, "--use-s4s-filenames")
            : await CliRunner.RunAsync("unpack", package, folder);
        unpack.ExitCode.Should().Be(0);
        string resources = Path.Combine(folder, "resources");
        string tuning = Directory.EnumerateFiles(resources, s4sNames ? "6017E896!00000000!0000000000000002*" : "6017E896_00000000_0000000000000002*").Single();
        string text = await File.ReadAllTextAsync(tuning, Ct);
        await File.WriteAllTextAsync(tuning, text.Replace("<T n=\"mood_weight\">3</T>", "<T n=\"mood_weight\">4</T>", StringComparison.Ordinal), Ct);

        var update = await CliRunner.RunAsync("simdata", "update", folder);
        update.ExitCode.Should().Be(0, update.Err);
        update.Out.Should().Contain("buff_b mood_weight tuning=4 old=3 new=4");

        string packed = scratch.PathOf("packed.package");
        var pack = await CliRunner.RunAsync("pack", folder, packed);
        pack.ExitCode.Should().Be(0, pack.Err);
        var check = await CliRunner.RunAsync("simdata", "check", packed);
        check.ExitCode.Should().Be(0, check.Out + check.Err);
        (await ContentAsync(packed)).Single(r => r.Key == SimDataKey(2)).Data.Should().Equal(SimData("buff_b", 4));
    }

    [Fact]
    public async Task DryRun_OnAFolder_ChangesNoFile()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string folder = scratch.PathOf("work");
        (await CliRunner.RunAsync("unpack", package, folder, "--use-s4s-filenames")).ExitCode.Should().Be(0);
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        var before = files.Select(f => (File.ReadAllBytes(f), File.GetLastWriteTimeUtc(f))).ToList();

        var run = await CliRunner.RunAsync("simdata", "update", folder, "--dry-run");

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().StartWith("would-update ");
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Should().Equal(files);
        for (int i = 0; i < files.Count; i++)
        {
            File.ReadAllBytes(files[i]).Should().Equal(before[i].Item1);
            File.GetLastWriteTimeUtc(files[i]).Should().Be(before[i].Item2);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReferenceGivenAsAName_IsWrittenAsThePlainHash(bool asJson)
    {
        // The new value is the number that is written: the FNV-64 hash of the lower-case name, as the game data holds it.
        using var scratch = new Scratch();
        string tuning = scratch.PathOf("6017E896_00000000_0000000000000002.xml");
        string simData = scratch.PathOf("545AC67A_0017E8F6_0000000000000002.SimData.data");
        await File.WriteAllBytesAsync(tuning, Tuning("buff_b", 2, "<T n=\"slot\">buff_Dust_Clean_FreshNFrisky</T>"), Ct);
        static byte[] Stored(string slot) => SimDataXml.FromXml(Encoding.UTF8.GetBytes($"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="buff_b" schema="Buff" type="Object">
                  <T name="slot">{slot}</T>
                </I>
              </Instances>
              <Schemas>
                <Schema name="Buff" schema_hash="0xDCE584D3">
                  <Columns>
                    <Column name="slot" type="UInt64" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """));
        await File.WriteAllBytesAsync(simData, Stored("5"), Ct);
        string[] json = asJson ? ["--json"] : [];

        var run = await CliRunner.RunAsync(["simdata", "update", tuning, simData, .. json]);

        run.ExitCode.Should().Be(0, run.Err);
        (await File.ReadAllBytesAsync(simData, Ct)).Should().Equal(Stored("3114134875984001044"));
        if (asJson)
        {
            using var doc = JsonDocument.Parse(run.Out);
            var finding = doc.RootElement.GetProperty("findings").EnumerateArray().Should().ContainSingle().Which;
            finding.GetProperty("status").GetString().Should().Be("updated");
            finding.GetProperty("oldValue").GetString().Should().Be("5");
            finding.GetProperty("newValue").GetString().Should().Be("3114134875984001044");
            finding.GetProperty("tuningValue").GetString().Should().Be("buff_Dust_Clean_FreshNFrisky (FNV-64 3114134875984001044)");
            // Loose files: the path of each file, and the key that its name gives.
            finding.GetProperty("source").GetString().Should().Be(simData);
            finding.GetProperty("key").GetString().Should().Be("545AC67A:0017E8F6:0000000000000002");
            finding.GetProperty("tuningSource").GetString().Should().Be(tuning);
            finding.GetProperty("tuningKey").GetString().Should().Be("6017E896:00000000:0000000000000002");
        }
        else
        {
            run.Out.Should().Be($"updated {Q(simData)} buff_b slot tuning=\"buff_Dust_Clean_FreshNFrisky (FNV-64 3114134875984001044)\" old=5 new=3114134875984001044{NL}");
        }
    }

    [Fact]
    public async Task LooseFiles_AreUpdatedInPlace()
    {
        using var scratch = new Scratch();
        string tuning = scratch.PathOf("6017E896_00000000_0000000000000002.xml");
        string simData = scratch.PathOf("545AC67A_0017E8F6_0000000000000002.SimData.data");
        await File.WriteAllBytesAsync(tuning, Tuning("buff_b", 2, Members()), Ct);
        await File.WriteAllBytesAsync(simData, SimData("buff_b", 20), Ct);

        var run = await CliRunner.RunAsync("simdata", "update", tuning, simData);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be($"updated {Q(simData)} buff_b mood_weight tuning=3 old=20 new=3{NL}");
        (await File.ReadAllBytesAsync(simData, Ct)).Should().Equal(SimData("buff_b", 3));
    }

    [Fact]
    public async Task S4sTextFormOfAValue_GivesANote()
    {
        // Sims 4 Studio writes rounded decimals, for example 0.10 where this tool writes 0.1. The rewrite keeps the
        // value and changes the text, and a note says so.
        using var scratch = new Scratch();
        string tuning = scratch.PathOf("6017E896_00000000_0000000000000002.xml");
        string simData = scratch.PathOf("545AC67A!0017E8F6!0000000000000002.buff_b.SimData.xml");
        await File.WriteAllBytesAsync(tuning, Tuning("buff_b", 2, "<T n=\"a\">1</T><T n=\"w\">0.1</T>"), Ct);
        await File.WriteAllTextAsync(simData, """
            <?xml version="1.0" encoding="utf-8"?>
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="buff_b" schema="Buff" type="Object">
                  <T name="a">5</T>
                  <T name="w">0.10</T>
                </I>
              </Instances>
              <Schemas>
                <Schema name="Buff" schema_hash="0xDCE584D3">
                  <Columns>
                    <Column name="a" type="Int32" flags="0x00000000"/>
                    <Column name="w" type="Single" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """, Ct);

        var run = await CliRunner.RunAsync("simdata", "update", tuning, simData);

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain("the file writes 1 value(s) in another text form than this tool");
        var text = await File.ReadAllTextAsync(simData, Ct);
        text.Should().Contain("<T name=\"a\">1</T>").And.Contain("<T name=\"w\">0.1</T>");
    }

    [Fact]
    public async Task FailedWriteInAFolder_SaysWhichFilesChanged()
    {
        if (OperatingSystem.IsWindows())
            Assert.Skip("the test takes the write permission of a folder away");
        using var scratch = new Scratch();
        string a = scratch.PathOf("a");
        string b = scratch.PathOf("b");
        Directory.CreateDirectory(a);
        Directory.CreateDirectory(b);
        foreach (var (folder, instance, name) in new[] { (a, 1UL, "buff_a"), (b, 2UL, "buff_b") })
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, $"6017E896_00000000_{instance:X16}.xml"), Tuning(name, instance, Members()), Ct);
            await File.WriteAllBytesAsync(Path.Combine(folder, $"545AC67A_0017E8F6_{instance:X16}.data"), SimData(name, 20), Ct);
        }

        string fileA = Path.Combine(a, "545AC67A_0017E8F6_0000000000000001.data");
        string fileB = Path.Combine(b, "545AC67A_0017E8F6_0000000000000002.data");
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(b, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var run = await CliRunner.RunAsync("simdata", "update", a, b);

            run.ExitCode.Should().Be(1);
            run.Err.Should().Contain("error: the write failed");
            run.Err.Should().Contain($"note: changed: {Q(fileA)}");
            run.Err.Should().Contain($"note: not changed: {Q(fileB)}");
            run.Err.Should().Contain("Wrote 1 of 2 file(s): the write failed");
            run.Out.Should().Contain($"updated {Q(fileA)}").And.Contain($"would-update {Q(fileB)}");
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(b, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        TempFiles(scratch.Root).Should().BeEmpty();
        (await File.ReadAllBytesAsync(fileB, Ct)).Should().Equal(SimData("buff_b", 20));
    }

    // ---- output forms ----

    [Fact]
    public async Task Json_HasFindingsAndASummary()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch, iconB: "0000000000000abd");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", scratch.PathOf("o.package"), "--json");

        run.ExitCode.Should().Be(1);
        using var doc = JsonDocument.Parse(run.Out);
        var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        findings.Select(f => f.GetProperty("status").GetString()).Should().Equal("would-update", "refused");
        findings[0].GetProperty("source").GetString().Should().Be(package);
        findings[0].GetProperty("key").GetString().Should().Be("545AC67A:0017E8F6:0000000000000002");
        findings[0].GetProperty("tuningSource").GetString().Should().Be(package);
        findings[0].GetProperty("tuningKey").GetString().Should().Be("6017E896:00000000:0000000000000002");
        findings[1].GetProperty("source").GetString().Should().Be(package);
        findings[0].GetProperty("path").GetString().Should().Be("mood_weight");
        findings[0].GetProperty("type").GetString().Should().Be("Int32");
        findings[0].GetProperty("oldValue").GetString().Should().Be("20");
        findings[0].GetProperty("newValue").GetString().Should().Be("3");
        findings[1].GetProperty("reason").GetString().Should().Be("resource-key");
        findings[1].GetProperty("reasonText").GetString().Should().Be("the update does not write a resource key");
        findings[1].GetProperty("tuningValue").GetString().Should().Be("2f7d0004:00000000:0000000000000abd");
        var summary = doc.RootElement.GetProperty("summary");
        summary.GetProperty("complete").GetBoolean().Should().BeTrue();
        summary.GetProperty("simData").GetInt32().Should().Be(2);
        summary.GetProperty("withDifferences").GetInt32().Should().Be(1);
        summary.GetProperty("toUpdate").GetInt32().Should().Be(1);
        summary.GetProperty("cellsToWrite").GetInt32().Should().Be(1);
        summary.GetProperty("refused").GetInt32().Should().Be(1);
        var byReason = summary.GetProperty("refusedByReason");
        byReason.GetProperty("resource-key").GetInt32().Should().Be(1);
        byReason.EnumerateObject().Select(p => p.Name).Should().Equal(
            Enum.GetValues<SimDataRefusalReason>().Select(Commands.SimDataCommand.RefusalName));
        byReason.EnumerateObject().Sum(p => p.Value.GetInt32()).Should().Be(1);
        summary.GetProperty("notJudged").GetInt32().Should().Be(4);
        summary.GetProperty("written").GetString().Should().StartWith("Wrote nothing");
    }

    [Fact]
    public async Task Quoting_OfAValueWithASpace()
    {
        using var scratch = new Scratch();
        var simData = SimDataXml.FromXml(Encoding.UTF8.GetBytes("""
            <SimData version="0x00000101" u="0x00000000">
              <Instances><I name="buff_b" schema="S" type="Object"><T name="s">old text</T></I></Instances>
              <Schemas><Schema name="S" schema_hash="0x00000001"><Columns><Column name="s" type="String" flags="0x00000000"/></Columns></Schema></Schemas>
            </SimData>
            """));
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
        [
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, "<T n=\"s\">new \"text\"</T>".Replace("\"text\"", "&quot;text&quot;", StringComparison.Ordinal))),
            new(SimDataKey(2), simData),
        ]);

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", scratch.PathOf("o.package"));

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be($"updated {Q(Source(package, 2))} buff_b s tuning=\"new \\\"text\\\"\" old=\"old text\" new=\"new \\\"text\\\"\"{NL}");
    }

    [Fact]
    public async Task ProfileFolder_IsHiddenOnStandardError_AndStandardOutputKeepsThePath()
    {
        const string marker = "MARKER";
        using var scratch = new Scratch();
        string profile = scratch.PathOf(OperatingSystem.IsWindows() ? "MARKER_ACCOUNT" : @"MARKER\ACCOUNT");
        Directory.CreateDirectory(profile);
        var redactor = new TS4Tools.Privacy.PathRedactor(profile, null, TS4Tools.Privacy.PathRules.Current);
        var package = await PackageAsync(scratch, iconB: "0000000000000abd", name: Path.Combine(profile, "mod.package"));
        string output = Path.Combine(profile, "out.package");

        var run = await CliRunner.RunAsync(redactor, "simdata", "update", package, package, "--output", output);
        run.ExitCode.Should().Be(2);
        run.Err.Should().NotContain(marker);

        run = await CliRunner.RunAsync(redactor, "simdata", "update", Path.Combine(profile, "none.package"), Path.Combine(profile, "x.txt"));
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("error: ").And.NotContain(marker);

        run = await CliRunner.RunAsync(redactor, "simdata", "update", package, "--output", output, "--partial");
        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("Wrote ").And.NotContain(marker);
        run.Out.Should().Contain(marker, "standard output keeps the path as it is");
    }

    [Fact]
    public async Task RefusalNames_AreTheEnumNamesInKebabCase()
    {
        Commands.SimDataCommand.RefusalName(SimDataRefusalReason.ItemCount).Should().Be("item-count");
        Commands.SimDataCommand.RefusalName(SimDataRefusalReason.GameDoesNotRead).Should().Be("game-does-not-read");
        Commands.SimDataCommand.RefusalName(SimDataRefusalReason.XmlSizeLimit).Should().Be("xml-size-limit");
        Enum.GetValues<SimDataRefusalReason>().Select(Commands.SimDataCommand.RefusalName).Should().OnlyHaveUniqueItems();
        await Task.CompletedTask;
    }

    // ---- JSON on every exit 1 ----

    [Fact]
    public async Task Json_ExistingOutput_StillWritesValidJson()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string output = scratch.PathOf("out.package");
        await File.WriteAllTextAsync(output, "old", Ct);

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--json");

        run.ExitCode.Should().Be(1);
        run.Err.Should().Contain("output package exists");
        using var doc = JsonDocument.Parse(run.Out);
        doc.RootElement.GetProperty("findings").GetArrayLength().Should().Be(0);
        doc.RootElement.GetProperty("summary").GetProperty("complete").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Json_KeyWithNoMatch_StillWritesValidJson()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", scratch.PathOf("o.package"), "--json",
            "--key", "545AC67A:0017E8F6:0000000000000009");

        run.ExitCode.Should().Be(1);
        using var doc = JsonDocument.Parse(run.Out);
        doc.RootElement.GetProperty("summary").GetProperty("complete").GetBoolean().Should().BeFalse();
    }

    [Theory]
    [InlineData(1)] // during the reads: the first SimData of two
    [InlineData(2)] // after the last read, before the write
    public async Task Cancel_BeforeTheWrite_WritesNothing_AndJsonStaysValid(int cancelAfter)
    {
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
        [
            new(new ResourceKey(TuningType, 0, 1), Tuning("buff_a", 1, Members())),
            new(SimDataKey(1), SimData("buff_a", 7)),
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members())),
            new(SimDataKey(2), SimData("buff_b", 20)),
        ]);
        string output = scratch.PathOf("out.package");
        using var cancel = new CancellationTokenSource();
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int reads = 0;

        int code = await CliApp.RunAsync(["simdata", "update", package, "--output", output, "--json"], stdout, stderr,
            TS4Tools.Privacy.PathRedactor.None, AsmTuningCache.None, null, null, cancel.Token,
            afterSimDataRead: _ =>
            {
                if (++reads == cancelAfter)
                    cancel.Cancel();
            });

        code.Should().Be(1);
        stderr.ToString().Should().Contain("cancelled");
        File.Exists(output).Should().BeFalse();
        TempFiles(scratch.Root).Should().BeEmpty();
        using var doc = JsonDocument.Parse(stdout.ToString());
        var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
        findings.Should().HaveCount(cancelAfter, "the findings so far: one cell of each SimData that was read");
        findings.Should().AllSatisfy(f => f.GetProperty("status").GetString().Should().Be("would-update"));
        var summary = doc.RootElement.GetProperty("summary");
        summary.GetProperty("complete").GetBoolean().Should().BeFalse();
        summary.GetProperty("simData").GetInt32().Should().Be(cancelAfter);
    }

    // ---- write safety ----

    [Fact]
    public async Task TwoSimDataWithOneKey_OnlyTheOneThatDiffersIsWritten()
    {
        // The package holds the key two times. The first entry agrees with the tuning, the second does not. The new data
        // must go to the second entry, and the first must stay as it is.
        using var scratch = new Scratch();
        var package = await TestPackages.CreateAsync(scratch.PathOf("p.package"),
        [
            new(new ResourceKey(TuningType, 0, 2), Tuning("buff_b", 2, Members())),
            new(SimDataKey(2), SimData("buff_b", 3)),
            new(SimDataKey(2), SimData("buff_b", 20)),
        ]);
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output);

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().Be($"updated {Q(Source(package, 2))} buff_b mood_weight tuning=3 old=20 new=3{NL}");
        var simData = (await ContentAsync(output)).Where(r => r.Key == SimDataKey(2)).Select(r => r.Data).ToList();
        simData.Should().HaveCount(2);
        simData[0].Should().Equal(SimData("buff_b", 3), "the first entry agreed and is not written");
        simData[1].Should().Equal(SimData("buff_b", 3), "the second entry is updated");
        (await ContentAsync(package)).Where(r => r.Key == SimDataKey(2)).Select(r => r.Data).Last().Should().Equal(SimData("buff_b", 20));
    }

    [Fact]
    public async Task FileThatChangesBeforeTheWrite_IsNotOverwritten()
    {
        using var scratch = new Scratch();
        string tuning = scratch.PathOf("6017E896_00000000_0000000000000002.xml");
        string simData = scratch.PathOf("545AC67A_0017E8F6_0000000000000002.SimData.data");
        await File.WriteAllBytesAsync(tuning, Tuning("buff_b", 2, Members()), Ct);
        await File.WriteAllBytesAsync(simData, SimData("buff_b", 20), Ct);
        byte[] edited = SimData("buff_b", 99);
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        int code = await CliApp.RunAsync(["simdata", "update", tuning, simData], stdout, stderr, TS4Tools.Privacy.PathRedactor.None,
            AsmTuningCache.None, null, null, Ct, beforeSourceCheck: path => File.WriteAllBytes(path, edited));

        code.Should().Be(1);
        stderr.ToString().Should().Contain($"error: the write failed: {Commands.SimDataCommand.Printable(simData)} changed after 'simdata update' read it, so it is not written");
        stderr.ToString().Should().Contain($"note: not changed: {Q(simData)}");
        (await File.ReadAllBytesAsync(simData, Ct)).Should().Equal(edited, "the edit of the other program stays");
        TempFiles(scratch.Root).Should().BeEmpty();
    }

    // ---- a path that does not exist ----

    [Fact]
    public async Task MissingPackage_WithOutput_IsTheErrorOfCheck()
    {
        using var scratch = new Scratch();
        string missing = scratch.PathOf("missing.package");
        string output = scratch.PathOf("o.package");

        var run = await CliRunner.RunAsync("simdata", "update", missing, "--output", output);
        var check = await CliRunner.RunAsync("simdata", "check", missing);

        run.ExitCode.Should().Be(1);
        check.ExitCode.Should().Be(1);
        string line = $"error: {Q(missing)}: path not found";
        check.Err.Should().Contain(line);
        run.Err.Should().Contain(line);
        run.Err.Should().NotContain("--output is for a package");
        run.Err.Should().Contain("Wrote nothing: 1 error(s)");
        run.Err.Should().NotContain("--partial", "--partial cannot write anything");
        File.Exists(output).Should().BeFalse();
    }

    [Theory]
    [InlineData("damaged", false)]
    [InlineData("damaged", true)]
    [InlineData("missing", false)]
    [InlineData("missing", true)]
    public async Task InputError_WithKey_GivesTheErrorOfCheck_AndNotTheKey(string form, bool asJson)
    {
        // A key cannot match an input that was not read, so the run reports the input error, as 'simdata check' does.
        using var scratch = new Scratch();
        string path = form == "damaged" ? await DamagedAsync(scratch, "cut") : scratch.PathOf("missing.package");
        string key = "545AC67A:0017E8F6:0000000000000002";
        string[] json = asJson ? ["--json"] : [];

        var run = await CliRunner.RunAsync(["simdata", "update", path, "--output", scratch.PathOf("o.package"), "--key", key, .. json]);
        var check = await CliRunner.RunAsync(["simdata", "check", path, .. json]);

        run.ExitCode.Should().Be(1);
        run.Err.Should().NotContain("error: --key");
        if (asJson)
        {
            // With --json the error is a finding, with the text of the finding of 'simdata check'. The key gets a
            // warning finding (no input was read, so the key can be in the input).
            using var doc = JsonDocument.Parse(run.Out);
            using var checkDoc = JsonDocument.Parse(check.Out);
            var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
            findings.Should().HaveCount(2);
            findings[1].GetProperty("status").GetString().Should().Be("warning");
            var finding = findings[0];
            finding.GetProperty("status").GetString().Should().Be("error");
            finding.GetProperty("text").GetString().Should()
                .Be(checkDoc.RootElement.GetProperty("findings").EnumerateArray().Single().GetProperty("text").GetString());
            doc.RootElement.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(1);
        }
        else
        {
            string line = check.Err.Split('\n').Single(l => l.StartsWith("error: ", StringComparison.Ordinal)).TrimEnd('\r');
            run.Err.Split('\n').Select(l => l.TrimEnd('\r')).Should().Contain(line);
            run.Err.Should().Contain($"warning: simdata: --key {key} matches no SimData of the inputs that were read.");
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task KeyThatMatchesNothing_WithAnInputError_GetsAWarning(bool partial, bool asJson)
    {
        // An unpack folder that is read, a path that does not exist, a key of the folder and a key with a typo.
        using var scratch = new Scratch();
        string work = scratch.PathOf("work");
        (await CliRunner.RunAsync("unpack", await PackageAsync(scratch), work)).ExitCode.Should().Be(0);
        string missing = scratch.PathOf("missing");
        string typo = "545AC67A:0017E8F6:00000000000000FF";
        string[] extra = [.. (partial ? new[] { "--partial" } : []), .. (asJson ? new[] { "--json" } : [])];

        var run = await CliRunner.RunAsync(["simdata", "update", work, missing, "--key", $"545AC67A:0017E8F6:0000000000000002,{typo}", .. extra]);

        run.ExitCode.Should().Be(1, "the input error stays the cause");
        string text = $"--key {typo} matches no SimData of the inputs that were read. An input was not read, so the key can be in that input";
        run.Err.Should().NotContain("error: --key");
        string simData = Directory.EnumerateFiles(Path.Combine(work, "resources"), "545AC67A_0017E8F6_0000000000000002*").Single();
        if (partial)
            (await File.ReadAllBytesAsync(simData, Ct)).Should().Equal(SimData("buff_b", 3), "--partial writes the SimData that was read");
        else
            (await File.ReadAllBytesAsync(simData, Ct)).Should().Equal(SimData("buff_b", 20));
        if (asJson)
        {
            using var doc = JsonDocument.Parse(run.Out);
            var findings = doc.RootElement.GetProperty("findings").EnumerateArray().ToList();
            findings.Should().ContainSingle(f => f.GetProperty("status").GetString() == "error");
            var warning = findings.Should().ContainSingle(f => f.GetProperty("status").GetString() == "warning").Which;
            warning.TryGetProperty("source", out _).Should().BeFalse("the warning names no path");
            warning.GetProperty("option").GetString().Should().Be("--key");
            warning.GetProperty("keys").EnumerateArray().Select(k => k.GetString()).Should().Equal(typo);
            warning.GetProperty("text").GetString().Should().Be(text);
            doc.RootElement.GetProperty("summary").GetProperty("warnings").GetInt32().Should().Be(1);
            doc.RootElement.GetProperty("summary").GetProperty("errors").GetInt32().Should().Be(1);
        }
        else
        {
            run.Err.Should().Contain($"warning: simdata: {text}{NL}");
            run.Err.Should().Contain("errors: 1, warnings: 1");
        }
    }

    [Fact]
    public async Task Key_WithNoDifference_SaysThatOnlyTheSelectedSimDataWereRead()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch); // buff_b differs, buff_a agrees
        string output = scratch.PathOf("out.package");

        var run = await CliRunner.RunAsync("simdata", "update", package, "--output", output, "--key", "545AC67A:0017E8F6:0000000000000001");

        run.ExitCode.Should().Be(0, run.Err);
        run.Err.Should().Contain($"Wrote {P(output)}: a copy, no selected SimData needed an update (--key: the other SimData were not read)");
    }

    [Fact]
    public async Task Json_WithAStandardOutputThatFails_StillSaysOnStandardErrorWhatWasWritten()
    {
        using var scratch = new Scratch();
        var package = await PackageAsync(scratch);
        string output = scratch.PathOf("out.package");
        using var stdout = new FailingWriter();
        using var stderr = new StringWriter();

        int code = await CliApp.RunAsync(["simdata", "update", package, "--output", output, "--json"], stdout, stderr,
            TS4Tools.Privacy.PathRedactor.None, AsmTuningCache.None, null, null, Ct);

        code.Should().Be(1);
        File.Exists(output).Should().BeTrue("the output was written before the JSON");
        stderr.ToString().Should().Contain($"Wrote {P(output)} with 1 updated SimData resource(s)");
    }

    private sealed class FailingWriter : StringWriter
    {
        public override void Write(char value) => throw new IOException("No space left on device");

        public override void Write(string? value) => throw new IOException("No space left on device");

        public override void Write(char[] buffer, int index, int count) => throw new IOException("No space left on device");
    }

    [Fact]
    public async Task Help_KeepsTheSentencesOfKeyAndOfAReferenceNameInOrder()
    {
        // The help text with each run of white space as one space, so that the test does not depend on the line breaks.
        var help = await CliRunner.RunAsync("simdata", "--help");
        string text = string.Join(' ', help.Out.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        // "then" refers to the keys, so the sentence comes directly after them (review cycle 2, round 4).
        text.Should().Contain("Update only the SimData with these keys (any key form of the tool). A SimData that an author "
            + "changed on purpose then stays as it is. A key that matches no SimData");
        // The rule of a text with the form of a number is wider than int(): the help does not say what int() reads.
        text.Should().NotContain("int() reads or can read").And.Contain("a rule wider than Python's int() on purpose")
            .And.Contain("say to write the instance number of the resource in plain decimal digits in the tuning")
            .And.Contain("A text gets the sentence of the first rule that it meets, in this order: one that starts with 0x")
            .And.Contain("So ' +5' gets the sentence of the form of a number, not the white space sentence.")
            .And.Contain("out-of-range, a number in another form and white space give no such step.")
            .And.NotContain("the game keeps it");
    }

    [Fact]
    public async Task EveryRefusalCode_IsPinned_AndIsInTheHelpAndTheGuide()
    {
        // The codes are a contract of the CLI: a rename of an enum member must not change them, and each needs a line
        // in the help and a row in the table of the guide.
        string[] codes =
        [
            "item-count", "item-order", "variant-option", "resource-key", "float-vector", "moved-list", "unsupported-value",
            "unreadable-value", "game-does-not-read", "form-not-written", "out-of-range", "instance-name",
            "two-differences", "xml-size-limit", "not-exact",
        ];
        Enum.GetValues<SimDataRefusalReason>().Select(Commands.SimDataCommand.RefusalName).Should().Equal(codes);

        var help = await CliRunner.RunAsync("simdata", "--help");
        foreach (string code in codes)
            help.Out.Should().MatchRegex($@"(?m)^\s+{Regex.Escape(code)}\s+\S", $"the help lists {code}");

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln")))
            dir = dir.Parent;
        Assert.SkipWhen(dir is null, "the repository is not above the test folder");
        string guide = await File.ReadAllTextAsync(Path.Combine(dir!.FullName, "docs", "agent-guide.md"), Ct);
        string section = guide[guide.IndexOf("### simdata update", StringComparison.Ordinal)..];
        foreach (string code in codes)
            section.Should().Contain($"| `{code}` |", $"the guide has a row for {code}");
    }

    // ---- the game ----

    private const string GamePath = "/mnt/ai/SteamLibrary/steamapps/common/The Sims 4";

    private static string GameRoot =>
        Environment.GetEnvironmentVariable("TS4TOOLS_GAME_DIR") is { Length: > 0 } configured ? configured : GamePath;

    [Fact]
    public async Task GamePackage_WithAPlantedChange_GetsItsBytesBack()
    {
        // A small package (338 KB in December 2026) with 209 SimData and the combined tuning of their instances.
        string game = Path.Combine(GameRoot, "Delta", "SP22", "SimulationPreload.package");
        Assert.SkipUnless(File.Exists(game), "the game (Delta/SP22) is not installed");
        using var scratch = new Scratch();
        string copy = scratch.PathOf("game.package");
        File.Copy(game, copy);
        File.SetAttributes(copy, FileAttributes.Normal);

        // Find a SimData of the copy and a Boolean of it whose flip the check finds as the only difference.
        ResourceKey? plantedKey = null;
        byte[]? original = null, planted = null;
        await using (var package = await DbpfPackage.OpenAsync(copy, readWrite: true, cancellationToken: Ct))
        {
            var combinedEntry = package.Resources.First(e => e.Key.ResourceType == SimDataCheckInput.CombinedTuningTypeId);
            var combined = TuningXml.ReadCombined(new CombinedTuningResource(combinedEntry.Key,
                await package.GetResourceDataAsync(combinedEntry, Ct)));
            foreach (var entry in package.Resources.Where(e => e.Key.ResourceType == SimDataTuningCheck.SimDataTypeId).Take(400))
            {
                if (!combined.Instances.TryGetValue(entry.Key.Instance, out var instances))
                    continue;
                var tuning = instances.Where(i => i.InstanceType is { } t && Fnv24(t) == entry.Key.ResourceGroup).Take(1).ToList();
                if (tuning.Count == 0)
                    continue;
                var data = (await package.GetResourceDataAsync(entry, Ct)).ToArray();
                if (SimDataTuningCheck.Compare(tuning, data, "game").Counts is not { Differ: 0, Agree: > 1 })
                    continue;
                var xml = XDocument.Parse(Encoding.UTF8.GetString(SimDataXml.ToXml(data)));
                foreach (var t in xml.Root!.Element("Instances")!.Elements("I").Elements("T").Where(t => t.Value is "0" or "1"))
                {
                    t.Value = t.Value == "1" ? "0" : "1";
                    byte[] changed;
                    try
                    {
                        changed = SimDataXml.FromXml(Encoding.UTF8.GetBytes(xml.ToString()));
                    }
                    catch (ResourceFormatException)
                    {
                        t.Value = t.Value == "1" ? "0" : "1";
                        continue;
                    }

                    if (SimDataTuningCheck.Compare(tuning, changed, "game").Counts.Differ == 1)
                    {
                        (plantedKey, original, planted) = (entry.Key, data, changed);
                        break;
                    }

                    t.Value = t.Value == "1" ? "0" : "1";
                }

                if (plantedKey is not null)
                {
                    package.ReplaceResource(entry, planted!);
                    await package.SaveAsync(Ct);
                    break;
                }
            }
        }

        Assert.SkipWhen(plantedKey is null, "no Boolean of a SimData of the package can be planted");
        string output = scratch.PathOf("out.package");
        var run = await CliRunner.RunAsync("simdata", "update", copy, "--output", output, "--key", KeyFormat.Compact(plantedKey!.Value));

        run.ExitCode.Should().Be(0, run.Err);
        run.Out.Should().StartWith("updated ");
        (await ContentAsync(output)).Single(r => r.Key == plantedKey).Data.Should().Equal(original!);
    }

    private static uint Fnv24(string text)
    {
        uint h = FnvHash.Fnv32(Encoding.UTF8.GetBytes(text.ToLowerInvariant()));
        return (h >> 24) ^ (h & 0xFFFFFF);
    }
}
