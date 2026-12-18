using AwesomeAssertions;
using TS4Tools.IO;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

public sealed class TemporaryFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ts4tools-tempname-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Beside_AShortName_IsTheNameOfRelease050()
    {
        string temp = TemporaryFile.Beside(Path.Combine(_dir, "mod.package"));

        Path.GetDirectoryName(temp).Should().Be(_dir);
        Path.GetFileName(temp).Should().MatchRegex("^mod\\.package\\.tmp-[0-9a-f]{8}$");
        Directory.GetFiles(_dir).Should().BeEmpty("the name is not created");
    }

    [Fact]
    public void Beside_ARelativePath_GivesAFullPath()
    {
        Path.IsPathFullyQualified(TemporaryFile.Beside("x.package")).Should().BeTrue();
    }

    [Theory]
    [InlineData(242, 242)]
    [InlineData(243, 242)]
    [InlineData(255, 242)]
    public void Beside_ALongName_IsCutTo255Bytes(int length, int kept)
    {
        string name = new('n', length);

        string temp = Path.GetFileName(TemporaryFile.Beside(Path.Combine(_dir, name)));

        temp.Should().MatchRegex($"^n{{{kept}}}\\.tmp-[0-9a-f]{{8}}$");
    }

    [Fact]
    public void Cut_NeverSplitsAUtf8SequenceOrASurrogatePair()
    {
        // 'é' has 2 bytes and the emoji 4 (a surrogate pair): 241 bytes, then one character that does not fit.
        string name = new string('é', 120) + "x" + "😀" + "tail";

        string cut = TemporaryFile.Cut(name, 242);

        cut.Should().Be(new string('é', 120) + "x");
        Encoding.UTF8.GetByteCount(cut).Should().BeLessThanOrEqualTo(242);
        TemporaryFile.Cut(new string('é', 100) + "😀", 204).Should().Be(new string('é', 100) + "😀");
        TemporaryFile.Cut(new string('é', 100) + "😀", 203).Should().Be(new string('é', 100));
    }

    [Fact]
    public void CreateBeside_GivesTheOnlyOpenOfANewFile()
    {
        string temp;
        using (var stream = TemporaryFile.CreateBeside(Path.Combine(_dir, "out.package")))
        {
            temp = stream.Name;
            Path.GetFileName(temp).Should().StartWith("out.package.tmp-");
            stream.Length.Should().Be(0);
            // FileShare.None: no second open of the file while the stream is open.
            var second = () => new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            second.Should().Throw<IOException>();
        }

        TemporaryFile.TryDelete(temp);
        Directory.GetFiles(_dir).Should().BeEmpty();
    }

    [Fact]
    public void CreateBeside_APlantedLinkAtTheName_IsNotWrittenThrough()
    {
        string victim = Path.Combine(_dir, "victim.txt");
        File.WriteAllText(victim, "keep");
        string planted = Path.Combine(_dir, "out.package.tmp-planted");
        FileSystemTestSetups.CreateFileLinkOrSkip(planted, victim);
        int calls = 0;

        using (var stream = TemporaryFile.CreateBeside(Path.Combine(_dir, "out.package"), FileAccess.Write,
                   FileOptions.None, null, _ => ++calls == 1 ? planted : Path.Combine(_dir, "out.package.tmp-fresh")))
        {
            stream.Name.Should().Be(Path.Combine(_dir, "out.package.tmp-fresh"));
            stream.Write([1, 2, 3]);
        }

        File.ReadAllText(victim).Should().Be("keep");
        new FileInfo(planted).LinkTarget.Should().Be(victim, "the link stays as it was");
    }

    [Fact]
    public void CreateBeside_OnlyTakenNames_Throws_AndWritesNothing()
    {
        string victim = Path.Combine(_dir, "victim.txt");
        File.WriteAllText(victim, "keep");
        string planted = Path.Combine(_dir, "out.package.tmp-planted");
        FileSystemTestSetups.CreateFileLinkOrSkip(planted, victim);

        var create = () => TemporaryFile.CreateBeside(Path.Combine(_dir, "out.package"), FileAccess.Write,
            FileOptions.None, null, _ => planted);

        create.Should().Throw<IOException>();
        File.ReadAllText(victim).Should().Be("keep");
    }

    [Fact]
    public async Task SaveAs_AndSave_ToANameOf255Bytes_Work()
    {
        // 0.5.0 wrote to "<name>.tmp-xxxxxxxx", 13 bytes longer than the name, which failed from 243 bytes.
        string path = FileSystemTestSetups.LongNameOrSkip(_dir, new string('p', 247) + ".package");
        var key = new ResourceKey(0x220557DA, 0, 1);

        await using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(key, new byte[] { 1, 2, 3 });
            await package.SaveAsAsync(path, TestContext.Current.CancellationToken);
        }

        await using (var package = await DbpfPackage.OpenAsync(path, readWrite: true, TestContext.Current.CancellationToken))
        {
            package.ReplaceResource(package.Find(key)!, new byte[] { 4, 5 });
            await package.SaveAsync(TestContext.Current.CancellationToken);
        }

        await using (var package = await DbpfPackage.OpenAsync(path, cancellationToken: TestContext.Current.CancellationToken))
            (await package.GetResourceDataAsync(package.Find(key)!, TestContext.Current.CancellationToken)).ToArray().Should().Equal(4, 5);
        Directory.GetFiles(_dir).Should().Equal(path);
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private UnixFileMode PlainMode()
    {
        string probe = Path.Combine(_dir, "plain-probe");
        using (File.Create(probe))
        {
        }
        var mode = File.GetUnixFileMode(probe);
        File.Delete(probe);
        return mode;
    }

    [Fact]
    public void CreateBeside_IsPrivate_AndSetFinalModeGivesThePlainOrTheExactMode()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("a Unix mode");
            return;
        }
        var plain = PlainMode();
        const UnixFileMode Open = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead
            | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;

        using (var first = TemporaryFile.CreateBeside(Path.Combine(_dir, "a.package")))
        using (var second = TemporaryFile.CreateBeside(Path.Combine(_dir, "b.package")))
        {
            File.GetUnixFileMode(first.SafeFileHandle).Should().Be(TemporaryFile.PrivateMode);
            TemporaryFile.SetFinalMode(first);
            File.GetUnixFileMode(first.SafeFileHandle).Should().Be(plain);
            TemporaryFile.SetFinalMode(second, Open);
            File.GetUnixFileMode(second.SafeFileHandle).Should().Be(Open, "an exact mode is not changed by the umask");
            TemporaryFile.TryDelete(first.Name);
            TemporaryFile.TryDelete(second.Name);
        }

        Directory.GetFiles(_dir).Should().BeEmpty("the probe is gone");
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task Save_KeepsTheModeOfThePackage_AndItsTemporaryFileIsPrivate_SaveAsGivesThePlainMode()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("a Unix mode");
            return;
        }
        var plain = PlainMode();
        const UnixFileMode Mode640 = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
        string path = Path.Combine(_dir, "p.package");
        string other = Path.Combine(_dir, "other.package");
        var key = new ResourceKey(0x220557DA, 0, 1);
        await using (var package = DbpfPackage.CreateNew())
        {
            package.AddResource(key, new byte[] { 1, 2, 3 });
            await package.SaveAsAsync(path, TestContext.Current.CancellationToken);
        }
        File.GetUnixFileMode(path).Should().Be(plain, "a new file of SaveAsAsync has the mode of a plain create");
        File.SetUnixFileMode(path, Mode640);
        File.WriteAllBytes(other, [0]);
        File.SetUnixFileMode(other, Mode640);

        UnixFileMode[] during = [];
        await using (var package = await DbpfPackage.OpenAsync(path, readWrite: true, TestContext.Current.CancellationToken))
        {
            package.ReplaceResource(package.Find(key)!, new byte[] { 4, 5 });
            package.BeforeOverwriteForTesting = () =>
                during = [.. Directory.GetFiles(_dir, "*.tmp-*").Select(f => File.GetUnixFileMode(f))];
            await package.SaveAsync(TestContext.Current.CancellationToken);
            package.BeforeOverwriteForTesting = null;
            await package.SaveAsAsync(other, TestContext.Current.CancellationToken);
        }

        during.Should().Equal(TemporaryFile.PrivateMode);
        File.GetUnixFileMode(path).Should().Be(Mode640, "a save in place keeps the mode of the package");
        File.GetUnixFileMode(other).Should().Be(plain, "SaveAsAsync replaces a file with a new one of the plain mode");
    }
}
