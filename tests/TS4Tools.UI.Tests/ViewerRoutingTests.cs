using AwesomeAssertions;
using SkiaSharp;
using TS4Tools.Resources;
using TS4Tools.UI.Services;
using TS4Tools.UI.ViewModels.Editors;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.CatalogResource;
using TS4Tools.Wrappers.MediaResource;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Registry-based viewer selection.
/// </summary>
/// <remarks>
/// Legacy behaviour under test: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 2644-2670 (wrapper resolved
/// through WrapperDealer, AlwaysDefault = HexOnly) and 2947-2983 (GetPreviewControl fallbacks), and
/// legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs (DDS/RLE controls gated by EnableDDSPreview).
/// </remarks>
public sealed class ViewerRoutingTests
{
    private static readonly ResourceViewerOptions Defaults = new(false, true, false, false, PrettyPrintXml: true);

    private static ResourceHandlerRegistry CreateRegistry() =>
        WrapperRegistryService.CreateRegistry([], null, out _, out _);

    private static uint TypeOf<TFactory>(ResourceHandlerRegistry registry) =>
        registry.TypeMap.First(kv => kv.Value == typeof(TFactory)).Key;

    private static ResourceViewerSelection Route<TFactory>(ResourceViewerOptions? options = null)
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(TypeOf<TFactory>(registry), 0, 1);
        var data = registry.CreateNewResource(key).Data;
        return ResourceViewerFactory.Create(key, data, registry, options ?? Defaults);
    }

    internal static byte[] CreateDds(int width = 8, int height = 8)
    {
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = (byte)(i * 7);
            rgba[i + 1] = 0x80;
            rgba[i + 2] = 0x20;
            rgba[i + 3] = 0xFF;
        }
        return DdsImage.FromRgba32(rgba, width, height).SaveToDds(DdsFormat.Dxt5);
    }

    /// <summary>An LRLE (version 0) resource with one mip, laid out as LrleResource documents.</summary>
    internal static byte[] CreateLrle(ushort width, ushort height, byte[] mip)
    {
        var data = new byte[20 + mip.Length];
        "LRLE"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), width);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), height);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), 1);   // one mip, at offset 0 (bytes 16-19)
        mip.CopyTo(data, 20);
        return data;
    }

    [Fact]
    public void StringTable_RoutesToStblEditor()
    {
        var selection = Route<StblResourceFactory>();
        selection.Kind.Should().Be(ResourceViewKind.StringTable);
        selection.EditorViewModel.Should().BeOfType<StblEditorViewModel>();
        selection.Wrapper.Should().BeOfType<StblResource>();
    }

    [Fact]
    public void AllTextTypes_RouteToTextEditor()
    {
        var registry = CreateRegistry();
        foreach (var type in TextResourceFactory.SupportedTypes.Take(10).Append(TextResourceFactory.JazzTuningType))
        {
            var key = new ResourceKey(type, 0, 1);
            var selection = ResourceViewerFactory.Create(key, "<I/>"u8.ToArray(), registry, Defaults);
            selection.EditorViewModel.Should().BeOfType<TextEditorViewModel>($"type 0x{type:X8} is a text type");
        }
    }

    /// <summary>
    /// The start of a state machine in the binary form ("DATA"), which the game uses for each of its state machines.
    /// It is not valid UTF-8 and does not parse as a real state machine.
    /// </summary>
    internal static readonly byte[] BinaryStateMachine =
        [0x44, 0x41, 0x54, 0x41, 0x01, 0x01, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xD9, 0x54, 0xBE, 0xCE, 0xC5, 0x9D, 0x1C, 0x81];

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void BinaryStateMachine_RoutesToHex_NotToTheTextEditor(bool fallbackHex, bool fallbackText)
    {
        // Issue #264: the text editor would show the lossy text of the bytes, and the wrapper refuses each edit of it.
        var key = new ResourceKey(TextResourceFactory.JazzTuningType, 0, 1);
        var selection = ResourceViewerFactory.Create(key, BinaryStateMachine, CreateRegistry(),
            Defaults with { EnableFallbackHexPreview = fallbackHex, EnableFallbackTextPreview = fallbackText });

        selection.Kind.Should().Be(ResourceViewKind.Hex);
        var hex = selection.EditorViewModel.Should().BeOfType<HexViewerViewModel>().Subject;
        hex.DataLength.Should().Be(BinaryStateMachine.Length);
        hex.Note.Should().Be(ResourceViewerFactory.NotTextNote, "the user expects text for this type");
        var wrapper = selection.Wrapper.Should().BeOfType<TextResource>("the property grid still gets the wrapper").Subject;
        wrapper.CanSetText.Should().BeFalse();
        wrapper.Data.ToArray().Should().Equal(BinaryStateMachine);
    }

    /// <summary>
    /// Tuning text with one byte that is not valid UTF-8 (a letter in a one-byte encoding): the text editor would
    /// write a replacement character in its place, so the resource shows as hex with the reason.
    /// </summary>
    [Fact]
    public void TextWithAByteThatIsNotValid_RoutesToHex_WithTheReason()
    {
        byte[] data = [.. "<I n=\"caf"u8, 0xE9, .. "\"/>"u8];
        var selection = ResourceViewerFactory.Create(new ResourceKey(0x03B33DDF, 0, 1), data, CreateRegistry(),
            Defaults with { EnableFallbackTextPreview = true });

        selection.Kind.Should().Be(ResourceViewKind.Hex);
        selection.EditorViewModel.Should().BeOfType<HexViewerViewModel>()
            .Which.Note.Should().Be(ResourceViewerFactory.NotTextNote);
    }

    [Fact]
    public void HexViewOfATypeWithNoWrapper_HasNoNote()
    {
        var selection = ResourceViewerFactory.Create(new ResourceKey(0xDEADBEEF, 0, 1), new byte[] { 0, 1, 2, 3 },
            CreateRegistry(), Defaults with { EnableFallbackHexPreview = true });

        selection.EditorViewModel.Should().BeOfType<HexViewerViewModel>().Which.Note.Should().BeNull();
    }

    [Fact]
    public void StateMachineXml_RoutesToTheTextEditor()
    {
        var data = "<ASM name=\"Test\"><Actor name=\"x\" type=\"Sim\" /></ASM>"u8.ToArray();
        var selection = ResourceViewerFactory.Create(new ResourceKey(TextResourceFactory.JazzTuningType, 0, 1), data,
            CreateRegistry(), Defaults with { EnableFallbackHexPreview = true });

        selection.Kind.Should().Be(ResourceViewKind.Text);
        selection.EditorViewModel.Should().BeOfType<TextEditorViewModel>();
        selection.Wrapper.Should().BeOfType<TextResource>().Which.CanSetText.Should().BeTrue();
    }

    [Fact]
    public void ImageTypes_RouteToImageViewer()
    {
        var registry = CreateRegistry();
        foreach (var type in ImageResourceFactory.SupportedTypes.Take(5))
        {
            var selection = ResourceViewerFactory.Create(new ResourceKey(type, 0, 1), ReadOnlyMemory<byte>.Empty, registry, Defaults);
            selection.Kind.Should().Be(ResourceViewKind.Image);
            selection.EditorViewModel.Should().BeOfType<ImageViewerViewModel>();
        }
    }

    [Fact]
    public void DstTexture_RoutesToImageViewer_WhenDdsPreviewEnabled()
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(ImageResourceFactory.DstType, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateDds(), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Image);
        var viewer = selection.EditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        viewer.Width.Should().Be(8);
    }

    [Fact]
    public void DstTexture_FallsBackToHex_WhenDdsPreviewDisabled()
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(ImageResourceFactory.DstType, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateDds(), registry, Defaults with { EnableDdsPreview = false });

        selection.Kind.Should().Be(ResourceViewKind.Hex);
        selection.Wrapper.Should().BeOfType<ImageResource>("the property grid still gets the wrapper");
    }

    [Fact]
    public void ImageType_WithUnrecognisedBytes_FallsBackToHex()
    {
        // Source: MainForm.cs lines 2956-2975 - data no control can show gets the hex view, not a blank image viewer.
        var registry = CreateRegistry();
        var key = new ResourceKey(ImageResourceFactory.PlainDdsType, 0, 1);
        byte[] notAnImage = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15];
        var selection = ResourceViewerFactory.Create(key, notAnImage, registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Hex);
        selection.Wrapper.Should().BeOfType<ImageResource>("the property grid still gets the wrapper");
    }

    [Fact]
    public void PlainDdsType_RoutesToImageViewer()
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(ImageResourceFactory.PlainDdsType, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateDds(), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Image);
        selection.EditorViewModel.Should().BeOfType<ImageViewerViewModel>();
    }

    [Fact]
    public void LegacyDdsType_WithDefaultWrapper_GetsDdsPreview()
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(ResourceViewerFactory.LegacyDdsType, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateDds(), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Image);
        selection.Wrapper.Should().BeOfType<ImageResource>();
    }

    [Fact]
    public void RleTexture_RoutesToImageViewer()
    {
        var selection = Route<RleResourceFactory>();
        selection.Kind.Should().Be(ResourceViewKind.Image);
        selection.Wrapper.Should().BeOfType<RleResource>();
    }

    [Fact]
    public void LrleTexture_RoutesToImageViewer()
    {
        // 4x4 version 0, op 2 count 16: one colour stored B G R A = 01 02 03 FF.
        var registry = CreateRegistry();
        var key = new ResourceKey(LrleResource.TypeId, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateLrle(4, 4, [0x42, 0x01, 0x02, 0x03, 0xFF]), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Image);
        selection.Wrapper.Should().BeOfType<LrleResource>();
        var viewer = selection.EditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        viewer.DecodedPixels!.Chunk(4).Should().HaveCount(16).And.AllSatisfy(p => p.Should().Equal(0x03, 0x02, 0x01, 0xFF));
    }

    [Theory]
    [InlineData(new byte[] { 0x38 })]             // two pixels short
    [InlineData(new byte[] { 0x40, 0x00 })]       // a byte left over after the 16 pixels
    public void LrleTexture_WithUndecodableMip_FallsBackToValueView(byte[] mip)
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(LrleResource.TypeId, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateLrle(4, 4, mip), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Value);
        var value = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Subject;
        selection.Wrapper.Should().BeOfType<LrleResource>("the property grid still gets the wrapper");

        // The Value view says why there is no picture, and still says so after a refresh.
        value.Text.Should().StartWith("(LRLE preview not available: Failed to decode LRLE");
        value.Refresh();
        value.Text.Should().StartWith("(LRLE preview not available: Failed to decode LRLE");
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(4, 0)]
    [InlineData(0, 0)]
    public void LrleTexture_WithZeroWidthOrHeight_FallsBackToValueView(ushort width, ushort height)
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(LrleResource.TypeId, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateLrle(width, height, [0x40]), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Value);
        selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>();
        selection.Wrapper.Should().BeOfType<LrleResource>();
    }

    [Theory]
    [InlineData(6, 5)]
    [InlineData(4, 6)]
    public void LrleTexture_WithSideNotAMultipleOf4_FallsBackToValueView(ushort width, ushort height)
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(LrleResource.TypeId, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateLrle(width, height, [0x40]), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Value);
    }

    [Fact]
    public void LrleTexture_WithoutMips_FallsBackToValueView()
    {
        Route<LrleResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
    }

    [Fact]
    public void LrleTexture_FallsBackToHex_WhenDdsPreviewDisabled()
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(LrleResource.TypeId, 0, 1);
        var selection = ResourceViewerFactory.Create(key, CreateLrle(4, 4, [0x40]), registry, Defaults with { EnableDdsPreview = false });

        selection.Kind.Should().Be(ResourceViewKind.Hex);
        selection.Wrapper.Should().BeOfType<LrleResource>();
    }

    [Fact]
    public void LrleType_HoldingRle2Data_PreviewsThroughTheRlePath()
    {
        // Mods store DXT5/RLE2 textures under the LRLE type id; LrleResourceFactory hands them to RleResource.
        var registry = CreateRegistry();
        var key = new ResourceKey(LrleResource.TypeId, 0, 1);
        var selection = ResourceViewerFactory.Create(key, RleResource.EncodeFromDds(CreateDds(8, 8)), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Image);
        selection.Wrapper.Should().BeOfType<RleResource>();
        var viewer = selection.EditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        viewer.FormatName.Should().StartWith("RLE");
        viewer.DecodedPixels.Should().HaveCount(8 * 8 * 4);
    }

    [Fact]
    public void LrleTexture_IsEditable_ButHasNoDdsImportOrExport()
    {
        var lrle = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), CreateLrle(4, 4, [0x40]));

        ResourceImageTools.CanEditImage(lrle).Should().BeTrue("ImportRgba can re-encode it at its own size");
        ResourceImageTools.CanImport(lrle, ResourceImportKind.Dds).Should().BeFalse();
        ResourceImageTools.CanImport(lrle, ResourceImportKind.DdsToDst).Should().BeFalse();
        ResourceImageTools.CanExport(lrle, ResourceExportKind.Dds).Should().BeFalse();
    }

    [Fact]
    public void LrleTexture_WithASideOverTheDdsImageLimit_IsNotEditable()
    {
        // The encoder accepts 32768 x 4, but the edits run through DdsImage, which stops at 16384 per side.
        var lrle = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), CreateLrle(4, 4, [0x40]));
        lrle.Width = 32768;
        LrleResource.CanEncode(lrle.Width, lrle.Height).Should().BeTrue();

        ResourceImageTools.CanEditImage(lrle).Should().BeFalse();

        lrle.Width = DdsImage.MaxDimension;
        ResourceImageTools.CanEditImage(lrle).Should().BeTrue();
    }

    [Fact]
    public void LrleTexture_WithoutMips_IsNotEditable()
    {
        var lrle = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);
        lrle.Width = 8;
        lrle.Height = 8;

        ResourceImageTools.CanEditImage(lrle).Should().BeFalse();
    }

    [Theory]
    [InlineData(6, 4)]
    [InlineData(4, 6)]
    [InlineData(0, 4)]
    [InlineData(12, 8)]   // 12 >> 1 = 6, and 8 gives 2 mips
    public void LrleTexture_WithSidesTheEncoderRefuses_IsNotEditable(int width, int height)
    {
        var lrle = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 1), CreateLrle(4, 4, [0x40]));
        lrle.Width = (ushort)width;
        lrle.Height = (ushort)height;

        ResourceImageTools.CanEditImage(lrle).Should().BeFalse();
    }

    [Fact]
    public void Thumbnail_RoutesToImageViewer()
    {
        var selection = Route<ThumbnailResourceFactory>();
        selection.Kind.Should().Be(ResourceViewKind.Image);
        selection.Wrapper.Should().BeOfType<ThumbnailResource>();
    }

    [Fact]
    public void BlueprintImage_RoutesToImageViewer_AndEmptyToValueView()
    {
        // The de-obfuscated picture of a blueprint image is shown like a thumbnail; an empty one has no picture.
        Route<BlueprintImageResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);

        using var bitmap = new SKBitmap(6, 4);
        bitmap.Erase(SKColors.Green);
        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        var jpeg = encoded.ToArray();
        var data = new byte[BlueprintImageResource.HeaderSize + jpeg.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)jpeg.Length);
        BlueprintImageResource.TransformPayload(jpeg).CopyTo(data, BlueprintImageResource.HeaderSize);
        var key = new ResourceKey(BlueprintImageResource.TypeId, 2, 1);

        var selection = ResourceViewerFactory.Create(key, data, CreateRegistry(), Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Image);
        selection.Wrapper.Should().BeOfType<BlueprintImageResource>();
        var vm = selection.EditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        vm.FormatName.Should().Be("JFIF");
        vm.DataSize.Should().Be(jpeg.Length, "the viewer gets the decoded picture, not the obfuscated resource");
    }

    [Fact]
    public void BlueprintImage_WithAlfaSegment_ShowsTheAlphaComposite()
    {
        // Every blueprint picture in game data carries an ALFA alpha PNG right after its JFIF APP0 segment, which is
        // where legacy ThumbnailResource.cs lines 119-123 looks for it: the segment starts at offset 20, so "ALFA" is
        // at offset 24.
        using var colour = new SKBitmap(6, 4);
        colour.Erase(SKColors.Green);
        using var colourImage = SKImage.FromBitmap(colour);
        using var encodedJpeg = colourImage.Encode(SKEncodedImageFormat.Jpeg, 90);
        var plainJpeg = encodedJpeg.ToArray();
        plainJpeg.AsSpan(0, 11).ToArray().Should().Equal(
            [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00],
            "the ALFA segment goes after a 16-byte JFIF APP0 segment");

        using var alpha = new SKBitmap(6, 4);
        alpha.Erase(SKColors.Red);
        using var alphaImage = SKImage.FromBitmap(alpha);
        using var encodedPng = alphaImage.Encode(SKEncodedImageFormat.Png, 100);
        var png = encodedPng.ToArray();

        var alfa = new byte[12 + png.Length];
        alfa[0] = 0xFF;
        alfa[1] = 0xE0;
        BinaryPrimitives.WriteUInt16BigEndian(alfa.AsSpan(2), (ushort)(10 + png.Length));
        "ALFA"u8.CopyTo(alfa.AsSpan(4));
        BinaryPrimitives.WriteUInt32BigEndian(alfa.AsSpan(8), (uint)png.Length);
        png.CopyTo(alfa.AsSpan(12));
        byte[] jpeg = [.. plainJpeg.AsSpan(0, 20), .. alfa, .. plainJpeg.AsSpan(20)];

        var data = new byte[BlueprintImageResource.HeaderSize + jpeg.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)jpeg.Length);
        BlueprintImageResource.TransformPayload(jpeg).CopyTo(data, BlueprintImageResource.HeaderSize);
        var key = new ResourceKey(BlueprintImageResource.TypeId, 2, 1);

        var selection = ResourceViewerFactory.Create(key, data, CreateRegistry(), Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Image);
        ((BlueprintImageResource)selection.Wrapper!).HasEmbeddedAlpha.Should().BeTrue();
        var vm = selection.EditorViewModel.Should().BeOfType<ImageViewerViewModel>().Subject;
        vm.FormatName.Should().Be("JFIF (with ALFA alpha)");
        vm.Width.Should().Be(6);
        vm.Height.Should().Be(4);
    }

    [Fact]
    public void AllCatalogFamilies_RouteToCatalogViewer()
    {
        Route<CobjResourceFactory>().EditorViewModel.Should().BeOfType<CatalogViewerViewModel>();
        Route<CflrResourceFactory>().EditorViewModel.Should().BeOfType<CatalogViewerViewModel>();
        Route<CwalResourceFactory>().EditorViewModel.Should().BeOfType<CatalogViewerViewModel>();
        Route<A8f7b517CatalogResourceFactory>().EditorViewModel.Should().BeOfType<CatalogViewerViewModel>();
        Route<RoofStyleResourceFactory>().Kind.Should().Be(ResourceViewKind.Catalog);
    }

    [Fact]
    public void Rcol_RoutesToRcolViewer()
    {
        Route<RcolResourceFactory>().EditorViewModel.Should().BeOfType<RcolViewerViewModel>();
        Route<GeomResourceFactory>().EditorViewModel.Should().BeOfType<RcolViewerViewModel>();
    }

    [Fact]
    public void SimDataAndDeformerMap_RouteToDedicatedViewers()
    {
        Route<SimDataResourceFactory>().EditorViewModel.Should().BeOfType<SimDataViewerViewModel>();
        Route<DeformerMapResourceFactory>().EditorViewModel.Should().BeOfType<DeformerMapViewerViewModel>();
    }

    [Fact]
    public void OtherWrappers_RouteToValueView()
    {
        Route<CasPartResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<BoneResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<SkinToneResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<ThumResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<RigResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);

        var selection = Route<ComplateResourceFactory>();
        selection.Kind.Should().Be(ResourceViewKind.Value);
        selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which.Text.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void MediaWrappers_RouteToValueView()
    {
        // Font, cursor, EA video and Scaleform wrappers have no dedicated editor: they take the default branch of
        // ResourceViewerFactory.CreateForWrapper and show their properties as text (they opened as hex before they
        // had wrappers). Pinned so a change of view is deliberate.
        Route<FontResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<CursorResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<VideoResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<ScaleformResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
    }

    [Fact]
    public void PickleProtobufAndBlueprintWrappers_RouteToValueView()
    {
        // The pickle container, TRAY, HHBN, blueprint and combined tuning wrappers have no dedicated editor: they show
        // their properties as text (ResourceViewerFactory.CreateForWrapper). Pinned so a change of view is deliberate.
        // Route uses an empty resource, which every one of these wrappers accepts and which takes the default branch;
        // combined tuning with data adds its XML to the same view (see the CombinedTuning tests below).
        Route<PythonPickleResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<TrayItemResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<HouseholdBinaryResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<BlueprintResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<CombinedTuningResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
    }

    [Fact]
    public void SimulationDescriptionWrappers_RouteToValueView()
    {
        // The lot, world, region and household descriptions, the pelt brush, the CAS color palette and the sync point
        // schema have no dedicated editor: they show their properties as text
        // (ResourceViewerFactory.CreateForWrapper). Pinned so a change of view is deliberate.
        Route<LotDescriptionResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<WorldDescriptionResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<RegionDescriptionResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<HouseholdDescriptionResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<PeltBrushResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<CasColorPaletteResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<SyncPointSchemaResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
    }

    [Fact]
    public void CasAndAnimationSideWrappers_RouteToValueView()
    {
        // The CAS preset, sim hotspot control, pelt layer, pelt preset, sim preset, timeline events, path, color
        // timeline data, audio configuration (PRPX), magalog, visual effects (Swarm), MTX catalog and age/gender map types have no dedicated editor: they show their properties as text
        // (ResourceViewerFactory.CreateForWrapper). Pinned so a change of view is deliberate.
        Route<CasPresetResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<SimHotspotControlResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<PeltLayerResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<PeltPresetResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<MtxCatalogResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<AgeGenderMapResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<SimPresetResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<TimelineEventsResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<PathResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<ColorTimelineDataResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<AudioConfigurationResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<SoundHeaderResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<SoundStreamResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<MagalogResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<TexturePreviewTableResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<ThumbnailIndexResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<EffectsResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<EffectsLibraryResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
        Route<EffectsIndexResourceFactory>().Kind.Should().Be(ResourceViewKind.Value);
    }

    /// <summary>
    /// A combined tuning resource in the binary DATA form that packs
    /// <c>&lt;combined&gt;&lt;I n="x"&gt;15116&lt;/I&gt;&lt;/combined&gt;</c>, as Base64. It was built with the
    /// PackedXml builder of TS4Tools.Wrappers.Tests (CombinedTuningResourceTests), which follows the game's layout.
    /// </summary>
    private const string CombinedTuningDataSample =
        "REFUQQEBAAAYAAAABwAAANQAAAADAAAAAAAAAAAAAABBAgAAAAAAALwAAAANAAAAFAAAAKwBAAABAAAAJAIAAAAAAAC4AAAADQAA" +
        "AAwAAACkAQAAAwAAAAgCAAAAAAAAtAAAAA0AAAAIAAAArAEAAAEAAADsAQAAAAAAAAAAAIANAAAABAAAAJgBAAAEAAAA0AEAAAAA" +
        "AAAAAACADQAAAAQAAACMAQAAAgAAALQBAAAAAAAAAAAAgAsAAAAEAAAAeAEAAAUAAAAAAACAAAAAAAAAAIABAAAAAQAAAHABAAAV" +
        "AAAAhwEAAAAAAAAAAAAAFAAAADgAAAAEAAAAgQEAAAAAAAAAAAAADAAAAHAAAAADAAAAdwEAAAAAAAAAAAAACAAAAJQAAAACAAAA" +
        "jAEAAAAAAAAHAAAACAAAAAAAAIBeAQAAAAAAAA0AAAAAAAAAAAAAgFgBAAAAAAAADQAAAAQAAAAAAACAXgEAAAAAAAAOAAAADAAA" +
        "AAAAAIBiAQAAAAAAAA0AAAAIAAAAAAAAgEMBAAAAAAAABwAAAAAAAAAAAACANAEAAAAAAAANAAAABAAAAAAAAIA0AQAAAAAAAAcA" +
        "AAAEAAAAAAAAgBsBAAAAAAAABwAAAAAAAAAAAACAIAAAACgAAAACAAAATAAAAAUAAAAEAAAAAAAAgAAAAIABAAAALAAAABgAAAAA" +
        "AAAAAAAAgBQAAAACAAAAAwAAANT///8AAACA2P///wAAAIDo////AAAAgBQAAAAZAAAAFwAAABUAAAATAAAAY29tYmluZWQASQBu" +
        "AHgAMTUxMTYAZG9jdW1lbnRzAFBhY2tlZFhtbERvY3VtZW50AFBhY2tlZFhtbE5vZGUAUGFja2VkWG1sQXR0cmlidXRlAGZpcnN0" +
        "X2VsZW1lbnQAdG9wX2VsZW1lbnQAZWxlbWVudF9jb3VudABzdHJpbmdfdGFibGUAdGV4dABhdHRycwBjaGlsZHJlbgBuYW1lAHZh" +
        "bHVlAA==";

    [Fact]
    public void CombinedTuningData_ShowsTheDecodedXmlBelowTheValueText()
    {
        // The decoded XML comes from a method, so the Value text (properties) does not hold it: the view adds it.
        var registry = CreateRegistry();
        var key = new ResourceKey(CombinedTuningResource.TypeId, 0, 1);

        var selection = ResourceViewerFactory.Create(key, Convert.FromBase64String(CombinedTuningDataSample), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Value);
        selection.Wrapper.Should().BeOfType<CombinedTuningResource>().Which.IsXml.Should().BeFalse();
        var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which;
        vm.Text.Should().Contain("ElementCount");
        // The decoded XML is one line; the view lays it out with XmlLayout, one element per line.
        vm.Text.Should().EndWith(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<combined>\n  <I n=\"x\">15116</I>\n</combined>");

        vm.Refresh();
        vm.Text.Should().EndWith("<combined>\n  <I n=\"x\">15116</I>\n</combined>", "the XML stays after a refresh");
    }

    [Fact]
    public void CombinedTuningData_WithABrokenTree_ShowsTheValueTextWithANote()
    {
        // Byte 0 of the top element row is its name index: 0xFFFFFFFF is outside the string table, so the container
        // parses but WriteXml refuses the tree. The view must still show the properties, with the reason.
        var data = Convert.FromBase64String(CombinedTuningDataSample);
        var wrapper = new CombinedTuningResource(new ResourceKey(CombinedTuningResource.TypeId, 0, 1), data);
        int documentRow = FindDocumentRow(data);
        int top = documentRow + 4 + (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(documentRow + 4));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(top), 0xFFFFFFFF);
        var registry = CreateRegistry();

        var selection = ResourceViewerFactory.Create(wrapper.Key, data, registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Value);
        var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which;
        vm.Text.Should().StartWith("(XML preview not available: ");
        vm.Text.Should().Contain("ElementCount");
    }

    [Fact]
    public void CombinedTuningData_ThatXmlLayoutRefuses_IsShownAsDecoded()
    {
        // Change the text "15116" to a line feed and "1511" (same length). A text value with a line break at its
        // edge is one of the cases XmlLayout refuses; the short XML is then shown as decoded.
        var data = Convert.FromBase64String(CombinedTuningDataSample);
        "\n1511"u8.CopyTo(data.AsSpan(data.AsSpan().IndexOf("15116"u8)));
        var registry = CreateRegistry();
        var key = new ResourceKey(CombinedTuningResource.TypeId, 0, 1);

        var selection = ResourceViewerFactory.Create(key, data, registry, Defaults);

        selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which.Text.Should().EndWith(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><combined><I n=\"x\">\n1511</I></combined>");
    }

    [Fact]
    public void CombinedTuningData_LongerThanThePreviewLimit_ShowsANoteAndNoXml()
    {
        var combined = new CombinedTuningResource(new ResourceKey(CombinedTuningResource.TypeId, 0, 1),
            Convert.FromBase64String(CombinedTuningDataSample));

        var selection = ResourceViewerFactory.CombinedTuningView(combined, layOut: true, maxChars: 40, maxLineChars: 1000);

        var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which;
        vm.Text.Should().StartWith("(XML preview not shown: the XML is longer than 40 characters)");
        vm.Text.Should().Contain("ElementCount").And.NotContain("<combined>");
    }

    [Fact]
    public void CombinedTuningData_WithALineLongerThanTheLimit_ShowsANoteWithTheReason()
    {
        // Not laid out (the PrettyPrintXml setting is off), the decoded XML is one line of 77 characters.
        var combined = new CombinedTuningResource(new ResourceKey(CombinedTuningResource.TypeId, 0, 1),
            Convert.FromBase64String(CombinedTuningDataSample));

        var selection = ResourceViewerFactory.CombinedTuningView(combined, layOut: false, maxChars: 1000, maxLineChars: 50);

        var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which;
        vm.Text.Should().StartWith(
            "(XML preview not shown: it has a line of 77 characters, and it is not laid out because the PrettyPrintXml setting is off)");
        vm.Text.Should().NotContain("<combined>");

        // Laid out, no line is that long, so the same limits show the XML.
        ResourceViewerFactory.CombinedTuningView(combined, layOut: true, maxChars: 1000, maxLineChars: 50)
            .EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which.Text.Should().EndWith("\n</combined>");
    }

    [Fact]
    public void CombinedTuningText_ShowsASummaryAndTheXmlOnce()
    {
        // The text form's Text property is the XML itself: the Value text shows a summary, so the XML appears once,
        // laid out like the DATA form.
        var registry = CreateRegistry();
        var key = new ResourceKey(CombinedTuningResource.TypeId, 0, 1);

        var selection = ResourceViewerFactory.Create(key, "<combined><I n=\"x\">15116</I></combined>"u8.ToArray(), registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Value);
        selection.Wrapper.Should().BeOfType<CombinedTuningResource>().Which.IsXml.Should().BeTrue();
        var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which;
        vm.Text.Should().Contain("IsXml").And.EndWith("<combined>\n  <I n=\"x\">15116</I>\n</combined>");
        vm.Text.Split("<combined>").Should().HaveCount(2, "the XML is shown once");
    }

    [Fact]
    public void CombinedTuningText_LongerThanTheLimit_ShowsANoteAndTheSummary()
    {
        var combined = new CombinedTuningResource(new ResourceKey(CombinedTuningResource.TypeId, 0, 1),
            "<combined><I n=\"x\">15116</I></combined>"u8.ToArray());

        // 39 characters and bytes: maxChars 12 refuses after decoding (39 <= 3 * 12 + 3), maxChars 10 before it.
        foreach (int maxChars in new[] { 12, 10 })
        {
            var selection = ResourceViewerFactory.CombinedTuningView(combined, layOut: true, maxChars, maxLineChars: 1000);

            var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which;
            vm.Text.Should().StartWith($"(XML preview not shown: the XML is longer than {maxChars} characters)");
            vm.Text.Should().Contain("IsXml").And.NotContain("<combined>", "the summary, not the Text property, is shown");
        }
    }

    [Fact]
    public void CombinedTuningText_WithALineLongerThanTheLimit_ShowsANoteAndTheSummary()
    {
        var combined = new CombinedTuningResource(new ResourceKey(CombinedTuningResource.TypeId, 0, 1),
            "<combined><I n=\"x\">15116</I></combined>"u8.ToArray());

        var selection = ResourceViewerFactory.CombinedTuningView(combined, layOut: false, maxChars: 1000, maxLineChars: 10);

        var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which;
        vm.Text.Should().StartWith("(XML preview not shown: it has a line of 39 characters, ");
        vm.Text.Should().Contain("IsXml").And.NotContain("<combined>");
    }

    [Fact]
    public void CombinedTuningText_WithABom_FitsALimitOfExactlyItsLength()
    {
        // Text leaves the BOM out, so the 3 BOM bytes must not count against the limit: 13 characters, 16 bytes.
        byte[] data = [0xEF, 0xBB, 0xBF, .. "<combined />"u8, (byte)'\n'];
        var combined = new CombinedTuningResource(new ResourceKey(CombinedTuningResource.TypeId, 0, 1), data);

        var selection = ResourceViewerFactory.CombinedTuningView(combined, layOut: false, maxChars: 13, maxLineChars: 1000);

        selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which.Text.Should().EndWith("<combined />\n");
    }

    [Fact]
    public void CreateValueViewer_ShowsCombinedTuningLikeTheValueView()
    {
        // The floating Value window uses CreateValueViewer: combined tuning must look there as in the Value view.
        var key = new ResourceKey(CombinedTuningResource.TypeId, 0, 1);
        var data = new CombinedTuningResource(key, Convert.FromBase64String(CombinedTuningDataSample));
        var text = new CombinedTuningResource(key, "<combined><I n=\"x\">15116</I></combined>"u8.ToArray());

        var dataText = ResourceViewerFactory.CreateValueViewer(data, Defaults).Text;
        var textText = ResourceViewerFactory.CreateValueViewer(text, Defaults).Text;

        dataText.Should().Contain("ElementCount").And.EndWith("<combined>\n  <I n=\"x\">15116</I>\n</combined>");
        textText.Should().EndWith("<combined>\n  <I n=\"x\">15116</I>\n</combined>");
        textText.Split("<combined>").Should().HaveCount(2, "the XML is shown once");

        // Any other wrapper gets its plain Value text.
        var registry = CreateRegistry();
        var scaleform = registry.CreateNewResource(new ResourceKey(ScaleformResource.TypeId, 0, 1));
        ResourceViewerFactory.CreateValueViewer(scaleform, Defaults).Wrapper.Should().BeSameAs(scaleform);
    }

    /// <summary>The row of the "documents" table: the first table entry, whose rows offset is at entry + 20.</summary>
    private static int FindDocumentRow(byte[] data)
    {
        int tables = 8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
        return tables + 20 + (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(tables + 20));
    }

    [Fact]
    public void MediaWrappers_WithData_RouteToValueViewWithTheWrapper()
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(ScaleformResource.TypeId, 0, 1);
        byte[] gfx =
        [
            0x47, 0x46, 0x58, 0x0F, 0x19, 0x00, 0x00, 0x00,
            0x80, 0x00, 0x02, 0x80, 0x00, 0x00, 0x01, 0xE0, 0x00,
            0x00, 0x1E, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00,
        ];

        var selection = ResourceViewerFactory.Create(key, gfx, registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Value);
        selection.Wrapper.Should().BeOfType<ScaleformResource>();
        selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>();
    }

    [Fact]
    public void EveryRegisteredWrapper_GetsAViewAndWrapper()
    {
        var registry = CreateRegistry();
        foreach (var type in registry.RegisteredTypes)
        {
            var key = new ResourceKey(type, 0, 1);
            IResource empty;
            try
            {
                empty = registry.CreateNewResource(key);
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
            {
                continue;
            }

            var selection = ResourceViewerFactory.Create(key, empty.Data, registry, Defaults);
            selection.EditorViewModel.Should().NotBeNull();
            if (selection.Kind != ResourceViewKind.Error)
                selection.Wrapper.Should().NotBeNull($"type 0x{type:X8} should keep its wrapper for the property grid");
        }
    }

    [Fact]
    public void DisabledWrapper_FallsBackToDefaultWrapperAndHex()
    {
        var registry = CreateRegistry();
        var stblType = TypeOf<StblResourceFactory>(registry);
        registry.DisableWrapper(stblType, typeof(StblResourceFactory));

        var key = new ResourceKey(stblType, 0, 1);
        var data = new StblResource(key, ReadOnlyMemory<byte>.Empty).Data;
        var selection = ResourceViewerFactory.Create(key, data, registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Hex);
        selection.Wrapper.Should().BeOfType<DefaultResource>();
    }

    [Fact]
    public void ForceHex_UsesDefaultWrapper()
    {
        var selection = Route<StblResourceFactory>(Defaults with { ForceHex = true });
        selection.Kind.Should().Be(ResourceViewKind.Hex);
        selection.Wrapper.Should().BeOfType<DefaultResource>();
    }

    [Fact]
    public void UnknownBinary_ShowsHex()
    {
        var selection = ResourceViewerFactory.Create(new ResourceKey(0x12345678, 0, 1), new byte[] { 0, 1, 2, 3 }, CreateRegistry(),
            Defaults with { EnableFallbackTextPreview = true });
        selection.Kind.Should().Be(ResourceViewKind.Hex);
    }

    [Fact]
    public void UnknownText_ShowsFallbackText_WhenEnabled()
    {
        var data = "hello = world\nline two\n"u8.ToArray();
        var selection = ResourceViewerFactory.Create(new ResourceKey(0x12345678, 0, 1), data, CreateRegistry(),
            Defaults with { EnableFallbackTextPreview = true });

        selection.Kind.Should().Be(ResourceViewKind.FallbackText);
        var vm = selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Subject;
        vm.Text.Should().StartWith(ValueViewerViewModel.FallbackBanner).And.EndWith("line two\n");
    }

    [Fact]
    public void FallbackHex_TakesPrecedenceOverFallbackText()
    {
        var data = "plain text"u8.ToArray();
        var selection = ResourceViewerFactory.Create(new ResourceKey(0x12345678, 0, 1), data, CreateRegistry(),
            Defaults with { EnableFallbackTextPreview = true, EnableFallbackHexPreview = true });
        selection.Kind.Should().Be(ResourceViewKind.Hex);
    }

    [Fact]
    public void UnknownText_ShowsHex_WhenFallbackTextDisabled()
    {
        var selection = ResourceViewerFactory.Create(new ResourceKey(0x12345678, 0, 1), "plain text"u8.ToArray(), CreateRegistry(), Defaults);
        selection.Kind.Should().Be(ResourceViewKind.Hex);
    }

    [Fact]
    public void CorruptResource_ShowsErrorView()
    {
        var registry = CreateRegistry();
        var key = new ResourceKey(TypeOf<StblResourceFactory>(registry), 0, 1);
        var selection = ResourceViewerFactory.Create(key, new byte[] { 0xFF, 0xFE, 0x01 }, registry, Defaults);

        selection.Kind.Should().Be(ResourceViewKind.Error);
        selection.EditorViewModel.Should().BeOfType<ValueViewerViewModel>().Which.Text.Should().Contain("Error reading resource");
    }

    [Theory]
    [InlineData("abc\r\n\tdef", true)]
    [InlineData("café", true)]
    public void LooksLikeText_AcceptsText(string text, bool expected)
    {
        ValueViewerViewModel.LooksLikeText(System.Text.Encoding.UTF8.GetBytes(text)).Should().Be(expected);
    }

    [Fact]
    public void LooksLikeText_RejectsBinary()
    {
        ValueViewerViewModel.LooksLikeText(new byte[] { 0x41, 0x00, 0x42 }).Should().BeFalse();
        ValueViewerViewModel.LooksLikeText(new byte[] { 0xC3, 0x28 }).Should().BeFalse();
        ValueViewerViewModel.LooksLikeText([]).Should().BeFalse();
    }
}
