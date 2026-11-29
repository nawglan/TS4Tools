using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="TrackMaskResource"/>, the standalone TkMk layout used by the game (no legacy equivalent;
/// the RCOL block form is covered by <see cref="TrackMaskBlockTests"/>).
/// Layout: magic, version, rig key (T,G,I), track count, mask count, Unknown1, Unknown2 (float), Unknown1 x tracks floats.
/// </summary>
public class TrackMaskResourceTests
{
    private static readonly ResourceKey TestKey = new(0x033260E3, 0, 0x7E2571A0705170EB);

    private static byte[] Create(
        uint version = 2, uint tracks = 3, uint maskCount = 1, uint rows = 1, float f1 = 1f,
        float[]? values = null, byte[]? trailing = null, uint magic = TrackMaskResource.Magic)
    {
        values ??= new float[tracks * rows];
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(magic);
        w.Write(version);
        w.Write(0x8EAF13DEu);
        w.Write(0u);
        w.Write(0x482B67804BD04EB9UL);
        w.Write(tracks);
        w.Write(maskCount);
        w.Write(rows);
        w.Write(f1);
        foreach (float v in values)
            w.Write(v);
        if (trailing is not null)
            w.Write(trailing);
        return ms.ToArray();
    }

    [Fact]
    public void Parse_SingleRow_ReadsFields()
    {
        var res = new TrackMaskResource(TestKey, Create(tracks: 3, maskCount: 1, rows: 1, f1: 0.5f, values: [0f, 1f, 0.25f]));

        res.Version.Should().Be(2u);
        res.RigKey.Should().Be(new ResourceKey(0x8EAF13DE, 0, 0x482B67804BD04EB9));
        res.TrackCount.Should().Be(3u);
        res.MaskCount.Should().Be(1u);
        res.Unknown1.Should().Be(1u);
        res.Unknown2.Should().Be(0.5f);
        res.MaskValues.Should().Equal(0f, 1f, 0.25f);
    }

    [Fact]
    public void Parse_MaskCountDiffersFromRows_UsesRowsForValueCount()
    {
        // Seen in the game: 3 masks, U1 = 2, 2 x tracks values.
        var data = Create(tracks: 2, maskCount: 3, rows: 2, values: [1f, 2f, 3f, 4f]);

        var res = new TrackMaskResource(TestKey, data);

        res.MaskCount.Should().Be(3u);
        res.MaskValues.Should().Equal(1f, 2f, 3f, 4f);
        res.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(0u, 0u, 0u)]
    [InlineData(5u, 1u, 1u)]
    [InlineData(7u, 2u, 2u)]
    [InlineData(4u, 3u, 2u)]
    public void RoundTrip_IsByteIdentical(uint tracks, uint maskCount, uint rows)
    {
        var values = Enumerable.Range(0, (int)(tracks * rows)).Select(i => i / 8f).ToArray();
        var data = Create(tracks: tracks, maskCount: maskCount, rows: rows, f1: float.NaN, values: values);

        new TrackMaskResource(TestKey, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_ThenReparse_KeepsValues()
    {
        var res = new TrackMaskResource(TestKey, Create(tracks: 2, rows: 1, values: [0f, 1f]));

        res.RigKey = new ResourceKey(0x8EAF13DE, 0, 99);
        res.SetMaskValues([0.5f, 0.75f]);

        res.IsDirty.Should().BeTrue();
        var again = new TrackMaskResource(TestKey, res.Data);
        again.RigKey.Instance.Should().Be(99UL);
        again.MaskValues.Should().Equal(0.5f, 0.75f);
    }

    [Fact]
    public void Serialize_ValueCountMismatch_Throws()
    {
        var res = new TrackMaskResource(TestKey, Create(tracks: 2, rows: 1, values: [0f, 1f]));
        res.SetMaskValues([1f]);

        var action = () => res.Data;

        action.Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(3u)]
    public void Parse_UnknownVersion_IsRefused(uint version)
    {
        var action = () => new TrackMaskResource(TestKey, Create(version: version));

        action.Should().Throw<UnsupportedResourceVersionException>().Which.Version.Should().Be(version);
    }

    [Fact]
    public void Parse_BadMagic_Throws()
    {
        var action = () => new TrackMaskResource(TestKey, Create(magic: 0x12345678));

        action.Should().Throw<InvalidDataException>().WithMessage("*magic*");
    }

    [Fact]
    public void Parse_TrailingData_Throws()
    {
        var action = () => new TrackMaskResource(TestKey, Create(trailing: [1]));

        action.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Parse_Truncated_Throws()
    {
        var data = Create(tracks: 4, rows: 1);

        var action = () => new TrackMaskResource(TestKey, data.AsMemory(0, data.Length - 4));

        action.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Parse_HugeCounts_ThrowsWithoutAllocating()
    {
        var data = Create(tracks: 0xFFFFFFFF, rows: 0xFFFFFFFF, values: []);

        var action = () => new TrackMaskResource(TestKey, data);

        action.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Parse_TooShort_Throws()
    {
        var action = () => new TrackMaskResource(TestKey, new byte[10]);

        action.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Factory_CreatesResource_AndEmptyDefaults()
    {
        var factory = new TrackMaskResourceFactory();

        factory.Create(TestKey, Create()).Should().BeOfType<TrackMaskResource>();
        var empty = (TrackMaskResource)factory.CreateEmpty(TestKey);
        empty.Version.Should().Be(2u);
        empty.MaskValues.Should().BeEmpty();
        empty.Data.ToArray().Should().HaveCount(40).And.StartWith(BitConverter.GetBytes(TrackMaskResource.Magic));
    }

    [Fact]
    public void Registry_MapsTkMkToTrackMaskResourceFactory_NotRcol()
    {
        var registry = new ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(TrackMaskResourceFactory).Assembly);

        registry.GetFactory(0x033260E3).Should().BeOfType<TrackMaskResourceFactory>();
    }


    [Fact]
    public void Factory_DataWithoutStandaloneMagic_FallsBackToRcol()
    {
        // Legacy registers this type as an RCOL (TrackMask.cs lines 160-166); data in that form still opens.
        // RCOL header with no chunks: version 3, then four zero counts.
        byte[] rcolBytes = [3, 0, 0, 0, .. new byte[16]];
        var factory = new TrackMaskResourceFactory();

        factory.Create(TestKey, rcolBytes).Should().BeOfType<RcolResource>();
        factory.Create(TestKey, Create()).Should().BeOfType<TrackMaskResource>();
        factory.Create(TestKey, ReadOnlyMemory<byte>.Empty).Should().BeOfType<TrackMaskResource>();
    }
}
