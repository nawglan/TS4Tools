using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for ClipHeaderResource (CLHD, 0xBC4A5044). There is no legacy wrapper: the fixtures follow the layout found in
/// the game data, which is the CLIP layout (legacy ClipResource.cs lines 170-277) with a reduced S3CLIP codec block
/// (legacy S3CLIP.cs lines 55-142) holding no channels, or only two of the clip's channels.
/// </summary>
public class ClipHeaderResourceTests
{
    private static readonly ResourceKey Key = new(ClipHeaderResource.TypeId, 0, 0x00066750C1BFE21F);

    private const string ClipName = "c2o_test_clip_x";
    private const string SourceName = "c2o_test_clip_x_m22.ma";

    /// <summary>The CLIP part (everything before the codec length), as in a version 14/16/18 game clip.</summary>
    private static void WriteClipPart(BinaryWriter w, uint version, bool withEvent)
    {
        w.Write(version);
        w.Write(0u);            // flags
        w.Write(5.566667f);     // duration
        w.Write(0f); w.Write(0f); w.Write(0f); w.Write(0.99999994f); // initial offset Q
        w.Write(0f); w.Write(0f); w.Write(0f);                       // initial offset T
        w.Write(0x811C9DC5u);   // reference namespace hash (v5+)
        w.Write(0x811C9DC5u);   // surface namespace hash (v10+)
        w.Write(0x811C9DC5u);   // surface joint name hash (v10+)
        w.Write(0x811C9DC5u);   // surface child namespace hash (v11+)
        WriteString32(w, ClipName);
        WriteString32(w, "x"); // rig namespace
        w.Write(1);             // explicit namespaces
        WriteString32(w, "x");
        w.Write(1);             // IK slot assignments
        w.Write((ushort)0); w.Write((ushort)0);
        WriteString32(w, "x");
        WriteString32(w, "b__ROOT__");
        if (withEvent)
        {
            w.Write(1);                       // event count
            w.Write((uint)ClipEventType.Script); w.Write(12u);
            w.Write(1u); w.Write(0u); w.Write(0.5f);
        }
        else
        {
            w.Write(0);
        }

        if (version >= ClipResource.PostEventsValueVersion)
            w.Write(0x0D29F41E52C10D17UL);
    }

    /// <summary>The S3CLIP header (48 bytes) followed by the two names, as in a header with no channels.</summary>
    private static byte[] CodecNoChannels()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int nameLen = ClipName.Length + 1, sourceLen = SourceName.Length + 1;
        w.Write("_pilC3S_"u8.ToArray());
        w.Write(2u);                  // codec version
        w.Write(0u);                  // codec flags
        w.Write(1f / 30f);            // tick length
        w.Write((ushort)168);         // ticks
        w.Write((ushort)0);           // padding
        w.Write(0u);                  // channel count
        w.Write(0u);                  // palette size
        w.Write(48u);                 // channel table offset (empty table)
        w.Write((uint)(48 + nameLen + sourceLen)); // palette offset (= end)
        w.Write(48u);                 // clip name offset
        w.Write((uint)(48 + nameLen)); // source asset name offset
        w.Write(Encoding.ASCII.GetBytes(ClipName)); w.Write((byte)0);
        w.Write(Encoding.ASCII.GetBytes(SourceName)); w.Write((byte)0);
        return ms.ToArray();
    }

    /// <summary>
    /// A codec block with the two channels found in channel-bearing game headers: an orientation channel with no frames
    /// and a translation channel with one frame, both on target 0x2AF0A8AE, plus a two-entry palette.
    /// </summary>
    private static byte[] CodecTwoChannels()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int nameLen = ClipName.Length + 1, sourceLen = SourceName.Length + 1;
        uint names = 48 + 2 * 20;
        uint palette = names + (uint)(nameLen + sourceLen);
        uint frames = palette + 2 * 4;
        w.Write("_pilC3S_"u8.ToArray());
        w.Write(2u); w.Write(0u); w.Write(0.033333335f);
        w.Write((ushort)89); w.Write((ushort)0);
        w.Write(2u);                  // channel count
        w.Write(2u);                  // palette size
        w.Write(48u);                 // channel table offset
        w.Write(palette);             // palette offset
        w.Write(names);               // clip name offset
        w.Write(names + (uint)nameLen);
        // channel 0: orientation, F4QuaternionIdentity, no frames
        w.Write(frames); w.Write(0x2AF0A8AEu); w.Write(0f); w.Write(1f);
        w.Write((ushort)0); w.Write((byte)ClipChannelType.F4QuaternionIdentity); w.Write((byte)ClipSubTargetType.Orientation);
        // channel 1: translation, F3 (16-bit indices), one frame
        w.Write(frames); w.Write(0x2AF0A8AEu); w.Write(0f); w.Write(1f);
        w.Write((ushort)1); w.Write((byte)ClipChannelType.F3); w.Write((byte)ClipSubTargetType.Translation);
        w.Write(Encoding.ASCII.GetBytes(ClipName)); w.Write((byte)0);
        w.Write(Encoding.ASCII.GetBytes(SourceName)); w.Write((byte)0);
        w.Write(0f); w.Write(3f);    // palette
        w.Write((ushort)0); w.Write((ushort)0); // frame: start tick, flags
        w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)1); // three 16-bit palette indices
        return ms.ToArray();
    }

    private static byte[] CreateHeader(uint version, byte[] codec, bool withEvent = true)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        WriteClipPart(w, version, withEvent);
        w.Write(codec.Length);
        w.Write(codec);
        return ms.ToArray();
    }

    private static void WriteString32(BinaryWriter w, string s)
    {
        w.Write(s.Length);
        w.Write(Encoding.ASCII.GetBytes(s));
    }

    [Fact]
    public void Version18_NoChannels_ParsesAndRoundTripsByteIdentical()
    {
        var data = CreateHeader(18, CodecNoChannels());

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeTrue();
        clhd.Version.Should().Be(18u);
        clhd.Duration.Should().Be(5.566667f);
        clhd.ClipName.Should().Be(ClipName);
        clhd.RigNamespace.Should().Be("x");
        clhd.ExplicitNamespaces.Should().Equal("x");
        clhd.SlotAssignments.Assignments.Should().ContainSingle().Which.TargetJointName.Should().Be("b__ROOT__");
        clhd.ClipEvents.Should().ContainSingle().Which.Timecode.Should().Be(0.5f);
        clhd.PostEventsValue.Should().Be(0x0D29F41E52C10D17UL);
        clhd.CodecData.HasStructuredData.Should().BeTrue();
        clhd.CodecData.ChannelCount.Should().Be(0u);
        clhd.CodecData.F1PaletteSize.Should().Be(0u);
        clhd.CodecData.NumTicks.Should().Be(168);
        clhd.CodecData.ClipName.Should().Be(ClipName);
        clhd.CodecData.SourceAssetName.Should().Be(SourceName);
        clhd.HasChannels.Should().BeFalse();
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version18_TwoChannels_ParsesAndRoundTripsByteIdentical()
    {
        var data = CreateHeader(18, CodecTwoChannels());

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeTrue();
        clhd.HasChannels.Should().BeTrue();
        clhd.CodecData.HasStructuredData.Should().BeTrue();
        clhd.CodecData.Channels.Should().HaveCount(2);
        clhd.CodecData.Channels[0].SubTarget.Should().Be(ClipSubTargetType.Orientation);
        clhd.CodecData.Channels[0].Frames.Should().BeEmpty();
        clhd.CodecData.Channels[1].ChannelType.Should().Be(ClipChannelType.F3);
        clhd.CodecData.Channels[1].Target.Should().Be(0x2AF0A8AEu);
        clhd.CodecData.Channels[1].Frames.Should().ContainSingle().Which.Indices.Should().Equal((ushort)0, (ushort)0, (ushort)1);
        clhd.CodecData.F1Palette.Should().Equal(0f, 3f);
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version16_EmptyCodec_ParsesAndRoundTripsByteIdentical()
    {
        // Version-16 headers in the game have no events, no post-events value and a codec length of 0.
        var data = CreateHeader(16, [], withEvent: false);

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeTrue();
        clhd.Version.Should().Be(16u);
        clhd.PostEventsValue.Should().Be(0UL);
        clhd.CodecData.RawData.Length.Should().Be(0);
        clhd.HasChannels.Should().BeFalse();
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version14_ParsesAndRoundTripsByteIdentical()
    {
        var data = CreateHeader(14, CodecNoChannels());

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeTrue();
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Version17_HasPostEventsValue_AndRoundTripsByteIdentical()
    {
        // GP12's version-17 headers (and clips) store the 8-byte post-events value like version 18.
        var data = CreateHeader(17, CodecNoChannels());

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeTrue();
        clhd.PostEventsValue.Should().Be(0x0D29F41E52C10D17UL);
        clhd.CodecData.HasStructuredData.Should().BeTrue();
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(15u)]
    [InlineData(19u)]
    [InlineData(uint.MaxValue)]
    public void UnverifiedVersions_AreRefused(uint version)
    {
        var data = CreateHeader(18, CodecNoChannels());
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new ClipHeaderResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>()
            .Which.MaxSupportedVersion.Should().Be(ClipHeaderResource.MaxSupportedVersion);
    }

    // The write side has the same gate as the read side: a header saved with an unverified version would be refused
    // by this wrapper on the next load.
    [Theory]
    [InlineData(15u)]
    [InlineData(19u)]
    public void UnverifiedVersions_AreNotWritten(uint version)
    {
        var clhd = new ClipHeaderResource(Key, CreateHeader(18, CodecNoChannels()));

        clhd.Version = version;

        ((Func<ReadOnlyMemory<byte>>)(() => clhd.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage($"*{version}*");
    }

    [Fact]
    public void SupportedVersionEdit_IsWrittenAndReparses()
    {
        var clhd = new ClipHeaderResource(Key, CreateHeader(18, CodecNoChannels()));

        clhd.Version = 17;

        var reparsed = new ClipHeaderResource(Key, clhd.Data);
        reparsed.IsValid.Should().BeTrue();
        reparsed.Version.Should().Be(17u);
    }

    // Versions below 17 have no post-events value, so lowering the version would drop a stored value silently.
    [Fact]
    public void LoweringVersionBelowPostEventsValue_IsNotWrittenWhileTheValueIsSet()
    {
        var clhd = new ClipHeaderResource(Key, CreateHeader(18, CodecNoChannels()));

        clhd.Version = 16;

        ((Func<ReadOnlyMemory<byte>>)(() => clhd.Data)).Should().Throw<InvalidOperationException>()
            .WithMessage("*PostEventsValue*");

        clhd.PostEventsValue = 0;
        var reparsed = new ClipHeaderResource(Key, clhd.Data);
        reparsed.IsValid.Should().BeTrue();
        reparsed.Version.Should().Be(16u);
        reparsed.PostEventsValue.Should().Be(0UL);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(35)]
    [InlineData(60)]
    [InlineData(120)]
    public void Truncated_IsKeptAsRawBytes(int cut)
    {
        var full = CreateHeader(18, CodecNoChannels());
        var data = full[..Math.Min(cut, full.Length - 1)];

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeFalse();
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void CodecLengthPastEnd_IsKeptAsRawBytes()
    {
        var codec = CodecNoChannels();
        var data = CreateHeader(18, codec);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(data.Length - codec.Length - 4), codec.Length + 1);

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeFalse();
        clhd.Data.ToArray().Should().Equal(data);
        ((Action)(() => clhd.ClipName = "edited")).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void NegativeCodecLength_IsKeptAsRawBytes(int length)
    {
        var codec = CodecNoChannels();
        var data = CreateHeader(18, codec);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(data.Length - codec.Length - 4), length);

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeFalse();
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void OversizedClipNameLength_IsKeptAsRawBytes()
    {
        var data = CreateHeader(18, CodecNoChannels());
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(56)).Should().Be(ClipName.Length, "fixture: clip name length at 56 in v11+");
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(56), int.MaxValue);

        var clhd = new ClipHeaderResource(Key, data);

        clhd.IsValid.Should().BeFalse();
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void ChannelCountPastEnd_KeepsCodecAsRawBytes()
    {
        var codec = CodecNoChannels();
        BinaryPrimitives.WriteUInt32LittleEndian(codec.AsSpan(24), 0x10000000); // channel count
        var data = CreateHeader(18, codec);

        var clhd = new ClipHeaderResource(Key, data);

        clhd.CodecData.HasStructuredData.Should().BeFalse("the channel table cannot fit in the codec block");
        clhd.CodecData.Channels.Should().BeEmpty();
        clhd.HasChannels.Should().BeTrue("an unparsed codec block reports the header's channel count");
        clhd.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Edit_RoundTripsThroughReparse()
    {
        var clhd = new ClipHeaderResource(Key, CreateHeader(18, CodecNoChannels()));

        clhd.ClipName = "renamed";
        clhd.AddExplicitNamespace("ns");

        var reparsed = new ClipHeaderResource(Key, clhd.Data);
        reparsed.IsValid.Should().BeTrue();
        reparsed.ClipName.Should().Be("renamed");
        reparsed.ExplicitNamespaces.Should().Equal("x", "ns");
        reparsed.CodecData.SourceAssetName.Should().Be(SourceName);
    }

    [Fact]
    public void Factory_CreatesClipHeaderResource()
    {
        var factory = new ClipHeaderResourceFactory();
        var data = CreateHeader(18, CodecNoChannels());

        using var created = factory.Create(Key, data);
        created.Should().BeOfType<ClipHeaderResource>();
        created.Data.ToArray().Should().Equal(data);

        using var empty = factory.CreateEmpty(Key);
        var header = empty.Should().BeOfType<ClipHeaderResource>().Subject;
        new ClipHeaderResource(Key, header.Data).IsValid.Should().BeTrue("a new header serializes to a parseable header");
    }

    [Fact]
    public void Registry_MapsClhdTypeToFactory()
    {
        var registry = new ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(ClipHeaderResourceFactory).Assembly);

        ClipHeaderResource.TypeId.Should().Be(0xBC4A5044u);
        registry.GetFactory(ClipHeaderResource.TypeId).Should().BeOfType<ClipHeaderResourceFactory>();
        registry.GetFactory(ClipResource.TypeId).Should().BeOfType<ClipResourceFactory>();
    }
}
