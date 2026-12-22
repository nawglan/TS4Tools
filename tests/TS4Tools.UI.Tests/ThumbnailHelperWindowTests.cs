using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AwesomeAssertions;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.Views.Dialogs;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="ThumbnailHelperWindow"/>, the dialog of Import Thumbnails: a read of a PNG file that does not
/// return (a share that dropped) does not hold the dialog, and Cancel ends it (GitHub issue 317).
/// </summary>
/// <remarks>
/// Planned difference from legacy: the legacy helper reads the file on its UI thread and cannot cancel the read
/// (legacy_references/Sims4Tools/s4pe Helpers/ThumbnailHelper/ImportThumb.cs line 60).
/// </remarks>
public sealed class ThumbnailHelperWindowTests
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task CancelWhileAReadDoesNotReturn_ClosesTheWindow_AndTheLateDataIsIgnored() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var fileSystem = new MockFileSystemService();
            fileSystem.SetupFile("/png/a.png", [1, 2, 3]);
            var read = new TaskCompletionSource();
            fileSystem.BeforeReadBytes = _ => read.Task;
            var window = new ThumbnailHelperWindow { FileSystem = fileSystem };
            try
            {
                window.Show();
                window.AddFiles(["/png/a.png"]);
                window.ImportButton.IsEnabled.Should().BeTrue();

                Click(window.ImportButton);
                Dispatcher.UIThread.RunJobs();

                fileSystem.OperationLog.Should().Contain("ReadAllBytesAsync: /png/a.png",
                    "the read goes through the service, which reads off the UI thread");
                window.ImportButton.IsEnabled.Should().BeFalse("a second Import does not start while the first one runs");
                window.AddFilesButton.IsEnabled.Should().BeFalse("the list does not change under the conversion");
                window.ClearButton.IsEnabled.Should().BeFalse();
                window.CancelButton.IsEnabled.Should().BeTrue("Cancel stays available while the read waits");

                Click(window.CancelButton);
                window.IsVisible.Should().BeFalse("Cancel closes the window, also while a read waits");

                // The read returns late: nothing of it is used, and nothing is shown on the closed window.
                read.SetResult();
                Dispatcher.UIThread.RunJobs();
                window.ConvertedFiles.Should().BeEmpty();
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task APickerThatReturnsWhileTheFilesAreConverted_AddsNothing_AndImportStaysOff() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var fileSystem = new MockFileSystemService();
            fileSystem.SetupFile("/png/a.png", [1, 2, 3]);
            var read = new TaskCompletionSource();
            fileSystem.BeforeReadBytes = _ => read.Task;
            var window = new ThumbnailHelperWindow { FileSystem = fileSystem };
            try
            {
                window.Show();
                window.AddFiles(["/png/a.png"]);
                Click(window.ImportButton);
                Dispatcher.UIThread.RunJobs();

                window.AddPickedFiles(["/png/X.png"]);

                window.FileCountLabel.Text.Should().Be("1 file selected");
                window.ImportButton.IsEnabled.Should().BeFalse("the conversion still runs");

                read.SetResult();
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task APickerThatReturnsAfterTheWindowIsClosed_AddsNothing() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var window = new ThumbnailHelperWindow { FileSystem = new MockFileSystemService() };
            try
            {
                window.Show();
                window.AddFiles(["/png/a.png"]);
                Click(window.CancelButton);

                window.AddPickedFiles(["/png/X.png"]);

                window.FileCountLabel.Text.Should().Be("1 file selected", "the window is closed");
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task AFailedRead_ShowsTheError_AndTheButtonsComeBack() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(async () =>
        {
            var fileSystem = new MockFileSystemService(); // no such file: the read throws FileNotFoundException
            var window = new ThumbnailHelperWindow { FileSystem = fileSystem };
            try
            {
                window.Show();
                window.AddFiles(["/png/missing.png"]);

                Click(window.ImportButton);
                Dispatcher.UIThread.RunJobs();
                await Task.Yield();
                Dispatcher.UIThread.RunJobs();

                window.IsVisible.Should().BeTrue("a failed read keeps the dialog open");
                window.ImportButton.IsEnabled.Should().BeTrue("the user can try again");
                window.AddFilesButton.IsEnabled.Should().BeTrue();
                window.ClearButton.IsEnabled.Should().BeTrue();
                var message = window.OwnedWindows.Should().ContainSingle("a message shows the error").Subject;
                message.Close();
            }
            finally
            {
                window.Close();
            }
        });
}
