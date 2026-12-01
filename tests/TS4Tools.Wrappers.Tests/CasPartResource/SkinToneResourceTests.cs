using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="SkinToneResource"/>.
///
/// LEGACY ANALYSIS:
/// - Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SkinToneResource.cs
/// - Type ID: 0x0354796A
/// - Contains skin tone data with overlay references, colorize settings, and swatch colors
/// </summary>
public class SkinToneResourceTests
{
    private static readonly ResourceKey TestKey = new(SkinToneResource.TypeId, 0, 0);

    [Fact]
    public void TypeId_IsCorrect()
    {
        SkinToneResource.TypeId.Should().Be(0x0354796A);
    }

    [Fact]
    public void CreateEmpty_HasDefaultValues()
    {
        var resource = new SkinToneResource(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Version.Should().Be(7);
        resource.TextureInstance.Should().Be(0);
        resource.OverlayList.Should().BeEmpty();
        resource.ColorizeSaturation.Should().Be(0);
        resource.ColorizeHue.Should().Be(0);
        resource.ColorizeOpacity.Should().Be(0);
        resource.FlagList.Should().BeEmpty();
        resource.MakeupOpacity.Should().Be(0);
        resource.SwatchList.Should().BeEmpty();
        resource.SortOrder.Should().Be(0);
        resource.MakeupOpacity2.Should().Be(0);
    }

    [Fact]
    public void RoundTrip_BasicFields_Version7_PreservesData()
    {
        var original = new SkinToneResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 7;
        original.TextureInstance = 0x123456789ABCDEF0;
        original.ColorizeSaturation = 100;
        original.ColorizeHue = 200;
        original.ColorizeOpacity = 0xAABBCCDD;
        original.MakeupOpacity = 0.5f;
        original.SortOrder = 1.5f;
        original.MakeupOpacity2 = 0.75f;

        var data = original.Data.ToArray();
        var parsed = new SkinToneResource(TestKey, data);

        parsed.Version.Should().Be(7);
        parsed.TextureInstance.Should().Be(0x123456789ABCDEF0);
        parsed.ColorizeSaturation.Should().Be(100);
        parsed.ColorizeHue.Should().Be(200);
        parsed.ColorizeOpacity.Should().Be(0xAABBCCDD);
        parsed.MakeupOpacity.Should().Be(0.5f);
        parsed.SortOrder.Should().Be(1.5f);
        parsed.MakeupOpacity2.Should().Be(0.75f);
    }

    [Fact]
    public void RoundTrip_OverlayList_PreservesData()
    {
        var original = new SkinToneResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 7;
        original.OverlayList.Add(new OverlayReference(AgeGenderFlags.Adult | AgeGenderFlags.Male, 0x1111111111111111));
        original.OverlayList.Add(new OverlayReference(AgeGenderFlags.Teen | AgeGenderFlags.Female, 0x2222222222222222));

        var data = original.Data.ToArray();
        var parsed = new SkinToneResource(TestKey, data);

        parsed.OverlayList.Should().HaveCount(2);
        parsed.OverlayList[0].AgeGender.Should().Be(AgeGenderFlags.Adult | AgeGenderFlags.Male);
        parsed.OverlayList[0].TextureReference.Should().Be(0x1111111111111111);
        parsed.OverlayList[1].AgeGender.Should().Be(AgeGenderFlags.Teen | AgeGenderFlags.Female);
        parsed.OverlayList[1].TextureReference.Should().Be(0x2222222222222222);
    }

    [Fact]
    public void RoundTrip_FlagList_Version7_PreservesData()
    {
        var original = new SkinToneResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 7;
        original.FlagList.Add(new CaspFlag(1, 100));
        original.FlagList.Add(new CaspFlag(2, 200));

        var data = original.Data.ToArray();
        var parsed = new SkinToneResource(TestKey, data);

        parsed.FlagList.Should().HaveCount(2);
        parsed.FlagList[0].Category.Should().Be(1);
        parsed.FlagList[0].Value.Should().Be(100);
        parsed.FlagList[1].Category.Should().Be(2);
        parsed.FlagList[1].Value.Should().Be(200);
    }

    [Fact]
    public void RoundTrip_SwatchList_PreservesData()
    {
        var original = new SkinToneResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 7;
        original.SwatchList.Add(new SwatchColor(unchecked((int)0xAABBCCDD)));
        original.SwatchList.Add(new SwatchColor(0x11223344));

        var data = original.Data.ToArray();
        var parsed = new SkinToneResource(TestKey, data);

        parsed.SwatchList.Should().HaveCount(2);
        parsed.SwatchList[0].Argb.Should().Be(unchecked((int)0xAABBCCDD));
        parsed.SwatchList[1].Argb.Should().Be(0x11223344);
    }

    [Fact]
    public void RoundTrip_FullResource_ByteForByte()
    {
        var original = new SkinToneResource(TestKey, ReadOnlyMemory<byte>.Empty);
        original.Version = 7;
        original.TextureInstance = 0xFEDCBA9876543210;
        original.ColorizeSaturation = 50;
        original.ColorizeHue = 150;
        original.ColorizeOpacity = 255;
        original.MakeupOpacity = 0.25f;
        original.SortOrder = 2.0f;
        original.MakeupOpacity2 = 0.9f;

        original.OverlayList.Add(new OverlayReference(AgeGenderFlags.Child | AgeGenderFlags.Female, 0x3333333333333333));
        original.FlagList.Add(new CaspFlag(10, 500));
        original.SwatchList.Add(new SwatchColor(unchecked((int)0xFF00FF00)));

        var data1 = original.Data.ToArray();
        var parsed = new SkinToneResource(TestKey, data1);
        var data2 = parsed.Data.ToArray();

        data2.Should().BeEquivalentTo(data1, "round-trip should produce identical bytes");
    }

    [Fact]
    public void Factory_Create_ReturnsCorrectType()
    {
        var factory = new SkinToneResourceFactory();
        var resource = factory.Create(TestKey, ReadOnlyMemory<byte>.Empty);

        resource.Should().BeOfType<SkinToneResource>();
    }

    [Fact]
    public void Factory_CreateEmpty_ReturnsResourceWithDefaults()
    {
        var factory = new SkinToneResourceFactory();
        var resource = factory.CreateEmpty(TestKey) as SkinToneResource;

        resource.Should().NotBeNull();
        resource!.Version.Should().Be(7);
    }

    [Fact]
    public void OverlayReference_RecordEquality_Works()
    {
        var ref1 = new OverlayReference(AgeGenderFlags.Adult, 0x1234567890ABCDEF);
        var ref2 = new OverlayReference(AgeGenderFlags.Adult, 0x1234567890ABCDEF);
        var ref3 = new OverlayReference(AgeGenderFlags.Teen, 0x1234567890ABCDEF);

        ref1.Should().Be(ref2);
        ref1.Should().NotBe(ref3);
    }

    [Theory]
    [InlineData(0x0Au)]
    [InlineData(0x0Cu)]
    public void TanLayout_ParsesFieldsAndRoundTrips(uint version)
    {
        byte[] data = CreateTanLayoutData(version);

        var resource = new SkinToneResource(TestKey, data);

        resource.Version.Should().Be(version);
        resource.TanFlags.Should().Be(3);
        resource.NoTan.Should().Be(new SkinToneTanState(0xF4CE667354DF587F, 0, 1f, 0.3f, 0.7f));
        resource.DeepTan.Should().Be(new SkinToneTanState(0x1111, 0x2222, 0.8f, 1f, 1f));
        resource.Sunburned.Should().Be(new SkinToneTanState(0, 0x3333, 1f, 0.5f, 0.25f));
        resource.OverlayList.Should().Equal(new OverlayReference(AgeGenderFlags.Child | AgeGenderFlags.Male, 0xBA4995C5F06DFEF8));
        resource.ColorizeOpacity.Should().Be(35);
        resource.FlagList.Should().Equal(new CaspFlag(0x6D, 0x8A0), new CaspFlag(0x6E, 0x5B2));
        resource.SwatchList.Should().HaveCount(1);
        resource.SortOrder.Should().Be(110f);
        resource.OccultSkintoneTuningInstance.Should().Be(0x260A5);
        if (version >= 0x0C)
        {
            resource.UIGroup.Should().Be(SkinToneType.Misc);
            resource.SliderColorMinimumValue.Should().Be(-0.05f);
            resource.SliderColorMaximumValue.Should().Be(0.05f);
            resource.SliderColorStepValue.Should().Be(0.005f);
            resource.F1.Should().Be(0f);
            resource.F2.Should().Be(1f);
            resource.F3.Should().Be(1.5f);
        }
        else
        {
            resource.UIGroup.Should().Be(SkinToneType.All);
            resource.F2.Should().Be(0f);
        }

        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void TanLayout_ModifiedFields_SerializeInVersionLayout()
    {
        var resource = new SkinToneResource(TestKey, CreateTanLayoutData(0x0C));
        resource.Sunburned = resource.Sunburned with { BurnOverlayTexture = 0xABCDEF };
        resource.UIGroup = SkinToneType.Neutral;
        resource.FlagList.Add(new CaspFlag(0x6D, 0x8E7));

        var reparsed = new SkinToneResource(TestKey, resource.Data);

        reparsed.Sunburned.BurnOverlayTexture.Should().Be(0xABCDEF);
        reparsed.UIGroup.Should().Be(SkinToneType.Neutral);
        reparsed.FlagList.Should().HaveCount(3);
        reparsed.F3.Should().Be(1.5f);
        reparsed.Data.ToArray().Should().Equal(resource.Data.ToArray());
    }

    [Theory]
    [InlineData(0x0Bu)]
    [InlineData(0x0Du)]
    public void UnverifiedVersions_AreRefused(uint version)
    {
        byte[] data = CreateTanLayoutData(0x0C);
        BinaryPrimitives.WriteUInt32LittleEndian(data, version);

        var act = () => new SkinToneResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Theory]
    [InlineData(0x0Bu)]
    [InlineData(0x0Du)]
    public void Serialize_UnverifiedVersion_Throws(uint version)
    {
        var resource = new SkinToneResource(TestKey, CreateTanLayoutData(0x0C));
        resource.Version = version;

        var act = () => resource.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*cannot be written*");
    }

    [Fact]
    public void TanLayout_Truncated_Throws()
    {
        byte[] data = CreateTanLayoutData(0x0C);

        var act = () => new SkinToneResource(TestKey, data.AsMemory(0, data.Length - 3));

        act.Should().Throw<InvalidDataException>();
    }

    /// <summary>
    /// Builds a version 0x0A / 0x0C skin tone in the layout observed in the installed game (values modelled on
    /// instance 0x36279).
    /// </summary>
    private static byte[] CreateTanLayoutData(uint version)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(version);
        w.Write((byte)3); // TanFlags
        WriteTan(w, 0xF4CE667354DF587F, 0, 1f, 0.3f, 0.7f);
        WriteTan(w, 0x1111, 0x2222, 0.8f, 1f, 1f);
        WriteTan(w, 0, 0x3333, 1f, 0.5f, 0.25f);
        w.Write(1); // overlay count
        w.Write((uint)(AgeGenderFlags.Child | AgeGenderFlags.Male));
        w.Write(0xBA4995C5F06DFEF8UL);
        w.Write((ushort)0); // saturation
        w.Write((ushort)0); // hue
        w.Write(35u); // opacity
        w.Write(2u); // flag count (32-bit values)
        w.Write((ushort)0x6D);
        w.Write(0x8A0u);
        w.Write((ushort)0x6E);
        w.Write(0x5B2u);
        w.Write((byte)1); // swatch count
        w.Write(0xFF626DABu);
        w.Write(110f); // sort order
        w.Write(0x260A5UL); // occult tuning
        if (version >= 0x0C)
        {
            w.Write((ushort)4); // UI group
            w.Write(-0.05f);
            w.Write(0.05f);
            w.Write(0.005f);
            w.Write(0f);
            w.Write(1f);
            w.Write(1.5f);
        }

        return ms.ToArray();
    }

    private static void WriteTan(BinaryWriter w, ulong overlay, ulong burn, float unknown, float makeup, float makeup2)
    {
        w.Write(overlay);
        w.Write(burn);
        w.Write(unknown);
        w.Write(makeup);
        w.Write(makeup2);
    }


    [Fact]
    public void Serialize_TanLayoutWithLegacyOnlyFieldSet_Throws()
    {
        // 0x0A+ does not store TextureInstance / MakeupOpacity / MakeupOpacity2; a set value would be dropped.
        var resource = new SkinToneResource(TestKey, CreateTanLayoutData(0x0C));
        resource.TextureInstance = 0x1234;

        FluentActions.Invoking(() => resource.Data).Should().Throw<InvalidOperationException>().WithMessage("*would be lost*");
    }
}
