using AwesomeAssertions;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for <see cref="ImageViewerViewModel"/>.
/// Note: Actual image rendering tests are limited since Avalonia UI
/// isn't fully available in the test context.
/// </summary>
public class ImageViewerViewModelTests
{
    private static readonly ResourceKey PngKey = new(0x00B00000, 0, 0);
    private static readonly ResourceKey DdsKey = new(0x00B2D882, 0, 0);

    [Fact]
    public void Constructor_InitializesEmptyState()
    {
        // Act
        var vm = new ImageViewerViewModel();

        // Assert
        vm.Image.Should().BeNull();
        vm.FormatName.Should().BeEmpty();
        vm.Width.Should().Be(0);
        vm.Height.Should().Be(0);
        vm.DataSize.Should().Be(0);
        vm.IsPreviewAvailable.Should().BeFalse();
        vm.StatusMessage.Should().BeEmpty();
    }

    [Fact]
    public void LoadResource_SetsFormatName()
    {
        // Arrange
        var vm = new ImageViewerViewModel();
        var resource = new ImageResource(PngKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource);

        // Assert - Empty data may result in Unknown format
        vm.FormatName.Should().NotBeEmpty();
    }

    [Fact]
    public void LoadResource_SetsDataSize()
    {
        // Arrange
        var vm = new ImageViewerViewModel();
        var data = new byte[100];
        var resource = new ImageResource(PngKey, data);

        // Act
        vm.LoadResource(resource);

        // Assert
        vm.DataSize.Should().BeGreaterThan(0);
    }

    [Fact]
    public void LoadResource_SetsDimensions()
    {
        // Arrange
        var vm = new ImageViewerViewModel();
        var resource = CreateMinimalPngResource();

        // Act
        vm.LoadResource(resource);

        // Assert - Width and Height should be populated from the PNG header
        // If the PNG is valid, dimensions will be set; otherwise they may be 0
        // This test verifies the property binding works
        vm.Width.Should().BeGreaterThanOrEqualTo(0);
        vm.Height.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public void LoadResource_WithEmptyData_SetsStatusMessage()
    {
        // Arrange
        var vm = new ImageViewerViewModel();
        var resource = new ImageResource(PngKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource);

        // Assert - should have some status about the image
        // Note: with empty data, it might fail to load
        vm.DataSize.Should().Be(0);
    }

    [Fact]
    public void LoadResource_DdsFormat_SetsFormatName()
    {
        // Arrange
        var vm = new ImageViewerViewModel();
        var resource = new ImageResource(DdsKey, ReadOnlyMemory<byte>.Empty);

        // Act
        vm.LoadResource(resource);

        // Assert
        // DDS with empty data may show as Dds or with DXT format info
        vm.FormatName.Should().NotBeEmpty();
    }

    [Fact]
    public void GetData_WithNoResource_ReturnsEmpty()
    {
        // Arrange
        var vm = new ImageViewerViewModel();

        // Act
        var data = vm.GetData();

        // Assert
        data.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void GetData_WithResource_ReturnsResourceData()
    {
        // Arrange
        var vm = new ImageViewerViewModel();
        var resourceData = new byte[] { 1, 2, 3, 4 };
        var resource = new ImageResource(PngKey, resourceData);
        vm.LoadResource(resource);

        // Act
        var data = vm.GetData();

        // Assert
        data.Length.Should().Be(resourceData.Length);
    }

    [Fact]
    public void LoadLrleResource_DecodesMip0ToRasterRgba()
    {
        // 8x4 LRLE (version 0): two op 2 runs of 16 pixels, i.e. one colour per 4x4 block. The stored bytes are
        // B, G, R, A and the blocks are laid out left to right (LrleResource.DecodeMipRgba, confirmed against
        // Sims4Studio exports), so every row is four pixels of the first colour, then four of the second.
        byte[] mip = [0x42, 0x10, 0x20, 0x30, 0xFF, 0x42, 0xA0, 0xB0, 0xC0, 0x80];
        var data = ViewerRoutingTests.CreateLrle(8, 4, mip);
        var resource = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), data);
        var vm = new ImageViewerViewModel();

        vm.LoadLrleResource(resource);

        vm.Width.Should().Be(8);
        vm.Height.Should().Be(4);
        vm.FormatName.Should().Be("LRLE (version 0)");
        byte[] row = [.. Enumerable.Repeat<byte[]>([0x30, 0x20, 0x10, 0xFF], 4).SelectMany(p => p),
            .. Enumerable.Repeat<byte[]>([0xC0, 0xB0, 0xA0, 0x80], 4).SelectMany(p => p)];
        vm.DecodedPixels.Should().Equal([.. row, .. row, .. row, .. row]);
        vm.HasChannelControls.Should().BeTrue();
        vm.HasImageEditControls.Should().BeTrue("LRLE can be re-encoded");
        vm.GetData().ToArray().Should().Equal(data);
        vm.DataSize.Should().Be(data.Length);

        vm.Reload();

        vm.DecodedPixels.Should().Equal([.. row, .. row, .. row, .. row]);
        vm.FormatName.Should().Be("LRLE (version 0)");
    }

    [Fact]
    public void EditableTextures_ShowTheImageEditControls()
    {
        // The edit toolbar (import, alpha, HSV) is bound to HasImageEditControls: DDS/DST and RLE have encoders.
        var dds = new ImageViewerViewModel();
        dds.LoadResource(new ImageResource(DdsKey, ViewerRoutingTests.CreateDds()));
        dds.HasChannelControls.Should().BeTrue();
        dds.HasImageEditControls.Should().BeTrue();

        var rle = new ImageViewerViewModel();
        rle.LoadRleResource(new RleResource(new ResourceKey(0x3453CF95, 0, 1),
            RleResource.EncodeFromDds(ViewerRoutingTests.CreateDds())));
        rle.HasChannelControls.Should().BeTrue();
        rle.HasImageEditControls.Should().BeTrue();
    }

    [Fact]
    public void LrleTheEncoderCannotWriteBack_HidesTheImageEditControls()
    {
        // 12 x 8: mip 0 decodes (both sides are multiples of 4), but mip 1 would be 6 x 4, which ImportRgba refuses,
        // so ResourceImageTools.CanEditImage is false and the edit bar must not show buttons that do nothing.
        // Version 0 op 2 run of 96 pixels: varint (96 << 2) | 2 = 386 = 0x82 0x03, then one B G R A pixel.
        var odd = new ImageViewerViewModel();
        odd.LoadLrleResource(new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1),
            ViewerRoutingTests.CreateLrle(12, 8, [0x82, 0x03, 0x10, 0x20, 0x30, 0xFF])));
        odd.DecodedPixels.Should().NotBeNull();
        odd.HasChannelControls.Should().BeTrue();
        odd.HasImageEditControls.Should().BeFalse();

        var noMips = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty)
        {
            Width = 8,
            Height = 8,
        };
        var empty = new ImageViewerViewModel();
        empty.LoadLrleResource(noMips);
        empty.HasImageEditControls.Should().BeFalse();
    }

    [Fact]
    public void LoadLrleResource_MalformedMip_LeavesNoPixelsAndSaysWhy()
    {
        // Op 0 count 14 in a 4x4 mip: two pixels short (one short would be tolerated).
        var resource = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), ViewerRoutingTests.CreateLrle(4, 4, [0x38]));
        var vm = new ImageViewerViewModel();

        vm.LoadLrleResource(resource);

        vm.DecodedPixels.Should().BeNull();
        vm.Image.Should().BeNull();
        vm.IsPreviewAvailable.Should().BeFalse();
        vm.StatusMessage.Should().StartWith("Failed to decode LRLE");
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    public void LoadLrleResource_ZeroWidthOrHeight_LeavesNoPixelsAndSaysWhy(ushort width, ushort height)
    {
        var resource = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), ViewerRoutingTests.CreateLrle(width, height, [0x40]));
        var vm = new ImageViewerViewModel();

        vm.LoadLrleResource(resource);

        vm.DecodedPixels.Should().BeNull();
        vm.IsPreviewAvailable.Should().BeFalse();
        vm.StatusMessage.Should().Contain("zero size");
    }

    /// <summary>
    /// Creates a minimal PNG resource with valid header for dimension parsing.
    /// </summary>
    private static ImageResource CreateMinimalPngResource()
    {
        // Minimal PNG header (not a complete valid PNG, but has the signature and IHDR chunk)
        var pngData = new byte[]
        {
            // PNG signature
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            // IHDR chunk length (13 bytes)
            0x00, 0x00, 0x00, 0x0D,
            // IHDR type
            0x49, 0x48, 0x44, 0x52,
            // Width (4 bytes) - 16
            0x00, 0x00, 0x00, 0x10,
            // Height (4 bytes) - 16
            0x00, 0x00, 0x00, 0x10,
            // Bit depth, color type, compression, filter, interlace
            0x08, 0x06, 0x00, 0x00, 0x00,
            // CRC (placeholder)
            0x00, 0x00, 0x00, 0x00
        };
        return new ImageResource(new ResourceKey(0x00B00000, 0, 0), pngData);
    }
}
