using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests for <see cref="DbpfPackage.IndexFileStamp"/>, <see cref="DbpfPackage.ReadFileStamp"/> and <see cref="DbpfPackage.TrustedFileStamp"/>. Legacy has no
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

    private async Task<string> MakeAsync(string name = "a.package", bool setBack = true)
    {
        string path = Path.Combine(_dir, name);
        using var package = DbpfPackage.CreateNew();
        package.AddResource(Key1, new byte[] { 1, 2, 3, 4 });
        package.AddResource(Key2, new byte[] { 5, 6 });
        await package.SaveAsAsync(path);
        if (setBack)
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

    private static readonly TimeSpan SlowWait = FileStamp.SettleTime + TimeSpan.FromMilliseconds(300);

    [Fact]
    public async Task TrustedFileStamp_IsNull_ForAPackageWithoutAFile()
    {
        using var created = DbpfPackage.CreateNew();
        created.TrustedFileStamp().Should().BeNull();

        string path = await MakeAsync();
        using var memory = await DbpfPackage.OpenAsync(new MemoryStream(await File.ReadAllBytesAsync(path)));
        memory.TrustedFileStamp().Should().BeNull();
    }

    [Fact]
    public async Task TrustedFileStamp_GivesTheStamp_ForAPackageWhoseFileIsAnHourOld()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);

        package.TrustedFileStamp().Should().Be(FileStamp.Of(path));
        package.TrustedFileStamp().Should().Be(FileStamp.Of(path)); // a second call (no new read of the index)
    }

    [Fact]
    public async Task TrustedFileStamp_IsNull_ForAPackageOpenedRightAfterItsFileWasWritten()
    {
        string path = await MakeAsync(setBack: false);
        await using var package = await DbpfPackage.OpenAsync(path);

        var stamp = package.TrustedFileStamp();
        bool fresh = SlowMachine.StillFresh(path);

        if (fresh)
            stamp.Should().BeNull();
        else
            SlowMachine.SkipPart("the check that the stamp is null");
    }

    [Fact]
    public async Task TrustedFileStamp_IsNull_WhenAnotherStreamChangedTheFileInPlace()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        package.TrustedFileStamp().Should().NotBeNull();
        await using (var other = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            other.WriteByte(1);

        package.TrustedFileStamp().Should().BeNull();
    }

    [Fact]
    public async Task TrustedFileStamp_IsNull_WhenAnotherFileWasMovedOverThePath()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "A file that is open cannot be replaced on Windows.");
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        string copy = path + ".copy";
        File.Copy(path, copy);
        File.AppendAllText(copy, "x");
        File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddHours(-2));
        File.Move(copy, path, overwrite: true);

        package.TrustedFileStamp().Should().BeNull();
    }

    [Fact]
    public async Task TrustedFileStamp_StillGivesTheStamp_WhenTheWriteTimeIsSetToTheSameValue()
    {
        // Setting the write time to the value it has changes nothing in the stamp.
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path);
        var stamp = FileStamp.Of(path)!.Value;
        File.SetLastWriteTimeUtc(path, new DateTime(stamp.WriteTimeUtcTicks, DateTimeKind.Utc));

        package.TrustedFileStamp().Should().Be(stamp);
    }

    [Fact]
    public async Task TrustedFileStamp_IsNull_AfterDispose()
    {
        string path = await MakeAsync();
        var package = await DbpfPackage.OpenAsync(path);
        package.TrustedFileStamp().Should().NotBeNull();
        await package.DisposeAsync();

        package.TrustedFileStamp().Should().BeNull();
    }

    // Slow on purpose: the stamp of a file that was written less than FileStamp.SettleTime ago is not trusted, and
    // the only way to see it become trusted is to let real time pass (the write time of a file is set by the
    // system at the save, a test cannot move it back without making the stamp differ).
    [Fact]
    public async Task TrustedFileStamp_AfterSaveToItsFile_IsNullAtOnce_AndGivesTheStampOnceTheFileIsSettled()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        package.TrustedFileStamp().Should().NotBeNull();

        package.AddResource(new ResourceKey(0x220557DA, 0, 3), new byte[500]);
        await package.SaveAsync();
        var atOnce = package.TrustedFileStamp();
        bool fresh = SlowMachine.StillFresh(path);
        if (fresh)
            atOnce.Should().BeNull();

        await Task.Delay(SlowWait);

        package.TrustedFileStamp().Should().Be(FileStamp.Of(path));
        package.TrustedFileStamp().Should().Be(FileStamp.Of(path));
        if (!fresh)
            SlowMachine.SkipPart("the check that the stamp is null right after the save");
    }

    // Slow on purpose, like the test above. The case is a file system that does not move the write time while the
    // writing handle is open: the write time after the save is then not later than the one before it, so the stamp
    // of the saved file could be the one that the package took before. A test makes it happen on any file system: it
    // sets the write time one hour ahead, and the save then writes "now", which is earlier than that.
    [Fact]
    public async Task TrustedFileStamp_AfterASaveThatDidNotMoveTheWriteTimeForward_StaysNull_UntilAPackageIsOpenedAgain()
    {
        string path = await MakeAsync();
        await using var package = await DbpfPackage.OpenAsync(path, readWrite: true);
        package.TrustedFileStamp().Should().NotBeNull();
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(1));

        package.AddResource(new ResourceKey(0x220557DA, 0, 3), new byte[500]);
        await package.SaveAsync();

        package.TrustedFileStamp().Should().BeNull("the write time did not move forward at the save");
        await Task.Delay(SlowWait);
        package.TrustedFileStamp().Should().BeNull("a wait does not prove the index of a file that did not change its write time");
        package.TrustedFileStamp().Should().BeNull();

        await using var again = await DbpfPackage.OpenAsync(path);
        again.TrustedFileStamp().Should().Be(FileStamp.Of(path), "a package opened after the settle time reads the file anew");
    }

    // Slow for the same reason: the package is opened less than SettleTime after the write, so the index is not
    // proven, and the test waits until the file is settled.
    [Fact]
    public async Task TrustedFileStamp_IsNullForGood_WhenTheIndexOfAnUnsettledFileWasChangedAndTheWriteTimeSetBack()
    {
        string path = await MakeAsync(setBack: false);
        await using var package = await DbpfPackage.OpenAsync(path);
        bool fresh = SlowMachine.StillFresh(path); // the index must have been read before the file settled
        var stamp = FileStamp.Of(path)!.Value;
        int indexPosition = package.HeaderIndexPosition;
        int indexSize = package.HeaderIndexSize;
        indexSize.Should().BeGreaterThan(0);

        FlipByteThroughAnotherStream(path, indexPosition + indexSize - 1, stamp);
        FileStamp.Of(path)!.Value.Should().Be(stamp); // same length, same write time: the stamp alone cannot tell

        await Task.Delay(SlowWait);

        if (fresh)
        {
            package.TrustedFileStamp().Should().BeNull();
            package.TrustedFileStamp().Should().BeNull();
        }
        else
        {
            SlowMachine.SkipPart("the check that the stamp stays null (the index was read after the file settled)");
        }
    }

    // The hash covers the header and the index only. A changed byte in the data of a resource leaves the index as
    // it is, so the package gives the stamp: this is by design (the cache describes the index and what the
    // wrappers parsed from the resources that it read through this package, not the data bytes of the file).
    [Fact]
    public async Task TrustedFileStamp_GivesTheStamp_WhenOnlyTheDataOfAResourceWasChangedAndTheWriteTimeSetBack()
    {
        string path = await MakeAsync(setBack: false);
        await using var package = await DbpfPackage.OpenAsync(path);
        bool fresh = SlowMachine.StillFresh(path); // the index must have been read before the file settled
        var stamp = FileStamp.Of(path)!.Value;
        package.HeaderIndexPosition.Should().BeGreaterThan(96);

        FlipByteThroughAnotherStream(path, 96, stamp); // the first data byte, which lies before the index

        await Task.Delay(SlowWait);

        if (fresh)
            package.TrustedFileStamp().Should().Be(stamp);
        else
            SlowMachine.SkipPart("the check that the stamp comes back (the index was read after the file settled)");
    }

    private static void FlipByteThroughAnotherStream(string path, long position, FileStamp stamp)
    {
        using (var other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            other.Position = position;
            int value = other.ReadByte();
            other.Position = position;
            other.WriteByte((byte)(value ^ 0xFF));
        }
        File.SetLastWriteTimeUtc(path, new DateTime(stamp.WriteTimeUtcTicks, DateTimeKind.Utc));
    }
}
