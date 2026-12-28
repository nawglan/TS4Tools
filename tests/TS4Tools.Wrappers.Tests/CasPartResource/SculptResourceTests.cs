using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.CasPartResource;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CasPartResource;

/// <summary>
/// Tests for <see cref="SculptResource"/>.
///
/// LEGACY ANALYSIS:
/// - s4pi has no code for type 0x9D1AB874 (not in Extensions.txt, no handler).
/// - TS4 MorphMaker: legacy_references/TS4MorphMaker/src/Sculpt.cs lines 67-95 (reader) and 142-171 (writer), type in
///   legacy_references/TS4MorphMaker/src/Enums.cs line 247.
/// - Outer header = ContexData (legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/SimModifierResource.cs
///   lines 89-143).
/// - The two body layouts (version 176 with 0 or 2 bone entries, version 96) come from a walk over all 3,542 sculpt
///   resources of the game install (see the class remarks). Fixtures are synthetic and built in code in that shape.
///   The only values taken from game data are single field values: the key types (0x3453CF95 texture, 0xBA856C78
///   specular, 0x00B2D882 bump map, 0xDB43E069 deformer maps, 0x0355E0A6 bone delta, 0x067CAA11 BGEO), the link tag
///   0x30000001 and the two bone hashes 0x30DAC3D0 and 0xF7374DFC. All other values are made up.
/// </summary>
public class SculptResourceTests
{
    private static readonly ResourceKey TestKey = new(SculptResource.TypeId, 0, 0x2D5F0A1B3C4E5F60);

    // Key types of game data (see the class comment).
    private const uint Rle2 = 0x3453CF95;
    private const uint Rles = 0xBA856C78;
    private const uint Dds = 0x00B2D882;
    private const uint Dmap = 0xDB43E069;
    private const uint BoneDelta = 0x0355E0A6;
    private const uint Bgeo = 0x067CAA11;
    private const uint LinkTagWithBgeo = 0x30000001;
    private const uint BoneHashA = 0x30DAC3D0;
    private const uint BoneHashB = 0xF7374DFC;

    private static readonly ResourceKey Texture = new(Rle2, 0, 0x1111111111111111);
    private static readonly ResourceKey Specular = new(Rles, 0, 0x2222222222222222);
    private static readonly ResourceKey Bump = new(Dds, 0, 0x3333333333333333);
    private static readonly ResourceKey Shape = new(Dmap, 0, 0x4444444444444444);
    private static readonly ResourceKey Normal = new(Dmap, 0, 0x5555555555555555);
    private static readonly ResourceKey Delta = new(BoneDelta, 0, 0x6666666666666666);
    private static readonly ResourceKey BgeoKey = new(Bgeo, 0, 0x7777777777777777);

    /// <summary>The fields of one fixture, in the order of the version 176 layout.</summary>
    private sealed record Body(
        uint Version = SculptResource.FullVersion,
        uint AgeGender = 0x307C,
        uint Region = 9,
        uint SubRegion = 2,
        uint LinkTag = 0,
        ResourceKey? TextureKey = null,
        ResourceKey? SpecularKey = null,
        ResourceKey? BumpKey = null,
        byte Unknown = 0,
        ResourceKey? ShapeKey = null,
        ResourceKey? NormalKey = null,
        ResourceKey? DeltaKey = null,
        (uint Hash, float Multiplier)[]? Bones = null,
        uint? BoneCountOverride = null);

    private static void WriteKey(BinaryWriter w, ResourceKey key)
    {
        w.Write(key.Instance);
        w.Write(key.ResourceType);
        w.Write(key.ResourceGroup);
    }

    private static byte[] BuildBody(Body b)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        bool full = b.Version != SculptResource.ShortVersion;
        w.Write(b.Version);
        w.Write(b.AgeGender);
        w.Write(b.Region);
        if (full) w.Write(b.SubRegion);
        w.Write(b.LinkTag);
        WriteKey(w, b.TextureKey ?? default);
        if (full)
        {
            WriteKey(w, b.SpecularKey ?? default);
            WriteKey(w, b.BumpKey ?? default);
        }
        w.Write(b.Unknown);
        WriteKey(w, b.ShapeKey ?? default);
        WriteKey(w, b.NormalKey ?? default);
        if (full)
        {
            WriteKey(w, b.DeltaKey ?? default);
            var bones = b.Bones ?? [];
            w.Write(b.BoneCountOverride ?? (uint)bones.Length);
            foreach (var (hash, multiplier) in bones)
            {
                w.Write(hash);
                w.Write(multiplier);
            }
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Builds a resource the way game files are laid out: ContexData v3, the own key, 0 or 1 BGEO key, one object.</summary>
    private static byte[] Build(
        byte[] body,
        bool withBgeo = false,
        uint contextVersion = 3,
        uint objectCount = 1,
        int positionAdjust = 0,
        int lengthAdjust = 0)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(contextVersion);
        w.Write(1u);                    // public keys
        w.Write(0u);                    // external keys
        w.Write(withBgeo ? 1u : 0u);    // delay-load keys
        w.Write(objectCount);
        WriteKey(w, TestKey);
        if (withBgeo) WriteKey(w, BgeoKey);
        int position = 20 + (withBgeo ? 32 : 16) + 8 * (int)objectCount;
        for (uint i = 0; i < objectCount; i++)
        {
            w.Write((uint)(position + positionAdjust));
            w.Write((uint)(body.Length + lengthAdjust));
        }
        w.Write(body);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Version 176 with no bone entries and no BGEO key (2,416 game resources have this shape).</summary>
    private static readonly Body FullNoBones = new(
        TextureKey: Texture, SpecularKey: Specular, BumpKey: Bump, ShapeKey: Shape, NormalKey: Normal, DeltaKey: Delta);

    /// <summary>Version 176 with the two bone entries and a BGEO key (378 game resources have this shape).</summary>
    private static readonly Body FullTwoBones = FullNoBones with
    {
        LinkTag = LinkTagWithBgeo,
        Bones = [(BoneHashA, 1.0f), (BoneHashB, -0.25f)],
    };

    /// <summary>Version 96 with a BGEO key (748 game resources have version 96).</summary>
    private static readonly Body Short = new(
        Version: SculptResource.ShortVersion, AgeGender: 0x2078, Region: 3, SubRegion: 0, LinkTag: LinkTagWithBgeo,
        TextureKey: Texture, Unknown: 0, ShapeKey: Shape, NormalKey: Normal);

    private static byte[] FixtureFullNoBones() => Build(BuildBody(FullNoBones));
    private static byte[] FixtureFullTwoBones() => Build(BuildBody(FullTwoBones), withBgeo: true);
    private static byte[] FixtureShort() => Build(BuildBody(Short), withBgeo: true);

    public static TheoryData<string> Fixtures => ["full-no-bones", "full-two-bones", "short"];

    private static byte[] Fixture(string name) => name switch
    {
        "full-no-bones" => FixtureFullNoBones(),
        "full-two-bones" => FixtureFullTwoBones(),
        "short" => FixtureShort(),
        _ => throw new ArgumentException(name, nameof(name)),
    };

    [Fact]
    public void Parse_Version176WithoutBones_ReadsEveryFieldAndRoundTrips()
    {
        var data = FixtureFullNoBones();

        var r = new SculptResource(TestKey, data);

        r.ContextData.Version.Should().Be(3u);
        r.ContextData.PublicKeys.Should().Equal(TestKey);
        r.ContextData.ExternalKeys.Should().BeEmpty();
        r.ContextData.DelayLoadKeys.Should().BeEmpty();
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 121));
        r.Version.Should().Be(SculptResource.FullVersion);
        r.AgeGender.Should().Be((AgeGenderFlags)0x307C);
        r.Region.Should().Be(SimRegion.Ears);
        r.SubRegion.Should().Be(SimSubRegion.EarsDown);
        r.LinkTag.Should().Be(0u);
        r.TextureKey.Should().Be(Texture);
        r.SpecularKey.Should().Be(Specular);
        r.BumpMapKey.Should().Be(Bump);
        r.Unknown.Should().Be(0);
        r.DeformerMapShapeKey.Should().Be(Shape);
        r.DeformerMapNormalKey.Should().Be(Normal);
        r.BoneDeltaKey.Should().Be(Delta);
        r.BoneEntries.Should().BeEmpty();
        data.Length.Should().Be(44 + 121);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version176WithTwoBones_ReadsEveryFieldAndRoundTrips()
    {
        var data = FixtureFullTwoBones();

        var r = new SculptResource(TestKey, data);

        r.ContextData.PublicKeys.Should().Equal(TestKey);
        r.ContextData.ExternalKeys.Should().BeEmpty();
        r.ContextData.DelayLoadKeys.Should().Equal(BgeoKey);
        // The body starts after 20 bytes of counts, two keys and one object entry, and is 121 + 2 * 8 bytes long.
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(60, 137));
        r.Version.Should().Be(SculptResource.FullVersion);
        r.AgeGender.Should().Be((AgeGenderFlags)0x307C);
        r.Region.Should().Be(SimRegion.Ears);
        r.SubRegion.Should().Be(SimSubRegion.EarsDown);
        r.LinkTag.Should().Be(LinkTagWithBgeo);
        r.TextureKey.Should().Be(Texture);
        r.SpecularKey.Should().Be(Specular);
        r.BumpMapKey.Should().Be(Bump);
        r.Unknown.Should().Be(0);
        r.DeformerMapShapeKey.Should().Be(Shape);
        r.DeformerMapNormalKey.Should().Be(Normal);
        r.BoneDeltaKey.Should().Be(Delta);
        r.BoneEntries.Should().Equal(new SimModifierBoneEntry(BoneHashA, 1.0f), new SimModifierBoneEntry(BoneHashB, -0.25f));
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_Version96_ReadsEveryFieldAndRoundTrips()
    {
        var data = FixtureShort();

        var r = new SculptResource(TestKey, data);

        r.ContextData.PublicKeys.Should().Equal(TestKey);
        r.ContextData.DelayLoadKeys.Should().Equal(BgeoKey);
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(60, 65));
        r.Version.Should().Be(SculptResource.ShortVersion);
        r.AgeGender.Should().Be((AgeGenderFlags)0x2078);
        r.Region.Should().Be(SimRegion.Cheeks);
        r.LinkTag.Should().Be(LinkTagWithBgeo);
        r.TextureKey.Should().Be(Texture);
        r.Unknown.Should().Be(0);
        r.DeformerMapShapeKey.Should().Be(Shape);
        r.DeformerMapNormalKey.Should().Be(Normal);
        // Version 96 has none of these fields: they read as their absent values (the survey of the game data is in
        // the docs of SculptResource.NoSpecularKey: no version 176 sculpt holds 0:0:0 in the texture keys).
        r.SubRegion.Should().Be(SimSubRegion.None);
        r.SpecularKey.Should().Be(SculptResource.NoSpecularKey);
        r.BumpMapKey.Should().Be(SculptResource.NoBumpMapKey);
        r.BoneDeltaKey.Should().Be(default(ResourceKey));
        r.BoneEntries.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_NonZeroUnknownByte_IsKeptAndRoundTrips()
    {
        // The byte is 0 in all game data. The wrapper keeps it as read, as the neighbouring wrappers keep unknowns.
        var data = Build(BuildBody(FullNoBones with { Unknown = 0x5A }));

        var r = new SculptResource(TestKey, data);

        r.Unknown.Should().Be(0x5A);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Parse_OutputOfMorphMakerWriter_ParsesAndRoundTrips()
    {
        // Hand-built in the order of legacy_references/TS4MorphMaker/src/Sculpt.cs lines 142-171 for a version 176 sculpt
        // with no BGEO key: context version, counts 1/0/0/1 (line 151 writes the object count 1), the public key, the
        // object entry (20 + 16 + 8 = 44, 121) of line 155-156, then the body with the link tag 0 of line 162 and the
        // trailing uint32 0 of line 170 (here the bone count 0).
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(3u);
        w.Write(1);
        w.Write(0);
        w.Write(0);
        w.Write(1);
        WriteKey(w, TestKey);
        w.Write(44u);
        w.Write(121u);
        w.Write(0xB0u);
        w.Write(0x2000u);   // age/gender
        w.Write(0u);        // region (Eyes, the default of Sculpt.cs line 107)
        w.Write(0u);        // sub-region
        w.Write(0u);        // link tag: no BGEO key
        WriteKey(w, new ResourceKey(Rle2, 0, 0));
        WriteKey(w, new ResourceKey(Rles, 0, 0));
        WriteKey(w, new ResourceKey(Dds, 0, 0));
        w.Write((byte)0);
        WriteKey(w, default);
        WriteKey(w, default);
        WriteKey(w, default);
        w.Write(0u);
        w.Flush();
        var data = ms.ToArray();

        var r = new SculptResource(TestKey, data);

        r.Version.Should().Be(SculptResource.FullVersion);
        r.AgeGender.Should().Be((AgeGenderFlags)0x2000);
        r.TextureKey.Should().Be(new ResourceKey(Rle2, 0, 0));
        r.BoneEntries.Should().BeEmpty();
        r.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Parse_EveryTruncation_IsRefused(string fixture)
    {
        // A plain truncation: the object entry no longer matches the data, or the header does not fit.
        var data = Fixture(fixture);
        for (int length = 1; length < data.Length; length++)
        {
            var cut = data[..length];
            var act = () => new SculptResource(TestKey, cut);
            act.Should().Throw<ResourceFormatException>($"a resource cut to {length} of {data.Length} bytes is damaged");
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Parse_EveryTruncatedBodyWithMatchingObjectEntry_IsRefusedByTheBoundedReads(string fixture)
    {
        // The object entry is made to match the cut body, so the reads of the body itself must find the end.
        var r = new SculptResource(TestKey, Fixture(fixture));
        var body = Fixture(fixture)[(int)r.ContextData.ObjectData[0].Position..];
        bool withBgeo = r.ContextData.DelayLoadKeys.Count == 1;
        for (int length = 1; length < body.Length; length++)
        {
            var data = Build(body[..length], withBgeo);
            var act = () => new SculptResource(TestKey, data);
            act.Should().Throw<ResourceFormatException>($"a body cut to {length} of {body.Length} bytes is damaged")
                .Which.Should().NotBeOfType<UnsupportedResourceVersionException>();
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Parse_TrailingBytes_AreRefused(string fixture)
    {
        var r = new SculptResource(TestKey, Fixture(fixture));
        var body = Fixture(fixture)[(int)r.ContextData.ObjectData[0].Position..];
        bool withBgeo = r.ContextData.DelayLoadKeys.Count == 1;

        // Inside the object entry: the body reads end before the data.
        var inside = Build([.. body, 0, 0, 0, 0], withBgeo);
        var insideAct = () => new SculptResource(TestKey, inside);
        insideAct.Should().Throw<ResourceFormatException>().WithMessage("*unexpected bytes after the last field*");

        // Outside the object entry: the entry no longer reaches the end of the data.
        var outside = Build(body, withBgeo, lengthAdjust: -4).Concat(new byte[] { 0, 0, 0, 0 }).ToArray();
        var outsideAct = () => new SculptResource(TestKey, outside);
        outsideAct.Should().Throw<ResourceFormatException>().WithMessage("*does not follow*");
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(0x5Fu)]
    [InlineData(0x61u)]
    [InlineData(0xAFu)]
    [InlineData(0xB1u)]
    public void Parse_OtherBodyVersion_IsRefusedAsUnsupported(uint version)
    {
        var data = Build(BuildBody(FullNoBones with { Version = version }));

        var act = () => new SculptResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>().Which.Version.Should().Be(version);
    }

    [Fact]
    public void Parse_OtherContextVersion_IsRefusedAsUnsupported()
    {
        var data = Build(BuildBody(FullNoBones), contextVersion: 2);

        var act = () => new SculptResource(TestKey, data);

        act.Should().Throw<UnsupportedResourceVersionException>().Which.Version.Should().Be(2u);
    }

    [Theory]
    [InlineData(3u)]
    [InlineData(0xFFFFFFFFu)]
    public void Parse_BoneCountLargerThanTheData_IsRefused(uint count)
    {
        // Two entries are present (16 bytes): a count of 3 or more does not fit.
        var data = Build(BuildBody(FullTwoBones with { BoneCountOverride = count }), withBgeo: true);

        var act = () => new SculptResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    public void Parse_ObjectCountOtherThanOne_IsRefused(uint objectCount)
    {
        var data = Build(BuildBody(FullNoBones), objectCount: objectCount);

        var act = () => new SculptResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*object count*");
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    public void Parse_ObjectEntryThatDoesNotCoverTheBody_IsRefused(int positionAdjust, int lengthAdjust)
    {
        var data = Build(BuildBody(FullNoBones), positionAdjust: positionAdjust, lengthAdjust: lengthAdjust);

        var act = () => new SculptResource(TestKey, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*does not follow*");
    }

    [Fact]
    public void Write_AfterBoneEdit_ComputesTheObjectEntryAgain()
    {
        var r = new SculptResource(TestKey, FixtureFullTwoBones());

        r.AddBoneEntry(new SimModifierBoneEntry(0x12345678, 0.5f));
        var data = r.Data.ToArray();

        // 121 fixed bytes plus 3 entries of 8 bytes, after the 60-byte header.
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(60, 121 + 3 * 8));
        data.Length.Should().Be(60 + 145);
        var reread = new SculptResource(TestKey, data);
        reread.BoneEntries.Should().HaveCount(3);
        reread.BoneEntries[2].Should().Be(new SimModifierBoneEntry(0x12345678, 0.5f));
        reread.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(60, 145));
    }

    [Fact]
    public void LinkTag_IsDerivedFromTheDelayLoadKeys()
    {
        // TS4 MorphMaker writes the link tag from the delay-load keys: 0x30000001 (UseBGEO) when the list is not
        // empty, else 0 (Sculpt.cs line 162). All sculpts of the game hold that value.
        var r = new SculptResource(TestKey, FixtureFullTwoBones());
        r.LinkTag.Should().Be(LinkTagWithBgeo);

        r.ContextData.DelayLoadKeys.Clear();

        r.LinkTag.Should().Be(0u);
        var removed = r.Data.ToArray();
        // header 20 + one key 16 + one object entry 8 = 44; the link tag follows version, age/gender, region, sub-region
        BitConverter.ToUInt32(removed, 44 + 16).Should().Be(0u);
        new SculptResource(TestKey, removed).LinkTag.Should().Be(0u);

        r.ContextData.DelayLoadKeys.Add(BgeoKey);

        r.LinkTag.Should().Be(LinkTagWithBgeo);
        BitConverter.ToUInt32(r.Data.ToArray(), 60 + 16).Should().Be(LinkTagWithBgeo);
    }

    [Fact]
    public void LinkTag_StoredValueThatIsNotDerived_IsKeptWhileTheDelayLoadKeysAreAsInTheFile()
    {
        // No game sculpt stores a link tag that is not the derived value. Such a file keeps its value, so that a save
        // of the unedited resource gives back its bytes, until the delay-load keys stop being present or absent as in
        // the file.
        var data = Build(BuildBody(FullNoBones with { LinkTag = 5 }));
        var r = new SculptResource(TestKey, data);

        r.LinkTag.Should().Be(5u);
        r.Data.ToArray().Should().Equal(data);
        r.Region = SimRegion.Nose;
        BitConverter.ToUInt32(r.Data.ToArray(), 44 + 16).Should().Be(5u);

        r.ContextData.DelayLoadKeys.Add(BgeoKey);
        r.LinkTag.Should().Be(LinkTagWithBgeo);
        BitConverter.ToUInt32(r.Data.ToArray(), 60 + 16).Should().Be(LinkTagWithBgeo);

        r.ContextData.DelayLoadKeys.Clear();
        r.LinkTag.Should().Be(5u);
    }

    [Fact]
    public void LinkTag_DelayLoadKeyWithAStoredZero_RoundTrips()
    {
        var data = Build(BuildBody(FullTwoBones with { LinkTag = 0 }), withBgeo: true);

        var r = new SculptResource(TestKey, data);

        r.LinkTag.Should().Be(0u);
        r.Data.ToArray().Should().Equal(data);
    }

    public static TheoryData<string> FieldsOfFullVersion =>
        [nameof(SculptResource.SubRegion), nameof(SculptResource.SpecularKey), nameof(SculptResource.BumpMapKey),
         nameof(SculptResource.BoneDeltaKey), nameof(SculptResource.BoneEntries)];

    private static void SetFieldOfFullVersion(SculptResource r, string field)
    {
        switch (field)
        {
            case nameof(SculptResource.SubRegion): r.SubRegion = SimSubRegion.TailLong; break;
            case nameof(SculptResource.SpecularKey): r.SpecularKey = Specular; break;
            case nameof(SculptResource.BumpMapKey): r.BumpMapKey = Bump; break;
            case nameof(SculptResource.BoneDeltaKey): r.BoneDeltaKey = Delta; break;
            case nameof(SculptResource.BoneEntries): r.AddBoneEntry(new SimModifierBoneEntry(BoneHashA, 1f)); break;
        }
    }

    [Theory]
    [MemberData(nameof(FieldsOfFullVersion))]
    public void Setter_OnVersion96_RefusesAFieldOfVersion176(string field)
    {
        // Version 96 has no such field (game data, see the class remarks), so the setter refuses it at once and the
        // resource does not change.
        var r = new SculptResource(TestKey, FixtureShort());

        var act = () => SetFieldOfFullVersion(r, field);

        act.Should().Throw<InvalidOperationException>().WithMessage("*version 96 has no*set Version to 176 first*");
        r.IsDirty.Should().BeFalse();
        r.Data.ToArray().Should().Equal(FixtureShort());
    }

    [Fact]
    public void Setter_OnVersion96_AcceptsTheDefault()
    {
        var r = new SculptResource(TestKey, FixtureShort());

        r.SubRegion = SimSubRegion.None;
        r.SpecularKey = SculptResource.NoSpecularKey;
        r.BumpMapKey = SculptResource.NoBumpMapKey;
        r.BoneDeltaKey = default;

        r.IsDirty.Should().BeFalse();
        r.Data.ToArray().Should().Equal(FixtureShort());
    }

    [Fact]
    public void Setter_OnVersion96_RefusesTheKey000OfTheTextureKeys()
    {
        // The key 0:0:0 is not the absent value: no version 176 sculpt of the game holds it in these two fields.
        var r = new SculptResource(TestKey, FixtureShort());

        var specular = () => r.SpecularKey = default;
        var bump = () => r.BumpMapKey = default;

        specular.Should().Throw<InvalidOperationException>().WithMessage("*version 96 has no SpecularKey*");
        bump.Should().Throw<InvalidOperationException>().WithMessage("*version 96 has no BumpMapKey*");
        r.IsDirty.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(FieldsOfFullVersion))]
    public void Version_ParsedVersion96_RaisedEditedAndLowered_IsRefused(string field)
    {
        // Parse -> set Version 176 -> set a field that version 96 does not have -> back to 96: refused, so that the
        // value is not lost without notice. The message names the field and the way out.
        var r = new SculptResource(TestKey, FixtureShort());
        r.Version = SculptResource.FullVersion;
        SetFieldOfFullVersion(r, field);

        var act = () => r.Version = SculptResource.ShortVersion;

        act.Should().Throw<InvalidOperationException>().WithMessage(field == nameof(SculptResource.BoneEntries)
            ? "*version 96 has no bone entries*Remove them first*"
            : $"*version 96 has no {field} field: set {field} to * first*");
        r.Version.Should().Be(SculptResource.FullVersion);
    }

    [Fact]
    public void Version_96To176To96_GivesTheSameBytes()
    {
        // Version 176 gives the fields that version 96 does not have the values that version 96 reads as, so the way
        // back is open and loses nothing.
        var r = new SculptResource(TestKey, FixtureShort());

        r.Version = SculptResource.FullVersion;
        var full = new SculptResource(TestKey, r.Data);
        full.SpecularKey.Should().Be(SculptResource.NoSpecularKey);
        full.BumpMapKey.Should().Be(SculptResource.NoBumpMapKey);
        full.BoneEntries.Should().BeEmpty();
        r.Version = SculptResource.ShortVersion;

        r.Data.ToArray().Should().Equal(FixtureShort());
    }

    [Fact]
    public void Version_96To176_WritesTheTypedKeysWithInstance0()
    {
        // Every version 176 sculpt of the game holds the key type of the texture kind (specular 0xBA856C78, bump map
        // 0x00B2D882) with group 0, and 888 of 931 hold instance 0. A raise from 96 writes that form, not 0:0:0.
        var r = new SculptResource(TestKey, FixtureShort());

        r.Version = SculptResource.FullVersion;
        var data = r.Data.ToArray();

        // The body starts at the object entry position. Offsets in the body: 20 bytes of fields, then the texture key,
        // then the specular key and the bump map key (16 bytes each, ITG order: instance 8, type 4, group 4).
        int body = (int)r.ContextData.ObjectData[0].Position;
        int specular = body + 20 + 16;
        int bump = specular + 16;
        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(specular)).Should().Be(0UL);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(specular + 8)).Should().Be(0xBA856C78u);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(specular + 12)).Should().Be(0u);
        BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(bump)).Should().Be(0UL);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(bump + 8)).Should().Be(0x00B2D882u);
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(bump + 12)).Should().Be(0u);
    }

    [Fact]
    public void Version_NewSculptTo96_NeedsNoOtherStep()
    {
        // A new sculpt has version 176 with no sub-region, the absent texture keys, no bone delta and no bone entries:
        // every field that version 96 lacks is at its absent value already.
        var r = (SculptResource)new SculptResourceFactory().CreateEmpty(TestKey);

        r.Version = SculptResource.ShortVersion;

        var reread = new SculptResource(TestKey, r.Data);
        reread.Version.Should().Be(SculptResource.ShortVersion);
        reread.SpecularKey.Should().Be(SculptResource.NoSpecularKey);
        reread.BumpMapKey.Should().Be(SculptResource.NoBumpMapKey);
    }

    [Theory]
    [InlineData(nameof(SculptResource.SpecularKey), "T:0xBA856C78 G:0x00000000 I:0x0000000000000000")]
    [InlineData(nameof(SculptResource.BumpMapKey), "T:0x00B2D882 G:0x00000000 I:0x0000000000000000")]
    public void Version_To96WithAKeyThatIsNotAbsent_NamesTheValueToSet(string field, string expected)
    {
        var r = (SculptResource)new SculptResourceFactory().CreateEmpty(TestKey);
        SetFieldOfFullVersion(r, field);

        var act = () => r.Version = SculptResource.ShortVersion;

        act.Should().Throw<InvalidOperationException>().WithMessage($"*set {field} to {expected} first*");
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(0x61u)]
    [InlineData(0xAFu)]
    public void Version_WithoutALayout_IsRefused(uint version)
    {
        var r = new SculptResource(TestKey, FixtureFullNoBones());

        var act = () => r.Version = version;

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*only 96 and 176*");
        r.Version.Should().Be(SculptResource.FullVersion);
    }

    [Fact]
    public void Write_ContextVersionWithoutALayout_Throws()
    {
        // ContextData is a mutable object that no setter of the sculpt sees, so the writer checks its version.
        var r = new SculptResource(TestKey, FixtureFullNoBones());
        r.ContextData.Version = 4;

        var act = () => r.Data;

        act.Should().Throw<InvalidOperationException>().WithMessage("*can only be written*set ContextData.Version back to 3*");
        // The step that the message names makes the data write again.
        r.ContextData.Version = 3;
        r.Data.ToArray().Should().Equal(FixtureFullNoBones());
    }

    [Fact]
    public void FullVersionField_Refusal_NamesTheStepThatWorks()
    {
        // The message names the version to set. That step makes the same edit work.
        var r = new SculptResource(TestKey, Build(BuildBody(Short)));

        var act = () => r.BoneDeltaKey = Delta;

        act.Should().Throw<InvalidOperationException>().WithMessage("*set Version to 176 first*");
        r.Version = SculptResource.FullVersion;
        r.BoneDeltaKey = Delta;
        new SculptResource(TestKey, r.Data).BoneDeltaKey.Should().Be(Delta);
    }

    [Fact]
    public void Write_ChangeOfVersion_WritesTheLayoutOfTheNewVersion()
    {
        // 176 to 96: once the fields that version 96 cannot hold are cleared, the body is 65 bytes.
        var r = new SculptResource(TestKey, FixtureFullTwoBones());
        r.SubRegion = SimSubRegion.None;
        r.SpecularKey = SculptResource.NoSpecularKey;
        r.BumpMapKey = SculptResource.NoBumpMapKey;
        r.BoneDeltaKey = default;
        r.ClearBoneEntries();
        r.Version = SculptResource.ShortVersion;

        var shortData = r.Data.ToArray();

        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(60, 65));
        var reread = new SculptResource(TestKey, shortData);
        reread.Version.Should().Be(SculptResource.ShortVersion);
        reread.TextureKey.Should().Be(Texture);
        reread.DeformerMapNormalKey.Should().Be(Normal);

        // 96 to 176: the body gets the full layout with the default values.
        reread.Version = SculptResource.FullVersion;
        var fullData = reread.Data.ToArray();
        reread.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(60, 121));
        new SculptResource(TestKey, fullData).DeformerMapShapeKey.Should().Be(Shape);
    }

    [Fact]
    public void BoneEntryMethods_EditTheListAndSetBoneEntryComparesTheMultiplierByItsBits()
    {
        // FixtureFullTwoBones holds the game bone hashes 0x30DAC3D0 (multiplier 1) and 0xF7374DFC (multiplier -0.25).
        var zero = new SimModifierBoneEntry(BoneHashA, 0f);
        var edited = new SculptResource(TestKey, FixtureFullTwoBones());
        edited.SetBoneEntry(0, zero);
        var r = new SculptResource(TestKey, edited.Data);

        // -0 equals 0 by record equality, but it writes other bytes.
        r.SetBoneEntry(0, zero with { Multiplier = -0f });

        r.IsDirty.Should().BeTrue();
        BitConverter.SingleToInt32Bits(new SculptResource(TestKey, r.Data).BoneEntries[0].Multiplier)
            .Should().Be(BitConverter.SingleToInt32Bits(-0f));
        r.RemoveBoneEntry(r.BoneEntries[1]).Should().BeTrue();
        r.BoneEntries.Should().HaveCount(1);
        ((Action)(() => r.SetBoneEntry(1, zero))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Setters_RaiseChangedOnlyWhenTheValueChanges()
    {
        var r = new SculptResource(TestKey, FixtureFullNoBones());
        int changes = 0;
        EventHandler handler = (_, _) => changes++;
        r.Changed += handler;
        try
        {
            r.Region = SimRegion.Ears;      // the same value
            r.Region = SimRegion.Nose;
            r.TextureKey = Texture;         // the same value
            r.TextureKey = new ResourceKey(Rle2, 0, 1);
        }
        finally
        {
            r.Changed -= handler;
        }

        changes.Should().Be(2);
        r.IsDirty.Should().BeTrue();
    }

    [Fact]
    public void Factory_CreatesSculptResource()
    {
        var data = FixtureFullTwoBones();

        var resource = new SculptResourceFactory().Create(TestKey, data);

        resource.Should().BeOfType<SculptResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Registry_ResolvesTheTypeToTheSculptFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        registry.GetWrapperType(SculptResource.TypeId).Should().Be<SculptResourceFactory>();
        registry.CreateResource(TestKey, FixtureShort(), alwaysDefault: false).Should().BeOfType<SculptResource>();
    }

    [Fact]
    public void EmptyData_InitializesDefaultsThatWriteAReadableResource()
    {
        // Defaults: the header of game data (version 3, the own key) and the body defaults of the TS4 MorphMaker
        // constructor (Sculpt.cs lines 97-117: version 0xB0, region Eyes, RLE2/RLES/DDS key types with instance 0).
        var r = (SculptResource)new SculptResourceFactory().CreateEmpty(TestKey);

        r.ContextData.Version.Should().Be(3u);
        r.ContextData.PublicKeys.Should().Equal(TestKey);
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 121)); // Sculpt.cs line 104
        r.Version.Should().Be(SculptResource.FullVersion);
        r.Region.Should().Be(SimRegion.Eyes);
        r.SubRegion.Should().Be(SimSubRegion.None);
        r.LinkTag.Should().Be(0u);
        r.TextureKey.Should().Be(new ResourceKey(Rle2, 0, 0));
        r.SpecularKey.Should().Be(new ResourceKey(Rles, 0, 0)).And.Be(SculptResource.NoSpecularKey);
        r.BumpMapKey.Should().Be(new ResourceKey(Dds, 0, 0)).And.Be(SculptResource.NoBumpMapKey);
        r.BoneEntries.Should().BeEmpty();

        var data = r.Data.ToArray();

        data.Length.Should().Be(44 + 121);
        r.ContextData.ObjectData.Should().Equal(new ContextObjectEntry(44, 121));
        var reread = new SculptResource(TestKey, data);
        reread.Data.ToArray().Should().Equal(data);
    }
}
