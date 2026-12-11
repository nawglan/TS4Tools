using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests for <see cref="DbpfPackage.IndexFileStamp"/> and <see cref="DbpfPackage.ReadFileStamp"/>. Legacy has no
/// counterpart: a cache that describes the package file needs them.
/// </summary>
public sealed class DbpfPackageFileStampTests : IDisposable
{
    private static readonly ResourceKey Key1 = new(0x220557DA, 0, 1);
    private static readonly ResourceKey Key2 = new(0x220557DA, 0, 2);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ts4tools-index-stamp-" + Guid.NewGuid().ToString("N"));

    public DbpfPackageFileStampTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A temp folder that stays is not a failure of the test.
        }
    }

    private async Task<string> MakeAsync(string name = "a.package")
    {
        string path = Path.Combine(_dir, name);
        using var package = DbpfPackage.CreateNew();
        package.AddResource(Key1, new byte[] { 1, 2, 3, 4 });
        package.AddResource(Key2, new byte[] { 5, 6 });
        await package.SaveAsAsync(path);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        return path;
    }

    [Fact]
    public async Task IndexFileStamp_EqualsTheStampOfTheFile_AfterOpen()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);

        package.IndexFileStamp.Should().NotBeNull();
        package.IndexFileStamp!.Value.Equals(FileStamp.Of(path)!.Value).Should().BeTrue();
        package.ReadFileStamp()!.Value.Equals(package.IndexFileStamp.Value).Should().BeTrue();
    }

    [Fact]
    public async Task IndexFileStamp_IsNull_ForAPackageWithoutAFile()
    {
        using var created = DbpfPackage.CreateNew();
        created.IndexFileStamp.Should().BeNull();
        created.ReadFileStamp().Should().BeNull();

        string path = await MakeAsync();
        using var memory = await DbpfPackage.OpenAsync(new MemoryStream(await File.ReadAllBytesAsync(path)));
        memory.IndexFileStamp.Should().BeNull();
        memory.ReadFileStamp().Should().BeNull();
    }

    [Fact]
    public async Task IndexFileStamp_AfterSave_HasTheNewLengthAndWriteTime_AndEqualsReadFileStamp()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        var before = package.IndexFileStamp!.Value;

        package.AddResource(new ResourceKey(0x220557DA, 0, 3), new byte[500]);
        await package.SaveAsync();

        var after = package.IndexFileStamp;
        after.Should().NotBeNull();
        after!.Value.Length.Should().NotBe(before.Length);
        after.Value.Length.Should().Be(new FileInfo(path).Length);
        after.Value.WriteTimeUtcTicks.Should().NotBe(before.WriteTimeUtcTicks);
        after.Value.Equals(package.ReadFileStamp()!.Value).Should().BeTrue();
        after.Value.Equals(FileStamp.Of(path)!.Value).Should().BeTrue();
    }

    [Fact]
    public async Task ReadFileStamp_IsNull_AfterThePackageIsDisposed()
    {
        string path = await MakeAsync();
        var package = await DbpfPackage.OpenAsync(path);
        package.ReadFileStamp().Should().NotBeNull();
        await package.DisposeAsync();
        package.ReadFileStamp().Should().BeNull();
    }

    [Fact]
    public async Task ReadFileStamp_FollowsTheOpenFile_WhenAnotherFileIsMovedOverThePath()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A file that is open cannot be replaced on Windows.");
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        string copy = path + ".copy";
        File.Copy(path, copy);
        File.AppendAllText(copy, "x");
        File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddHours(-2));
        File.Move(copy, path, overwrite: true);

        package.ReadFileStamp()!.Value.Equals(package.IndexFileStamp!.Value).Should().BeTrue();
        FileStamp.Of(path)!.Value.Equals(package.IndexFileStamp.Value).Should().BeFalse();
    }

    [Fact]
    public async Task ReadFileStamp_Differs_WhenAnotherStreamChangedTheFileInPlace()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        await using (var other = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            other.WriteByte(1);

        package.ReadFileStamp()!.Value.Equals(package.IndexFileStamp!.Value).Should().BeFalse();
    }

    [Fact]
    public async Task AResource_CanBeRead_AfterIndexFileStampWasRead()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        _ = package.IndexFileStamp;
        _ = package.ReadFileStamp();

        var data = await package.GetResourceDataAsync(package.Find(Key1)!);

        data.ToArray().Should().Equal(1, 2, 3, 4);
    }
}
