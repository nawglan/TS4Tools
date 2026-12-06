using Avalonia.Media.Imaging;
using AwesomeAssertions;
using SkiaSharp;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The image viewers release their bitmaps when the preview changes.
/// </summary>
/// <remarks>
/// An Avalonia bitmap holds its pixels in native memory the garbage collector does not count. The viewers used to
/// leave replaced bitmaps to the finalizer, so browsing large PNG images grew the process by gigabytes before a
/// collection happened to run. Legacy counterpart: legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs
/// lines 90-216 (DDSControl) and 343-425 (DeformerMapControl) own the images they show.
/// These tests need real bitmaps, so they run in a headless Avalonia session drawing with Skia.
/// </remarks>
public sealed class BitmapLifetimeTests
{
    private static readonly ResourceKey PngKey = new(0x2F7D0004, 0, 1);
    private static readonly ResourceKey OtherPngKey = new(0x2F7D0004, 0, 2);
    private static readonly ResourceKey DdsKey = new(ImageResourceFactory.DstType, 0, 3);

    private static Task InSessionAsync(Func<Task> test) => HeadlessSession.RunAsync<HeadlessSession.PlainApp>(test);

    private static Task InSessionAsync(Action test) => HeadlessSession.RunAsync<HeadlessSession.PlainApp>(test);

    private static byte[] Png(int width, int height, SKColor color) => HeadlessSession.Png(width, height, color);

    private static byte[] Dds() => ViewerRoutingTests.CreateDds();

    private static bool IsReleased(Bitmap bitmap)
    {
        try
        {
            _ = bitmap.PixelSize;
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    [Fact]
    public Task ImageViewer_ReleasesTheBitmap_WhenItIsReplaced() => InSessionAsync(() =>
    {
        using var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var first = vm.Image;
        first.Should().NotBeNull(vm.StatusMessage);

        vm.Reload();

        vm.Image.Should().NotBeNull().And.NotBeSameAs(first);
        IsReleased(first!).Should().BeTrue("a replaced bitmap must not wait for the finalizer");
        IsReleased(vm.Image!).Should().BeFalse();
    });

    [Fact]
    public Task ImageViewer_ReleasesEachPreviewBitmap_WhileTheHsvSliderMoves() => InSessionAsync(() =>
    {
        using var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(DdsKey, Dds()));
        var seen = new List<Bitmap> { vm.Image! };
        vm.Image.Should().NotBeNull(vm.StatusMessage);

        for (var step = 1; step <= 5; step++)
        {
            vm.HueShift = step / 10f;
            seen.Add(vm.Image!);
        }

        seen.Should().OnlyHaveUniqueItems();
        seen.Take(seen.Count - 1).Should().OnlyContain(b => IsReleased(b));
        IsReleased(seen[^1]).Should().BeFalse("the bitmap on screen stays usable");
    });

    [Fact]
    public Task FloatingPreviewWindow_ReleasesTheFloatedBitmap_WhenItCloses() => InSessionAsync(() =>
    {
        // Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2938-2943 (f_FormClosed disposes the form).
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var bitmap = vm.Image!;
        var window = new TS4Tools.UI.Views.Dialogs.FloatingPreviewWindow();
        window.SetContent(new Avalonia.Controls.Image { Source = bitmap }, "floated", vm);

        window.Show();
        IsReleased(bitmap).Should().BeFalse("the bitmap is on screen while the window is open");

        window.Close();

        IsReleased(bitmap).Should().BeTrue("nothing else owns the floated editor once its window is gone");
        vm.Image.Should().BeNull();
    });

    [Fact]
    public Task ImageViewer_Dispose_ReleasesTheBitmap_AndClearsTheBinding() => InSessionAsync(() =>
    {
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var bitmap = vm.Image!;
        var notified = new List<string?>();
        vm.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

        vm.Dispose();

        vm.Image.Should().BeNull();
        notified.Should().Contain(nameof(ImageViewerViewModel.Image), "a bound view must stop drawing the released bitmap");
        IsReleased(bitmap).Should().BeTrue();
    });

    [Fact]
    public Task ImageViewer_KeepsABitmapItSharedWithTheClipboard() => InSessionAsync(() =>
    {
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var share = vm.ShareImage()!.Value;
        share.Bitmap.Should().BeSameAs(vm.Image);
        share.Owned.Should().BeTrue();

        vm.Reload();
        vm.Dispose();

        IsReleased(share.Bitmap).Should().BeFalse("the clipboard serves the bitmap later, on paste");
        share.Bitmap.Dispose();
    });

    [Fact]
    public Task ImageViewer_UnshareImage_TakesTheBitmapBack_AndReleasesItAsUsual() => InSessionAsync(() =>
    {
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var share = vm.ShareImage()!.Value;

        vm.UnshareImage(share);

        IsReleased(share.Bitmap).Should().BeFalse("the bitmap is still on screen");
        vm.Dispose();
        IsReleased(share.Bitmap).Should().BeTrue("the clipboard did not take the bitmap, so the viewer owns it again");
    });

    [Fact]
    public Task ImageViewer_UnshareImage_OfABitmapNoLongerShown_ReleasesItAtOnce() => InSessionAsync(() =>
    {
        // The image changed while the copy ran: the viewer left the shared bitmap alone then.
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var share = vm.ShareImage()!.Value;
        vm.Reload();
        IsReleased(share.Bitmap).Should().BeFalse();

        vm.UnshareImage(share);

        IsReleased(share.Bitmap).Should().BeTrue();
        IsReleased(vm.Image!).Should().BeFalse();
        vm.Dispose();
    });

    [Fact]
    public Task ImageViewer_UnshareImage_OfABitmapThatALaterShareReplaced_ReleasesIt() => InSessionAsync(() =>
    {
        // Copy Preview cannot reach this today (its command does not run twice at once): the copy of the first
        // bitmap fails after a share of the next image. Nothing else owns the first bitmap then.
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var first = vm.ShareImage()!.Value;
        vm.Reload();
        var second = vm.ShareImage()!.Value;

        vm.UnshareImage(first);

        IsReleased(first.Bitmap).Should().BeTrue("neither the viewer nor the clipboard owns it");
        IsReleased(second.Bitmap).Should().BeFalse();
        vm.Dispose();
        IsReleased(second.Bitmap).Should().BeFalse("the clipboard keeps the bitmap of the later share");
        second.Bitmap.Dispose();
    });

    [Fact]
    public Task ImageViewer_UnshareImage_TwoTimes_ReleasesTheBitmapOnce_AndNeverTheShownOne() => InSessionAsync(() =>
    {
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var share = vm.ShareImage()!.Value;

        vm.UnshareImage(share);
        vm.UnshareImage(share);

        IsReleased(share.Bitmap).Should().BeFalse("the shown bitmap is never released by a take-back");
        vm.Reload();
        IsReleased(share.Bitmap).Should().BeTrue();
        vm.UnshareImage(share); // Not shared any more: a no-op, not a second dispose.
        vm.Dispose();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ImageViewer_AFailedShareOfABitmapThatTheClipboardHolds_LeavesItShared(bool disposeViewer) => InSessionAsync(() =>
    {
        // A copy that worked gives the bitmap to the clipboard. A second copy of the same image fails, and a failed
        // set leaves the old content of the clipboard: that same bitmap, which a paste still reads.
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var first = vm.ShareImage()!.Value;
        var again = vm.ShareImage()!.Value;

        first.Owned.Should().BeTrue();
        again.Bitmap.Should().BeSameAs(first.Bitmap);
        again.Owned.Should().BeFalse("the earlier copy shared this bitmap and keeps it");

        if (disposeViewer) vm.Dispose();
        else vm.Reload();

        IsReleased(first.Bitmap).Should().BeFalse("the clipboard still serves the bitmap on paste");
        if (!disposeViewer) vm.Dispose();
        first.Bitmap.Dispose();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ImageViewer_UnshareImage_OfAShareThatIsNotOwned_ReleasesNothing(bool imageChanges) => InSessionAsync(() =>
    {
        // A caller that takes back every failed share, with no check: the share of a bitmap that an earlier copy gave
        // to the clipboard is not owned, so the take-back leaves that bitmap to the clipboard.
        var vm = new ImageViewerViewModel();
        vm.LoadResource(new ImageResource(PngKey, Png(16, 16, SKColors.Red)));
        var first = vm.ShareImage()!.Value;
        var again = vm.ShareImage()!.Value;

        if (imageChanges) vm.Reload();
        vm.UnshareImage(again);
        if (!imageChanges) vm.Reload();

        IsReleased(first.Bitmap).Should().BeFalse("the clipboard still serves the bitmap on paste");
        vm.Dispose();
        IsReleased(first.Bitmap).Should().BeFalse();
        first.Bitmap.Dispose();
    });

    private sealed class FailingPreviewClipboard : IPreviewClipboard
    {
        public Bitmap? Offered { get; private set; }

        public Task SetTextAsync(string text) => Task.FromException(new TimeoutException("busy"));

        public Task SetBitmapAsync(Bitmap bitmap)
        {
            Offered = bitmap;
            return Task.FromException(new TimeoutException("busy"));
        }
    }

    [Fact]
    public Task MainWindow_CopyPreviewOfAnImage_ClipboardFails_ShowsAMessage_AndTheViewerReleasesTheBitmap() => InSessionAsync(async () =>
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(PngKey, Png(16, 16, SKColors.Red));
        package.AddResource(OtherPngKey, Png(16, 16, SKColors.Blue));
        var ops = new FakeResourceOpsDialogService();
        var clipboard = new FailingPreviewClipboard();
        // Copy Preview reads the preview from the data context of the shown editor view.
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(),
            model => new Avalonia.Controls.Border { DataContext = model })
        {
            ShellSettings = new AppSettings(),
            ResourceOpsDialogs = ops,
            PreviewClipboard = clipboard
        };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == PngKey);
        await vm.PendingSelectionTask;
        var bitmap = vm.CurrentEditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject.Image;
        bitmap.Should().NotBeNull();

        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.Offered.Should().BeSameAs(bitmap);
        ops.Messages.Should().ContainSingle().Which.Should()
            .StartWith(ClipboardCall.CopyFailed("The image", new TimeoutException("busy")));
        vm.StatusMessage.Should().Be(ClipboardCall.NotCopied("The image"));

        vm.SelectedResource = vm.Resources.Single(r => r.Key == OtherPngKey);
        await vm.PendingSelectionTask;

        IsReleased(bitmap!).Should().BeTrue("the clipboard did not take the bitmap, so the viewer releases it");
        await vm.DisposeAsync();
    });

    /// <summary>A clipboard whose bitmap sets work or fail in the order of <see cref="Failures"/>.</summary>
    private sealed class SequencedPreviewClipboard : IPreviewClipboard
    {
        public Queue<Exception?> Failures { get; } = new();

        public Bitmap? Held { get; private set; }

        public Task SetTextAsync(string text) => Task.CompletedTask;

        public Task SetBitmapAsync(Bitmap bitmap)
        {
            // A failed set leaves the old content of the clipboard.
            if (Failures.Count > 0 && Failures.Dequeue() is { } failure) return Task.FromException(failure);
            Held = bitmap;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public Task MainWindow_CopyPreviewOfAnImage_WorksThenFails_TheClipboardStillServesTheBitmap() => InSessionAsync(async () =>
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(PngKey, Png(16, 16, SKColors.Red));
        package.AddResource(OtherPngKey, Png(16, 16, SKColors.Blue));
        var ops = new FakeResourceOpsDialogService();
        var clipboard = new SequencedPreviewClipboard();
        clipboard.Failures.Enqueue(null);
        clipboard.Failures.Enqueue(new TimeoutException("busy"));
        // Copy Preview reads the preview from the data context of the shown editor view.
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(),
            model => new Avalonia.Controls.Border { DataContext = model })
        {
            ShellSettings = new AppSettings(),
            ResourceOpsDialogs = ops,
            PreviewClipboard = clipboard
        };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == PngKey);
        await vm.PendingSelectionTask;
        var bitmap = vm.CurrentEditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject.Image;
        bitmap.Should().NotBeNull();

        await vm.CopyPreviewCommand.ExecuteAsync(null);
        await vm.CopyPreviewCommand.ExecuteAsync(null);

        clipboard.Held.Should().BeSameAs(bitmap);
        ops.Messages.Should().ContainSingle("only the second copy failed");

        vm.SelectedResource = vm.Resources.Single(r => r.Key == OtherPngKey);
        await vm.PendingSelectionTask;

        IsReleased(bitmap!).Should().BeFalse("the clipboard still holds the bitmap of the first copy and serves it on paste");
        await vm.DisposeAsync();
        IsReleased(bitmap!).Should().BeFalse();
        bitmap!.Dispose();
    });

    [Fact]
    public Task DeformerMapViewer_ReleasesItsBitmaps_OnReloadAndDispose() => InSessionAsync(() =>
    {
        var resource = new DeformerMapResource(new ResourceKey(DeformerMapResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);
        DeformerMapImageConverter.ImportFromImage(resource, Enumerable.Range(0, 4 * 2 * 3).Select(i => (byte)i).ToArray(), default, 4, 2);
        var vm = new DeformerMapViewerViewModel();
        vm.LoadResource(resource);
        var firstSkin = vm.SkinImage;
        firstSkin.Should().NotBeNull(vm.StatusMessage);

        var notified = new List<string?>();
        vm.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        vm.LoadResource(resource);

        IsReleased(firstSkin!).Should().BeTrue();
        notified.Should().Contain(nameof(DeformerMapViewerViewModel.CurrentImage));
        var secondSkin = vm.SkinImage!;
        IsReleased(secondSkin).Should().BeFalse();

        vm.Dispose();

        vm.CurrentImage.Should().BeNull();
        IsReleased(secondSkin).Should().BeTrue();
    });

    [Fact]
    public Task MainWindow_ReleasesThePreviewBitmap_WhenAnotherResourceIsSelected() => InSessionAsync(async () =>
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(PngKey, Png(16, 16, SKColors.Red));
        package.AddResource(OtherPngKey, Png(16, 16, SKColors.Blue));
        var vm = new MainWindowViewModel(new MockFileSystemService(), new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings()
        };
        await vm.AttachPackageAsync(package, "");

        vm.SelectedResource = vm.Resources.Single(r => r.Key == PngKey);
        await vm.PendingSelectionTask;
        var firstViewer = vm.CurrentEditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        var firstBitmap = firstViewer.Image;
        firstBitmap.Should().NotBeNull(firstViewer.StatusMessage);

        vm.SelectedResource = vm.Resources.Single(r => r.Key == OtherPngKey);
        await vm.PendingSelectionTask;

        vm.CurrentEditorViewModel.Should().NotBeSameAs(firstViewer);
        firstViewer.Image.Should().BeNull();
        IsReleased(firstBitmap!).Should().BeTrue();

        await vm.DisposeAsync();
    });
}
