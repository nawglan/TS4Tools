using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests for <see cref="FileStamp"/>. Legacy has no counterpart (it keeps nothing about a file between two runs).
/// </summary>
public sealed class FileStampTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ts4tools-stamp-" + Guid.NewGuid().ToString("N"));

    public FileStampTests() => Directory.CreateDirectory(_dir);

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

    [Fact]
    public void Of_GivesLengthAndWriteTime_AndNullForAMissingFile()
    {
        string path = Path.Combine(_dir, "a.xml");
        File.WriteAllText(path, "12345");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));

        var stamp = FileStamp.Of(path)!.Value;

        stamp.Length.Should().Be(5);
        stamp.WriteTimeUtcTicks.Should().Be(File.GetLastWriteTimeUtc(path).Ticks);
        FileStamp.Of(Path.Combine(_dir, "missing.xml")).Should().BeNull();
    }

    [Fact]
    public void Equality_IsByLengthAndWriteTime()
    {
        var a = new FileStamp(5, 100);
        a.Equals(new FileStamp(5, 100)).Should().BeTrue();
        (a == new FileStamp(5, 100)).Should().BeTrue();
        a.GetHashCode().Should().Be(new FileStamp(5, 100).GetHashCode());
        a.Equals(new FileStamp(6, 100)).Should().BeFalse();
        a.Equals(new FileStamp(5, 101)).Should().BeFalse();
        (a != new FileStamp(5, 101)).Should().BeTrue();
    }

    [Fact]
    public void IsSettledAt_IsFalseOneTickBeforeTheSettleTime_AndTrueAtIt()
    {
        var written = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var stamp = new FileStamp(1, written.Ticks);
        var settled = written + FileStamp.SettleTime;

        stamp.IsSettledAt(settled.AddTicks(-1)).Should().BeFalse();
        stamp.IsSettledAt(settled).Should().BeTrue();
        stamp.IsSettledAt(settled.AddTicks(1)).Should().BeTrue();
        stamp.IsSettledAt(written).Should().BeFalse();
    }

    [Fact]
    public void IsSettledAt_IsFalseForAFileWrittenNow_AndTrueForAnOldFile()
    {
        string path = Path.Combine(_dir, "a.xml");
        File.WriteAllText(path, "x");
        FileStamp.Of(path)!.Value.IsSettledAt(DateTime.UtcNow).Should().BeFalse();
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        FileStamp.Of(path)!.Value.IsSettledAt(DateTime.UtcNow).Should().BeTrue();
    }
}
