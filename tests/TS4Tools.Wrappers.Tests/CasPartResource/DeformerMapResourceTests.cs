using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="DeformerMapResource"/>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs
/// - Type ID: 0xDB43E069
/// - Contains deformation map data with scan lines (compressed or uncompressed)
/// </summary>
public class DeformerMapResourceTests
{
    private static readonly ResourceKey TestKey = new(DeformerMapResource.TypeId, 0, 0);

    [Fact]
    public void TypeId_IsCorrect()
    {
        DeformerMapResource.TypeId.Should().Be(0xDB43E069);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var resource = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        // A new map has the version and the no-data range that TS4 MorphMaker gives a map that it makes
        // (legacy_references/TS4MorphMaker/src/DMAP.cs lines 141 and 187-191).
        resource.Version.Should().Be(7);
        resource.Species.Should().Be(Species.Invalid);
        resource.SkintightMinVal.Should().Be(-0.75f);
        resource.SkintightDelta.Should().Be(1.5f);
        resource.RobeMinVal.Should().Be(-0.75f);
        resource.RobeDelta.Should().Be(1.5f);
        resource.B1.Should().Be(3);
        resource.DoubledWidth.Should().Be(0);
        resource.Height.Should().Be(0);
        resource.AgeGender.Should().Be(AgeGenderFlags.None);
        resource.Physique.Should().Be(Physiques.Heavy);
        resource.IsShapeOrNormals.Should().Be(ShapeOrNormals.Shape);
        resource.MinCol.Should().Be(0);
        resource.MaxCol.Should().Be(0);
        resource.MinRow.Should().Be(0);
        resource.MaxRow.Should().Be(0);
        resource.HasRobeChannel.Should().Be(RobeChannel.Present);
        resource.ScanLines.Should().BeEmpty();
    }

    [Fact]
    public void NewMap_IsWrittenAsVersion7WithTheRangeOfMorphMaker()
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);

        map.Data.ToArray().Should().Equal(
            0x07, 0x00, 0x00, 0x00, // version 7
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // doubled width, height, age/gender
            0x00, 0x00, 0x00, 0x00, // species (Invalid)
            0x00, 0x00,             // physique, shape or normals
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // ranges of rows and columns
            0x00,                   // robe channel (Present)
            0x00, 0x00, 0x40, 0xBF, // skin-tight min -0.75
            0x00, 0x00, 0xC0, 0x3F, // skin-tight delta 1.5
            0x00, 0x00, 0x40, 0xBF, // robe min: the skin-tight min
            0x00, 0x00, 0xC0, 0x3F, // robe delta: the skin-tight delta
            0x00, 0x00, 0x00, 0x00); // total bytes
    }

    [Fact]
    public void RoundTrip_BasicFields_PreservesData()
    {
        var original = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 5;
        original.SkintightMinVal = 0; // a new map has the range of version 7, which version 5 does not store
        original.SkintightDelta = 0;
        original.DoubledWidth = 512;
        original.Height = 1024;
        original.AgeGender = AgeGenderFlags.Adult | AgeGenderFlags.Female;
        original.Physique = Physiques.Fit;
        original.IsShapeOrNormals = ShapeOrNormals.Normals;
        original.MinCol = 10;
        original.MaxCol = 100;
        original.MinRow = 20;
        original.MaxRow = 200;
        original.HasRobeChannel = RobeChannel.Dropped;

        var data = original.Data.ToArray();
        var parsed = new DeformerMapResource(TestKey, data);

        parsed.Version.Should().Be(5);
        parsed.DoubledWidth.Should().Be(512);
        parsed.Height.Should().Be(1024);
        parsed.AgeGender.Should().Be(AgeGenderFlags.Adult | AgeGenderFlags.Female);
        parsed.Physique.Should().Be(Physiques.Fit);
        parsed.IsShapeOrNormals.Should().Be(ShapeOrNormals.Normals);
        parsed.MinCol.Should().Be(10);
        parsed.MaxCol.Should().Be(100);
        parsed.MinRow.Should().Be(20);
        parsed.MaxRow.Should().Be(200);
        parsed.HasRobeChannel.Should().Be(RobeChannel.Dropped);
    }

    [Fact]
    public void RoundTrip_UncompressedScanLine_PreservesData()
    {
        var original = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 5;
        original.SkintightMinVal = 0; // a new map has the range of version 7, which version 5 does not store
        original.SkintightDelta = 0;
        original.MinCol = 0;
        original.MaxCol = 2; // 3 pixels wide
        original.MinRow = 0;
        original.MaxRow = 0; // 1 scan line
        original.HasRobeChannel = RobeChannel.Dropped;

        // Create uncompressed scan line (3 bytes per pixel, 3 pixels = 9 bytes)
        var scanLine = new ScanLine
        {
            IsCompressed = false,
            RobeChannel = RobeChannel.Dropped,
            UncompressedPixels = new byte[] { 10, 20, 30, 40, 50, 60, 70, 80, 90 },
            Width = 3
        };
        original.ScanLines.Add(scanLine);

        var data = original.Data.ToArray();
        var parsed = new DeformerMapResource(TestKey, data);

        parsed.ScanLines.Should().HaveCount(1);
        parsed.ScanLines[0].IsCompressed.Should().BeFalse();
        parsed.ScanLines[0].RobeChannel.Should().Be(RobeChannel.Dropped);
        parsed.ScanLines[0].UncompressedPixels.Should().BeEquivalentTo(
            new byte[] { 10, 20, 30, 40, 50, 60, 70, 80, 90 });
    }

    [Fact]
    public void RoundTrip_UncompressedScanLineWithRobe_PreservesData()
    {
        var original = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 5;
        original.SkintightMinVal = 0; // a new map has the range of version 7, which version 5 does not store
        original.SkintightDelta = 0;
        original.MinCol = 0;
        original.MaxCol = 1; // 2 pixels wide
        original.MinRow = 0;
        original.MaxRow = 0; // 1 scan line
        original.HasRobeChannel = RobeChannel.Present;

        // Create uncompressed scan line with robe (6 bytes per pixel, 2 pixels = 12 bytes)
        var scanLine = new ScanLine
        {
            IsCompressed = false,
            RobeChannel = RobeChannel.Present,
            UncompressedPixels = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 },
            Width = 2
        };
        original.ScanLines.Add(scanLine);

        var data = original.Data.ToArray();
        var parsed = new DeformerMapResource(TestKey, data);

        parsed.ScanLines.Should().HaveCount(1);
        parsed.ScanLines[0].IsCompressed.Should().BeFalse();
        parsed.ScanLines[0].RobeChannel.Should().Be(RobeChannel.Present);
        parsed.ScanLines[0].UncompressedPixels.Should().HaveCount(12);
    }

    [Fact]
    public void RoundTrip_CompressedScanLine_PreservesData()
    {
        var original = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 5;
        original.SkintightMinVal = 0; // a new map has the range of version 7, which version 5 does not store
        original.SkintightDelta = 0;
        original.MinCol = 0;
        original.MaxCol = 9; // 10 pixels wide
        original.MinRow = 0;
        original.MaxRow = 0; // 1 scan line
        original.HasRobeChannel = RobeChannel.Dropped;

        // Create compressed scan line with 2 indexes
        // RLE data: [runLen, r, g, b] pairs
        var scanLine = new ScanLine
        {
            IsCompressed = true,
            RobeChannel = RobeChannel.Dropped,
            NumIndexes = 2,
            PixelPosIndexes = new ushort[] { 0, 5 },
            DataPosIndexes = new ushort[] { 0, 1 },
            RleArrayOfPixels = new byte[] { 5, 100, 150, 200, 5, 50, 75, 100 }, // Two runs of 5 pixels each
            Width = 10
        };
        original.ScanLines.Add(scanLine);

        var data = original.Data.ToArray();
        var parsed = new DeformerMapResource(TestKey, data);

        parsed.ScanLines.Should().HaveCount(1);
        var parsedLine = parsed.ScanLines[0];
        parsedLine.IsCompressed.Should().BeTrue();
        parsedLine.RobeChannel.Should().Be(RobeChannel.Dropped);
        parsedLine.NumIndexes.Should().Be(2);
        parsedLine.PixelPosIndexes.Should().BeEquivalentTo(new ushort[] { 0, 5 });
        parsedLine.DataPosIndexes.Should().BeEquivalentTo(new ushort[] { 0, 1 });
        parsedLine.RleArrayOfPixels.Should().BeEquivalentTo(new byte[] { 5, 100, 150, 200, 5, 50, 75, 100 });
    }

    [Fact]
    public void RoundTrip_MultipleScanLines_PreservesData()
    {
        var original = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 5;
        original.SkintightMinVal = 0; // a new map has the range of version 7, which version 5 does not store
        original.SkintightDelta = 0;
        original.MinCol = 0;
        original.MaxCol = 1; // 2 pixels wide
        original.MinRow = 0;
        original.MaxRow = 2; // 3 scan lines
        original.HasRobeChannel = RobeChannel.Dropped;

        for (int i = 0; i < 3; i++)
        {
            var scanLine = new ScanLine
            {
                IsCompressed = false,
                RobeChannel = RobeChannel.Dropped,
                UncompressedPixels = new byte[] { (byte)(i * 10), (byte)(i * 10 + 1), (byte)(i * 10 + 2),
                                                   (byte)(i * 10 + 3), (byte)(i * 10 + 4), (byte)(i * 10 + 5) },
                Width = 2
            };
            original.ScanLines.Add(scanLine);
        }

        var data = original.Data.ToArray();
        var parsed = new DeformerMapResource(TestKey, data);

        parsed.ScanLines.Should().HaveCount(3);
        parsed.ScanLines[0].UncompressedPixels[0].Should().Be(0);
        parsed.ScanLines[1].UncompressedPixels[0].Should().Be(10);
        parsed.ScanLines[2].UncompressedPixels[0].Should().Be(20);
    }

    [Fact]
    public void RoundTrip_FullResource_ByteForByte()
    {
        var original = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 5;
        original.SkintightMinVal = 0; // a new map has the range of version 7, which version 5 does not store
        original.SkintightDelta = 0;
        original.DoubledWidth = 256;
        original.Height = 512;
        original.AgeGender = AgeGenderFlags.Teen | AgeGenderFlags.Male;
        original.Physique = Physiques.Lean;
        original.IsShapeOrNormals = ShapeOrNormals.Shape;
        original.MinCol = 5;
        original.MaxCol = 7; // 3 pixels wide
        original.MinRow = 10;
        original.MaxRow = 11; // 2 scan lines
        original.HasRobeChannel = RobeChannel.IsCopy;

        // Add two uncompressed scan lines
        for (int i = 0; i < 2; i++)
        {
            var scanLine = new ScanLine
            {
                IsCompressed = false,
                RobeChannel = RobeChannel.IsCopy,
                UncompressedPixels = new byte[] { 11, 22, 33, 44, 55, 66, 77, 88, 99 },
                Width = 3
            };
            original.ScanLines.Add(scanLine);
        }

        var data1 = original.Data.ToArray();
        var parsed = new DeformerMapResource(TestKey, data1);
        var data2 = parsed.Data.ToArray();

        data2.Should().BeEquivalentTo(data1, "round-trip should produce identical bytes");
    }

    [Fact]
    public void Factory_Create_ReturnsCorrectType()
    {
        var factory = new DeformerMapResourceFactory();
        var resource = factory.Create(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Should().BeOfType<DeformerMapResource>();
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsResourceWithDefaults()
    {
        var factory = new DeformerMapResourceFactory();
        var resource = factory.CreateEmpty(TestKey) as DeformerMapResource;

        resource.Should().NotBeNull();
        resource!.Version.Should().Be(7);
    }

    [Fact]
    public void Physiques_EnumValues_AreCorrect()
    {
        ((byte)Physiques.Heavy).Should().Be(0);
        ((byte)Physiques.Fit).Should().Be(1);
        ((byte)Physiques.Lean).Should().Be(2);
        ((byte)Physiques.Bony).Should().Be(3);
        ((byte)Physiques.Pregnant).Should().Be(4);
        ((byte)Physiques.HipsWide).Should().Be(5);
        ((byte)Physiques.HipsNarrow).Should().Be(6);
        ((byte)Physiques.WaistWide).Should().Be(7);
        ((byte)Physiques.WaistNarrow).Should().Be(8);
        ((byte)Physiques.Ignore).Should().Be(9);
        ((byte)Physiques.Average).Should().Be(100);
    }

    [Fact]
    public void ShapeOrNormals_EnumValues_AreCorrect()
    {
        ((byte)ShapeOrNormals.Shape).Should().Be(0);
        ((byte)ShapeOrNormals.Normals).Should().Be(1);
    }

    // Version 7/9 layouts: derived from S4S field names plus byte analysis of the installed game
    // (see DeformerMapResource remarks). Synthetic fixtures only.

    /// <summary>Builds a version 7 or 9 map: width 2, three rows (uncompressed, compressed, empty).</summary>
    private static byte[] BuildNewVersionMap(uint version, RobeChannel robe, byte bytesPerLayer = 3)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x130u);        // doubled width
        w.Write(0x9Eu);         // height
        w.Write(0x3078u);       // age/gender
        w.Write(6u);            // species (v7+)
        w.Write((byte)0);       // physique
        w.Write((byte)1);       // shape or normals
        if (version >= 9)
        {
            w.Write(bytesPerLayer); // B1
            w.Write((byte)0);       // B2
            w.Write((byte)2);       // B3
        }

        w.Write(0u); w.Write(1u); // min/max col -> width 2
        w.Write(4u); w.Write(6u); // min/max row -> 3 scan lines
        w.Write((byte)robe);
        w.Write(-0.25f);        // skin-tight min
        w.Write(0.5f);          // skin-tight delta
        if (robe == RobeChannel.Present)
        {
            w.Write(-0.125f);   // robe min
            w.Write(0.75f);     // robe delta
        }

        long totalPos = ms.Position;
        w.Write(0);             // total bytes, patched below
        long start = ms.Position;

        // Uncompressed line
        int pixelSize = robe == RobeChannel.Present ? 2 * bytesPerLayer : bytesPerLayer;
        w.Write((ushort)(4 + (2 * pixelSize)));
        w.Write((byte)0);
        w.Write((byte)robe);
        for (int i = 0; i < 2 * pixelSize; i++) w.Write((byte)(0x80 + i));

        // Compressed line: 2 indexes, RLE bytes
        byte[] rle = [2, 1, 2, 3];
        w.Write((ushort)(4 + 1 + 8 + rle.Length));
        w.Write((byte)1);
        w.Write((byte)RobeChannel.Dropped);
        w.Write((byte)2);
        w.Write((ushort)0); w.Write((ushort)2);
        w.Write((ushort)0); w.Write((ushort)1);
        w.Write(rle);

        // Empty line: size 3, flag 2, nothing else
        w.Write((ushort)3);
        w.Write((byte)2);

        long end = ms.Position;
        ms.Position = totalPos;
        w.Write((int)(end - start));
        w.Flush();
        return ms.ToArray();
    }

    [Theory]
    [InlineData(RobeChannel.Present)]
    [InlineData(RobeChannel.Dropped)]
    [InlineData(RobeChannel.IsCopy)]
    public void Version7_ParsesFieldsAndRoundTrips(RobeChannel robe)
    {
        var data = BuildNewVersionMap(7, robe);

        var resource = new DeformerMapResource(TestKey, data);

        resource.Version.Should().Be(7);
        resource.Species.Should().Be(Species.Horse);
        resource.AgeGender.Should().Be((AgeGenderFlags)0x3078);
        resource.IsShapeOrNormals.Should().Be(ShapeOrNormals.Normals);
        resource.MinRow.Should().Be(4);
        resource.MaxRow.Should().Be(6);
        resource.HasRobeChannel.Should().Be(robe);
        resource.SkintightMinVal.Should().Be(-0.25f);
        resource.SkintightDelta.Should().Be(0.5f);
        // Without a stored robe range the robe range is the skin-tight range (MorphMaker DMAP.cs lines 102-106).
        resource.RobeMinVal.Should().Be(robe == RobeChannel.Present ? -0.125f : -0.25f);
        resource.RobeDelta.Should().Be(robe == RobeChannel.Present ? 0.75f : 0.5f);
        resource.BytesPerLayer.Should().Be(3);
        resource.ScanLines.Should().HaveCount(3);
        resource.ScanLines[0].IsCompressed.Should().BeFalse();
        resource.ScanLines[0].UncompressedPixels.Should().HaveCount(robe == RobeChannel.Present ? 12 : 6);
        resource.ScanLines[1].IsCompressed.Should().BeTrue();
        resource.ScanLines[1].RleArrayOfPixels.Should().Equal(2, 1, 2, 3);
        resource.ScanLines[2].IsEmpty.Should().BeTrue();
        resource.ScanLines[2].IsCompressed.Should().BeFalse();
        resource.ScanLines[2].ScanLineDataSize.Should().Be(3);

        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Version9_ParsesLayerBytesAndRoundTrips(byte bytesPerLayer)
    {
        var data = BuildNewVersionMap(9, RobeChannel.Present, bytesPerLayer);

        var resource = new DeformerMapResource(TestKey, data);

        resource.Version.Should().Be(9);
        resource.Species.Should().Be(Species.Horse);
        resource.B1.Should().Be(bytesPerLayer);
        resource.B2.Should().Be(0);
        resource.B3.Should().Be(2);
        resource.BytesPerLayer.Should().Be(bytesPerLayer);
        resource.RobeMinVal.Should().Be(-0.125f);
        resource.RobeDelta.Should().Be(0.75f);
        resource.ScanLines.Should().HaveCount(3);
        resource.ScanLines[0].UncompressedPixels.Should().HaveCount(2 * 2 * bytesPerLayer);
        resource.ScanLines[2].IsEmpty.Should().BeTrue();

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version7_WithoutScanLines_RoundTrips()
    {
        var original = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty)
        {
            Version = 7,
            Species = Species.Dog,
            HasRobeChannel = RobeChannel.Present,
            SkintightMinVal = -1f,
            SkintightDelta = 2f,
            RobeMinVal = -3f,
            RobeDelta = 4f,
        };

        var data = original.Data.ToArray();

        data.Should().HaveCount(39 + 4 + 8 + 8);
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(data.Length - 4)).Should().Be(0);
        var parsed = new DeformerMapResource(TestKey, data);
        parsed.Species.Should().Be(Species.Dog);
        parsed.RobeDelta.Should().Be(4f);
        parsed.ScanLines.Should().BeEmpty();
        parsed.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(10u)]
    [InlineData(0xFFFFFFFFu)]
    public void UnverifiedVersion_IsRefused(uint version)
    {
        var data = BuildNewVersionMap(7, RobeChannel.Dropped);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>()
            .Which.MaxSupportedVersion.Should().Be(DeformerMapResource.MaxSupportedVersion);
    }

    [Fact]
    public void UnverifiedVersion_CannotBeWritten()
    {
        var resource = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 10 };

        var act = () => resource.Data.ToArray();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 0xA has no known layout and cannot be written. Set Version to 5, 7 or 9.");
    }

    [Fact]
    public void UnverifiedVersion_OfAMapLoadedWithVersion8_NamesVersion8AsAWayOut()
    {
        // The way out names each version that the writer takes for this map: 5, 7 and 9, and the kept-only version 8
        // that the map was loaded with (DECISIONS.md D-0026).
        var resource = new DeformerMapResource(TestKey, Version8WithScanLines) { Version = 10 };

        var act = () => resource.Data.ToArray();

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 0xA has no known layout and cannot be written. Set Version to 5, 7, 8 or 9.");
    }

    [Theory]
    [InlineData(99)]
    [InlineData(12)]
    [InlineData(0)]
    public void UncompressedScanLine_WithAStoredSizeThatIsNotItsSize_IsRefused(int storedSize)
    {
        // A version 5 map with one uncompressed line of 3 pixels: 4 header bytes and 9 pixel bytes, so the stored size
        // is 13 (legacy DeformerMapResource.cs lines 219-252). The writer computes the size, so another stored size
        // would change on save. No game map has such a line (scan of December 2026). One damaged map of the sample mods
        // has one, and TS4Tools 0.7.0 refused that map too, with another message.
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty)
        {
            Version = 5,
            SkintightMinVal = 0,
            SkintightDelta = 0,
            MinCol = 0,
            MaxCol = 2,
            MinRow = 0,
            MaxRow = 0,
            HasRobeChannel = RobeChannel.Dropped,
        };
        map.ScanLines.Add(new ScanLine
        {
            IsCompressed = false,
            RobeChannel = RobeChannel.Dropped,
            UncompressedPixels = [1, 2, 3, 4, 5, 6, 7, 8, 9],
            Width = 3,
        });
        var data = map.Data.ToArray();
        int line = data.Length - 13;
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(line)).Should().Be(13);
        new DeformerMapResource(TestKey, data).Data.ToArray().Should().Equal(data);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(line), (ushort)storedSize);

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>()
            .WithMessage($"DMAP scan line 0: Uncompressed scan line has data size {storedSize}, expected 13 (4 header bytes and 9 pixel bytes)");
    }

    [Fact]
    public void Version7_InvalidScanLineFlag_Throws()
    {
        var data = BuildNewVersionMap(7, RobeChannel.Dropped);
        // First scan line starts right after the 51-byte header; its flag byte is at +2.
        data[51 + 2] = 3;

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void LegacyVersion_EmptyScanLine_IsWrittenAsThreeBytes()
    {
        // Below version 7 an empty line is kept only (DECISIONS.md D-0026), so the map is loaded with one, and the line
        // is replaced with one made in code.
        var resource = new DeformerMapResource(TestKey, BuildVersion5Map(3, maxCol: 1, maxRow: 0, EmptyLine));
        resource.ScanLines[0] = new ScanLine { IsEmpty = true };

        resource.Data.ToArray()[^3..].Should().Equal(3, 0, 2);
    }

    [Fact]
    public void RobeChannel_EnumValues_AreCorrect()
    {
        ((byte)RobeChannel.Present).Should().Be(0);
        ((byte)RobeChannel.Dropped).Should().Be(1);
        ((byte)RobeChannel.IsCopy).Should().Be(2);
    }


    [Fact]
    public void Serialize_Version9_ZeroBytesPerLayer_Throws()
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped));
        map.B1 = 0;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP bytes per layer (B1) is zero and cannot be written. Set B1 to the bytes per layer of the scan lines (3 or 4 in the game data).");

        // The lines of the map hold 3-byte layers.
        map.B1 = 3;
        new DeformerMapResource(TestKey, map.Data).B1.Should().Be(3);
    }

    [Fact]
    public void Serialize_UncompressedLineEncodedForAnotherLayerSize_Throws()
    {
        // The uncompressed line holds 4-byte layers; version 7 reads 3-byte layers, so writing it verbatim would
        // misalign every following line.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 4));
        map.Version = 7;
        // Version 7 does not store B1 to B3, so they must hold the values that the reader gives for version 7.
        map.B1 = 3;
        map.B3 = 0;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels holds 8 bytes but the line needs 6: 2 pixels x 1 layer x 3 bytes per layer (version 0x7). Set UncompressedPixels to an array of 6 bytes (0x80 in each byte is no delta), or build the scan lines again from an image with DeformerMapImageConverter.ImportFromImage.");

        // The first way of the message: an array of the length that the line needs.
        map.ScanLines[0].UncompressedPixels = [0x80, 0x80, 0x80, 0x81, 0x81, 0x81];
        var reread = new DeformerMapResource(TestKey, map.Data);
        reread.ScanLines[0].UncompressedPixels.Should().Equal(0x80, 0x80, 0x80, 0x81, 0x81, 0x81);
    }

    [Fact]
    public void Serialize_Version9_LineOfAnotherLayerSize_NamesB1AsTheOtherWay()
    {
        // DeformerMapImageConverter converts only 3-byte layers, so for B1 = 4 the message names B1 and not the import.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 3));
        map.B1 = 4;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels holds 6 bytes but the line needs 8: 2 pixels x 1 layer x 4 bytes per layer (version 0x9). If the compressed lines of the map hold pixels of 3 bytes per layer too (ScanLine.RleArrayOfPixels gives the layout of a run), set B1 to 3, the bytes per layer that every uncompressed line of the map holds (B1 is the pixel size of every line, and the writer does not check the compressed lines). Otherwise, set UncompressedPixels to an array of 8 bytes.");

        map.B1 = 3;
        var reread = new DeformerMapResource(TestKey, map.Data);
        reread.B1.Should().Be(3);
    }

    [Fact]
    public void Serialize_Version9_LineOf4ByteLayersWithB1Of3_NamesB1To4AndSettingItGivesTheOriginalBytes()
    {
        // The map holds 4-byte layers (B1 = 4 in the game data of version 9). The user sets B1 = 3. The line then holds
        // 8 bytes for a width of 2 pixels, so 8 / 2 = 4 bytes per layer. Setting B1 back restores the bytes.
        byte[] original = BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 4);
        var map = new DeformerMapResource(TestKey, original);
        map.B1 = 3;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels holds 8 bytes but the line needs 6: 2 pixels x 1 layer x 3 bytes per layer (version 0x9). If the compressed lines of the map hold pixels of 4 bytes per layer too (ScanLine.RleArrayOfPixels gives the layout of a run), set B1 to 4, the bytes per layer that every uncompressed line of the map holds (B1 is the pixel size of every line, and the writer does not check the compressed lines). Otherwise, set UncompressedPixels to an array of 6 bytes (0x80 in each byte is no delta), or build the scan lines again from an image with DeformerMapImageConverter.ImportFromImage.");

        map.B1 = 4;
        map.Data.ToArray().Should().Equal(original);
    }

    [Fact]
    public void Serialize_Version9_LineLengthThatIsNoMultipleOfTheWidth_NamesNoB1Value()
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 3));
        map.ScanLines[0].UncompressedPixels = [1, 2, 3, 4, 5];

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels holds 5 bytes but the line needs 6: 2 pixels x 1 layer x 3 bytes per layer (version 0x9). Set UncompressedPixels to an array of 6 bytes (0x80 in each byte is no delta), or build the scan lines again from an image with DeformerMapImageConverter.ImportFromImage.");

        // No B1 from 1 to 255 makes 5 bytes fit 2 pixels, so the message must not offer B1.
        for (int b1 = 1; b1 <= 255; b1++)
        {
            map.B1 = (byte)b1;
            FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>();
        }
    }

    [Fact]
    public void Serialize_Version9_TwoUncompressedLinesOfDifferentLayerSizes_NamesNoB1Value()
    {
        // B1 applies to every line. Line 0 holds 4 bytes per layer and line 1 holds 3, so no B1 fits both: a value
        // taken from line 0 alone would make line 1 fail, and its message would send the user back.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 3));
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [1, 2, 3, 4, 5, 6] };
        map.ScanLines[0].UncompressedPixels = [1, 2, 3, 4, 5, 6, 7, 8];

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels holds 8 bytes but the line needs 6: 2 pixels x 1 layer x 3 bytes per layer (version 0x9). Set UncompressedPixels to an array of 6 bytes (0x80 in each byte is no delta), or build the scan lines again from an image with DeformerMapImageConverter.ImportFromImage.");

        // The way that the message names leads to a write.
        map.ScanLines[0].UncompressedPixels = [1, 2, 3, 4, 5, 6];
        new DeformerMapResource(TestKey, map.Data).ScanLines[1].UncompressedPixels.Should().Equal(1, 2, 3, 4, 5, 6);
    }

    [Fact]
    public void Serialize_Version9_TwoUncompressedLinesOfTheSameOtherLayerSize_NamesB1AndSettingItWrites()
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 3));
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [1, 2, 3, 4, 5, 6, 7, 8] };
        map.ScanLines[0].UncompressedPixels = [1, 2, 3, 4, 5, 6, 7, 8];

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0:*Set B1 to 4, the bytes per layer that every uncompressed line of the map holds (no byte changes), or set UncompressedPixels to an array of 6 bytes*");

        map.B1 = 4;
        new DeformerMapResource(TestKey, map.Data).ScanLines[1].UncompressedPixels.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8);
    }

    [Fact]
    public void Serialize_Version9_LengthFitsAnotherB1AndTheOtherRobeChannel_NamesBothAndEachWrites()
    {
        // One uncompressed line with 2 layers of 3 bytes, and RobeChannel set to Dropped: the 12 bytes fit B1 = 6 with
        // 1 layer, and B1 = 3 with 2 layers. The lengths do not show which value the user changed.
        byte[] original = BuildNewVersionMap(9, RobeChannel.Present, bytesPerLayer: 3);
        var map = new DeformerMapResource(TestKey, original);
        map.ScanLines[0].RobeChannel = RobeChannel.Dropped;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels holds 12 bytes but the line needs 6: 2 pixels x 1 layer x 3 bytes per layer (version 0x9). If the compressed lines of the map hold pixels of 6 bytes per layer too (ScanLine.RleArrayOfPixels gives the layout of a run), set B1 to 6, the bytes per layer that every uncompressed line of the map holds (B1 is the pixel size of every line, and the writer does not check the compressed lines). Otherwise, set RobeChannel of the line to Present (the line holds 2 layers), which changes no byte, or set UncompressedPixels to an array of 6 bytes (0x80 in each byte is no delta), or build the scan lines again from an image with DeformerMapImageConverter.ImportFromImage.");

        map.B1 = 6;
        new DeformerMapResource(TestKey, map.Data).B1.Should().Be(6);

        map.B1 = 3;
        map.ScanLines[0].RobeChannel = RobeChannel.Present;
        map.Data.ToArray().Should().Equal(original);
    }

    [Fact]
    public void Serialize_Version9_CompressedLineInTheMap_B1StepStatesTheConditionOnTheCompressedLines()
    {
        // B1 is also the pixel size in the runs of a compressed line, and the writer does not decode the runs. The
        // map of the builder holds a compressed line, so the message must not say that the step changes no byte.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 4));
        map.ScanLines.Exists(l => l.IsCompressed).Should().BeTrue();
        map.B1 = 3;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Contain("If the compressed lines of the map hold pixels of 4 bytes per layer too (ScanLine.RleArrayOfPixels gives the layout of a run), set B1 to 4")
            .And.NotContain("no byte changes");
    }

    [Fact]
    public void Serialize_Version9_LineNeedsMoreThanTheFileCanStore_NamesTheWidthAndB1AndNoArrayLength()
    {
        // 8192 pixels x 2 layers x 4 bytes = 65,536 bytes, and 4 bytes of header: more than the 65,535 of the size
        // field. An array of the needed length would be refused, so the message must not name one.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 4));
        map.MaxCol = 8191;
        map.ScanLines[0].RobeChannel = RobeChannel.Present;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: 8192 pixels x 2 layers (RobeChannel Present) x 4 bytes per layer give a line of 65540 bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds 8 bytes). Lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");

        // The named way: a lower B1, and the length that the line then needs.
        map.B1 = 3;
        map.ScanLines[0].UncompressedPixels = new byte[8192 * 2 * 3];
        new DeformerMapResource(TestKey, map.Data).ScanLines[0].UncompressedPixels.Should().HaveCount(8192 * 2 * 3);
    }

    [Fact]
    public void Serialize_Version9_B1AloneSetAboveTheLineLimit_NamesTheB1ThatEveryLineHolds()
    {
        // 8192 pixels x 2 layers x 3 bytes fit the file. B1 = 4 alone then asks for 65,536 bytes, too many with the
        // 4 bytes of header. The step that restores the map is the B1 that every line holds, so it comes first.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Present, bytesPerLayer: 3));
        map.MaxCol = 8191;
        map.ScanLines[0].UncompressedPixels = new byte[8192 * 2 * 3];
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = new byte[8192 * 3] };
        byte[] before = map.Data.ToArray();
        map.B1 = 4;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: 8192 pixels x 2 layers (RobeChannel Present) x 4 bytes per layer give a line of 65540 bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds 49152 bytes). Set B1 to 3, the bytes per layer that every uncompressed line of the map holds (no byte changes), or lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");

        map.B1 = 3;
        map.Data.ToArray().Should().Equal(before);
    }

    [Fact]
    public void Serialize_Version9_LaterLineCannotFitAtB1_IsRefusedBeforeAnEarlierLineOfTheWrongLength()
    {
        // Line 0 has 1 layer and line 1 has 2. With B1 = 4 and 8192 pixels, line 0 fits (32,768 bytes) and line 1
        // does not (65,536). The message of line 0 would name an array for B1 = 4. The user would then reach line 1,
        // learn that B1 must change, and find the new array of line 0 wrong again. So line 1 is refused first, while
        // the message still names the B1 that every line holds.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 3));
        map.MaxCol = 8191;
        map.ScanLines[0].UncompressedPixels = new byte[8192 * 3];
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Present, UncompressedPixels = new byte[8192 * 2 * 3] };
        byte[] before = map.Data.ToArray();
        map.B1 = 4;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 1: 8192 pixels x 2 layers (RobeChannel Present) x 4 bytes per layer give a line of 65540 bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds 49152 bytes). Set B1 to 3, the bytes per layer that every uncompressed line of the map holds (no byte changes), or lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");

        map.B1 = 3;
        map.Data.ToArray().Should().Equal(before);
    }

    [Fact]
    public void Serialize_Version9_OneLayerLineAndTwoLayerLineBothCannotFit_NamesTheLineThatNeedsTheMostBytes()
    {
        // With B1 = 8 and 8192 pixels, line 0 (1 layer) needs 65,536 bytes and line 1 (2 layers) needs 131,072. A
        // width or a B1 that fits line 0 can still be too large for line 1, and the array that the user then gave to
        // line 0 would be wrong again. So the message is for line 1: what fits it fits every line.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 3));
        map.MaxCol = 8191;
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Present, UncompressedPixels = new byte[6] };
        map.B1 = 8;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 1: 8192 pixels x 2 layers (RobeChannel Present) x 8 bytes per layer give a line of 131076 bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds 6 bytes). Lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");

        // A B1 that fits line 1 fits line 0 too: the two arrays for it are the last edits.
        map.B1 = 3;
        map.ScanLines[1].UncompressedPixels = new byte[8192 * 2 * 3];
        map.ScanLines[0].UncompressedPixels = new byte[8192 * 3];
        new DeformerMapResource(TestKey, map.Data).ScanLines[1].UncompressedPixels.Should().HaveCount(8192 * 2 * 3);
    }

    [Fact]
    public void Serialize_Version9_LineOfTheNeededLengthAboveTheLineLimit_NamesTheWidthAndB1()
    {
        // The line holds exactly the 65,536 bytes that 8192 pixels x 2 layers x 4 bytes need. No array can fit.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Present, bytesPerLayer: 4));
        map.MaxCol = 8191;
        map.ScanLines[0].UncompressedPixels = new byte[65536];

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: 8192 pixels x 2 layers (RobeChannel Present) x 4 bytes per layer give a line of 65540 bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds 65536 bytes). Lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");

        map.B1 = 3;
        map.ScanLines[0].UncompressedPixels = new byte[8192 * 2 * 3];
        new DeformerMapResource(TestKey, map.Data).ScanLines[0].UncompressedPixels.Should().HaveCount(8192 * 2 * 3);
    }

    [Fact]
    public void Serialize_Version9_RobeChannelAloneSetAboveTheLineLimit_NamesTheRobeChannelThatTheLineHolds()
    {
        // 8192 pixels x 1 layer x 4 bytes fit. RobeChannel Present alone asks for 65,536 bytes, which do not.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 4));
        map.MaxCol = 8191;
        map.ScanLines[0].UncompressedPixels = new byte[8192 * 4];
        // A second uncompressed line with another bytes per layer, so that no B1 fits every line.
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = new byte[8192 * 4] };
        byte[] before = map.Data.ToArray();
        map.ScanLines[0].RobeChannel = RobeChannel.Present;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: 8192 pixels x 2 layers (RobeChannel Present) x 4 bytes per layer give a line of 65540 bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds 32768 bytes). Set RobeChannel of the line to Dropped or IsCopy (the line holds 1 layer, and IsCopy gives the robe the skin-tight layer), which changes no byte, or lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");

        map.ScanLines[0].RobeChannel = RobeChannel.Dropped;
        map.Data.ToArray().Should().Equal(before);
    }

    [Fact]
    public void Serialize_Version9_LineWithOneLayerIsAlsoTooLarge_NamesNoRobeChannelStep()
    {
        // 2 pixels x 2 layers x 255 bytes fit, so the width is raised: 8192 x 255 bytes are too many with 1 layer too.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Present, bytesPerLayer: 3));
        map.MaxCol = 8191;
        map.B1 = 255;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: 8192 pixels x 2 layers (RobeChannel Present) x 255 bytes per layer give a line of 4177924 bytes, larger than the 65535 bytes that the file can store (UncompressedPixels holds 12 bytes). Lower the width (MaxCol - MinCol + 1) or B1, and give UncompressedPixels the length that the line then needs.");
    }

    [Fact]
    public void Serialize_Version9_OtherLayerCountDoesNotFitTheFile_NamesNoRobeChannelStep()
    {
        // The line holds 65,536 bytes: 2 layers at 8192 pixels and B1 = 4. With RobeChannel Present the line would
        // have 65,540 bytes with its header, which the file cannot store, so the message must not name that step.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 4));
        map.MaxCol = 8191;
        map.ScanLines[0].UncompressedPixels = new byte[65536];

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels holds 65536 bytes but the line needs 32768: 8192 pixels x 1 layer x 4 bytes per layer (version 0x9). Set UncompressedPixels to an array of 32768 bytes.");

        map.ScanLines[0].UncompressedPixels = new byte[32768];
        new DeformerMapResource(TestKey, map.Data).ScanLines[0].UncompressedPixels.Should().HaveCount(32768);
    }

    [Theory]
    [InlineData(RobeChannel.Present, RobeChannel.Dropped, "needs 6: 2 pixels x 1 layer x 3 bytes per layer (version 0x9). Set RobeChannel of the line to Present (the line holds 2 layers), which changes no byte, or set UncompressedPixels to an array of 6 bytes")]
    [InlineData(RobeChannel.Dropped, RobeChannel.Present, "needs 12: 2 pixels x 2 layers (RobeChannel Present) x 3 bytes per layer (version 0x9). Set RobeChannel of the line to Dropped or IsCopy (the line holds 1 layer, and IsCopy gives the robe the skin-tight layer), which changes no byte, or set UncompressedPixels to an array of 12 bytes")]
    [InlineData(RobeChannel.IsCopy, RobeChannel.Present, "needs 12: 2 pixels x 2 layers (RobeChannel Present) x 3 bytes per layer (version 0x9). Set RobeChannel of the line to Dropped or IsCopy (the line holds 1 layer, and IsCopy gives the robe the skin-tight layer), which changes no byte, or set UncompressedPixels to an array of 12 bytes")]
    public void Serialize_Version9_RobeChannelOfOneLineChanged_NamesRobeChannelAndSettingItBackGivesTheBytesFromBeforeTheEdit(
        RobeChannel stored, RobeChannel edited, string expectedPart)
    {
        // An edit of RobeChannel alone changes the layer count of the line. The length then fits B1 = 6 (or no whole
        // value), which is not what the line holds: the way out is to set RobeChannel back.
        // The builder stores 1 layer for Dropped. IsCopy stores 1 layer too, so the line is set to it after the load.
        var map = new DeformerMapResource(TestKey,
            BuildNewVersionMap(9, stored == RobeChannel.IsCopy ? RobeChannel.Dropped : stored, bytesPerLayer: 3));
        map.ScanLines[0].RobeChannel = stored;
        // A second uncompressed line that holds 3 bytes per layer, so that no B1 fits every line after the edit.
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [1, 2, 3, 4, 5, 6] };
        byte[] before = map.Data.ToArray();
        map.ScanLines[0].RobeChannel = edited;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage($"DMAP scan line 0: UncompressedPixels holds * bytes but the line {expectedPart}*");

        map.ScanLines[0].RobeChannel = stored;
        map.Data.ToArray().Should().Equal(before);
    }

    [Fact]
    public void Serialize_EmptyScanLineBuiltInCode_WritesTheSizeTheParserRequires()
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped));
        int emptyIndex = map.ScanLines.FindIndex(l => l.IsEmpty);
        map.ScanLines[emptyIndex] = new ScanLine { IsEmpty = true };

        var reparsed = new DeformerMapResource(TestKey, map.Data);

        reparsed.ScanLines[emptyIndex].IsEmpty.Should().BeTrue();
        reparsed.ScanLines[emptyIndex].ScanLineDataSize.Should().Be(3);
    }

    // Version 5 maps of the shape that the s4pi layout reads: 39-byte header, then scan lines.

    private static byte[] BuildVersion5Map(uint totalBytes, uint maxCol, uint maxRow, params byte[][] lines)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(5u);            // version
        w.Write(0x130u);        // doubled width
        w.Write(0x9Eu);         // height
        w.Write(0x3078u);       // age/gender
        w.Write((byte)0);       // physique
        w.Write((byte)0);       // shape or normals
        w.Write(0u); w.Write(maxCol);
        w.Write(0u); w.Write(maxRow);
        w.Write((byte)RobeChannel.Dropped);
        w.Write(totalBytes);
        foreach (var line in lines) w.Write(line);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>
    /// The line that the MorphMaker Compress() makes for width 10 and pixels AAAA BBBBBB, with A = (10, 20, 30) and
    /// B = (40, 50, 60) (legacy_references/TS4MorphMaker/src/DMAP.cs lines 736-797): two runs, so the index table is
    /// built from [0, 4] and [0, 1], the last entry is duplicated, and entry 1 is reset because 4 is above 1 * (10 / 3).
    /// That gives numIndexes 3, pixelPos [0, 0, 4], dataPos [0, 0, 1]. The size is numIndexes * 4 + rle + 5 = 25.
    /// </summary>
    private static byte[] MorphMakerRleLine(byte flag = 1)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)25);
        w.Write(flag);
        w.Write((byte)RobeChannel.Dropped);
        w.Write((byte)3);
        w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)4);
        w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)1);
        w.Write(new byte[] { 4, 10, 20, 30, 6, 40, 50, 60 });
        w.Flush();
        return ms.ToArray();
    }

    [Fact]
    public void Version5_TotalBytesHoldingTheLineCount_ParsesBothLinesAndWritesTheByteSize()
    {
        // The s4pi writer stores the number of scan lines in this field (DeformerMapResource.cs line 115), here 2.
        // Both references use the field only as zero or non-zero on read, so both lines must parse.
        byte[] line = [10, 0, 0, (byte)RobeChannel.Dropped, 1, 2, 3, 4, 5, 6]; // size 4 + 6, uncompressed
        var data = BuildVersion5Map(totalBytes: 2, maxCol: 1, maxRow: 1, line, line);

        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines.Should().HaveCount(2);
        map.ScanLines[1].UncompressedPixels.Should().Equal(1, 2, 3, 4, 5, 6);
        var written = map.Data.ToArray();
        BinaryPrimitives.ReadInt32LittleEndian(written.AsSpan(35)).Should().Be(20); // two lines of 10 bytes
        written.AsSpan(39).ToArray().Should().Equal(line.Concat(line));
    }

    [Fact]
    public void DataAfterTheLastScanLine_IsRefused()
    {
        // Neither reference checks the end, so the bytes would be lost on save. The SMOD, RIG, NameMap and sculpt
        // readers refuse the same case. No game map has such bytes, and none of the sample mod maps that the reader
        // accepts has them (scan of December 2026).
        byte[] line = [10, 0, 0, (byte)RobeChannel.Dropped, 1, 2, 3, 4, 5, 6];
        var data = BuildVersion5Map(totalBytes: 20, maxCol: 1, maxRow: 1, line, line).Concat(new byte[4]).ToArray();

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage("*4 bytes after the last scan line, at offset 59*");
    }

    // The writer refuses what the reader refuses. Expected values: the reader (Parse) needs MaxRow - MinRow + 1 scan
    // lines, a width of 1 to 8192 and no bytes after the last line. Each test makes the named change, expects the
    // refusal, then does the named step and expects that the bytes read back.

    private static DeformerMapResource TwoLineMap()
    {
        byte[] line = [10, 0, 0, (byte)RobeChannel.Dropped, 1, 2, 3, 4, 5, 6];
        return new DeformerMapResource(TestKey, BuildVersion5Map(20, maxCol: 1, maxRow: 1, line, line));
    }

    private static void ReadsBack(DeformerMapResource map)
    {
        var bytes = map.Data.ToArray();
        new DeformerMapResource(TestKey, bytes).Data.ToArray().Should().Equal(bytes);
    }

    [Fact]
    public void Writer_RefusesOneScanLineTooMany_UntilMaxRowIsRaised()
    {
        var map = TwoLineMap();
        map.ScanLines.Add(map.ScanLines[0]);

        var act = () => map.Data;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*3 scan lines*MinRow 0 to MaxRow 1 gives 2 rows. Set MaxRow to 2, or add or remove scan lines so that ScanLines holds 2.");
        map.MaxRow = 2;
        ReadsBack(map);
    }

    [Fact]
    public void Writer_RefusesOneScanLineTooFew_UntilTheLineIsAddedBack()
    {
        var map = TwoLineMap();
        var removed = map.ScanLines[1];
        map.ScanLines.RemoveAt(1);

        var act = () => map.Data;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*1 scan lines*MinRow 0 to MaxRow 1 gives 2 rows. Set MaxRow to 0, or add or remove scan lines so that ScanLines holds 2.");
        map.ScanLines.Add(removed);
        ReadsBack(map);
    }

    [Fact]
    public void Writer_RefusesALoweredMaxRow_UntilItIsSetBack()
    {
        var map = TwoLineMap();
        map.MaxRow = 0;

        var act = () => map.Data;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*2 scan lines*MinRow 0 to MaxRow 0 gives 1 row*Set MaxRow to 1*");
        map.MaxRow = 1;
        ReadsBack(map);
    }

    [Fact]
    public void Writer_RefusesAMaxRowBelowMinRow()
    {
        var map = TwoLineMap();
        map.MinRow = 5;

        var act = () => map.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*MaxRow 1 is below MinRow 5. Set MaxRow to 6.");
        map.MinRow = 0;
        ReadsBack(map);
    }

    [Fact]
    public void MinRowAtTheTopOfTheRange_WithOneLine_ReadsBack()
    {
        // MinRow 0xFFFFFFFF and MaxRow 0xFFFFFFFF give one row in 64 bits. The reader and the writer agree on it.
        var map = TwoLineMap();
        map.ScanLines.RemoveAt(1);
        map.MinRow = uint.MaxValue;
        map.MaxRow = uint.MaxValue;

        ReadsBack(map);
        new DeformerMapResource(TestKey, map.Data).ScanLines.Should().HaveCount(1);
    }

    [Fact]
    public void Writer_WithMinRowAtTheTopOfTheRangeAndTwoLines_NamesMinRow_AndTheStepWorks()
    {
        // MinRow + 2 - 1 does not fit in the 32-bit MaxRow, so the message must name MinRow. With MaxRow 0 a lower
        // MinRow cannot give 2 rows, so the step starts the range at row 0.
        var map = TwoLineMap();
        map.MinRow = uint.MaxValue;
        map.MaxRow = 0;

        var reversed = () => map.Data;

        reversed.Should().Throw<InvalidOperationException>()
            .WithMessage("*2 scan lines but MaxRow 0 is below MinRow 4294967295*Set MinRow to 0 and MaxRow to 1*");
        map.MinRow = 0;
        map.MaxRow = 1;
        ReadsBack(map);

        // With MaxRow 0xFFFFFFFF the range gives 1 row, and a lower MinRow gives 2.
        map.MinRow = uint.MaxValue;
        map.MaxRow = uint.MaxValue;
        var oneRow = () => map.Data;

        oneRow.Should().Throw<InvalidOperationException>()
            .WithMessage("*2 scan lines but MinRow 4294967295 to MaxRow 4294967295 gives 1 row*Set MinRow to 4294967294*");
        map.MinRow = uint.MaxValue - 1;
        ReadsBack(map);
    }

    [Fact]
    public void Writer_WithMoreLinesThanTheFileCanHold_GivesTheLineLimitFirst()
    {
        // The reader refuses more than 8,192 rows (MaxScanLines). No MaxRow makes 8,193 lines readable, so the
        // message must say to remove lines and not to change MaxRow.
        var map = TwoLineMap();
        var line = map.ScanLines[0];
        map.ScanLines = Enumerable.Repeat(line, 8193).ToList();

        var act = () => map.Data;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP has 8193 scan lines but the file can hold at most 8192. Remove scan lines.");
        map.ScanLines.RemoveAt(0);
        map.MaxRow = 8191;
        ReadsBack(map);
    }

    [Fact]
    public void Reader_RefusesAReversedRowRange()
    {
        // s4pi and MorphMaker compute MaxRow - MinRow + 1 in 32 bits, which gives 2 rows here. This reader refuses
        // the range, because the writer cannot write it.
        byte[] line = [10, 0, 0, (byte)RobeChannel.Dropped, 1, 2, 3, 4, 5, 6];
        var data = BuildVersion5Map(totalBytes: 20, maxCol: 1, maxRow: 0, line, line);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(26), uint.MaxValue); // MinRow

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage("*MaxRow 0 is below MinRow 4294967295*");
    }

    [Fact]
    public void Reader_RefusesAReversedColumnRange()
    {
        // MinCol 0xFFFFFFFF and MaxCol 0 give a width of 2 in 32 bits. This reader refuses the range.
        byte[] line = [10, 0, 0, (byte)RobeChannel.Dropped, 1, 2, 3, 4, 5, 6];
        var data = BuildVersion5Map(totalBytes: 10, maxCol: 0, maxRow: 0, line);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(18), uint.MaxValue); // MinCol

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage("*MaxCol 0 is below MinCol 4294967295*");
    }

    [Fact]
    public void Writer_RefusesAWidthOutOfRange()
    {
        var map = TwoLineMap();
        map.MaxCol = 8192; // width 8193

        var tooWide = () => map.Data;

        tooWide.Should().Throw<InvalidOperationException>().WithMessage("*width of 8193*at most 8192*Lower MaxCol*");

        map.MaxCol = 0;
        map.MinCol = 1; // MaxCol below MinCol
        var inverted = () => map.Data;

        inverted.Should().Throw<InvalidOperationException>().WithMessage("*MaxCol 0 is below MinCol 1*");

        map.MinCol = 0;
        map.MaxCol = 1;
        ReadsBack(map);
    }

    [Fact]
    public void Writer_RefusesNullScanLines_UntilTheyAreSet()
    {
        var map = TwoLineMap();
        map.ScanLines = null!;

        var act = () => map.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*ScanLines is null*");
        map.ScanLines = [];
        ReadsBack(map);
    }

    [Fact]
    public void Writer_IgnoresTheRowsOfAMapWithoutScanLines()
    {
        // With no scan lines the writer stores 0 in the size field, and the reader then ignores the ranges.
        var map = TwoLineMap();
        map.ScanLines.Clear();
        map.MaxRow = 500;

        ReadsBack(map);
    }

    [Fact]
    public void WriteThenRead_OfValidMaps_GivesTheSameBytes()
    {
        foreach (var data in new[]
        {
            BuildVersion5Map(25, maxCol: 9, maxRow: 0, MorphMakerRleLine()),
            BuildNewVersionMap(7, RobeChannel.Present),
            BuildNewVersionMap(9, RobeChannel.Dropped, bytesPerLayer: 4),
        })
        {
            var map = new DeformerMapResource(TestKey, data);
            var written = map.Data.ToArray();
            new DeformerMapResource(TestKey, written).Data.ToArray().Should().Equal(written);
        }
    }

    [Fact]
    public void DataAfterTheHeaderOfAMapWithoutScanLines_IsRefused()
    {
        // A field of 0 means no scan lines: the s4pi writer then writes nothing more (DeformerMapResource.cs lines
        // 114-119), and the game maps with no scan lines end after the field.
        byte[] line = [10, 0, 0, (byte)RobeChannel.Dropped, 1, 2, 3, 4, 5, 6];
        var data = BuildVersion5Map(totalBytes: 0, maxCol: 1, maxRow: 0, line);

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage("*10 bytes after the header (the map has no scan lines), at offset 39*");
        var empty = BuildVersion5Map(totalBytes: 0, maxCol: 1, maxRow: 0);
        new DeformerMapResource(TestKey, empty).Data.ToArray().Should().Equal(empty);
    }

    [Fact]
    public void MorphMakerRleLine_ParsesRoundTripsAndConvertsToImage()
    {
        var data = BuildVersion5Map(25, maxCol: 9, maxRow: 0, MorphMakerRleLine());

        var map = new DeformerMapResource(TestKey, data);

        var line = map.ScanLines.Should().ContainSingle().Subject;
        line.IsCompressed.Should().BeTrue();
        line.NumIndexes.Should().Be(3);
        line.PixelPosIndexes.Should().Equal([0, 0, 4]);
        line.DataPosIndexes.Should().Equal([0, 0, 1]);
        line.RleArrayOfPixels.Should().Equal(4, 10, 20, 30, 6, 40, 50, 60);
        line.ScanLineDataSize.Should().Be(25);
        map.Data.ToArray().Should().Equal(data);

        var image = DeformerMapImageConverter.ToImage(map, DeformerMapImageType.Skin)!;
        byte[] a = [10, 20, 30];
        byte[] b = [40, 50, 60];
        image.Pixels.Should().Equal(Enumerable.Repeat(a, 4).Concat(Enumerable.Repeat(b, 6)).SelectMany(x => x));
    }

    [Fact]
    public void Version5_CompressedFlagTwo_IsCompressedAndWrittenBackAsOne()
    {
        // s4pi reads the flag with ReadBoolean, so any non-zero value is a compressed line (this pins s4pi).
        // MorphMaker reads 2 as NoData for every version, but the 250 version 5 game maps hold only 0 and 1.
        var data = BuildVersion5Map(25, maxCol: 9, maxRow: 0, MorphMakerRleLine(flag: 2));

        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines[0].IsCompressed.Should().BeTrue();
        map.ScanLines[0].IsEmpty.Should().BeFalse();
        map.Data.ToArray()[39 + 2].Should().Be(1);
    }

    [Fact]
    public void ScanLine_RleDataChangedAfterParse_WritesTheNewSize()
    {
        // Before the fix the stored size of 25 was written for 12 bytes of RLE data, and 4 bytes were lost on reading.
        var map = new DeformerMapResource(TestKey, BuildVersion5Map(25, maxCol: 9, maxRow: 0, MorphMakerRleLine()));
        byte[] longer = [4, 10, 20, 30, 2, 1, 1, 1, 4, 40, 50, 60];
        map.ScanLines[0].RleArrayOfPixels = longer;

        map.ScanLines[0].ScanLineDataSize.Should().Be(29);
        var reparsed = new DeformerMapResource(TestKey, map.Data);

        reparsed.ScanLines[0].RleArrayOfPixels.Should().Equal(longer);
        reparsed.ScanLines[0].ScanLineDataSize.Should().Be(29);
    }

    [Fact]
    public void ScanLine_NumIndexesNotEqualToTheArrays_CannotBeWritten()
    {
        var map = new DeformerMapResource(TestKey, BuildVersion5Map(25, maxCol: 9, maxRow: 0, MorphMakerRleLine()));
        map.ScanLines[0].NumIndexes = 4;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: the compressed line has NumIndexes 4 but 3 pixel positions and 3 data positions. Give PixelPosIndexes and DataPosIndexes the same length, and set NumIndexes to it.");
        FluentActions.Invoking(() => map.ScanLines[0].ValidateForWrite()).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line: the compressed line has NumIndexes 4*");

        map.ScanLines[0].NumIndexes = 2;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>().WithMessage("*NumIndexes*");

        // The step of the message: NumIndexes equal to the length of both arrays.
        map.ScanLines[0].NumIndexes = 3;
        new DeformerMapResource(TestKey, map.Data).ScanLines[0].NumIndexes.Should().Be(3);
    }

    [Fact]
    public void ScanLine_LargerThanSixteenBits_CannotBeWritten()
    {
        var map = new DeformerMapResource(TestKey, BuildVersion5Map(25, maxCol: 9, maxRow: 0, MorphMakerRleLine()));
        map.ScanLines[0].RleArrayOfPixels = new byte[70000];

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: the line of 70017 bytes is larger than the 65535 bytes that the file can store. Make RleArrayOfPixels shorter, or store the line uncompressed in UncompressedPixels.");
    }

    [Fact]
    public void Version7_RobeSwitchedOnLater_GetsTheSkintightRangeAndWritesIt()
    {
        // MorphMaker uses the skin-tight range as the robe range when the file holds none
        // (legacy_references/TS4MorphMaker/src/DMAP.cs lines 102-106). Before the fix the robe range stayed (0, 0).
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped));
        byte[] skin = new byte[2 * 3 * 3];
        byte[] robe = new byte[2 * 3 * 3];

        DeformerMapImageConverter.ImportFromImage(map, skin, robe, width: 2, height: 3);
        var reparsed = new DeformerMapResource(TestKey, map.Data);

        reparsed.HasRobeChannel.Should().Be(RobeChannel.Present);
        reparsed.RobeMinVal.Should().Be(-0.25f);
        reparsed.RobeDelta.Should().Be(0.5f);
    }

    [Fact]
    public void Version7_RobeRangeFollowsTheSkintightRangeUntilItIsSet()
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped));

        map.SkintightMinVal = -1f;
        map.RobeMinVal.Should().Be(-1f);

        map.RobeMinVal = -2f;
        map.SkintightMinVal = -3f;

        map.RobeMinVal.Should().Be(-2f);
    }

    [Fact]
    public void ScanLine_ImageImportOfNoDeltaRow_IsAnUncompressedLine()
    {
        // An image has no empty lines: a row of 0x80 pixels is stored as pixels, not as an empty scan line.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped));
        byte[] skin = Enumerable.Repeat((byte)0x80, 2 * 3).ToArray();

        DeformerMapImageConverter.ImportFromImage(map, skin, default, width: 2, height: 1);

        map.ScanLines.Should().ContainSingle().Which.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void Writer_ScanLineWithANullArray_IsRefusedWithItsReason()
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty);
        map.MinRow = 0;
        map.MaxRow = 0;
        map.MinCol = 0;
        map.MaxCol = 0;
        map.ScanLines.Add(new ScanLine { UncompressedPixels = null! });

        var act = () => map.Data;

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 0: UncompressedPixels is null. Set it to an empty array.");
    }

    [Fact]
    public void Writer_NamesTheIndexOfTheWrongScanLine()
    {
        // TwoLineMap has two lines. The messages give the 0-based index, as the RIG writer does.
        var map = TwoLineMap();
        map.ScanLines[1].RleArrayOfPixels = null!;
        map.ScanLines[1].IsCompressed = true;
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 1: RleArrayOfPixels is null. Set it to an empty array.");

        map = TwoLineMap();
        map.ScanLines[1] = null!;
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 1 is null. Remove it or set a scan line.");
    }

    // Before version 7 the stored size decides what a flag of 2 is. s4pi reads the flag with ReadBoolean and a
    // compressed line needs at least 5 bytes (DeformerMapResource.cs lines 220-245), so a flag 2 line of 3 bytes is the
    // empty line of TS4 MorphMaker (DMAP.cs lines 344-349, written with the size 3 at lines 727-732).

    private static readonly byte[] EmptyLine = [3, 0, 2];

    private static readonly byte[] DroppedLineOfWidth2 = [10, 0, 0, (byte)RobeChannel.Dropped, 1, 2, 3, 4, 5, 6];

    [Fact]
    public void Version5_EmptyLineOfThreeBytes_IsEmptyAndGivesBackItsBytes()
    {
        var data = BuildVersion5Map(13, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, EmptyLine);

        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines.Should().HaveCount(2);
        var empty = map.ScanLines[1];
        empty.IsEmpty.Should().BeTrue();
        empty.IsCompressed.Should().BeFalse();
        empty.RobeChannel.Should().Be(RobeChannel.Dropped);
        empty.ScanLineDataSize.Should().Be(3);
        map.Data.ToArray().Should().Equal(data);
        DeformerMapImageConverter.ToImage(map, DeformerMapImageType.Skin)!.Pixels
            .Should().Equal(1, 2, 3, 4, 5, 6, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80);
    }

    [Fact]
    public void Version5_EmptyLineAndCompressedFlagTwoLine_AreToldApartByTheStoredSize()
    {
        // Line 0: flag 2 with the 25 bytes of a compressed line. Line 1: flag 2 with the 3 bytes of an empty line.
        var data = BuildVersion5Map(28, maxCol: 9, maxRow: 1, MorphMakerRleLine(flag: 2), EmptyLine);

        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines[0].IsCompressed.Should().BeTrue();
        map.ScanLines[0].IsEmpty.Should().BeFalse();
        map.ScanLines[0].RleArrayOfPixels.Should().Equal(4, 10, 20, 30, 6, 40, 50, 60);
        map.ScanLines[1].IsEmpty.Should().BeTrue();

        // The compressed line is written with the flag 1 (s4pi), the empty line keeps its flag 2. No other byte changes.
        var expected = (byte[])data.Clone();
        expected[39 + 2] = 1;
        map.Data.ToArray().Should().Equal(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    public void Version5_FlagTwoWithASizeOfNeitherKind_IsRefused(ushort storedSize)
    {
        // An empty line has 3 bytes and a compressed line at least 5. The s4pi reader throws on these sizes, and the
        // version 7 reader refuses an empty line of another size. Bytes follow, so the refusal is not the end of data.
        byte[] line = [(byte)storedSize, 0, 2, (byte)RobeChannel.Dropped, 0, 0, 0, 0, 0, 0];
        var data = BuildVersion5Map(10, maxCol: 1, maxRow: 0, line);

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage(
            $"DMAP scan line 0: Scan line with compression value 2 has data size {storedSize}: an empty line has 3 and a compressed line at least 5");
    }

    [Fact]
    public void Version7_FlagTwoWithTheSizeOfACompressedLine_IsRefused()
    {
        // From version 7 a flag of 2 is always an empty line, so its stored size must be 3.
        var data = BuildNewVersionMap(7, RobeChannel.Dropped);
        data[51 + 10 + 2] = 2; // line 1 is compressed, with the stored size 17

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage("DMAP scan line 1: Empty scan line has data size 17, expected 3");
    }

    [Fact]
    public void ScanLine_ParseOfTheLegacyLayout_ReadsTheThreeByteEmptyLine()
    {
        int offset = 0;

        var line = ScanLine.Parse([3, 0, 2, 0xFF], ref offset, 2);

        line.IsEmpty.Should().BeTrue();
        offset.Should().Be(3);
    }

    [Fact]
    public void Writer_Version5EmptyLine_IsWrittenAsThreeBytesAndReadsBack()
    {
        // What the reader takes before version 7, the writer writes (DECISIONS.md D-0025), for a map that was loaded
        // below version 7 with an empty line: below version 7 the empty line is kept only (DECISIONS.md D-0026). The
        // lines are made in code again.
        var resource = new DeformerMapResource(TestKey, BuildVersion5Map(13, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, EmptyLine));
        resource.ScanLines.Clear();
        resource.ScanLines.Add(new ScanLine { UncompressedPixels = [1, 2, 3, 4, 5, 6], RobeChannel = RobeChannel.Dropped });
        resource.ScanLines.Add(new ScanLine { IsEmpty = true });

        var written = resource.Data.ToArray();

        written.Should().Equal(BuildVersion5Map(13, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, EmptyLine));
        var reread = new DeformerMapResource(TestKey, written);
        reread.Version.Should().Be(5);
        reread.ScanLines[1].IsEmpty.Should().BeTrue();
        reread.Data.ToArray().Should().Equal(written);
    }

    [Fact]
    public void Writer_LegacyVersionEmptyLine_SetToNotEmptyOnly_NamesUncompressedPixelsAndTheImport()
    {
        // A line made as new ScanLine { IsEmpty = true } has RobeChannel Present (0), so with IsEmpty false it is an
        // uncompressed line of 2 layers and no pixels. The message names the length and the two ways.
        var resource = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 5, SkintightMinVal = 0, SkintightDelta = 0, MaxCol = 1, MaxRow = 1 };
        resource.ScanLines.Add(new ScanLine { UncompressedPixels = [1, 2, 3, 4, 5, 6], RobeChannel = RobeChannel.Dropped });
        resource.ScanLines.Add(new ScanLine { IsEmpty = true });
        var image = DeformerMapImageConverter.ToImage(resource, DeformerMapImageType.Skin)!;
        resource.ScanLines[1].IsEmpty = false;

        FluentActions.Invoking(() => resource.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 1: UncompressedPixels holds 0 bytes but the line needs 12: 2 pixels x 2 layers (RobeChannel Present) x 3 bytes per layer (version 0x5). Set UncompressedPixels to an array of 12 bytes (0x80 in each byte is no delta), or build the scan lines again from an image with DeformerMapImageConverter.ImportFromImage.");

        // The second way: build the lines again from the image of the map (the empty line gives 0x80 pixels).
        DeformerMapImageConverter.ImportFromImage(resource, image.Pixels, [], image.Width, image.Height);
        var reread = new DeformerMapResource(TestKey, resource.Data);
        reread.ScanLines.Should().HaveCount(2);
        reread.ScanLines[0].UncompressedPixels.Should().Equal(1, 2, 3, 4, 5, 6);
        reread.ScanLines[1].UncompressedPixels.Should().Equal(Enumerable.Repeat((byte)0x80, 6));
    }

    [Fact]
    public void Reader_NamesTheIndexOfTheDamagedScanLine()
    {
        // BuildNewVersionMap writes line 0 uncompressed (4 + 6 bytes), line 1 compressed, line 2 empty. A flag of 3
        // in line 1 is not a valid value for version 7.
        var data = BuildNewVersionMap(7, RobeChannel.Dropped);
        data[51 + 10 + 2] = 3;

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage("DMAP scan line 1: Invalid scan line compression value: 3");
    }

    // The layouts of the class remarks: version 5 stores no species and no skin-tight range (the reader gives
    // Species.Invalid and 0), and versions below 9 store no B1 to B3 (the reader gives 3, 0 and 0).

    [Fact]
    public void Writer_Version5_RefusesASpeciesOrRangeThatItCannotStore()
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped));
        map.Version = 5;

        // The versions that the messages name are those that this map can be written with: 6 and 8 are kept only.
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 5 does not store Species, so the value Horse (6) would be lost. Set Version to 7 or 9, or set Species to Invalid (0).");
        map.Species = Species.Invalid;
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 5 does not store SkintightMinVal, so the value -0.25 would be lost. Set Version to 7 or 9, or set SkintightMinVal to 0.");
        map.SkintightMinVal = 0;
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 5 does not store SkintightDelta, so the value 0.5 would be lost*");
        map.SkintightDelta = -0f;
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("*SkintightDelta, so the value -0 would be lost*");
        map.SkintightDelta = 0;

        // The empty line (line 2) is kept only below version 7, and the map was loaded with version 7.
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 2: IsEmpty is true in a map of version 5.*");
        map.ScanLines[2] = new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [0x80, 0x80, 0x80, 0x80, 0x80, 0x80] };

        var reread = new DeformerMapResource(TestKey, map.Data);
        reread.Version.Should().Be(5);
        reread.Species.Should().Be(Species.Invalid);
        reread.Data.ToArray().Should().Equal(map.Data.ToArray());
    }

    [Fact]
    public void Writer_Version7_KeepsTheSpeciesAndTheRanges()
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped));
        map.Species = Species.Cat;
        map.SkintightMinVal = -2f;

        var reread = new DeformerMapResource(TestKey, map.Data);

        reread.Species.Should().Be(Species.Cat);
        reread.SkintightMinVal.Should().Be(-2f);
        reread.SkintightDelta.Should().Be(0.5f);
    }

    [Theory]
    [InlineData(1, (byte)4, (byte)0, (byte)0, "B1")]
    [InlineData(2, (byte)3, (byte)1, (byte)0, "B2")]
    [InlineData(3, (byte)3, (byte)0, (byte)2, "B3")]
    public void Writer_Version7_RefusesALayerByteThatItCannotStore(int _, byte b1, byte b2, byte b3, string name)
    {
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped));
        map.B1 = b1;
        map.B2 = b2;
        map.B3 = b3;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage($"DMAP version 7 does not store {name}*Set Version to 9, or set {name} to*");

        // Version 9 stores the three bytes. The lines of the map hold 3-byte layers, so B1 goes back to 3 for the write.
        map.Version = 9;
        map.B1 = 3;
        var reread = new DeformerMapResource(TestKey, map.Data);
        reread.B2.Should().Be(b2);
        reread.B3.Should().Be(b3);
    }

    [Fact]
    public void Writer_Version9MapChangedToVersion7_SavesOnceTheLayerBytesAreTheVersion7Values()
    {
        // A game version 9 map holds B3 = 2 (class remarks), which version 7 does not store.
        var map = new DeformerMapResource(TestKey, BuildNewVersionMap(9, RobeChannel.Dropped));
        map.Version = 7;
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>().WithMessage("*B3*");

        map.B3 = 0;
        var reread = new DeformerMapResource(TestKey, map.Data);
        reread.Version.Should().Be(7);
        reread.B1.Should().Be(3);
    }

    // Versions 6 and 8: their layouts come from the version checks of the TS4 MorphMaker reader and writer alone
    // (legacy_references/TS4MorphMaker/src/DMAP.cs lines 85, 93, 262 and 270): the species from version 6, the ranges
    // from version 7. No game map has either version, so these fixtures are synthetic.

    // Version 6, robe channel Present, no scan lines: the species but no ranges, 43 bytes.
    private static readonly byte[] Version6WithoutScanLines =
    [
        0x06, 0x00, 0x00, 0x00, // version
        0x30, 0x01, 0x00, 0x00, // doubled width
        0x9E, 0x00, 0x00, 0x00, // height
        0x78, 0x30, 0x00, 0x00, // age/gender
        0x02, 0x00, 0x00, 0x00, // species (Dog)
        0x01,                   // physique (Fit)
        0x00,                   // shape or normals (Shape)
        0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, // min/max col
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // min/max row
        0x00,                   // robe channel (Present): no range follows in version 6
        0x00, 0x00, 0x00, 0x00, // total bytes
    ];

    // Version 6, robe channel Present, width 2, two scan lines: an uncompressed line with 2 layers and an empty line.
    private static readonly byte[] Version6WithScanLines =
    [
        0x06, 0x00, 0x00, 0x00, // version
        0x30, 0x01, 0x00, 0x00, // doubled width
        0x9E, 0x00, 0x00, 0x00, // height
        0x78, 0x30, 0x00, 0x00, // age/gender
        0x03, 0x00, 0x00, 0x00, // species (Cat)
        0x00,                   // physique
        0x01,                   // shape or normals (Normals)
        0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, // min/max col: width 2
        0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, // min/max row: 2 lines
        0x00,                   // robe channel (Present)
        0x13, 0x00, 0x00, 0x00, // total bytes: 16 + 3
        0x10, 0x00, 0x00, 0x00, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, // uncompressed, robe Present
        0x03, 0x00, 0x02,       // empty line
    ];

    // Version 8, robe channel Present, width 2, three scan lines: uncompressed, compressed and empty, as version 7.
    private static readonly byte[] Version8WithScanLines =
    [
        0x08, 0x00, 0x00, 0x00, // version
        0x30, 0x01, 0x00, 0x00, // doubled width
        0x9E, 0x00, 0x00, 0x00, // height
        0x78, 0x30, 0x00, 0x00, // age/gender
        0x06, 0x00, 0x00, 0x00, // species (Horse)
        0x00,                   // physique
        0x00,                   // shape or normals (Shape)
        0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, // min/max col: width 2
        0x04, 0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, // min/max row: 3 lines
        0x00,                   // robe channel (Present)
        0x00, 0x00, 0x80, 0xBE, // skin-tight min -0.25
        0x00, 0x00, 0x00, 0x3F, // skin-tight delta 0.5
        0x00, 0x00, 0x00, 0xBE, // robe min -0.125
        0x00, 0x00, 0x40, 0x3F, // robe delta 0.75
        0x24, 0x00, 0x00, 0x00, // total bytes: 16 + 17 + 3
        0x10, 0x00, 0x00, 0x00, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, // uncompressed, robe Present
        0x11, 0x00, 0x01, 0x01, 0x02, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x00, 2, 1, 2, 3, // compressed, Dropped
        0x03, 0x00, 0x02,       // empty line
    ];

    // Version 8, robe channel Dropped, no scan lines: the species and the skin-tight range only, 51 bytes.
    private static readonly byte[] Version8WithoutScanLines =
    [
        0x08, 0x00, 0x00, 0x00, // version
        0x30, 0x01, 0x00, 0x00, // doubled width
        0x9E, 0x00, 0x00, 0x00, // height
        0x78, 0x30, 0x00, 0x00, // age/gender
        0x01, 0x00, 0x00, 0x00, // species (Human)
        0x00,                   // physique
        0x01,                   // shape or normals (Normals)
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // min/max col
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // min/max row
        0x01,                   // robe channel (Dropped): no robe range follows
        0x00, 0x00, 0x40, 0xBF, // skin-tight min -0.75
        0x00, 0x00, 0xC0, 0x3F, // skin-tight delta 1.5
        0x00, 0x00, 0x00, 0x00, // total bytes
    ];

    [Fact]
    public void Version6_WithoutScanLines_ReadsTheSpeciesAndNoRangesAndGivesBackItsBytes()
    {
        var map = new DeformerMapResource(TestKey, Version6WithoutScanLines);

        map.Version.Should().Be(6);
        map.Species.Should().Be(Species.Dog);
        map.Physique.Should().Be(Physiques.Fit);
        map.IsShapeOrNormals.Should().Be(ShapeOrNormals.Shape);
        map.HasRobeChannel.Should().Be(RobeChannel.Present);
        // A robe channel that is present still gives no range in version 6: the stored ranges are 0.
        map.SkintightMinVal.Should().Be(0f);
        map.SkintightDelta.Should().Be(0f);
        map.RobeMinVal.Should().Be(0f);
        map.RobeDelta.Should().Be(0f);
        map.ScanLines.Should().BeEmpty();
        map.Data.ToArray().Should().Equal(Version6WithoutScanLines);
    }

    [Fact]
    public void Version6_WithScanLines_ReadsTheLinesAndGivesBackItsBytes()
    {
        var map = new DeformerMapResource(TestKey, Version6WithScanLines);

        map.Version.Should().Be(6);
        map.Species.Should().Be(Species.Cat);
        map.IsShapeOrNormals.Should().Be(ShapeOrNormals.Normals);
        map.SkintightMinVal.Should().Be(0f);
        map.ScanLines.Should().HaveCount(2);
        map.ScanLines[0].IsCompressed.Should().BeFalse();
        map.ScanLines[0].RobeChannel.Should().Be(RobeChannel.Present);
        map.ScanLines[0].UncompressedPixels.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12);
        map.ScanLines[1].IsEmpty.Should().BeTrue();
        map.Data.ToArray().Should().Equal(Version6WithScanLines);
    }

    [Fact]
    public void Version6_FlagTwoWithTheSizeOfACompressedLine_IsACompressedLine()
    {
        // Version 6 keeps the scan-line rules before version 7: the stored size tells an empty line from a compressed
        // line with flag 2, and the compressed line is written back with the flag 1.
        byte[] data =
        [
            0x06, 0x00, 0x00, 0x00, 0x30, 0x01, 0x00, 0x00, 0x9E, 0x00, 0x00, 0x00, 0x78, 0x30, 0x00, 0x00,
            0x01, 0x00, 0x00, 0x00, // species (Human)
            0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x09, 0x00, 0x00, 0x00, // min/max col: width 10
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // one line
            0x01,                   // robe channel (Dropped)
            0x19, 0x00, 0x00, 0x00, // total bytes 25
            0x19, 0x00, 0x02, 0x01, 0x03, 0x00, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00,
            4, 10, 20, 30, 6, 40, 50, 60,
        ];

        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines[0].IsCompressed.Should().BeTrue();
        map.ScanLines[0].RleArrayOfPixels.Should().Equal(4, 10, 20, 30, 6, 40, 50, 60);
        var expected = (byte[])data.Clone();
        expected[43 + 2] = 1;
        map.Data.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void Version8_WithScanLines_ReadsTheLayoutOfVersion7AndGivesBackItsBytes()
    {
        var map = new DeformerMapResource(TestKey, Version8WithScanLines);

        map.Version.Should().Be(8);
        map.Species.Should().Be(Species.Horse);
        map.MinRow.Should().Be(4);
        map.MaxRow.Should().Be(6);
        map.SkintightMinVal.Should().Be(-0.25f);
        map.SkintightDelta.Should().Be(0.5f);
        map.RobeMinVal.Should().Be(-0.125f);
        map.RobeDelta.Should().Be(0.75f);
        map.B1.Should().Be(3);
        map.ScanLines.Should().HaveCount(3);
        map.ScanLines[0].UncompressedPixels.Should().Equal(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12);
        map.ScanLines[1].IsCompressed.Should().BeTrue();
        map.ScanLines[1].RleArrayOfPixels.Should().Equal(2, 1, 2, 3);
        map.ScanLines[2].IsEmpty.Should().BeTrue();
        map.Data.ToArray().Should().Equal(Version8WithScanLines);
    }

    [Fact]
    public void Version8_WithoutScanLines_ReadsNoRobeRangeForADroppedRobeChannelAndGivesBackItsBytes()
    {
        var map = new DeformerMapResource(TestKey, Version8WithoutScanLines);

        map.Version.Should().Be(8);
        map.Species.Should().Be(Species.Human);
        map.HasRobeChannel.Should().Be(RobeChannel.Dropped);
        map.SkintightMinVal.Should().Be(-0.75f);
        map.SkintightDelta.Should().Be(1.5f);
        map.RobeMinVal.Should().Be(-0.75f);
        map.RobeDelta.Should().Be(1.5f);
        map.ScanLines.Should().BeEmpty();
        map.Data.ToArray().Should().Equal(Version8WithoutScanLines);
    }

    [Fact]
    public void Version8_FollowsTheEmptyLineRuleOfVersion7_AndTakesAFlagOf3OnlyForALineOf4Bytes()
    {
        var data = (byte[])Version8WithScanLines.Clone();
        data[59 + 16 + 2] = 3; // the flag of line 1, a line of 17 bytes

        // A flag of 3 or more is the line of 4 bytes that TS4 MorphMaker reads (see the Version8_LineWithAFlagOf3
        // tests). MorphMaker does not take the stored size, and the writer computes it again, so a save would change a
        // line of another size. s4pi reads no map of version 8, so the line is no compressed line either.
        FluentActions.Invoking(() => new DeformerMapResource(TestKey, data)).Should().Throw<InvalidDataException>()
            .WithMessage("DMAP scan line 1: Scan line with compression value 3 has data size 17: a line with no data has 4");

        data[59 + 16 + 2] = 2;
        FluentActions.Invoking(() => new DeformerMapResource(TestKey, data)).Should().Throw<InvalidDataException>()
            .WithMessage("DMAP scan line 1: Empty scan line has data size 17, expected 3");
    }

    [Fact]
    public void Version6_TruncatedHeader_IsRefused()
    {
        var act = () => new DeformerMapResource(TestKey, Version6WithoutScanLines.AsSpan(0, 42).ToArray());

        act.Should().Throw<InvalidDataException>().WithMessage("DeformerMapResource version 6 data too short: 42 bytes");
    }

    [Fact]
    public void Version8_TruncatedHeader_IsRefused()
    {
        var act = () => new DeformerMapResource(TestKey, Version8WithoutScanLines.AsSpan(0, 50).ToArray());

        act.Should().Throw<InvalidDataException>().WithMessage("DeformerMapResource version 8 data too short: 50 bytes");
    }

    [Fact]
    public void Version8_RobeChannelPresentWithoutTheRobeRange_IsRefused()
    {
        var data = (byte[])Version8WithoutScanLines.Clone();
        data[38] = (byte)RobeChannel.Present; // the 51 bytes then miss the robe range

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage("Unexpected end of data while parsing the deformer map robe range");
    }

    [Fact]
    public void Writer_Version6_StoresTheSpeciesAndRefusesARange()
    {
        // Version 6 stores the species but no range. Version 6 is kept only, so the map is loaded with it, and it gets
        // the range of a new map (version 7).
        var map = new DeformerMapResource(TestKey, Version6WithoutScanLines)
        {
            SkintightMinVal = -0.75f,
            SkintightDelta = 1.5f,
        };

        // 6 is in the list: the map was loaded with it. 8 is not.
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 6 does not store SkintightMinVal, so the value -0.75 would be lost. Set Version to 7 or 9, or set SkintightMinVal to 0.");
        map.SkintightMinVal = 0;
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 6 does not store SkintightDelta, so the value 1.5 would be lost. Set Version to 7 or 9, or set SkintightDelta to 0.");
        map.SkintightDelta = 0;

        map.Data.ToArray().Should().Equal(Version6WithoutScanLines);
    }

    [Fact]
    public void Writer_Version5_RefusesTheSpeciesThatVersion6Stores()
    {
        var map = new DeformerMapResource(TestKey, Version6WithoutScanLines) { Version = 5 };

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP version 5 does not store Species, so the value Dog (2) would be lost. Set Version to 6, 7 or 9, or set Species to Invalid (0).");

        map.Species = Species.Invalid;
        var written = map.Data.ToArray();
        written.Should().HaveCount(39);
        written[0].Should().Be(5);
    }

    [Fact]
    public void Writer_Version7_WritesTheRangesThatVersion6DidNotStore()
    {
        var map = new DeformerMapResource(TestKey, Version6WithoutScanLines) { Version = 8 };
        map.SkintightMinVal = -0.25f;
        map.SkintightDelta = 0.5f;
        map.RobeMinVal = -0.125f;
        map.RobeDelta = 0.75f;

        // Version 8 is kept only, and this map was loaded with version 6.
        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP: Version is 8.*(the game crashed on such maps in a test). Set Version to 5, 7 or 9.");
        map.Version = 7;
        var reread = new DeformerMapResource(TestKey, map.Data);

        reread.Version.Should().Be(7);
        reread.Species.Should().Be(Species.Dog);
        reread.SkintightMinVal.Should().Be(-0.25f);
        reread.RobeDelta.Should().Be(0.75f);
        map.Data.Length.Should().Be(43 + 16);
    }

    // The ranges that a pixel decodes with (MorphMaker DMAP.cs lines 57-60): the stored ranges from version 7, else
    // -0.2 and 0.4 for a shape map (ShapeOrNormals 0) and -0.75 and 1.5 for any other value.

    [Theory]
    [InlineData(5u, ShapeOrNormals.Shape, -0.2f, 0.4f, -0.2f, 0.4f)]
    [InlineData(5u, ShapeOrNormals.Normals, -0.75f, 1.5f, -0.75f, 1.5f)]
    [InlineData(6u, ShapeOrNormals.Shape, -0.2f, 0.4f, -0.2f, 0.4f)]
    [InlineData(6u, ShapeOrNormals.Normals, -0.75f, 1.5f, -0.75f, 1.5f)]
    [InlineData(6u, (ShapeOrNormals)2, -0.75f, 1.5f, -0.75f, 1.5f)]
    [InlineData(7u, ShapeOrNormals.Shape, -0.25f, 0.5f, -0.125f, 0.75f)]
    [InlineData(7u, ShapeOrNormals.Normals, -0.25f, 0.5f, -0.125f, 0.75f)]
    [InlineData(8u, ShapeOrNormals.Shape, -0.25f, 0.5f, -0.125f, 0.75f)]
    [InlineData(9u, ShapeOrNormals.Normals, -0.25f, 0.5f, -0.125f, 0.75f)]
    public void EffectiveRanges_AreThoseOfMorphMaker(
        uint version, ShapeOrNormals kind, float skinMin, float skinDelta, float robeMin, float robeDelta)
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty)
        {
            Version = version,
            IsShapeOrNormals = kind,
            HasRobeChannel = RobeChannel.Present,
            SkintightMinVal = -0.25f,
            SkintightDelta = 0.5f,
            RobeMinVal = -0.125f,
            RobeDelta = 0.75f,
        };

        map.EffectiveSkintightMinVal.Should().Be(skinMin);
        map.EffectiveSkintightDelta.Should().Be(skinDelta);
        map.EffectiveRobeMinVal.Should().Be(robeMin);
        map.EffectiveRobeDelta.Should().Be(robeDelta);
    }

    [Theory]
    [InlineData(RobeChannel.Dropped)]
    [InlineData(RobeChannel.IsCopy)]
    public void EffectiveRobeRange_WithoutAStoredRobeRange_IsTheSkintightRange(RobeChannel robe)
    {
        // MorphMaker reads no robe range then and sets it to the skin-tight range (DMAP.cs lines 102-106). A robe range
        // that was set is not written, so it does not count.
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty)
        {
            HasRobeChannel = robe,
            SkintightMinVal = -0.25f,
            SkintightDelta = 0.5f,
            RobeMinVal = -0.125f,
            RobeDelta = 0.75f,
        };

        map.EffectiveRobeMinVal.Should().Be(-0.25f);
        map.EffectiveRobeDelta.Should().Be(0.5f);
    }

    [Fact]
    public void EffectiveRanges_OfAVersion6MapReadFromAFile_AreTheAssumedRangesWhileTheStoredRangesAre0()
    {
        // Version6WithScanLines is a normals map.
        var map = new DeformerMapResource(TestKey, Version6WithScanLines);

        map.SkintightMinVal.Should().Be(0f);
        map.SkintightDelta.Should().Be(0f);
        map.EffectiveSkintightMinVal.Should().Be(-0.75f);
        map.EffectiveSkintightDelta.Should().Be(1.5f);
        map.EffectiveRobeMinVal.Should().Be(-0.75f);
        map.EffectiveRobeDelta.Should().Be(1.5f);
    }

    [Fact]
    public void EffectiveRanges_HaveNoSetter()
    {
        foreach (var name in new[] { "EffectiveSkintightMinVal", "EffectiveSkintightDelta", "EffectiveRobeMinVal", "EffectiveRobeDelta" })
            typeof(DeformerMapResource).GetProperty(name)!.CanWrite.Should().BeFalse(name);
    }

    // A flag of 3 or more before version 7 (MorphMaker DMAP.cs lines 341-376 and 428-445): with the stored size 4 only
    // the MorphMaker reading reads the line (the size, the flag and the robe byte, no data). With the size of a
    // compressed line only the s4pi reading reads it.

    private static readonly byte[] OtherFlagLine = [4, 0, 3, (byte)RobeChannel.IsCopy];

    [Fact]
    public void Version5_FlagThreeWithTheStoredSize4_IsALineWithNoDataAndGivesBackItsBytes()
    {
        var data = BuildVersion5Map(14, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, OtherFlagLine);

        var map = new DeformerMapResource(TestKey, data);

        var line = map.ScanLines[1];
        line.OtherFlag.Should().Be(3);
        line.IsEmpty.Should().BeFalse();
        line.IsCompressed.Should().BeFalse();
        line.RobeChannel.Should().Be(RobeChannel.IsCopy);
        line.UncompressedPixels.Should().BeEmpty();
        line.ScanLineDataSize.Should().Be(4);
        map.Data.ToArray().Should().Equal(data);
        DeformerMapImageConverter.ToImage(map, DeformerMapImageType.Skin)!.Pixels
            .Should().Equal(1, 2, 3, 4, 5, 6, 0x80, 0x80, 0x80, 0x80, 0x80, 0x80);
    }

    [Fact]
    public void Version6_FlagTwoHundredWithTheStoredSize4_IsALineWithNoData()
    {
        byte[] data =
        [
            0x06, 0x00, 0x00, 0x00, 0x30, 0x01, 0x00, 0x00, 0x9E, 0x00, 0x00, 0x00, 0x78, 0x30, 0x00, 0x00,
            0x01, 0x00, 0x00, 0x00, // species (Human)
            0x00, 0x00,
            0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, // width 2
            0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, // one line
            0x01,                   // robe channel (Dropped)
            0x04, 0x00, 0x00, 0x00, // total bytes 4
            0x04, 0x00, 0xC8, 0x01, // size 4, flag 200, robe Dropped
        ];

        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines[0].OtherFlag.Should().Be(200);
        map.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Version5_FlagThreeWithASizeOfNeitherKind_IsRefused(ushort storedSize)
    {
        byte[] line = [(byte)storedSize, 0, 3, (byte)RobeChannel.Dropped, 0, 0, 0, 0, 0, 0];
        var data = BuildVersion5Map(10, maxCol: 1, maxRow: 0, line);

        var act = () => new DeformerMapResource(TestKey, data);

        act.Should().Throw<InvalidDataException>().WithMessage(
            $"DMAP scan line 0: Scan line with compression value 3 has data size {storedSize}: a line with no data has 4 and a compressed line at least 5");
    }

    [Fact]
    public void Version5_FlagThreeWithTheSizeOfACompressedLine_IsCompressedAndWrittenBackAsOne()
    {
        var data = BuildVersion5Map(25, maxCol: 9, maxRow: 0, MorphMakerRleLine(flag: 3));

        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines[0].IsCompressed.Should().BeTrue();
        map.ScanLines[0].OtherFlag.Should().Be(0);
        var expected = (byte[])data.Clone();
        expected[39 + 2] = 1;
        map.Data.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void Writer_LineWithOtherFlag_IsRefusedInVersion7()
    {
        var map = new DeformerMapResource(TestKey, BuildVersion5Map(14, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, OtherFlagLine));
        map.Version = 7;

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 1: OtherFlag is 3, but in version 7 and 9 the flag of a line is 0, 1 or 2, and version 7 cannot store it. Set OtherFlag to 0 (and give the line the fields of its kind), or set Version to 5.");

        // The version of the message. The kept-only versions 6 and 8 are not named: the map was loaded with 5.
        map.Version = 5;
        map.Data.ToArray().Should().Equal(BuildVersion5Map(14, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, OtherFlagLine));
    }

    [Fact]
    public void Writer_LineWithOtherFlag_InVersion7_NamesTheKeptOnlyVersionThatTheMapWasLoadedWith()
    {
        var map = new DeformerMapResource(TestKey, Version8MapWithAnOtherFlagLine()) { Version = 7 };

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("*or set Version to 5 or 8.");
        map.Version = 8;
        map.Data.ToArray().Should().Equal(Version8MapWithAnOtherFlagLine());
    }

    // Version 8: TS4Tools 0.7.0 did not read it and no game map has it, so a flag of 3 or more is read as TS4
    // MorphMaker reads it in every version (DMAP.cs lines 341-376), as before version 7. Version 8 and the OtherFlag
    // line are kept only (DECISIONS.md D-0026), so the map is built from bytes: the version 5 map of
    // Version5_FlagThreeWithTheStoredSize4 with the header of version 7 (the species and the skin-tight range, 0).
    private static byte[] Version8MapWithAnOtherFlagLine() =>
    [
        0x08, 0x00, 0x00, 0x00, // version
        0x30, 0x01, 0x00, 0x00, // doubled width
        0x9E, 0x00, 0x00, 0x00, // height
        0x78, 0x30, 0x00, 0x00, // age/gender
        0x00, 0x00, 0x00, 0x00, // species (Invalid)
        0x00, 0x00,             // physique, shape or normals
        0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, // min/max col: width 2
        0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, // min/max row: 2 lines
        0x01,                   // robe channel (Dropped): no robe range follows
        0x00, 0x00, 0x00, 0x00, // skin-tight min 0
        0x00, 0x00, 0x00, 0x00, // skin-tight delta 0
        0x0E, 0x00, 0x00, 0x00, // total bytes: 10 + 4
        .. DroppedLineOfWidth2,
        .. OtherFlagLine,
    ];

    [Fact]
    public void Version8_LineWithAFlagOf3_IsALineWithOtherFlag_AndRoundTrips()
    {
        var data = Version8MapWithAnOtherFlagLine();
        // The header of version 7 (species and two ranges: 4 + 8 bytes more than version 5), then the two lines
        data.Length.Should().Be(39 + 12 + 14);
        data[^4..].Should().Equal(OtherFlagLine);

        var map = new DeformerMapResource(TestKey, data);

        map.Version.Should().Be(8u);
        map.ScanLines[1].OtherFlag.Should().Be(3);
        map.ScanLines[1].RobeChannel.Should().Be(RobeChannel.IsCopy);
        map.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData((byte)3, "DMAP scan line 1: Scan line with compression value 3 has data size 3: a line with no data has 4")]
    [InlineData((byte)5, "DMAP scan line 1: Scan line with compression value 3 has data size 5: a line with no data has 4")]
    public void Version8_LineWithAFlagOf3AndAnotherSize_IsRefused(byte size, string message)
    {
        var data = Version8MapWithAnOtherFlagLine();
        data[^4] = size;

        FluentActions.Invoking(() => new DeformerMapResource(TestKey, data)).Should().Throw<InvalidDataException>()
            .WithMessage(message);
    }

    [Theory]
    [InlineData((byte)7)]
    [InlineData((byte)9)]
    public void Version7And9_LineWithAFlagOf3_IsRefused(byte version)
    {
        // The same bytes with the version of a map that the game has: the check of TS4Tools 0.7.0 stays.
        var data = Version8MapWithAnOtherFlagLine();
        if (version == 9)
        {
            // Version 9 has three more bytes after the shape-or-normals byte (B1 = 3 bytes for each layer). From
            // version 6 the species comes before the physique byte, so they are at offset 22.
            data = [.. data[..22], 3, 0, 0, .. data[22..]];
        }
        data[0] = version;

        FluentActions.Invoking(() => new DeformerMapResource(TestKey, data)).Should().Throw<InvalidDataException>()
            .WithMessage("DMAP scan line 1: Invalid scan line compression value: 3");
    }

    [Theory]
    [InlineData((byte)1, "DMAP scan line 0: OtherFlag is 1, which names a compressed line (1) or an empty line (2). Set OtherFlag to 0 and set IsCompressed to true, or set OtherFlag to a value from 3 to 255 that a line of the loaded map had (a new map takes none).")]
    [InlineData((byte)2, "DMAP scan line 0: OtherFlag is 2, which names a compressed line (1) or an empty line (2). Set OtherFlag to 0 and set IsEmpty to true, or set OtherFlag to a value from 3 to 255 that a line of the loaded map had (a new map takes none).")]
    public void Writer_OtherFlagOfAKnownKind_IsRefused(byte flag, string message)
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 5, SkintightMinVal = 0, SkintightDelta = 0, MaxCol = 1 };
        map.ScanLines.Add(new ScanLine { OtherFlag = flag });

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>().WithMessage(message);
    }

    // A new map is version 7. The refusal of a flag of 3 or more in version 7 and 9 says that the flag of a line is 0, 1
    // or 2 there, so it must not answer OtherFlag 1 or 2.
    [Theory]
    [InlineData((byte)1, "DMAP scan line 0: OtherFlag is 1, which names a compressed line (1) or an empty line (2). Set OtherFlag to 0 and set IsCompressed to true, or set OtherFlag to a value from 3 to 255 that a line of the loaded map had (a new map takes none).")]
    [InlineData((byte)2, "DMAP scan line 0: OtherFlag is 2, which names a compressed line (1) or an empty line (2). Set OtherFlag to 0 and set IsEmpty to true, or set OtherFlag to a value from 3 to 255 that a line of the loaded map had (a new map takes none).")]
    public void Writer_OtherFlagOfAKnownKind_InANewMap_IsRefusedWithTheWayOutOfThatFlag(byte flag, string message)
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { MaxCol = 1 };
        map.Version.Should().Be(7u);
        map.ScanLines.Add(new ScanLine { OtherFlag = flag });

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        // The way out that the message names
        map.ScanLines[0] = flag == 1
            // One run of 2 pixels with one layer for the width 2, and the index table of 2 entries that a line has
            ? new ScanLine { IsCompressed = true, RobeChannel = RobeChannel.Dropped, NumIndexes = 2, PixelPosIndexes = [0, 0], DataPosIndexes = [0, 0], RleArrayOfPixels = [2, 0x80, 0x80, 0x80] }
            : new ScanLine { IsEmpty = true };
        var written = new DeformerMapResource(TestKey, map.Data);
        written.ScanLines.Should().ContainSingle();
        // The image export reads the line, so the line is a valid one
        DeformerMapImageConverter.ToImage(written, DeformerMapImageType.Skin).Should().NotBeNull();
    }

    [Fact]
    public void Writer_OtherFlagOnACompressedLine_IsRefused()
    {
        var line = new ScanLine { OtherFlag = 3, IsCompressed = true };

        FluentActions.Invoking(line.ValidateForWrite).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line: OtherFlag is 3 and IsCompressed is true, but a line is of one kind only. Set OtherFlag to 0, or set IsCompressed to false.");
    }

    // Kept-only forms (DECISIONS.md D-0026): the game has maps of version 5, 7 and 9, with the robe channels 0, 1 and 2,
    // empty lines only from version 7, and no OtherFlag line; TS4 MorphMaker makes version 7 maps with those robe
    // channels and empty lines (legacy_references/TS4MorphMaker/src/DMAP.cs line 141, lines 224-237 and 727-732). Any
    // other value of these form selectors is written only for a map that was loaded with it. The expected bytes are
    // built by hand (BuildVersion5Map and the literal fixtures above).

    private static string KeptOnlyVersionMessage(uint version) =>
        $"DMAP: Version is {version}. The game has maps of version 5, 7 and 9, and TS4 MorphMaker makes version 7. Version {version} is written only for a map that was loaded with it{(version == 8 ? " (the game crashed on such maps in a test)" : "")}. Set Version to 5, 7 or 9.";

    // A map of the given kept-only version, built by hand: before version 6 the layout of version 5 with the version
    // number changed, else the fixtures of version 6 and 8. physique is the offset of the physique byte.
    private static byte[] KeptOnlyVersionMap(uint version, out int physique)
    {
        physique = version >= 6 ? 20 : 16;
        if (version == 6)
            return (byte[])Version6WithScanLines.Clone();
        if (version == 8)
            return (byte[])Version8WithScanLines.Clone();
        var data = BuildVersion5Map(20, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, DroppedLineOfWidth2);
        data[0] = (byte)version;
        return data;
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(3u)]
    [InlineData(4u)]
    [InlineData(6u)]
    [InlineData(8u)]
    public void KeptOnlyVersion_OfALoadedMap_GivesBackItsBytes_AfterAContentEdit_AndAfterAChangeAwayAndBack(uint version)
    {
        var data = KeptOnlyVersionMap(version, out int physique);
        var map = new DeformerMapResource(TestKey, data);

        map.Version.Should().Be(version);
        map.Data.ToArray().Should().Equal(data);

        map.Physique = Physiques.Lean;
        var edited = (byte[])data.Clone();
        edited[physique] = (byte)Physiques.Lean;
        map.Data.ToArray().Should().Equal(edited);

        map.Version = 7;
        map.Version = 5;
        map.Version = version;
        map.Data.ToArray().Should().Equal(edited);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(3u)]
    [InlineData(4u)]
    [InlineData(6u)]
    [InlineData(8u)]
    public void KeptOnlyVersion_OfANewMap_IsRefused(uint version)
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = version };
        if (version < 7)
        {
            map.SkintightMinVal = 0;
            map.SkintightDelta = 0;
        }

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage(KeptOnlyVersionMessage(version));
    }

    [Theory]
    [InlineData(5u, 3u)]
    [InlineData(5u, 6u)]
    [InlineData(7u, 8u)]
    [InlineData(7u, 0u)]
    [InlineData(9u, 8u)]
    [InlineData(6u, 8u)]
    [InlineData(8u, 6u)]
    [InlineData(2u, 4u)]
    public void KeptOnlyVersion_OfAMapLoadedWithAnotherVersion_IsRefused(uint loaded, uint version)
    {
        var data = loaded switch
        {
            7 or 9 => BuildNewVersionMap(loaded, RobeChannel.Dropped),
            _ => KeptOnlyVersionMap(loaded, out _),
        };
        var map = new DeformerMapResource(TestKey, data) { Version = version };

        FluentActions.Invoking(() => map.Data).Should().Throw<InvalidOperationException>()
            .WithMessage(KeptOnlyVersionMessage(version));
    }

    [Theory]
    [InlineData(5u)]
    [InlineData(7u)]
    [InlineData(9u)]
    public void AllowedVersion_OfANewMap_IsWritten(uint version)
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = version };
        if (version < 7)
        {
            map.SkintightMinVal = 0;
            map.SkintightDelta = 0;
        }

        var data = map.Data.ToArray();

        BinaryPrimitives.ReadUInt32LittleEndian(data).Should().Be(version);
        // The header of the version and the size field: 39 bytes, the species from 6, the ranges (and the robe range,
        // the robe channel is Present) from 7, B1 to B3 from 9.
        data.Length.Should().Be(version switch { 5 => 39, 7 => 39 + 4 + 16, _ => 39 + 4 + 16 + 3 });
    }

    [Fact]
    public void AllowedVersion_OfAMapLoadedWithAKeptOnlyVersion_IsWritten()
    {
        var map = new DeformerMapResource(TestKey, Version8WithoutScanLines) { Version = 9 };

        var data = map.Data.ToArray();

        // Version 9 adds B1 to B3 (3, 0, 0) after the shape-or-normals byte; every other byte stays.
        data.Should().Equal([9, .. Version8WithoutScanLines[1..22], 3, 0, 0, .. Version8WithoutScanLines[22..]]);
    }

    // HasRobeChannel: the byte at offset 34 of a version 5 map.

    [Fact]
    public void KeptOnlyHasRobeChannel_OfALoadedMap_GivesBackItsBytes_AfterAContentEdit_AndAfterAChangeAwayAndBack()
    {
        var data = BuildVersion5Map(20, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, DroppedLineOfWidth2);
        data[34] = 3;
        var map = new DeformerMapResource(TestKey, data);

        map.HasRobeChannel.Should().Be((RobeChannel)3);
        map.Data.ToArray().Should().Equal(data);

        map.ScanLines[1].UncompressedPixels = [9, 9, 9, 9, 9, 9];
        var edited = (byte[])data.Clone();
        edited.AsSpan(49 + 4).Fill(9);
        map.Data.ToArray().Should().Equal(edited);

        map.HasRobeChannel = RobeChannel.Dropped;
        map.Data.ToArray()[34].Should().Be((byte)RobeChannel.Dropped);
        map.HasRobeChannel = (RobeChannel)3;
        map.Data.ToArray().Should().Equal(edited);
    }

    [Theory]
    [InlineData((byte)3)]
    [InlineData((byte)4)]
    [InlineData((byte)255)]
    public void KeptOnlyHasRobeChannel_OfANewMapOrAMapLoadedWithAnotherValue_IsRefused(byte robe)
    {
        string message = $"DMAP: HasRobeChannel is {robe}. The game has maps with the robe channels 0 (Present), 1 (Dropped) and 2 (IsCopy), and TS4 MorphMaker makes the same three. HasRobeChannel {robe} is written only for a map that was loaded with it. Set HasRobeChannel to Present, Dropped or IsCopy.";
        var newMap = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { HasRobeChannel = (RobeChannel)robe };
        FluentActions.Invoking(() => newMap.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        var loaded = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped)) { HasRobeChannel = (RobeChannel)robe };
        FluentActions.Invoking(() => loaded.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        // A map that was loaded with another value of 3 or more
        var data = BuildVersion5Map(20, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, DroppedLineOfWidth2);
        data[34] = robe == 3 ? (byte)200 : (byte)3;
        var other = new DeformerMapResource(TestKey, data) { HasRobeChannel = (RobeChannel)robe };
        FluentActions.Invoking(() => other.Data).Should().Throw<InvalidOperationException>().WithMessage(message);
    }

    [Theory]
    [InlineData(RobeChannel.Present)]
    [InlineData(RobeChannel.Dropped)]
    [InlineData(RobeChannel.IsCopy)]
    public void AllowedHasRobeChannel_IsWritten_AlsoForAMapLoadedWithAKeptOnlyValue(RobeChannel robe)
    {
        var newMap = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { HasRobeChannel = robe };
        newMap.Data.ToArray()[38].Should().Be((byte)robe); // after the species of version 7

        var data = BuildVersion5Map(20, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, DroppedLineOfWidth2);
        data[34] = 3;
        var loaded = new DeformerMapResource(TestKey, data) { HasRobeChannel = robe };
        var expected = (byte[])data.Clone();
        expected[34] = (byte)robe;
        loaded.Data.ToArray().Should().Equal(expected);
    }

    // ScanLine.RobeChannel: an uncompressed line with the robe byte 3 holds one layer (only Present holds two).

    private static readonly byte[] RobeThreeLineOfWidth2 = [10, 0, 0, 3, 1, 2, 3, 4, 5, 6];

    [Fact]
    public void KeptOnlyLineRobeChannel_OfALoadedMap_GivesBackItsBytes_AfterAContentEdit_AndAfterAChangeAwayAndBack()
    {
        var data = BuildVersion5Map(20, maxCol: 1, maxRow: 1, RobeThreeLineOfWidth2, DroppedLineOfWidth2);
        var map = new DeformerMapResource(TestKey, data);

        map.ScanLines[0].RobeChannel.Should().Be((RobeChannel)3);
        map.Data.ToArray().Should().Equal(data);

        map.ScanLines[0].UncompressedPixels = [7, 7, 7, 7, 7, 7];
        var edited = (byte[])data.Clone();
        edited.AsSpan(39 + 4, 6).Fill(7);
        map.Data.ToArray().Should().Equal(edited);

        map.ScanLines[0].RobeChannel = RobeChannel.Dropped;
        map.Data.ToArray()[39 + 3].Should().Be((byte)RobeChannel.Dropped);
        map.ScanLines[0].RobeChannel = (RobeChannel)3;
        map.Data.ToArray().Should().Equal(edited);

        // The value is in the set of the loaded map, so another line can take it too.
        map.ScanLines[1].RobeChannel = (RobeChannel)3;
        edited[49 + 3] = 3;
        map.Data.ToArray().Should().Equal(edited);
    }

    [Theory]
    [InlineData((byte)3)]
    [InlineData((byte)4)]
    [InlineData((byte)255)]
    public void KeptOnlyLineRobeChannel_OfANewMapOrAMapLoadedWithoutThatValue_IsRefused(byte robe)
    {
        string message = $"DMAP scan line 1: RobeChannel is {robe}. The game has lines with the robe channels 0 (Present), 1 (Dropped) and 2 (IsCopy), and TS4 MorphMaker makes the same three. RobeChannel {robe} is written only for a map that was loaded with a line of that value. Set RobeChannel to Present, Dropped or IsCopy.";

        var newMap = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { MaxCol = 1, MaxRow = 1 };
        newMap.ScanLines.Add(new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [1, 2, 3, 4, 5, 6] });
        newMap.ScanLines.Add(new ScanLine { RobeChannel = (RobeChannel)robe, UncompressedPixels = [1, 2, 3, 4, 5, 6] });
        FluentActions.Invoking(() => newMap.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        var loaded = TwoLineMap();
        loaded.ScanLines[1].RobeChannel = (RobeChannel)robe;
        FluentActions.Invoking(() => loaded.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        // A map that was loaded with a line of another value of 3 or more
        byte[] otherLine = [.. RobeThreeLineOfWidth2];
        otherLine[3] = robe == 3 ? (byte)200 : (byte)3;
        var other = new DeformerMapResource(TestKey, BuildVersion5Map(20, maxCol: 1, maxRow: 1, otherLine, DroppedLineOfWidth2));
        other.ScanLines[1].RobeChannel = (RobeChannel)robe;
        FluentActions.Invoking(() => other.Data).Should().Throw<InvalidOperationException>().WithMessage(message);
    }

    [Fact]
    public void LineRobeChannel_OfAnEmptyLine_IsNotChecked()
    {
        // An empty line stores no robe byte.
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { MaxCol = 1 };
        map.ScanLines.Add(new ScanLine { IsEmpty = true, RobeChannel = (RobeChannel)7 });

        map.Data.ToArray()[^3..].Should().Equal(EmptyLine);
    }

    // ScanLine.OtherFlag: the rule is the set of the OtherFlag values of the lines of the loaded map.

    [Fact]
    public void KeptOnlyOtherFlag_OfALoadedMap_GivesBackItsBytes_AfterAContentEdit_AndAfterAChangeAwayAndBack()
    {
        var data = BuildVersion5Map(14, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, OtherFlagLine);
        var map = new DeformerMapResource(TestKey, data);

        map.Data.ToArray().Should().Equal(data);

        map.ScanLines[0].UncompressedPixels = [7, 7, 7, 7, 7, 7];
        var edited = (byte[])data.Clone();
        edited.AsSpan(39 + 4, 6).Fill(7);
        map.Data.ToArray().Should().Equal(edited);

        // Away: the line becomes an uncompressed line of the robe channel IsCopy (1 layer), and back.
        map.ScanLines[1].OtherFlag = 0;
        map.ScanLines[1].UncompressedPixels = [1, 2, 3, 4, 5, 6];
        map.Data.ToArray().Should().Equal(BuildVersion5Map(20, maxCol: 1, maxRow: 1,
            [10, 0, 0, (byte)RobeChannel.Dropped, 7, 7, 7, 7, 7, 7], [10, 0, 0, (byte)RobeChannel.IsCopy, 1, 2, 3, 4, 5, 6]));
        map.ScanLines[1].OtherFlag = 3;
        map.Data.ToArray().Should().Equal(edited);

        // The value is in the set of the loaded map, so another line can take it too.
        map.ScanLines[0] = new ScanLine { OtherFlag = 3, RobeChannel = RobeChannel.IsCopy };
        map.Data.ToArray().Should().Equal(BuildVersion5Map(8, maxCol: 1, maxRow: 1, OtherFlagLine, OtherFlagLine));
    }

    [Theory]
    [InlineData((byte)3)]
    [InlineData((byte)4)]
    [InlineData((byte)255)]
    public void KeptOnlyOtherFlag_OfANewMapOrAMapLoadedWithoutThatValue_IsRefused(byte flag)
    {
        string message = $"DMAP scan line 0: OtherFlag is {flag}. The game has no map with such a line, and TS4 MorphMaker makes lines with the flags 0, 1 and 2 only. OtherFlag {flag} is written only for a map that was loaded with a line of that value. Set OtherFlag to 0, and give the line the fields of its kind.";

        // A new map of version 5 (a version that stores the line) and of version 7
        var newMap = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 5, SkintightMinVal = 0, SkintightDelta = 0, MaxCol = 1 };
        newMap.ScanLines.Add(new ScanLine { OtherFlag = flag });
        FluentActions.Invoking(() => newMap.Data).Should().Throw<InvalidOperationException>().WithMessage(message);
        newMap.Version = 7;
        newMap.SkintightMinVal = -0.75f;
        newMap.SkintightDelta = 1.5f;
        FluentActions.Invoking(() => newMap.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        var loaded = TwoLineMap();
        loaded.ScanLines[0] = new ScanLine { OtherFlag = flag };
        FluentActions.Invoking(() => loaded.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        // A map that was loaded with a line of another OtherFlag value
        byte[] otherLine = [4, 0, flag == 3 ? (byte)200 : (byte)3, (byte)RobeChannel.Dropped];
        var other = new DeformerMapResource(TestKey, BuildVersion5Map(14, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, otherLine));
        other.ScanLines[0] = new ScanLine { OtherFlag = flag };
        FluentActions.Invoking(() => other.Data).Should().Throw<InvalidOperationException>().WithMessage(message);
    }

    // ScanLine.IsEmpty below version 7: written only for a map that was loaded below version 7 with an empty line.

    [Fact]
    public void KeptOnlyEmptyLineBelowVersion7_OfALoadedMap_GivesBackItsBytes_AfterAContentEdit_AndAfterAChangeAwayAndBack()
    {
        var data = BuildVersion5Map(13, maxCol: 1, maxRow: 1, DroppedLineOfWidth2, EmptyLine);
        var map = new DeformerMapResource(TestKey, data);

        map.Data.ToArray().Should().Equal(data);

        map.ScanLines[0].UncompressedPixels = [7, 7, 7, 7, 7, 7];
        var edited = (byte[])data.Clone();
        edited.AsSpan(39 + 4, 6).Fill(7);
        map.Data.ToArray().Should().Equal(edited);

        // Away to version 7 (which stores the empty line in every map) and back
        map.Version = 7;
        map.Version = 5;
        map.Data.ToArray().Should().Equal(edited);

        // Away: the line is not empty, and back
        map.ScanLines[1] = new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [1, 2, 3, 4, 5, 6] };
        map.ScanLines[1] = new ScanLine { IsEmpty = true };
        map.Data.ToArray().Should().Equal(edited);

        // The map was loaded with an empty line, so it can hold more of them.
        map.ScanLines[0] = new ScanLine { IsEmpty = true };
        map.Data.ToArray().Should().Equal(BuildVersion5Map(6, maxCol: 1, maxRow: 1, EmptyLine, EmptyLine));
    }

    [Fact]
    public void KeptOnlyEmptyLineBelowVersion7_OfANewMapOrAMapLoadedWithoutOne_IsRefused()
    {
        const string message = "DMAP scan line 1: IsEmpty is true in a map of version 5. The game has empty lines only in maps of version 7 and 9, and TS4 MorphMaker makes them only in maps of version 7. An empty line below version 7 is written only for a map that was loaded below version 7 with an empty line. Set Version to 7 or 9, or set IsEmpty to false and give the line the fields of its kind.";

        var newMap = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = 5, SkintightMinVal = 0, SkintightDelta = 0, MaxCol = 1, MaxRow = 1 };
        newMap.ScanLines.Add(new ScanLine { RobeChannel = RobeChannel.Dropped, UncompressedPixels = [1, 2, 3, 4, 5, 6] });
        newMap.ScanLines.Add(new ScanLine { IsEmpty = true });
        FluentActions.Invoking(() => newMap.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        // A version 5 map with no empty line
        var loaded = TwoLineMap();
        loaded.ScanLines[1] = new ScanLine { IsEmpty = true };
        FluentActions.Invoking(() => loaded.Data).Should().Throw<InvalidOperationException>().WithMessage(message);

        // A version 7 map with an empty line, changed to version 5: the empty line was not loaded below version 7.
        var fromVersion7 = new DeformerMapResource(TestKey, BuildNewVersionMap(7, RobeChannel.Dropped))
        {
            Version = 5,
            Species = Species.Invalid,
            SkintightMinVal = 0,
            SkintightDelta = 0,
        };
        FluentActions.Invoking(() => fromVersion7.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 2: IsEmpty is true in a map of version 5.*Set Version to 7 or 9, or set IsEmpty to false*");

        // A version 8 map with an empty line names 8 too, and below version 7 its empty line is refused.
        var fromVersion8 = new DeformerMapResource(TestKey, Version8WithScanLines)
        {
            Version = 5,
            Species = Species.Invalid,
            SkintightMinVal = 0,
            SkintightDelta = 0,
        };
        FluentActions.Invoking(() => fromVersion8.Data).Should().Throw<InvalidOperationException>()
            .WithMessage("DMAP scan line 2: IsEmpty is true in a map of version 5.*Set Version to 7, 8 or 9, or set IsEmpty to false*");
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(9u)]
    public void EmptyLine_OfANewMapOfVersion7Or9_IsWritten(uint version)
    {
        var map = new DeformerMapResource(TestKey, ReadOnlyMemory<byte>.Empty) { Version = version, MaxCol = 1 };
        map.ScanLines.Add(new ScanLine { IsEmpty = true });

        var reread = new DeformerMapResource(TestKey, map.Data);

        reread.ScanLines.Should().ContainSingle().Which.IsEmpty.Should().BeTrue();
        map.Data.ToArray()[^3..].Should().Equal(EmptyLine);
    }
}
