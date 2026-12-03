using AwesomeAssertions;
using TS4Tools.UI.ViewModels;
using Xunit;
using ExportFailureLog = TS4Tools.UI.ViewModels.MainWindowViewModel.ExportFailureLog;
using ExportLeftover = TS4Tools.UI.ViewModels.MainWindowViewModel.ExportLeftover;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the failure count, the listed failures and the stop rule of Export to Folder (GitHub issue 169).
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
    public void Record_FailedReadsWithIOException_CountTowardTheStop()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit, DiskFullError).Should().BeTrue();
    }

    [Fact]
    public void Record_FailedReadsWithUnauthorizedAccess_CountTowardTheStop()
    {
        // The exemption is for a failed overwrite (ExistedBefore): a failed read has not touched the file.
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

        RecordMany(log, Limit * 2, () => new IOException("in use", hResult), ExportLeftover.ExistedBefore).Should().BeFalse();
        log.Count.Should().Be(Limit * 2);
    }

    [Fact]
    public void Record_FailedOverwritesOfReadOnlyFiles_DoNotCount()
    {
        var log = new ExportFailureLog();

        RecordMany(log, Limit * 2, () => new UnauthorizedAccessException("denied"), ExportLeftover.ExistedBefore).Should().BeFalse();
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
    public void Record_KeepsOnlyTheFirstFailuresListed_AndCountsAll()
    {
        var log = new ExportFailureLog();
        var listed = MainWindowViewModel.ExportFailuresListed;

        for (var i = 0; i < listed + 3; i++)
        {
            log.ListIsFull.Should().Be(i >= listed);
            log.Record(new PackageFormatException($"cause {i}"), $"f{i}.bin", ExportLeftover.None);
        }

        log.Count.Should().Be(listed + 3);
        log.Listed.Should().HaveCount(listed);
        log.Listed.Select(f => f.FileName).Should().Equal(Enumerable.Range(0, listed).Select(i => $"f{i}.bin"));
        log.Listed[0].Cause.Should().Be("cause 0");
    }

    [Fact]
    public void Record_SetsTheLeftoverOfEachListedFailure()
    {
        var log = new ExportFailureLog();
        var error = new UnauthorizedAccessException("denied");

        log.Record(error, "read.bin", ExportLeftover.None);
        log.Record(error, "over.bin", ExportLeftover.ExistedBefore);
        log.Record(error, "part.bin", ExportLeftover.PartialFile);
        log.Record(error, "gone.bin", ExportLeftover.None);

        log.Listed.Select(f => f.Leftover).Should().Equal(
            ExportLeftover.None, ExportLeftover.ExistedBefore, ExportLeftover.PartialFile, ExportLeftover.None);
    }
}
