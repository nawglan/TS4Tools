// Source: legacy_references/Sims4Tools/s4pe/ControlPanel/ControlPanel.cs line 278 (CommitEnabled)

using Avalonia.Controls;
using AwesomeAssertions;
using TS4Tools.UI.Views.Controls;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The Commit button of the toolbar has the accent color of the theme while the resource has uncommitted edits, so
/// that the user sees that an applied edit still needs a commit (seen in the test of issue #349).
/// </summary>
public sealed class CommitButtonAccentTests
{
    [Fact]
    public Task TheCommitButton_HasTheAccentClass_OnlyWhileItIsEnabled() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var toolbar = new ControlPanelToolbar();
            var button = toolbar.FindControl<Button>("CommitButton")!;

            button.IsEnabled.Should().BeFalse("no resource has an edit at the start");
            button.Classes.Should().NotContain("accent");

            toolbar.CommitEnabled = true;
            button.IsEnabled.Should().BeTrue();
            button.Classes.Should().Contain("accent");

            toolbar.CommitEnabled = false;
            button.IsEnabled.Should().BeFalse();
            button.Classes.Should().NotContain("accent");
            return Task.CompletedTask;
        });
}
