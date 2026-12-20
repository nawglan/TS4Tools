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
}
