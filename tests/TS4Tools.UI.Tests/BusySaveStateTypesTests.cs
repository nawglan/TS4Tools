using AwesomeAssertions;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The rules that the types of the busy and save state enforce (issues #161, #172, #248 and #249). The tests of the
/// commands that use these types are in SaveProgressTests, BusyStateTests, BusyImportTests and SaveAsPickerEditsTests.
/// </summary>
public sealed class BusySaveStateTypesTests
{
    [Fact]
    public void SaveOutcome_Saved_HasNoReason()
    {
        var saved = MainWindowViewModel.SaveOutcome.Saved;

        saved.End.Should().Be(MainWindowViewModel.SaveEnd.Saved);
        saved.IsSaved.Should().BeTrue();
        saved.Failure.Should().BeNull("a save that saved has no reason of a failure");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Save error: disk full")]
    public void SaveOutcome_NotSavedAndPackageGone_CarryTheirReason_AndAreNotSaved(string? reason)
    {
        var notSaved = MainWindowViewModel.SaveOutcome.NotSaved(reason);
        var gone = MainWindowViewModel.SaveOutcome.PackageGone(reason);

        notSaved.End.Should().Be(MainWindowViewModel.SaveEnd.NotSaved);
        notSaved.IsSaved.Should().BeFalse();
        notSaved.Failure.Should().Be(reason);
        gone.End.Should().Be(MainWindowViewModel.SaveEnd.PackageGone);
        gone.IsSaved.Should().BeFalse();
        gone.Failure.Should().Be(reason);
    }

    [Fact]
    public void ImportResult_IsCompletedUntilItEnds_AndEndsOnce()
    {
        var result = new MainWindowViewModel.PackageImportResult(sources: 3);
        result.End.Should().Be(MainWindowViewModel.ImportEnd.Completed);

        result.EndAs(MainWindowViewModel.ImportEnd.Stopped);

        result.End.Should().Be(MainWindowViewModel.ImportEnd.Stopped);
        result.Invoking(r => r.EndAs(MainWindowViewModel.ImportEnd.SaveFailed, "Save error: x"))
            .Should().Throw<InvalidOperationException>("an import ends once");
        result.End.Should().Be(MainWindowViewModel.ImportEnd.Stopped, "the second end changed nothing");
        result.SaveFailure.Should().BeNull();
    }

    [Fact]
    public void ImportResult_CompletedIsNoEnd_AndOnlyASaveThatFailedHasAReason()
    {
        var result = new MainWindowViewModel.PackageImportResult(sources: 1);

        result.Invoking(r => r.EndAs(MainWindowViewModel.ImportEnd.Completed))
            .Should().Throw<InvalidOperationException>("an import is completed when no other end is set");
        result.Invoking(r => r.EndAs(MainWindowViewModel.ImportEnd.Stopped, "Save error: x"))
            .Should().Throw<InvalidOperationException>("only a save that failed has a reason");
        result.End.Should().Be(MainWindowViewModel.ImportEnd.Completed, "the refused ends changed nothing");

        result.EndAs(MainWindowViewModel.ImportEnd.SaveFailed, "Save error: x");
        result.End.Should().Be(MainWindowViewModel.ImportEnd.SaveFailed);
        result.SaveFailure.Should().Be("Save error: x");
    }
}
