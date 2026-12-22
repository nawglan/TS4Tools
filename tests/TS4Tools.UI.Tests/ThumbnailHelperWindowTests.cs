using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SkiaSharp;
using TS4Tools.Wrappers;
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

    private static void WaitUntilTheHandlerEnds(ThumbnailHelperWindow window)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (window.IsConverting && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        window.IsConverting.Should().BeFalse("the handler ended");
    }

    [Fact]
    public Task CancelWhileAReadDoesNotReturn_ClosesTheWindow_AndTheLateDataIsIgnored() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var fileSystem = new MockFileSystemService();
            fileSystem.SetupFile("/png/a.png", [1, 2, 3]);
            var read = new TaskCompletionSource();
            fileSystem.BeforeReadBytes = _ => read.Task;
            var converted = 0;
            // The converter is replaced: it counts its calls and always gives a result, so a late add can be seen.
            var window = new ThumbnailHelperWindow
            {
                FileSystem = fileSystem,
                Converter = _ =>
                {
                    Interlocked.Increment(ref converted);
                    return [9];
                }
            };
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
                WaitUntilTheHandlerEnds(window);
                Volatile.Read(ref converted).Should().Be(0, "the data of a late read is not converted");
                window.ConvertedFiles.Should().BeEmpty();
            }
            finally
            {
                window.Close();
            }
        });

    [Fact]
    public Task CancelWhileTheConversionRuns_ClosesTheWindow_AndTheLateResultIsIgnored() =>
        HeadlessSession.RunAsync<HeadlessSession.ThemedApp>(() =>
        {
            var fileSystem = new MockFileSystemService();
            fileSystem.SetupFile("/png/a.png", [1, 2, 3]);
            using var started = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            var window = new ThumbnailHelperWindow
            {
                FileSystem = fileSystem,
                Converter = _ =>
                {
                    started.Set();
                    release.Wait(TimeSpan.FromSeconds(10));
                    return [9];
                }
            };
            try
            {
                window.Show();
                window.AddFiles(["/png/a.png"]);
                Click(window.ImportButton);
                var deadline = DateTime.UtcNow.AddSeconds(10);
                while (!started.IsSet && DateTime.UtcNow < deadline)
                {
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(10);
                }
                started.IsSet.Should().BeTrue("the conversion started");

                Click(window.CancelButton);
                window.IsVisible.Should().BeFalse();

                // The conversion ends late: its result is not added to the closed window.
                release.Set();
                WaitUntilTheHandlerEnds(window);
                window.ConvertedFiles.Should().BeEmpty();
            }
            finally
            {
                release.Set();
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

    [Fact]
    public void ConvertPngToJfifAlfa_GivesAJpegWithTheAlphaPngWhereTheReaderLooksForIt()
    {
        // An 8x8 image: the left half is red and the right half is blue. The alpha of a column is 255 - 30 * x (from
        // 255 down to 45), so every column has its own alpha and the test can tell a wrong plane from a right one.
        const int size = 8;
        byte AlphaOf(int x) => (byte)(255 - 30 * x);
        using var source = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                source.SetPixel(x, y, x < 4 ? new SKColor(255, 0, 0, AlphaOf(x)) : new SKColor(0, 0, 255, AlphaOf(x)));
        using var pngStream = new MemoryStream();
        source.Encode(pngStream, SKEncodedImageFormat.Png, 100).Should().BeTrue();

        var result = ThumbnailHelperWindow.ConvertPngToJfifAlfa(pngStream.ToArray());

        result.Should().NotBeNull();
        result![0].Should().Be(0xFF);
        result[1].Should().Be(0xD8, "a JPEG starts with FF D8");
        // The ALFA segment (FF E0, length, "ALFA", PNG length) follows the 20 bytes of the JFIF header: the reader
        // looks for "ALFA" at offset 24.
        result[20].Should().Be(0xFF);
        result[21].Should().Be(0xE0);
        Encoding.ASCII.GetString(result, 24, 4).Should().Be("ALFA");

        var thumbnail = new ThumbnailResource(new ResourceKey(0x3C1AF1F2, 0, 1), result);
        thumbnail.HasEmbeddedAlpha.Should().BeTrue("the reader finds the alpha PNG");
        thumbnail.AlphaPngOffset.Should().Be(32);

        // The reader's reading of the colour image: the JPEG with its APP0 segment of the alpha skipped by the decoder.
        using var colour = SKBitmap.Decode(result);
        colour.Should().NotBeNull("the JPEG decodes");
        colour.Width.Should().Be(size);
        colour.Height.Should().Be(size);

        using var alpha = SKBitmap.Decode(thumbnail.GetAlphaPngData().ToArray());
        alpha.Should().NotBeNull();
        alpha.Width.Should().Be(size);
        alpha.Height.Should().Be(size);
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                // The reader takes the alpha from the R channel of the alpha PNG (ThumbnailResource.ApplyAlpha).
                alpha.GetPixel(x, y).Red.Should().Be(AlphaOf(x), $"alpha of pixel {x},{y}");
            }

        // The colours go through JPEG, so only the middle of each solid area is compared, with a tolerance.
        // The colour must not be darkened by the alpha: the pixel at x=0 is red, and the one at x=7 is blue under alpha 45.
        colour.GetPixel(0, 1).Red.Should().BeGreaterThan(200);
        colour.GetPixel(0, 1).Blue.Should().BeLessThan(60);
        colour.GetPixel(7, 1).Blue.Should().BeGreaterThan(200);
        colour.GetPixel(7, 1).Red.Should().BeLessThan(60);
    }
}
