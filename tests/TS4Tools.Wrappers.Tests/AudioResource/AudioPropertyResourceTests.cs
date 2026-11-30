using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AudioResource;

/// <summary>
/// Tests for <see cref="AudioPropertyResource"/> (0xFD04E3BE, PRPX).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; it only names the type in s4pi Extras/Extensions/Extensions.txt line 271.
/// - Layout verified against all 198,961 game resources with data (versions 1 to 7): uint16 version, uint64 parent,
///   counted sound ids, counted property groups, eight counted header lists, float, float, uint32, counted
///   properties, then 0, 1, 2, 6, 7, 8 or 9 counted lists for versions 1 to 7. See the class remarks.
/// - The first literal is the real resource FD04E3BE:00000000:000214009A648AA4 (version 3, 129 bytes). The other
///   inputs are built from the surveyed layout.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class AudioPropertyResourceTests
{
    private static readonly ResourceKey Key = new(AudioPropertyResource.TypeId, 0, 0x000214009A648AA4);

    /// <summary>FD04E3BE:00000000:000214009A648AA4 in Data/Client/ClientDeltaBuild1.package.</summary>
    private static byte[] RealVersion3() => Convert.FromHexString(
        "030026A9C90AABB3097703000000208551F6C8393CAF228551F6C8393CAFF78651F6C83A3CAF0000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000002000000C871702405000B0000000A2020" +
        "2020202020202020E62874C60200640000000000000000000000");

    [Fact]
    public void Parse_RealVersion3_ReadsAllFields()
    {
        var data = RealVersion3();
        data.Should().HaveCount(129);

        var resource = new AudioPropertyResource(Key, data);

        resource.IsEmpty.Should().BeFalse();
        resource.Version.Should().Be(3);
        resource.ParentInstance.Should().Be(0x7709B3AB0AC9A926);
        resource.SoundInstances.Should().Equal(0xAF3C39C8F6518520, 0xAF3C39C8F6518522, 0xAF3C3AC8F65186F7);
        resource.PropertyGroups.Should().BeEmpty();
        resource.Unknown1.Should().BeEmpty();
        resource.Unknown8.Should().BeEmpty();
        resource.Unknown9.Should().Be(0f);
        resource.Unknown11.Should().Be(0u);
        resource.Properties.Should().HaveCount(2);
        resource.Properties[0].Hash.Should().Be(0x247071C8);
        resource.Properties[0].Type.Should().Be(AudioPropertyType.Text);
        resource.Properties[0].Text.Should().Be("\n          ");
        resource.Properties[1].Hash.Should().Be(0xC67428E6);
        resource.Properties[1].Name.Should().Be("randomize_probability");
        resource.Properties[1].Type.Should().Be(AudioPropertyType.Integer32);
        resource.Properties[1].IntegerValue.Should().Be(100);
        resource.SoundReferences.Should().BeEmpty();
        resource.Unknown12.Should().BeEmpty();
        resource.Seasons.Should().BeEmpty();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version7_AllSectionsAndPropertyTypes()
    {
        var data = Layout.Full(7);

        var r = new AudioPropertyResource(Key, data);

        r.Version.Should().Be(7);
        r.ParentInstance.Should().Be(0x1111222233334444);
        r.SoundInstances.Should().Equal(0xAAAA000000000001, 0xAAAA000000000002);
        r.PropertyGroups.Should().HaveCount(1);
        r.PropertyGroups[0].Select(p => p.Name).Should().Equal("type", "name", null);
        r.PropertyGroups[0][0].Text.Should().Be("AmbienceTimeOfDayGC");
        r.PropertyGroups[0][2].Type.Should().Be(AudioPropertyType.Curve);
        r.PropertyGroups[0][2].Curve.Should().Equal(
            new AudioCurvePoint(0f, -60f, -1e-10f, -60f, 0f),
            new AudioCurvePoint(1f, 0f, 0f, -60f, 60f));
        r.Unknown1.Should().ContainSingle().Which.Values.Should().Equal(-60f, -3f, -60f, -60f, -60f, -60f, -60f, -60f);
        r.Unknown1[0].Hash.Should().Be(0x41FB395Bu);
        r.Unknown2.Should().Equal(new AudioIdFloat(0x3928, 200f));
        r.Unknown3.Should().Equal(new AudioIdFloat(0x3929, 10f));
        r.Unknown4.Should().Equal(new AudioIdFloat(0x392A, 5f));
        r.Unknown5.Should().Equal(new AudioIdFloat(0x392B, -2f));
        r.Unknown6.Should().Equal(new AudioIdFlag(0x392C, 1), new AudioIdFlag(0x392D, 0));
        r.Unknown7.Should().Equal(new AudioHashValue(0xDE6E04F7, 0));
        r.Unknown8.Should().Equal(new AudioHashFloat(0xDE6E04F7, 1.3f));
        r.Unknown9.Should().Be(float.PositiveInfinity);
        r.Unknown10.Should().Be(-3f);
        r.Unknown11.Should().Be(1u);

        r.Properties.Select(p => p.Type).Should().Equal(
            AudioPropertyType.Real, AudioPropertyType.Integer32, AudioPropertyType.Integer64, AudioPropertyType.Flag,
            AudioPropertyType.Text, AudioPropertyType.Curve);
        r.Properties[0].Name.Should().Be("max_distance");
        r.Properties[0].FloatValue.Should().Be(12f);
        r.Properties[0].Value.Should().Be(12f);
        r.Properties[1].Name.Should().Be("polyphony");
        r.Properties[1].Value.Should().Be(2u);
        r.Properties[2].IntegerValue.Should().Be(0x79EF4F8ABAD10C7E);
        r.Properties[2].Value.Should().Be(0x79EF4F8ABAD10C7EUL);
        r.Properties[3].Name.Should().Be("is_3d");
        r.Properties[3].Value.Should().Be((byte)1);
        r.Properties[4].Text.Should().Be("Hip Hop");
        r.Properties[5].Name.Should().Be("distance_attenuation");
        r.Properties[5].Curve.Should().BeEmpty();
        r.Properties[0].Text.Should().BeNull();
        r.Properties[0].Curve.Should().BeEmpty();
        r.Properties[4].IntegerValue.Should().Be(0);

        r.SoundReferences.Should().Equal(new AudioIdValue(0xAAAA000000000001, 1), new AudioIdValue(0xAAAA000000000002, 99));
        r.Unknown12.Should().Equal(new AudioIdValue(0xC558EC22FEB9AC34, 1), new AudioIdValue(0xAF3565A3FB6A42C4, 2));
        r.Seasons.Should().Equal(new AudioIdFlag(FnvHash.Fnv64("spring early"), 1));
        r.Weather.Should().Equal(new AudioIdFlag(FnvHash.Fnv64("sunny"), 1), new AudioIdFlag(FnvHash.Fnv64("cloudy"), 0));
        r.Temperatures.Should().Equal(new AudioIdFlag(FnvHash.Fnv64("cold"), 1));
        r.Unknown13.Should().Equal(new AudioIdFlag(0x91973D075D5AB39F, 1));
        r.Unknown14.Should().Equal(new AudioIdFlag(0x26FDDFC565D7F1D4, 0));
        r.Unknown15.Should().Equal(new AudioIdFlag(0x2BE692E4760C08EA, 1));
        r.Unknown16.Should().Equal(new AudioIdFlag(0x1B518C73349A920D, 1));
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(4, 6)]
    [InlineData(5, 7)]
    [InlineData(6, 8)]
    [InlineData(7, 9)]
    public void Parse_EachVersion_ReadsItsTrailingLists(int version, int trailingLists)
    {
        // Every list after the properties holds one entry, so each one shows whether the version has it.
        var data = Layout.Minimal((ushort)version, trailingLists);

        var r = new AudioPropertyResource(Key, data);

        r.Version.Should().Be((ushort)version);
        IReadOnlyCollection<object>[] lists =
        [
            [.. r.SoundReferences.Cast<object>()], [.. r.Unknown12.Cast<object>()], [.. r.Seasons.Cast<object>()],
            [.. r.Weather.Cast<object>()], [.. r.Temperatures.Cast<object>()], [.. r.Unknown13.Cast<object>()],
            [.. r.Unknown14.Cast<object>()], [.. r.Unknown15.Cast<object>()], [.. r.Unknown16.Cast<object>()],
        ];
        lists.Select(l => l.Count).Should().Equal(Enumerable.Range(0, 9).Select(i => i < trailingLists ? 1 : 0));
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version2WithVersion3Layout_IsRefused()
    {
        // A version 3 body with a version 2 header leaves the second trailing list over.
        var data = Layout.Minimal(3, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(data, 2);

        var act = () => new AudioPropertyResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(0x0300)]
    public void Parse_OtherVersion_IsRefused(int version)
    {
        var data = RealVersion3();
        BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)version);

        var act = () => new AudioPropertyResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Parse_EveryTruncation_IsRefused()
    {
        var data = Layout.Full(7);

        for (int length = 1; length < data.Length; length++)
        {
            var act = () => new AudioPropertyResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"length {length} of {data.Length}");
        }
    }

    [Fact]
    public void Parse_TrailingBytes_IsRefused()
    {
        byte[] data = [.. RealVersion3(), 0];

        var act = () => new AudioPropertyResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(10, 15u)]              // sound instance count: 15 * 8 bytes do not fit
    [InlineData(10, 0x20000001u)]      // count * 8 overflows 32 bits
    [InlineData(38, 0xFFFFFFFFu)]      // property groups
    [InlineData(42, 15u)]              // first header list: 15 * 8 bytes do not fit
    [InlineData(46, 0x15555556u)]      // count * 12 overflows 32 bits
    [InlineData(86, 0xFFFFFFFFu)]      // property count
    [InlineData(86, 13u)]
    [InlineData(96, 30u)]              // text length: 29 bytes remain
    [InlineData(121, 1u)]              // first trailing list
    [InlineData(125, 0xFFFFFFFFu)]     // second trailing list
    public void Parse_CountLargerThanData_IsRefused(int offset, uint count)
    {
        var data = RealVersion3();
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new AudioPropertyResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(0xFFFF)]
    public void Parse_UnknownPropertyType_IsRefused(int type)
    {
        var data = RealVersion3();
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(94), (ushort)type); // type of the first property

        var act = () => new AudioPropertyResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*unknown value type*");
    }

    [Fact]
    public void Property_ToString_ShowsNameTypeAndValue()
    {
        var r = new AudioPropertyResource(Key, Layout.Full(7));

        r.Properties[0].ToString().Should().Be("max_distance (0xF9F0BAC1) Real = 12");
        r.Properties[4].ToString().Should().Be("0x247071C8 Text = \"Hip Hop\"");
        r.PropertyGroups[0][2].ToString().Should().Be("0xDE4BBDE9 Curve = curve [(0, -60), (1, 0)]");
    }

    [Fact]
    public void KnownNames_AreTheFnv32HashesOfTheNames()
    {
        AudioProperty.KnownNames.Should().NotBeEmpty();
        foreach (var (hash, name) in AudioProperty.KnownNames)
            FnvHash.Fnv32(name).Should().Be(hash, name);

        AudioProperty.KnownNames[0xF9F0BAC1].Should().Be("max_distance");
        AudioProperty.KnownNames[0x2DA49EE1].Should().Be("is_3d");
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var r = new AudioPropertyResource(Key, ReadOnlyMemory<byte>.Empty);

        r.IsEmpty.Should().BeTrue();
        r.Version.Should().Be(0);
        r.SoundInstances.Should().BeEmpty();
        r.Properties.Should().BeEmpty();
        r.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        AudioPropertyResource.TypeId.Should().Be(0xFD04E3BE);
        registry.GetWrapperType(AudioPropertyResource.TypeId).Should().Be<AudioPropertyResourceFactory>();

        var data = RealVersion3();
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<AudioPropertyResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new AudioPropertyResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<AudioPropertyResource>().Which.IsEmpty.Should().BeTrue();
    }

    /// <summary>Writes resources in the surveyed layout.</summary>
    private static class Layout
    {
        /// <summary>Every section filled, every property type used, all trailing lists of the version.</summary>
        public static byte[] Full(ushort version)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(version);
            w.Write(0x1111222233334444UL);
            w.Write(2); w.Write(0xAAAA000000000001UL); w.Write(0xAAAA000000000002UL);

            w.Write(1);                                         // property groups
            w.Write(3);
            Text(w, 0xB10F785D, "AmbienceTimeOfDayGC");         // "type"
            Text(w, 0x2F8B3BF4, "AmbienceTimeOfDayGC");         // "name"
            w.Write(0xDE4BBDE9); w.Write((ushort)6); w.Write(2);
            w.Write(0f); w.Write(-60f); w.Write(-1e-10f); w.Write(-60f); w.Write(0f);
            w.Write(1f); w.Write(0f); w.Write(0f); w.Write(-60f); w.Write(60f);

            w.Write(1); w.Write(0x41FB395B); w.Write(8);        // Unknown1
            foreach (float f in (float[])[-60f, -3f, -60f, -60f, -60f, -60f, -60f, -60f])
                w.Write(f);
            float[] headerFloats = [200f, 10f, 5f, -2f];
            for (int i = 0; i < 4; i++)                          // Unknown2..Unknown5
            {
                w.Write(1); w.Write(0x3928UL + (ulong)i); w.Write(headerFloats[i]);
            }
            w.Write(2); w.Write(0x392CUL); w.Write((byte)1); w.Write(0x392DUL); w.Write((byte)0); // Unknown6
            w.Write(1); w.Write(0xDE6E04F7); w.Write(0u);       // Unknown7
            w.Write(1); w.Write(0xDE6E04F7); w.Write(1.3f);     // Unknown8
            w.Write(float.PositiveInfinity); w.Write(-3f); w.Write(1u);

            w.Write(6);                                         // properties, one of each type
            w.Write(0xF9F0BAC1); w.Write((ushort)1); w.Write(12f);
            w.Write(0xBAF7F4F9); w.Write((ushort)2); w.Write(2u);
            w.Write(0x8AABA7DE); w.Write((ushort)3); w.Write(0x79EF4F8ABAD10C7EUL);
            w.Write(0x2DA49EE1); w.Write((ushort)4); w.Write((byte)1);
            Text(w, 0x247071C8, "Hip Hop");
            w.Write(0xEF3E184D); w.Write((ushort)6); w.Write(0);

            if (version >= 2) { w.Write(2); w.Write(0xAAAA000000000001UL); w.Write(1u); w.Write(0xAAAA000000000002UL); w.Write(99u); }
            if (version >= 3) { w.Write(2); w.Write(0xC558EC22FEB9AC34UL); w.Write(1u); w.Write(0xAF3565A3FB6A42C4UL); w.Write(2u); }
            if (version >= 4)
            {
                Flags(w, (FnvHash.Fnv64("spring early"), 1));
                Flags(w, (FnvHash.Fnv64("sunny"), 1), (FnvHash.Fnv64("cloudy"), 0));
                Flags(w, (FnvHash.Fnv64("cold"), 1));
                Flags(w, (0x91973D075D5AB39F, 1));
            }
            if (version >= 5) Flags(w, (0x26FDDFC565D7F1D4, 0));
            if (version >= 6) Flags(w, (0x2BE692E4760C08EA, 1));
            if (version >= 7) Flags(w, (0x1B518C73349A920D, 1));
            w.Flush();
            return stream.ToArray();
        }

        /// <summary>Empty header lists, no properties, and <paramref name="trailingLists"/> lists of one entry.</summary>
        public static byte[] Minimal(ushort version, int trailingLists)
        {
            using var stream = new MemoryStream();
            using var w = new BinaryWriter(stream);
            w.Write(version);
            w.Write(0UL);
            for (int i = 0; i < 10; i++)
                w.Write(0);                                     // sounds, groups, 8 header lists
            w.Write(0f); w.Write(0f); w.Write(0u);
            w.Write(0);                                         // properties
            for (int i = 0; i < trailingLists; i++)
            {
                w.Write(1); w.Write(0x100UL + (ulong)i);
                if (i < 2) w.Write(1u); else w.Write((byte)1);
            }
            w.Flush();
            return stream.ToArray();
        }

        private static void Text(BinaryWriter w, uint hash, string text)
        {
            w.Write(hash); w.Write((ushort)5); w.Write(text.Length); w.Write(Encoding.ASCII.GetBytes(text));
        }

        private static void Flags(BinaryWriter w, params (ulong Id, byte Flag)[] entries)
        {
            w.Write(entries.Length);
            foreach (var (id, flag) in entries) { w.Write(id); w.Write(flag); }
        }
    }
}
