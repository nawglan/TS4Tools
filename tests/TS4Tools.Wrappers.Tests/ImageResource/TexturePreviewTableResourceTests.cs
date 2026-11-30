using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="TexturePreviewTableResource"/> (0xC71CA490).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; it only names the type in s4pi Extras/Extensions/Extensions.txt line 217 (UNKN .bnry).
/// - The layout comes from a survey of all 167 game resources of the type (300,501 records, 0 exceptions): uint32
///   version 1, uint32 count, 24-byte records (instance, blob offset from byte 8, width, height, mip count, format, mip
///   index, level count, reserved), then the blob area. The preview size comes from width, height and format: halve
///   both sides until the larger is 16 or less, then 8 bytes per 4x4 block for BC1, 16 for BC2/BC3, 4 bytes per pixel
///   for A8R8G8B8, and 0 for format 159. Format codes follow DDS.cs lines 30-35 (DST1/DST3/DST5).
/// - The hex literals are real resources (key C71CA490:00000000:905BE3F9F06EDEAD): the 8-byte table of
///   SP72/ClientFullBuild0.package (count 0) and the 872-byte table of SP34/ClientFullBuild0.package (20 BC3 records, 2
///   blobs). The other inputs are built from the layout.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class TexturePreviewTableResourceTests
{
    private static readonly ResourceKey Key = new(TexturePreviewTableResource.TypeId, 0, 0x905BE3F9F06EDEAD);

    private static byte[] RealEmpty() => Convert.FromHexString("0100000000000000");

    private static byte[] RealSp34() => Convert.FromHexString(
        "010000001400000022c45abc05e61a60e0010000000400040b0a06010000000058c4ffaf39f6de1ae0020000000200010a0a05010000000063efbe9159da6092e0010000000400040b0a0601000000006a94eeee8156eb83e0010000000400040b0a0601000000001f95e7a240c280fbe001000000040004" +
        "0b0a060100000000e20d2a2cfb4adea6e0010000000400040b0a06010000000009d909de70b42671e0010000000400040b0a06010000000040cd901949ea3c73e0010000000400040b0a060100000000e8b87e4da6f777f9e0010000000400040b0a060100000000eb2036ce592db0b6e001000000040004" +
        "0b0a0601000000000fe88c99ecca3800e0010000000400040b0a06010000000041af94ffd118b203e0010000000400040b0a06010000000053826e4620d7182de0010000000400040b0a060100000000028579d143d016d7e0010000000400040b0a060100000000de3b61cf168891e8e002000000040002" +
        "0b0a0601000000000a026cd0686afc01e0010000000400040b0a0601000000007a77da5c4826308ce0010000000400040b0a0601000000001ba2cc4595e40ac5e0010000000400040b0a060100000000b18448c8cf3127d1e0020000000400020b0a06010000000021ad2cf37e63fcc9e001000000040004" +
        "0b0a060100000000676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff" +
        "676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000" +
        "d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff" +
        "676c000000000000d8c74c62ffffffff676c000000000000d8c74c62ffffffff");

    private const byte Bc1 = 2, Bc2 = 6, Bc3 = 10, Argb = 62, None = 159;

    /// <summary>A record as the layout stores it; <see cref="Off"/> counts from byte 8 (the start of the records).</summary>
    private readonly record struct Rec(
        ulong Inst, uint Off, ushort W, ushort H, byte Mips, byte Fmt, byte MipIdx = 0, byte Levels = 1, uint Reserved = 0);

    /// <summary>The offset (from byte 8) where the blob area starts for <paramref name="count"/> records.</summary>
    private static uint Area(int count) => (uint)(24 * count);

    private static byte[] Table(byte[] blobArea, params Rec[] recs) => Build(1, (uint)recs.Length, recs, blobArea);

    private static byte[] Build(uint version, uint count, Rec[] recs, byte[] blobArea)
    {
        var b = new List<byte>();
        AddU32(b, version);
        AddU32(b, count);
        foreach (var r in recs)
        {
            b.AddRange(BitConverter.GetBytes(r.Inst));
            AddU32(b, r.Off);
            b.AddRange(BitConverter.GetBytes(r.W));
            b.AddRange(BitConverter.GetBytes(r.H));
            b.Add(r.Mips);
            b.Add(r.Fmt);
            b.Add(r.MipIdx);
            b.Add(r.Levels);
            AddU32(b, r.Reserved);
        }
        b.AddRange(blobArea);
        return [.. b];
    }

    private static void AddU32(List<byte> b, uint v) => b.AddRange(BitConverter.GetBytes(v));

    private static byte[] Blob(int length, byte start = 1) =>
        Enumerable.Range(0, length).Select(i => (byte)(start + i)).ToArray();

    // ---------------------------------------------------------------- real data

    [Fact]
    public void RealEmptyTable_HasNoRecords()
    {
        var data = RealEmpty();

        var r = new TexturePreviewTableResource(Key, data);

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(1u);
        r.Previews.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealSp34_Parses20Bc3RecordsSharingTwoBlobs()
    {
        var data = RealSp34();
        data.Should().HaveCount(872);

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews.Should().HaveCount(20);
        r.Previews.Should().OnlyContain(p => p.Format == TexturePreviewFormat.Bc3 && p.LevelCount == 1 && p.Reserved == 0);

        var first = r.Previews[0];
        first.Instance.Should().Be(0x601AE605BC5AC422);
        first.TextureKey.Should().Be(new ResourceKey(0x00B2D882, 0, 0x601AE605BC5AC422));
        first.BlobOffset.Should().Be(480u);   // 24 * 20: the first blob directly follows the records
        first.Width.Should().Be(1024);
        first.Height.Should().Be(1024);
        first.MipCount.Should().Be(11);
        first.MipIndex.Should().Be(6);
        first.PreviewWidth.Should().Be(16);
        first.PreviewHeight.Should().Be(16);
        first.Preview.Length.Should().Be(256);

        var second = r.Previews[1];
        second.Width.Should().Be(512);
        second.Height.Should().Be(256);
        second.MipCount.Should().Be(10);
        second.MipIndex.Should().Be(5);
        second.BlobOffset.Should().Be(736u);
        second.PreviewWidth.Should().Be(16);
        second.PreviewHeight.Should().Be(8);
        second.Preview.Length.Should().Be(128);

        // 17 records share the 16x16 blob and 3 (512x256, 1024x512, 1024x512) share the 16x8 blob.
        r.Previews.Count(p => p.BlobOffset == 480).Should().Be(17);
        r.Previews.Count(p => p.BlobOffset == 736).Should().Be(3);
        r.Previews.Single(p => p.Instance == 0xE8918816CF613BDE).Should().Match<TexturePreview>(
            p => p.Width == 1024 && p.Height == 512 && p.BlobOffset == 736 && p.Preview.Length == 128);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RealSp34_PreviewsAreSlicesOfTheOriginalBytes()
    {
        var r = new TexturePreviewTableResource(Key, RealSp34());

        foreach (var p in r.Previews)
        {
            r.Data.Span.Overlaps(p.Preview.Span, out int offset).Should().BeTrue();
            offset.Should().Be(8 + (int)p.BlobOffset);
        }
        r.Previews[0].Preview.ToArray().Should().Equal(r.Data.Span.Slice(488, 256).ToArray());
    }

    // ---------------------------------------------------------------- formats and sizes

    [Theory]
    [InlineData(Bc1, 64, 64, 16, 16, 128)]
    [InlineData(Bc1, 1, 1, 1, 1, 8)]
    [InlineData(Bc1, 2048, 1, 16, 1, 32)]
    [InlineData(Bc2, 32, 32, 16, 16, 256)]
    [InlineData(Bc2, 8, 4, 8, 4, 32)]
    [InlineData(Bc3, 16, 16, 16, 16, 256)]
    [InlineData(Bc3, 4096, 16, 16, 1, 64)]
    [InlineData(Bc3, 128, 4096, 1, 16, 64)]
    [InlineData(Argb, 8, 8, 8, 8, 256)]
    [InlineData(Argb, 1024, 1024, 16, 16, 1024)]
    [InlineData(Argb, 2, 16, 2, 16, 128)]
    [InlineData(Argb, 65535, 65535, 15, 15, 900)]
    public void Format_PreviewSizeFollowsTheHalvingRule(byte format, int width, int height, int pw, int ph, int size)
    {
        var data = Table(Blob(size), new Rec(0x11, Area(1), (ushort)width, (ushort)height, 5, format, 3));

        var r = new TexturePreviewTableResource(Key, data);

        var p = r.Previews.Should().ContainSingle().Subject;
        p.Format.Should().Be((TexturePreviewFormat)format);
        p.PreviewWidth.Should().Be(pw);
        p.PreviewHeight.Should().Be(ph);
        p.Preview.Length.Should().Be(size);
        p.Preview.ToArray().Should().Equal(Blob(size));
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(7)]
    public void Format_MipIndexDoesNotChangeThePreviewSize(byte mipIndex)
    {
        // 2048x256 (8:1): the game's mip index is often one lower than the stored level; the size uses width and height.
        // The stored level is 16x2: 4x1 blocks of 8 bytes.
        var data = Table(Blob(32), new Rec(0x11, Area(1), 2048, 256, 12, Bc1, mipIndex));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews[0].MipIndex.Should().Be(mipIndex);
        r.Previews[0].Preview.Length.Should().Be(32);
    }

    [Fact]
    public void FormatNone_HasAnEmptyPreviewAndSharesTheNextOffset()
    {
        // As in game data: a format 159 record has all size fields 0 and the offset of the next real blob.
        var data = Table(Blob(8),
            new Rec(0x159, Area(2), 0, 0, 0, None, 0, 0),
            new Rec(0x22, Area(2), 4, 4, 3, Bc1));

        var r = new TexturePreviewTableResource(Key, data);

        var none = r.Previews[0];
        none.Format.Should().Be(TexturePreviewFormat.None);
        none.Preview.IsEmpty.Should().BeTrue();
        none.PreviewWidth.Should().Be(0);
        none.PreviewHeight.Should().Be(0);
        none.LevelCount.Should().Be(0);
        r.Previews[1].Preview.Length.Should().Be(8);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void FormatNone_AtTheEndOfTheData_IsAccepted()
    {
        var data = Table(Blob(8),
            new Rec(0x22, Area(2), 4, 4, 3, Bc1),
            new Rec(0x159, Area(2) + 8, 0, 0, 0, None, 0, 0));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews[1].Preview.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)1)]
    [InlineData((byte)3)]
    [InlineData((byte)61)]
    [InlineData((byte)255)]
    public void UnknownFormat_IsRefused(byte format)
    {
        var data = Table(Blob(256), new Rec(0x11, Area(1), 16, 16, 5, format));

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*unknown format {format}*");
    }

    // ---------------------------------------------------------------- blob area

    [Fact]
    public void SharedBlob_GivesTheSameSliceToEveryRecord()
    {
        var data = Table(Blob(128),
            new Rec(0x1, Area(3), 64, 64, 7, Bc1),
            new Rec(0x2, Area(3), 32, 32, 6, Bc1),
            new Rec(0x3, Area(3), 16, 16, 5, Bc1));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews.Should().HaveCount(3);
        r.Previews.Should().OnlyContain(p => p.Preview.Length == 128);
        r.Previews[1].Preview.Span.Overlaps(r.Previews[0].Preview.Span, out int offset).Should().BeTrue();
        offset.Should().Be(0);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void RecordsAndBlobs_NeedNotBeInTheSameOrder()
    {
        var data = Table([.. Blob(8, 0x10), .. Blob(16, 0x40)],
            new Rec(0x2, Area(2) + 8, 4, 4, 3, Bc3),
            new Rec(0x1, Area(2), 4, 4, 3, Bc1));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews[0].Preview.ToArray().Should().Equal(Blob(16, 0x40));
        r.Previews[1].Preview.ToArray().Should().Equal(Blob(8, 0x10));
    }

    [Fact]
    public void OverlappingBlob_OfAStaleRecord_IsAccepted()
    {
        // GP12 has one record (256x256 BC1, 128 bytes) at the offset of a 64-byte blob (512x1024 BC1), so it runs 64
        // bytes into the next blob. Only each blob's bounds are checked.
        var data = Table(Blob(128),
            new Rec(0xA, Area(3), 512, 1024, 11, Bc1),
            new Rec(0xB, Area(3) + 64, 16, 8, 5, Bc1),
            new Rec(0xC, Area(3), 256, 256, 9, Bc1));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews[0].Preview.Length.Should().Be(64);
        r.Previews[1].Preview.Length.Should().Be(64);
        r.Previews[2].Preview.Length.Should().Be(128);
        r.Previews[2].Preview.ToArray().Should().Equal(Blob(128));
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void UnreferencedBytesInTheBlobArea_AreKept()
    {
        // The game's blobs fill the area exactly, but the wrapper does not require it (see the class remarks).
        var data = Table(Blob(40), new Rec(0x1, Area(1) + 32, 4, 4, 3, Bc1));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews[0].Preview.ToArray().Should().Equal(Blob(40)[32..]);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void BlobPastTheEnd_IsRefused()
    {
        var data = Table(Blob(127), new Rec(0x1, Area(1), 64, 64, 7, Bc1));

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*128-byte preview*outside the blob area*");
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(23u)]
    public void BlobInsideTheRecordTable_IsRefused(uint offset)
    {
        var data = Table(Blob(64), new Rec(0x1, offset, 4, 4, 3, Bc1));

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*outside the blob area*");
    }

    [Theory]
    [InlineData(uint.MaxValue)]
    [InlineData(uint.MaxValue - 7)]
    [InlineData(0x8000_0000u)]
    public void HugeBlobOffset_IsRefusedWithoutOverflow(uint offset)
    {
        var data = Table(Blob(8), new Rec(0x1, offset, 4, 4, 3, Bc1));

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*outside the blob area*");
    }

    [Fact]
    public void FormatNonePastTheEnd_IsRefused()
    {
        var data = Table(Blob(8), new Rec(0x159, Area(1) + 9, 0, 0, 0, None, 0, 0));

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*outside the blob area*");
    }

    // ---------------------------------------------------------------- other fields

    [Fact]
    public void ReservedField_IsKeptAndNotChecked()
    {
        var data = Table(Blob(8), new Rec(0x1, Area(1), 4, 4, 3, Bc1, Reserved: 0xDEADBEEF));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews[0].Reserved.Should().Be(0xDEADBEEF);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void ToString_ShowsTheInstanceAndSizes()
    {
        var r = new TexturePreviewTableResource(Key, RealSp34());

        r.Previews[1].ToString().Should().Be(
            "0x1ADEF639AFFFC458 512x256 mips 10 Bc3 mip 5 levels 1 offset 0x2E0 preview 16x8 (128 bytes)");
    }

    // ---------------------------------------------------------------- header and empty data

    [Fact]
    public void Empty_StaysEmpty()
    {
        var r = new TexturePreviewTableResource(Key, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Version.Should().Be(0u);
        r.Previews.Should().BeEmpty();
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void SupportedVersions_AreOneOnly()
    {
        TexturePreviewTableResource.SupportedVersions.Should().Equal(1u);
        TexturePreviewTableResource.MaxSupportedVersion.Should().Be(1u);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(0xFFFFFFFFu)]
    public void OtherVersion_IsRefused(uint version)
    {
        var data = Build(version, 0, [], []);

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    public void TruncatedHeader_IsRefused(int length)
    {
        var data = RealEmpty()[..length];

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*header bytes*");
    }

    [Theory]
    [InlineData(1u, 23)]
    [InlineData(2u, 47)]
    [InlineData(0x8000_0000u, 48)]
    [InlineData(uint.MaxValue, 48)]
    public void CountThatDoesNotFitTheData_IsRefused(uint count, int recordBytes)
    {
        var data = Build(1, count, [], new byte[recordBytes]);

        var act = () => new TexturePreviewTableResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*{count} records are declared*");
    }

    [Fact]
    public void RecordTableEndingExactlyAtTheEnd_HasAnEmptyBlobArea()
    {
        // Two format 159 records and no blobs: the offsets point at the (empty) blob area.
        var data = Table([],
            new Rec(0x1, Area(2), 0, 0, 0, None, 0, 0),
            new Rec(0x2, Area(2), 0, 0, 0, None, 0, 0));

        var r = new TexturePreviewTableResource(Key, data);

        r.Previews.Should().HaveCount(2).And.OnlyContain(p => p.Preview.IsEmpty);
        r.Data.ToArray().Should().Equal(data);
    }
}
