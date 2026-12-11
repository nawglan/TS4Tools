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
        stamp.TakenUtcTicks.Should().BeGreaterThan(0);
        FileStamp.Of(Path.Combine(_dir, "missing.xml")).Should().BeNull();
    }

    [Fact]
    public void Equality_IgnoresTheMomentTheStampWasTaken()
    {
        var a = new FileStamp(5, 100) { TakenUtcTicks = 1 };
        var b = new FileStamp(5, 100) { TakenUtcTicks = 999999 };
        a.Equals(b).Should().BeTrue();
        (a == b).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
        a.Equals(new FileStamp(6, 100)).Should().BeFalse();
        a.Equals(new FileStamp(5, 101)).Should().BeFalse();
    }

    [Fact]
    public void IsSettled_IsFalseForAFileWrittenNow_AndTrueForAnOldFile()
    {
        string path = Path.Combine(_dir, "a.xml");
        File.WriteAllText(path, "x");
        FileStamp.Of(path)!.Value.IsSettled.Should().BeFalse();
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        FileStamp.Of(path)!.Value.IsSettled.Should().BeTrue();
    }
}
