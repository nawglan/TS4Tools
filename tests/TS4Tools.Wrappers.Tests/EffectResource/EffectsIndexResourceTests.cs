using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.EffectResource;

/// <summary>
/// Tests for <see cref="EffectsIndexResource"/> (0x1B19204A, .swh2; Sims4Studio VisualEffectsInstanceMapResource).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper and Extensions.txt does not list the type.
/// - The layout comes from a survey of the one game resource, 1B19204A:0051185B:5A1E6D0162252B3E in
///   Data/Client/ClientDeltaBuild0.package (535,532 bytes): uint16 version 2, uint32 file count 12,213, uint32 item
///   count 33,469, the {uint64, uint64} items, and 18 bytes (uint16 + 4 x uint32), all big-endian.
/// - The member names come from a Sims4Studio export of the same resource: Version, Items, EffectHash, EffectResource,
///   and S1, U1 to U4 for the 18 bytes at the end (here Unknown1 to Unknown5).
/// - <see cref="RealSliceHex"/> is the real header and the real first three items followed by the real last 18 bytes,
///   with the item count set to 3. The export lists the same three items first: EffectHash 0xFA7871CC0DFF2257 with
///   EffectResource 0xE6DE17191E8CDDA5, and 0x651B9FA47EF944B7 and 0x5FBB73B5AB78829D, which map to themselves. Its
///   S1, U1, U2, U3 and U4 are 0, 0x0, 0x1, 0x0 and 0xFFFF.
/// </summary>
public class EffectsIndexResourceTests
{
    private static readonly ResourceKey Key = new(EffectsIndexResource.TypeId, 0x0051185B, 0x5A1E6D0162252B3E);

    private const string RealSliceHex =
        "000200002fb500000003" +
        "fa7871cc0dff2257e6de17191e8cdda5" +
        "651b9fa47ef944b7651b9fa47ef944b7" +
        "5fbb73b5ab78829d5fbb73b5ab78829d" +
        "00000000000000000001000000000000ffff";

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex);

    [Fact]
    public void RealSlice_MatchesTheSims4StudioExport()
    {
        var r = new EffectsIndexResource(Key, Bytes(RealSliceHex));

        r.IsEmpty.Should().BeFalse();
        r.Version.Should().Be(2);
        r.FileCount.Should().Be(12213);
        r.Items.Should().Equal(
            new EffectsIndexItem(0xFA7871CC0DFF2257, 0xE6DE17191E8CDDA5),
            new EffectsIndexItem(0x651B9FA47EF944B7, 0x651B9FA47EF944B7),
            new EffectsIndexItem(0x5FBB73B5AB78829D, 0x5FBB73B5AB78829D));
        r.Unknown1.Should().Be(0);       // S1
        r.Unknown2.Should().Be(0);       // U1
        r.Unknown3.Should().Be(1);       // U2
        r.Unknown4.Should().Be(0);       // U3
        r.Unknown5.Should().Be(0xFFFF);  // U4
    }

    [Fact]
    public void Lookup_GivesTheFileOfAnEffect()
    {
        var r = new EffectsIndexResource(Key, Bytes(RealSliceHex));

        r.TryGetEffectResource(0xFA7871CC0DFF2257, out var file).Should().BeTrue();
        file.Should().Be(0xE6DE17191E8CDDA5);
        r.TryGetEffectResource(0x651B9FA47EF944B7, out file).Should().BeTrue();
        file.Should().Be(0x651B9FA47EF944B7);
        r.TryGetEffectResource(0x1234, out _).Should().BeFalse();
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        var data = Bytes(RealSliceHex);
        new EffectsIndexResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void NoItems_Parses()
    {
        var data = Bytes("0002000000000000000000000000000000000001000000000000ffff");
        var r = new EffectsIndexResource(Key, data);
        r.Items.Should().BeEmpty();
        r.FileCount.Should().Be(0);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Empty_StaysEmpty()
    {
        var r = new EffectsIndexResource(Key, ReadOnlyMemory<byte>.Empty);
        r.IsEmpty.Should().BeTrue();
        r.Data.Length.Should().Be(0);
        r.Items.Should().BeEmpty();
        r.TryGetEffectResource(1, out _).Should().BeFalse();
    }

    [Fact]
    public void Versions_ArePinned()
    {
        EffectsIndexResource.MaxSupportedVersion.Should().Be(2);
        EffectsIndexResource.SupportedVersions.Should().Equal(2u);
    }

    [Fact]
    public void OtherVersion_IsRefused()
    {
        var data = Bytes(RealSliceHex);
        data[1] = 3;
        var act = () => new EffectsIndexResource(Key, data);
        act.Should().Throw<UnsupportedResourceVersionException>().Which.Version.Should().Be(3);
    }

    [Theory]
    [InlineData(-1)]   // one byte short
    [InlineData(1)]    // one byte too many
    [InlineData(-16)]  // one item short
    public void LengthThatDoesNotMatchTheCount_IsRefused(int delta)
    {
        var data = Bytes(RealSliceHex);
        byte[] changed = delta < 0 ? data[..(data.Length + delta)] : [.. data, .. new byte[delta]];
        var act = () => new EffectsIndexResource(Key, changed);
        act.Should().Throw<ResourceFormatException>().WithMessage("*3 items need 76 bytes*");
    }

    [Fact]
    public void HugeCount_IsRefusedWithoutAllocating()
    {
        var data = Bytes(RealSliceHex);
        data[6] = 0xFF;
        data[7] = 0xFF;
        data[8] = 0xFF;
        data[9] = 0xFF;
        var act = () => new EffectsIndexResource(Key, data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*4294967295 items*");
    }

    [Fact]
    public void ShorterThanHeaderAndEnd_IsRefused()
    {
        var act = () => new EffectsIndexResource(Key, Bytes("0002000000000000"));
        act.Should().Throw<ResourceFormatException>().WithMessage("*8 bytes are less than the 28 bytes*");
    }
}
