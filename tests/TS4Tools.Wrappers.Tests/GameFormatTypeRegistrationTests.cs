using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.MeshChunks;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Registration of game resource types whose payload is an already-supported format but that have no legacy handler
/// claim (found by the full-game scan, docs/unsupported-resources.md).
///
/// LEGACY ANALYSIS:
/// - Type tags come from legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt: _XML for both text
///   types, _IMG for the DDS type, THUM for 0xA1FF2FC4. The other four thumbnail types are not listed there and
///   are claimed on game data alone. Their tag THUM comes from TS4ToolsExtensions.txt of TS4Tools.Core.
/// - Thumbnail format: legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs (JFIF + ALFA).
/// - Text: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResource.cs.
/// - DDS: legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/DDS.cs.
/// - RCOL: legacy_references/Sims4Tools/s4pi Wrappers/GenericRCOLResource/GenericRCOLResource.cs (container) and
///   s4pi Wrappers/s4piRCOLChunks/FTPT.cs (FTPT chunk). The five RCOL ids have no RCOLResources.txt row; every game
///   resource of them is a one-chunk RCOL that round-trips byte-identically (full-install scan). The sculpt type
///   0x9D1AB874 has the same bytes, but its body is read by SculptResource (SculptResourceTests).
/// Payload shapes were verified against the game install (JFIF+ALFA for all sampled thumbnails, "&lt;xml&gt;" or
/// "&lt;?xml" text, "DDS " files).
/// - 0x6BF15BBE (JSON, GitHub issue 185) is the exception: it is in mods only, not in the game install, and it has
///   no legacy wrapper and no Extensions.txt entry. Its payload shape comes from the 36 resources of the
///   maintainer's mod set (see the remarks of TextResourceFactory).
/// </summary>
public class GameFormatTypeRegistrationTests
{
    private static readonly ResourceHandlerRegistry Registry = ResourceHandlerRegistry.CreateDefault();

    [Theory]
    [InlineData(0xA1FF2FC4u)]
    [InlineData(0x8E71065Du)]
    [InlineData(0xB67673A2u)]
    [InlineData(0xAB19BCBAu)]
    [InlineData(0xBD491726u)]
    public void ThumbnailTypes_ResolveToThumbnailResource(uint type)
    {
        Registry.GetWrapperType(type).Should().Be<ThumbnailResourceFactory>();

        // JFIF header followed by the ALFA block, as in the game's thumbnails.package files.
        // Source: ThumbnailResource.cs lines 119-132 ("ALFA" at offset 24, big-endian alpha-PNG length at 28).
        var data = new byte[48];
        new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F' }.CopyTo(data, 0);
        "ALFA"u8.CopyTo(data.AsSpan(24));
        data[31] = 8; // big-endian length: 8 bytes of alpha data at offset 32
        var resource = Registry.CreateResource(new ResourceKey(type, 2, 1), data, alwaysDefault: false);

        var thumbnail = resource.Should().BeOfType<ThumbnailResource>().Subject;
        thumbnail.HasEmbeddedAlpha.Should().BeTrue();
        thumbnail.AlphaPngLength.Should().Be(8);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(TextResourceFactory.UiLegalTextType, "<xml>\r\nI accept\r\n</xml>")]
    [InlineData(TextResourceFactory.Utf8XmlType, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Root/>")]
    [InlineData(TextResourceFactory.LocomotionBuilderXmlType, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<LocomotionBuilder/>")]
    [InlineData(TextResourceFactory.WalkstyleXmlType, "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Walkstyle/>")]
    [InlineData(TextResourceFactory.CreditsXmlType, "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<credits/>")]
    [InlineData(TextResourceFactory.EffectXmlType, "<?xml version=\"1.0\" encoding=\"UTF-8\" ?>\r\n<effect/>")]
    [InlineData(TextResourceFactory.LocomotionConfigXmlType, "<?xml version=\"1.0\"?>\r\n<LocomotionConfig/>")]
    [InlineData(TextResourceFactory.LocomotionConfigXmlType, "<!-- This file defines how to play locomotion -->\r\n<LocomotionConfig/>")]
    public void XmlTypes_ResolveToTextResource(uint type, string text)
    {
        Registry.GetWrapperType(type).Should().Be<TextResourceFactory>();

        var bytes = Encoding.UTF8.GetBytes(text);
        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), bytes, alwaysDefault: false);

        resource.Should().BeOfType<TextResource>();
        ((TextResource)resource).Text.Should().Be(text);
        resource.Data.ToArray().Should().Equal(bytes);
    }

    /// <summary>
    /// Type 0x6BF15BBE holds JSON text in mods (GitHub issue 185): TextResource shows the text and writes the same
    /// bytes, with CRLF and with LF line ends, as both occur. It is no tuning type, so no name is read from it.
    /// </summary>
    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void BatchFixRecordsJson_ResolvesToTextResource_AndKeepsItsBytes(string lineEnd)
    {
        const uint type = TextResourceFactory.BatchFixRecordsJsonType;
        type.Should().Be(0x6BF15BBE);
        Registry.GetWrapperType(type).Should().Be<TextResourceFactory>();
        string text = """
            {
              "Records": [
                {
                  "BatchFixName": "UpdateTexturesForDX11",
                  "BatchFixVersion": 1,
                  "Timestamp": "7/23/2025 1:25:21 AM",
                  "BatchFixData": "null"
                }
              ],
              "Version": 2
            }
            """.ReplaceLineEndings(lineEnd);
        text.Split(lineEnd).Should().HaveCount(11);
        text.Contains('\r').Should().Be(lineEnd == "\r\n");
        var bytes = Encoding.UTF8.GetBytes(text);

        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), bytes, alwaysDefault: false);

        var json = resource.Should().BeOfType<TextResource>().Subject;
        json.Text.Should().Be(text);
        json.HasBom.Should().BeFalse();
        resource.Data.ToArray().Should().Equal(bytes);

        // An edit writes the new text, also with no BOM.
        string edited = text.Replace("\"Version\": 2", "\"Version\": 3", StringComparison.Ordinal);
        edited.Should().NotBe(text);
        json.Text = edited;
        resource.Data.ToArray().Should().Equal(Encoding.UTF8.GetBytes(edited));

        ResourceNameReader.SourceOf(type).Should().Be(ResourceNameSource.None);
        ResourceNameReader.ReadName(type, bytes).Should().BeNull();
    }

    [Theory]
    [InlineData(TextResourceFactory.Utf8XmlType)]
    [InlineData(TextResourceFactory.LocomotionBuilderXmlType)]
    [InlineData(TextResourceFactory.WalkstyleXmlType)]
    [InlineData(TextResourceFactory.CreditsXmlType)]
    [InlineData(TextResourceFactory.EffectXmlType)]
    [InlineData(TextResourceFactory.LocomotionConfigXmlType)]
    public void XmlType_WithBom_RoundTripsBytes(uint type)
    {
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. "<?xml version=\"1.0\"?><R/>"u8];
        var resource = Registry.CreateResource(new ResourceKey(type, 0x001407EC, 1), bytes, alwaysDefault: false);

        var text = resource.Should().BeOfType<TextResource>().Subject;
        text.HasBom.Should().BeTrue();
        text.Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void ImgType_ResolvesToImageResource()
    {
        Registry.GetWrapperType(ImageResourceFactory.PlainDdsType).Should().Be<ImageResourceFactory>();

        var dds = DdsImage.CreateSolid(0xFF804020, 4, 4).SaveToDds();
        var resource = Registry.CreateResource(new ResourceKey(ImageResourceFactory.PlainDdsType, 0, 1), dds, alwaysDefault: false);

        var image = resource.Should().BeOfType<ImageResource>().Subject;
        image.Format.Should().Be(ImageFormat.Dds);
        image.Width.Should().Be(4);
        image.Height.Should().Be(4);
        resource.Data.ToArray().Should().Equal(dds);
    }

    // ------------------------------------------------------------------
    // RCOL types with no legacy RCOLResources.txt row
    // Tags: Extensions.txt (FTPT 0x4F726BBE/0xB734E44F, WMAP 0x1CC04273, RNDP 0x9917EACD). 0x033B2B66 is UNKN
    // there and KDTR in TS4ToolsExtensionCorrections.txt. Container: GenericRCOLResource.cs lines 71-140. FTPT
    // chunk: s4piRCOLChunks/FTPT.cs.
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(RcolConstants.Ftpt4F726BBE)]
    [InlineData(RcolConstants.FtptB734E44F)]
    [InlineData(RcolConstants.Wmap)]
    [InlineData(RcolConstants.Rndp)]
    [InlineData(RcolConstants.Untagged033B2B66)]
    public void GameRcolTypes_ResolveToRcolResource(uint type)
    {
        Registry.GetWrapperType(type).Should().Be<RcolResourceFactory>();
    }

    [Theory]
    [InlineData(RcolConstants.Untagged033B2B66, typeof(RcolResource))]
    [InlineData(RcolConstants.Ftpt4F726BBE, typeof(RcolResource))]
    [InlineData(TextResourceFactory.LocomotionBuilderXmlType, typeof(TextResource))]
    [InlineData(TextResourceFactory.LocomotionConfigXmlType, typeof(TextResource))]
    public void ClaimedGameType_EmptyResource_WrapsAndRoundTripsEmpty(uint type, Type expected)
    {
        // The game ships many 0-byte resources of these types (e.g. thousands of 0x033B2B66); they must still wrap.
        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), ReadOnlyMemory<byte>.Empty, alwaysDefault: false);

        resource.Should().BeOfType(expected);
        resource.Data.Length.Should().Be(0);
    }

    /// <summary>
    /// Builds a game-shaped GenericRCOL: version 3, one public chunk, unused 0, the chunk keyed with the resource's
    /// own type (ITG order), optional external keys, then the (position, length) index and the chunk.
    /// </summary>
    private static byte[] BuildSingleChunkRcol(uint type, byte[] chunk, params (ulong Instance, uint Type, uint Group)[] externals)
    {
        int position = 0x2C + externals.Length * RcolTgiBlock.Size;
        var data = new byte[position + chunk.Length];
        var s = data.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, 3);
        BinaryPrimitives.WriteInt32LittleEndian(s[4..], 1);
        BinaryPrimitives.WriteInt32LittleEndian(s[12..], externals.Length);
        BinaryPrimitives.WriteInt32LittleEndian(s[16..], 1);
        new RcolTgiBlock(0x00BDD2DBEC762D1D, type, 0).Write(s[20..]);
        for (int i = 0; i < externals.Length; i++)
            new RcolTgiBlock(externals[i].Instance, externals[i].Type, externals[i].Group).Write(s[(36 + i * 16)..]);
        BinaryPrimitives.WriteUInt32LittleEndian(s[(position - 8)..], (uint)position);
        BinaryPrimitives.WriteInt32LittleEndian(s[(position - 4)..], chunk.Length);
        chunk.CopyTo(s[position..]);
        return data;
    }

    [Theory]
    [InlineData(RcolConstants.Wmap, "WMAP")]
    [InlineData(RcolConstants.Rndp, "RNDP")]
    public void TaggedRcolType_WithoutBlockClass_KeepsChunkRawAndRoundTrips(uint type, string tag)
    {
        // Tag, version 2, then 7 payload bytes so the resource length is not a multiple of 4 (as in the game).
        byte[] chunk = [.. Encoding.ASCII.GetBytes(tag), 2, 0, 0, 0, 0x85, 0xEB, 0xCD, 0x41, 0x1F, 0xF4, 0xB8];
        var data = BuildSingleChunkRcol(type, chunk);

        var resource = Registry.CreateResource(new ResourceKey(type, 0, 0x20DB0BCB8404FC80), data, alwaysDefault: false);

        var rcol = resource.Should().BeOfType<RcolResource>().Subject;
        rcol.IsValid.Should().BeTrue();
        rcol.Chunks.Should().ContainSingle();
        rcol.Chunks[0].Block.Should().BeOfType<UnknownRcolBlock>();
        rcol.Chunks[0].Block.Tag.Should().Be(tag);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void SculptType_WithRcolShape_ResolvesToSculptResourceAndRoundTrips()
    {
        // 0x9D1AB874 was claimed as a one-chunk RCOL with one external 0x067CAA11 key. The same bytes are a ContexData
        // header with one delay-load key, so the type now resolves to the sculpt wrapper. The body is the version 96
        // layout of game data (SculptResource remarks): version, age/gender, region, link tag 0x30000001, ITG texture
        // key, unknown byte, two ITG deformer map keys.
        var body = new byte[65];
        BinaryPrimitives.WriteUInt32LittleEndian(body, SculptResource.ShortVersion);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(12), 0x30000001);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(24), 0x3453CF95);
        var data = BuildSingleChunkRcol(SculptResource.TypeId, body, (0x00BDD2DBEC762D1D, 0x067CAA11, 0));

        Registry.GetWrapperType(SculptResource.TypeId).Should().Be<SculptResourceFactory>();
        var resource = Registry.CreateResource(new ResourceKey(SculptResource.TypeId, 0, 1), data, alwaysDefault: false);

        var sculpt = resource.Should().BeOfType<SculptResource>().Subject;
        sculpt.ContextData.DelayLoadKeys.Should().ContainSingle().Which.ResourceType.Should().Be(0x067CAA11u);
        sculpt.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(0x3C, 65));
        sculpt.LinkTag.Should().Be(0x30000001u);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void UntaggedBnryRcolType_RoundTrips()
    {
        // 0x033B2B66 chunks start 00 01 00 00 05 00 00 00 (no tag); odd total length as in the game.
        byte[] chunk = [0x00, 0x01, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00, 0x2D, 0x00];
        var data = BuildSingleChunkRcol(RcolConstants.Untagged033B2B66, chunk);

        var resource = Registry.CreateResource(new ResourceKey(RcolConstants.Untagged033B2B66, 0, 1), data, alwaysDefault: false);

        var rcol = resource.Should().BeOfType<RcolResource>().Subject;
        rcol.Chunks.Should().ContainSingle().Which.Block.Should().BeOfType<UnknownRcolBlock>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(RcolConstants.Ftpt4F726BBE)]
    [InlineData(RcolConstants.FtptB734E44F)]
    public void FtptRcolType_Version0x0C_ParsesAsFtptBlockAndRoundTrips(uint type)
    {
        // FTPT v0x0C, zero template key (area layout), one footprint area with 3 points, no slot areas, max/min height.
        // Source: FTPT.cs lines 70-90 (block), 322-395 (Area), 515-535 (AreaList, byte count).
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.ASCII, leaveOpen: true))
        {
            w.Write("FTPT"u8);
            w.Write(0x0Cu);
            w.Write(0UL); w.Write(0u); w.Write(0u); // template key
            w.Write((byte)1);                       // footprint area count
            w.Write(0x46F9F931u);                   // name
            w.Write((byte)0);                       // priority
            w.Write(0x16u);                         // area type flags: pathing | enabled | landing strip
            w.Write((byte)3);                       // point count
            w.Write(1f); w.Write(2f); w.Write(3f); w.Write(4f); w.Write(5f); w.Write(6f);
            w.Write(0x4u); w.Write(0x2u); w.Write(0x1u); w.Write(0x3u); // intersection/allow/surface/attribute
            w.Write((byte)0);                       // deprecated level offset
            w.Write(1f); w.Write(2f); w.Write(5f); w.Write(6f); w.Write(0f); w.Write(1.5f); // bbox
            w.Write((byte)0);                       // slot area count
            w.Write(2.5f); w.Write(-0.5f);          // max / min height
        }
        var data = BuildSingleChunkRcol(type, ms.ToArray());

        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), data, alwaysDefault: false);

        var rcol = resource.Should().BeOfType<RcolResource>().Subject;
        var ftpt = rcol.Chunks.Should().ContainSingle().Which.Block.Should().BeOfType<FtptBlock>().Subject;
        ftpt.Version.Should().Be(0x0Cu);
        ftpt.FootprintAreas.Should().ContainSingle().Which.PolygonPoints.Should().HaveCount(3);
        ftpt.SlotAreas.Should().BeEmpty();
        ftpt.MaxHeight.Should().Be(2.5f);
        rcol.Chunks[0].TgiBlock.ResourceType.Should().Be(type);
        resource.Data.ToArray().Should().Equal(data);
    }

    // ------------------------------------------------------------------
    // Catalog-shaped types with no legacy handler (version + CatalogCommon + a short tail). Layouts were verified
    // against game data and named after Sims4Studio; each class has its own layout tests. Nothing documents any
    // other version of these types, so only the verified one is read or written.
    // Pattern: CFTRResource.cs lines 115-145; common block: CatalogCommon.cs lines 342-389.
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(0x99C07284u, 7u)] // platform trim (CFLT layout, own wrapper)
    [InlineData(0xFE33068Eu, 7u)] // wall trim
    [InlineData(0x13CF0ED2u, 7u)] // deco trim
    [InlineData(0xFF56010Cu, 1u)] // object catalog set
    [InlineData(0xCC09004Du, 2u)] // ladder
    [InlineData(0x9151E6BCu, 1u)] // half wall
    [InlineData(0xA0451CBDu, 4u)] // modular piece
    [InlineData(0x1427C109u, 1u)] // terrain tool
    [InlineData(0x5003333Cu, 1u)] // pond
    [InlineData(0xAC03A936u, 1u)] // generic MTX
    public void CatalogShapedGameType_AcceptsOnlyItsVerifiedVersion(uint type, uint version)
    {
        var factory = Registry.GetFactory(type);
        factory.Should().NotBeNull();
        var key = new ResourceKey(type, 0, 1);

        // A new resource is created at the verified version and survives a round trip.
        var data = factory!.CreateEmpty(key).Data.ToArray();
        BinaryPrimitives.ReadUInt32LittleEndian(data).Should().Be(version);
        factory.Create(key, data).Data.ToArray().Should().Equal(data);

        foreach (var other in new[] { version - 1, version + 1 })
        {
            var patched = (byte[])data.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(patched, other);

            FluentActions.Invoking(() => factory.Create(key, patched))
                .Should().Throw<UnsupportedResourceVersionException>($"version {other} of 0x{type:X8} is unverified");

            // The write gate refuses the same versions, so nothing is written that the read gate would refuse.
            var unwritable = (TS4Tools.Wrappers.CatalogResource.SimpleCatalogResource)factory.CreateEmpty(key);
            unwritable.Version = other;
            FluentActions.Invoking(() => unwritable.Data)
                .Should().Throw<InvalidOperationException>($"version {other} of 0x{type:X8} has no known layout")
                .WithMessage("*cannot be written*");
        }
    }

    [Fact]
    public void Cflt_KeepsWritingEveryVersion()
    {
        // Platform trim shares the CFLT layout but refuses unverified versions; plain CFLT writes any version, as
        // legacy does.
        var key = new ResourceKey(TS4Tools.Wrappers.CatalogResource.CfltResource.TypeId, 0, 1);
        var cflt = new TS4Tools.Wrappers.CatalogResource.CfltResource(key, default) { Version = 6 };

        BinaryPrimitives.ReadUInt32LittleEndian(cflt.Data.Span).Should().Be(6u);
    }

    [Fact]
    public void Cflt_KeepsReadingEveryVersion()
    {
        // Legacy reads CFLT with one layout whatever the version (CFLTResource.cs lines 115-126); the version gate of
        // platform trim, which has the same layout, must not reach the legacy type.
        var key = new ResourceKey(TS4Tools.Wrappers.CatalogResource.CfltResource.TypeId, 0, 1);
        var data = new TS4Tools.Wrappers.CatalogResource.CfltResource(key, default) { Version = 3 }.Data.ToArray();

        new TS4Tools.Wrappers.CatalogResource.CfltResource(key, data).Version.Should().Be(3u);
    }

    // ------------------------------------------------------------------
    // Whole-file media types (_TTF, _OTF, _CUR, _AVI, _GFX): no legacy wrapper, tags from Extensions.txt lines 77, 71,
    // 76, 99 and 138. Each class has its own layout tests (MediaResource folder); the game ships 0-byte resources of
    // the video type, so every one of them must wrap and round-trip empty.
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(0x276CA4B9u, typeof(TS4Tools.Wrappers.MediaResource.FontResource))]
    [InlineData(0x25796DCAu, typeof(TS4Tools.Wrappers.MediaResource.FontResource))]
    [InlineData(0x26978421u, typeof(TS4Tools.Wrappers.MediaResource.CursorResource))]
    [InlineData(0x376840D7u, typeof(TS4Tools.Wrappers.MediaResource.VideoResource))]
    [InlineData(0x62ECC59Au, typeof(TS4Tools.Wrappers.MediaResource.ScaleformResource))]
    public void MediaTypes_ResolveToWrapper_AndWrapEmptyAsEmpty(uint type, Type expected)
    {
        Registry.GetFactory(type).Should().NotBeNull();

        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), ReadOnlyMemory<byte>.Empty, alwaysDefault: false);

        resource.Should().BeOfType(expected);
        resource.Data.Length.Should().Be(0);
    }

    // ------------------------------------------------------------------
    // Pickle container, protobuf (TRAY, HHBN), lot blueprint and combined tuning: no legacy wrapper, tags from
    // Extensions.txt. Three types differ: TS4ToolsExtensionCorrections.txt gives 0xE2249422 the tag ACCH and
    // 0x6DFF1A66 the tag MTXC with .bnry (both UNKN in Extensions.txt), and TS4ToolsExtensions.txt adds 0x346CB93E
    // as TDCH. Each class has its own layout tests; every one of them must wrap and round-trip empty.
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(0x1C99B344u, typeof(PythonPickleResource))]
    [InlineData(0xE2249422u, typeof(PythonPickleResource))]
    [InlineData(0x346CB93Eu, typeof(PythonPickleResource))]
    [InlineData(0x2A8A5E22u, typeof(TrayItemResource))]
    [InlineData(0xB3C438F0u, typeof(HouseholdBinaryResource))]
    [InlineData(0x6DFF1A66u, typeof(MtxCatalogResource))]
    [InlineData(0x3924DE26u, typeof(BlueprintResource))]
    [InlineData(0xD33C281Eu, typeof(BlueprintImageResource))]
    [InlineData(0x62E94D38u, typeof(CombinedTuningResource))]
    public void PickleProtobufAndBlueprintTypes_ResolveToWrapper_AndWrapEmptyAsEmpty(uint type, Type expected)
    {
        Registry.GetFactory(type).Should().NotBeNull();

        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), ReadOnlyMemory<byte>.Empty, alwaysDefault: false);

        resource.Should().BeOfType(expected);
        resource.Data.Length.Should().Be(0);
    }

    // ------------------------------------------------------------------
    // Description resources of the simulation packages (lot, world, region, household), pelt brush, CAS color palette
    // and sync point schema: no legacy wrapper; only 0x729F6C4F and 0xD65DAFF9 are named in Extensions.txt (lines 148
    // and 225). Each class has its own layout tests (SimulationResource folder); the game ships 0-byte resources of
    // four of these types in its delta packages, so every one of them must wrap and round-trip empty.
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(0x01942E2Cu, typeof(LotDescriptionResource))]
    [InlineData(0xA680EA4Bu, typeof(WorldDescriptionResource))]
    [InlineData(0xD65DAFF9u, typeof(RegionDescriptionResource))]
    [InlineData(0x729F6C4Fu, typeof(HouseholdDescriptionResource))]
    [InlineData(0x9D7E7558u, typeof(PeltBrushResource))]
    [InlineData(0xA7815676u, typeof(CasColorPaletteResource))]
    [InlineData(0x2D277213u, typeof(SyncPointSchemaResource))]
    public void SimulationDescriptionTypes_ResolveToWrapper_AndWrapEmptyAsEmpty(uint type, Type expected)
    {
        Registry.GetFactory(type).Should().NotBeNull();

        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), ReadOnlyMemory<byte>.Empty, alwaysDefault: false);

        resource.Should().BeOfType(expected);
        resource.Data.Length.Should().Be(0);
    }

    // ------------------------------------------------------------------
    // CAS, animation and audio side types found by the full-game scan: CAS preset, sim hotspot control, pelt layer,
    // pelt preset, sim preset, timeline events, path, color timeline data and audio configuration (PRPX); the class
    // names are the Sims4Studio type names. No legacy wrapper; Extensions.txt names only 0xEAA32ADD, 0x8B18FF6E and
    // 0x105205BA (as UNKN .bnry) and 0xFD04E3BE (as PRPX .propx). The color timeline data reuses the legacy
    // ColorTimeLine layout (WorldColorTimelineResource.cs lines 203-239). Each class has its own layout tests; the
    // game ships 0-byte resources of some of these types in its delta packages, so every one must wrap empty.
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(0xEAA32ADDu, typeof(CasPresetResource))]
    [InlineData(0x8B18FF6Eu, typeof(SimHotspotControlResource))]
    [InlineData(0x26AF8338u, typeof(PeltLayerResource))]
    [InlineData(0xC4DFAE6Du, typeof(PeltPresetResource))]
    [InlineData(0x105205BAu, typeof(SimPresetResource))]
    [InlineData(0x06AC244Fu, typeof(TimelineEventsResource))]
    [InlineData(0x3A1E944Eu, typeof(PathResource))]
    [InlineData(0xFD57A8D7u, typeof(ColorTimelineDataResource))]
    [InlineData(0xFD04E3BEu, typeof(AudioConfigurationResource))]
    [InlineData(0x01A527DBu, typeof(SoundHeaderResource))]
    [InlineData(0x01EEF63Au, typeof(SoundStreamResource))]
    [InlineData(0xB91E18DBu, typeof(MagalogResource))]
    [InlineData(0xC71CA490u, typeof(TexturePreviewTableResource))]
    [InlineData(0xB93A9915u, typeof(ThumbnailIndexResource))]
    [InlineData(0x1B192049u, typeof(EffectsResource))]
    [InlineData(0xEA5118B0u, typeof(EffectsLibraryResource))]
    [InlineData(0x1B19204Au, typeof(EffectsIndexResource))]
    [InlineData(0x010FAF71u, typeof(AgeGenderMapResource))]
    public void CasAndAnimationSideTypes_ResolveToWrapper_AndWrapEmptyAsEmpty(uint type, Type expected)
    {
        Registry.GetFactory(type).Should().NotBeNull();

        var resource = Registry.CreateResource(new ResourceKey(type, 0, 1), ReadOnlyMemory<byte>.Empty, alwaysDefault: false);

        resource.Should().BeOfType(expected);
        resource.Data.Length.Should().Be(0);
    }
}
