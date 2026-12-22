using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.Services;
using TS4Tools.UI.Tests.Mocks;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Image import (PNG/JPEG to DDS/DST/RLE) and the DDS panel edits: HSV shift, alpha from greyscale, delete alpha.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pi Extras/DDSPanel/DDSPanel.cs lines 417-462
/// (Import), 625-680 (HSVShift, SetAlphaFromGreyscale), s4pi Wrappers/ImageResource DdsFile.cs lines 1392-1560, and
/// s4pe Helpers/DDSHelper, RLEDDSHelper Import.cs (storing the DDS in the resource).
/// </remarks>
public sealed class ImageEditTests
{
    private static readonly ResourceKey DdsKey = new(ImageResourceFactory.DstType, 0, 1);
    private static readonly ResourceKey RleKey = new(RleResource.TypeId, 0, 2);
    private static readonly ResourceKey LrleKey = new(LrleResource.TypeId, 0, 3);
    private readonly MockFileSystemService _fileSystem = new();

    private static byte[] Solid(int width, int height, byte r, byte g, byte b, byte a = 255)
    {
        var rgba = new byte[width * height * 4];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = r;
            rgba[i + 1] = g;
            rgba[i + 2] = b;
            rgba[i + 3] = a;
        }
        return rgba;
    }

    private static byte[] SolidDds(byte r, byte g, byte b, byte a = 255, DdsFormat format = DdsFormat.Dxt5) =>
        DdsImage.FromRgba32(Solid(8, 8, r, g, b, a), 8, 8).SaveToDds(format);

    /// <summary>An LRLE (V002) of the given size, one solid colour.</summary>
    private static byte[] SolidLrle(int width, int height, byte r, byte g, byte b, byte a = 255)
    {
        var lrle = new LrleResource(LrleKey, ReadOnlyMemory<byte>.Empty);
        lrle.ImportRgba(Solid(width, height, r, g, b, a), width, height);
        return lrle.Data.ToArray();
    }

    private static async Task<LrleResource> ReadLrleAsync(DbpfPackage package) =>
        new(LrleKey, await package.GetResourceDataAsync(package.Find(LrleKey)!));

    private async Task<(MainWindowViewModel Vm, DbpfPackage Package)> OpenAsync(ResourceKey key, byte[] data)
    {
        var package = DbpfPackage.CreateNew();
        package.AddResource(key, data);
        var vm = new MainWindowViewModel(_fileSystem, new FakeDialogService(), _ => null)
        {
            ShellSettings = new AppSettings(),
            ImageDecoder = bytes => bytes.Length == 3 ? null : new DecodedImage(Solid(16, 8, 0, 0, 255), 16, 8)
        };
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == key);
        await vm.PendingSelectionTask;
        return (vm, package);
    }

    private static async Task<DdsImage> ReadDdsAsync(DbpfPackage package, ResourceKey key)
    {
        var data = await package.GetResourceDataAsync(package.Find(key)!);
        var image = new ImageResource(key, data);
        return DdsImage.Load(image.ToDds()!);
    }

    private static (byte R, byte G, byte B, byte A) Pixel(DdsImage image, int x, int y)
    {
        var rgba = image.ToRgba32();
        var o = ((y * image.Width) + x) * 4;
        return (rgba[o], rgba[o + 1], rgba[o + 2], rgba[o + 3]);
    }

    #region Import from image

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImageFile_AnotherResourceIsLoadedWhileTheFileIsRead_TheImageGoesIntoNoResource(bool alpha)
    {
        // GitHub issue 317: the window stays free while the file is read, so the user can load another resource before
        // a slow read returns. The late image must not go into it.
        var other = new ResourceKey(ImageResourceFactory.DstType, 0, 2);
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(255, 0, 0));
        package.AddResource(other, SolidDds(0, 255, 0));
        await vm.AttachPackageAsync(package, "");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == DdsKey);
        await vm.PendingSelectionTask;
        _fileSystem.SetupFile("/in/late.png", [1, 2, 3, 4]);
        var read = new TaskCompletionSource();
        _fileSystem.BeforeReadBytes = _ => read.Task;

        var import = alpha ? vm.SetAlphaFromGreyscaleFileAsync("/in/late.png") : vm.ImportImageIntoCurrentAsync("/in/late.png");
        vm.SelectedResource = vm.Resources.Single(r => r.Key == other);
        await vm.PendingSelectionTask;
        read.SetResult();

        (await import).Should().BeFalse();
        vm.IsResourceDirty.Should().BeFalse("the resource loaded now is not the one the user imported into");
        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportOtherResourceLoadedStatus("late.png"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImageFile_TheSameResourceIsEditedWhileTheFileIsRead_TheEditStays(bool alpha)
    {
        // Review of GitHub issue 317: an edit keeps the same wrapper object, so the check of the wrapper alone let the
        // late image overwrite the edit with no word.
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(255, 0, 0, 128));
        _fileSystem.SetupFile("/in/late.png", [1, 2, 3, 4]);
        var read = new TaskCompletionSource();
        _fileSystem.BeforeReadBytes = _ => read.Task;

        var import = alpha ? vm.SetAlphaFromGreyscaleFileAsync("/in/late.png") : vm.ImportImageIntoCurrentAsync("/in/late.png");
        vm.DeleteAlphaChannelCommand.Execute(null);
        read.SetResult();

        (await import).Should().BeFalse();
        vm.StatusMessage.Should().Be(MainWindowViewModel.ImportResourceChangedStatus("late.png"));
        vm.CommitCommand.Execute(null);
        var image = await ReadDdsAsync(package, DdsKey);
        image.Width.Should().Be(8, "the image of the late read went nowhere");
        Pixel(image, 0, 0).A.Should().Be(255, "the edit made during the read stays");
    }

    [Fact]
    public async Task ImportImage_IntoDds_StoresAConvertedDdsOnCommit()
    {
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(255, 0, 0));
        vm.CanEditDdsImage.Should().BeTrue();
        vm.HasViewerTools.Should().BeTrue();
        _fileSystem.SetupFile("/in/pic.png", [1, 2, 3, 4]);

        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var image = await ReadDdsAsync(package, DdsKey);
        (image.Width, image.Height).Should().Be((16, 8));
        var (r, g, b, a) = Pixel(image, 3, 3);
        (r, g, b, a).Should().Be((0, 0, 255, 255));
    }

    [Fact]
    public async Task ImportImage_IntoDst_KeepsTheDstLayout()
    {
        var dst = DstDecoder.ImportToDst(SolidDds(255, 0, 0));
        var (vm, package) = await OpenAsync(DdsKey, dst);
        _fileSystem.SetupFile("/in/pic.jpg", [1, 2, 3, 4]);

        (await vm.ImportImageIntoCurrentAsync("/in/pic.jpg")).Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var data = await package.GetResourceDataAsync(package.Find(DdsKey)!);
        DstDecoder.IsDst(data.Span).Should().BeTrue();
        var image = new ImageResource(DdsKey, data);
        image.Width.Should().Be(16);
        image.DxtFormat.Should().Be(DxtFormat.Dxt5);
    }

    [Fact]
    public async Task ExportDds_FromShuffledDst_IsAPlainDds()
    {
        var dst = DstDecoder.ImportToDst(SolidDds(255, 0, 0));
        var (vm, _) = await OpenAsync(DdsKey, dst);
        _fileSystem.SetupFile("/in/x", [1]);

        (await vm.ExportCurrentAsync(ResourceExportKind.Dds, "/out/a.dds")).Should().BeTrue();

        var exported = _fileSystem.WrittenFiles["/out/a.dds"];
        DstDecoder.IsDst(exported).Should().BeFalse("the export is unshuffled");
        Pixel(DdsImage.Load(exported), 1, 1).R.Should().BeGreaterThan(200);
    }

    [Fact]
    public async Task ImportImage_IntoDxt1_StaysDxt1()
    {
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(255, 0, 0, format: DdsFormat.Dxt1));
        _fileSystem.SetupFile("/in/pic.png", [1, 2, 3, 4]);

        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeTrue();
        vm.CommitCommand.Execute(null);

        new ImageResource(DdsKey, await package.GetResourceDataAsync(package.Find(DdsKey)!)).DxtFormat.Should().Be(DxtFormat.Dxt1);
    }

    [Fact]
    public async Task ImportImage_IntoRle_ReencodesAsRle()
    {
        var (vm, package) = await OpenAsync(RleKey, RleResource.EncodeFromDds(SolidDds(255, 0, 0)));
        vm.CanEditDdsImage.Should().BeTrue();
        _fileSystem.SetupFile("/in/pic.png", [1, 2, 3, 4]);

        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var rle = new RleResource(RleKey, await package.GetResourceDataAsync(package.Find(RleKey)!));
        rle.Width.Should().Be(16);
        rle.Version.Should().Be(RleVersion.Rle2);
    }

    [Fact]
    public async Task ImportImage_NotAnImage_ReportsAndChangesNothing()
    {
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(255, 0, 0));
        _fileSystem.SetupFile("/in/bad.png", [1, 2, 3]); // the test decoder rejects 3 byte files

        (await vm.ImportImageIntoCurrentAsync("/in/bad.png")).Should().BeFalse();

        vm.IsResourceDirty.Should().BeFalse();
        vm.StatusMessage.Should().Contain("not a PNG or JPEG");
        (await ReadDdsAsync(package, DdsKey)).Width.Should().Be(8);
    }

    [Fact]
    public async Task EditTools_AreNotOfferedForOtherResources()
    {
        var key = new ResourceKey(0x00AA0001, 0, 1);
        var (vm, _) = await OpenAsync(key, [1, 2, 3, 4, 5]);

        vm.CanEditDdsImage.Should().BeFalse();
        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeFalse();
        vm.ImportImageCommand.CanExecute(null).Should().BeTrue(); // the command guards itself
    }

    #endregion

    #region LRLE

    [Fact]
    public async Task ImportImage_IntoLrle_ReencodesAsV002()
    {
        var (vm, package) = await OpenAsync(LrleKey, SolidLrle(16, 8, 255, 0, 0));
        vm.CanEditDdsImage.Should().BeTrue();
        _fileSystem.SetupFile("/in/pic.png", [1, 2, 3, 4]);

        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeTrue();
        vm.StatusMessage.Should().NotContain("scaled");
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var lrle = await ReadLrleAsync(package);
        lrle.Version.Should().Be(LrleResource.VersionV002);
        (lrle.Width, lrle.Height).Should().Be((16, 8));
        lrle.DecodeMipRgba(0).Chunk(4).Should().AllSatisfy(p => p.Should().Equal(0, 0, 255, 255));
    }

    [Fact]
    public async Task ImportImage_IntoLrleOfAnotherSize_ScalesToTheResourceSize()
    {
        var (vm, package) = await OpenAsync(LrleKey, SolidLrle(32, 16, 255, 0, 0));
        _fileSystem.SetupFile("/in/pic.png", [1, 2, 3, 4]); // the fake decoder returns a 16x8 blue image

        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeTrue();
        vm.StatusMessage.Should().Be("Imported pic.png, scaled to 32 x 16 - commit to keep the change");
        vm.CommitCommand.Execute(null);

        var lrle = await ReadLrleAsync(package);
        lrle.Version.Should().Be(LrleResource.VersionV002);
        (lrle.Width, lrle.Height).Should().Be((32, 16));
        var pixels = lrle.DecodeMipRgba(0);
        pixels.Should().HaveCount(32 * 16 * 4);
        pixels.Chunk(4).Should().AllSatisfy(p => p.Should().Equal(0, 0, 255, 255));
    }

    [Fact]
    public async Task ImportImage_IntoLrle_ShowsTheNewPixelsInTheViewer()
    {
        var (vm, _) = await OpenAsync(LrleKey, SolidLrle(16, 8, 255, 0, 0));
        var viewer = vm.CurrentEditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        _fileSystem.SetupFile("/in/pic.png", [1, 2, 3, 4]);

        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeTrue();

        viewer.DecodedPixels!.Take(4).Should().Equal(0, 0, 255, 255);
    }

    [Fact]
    public async Task ApplyHsvShift_OnLrle_ReencodesIt()
    {
        var (vm, package) = await OpenAsync(LrleKey, SolidLrle(8, 8, 255, 0, 0));
        var viewer = vm.CurrentEditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;

        viewer.HueShift = 1f / 3f; // red -> green
        vm.ApplyHsvShiftCommand.Execute(null);
        vm.CommitCommand.Execute(null);

        var lrle = await ReadLrleAsync(package);
        lrle.Version.Should().Be(LrleResource.VersionV002);
        var p = lrle.DecodeMipRgba(0);
        p[1].Should().BeGreaterThan(200);
        p[0].Should().BeLessThan(60);
        p[3].Should().Be(255);
    }

    [Fact]
    public async Task DeleteAlphaChannel_OnLrle_MakesTheImageOpaque()
    {
        var (vm, package) = await OpenAsync(LrleKey, SolidLrle(8, 8, 10, 200, 30, 64));

        vm.DeleteAlphaChannelCommand.Execute(null);
        vm.CommitCommand.Execute(null);

        var lrle = await ReadLrleAsync(package);
        lrle.DecodeMipRgba(0).Chunk(4).Should().AllSatisfy(p => p[3].Should().Be(255));
    }

    /// <summary>An 8x8 LRLE (V002) of distinct colours whose mip 0 is cut 3 bytes short, so it does not decode.</summary>
    private static byte[] CorruptLrle()
    {
        var rgba = new byte[8 * 8 * 4];
        for (var i = 0; i < 64; i++)
        {
            rgba[i * 4] = (byte)(i * 4);
            rgba[(i * 4) + 1] = (byte)(255 - (i * 4));
            rgba[(i * 4) + 2] = (byte)i;
            rgba[(i * 4) + 3] = 255;
        }
        var lrle = new LrleResource(LrleKey, ReadOnlyMemory<byte>.Empty);
        lrle.ImportRgba(rgba, 8, 8);
        lrle.Mips[0] = lrle.Mips[0][..^3];
        var data = lrle.Data.ToArray();

        var reparsed = new LrleResource(LrleKey, data);
        var decode = () => reparsed.DecodeMipRgba(0);
        decode.Should().Throw<ResourceFormatException>("the test needs a mip 0 that does not decode");
        return data;
    }

    [Fact]
    public async Task EditCommands_OnLrleWhoseMip0DoesNotDecode_ReportAnErrorInTheStatus()
    {
        var data = CorruptLrle();
        var (vm, package) = await OpenAsync(LrleKey, data);
        vm.CanEditDdsImage.Should().BeTrue("only the dimensions are checked, not the pixels");

        var delete = () => vm.DeleteAlphaChannelCommand.Execute(null);
        delete.Should().NotThrow();
        vm.StatusMessage.Should().StartWith("Image edit error: ");
        vm.IsResourceDirty.Should().BeFalse();

        // The mip does not decode, so there is no image viewer and no HSV sliders: the HSV command has no shift to
        // apply and does nothing. It never reaches the decoder.
        vm.CurrentEditorViewModel.Should().NotBeOfType<ImageViewerViewModel>();
        vm.StatusMessage = "";
        var hsv = () => vm.ApplyHsvShiftCommand.Execute(null);
        hsv.Should().NotThrow();
        vm.StatusMessage.Should().BeEmpty();
        vm.IsResourceDirty.Should().BeFalse();

        // Import does not decode the old pixels, so it still replaces the image.
        _fileSystem.SetupFile("/in/pic.png", [1, 2, 3, 4]);
        (await vm.ImportImageIntoCurrentAsync("/in/pic.png")).Should().BeTrue();
        vm.StatusMessage.Should().StartWith("Imported pic.png");
        vm.CommitCommand.Execute(null);
        var lrle = await ReadLrleAsync(package);
        (lrle.Width, lrle.Height).Should().Be((8, 8));
        lrle.DecodeMipRgba(0).Chunk(4).Should().AllSatisfy(p => p.Should().Equal(0, 0, 255, 255));
    }

    #endregion

    #region HSV and alpha

    [Fact]
    public async Task ApplyHsvShift_ChangesThePixelsPermanently_AndResetsTheSliders()
    {
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(255, 0, 0));
        var viewer = vm.CurrentEditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        viewer.DecodedPixels.Should().NotBeNull();

        viewer.HueShift = 1f / 3f; // red -> green
        viewer.IsHsvNeutral.Should().BeFalse();
        var preview = viewer.PreviewPixels!;
        preview[1].Should().BeGreaterThan(200, "the preview shows the shifted colour");
        preview[0].Should().BeLessThan(60);
        viewer.DecodedPixels![0].Should().BeGreaterThan(200, "the stored pixels are untouched until applied");

        vm.ApplyHsvShiftCommand.Execute(null);

        viewer.IsHsvNeutral.Should().BeTrue();
        vm.IsResourceDirty.Should().BeTrue();
        vm.CommitCommand.Execute(null);
        var (r, g, b, a) = Pixel(await ReadDdsAsync(package, DdsKey), 2, 2);
        g.Should().BeGreaterThan(200);
        r.Should().BeLessThan(60);
        b.Should().BeLessThan(60);
        a.Should().Be(255);
    }

    [Fact]
    public async Task ApplyHsvShift_WithNeutralSliders_DoesNothing()
    {
        var (vm, _) = await OpenAsync(DdsKey, SolidDds(255, 0, 0));

        vm.ApplyHsvShiftCommand.Execute(null);

        vm.IsResourceDirty.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteAlphaChannel_MakesTheImageOpaque()
    {
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(10, 200, 30, 64));

        vm.DeleteAlphaChannelCommand.Execute(null);
        vm.CommitCommand.Execute(null);

        var image = await ReadDdsAsync(package, DdsKey);
        Pixel(image, 1, 1).A.Should().Be(255);
        image.AlphaDepth.Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task AlphaFromGreyscale_UsesTheAverageOfTheImageChannels()
    {
        var (vm, package) = await OpenAsync(DdsKey, SolidDds(10, 200, 30));
        // 16x8 solid (30, 30, 30) greyscale source: alpha = (30 + 30 + 30) / 3
        vm.ImageDecoder = _ => new DecodedImage(Solid(16, 8, 30, 30, 30), 16, 8);
        _fileSystem.SetupFile("/in/grey.png", [1, 2, 3, 4]);

        (await vm.SetAlphaFromGreyscaleFileAsync("/in/grey.png")).Should().BeTrue();
        vm.CommitCommand.Execute(null);

        var image = await ReadDdsAsync(package, DdsKey);
        image.Width.Should().Be(8, "only the alpha channel changes");
        Pixel(image, 2, 2).A.Should().BeInRange(28, 32);
        image.AlphaDepth.Should().Be(5);
    }

    [Fact]
    public async Task Edits_OnRle_StayRle()
    {
        var (vm, package) = await OpenAsync(RleKey, RleResource.EncodeFromDds(SolidDds(255, 0, 0)));

        vm.DeleteAlphaChannelCommand.Execute(null);
        vm.CommitCommand.Execute(null);

        var rle = new RleResource(RleKey, await package.GetResourceDataAsync(package.Find(RleKey)!));
        rle.Width.Should().Be(8);
        rle.ToDds().Should().NotBeNull();
    }

    #endregion
}
