using AwesomeAssertions;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The check of a stop report in a test of a command (GitHub issue 172): the report is the expected record, and its
/// texts reached the window. <see cref="MainWindowViewModel.LastStopReport"/> is set at the start of the report, so
/// a check of the record alone does not see a later status that writes over the stop text, or a dialog with another
/// text.
/// </summary>
internal static class StopReportAssertions
{
    /// <summary>
    /// Checks that <see cref="MainWindowViewModel.LastStopReport"/> equals <paramref name="expected"/>, that the status
    /// bar shows its <see cref="StopReport.Summary"/>, and that <paramref name="ops"/> showed its
    /// <see cref="StopReport.DialogText"/>. With no dialog text, it checks that no message starts with the summary:
    /// every stop dialog starts with it.
    /// </summary>
    /// <param name="vm">The view model of the command.</param>
    /// <param name="ops">The dialogs of the view model.</param>
    /// <param name="expected">The expected report.</param>
    internal static void ShouldShowStopReport(this MainWindowViewModel vm, FakeResourceOpsDialogService ops,
        StopReport expected)
    {
        vm.LastStopReport.Should().Be(expected);
        vm.StatusMessage.Should().Be(expected.Summary, "the status bar shows the stop report");
        if (expected.DialogText is { } dialog)
        {
            ops.Messages.Should().Contain(dialog, "the dialog shows the stop report");
        }
        else
        {
            ops.Messages.Should().NotContain(m => m.StartsWith(expected.Summary, StringComparison.Ordinal),
                "a stop report with no dialog text shows no dialog");
        }
    }
}
