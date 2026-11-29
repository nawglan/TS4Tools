using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.MediaResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.MediaResource;

/// <summary>
/// Tests for <see cref="CursorResource"/> (<c>_CUR</c> 0x26978421).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 76 (0x26978421 _CUR .cur).
/// - Layout verified against game data (68 resources): 65 Windows cursor files (ICONDIR type 2, one 32x32 image whose
///   data ends at the end of the file), 2 icon files (type 1) and 1 RIFF 'ACON' animated cursor.
/// - ICONDIR: uint16 reserved 0, uint16 type, uint16 count, 16-byte entries (width, height, colorCount, reserved,
///   hotspotX/planes, hotspotY/bitCount, size, offset). ACON: RIFF chunks padded to an even length.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class CursorResourceTests
{
    private static readonly ResourceKey Key = new(CursorResource.TypeId, 0, 0x1);

    /// <summary>One 32x32 cursor image with hotspot (4, 2), 4 image bytes at offset 22.</summary>
    private static byte[] Cursor() =>
    [
        0x00, 0x00, 0x02, 0x00, 0x01, 0x00,                                     // reserved, type 2, count 1
        0x20, 0x20, 0x00, 0x00, 0x04, 0x00, 0x02, 0x00, 0x04, 0x00, 0x00, 0x00, 0x16, 0x00, 0x00, 0x00, // entry
        0xDE, 0xAD, 0xBE, 0xEF,                                                 // image data
    ];

    /// <summary>RIFF ACON with an odd-sized 'anih' chunk (3 bytes + pad) and a 'LIST fram' chunk.</summary>
    private static byte[] Animated() =>
    [
        0x52, 0x49, 0x46, 0x46, 0x1C, 0x00, 0x00, 0x00, 0x41, 0x43, 0x4F, 0x4E,           // RIFF, 28, ACON
        0x61, 0x6E, 0x69, 0x68, 0x03, 0x00, 0x00, 0x00, 0x01, 0x02, 0x03, 0x00,           // anih, 3, data, pad
        0x4C, 0x49, 0x53, 0x54, 0x04, 0x00, 0x00, 0x00, 0x66, 0x72, 0x61, 0x6D,           // LIST, 4, fram
    ];

    [Fact]
    public void Parse_Cursor_ReadsEntry()
    {
        var data = Cursor();

        var cursor = new CursorResource(Key, data);

        cursor.Format.Should().Be(CursorFormat.Cursor);
        cursor.IsEmpty.Should().BeFalse();
        cursor.Length.Should().Be(26);
        cursor.RiffChunks.Should().BeEmpty();
        cursor.Images.Should().Equal(new CursorImage(32, 32, 0, 4, 2, 4, 22));
        cursor.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Icon_IsRecognised()
    {
        var data = Cursor();
        data[2] = 1;
        data[6] = 0; // width 0 means 256
        data[7] = 0;

        var icon = new CursorResource(Key, data);

        icon.Format.Should().Be(CursorFormat.Icon);
        icon.Images[0].Width.Should().Be(256);
        icon.Images[0].Height.Should().Be(256);
        icon.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Animated_ReadsChunksAndRoundTrips()
    {
        var data = Animated();

        var cursor = new CursorResource(Key, data);

        cursor.Format.Should().Be(CursorFormat.Animated);
        cursor.Images.Should().BeEmpty();
        cursor.RiffChunks.Should().Equal(new MediaBlock("anih", 12, 3), new MediaBlock("LIST", 24, 4));
        cursor.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var cursor = new CursorResource(Key, ReadOnlyMemory<byte>.Empty);

        cursor.IsEmpty.Should().BeTrue();
        cursor.Images.Should().BeEmpty();
        cursor.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(6)]     // header only: count 1 does not fit
    [InlineData(21)]    // entry truncated
    [InlineData(22)]    // image data missing
    [InlineData(25)]    // image data truncated by one byte
    public void Parse_TruncatedCursor_IsRefused(int length)
    {
        var act = () => new CursorResource(Key, Cursor().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(4)]
    [InlineData(11)]    // RIFF header truncated
    [InlineData(12)]    // declared RIFF size does not fit
    [InlineData(35)]    // last chunk truncated
    public void Parse_TruncatedAnimated_IsRefused(int length)
    {
        var act = () => new CursorResource(Key, Animated().AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0, 1)]  // reserved must be 0
    [InlineData(2, 0)]  // type 0
    [InlineData(2, 3)]  // type 3
    [InlineData(2, 0xFF)]
    public void Parse_BadDirectoryHeader_IsRefused(int index, byte value)
    {
        var data = Cursor();
        data[index] = value;

        var act = () => new CursorResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_BadMagic_IsRefused()
    {
        var act = () => new CursorResource(Key, new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00 });

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_RiffWithOtherFormType_IsRefused()
    {
        var data = Animated();
        data[8] = (byte)'W'; // 'WCON'

        var act = () => new CursorResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ZeroImages_IsRefused()
    {
        var data = Cursor();
        data[4] = 0;

        var act = () => new CursorResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData((ushort)2)]
    [InlineData((ushort)0x1000)]
    [InlineData((ushort)0xFFFF)]
    public void Parse_HostileImageCount_IsRefused(ushort count)
    {
        var data = Cursor();
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(4), count);

        var act = () => new CursorResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x04u, 23u)]            // runs one byte past the end
    [InlineData(0x05u, 22u)]            // one byte too long
    [InlineData(0x04u, 0x1000u)]        // offset past the end
    [InlineData(0xFFFFFFFFu, 22u)]      // size wraps
    [InlineData(0x04u, 0xFFFFFFFFu)]    // offset + size wraps in 32 bits
    [InlineData(0xFFFFFFF0u, 0x20u)]    // both near the top
    [InlineData(0x04u, 6u)]             // image inside the directory
    public void Parse_ImageOutsideData_IsRefused(uint size, uint offset)
    {
        var data = Cursor();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(6 + 8), size);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(6 + 12), offset);

        var act = () => new CursorResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0xFFFFFFFFu)]   // chunk size wraps in 32 bits
    [InlineData(0x100u)]        // chunk runs past the end
    [InlineData(5u)]            // LIST chunk one byte longer than what remains
    public void Parse_HostileRiffChunkSize_IsRefused(uint size)
    {
        var data = Animated();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24 + 4), size);

        var act = () => new CursorResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0xFFFFFFFFu)]
    [InlineData(0x1000u)]
    [InlineData(3u)]
    public void Parse_HostileRiffSize_IsRefused(uint size)
    {
        var data = Animated();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), size);

        var act = () => new CursorResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CursorResource.TypeId.Should().Be(0x26978421);
        registry.GetWrapperType(CursorResource.TypeId).Should().Be<CursorResourceFactory>();

        var data = Cursor();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<CursorResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new CursorResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<CursorResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }
}
