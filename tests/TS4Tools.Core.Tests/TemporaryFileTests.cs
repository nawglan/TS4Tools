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
    public void Beside_IsAShortNameInTheFolderOfTheOutput_NotBuiltFromItsName()
    {
        string output = Path.Combine(_dir, new string('n', 247) + ".package");

        string temp = TemporaryFile.Beside(output);

        Path.GetDirectoryName(temp).Should().Be(_dir);
        Path.GetFileName(temp).Should().MatchRegex("^\\.ts4tools-[0-9a-f]{8}\\.tmp$");
        TemporaryFile.Beside(output).Should().NotBe(temp, "each name is new");
        Directory.GetFiles(_dir).Should().BeEmpty("the name is not created");
    }

    [Fact]
    public void Beside_ARelativePath_GivesAFullPath()
    {
        Path.IsPathFullyQualified(TemporaryFile.Beside("x.package")).Should().BeTrue();
    }

    [Fact]
    public async Task SaveAs_AndSave_ToANameOf255Bytes_Work()
    {
        // 0.5.0 wrote to "<name>.tmp-xxxxxxxx", 13 bytes longer than the name, which failed from 243 bytes.
        string path = Path.Combine(_dir, new string('p', 247) + ".package");
        Path.GetFileName(path).Length.Should().Be(255);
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
}
