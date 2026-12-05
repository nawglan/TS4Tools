using AwesomeAssertions;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Issue #241 point 2: one method turns a lookup failure into the reason in the status of a change from outside the
/// editor. Its switch names every member of <see cref="MainWindowViewModel.EntryLookupFailure"/>, and an unknown value
/// throws. Before, Add Resource, Replace Resource and the edits each had a switch with a <c>_</c> arm, so a new member
/// got the text of that arm with no warning. These tests run every member, so a new member that the switch does not
/// name fails here.
/// </summary>
/// <remarks>
/// No legacy counterpart: legacy blocks its window, so a resource cannot go away before the change. The enum is
/// internal, so the tests loop over its members instead of taking them as theory data.
/// </remarks>
public sealed class LookupFailureReasonTests
{
    private static readonly MainWindowViewModel.LookupFailureReasons Reasons = new(
        Gone: "gone", KeyNotUnique: "key not unique", Superseded: "superseded");

    /// <summary>Every member of the enum but <see cref="MainWindowViewModel.EntryLookupFailure.None"/>.</summary>
    private static IEnumerable<MainWindowViewModel.EntryLookupFailure> Failures() =>
        Enum.GetValues<MainWindowViewModel.EntryLookupFailure>()
            .Where(f => f != MainWindowViewModel.EntryLookupFailure.None);

    [Fact]
    public void EveryFailure_HasItsOwnReason()
    {
        foreach (var failure in Failures())
        {
            var expected = failure switch
            {
                MainWindowViewModel.EntryLookupFailure.Gone => "gone",
                MainWindowViewModel.EntryLookupFailure.KeyNotUnique => "key not unique",
                MainWindowViewModel.EntryLookupFailure.Superseded => "superseded",
                _ => throw new InvalidOperationException($"The test does not know the failure {failure}: add it here."),
            };

            MainWindowViewModel.LookupFailureReason(failure, Reasons).Should().Be(expected, failure.ToString());
        }
    }

    [Fact]
    public void None_HasNoReason()
    {
        var act = () => MainWindowViewModel.LookupFailureReason(MainWindowViewModel.EntryLookupFailure.None, Reasons);

        act.Should().Throw<ArgumentOutOfRangeException>("a lookup that found its entry did not fail");
    }

    [Fact]
    public void AnUnknownValue_Throws_AndIsNotGivenTheTextOfAnotherFailure()
    {
        var act = () => MainWindowViewModel.LookupFailureReason((MainWindowViewModel.EntryLookupFailure)99, Reasons);

        act.Should().Throw<UnreachableException>();
    }

    [Fact]
    public void TheTextsOfTheCommands_ExistForEveryFailure()
    {
        // The edits (the text editor, a helper, the hex editor) and Replace Resource have fixed texts. Add Resource
        // makes its texts at the stop, and the status tests of that command pin them.
        foreach (var failure in Failures())
        {
            MainWindowViewModel.LookupFailureReason(failure, MainWindowViewModel.EditLookupFailureReasons)
                .Should().NotBeNullOrWhiteSpace(failure.ToString());
            MainWindowViewModel.LookupFailureReason(failure, MainWindowViewModel.ReplaceLookupFailureReasons)
                .Should().NotBeNullOrWhiteSpace(failure.ToString());
        }
    }

    [Fact]
    public void TheTextsOfTheCommands_AreThoseOfTheirStatus()
    {
        MainWindowViewModel.EditLookupFailureReasons.Should().Be(new MainWindowViewModel.LookupFailureReasons(
            Gone: "the resource is no longer in the open package",
            KeyNotUnique: "more than one resource has its key, and the edited one cannot be found after the save",
            Superseded: "another change replaced the resource"));
        MainWindowViewModel.ReplaceLookupFailureReasons.Should().Be(new MainWindowViewModel.LookupFailureReasons(
            Gone: "it is no longer in the open package",
            KeyNotUnique: "more than one resource has its key, and it cannot be found after the save",
            Superseded: "another change replaced it"));
    }
}
