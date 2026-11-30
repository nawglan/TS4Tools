using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="CasPresetResource"/> (0xEAA32ADD).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; Extensions.txt line 257 lists the type only as UNKN .bnry.
/// - Layout verified against all 7,115 game resources (versions 7 and 12, 2,720 distinct contents); see the remarks of
///   <see cref="CasPresetResource"/>. The bytes below are synthetic and follow that layout. Their values come from game
///   data, for example EAA32ADD:00000000:00000000000063B4 (a full-face preset with the four floats) and
///   EAA32ADD:00000000:0000000000027B28 (EP04, a version 12 preset with a CAS part reference).
/// - The wrapper keeps the original bytes, so a round trip is byte-identical.
/// </summary>
public class CasPresetResourceTests
{
    private static readonly ResourceKey Key = new(CasPresetResource.TypeId, 0, 0x63B4);

    private const uint EmptyFnv = 0x811C9DC5;

    /// <summary>Builds a preset. Version 7 writes the per-entry regions and 16-bit tag values.</summary>
    private static byte[] Preset(
        uint version,
        int sculpts = 1,
        int modifiers = 2,
        bool floats = false,
        bool partReference = false,
        int tags = 2)
    {
        bool v12 = version == 12;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write(0x3078u);                       // ageGender: teen to elder, male and female
        if (v12)
        {
            w.Write(0x2000u);                   // unknown1
            w.Write(1u);                        // unknown2
        }
        w.Write(12u);                           // region (full face)
        if (v12)
            w.Write(2u);                        // unknown3
        w.Write(0x1Fu);                         // unknown4
        w.Write(30f);                           // unknown5
        w.Write(EmptyFnv);
        w.Write(EmptyFnv);
        w.Write(sculpts);
        for (int i = 0; i < sculpts; i++)
        {
            w.Write(0xEC4311CEAB0EC5BDUL + (ulong)i);
            if (!v12)
                w.Write((uint)i);
        }
        w.Write(modifiers);
        for (int i = 0; i < modifiers; i++)
        {
            w.Write(0x90815B86380C265DUL + (ulong)i);
            w.Write(0.25f * (i + 1));
            if (!v12)
                w.Write(14u + (uint)i);
        }
        w.Write((byte)(floats ? 1 : 0));
        if (floats)
        {
            w.Write(0.41f);
            w.Write(0f);
            w.Write(0f);
            w.Write(0.26f);
        }
        if (v12)
        {
            w.Write((byte)(partReference ? 1 : 0));
            if (partReference)
            {
                w.Write(0x26475UL);
                w.Write(59u);
            }
        }
        w.Write(1f);                            // unknown8
        w.Write(tags);
        for (int i = 0; i < tags; i++)
        {
            w.Write((ushort)0x6D);
            if (v12)
                w.Write(0xBBDu + (uint)i);
            else
                w.Write((ushort)(0xBBD + i));
        }
        return ms.ToArray();
    }

    [Fact]
    public void Parse_Version7_ReadsEveryField()
    {
        var preset = new CasPresetResource(Key, Preset(7, sculpts: 2, floats: true));

        preset.IsEmpty.Should().BeFalse();
        preset.Version.Should().Be(7u);
        preset.AgeGender.Should().Be(AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult |
                                     AgeGenderFlags.Elder | AgeGenderFlags.Male | AgeGenderFlags.Female);
        preset.Unknown1.Should().BeNull();
        preset.Unknown2.Should().BeNull();
        preset.Region.Should().Be(12u);
        preset.Unknown3.Should().BeNull();
        preset.Unknown4.Should().Be(0x1Fu);
        preset.Unknown5.Should().Be(30f);
        preset.Unknown6.Should().Be(EmptyFnv);
        preset.Unknown7.Should().Be(EmptyFnv);
        preset.Sculpts.Should().Equal(
            new CasPresetSculpt(0xEC4311CEAB0EC5BD, 0),
            new CasPresetSculpt(0xEC4311CEAB0EC5BE, 1));
        preset.Modifiers.Should().Equal(
            new CasPresetModifier(0x90815B86380C265D, 0.25f, 14),
            new CasPresetModifier(0x90815B86380C265E, 0.5f, 15));
        preset.UnknownFloats.Should().Equal(0.41f, 0f, 0f, 0.26f);
        preset.PartReference.Should().BeNull();
        preset.Unknown8.Should().Be(1f);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0xBBD), new CaspFlag(0x6D, 0xBBE));
    }

    [Fact]
    public void Parse_Version12_ReadsEveryField()
    {
        var preset = new CasPresetResource(Key, Preset(12, partReference: true));

        preset.Version.Should().Be(12u);
        preset.Unknown1.Should().Be(0x2000u);
        preset.Unknown2.Should().Be(1u);
        preset.Region.Should().Be(12u);
        preset.Unknown3.Should().Be(2u);
        preset.Unknown4.Should().Be(0x1Fu);
        preset.Unknown5.Should().Be(30f);
        preset.Sculpts.Should().Equal(new CasPresetSculpt(0xEC4311CEAB0EC5BD, null));
        preset.Modifiers.Should().Equal(
            new CasPresetModifier(0x90815B86380C265D, 0.25f, null),
            new CasPresetModifier(0x90815B86380C265E, 0.5f, null));
        preset.UnknownFloats.Should().BeNull();
        preset.PartReference.Should().Be(new CasPresetPartReference(0x26475, 59));
        preset.Unknown8.Should().Be(1f);
        preset.Tags.Should().Equal(new CaspFlag(0x6D, 0xBBD), new CaspFlag(0x6D, 0xBBE));
    }

    [Fact]
    public void Parse_Version12_BothOptionalBlocks()
    {
        var preset = new CasPresetResource(Key, Preset(12, floats: true, partReference: true));

        preset.UnknownFloats.Should().Equal(0.41f, 0f, 0f, 0.26f);
        preset.PartReference.Should().Be(new CasPresetPartReference(0x26475, 59));
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(12u)]
    public void Parse_EmptyLists_AreAccepted(uint version)
    {
        var preset = new CasPresetResource(Key, Preset(version, sculpts: 0, modifiers: 0, tags: 0));

        preset.Sculpts.Should().BeEmpty();
        preset.Modifiers.Should().BeEmpty();
        preset.Tags.Should().BeEmpty();
    }

    [Theory]
    [InlineData(7u, false, false)]
    [InlineData(7u, true, false)]
    [InlineData(12u, false, false)]
    [InlineData(12u, true, true)]
    public void RoundTrip_IsByteIdentical(uint version, bool floats, bool partReference)
    {
        var data = Preset(version, floats: floats, partReference: partReference);

        new CasPresetResource(Key, data).Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var preset = new CasPresetResource(Key, ReadOnlyMemory<byte>.Empty);

        preset.IsEmpty.Should().BeTrue();
        preset.Version.Should().Be(0u);
        preset.Sculpts.Should().BeEmpty();
        preset.Modifiers.Should().BeEmpty();
        preset.Tags.Should().BeEmpty();
        preset.Data.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(6u)]
    [InlineData(8u)]
    [InlineData(11u)]
    [InlineData(13u)]
    public void Parse_OtherVersion_IsRefused(uint version)
    {
        var data = Preset(12);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(7u, false)]
    [InlineData(7u, true)]
    [InlineData(12u, false)]
    [InlineData(12u, true)]
    public void Parse_EveryTruncation_IsRefused(uint version, bool optionalBlocks)
    {
        var data = Preset(version, floats: optionalBlocks, partReference: optionalBlocks);

        for (int length = 1; length < data.Length; length++)
        {
            var act = () => new CasPresetResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"a length of {length} of {data.Length} is truncated");
        }
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(12u)]
    public void Parse_TrailingBytes_IsRefused(uint version)
    {
        byte[] data = [.. Preset(version), 0];

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(7u, 2)]
    [InlineData(12u, 2)]
    [InlineData(12u, 0xFF)]
    public void Parse_FloatsFlagNotZeroOrOne_IsRefused(uint version, byte flag)
    {
        var data = Preset(version, sculpts: 0, modifiers: 0, tags: 0);
        // Without lists: flags start after the header and the two empty counts.
        int offset = (version == 12 ? 40 : 28) + 8;
        data[offset].Should().Be(0);
        data[offset] = flag;

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*flag*");
    }

    [Fact]
    public void Parse_PartReferenceFlagNotZeroOrOne_IsRefused()
    {
        var data = Preset(12, sculpts: 0, modifiers: 0, tags: 0);
        data[49].Should().Be(0);
        data[49] = 2;

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*CAS part reference flag*");
    }

    [Theory]
    [InlineData(7u, 28, 1000u)]                 // sculpt count
    [InlineData(12u, 40, 0x20000001u)]          // sculpt count * 8 overflows 32 bits
    [InlineData(12u, 40, 0xFFFFFFFFu)]
    [InlineData(7u, 44, 1000u)]                 // modifier count (after one 12-byte sculpt)
    [InlineData(12u, 52, 0xFFFFFFFFu)]          // modifier count (after one 8-byte sculpt)
    public void Parse_CountLargerThanData_IsRefused(uint version, int offset, uint count)
    {
        var data = Preset(version);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), count);

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(12u)]
    public void Parse_TagCountLargerThanData_IsRefused(uint version)
    {
        var data = Preset(version);
        int tagSize = version == 12 ? 6 : 4;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(data.Length - 2 * tagSize - 4), 3);

        var act = () => new CasPresetResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CasPresetResource.TypeId.Should().Be(0xEAA32ADD);
        registry.GetWrapperType(CasPresetResource.TypeId).Should().Be<CasPresetResourceFactory>();

        var data = Preset(12);
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<CasPresetResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new CasPresetResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<CasPresetResource>().Which.IsEmpty.Should().BeTrue();
    }
}
