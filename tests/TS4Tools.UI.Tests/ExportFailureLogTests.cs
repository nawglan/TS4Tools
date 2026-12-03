using AwesomeAssertions;
using TS4Tools.UI.ViewModels;
using Xunit;
using ExportFailureLog = TS4Tools.UI.ViewModels.MainWindowViewModel.ExportFailureLog;
using ExportLeftover = TS4Tools.UI.ViewModels.MainWindowViewModel.ExportLeftover;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the failure count, the listed failures and the stop rule of Export to Folder (GitHub issue 169), and for
/// the kept failures and the count of part-written files past the listed ones (GitHub issue 198).
/// </summary>
/// <remarks>Not in legacy: an exception ends ExportBatch (legacy_references/Sims4Tools/s4pe/MainForm.cs lines
/// 1796-1864).</remarks>
public sealed class ExportFailureLogTests
{
    private const int Limit = MainWindowViewModel.ExportFailureStreakLimit;
    private const int DiskFull = unchecked((int)0x80070070);
    private const int NetworkGone = unchecked((int)0x80070040);
    private const int SharingViolation = unchecked((int)0x80070020);
    private const int LockViolation = unchecked((int)0x80070021);

    private static IOException DiskFullError() => new("There is not enough space on the disk.", DiskFull);

    private static IOException NetworkGoneError() => new("The network name is no longer available.", NetworkGone);

    /// <summary>Records <paramref name="times"/> failures and returns what the last one returned.</summary>
    private static bool RecordMany(ExportFailureLog log, int times, Func<Exception> error, ExportLeftover leftover = ExportLeftover.None)
    {
        var stop = false;
        for (var i = 0; i < times; i++) stop = log.Record(error(), $"f{i}.bin", leftover);
        return stop;
    }

    [Fact]
    public void Record_LimitFailedWritesOfNewFilesWithTheSameCause_Stops()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit - 1, DiskFullError).Should().BeFalse();
        RecordMany(log, 1, DiskFullError).Should().BeTrue();
        log.Count.Should().Be(Limit);
    }

    [Fact]
    public void Record_UnauthorizedAccessWithoutExistedBefore_CountsTowardTheStop()
    {
        // The exemption is only for a failed overwrite (ExistedBefore). The caller passes None for a failed read and
        // for a failed write of a new file, and both count.
        var log = new ExportFailureLog();

        RecordMany(log, Limit, () => new UnauthorizedAccessException("denied")).Should().BeTrue();
    }

    [Fact]
    public void Record_FailedOverwritesOnAFullDisk_CountTowardTheStop()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit, DiskFullError, ExportLeftover.ExistedBefore).Should().BeTrue();
    }

    [Theory]
    [InlineData(SharingViolation)]
    [InlineData(LockViolation)]
    public void Record_FailedOverwritesOfLockedFiles_DoNotCount(int hResult)
    {
        var log = new ExportFailureLog();

        var total = MainWindowViewModel.ExportFailuresListed + Limit;

        RecordMany(log, total, () => new IOException("in use", hResult), ExportLeftover.ExistedBefore).Should().BeFalse();
        log.Count.Should().Be(total);
    }

    [Fact]
    public void Record_FailedOverwritesOfReadOnlyFiles_DoNotCount()
    {
        var log = new ExportFailureLog();

        var total = MainWindowViewModel.ExportFailuresListed + Limit;

        RecordMany(log, total, () => new UnauthorizedAccessException("denied"), ExportLeftover.ExistedBefore).Should().BeFalse();
        log.Count.Should().Be(total);
    }

    [Fact]
    public void Record_ASharingViolationOnANewFile_Counts()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit, () => new IOException("in use", SharingViolation)).Should().BeTrue();
    }

    [Fact]
    public void Record_AFailureOfOneFile_NeitherCountsNorResets()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit - 1, DiskFullError);
        log.Record(new PackageFormatException("damaged"), "d.bin", ExportLeftover.None)
            .Should().BeFalse();
        log.Record(new UnauthorizedAccessException("denied"), "r.bin", ExportLeftover.ExistedBefore)
            .Should().BeFalse();
        RecordMany(log, 1, DiskFullError).Should().BeTrue($"the run of {Limit} disk-full failures went on");
        log.Count.Should().Be(Limit + 2);
    }

    [Fact]
    public void Record_DamagedResources_NeverStop()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit * 2, () => new PackageFormatException("damaged")).Should().BeFalse();
    }

    [Fact]
    public void Record_ADifferentCause_StartsANewRun()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit - 1, DiskFullError);
        RecordMany(log, Limit - 1, NetworkGoneError).Should().BeFalse();
        RecordMany(log, 1, NetworkGoneError).Should().BeTrue();
    }

    [Fact]
    public void Succeeded_EndsTheRun()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit - 1, DiskFullError);
        log.Succeeded();
        RecordMany(log, Limit - 1, DiskFullError).Should().BeFalse();
        RecordMany(log, 1, DiskFullError).Should().BeTrue();
        log.Count.Should().Be(Limit * 2 - 1);
    }

    [Fact]
    public void Record_ListsOnlyTheFirstFailuresListed_AndCountsAll()
    {
        var log = new ExportFailureLog();
        var listed = MainWindowViewModel.ExportFailuresListed;

        for (var i = 0; i < listed + 3; i++)
        {
            log.Record(new PackageFormatException($"cause {i}"), $"f{i}.bin", ExportLeftover.None);
        }

        log.Count.Should().Be(listed + 3);
        log.Listed.Should().HaveCount(listed);
        log.Listed.Select(f => f.FileName).Should().Equal(Enumerable.Range(0, listed).Select(i => $"f{i}.bin"));
        log.Listed[0].Cause.Should().Be("cause 0");
        log.Kept.Select(f => f.FileName).Should().Equal(Enumerable.Range(0, listed + 3).Select(i => $"f{i}.bin"));
    }

    [Fact]
    public void Record_KeepsOnlyTheFirstFailuresKept_AndCountsAll()
    {
        var log = new ExportFailureLog();
        var kept = MainWindowViewModel.ExportFailuresKept;

        for (var i = 0; i < kept + 1; i++)
        {
            log.Record(new PackageFormatException($"cause {i}"), $"f{i}.bin", ExportLeftover.None);
        }

        log.Count.Should().Be(kept + 1, "the failure past the kept ones is counted");
        log.Kept.Should().HaveCount(kept);
        log.Kept[^1].FileName.Should().Be($"f{kept - 1}.bin");
        log.Listed.Select(f => f.FileName).Should().Equal(
            Enumerable.Range(0, MainWindowViewModel.ExportFailuresListed).Select(i => $"f{i}.bin"));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 0)]
    [InlineData(11, 1)]
    [InlineData(1003, 993)]
    public void NotListed_IsTheFailuresPastTheListed(int failures, int notListed)
    {
        var log = new ExportFailureLog();

        RecordMany(log, failures, () => new PackageFormatException("damaged"));

        log.NotListed.Should().Be(notListed);
        log.NotListed.Should().Be(log.Count - log.Listed.Count);
    }

    [Fact]
    public void Record_CountsTheFailuresPastTheListedThatCanHaveLeftPartOfTheData()
    {
        var log = new ExportFailureLog();
        var error = new UnauthorizedAccessException("denied");

        RecordMany(log, MainWindowViewModel.ExportFailuresListed, () => error, ExportLeftover.ExistedBefore);
        log.LeftoversNotListed.Should().Be(0, "the listed failures carry their own note");

        log.Record(error, "over.bin", ExportLeftover.ExistedBefore);
        log.Record(error, "part.bin", ExportLeftover.PartialFile);
        log.Record(error, "read.bin", ExportLeftover.None);

        log.LeftoversNotListed.Should().Be(2);
    }

    [Fact]
    public void Record_CountsLeftoversPastTheKeptFailures()
    {
        var log = new ExportFailureLog();
        var kept = MainWindowViewModel.ExportFailuresKept;

        RecordMany(log, kept, () => new PackageFormatException("damaged"));
        log.Record(new UnauthorizedAccessException("denied"), "over.bin", ExportLeftover.ExistedBefore);
        log.Record(new IOException("disk full", DiskFull), "part.bin", ExportLeftover.PartialFile);
        log.Record(new IOException("disk full", DiskFull), "gone.bin", ExportLeftover.None);

        log.Count.Should().Be(kept + 3);
        log.Kept.Should().HaveCount(kept);
        log.LeftoversNotListed.Should().Be(2);
    }

    [Fact]
    public void Record_StoresTheLeftoverOfEachListedFailure()
    {
        var log = new ExportFailureLog();
        var error = new UnauthorizedAccessException("denied");

        log.Record(error, "read.bin", ExportLeftover.None);
        log.Record(error, "over.bin", ExportLeftover.ExistedBefore);
        log.Record(error, "part.bin", ExportLeftover.PartialFile);

        log.Listed.Select(f => f.Leftover).Should().Equal(
            ExportLeftover.None, ExportLeftover.ExistedBefore, ExportLeftover.PartialFile);
    }
}
