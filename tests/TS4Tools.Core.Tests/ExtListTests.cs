using AwesomeAssertions;
using TS4Tools.Extensions;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests for <see cref="ExtList"/>.
/// Expected values taken from legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt, the TS4Tools
/// corrections of legacy entries (TS4ToolsExtensionCorrections.txt) and the TS4Tools additions
/// (TS4ToolsExtensions.txt) for types legacy does not name.
/// </summary>
public class ExtListTests
{
    [Theory]
    [InlineData(0x220557DAu, "STBL", ".stbl")]
    [InlineData(0x01D10F34u, "MLOD", ".lod")]
    [InlineData(0x015A1849u, "GEOM", ".simgeom")]
    [InlineData(0x0166038Cu, "_KEY", ".keyname")]
    [InlineData(0x319E4F1Du, "COBJ", ".cobj")]
    [InlineData(0x73E93EEBu, "_XML", ".manifest")]
    public void KnownType_ReturnsLegacyTagAndExtension(uint type, string tag, string ext)
    {
        ExtList.IsKnown(type).Should().BeTrue();
        ExtList.GetTag(type).Should().Be(tag);
        ExtList.GetExtension(type).Should().Be(ext);
    }

    [Fact]
    public void UnknownType_ReturnsFallbackEntry()
    {
        ExtList.IsKnown(0xDEADBEEF).Should().BeFalse();
        ExtList.GetTag(0xDEADBEEF).Should().Be("UNKN");
        ExtList.GetExtension(0xDEADBEEF).Should().Be(".bnry");
    }

    [Fact]
    public void Parse_SkipsCommentsAndShortLines()
    {
        var result = ExtList.Parse(new StringReader("; comment\n0x00000001\n\n0x00000002  ABCD   .abc\n"));

        result.Should().ContainSingle();
        result["0x00000002"].Should().Equal("ABCD", ".abc");
    }

    [Fact]
    public void Parse_DuplicateKey_Throws()
    {
        var act = () => ExtList.Parse(new StringReader("; c\n0x00000001 A .a\n0x00000001 B .b\n"), "Sample.txt");

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Line 3 of Sample.txt is a second entry for the key '0x00000001'.");
    }

    [Fact]
    public void Parse_TabInAnEntryLine_Throws()
    {
        // Legacy skips such a line without a message, because it splits at spaces only: the type would show as UNKN.
        var act = () => ExtList.Parse(new StringReader("0x00000001 A .a\n0x00000002\tB\t.b\n"), "Sample.txt");

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("Line 2 of Sample.txt has a tab. Separate the fields with spaces.");
    }

    [Fact]
    public void Parse_TabInACommentLine_IsAccepted()
    {
        var result = ExtList.Parse(new StringReader(";\ta comment\n0x00000001 A .a\n"));

        result.Should().ContainSingle();
    }

    [Fact]
    public void Lrle_ComesFromTheTS4ToolsAdditions()
    {
        // 0x2BC04EDF has no legacy entry (and no legacy wrapper); TS4Tools names it.
        ExtList.LoadLegacy().Should().NotContainKey("0x2BC04EDF");
        ExtList.IsKnown(0x2BC04EDF).Should().BeTrue();
        ExtList.GetTag(0x2BC04EDF).Should().Be("LRLE");
        ExtList.GetExtension(0x2BC04EDF).Should().Be(".lrle");
        ExtList.KnownTypes.Should().Contain((0x2BC04EDFu, "LRLE"));
    }

    [Fact]
    public void GameTuningTypes_AreTaggedXml_InStepWithTextResource()
    {
        // TextResource claims the game tuning types that legacy lacks (TS4ToolsTextResources.txt); each needs the
        // tag and extension of the legacy tuning types, which the legacy Extensions.txt does not give it.
        var tuning = TS4Tools.Wrappers.TextResourceFactory.GameTuningTypes;
        var legacy = ExtList.LoadLegacy();

        tuning.Should().NotBeEmpty();
        foreach (var type in tuning)
        {
            legacy.Should().NotContainKey($"0x{type:X8}");
            ExtList.GetTag(type).Should().Be("_XML", $"0x{type:X8} is XML tuning");
            ExtList.GetExtension(type).Should().Be(".xml", $"0x{type:X8} is XML tuning");
        }

        // The other direction: a type that the additions tag _XML must be a type that TextResource wraps (through a
        // list or an attribute), so a type dropped from the TextResource list loses its tag too. The additions tag
        // more than the tuning types: XmlTypesWithoutLegacyTag_AreTaggedXml_AndKnown covers the others, and
        // EveryTypeThatTextResourceWraps_HasATag requires an entry for each type that TextResource wraps.
        var registry = new TS4Tools.Resources.ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(TS4Tools.Wrappers.TextResourceFactory).Assembly);
        var xmlAdditions = ExtList.LoadAdditions().Where(e => e.Value[0] == "_XML")
            .Select(e => Convert.ToUInt32(e.Key, 16)).ToList();
        xmlAdditions.Should().Contain(tuning,
            "each type of TS4ToolsTextResources.txt needs a line '0xTTTTTTTT  _XML   .xml' in TS4ToolsExtensions.txt");
        foreach (var type in xmlAdditions)
        {
            registry.GetFactory(type).Should().BeOfType<TS4Tools.Wrappers.TextResourceFactory>(
                $"0x{type:X8} is tagged _XML in TS4ToolsExtensions.txt, so TextResource must wrap it");
        }
    }

    [Fact]
    public void XmlTypesWithoutLegacyTag_AreTaggedXml_AndKnown()
    {
        // TextResource wraps five XML types that neither legacy list names (locomotion builder, walkstyle, credits,
        // effects, locomotion config). Without a line in TS4ToolsExtensions.txt they would be UNKN and ".bnry".
        uint[] types =
        [
            TS4Tools.Wrappers.TextResourceFactory.LocomotionBuilderXmlType,
            TS4Tools.Wrappers.TextResourceFactory.WalkstyleXmlType,
            TS4Tools.Wrappers.TextResourceFactory.CreditsXmlType,
            TS4Tools.Wrappers.TextResourceFactory.EffectXmlType,
            TS4Tools.Wrappers.TextResourceFactory.LocomotionConfigXmlType,
        ];
        var legacy = ExtList.LoadLegacy();

        foreach (var type in types)
        {
            legacy.Should().NotContainKey($"0x{type:X8}");
            ExtList.GetTag(type).Should().Be("_XML", $"0x{type:X8} is XML text");
            ExtList.GetExtension(type).Should().Be(".xml", $"0x{type:X8} is XML text");
            ExtList.IsKnown(type).Should().BeTrue($"0x{type:X8} has an entry");
            ExtList.KnownTypes.Should().Contain((type, "_XML"));
        }
    }

    [Fact]
    public void BatchFixRecordsType_IsTaggedJson_AndKnown()
    {
        // GitHub issue 185: the type holds JSON text in mods, and TextResource wraps it. Its files get ".json", not
        // ".xml" (it is no XML) and not ".bnry" (the extension of a type with no entry).
        const uint type = TS4Tools.Wrappers.TextResourceFactory.BatchFixRecordsJsonType;

        ExtList.LoadLegacy().Should().NotContainKey($"0x{type:X8}");
        ExtList.GetTag(type).Should().Be("JSON");
        ExtList.GetExtension(type).Should().Be(".json");
        ExtList.IsKnown(type).Should().BeTrue();
        ExtList.KnownTypes.Should().Contain((type, "JSON"));
    }

    [Fact]
    public void EveryTypeThatTextResourceWraps_HasATag()
    {
        // A type that TextResource wraps holds text. Without an ExtList entry it is UNKN, and unpack writes the text
        // into a ".bnry" file (issue #182). The types come from the registry, so a type that a later
        // [ResourceHandler] attribute or list line claims fails here until it has a line in TS4ToolsExtensions.txt.
        var registry = new TS4Tools.Resources.ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(TS4Tools.Wrappers.TextResourceFactory).Assembly);
        var wrapped = registry.TypeMap.Select(claim => claim.Key).Distinct()
            .Where(type => registry.GetFactory(type) is TS4Tools.Wrappers.TextResourceFactory)
            .ToList();

        // The discovery found the attribute claims and both lists, so the check below is not empty.
        wrapped.Should().Contain(TS4Tools.Wrappers.TextResourceFactory.LocomotionBuilderXmlType);
        wrapped.Should().Contain(TS4Tools.Wrappers.TextResourceFactory.GameTuningTypes);
        wrapped.Should().Contain(TS4Tools.Wrappers.TextResourceFactory.LegacyTypes);

        // The legacy TextResources.txt names these three types ("Audio controllers", "Audio Submix", "Various
        // configuration bits"), and the legacy Extensions.txt does not. Legacy shows them as UNKN, and no resource
        // of these types is in the game install to show what they hold, so they keep the legacy result.
        // If one of them gets a line in TS4ToolsExtensions.txt, or another wrapper takes it, remove it from here.
        string[] legacyTextTypesWithoutTag = ["0x029E333B", "0x02C9EFF2", "0x1F886EAD"];

        // Compared as text, so that a failure names the type in the form that the list files use.
        wrapped.Where(type => !ExtList.IsKnown(type)).Select(type => $"0x{type:X8}").Should().BeEquivalentTo(
            legacyTextTypesWithoutTag,
            "a type that TextResource wraps needs a line in TS4ToolsExtensions.txt ('0xTTTTTTTT  _XML   .xml' for " +
            "XML text), and a type of legacyTextTypesWithoutTag that has a line now, or that TextResource does " +
            "not wrap now, must leave that list");
    }

    [Fact]
    public void Additions_NameOnlyTypesLegacyDoesNot()
    {
        // An addition for a legacy type would be silently ignored (legacy wins), so none may exist. A change of a
        // legacy entry belongs in TS4ToolsExtensionCorrections.txt.
        var legacy = ExtList.LoadLegacy();

        ExtList.LoadAdditions().Keys.Should().NotBeEmpty().And.NotContain(k => legacy.ContainsKey(k));
    }

    [Fact]
    public void Merge_LegacyEntryWins_AndNewEntriesAreAppended()
    {
        var legacy = ExtList.Parse(new StringReader("0x00000001 A .a\n* UNKN .bnry\n"));
        var additions = ExtList.Parse(new StringReader("; TS4Tools\n0x00000001 X .x\n0x00000002 B .b\n"));

        var merged = ExtList.Merge(legacy, additions);

        merged.Keys.Should().Equal("0x00000001", "*", "0x00000002");
        merged["0x00000001"].Should().Equal("A", ".a");
        merged["0x00000002"].Should().Equal("B", ".b");
    }

    [Fact]
    public void EveryWrappedType_HasATag()
    {
        // A type that a wrapper parses must not show as UNKN in list, scan and the application (issue #327). The
        // types come from the registry, so a wrapper for a new type fails here until the type has a tag.
        var registry = new TS4Tools.Resources.ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(TS4Tools.Wrappers.TextResourceFactory).Assembly);
        var wrapped = registry.TypeMap.Select(claim => claim.Key).Distinct().ToList();
        wrapped.Should().HaveCountGreaterThan(100, "the discovery found the wrappers of TS4Tools.Wrappers");

        // Wrapped types that keep UNKN, each with its reason. A type that gets a tag, or that no wrapper claims now,
        // must leave this list.
        string[] wrappedWithoutTag =
        [
            // The legacy TextResources.txt names these three types ("Audio controllers", "Audio Submix", "Various
            // configuration bits"), and the legacy Extensions.txt does not. No resource of these types is in the
            // game install to show what they hold (see EveryTypeThatTextResourceWraps_HasATag).
            "0x029E333B", "0x02C9EFF2", "0x1F886EAD",
            // Wrappers ported from legacy s4pi handlers for types of earlier games. The legacy Extensions.txt does
            // not name these types, so legacy shows them as UNKN too. No resource of these types is in the game
            // install (none is among the types of docs/unsupported-resources.md), so no game data shows a tag.
            "0x00AE6C67", // BoneResource
            "0x02DC343F", // ObjKeyResource
            "0x033A1435", "0x0341ACC9", // TxtcResource
            "0x044AE110", // ComplateResource
            "0x0591B1AF", // UserCAStPresetResource
            "0x073FAA07", // ScriptResource
            "0xCF9A4ACE", // ModularResource
            "0xF3A38370", // NgmpHashMapResource
        ];

        // Compared as text, so that a failure names the type in the form that the list files use.
        wrapped.Where(type => ExtList.GetTag(type) == "UNKN").Select(type => $"0x{type:X8}").Should()
            .BeEquivalentTo(wrappedWithoutTag,
                "a type that a wrapper parses needs a tag: add a line '0xTTTTTTTT  TAG    .ext' to " +
                "TS4ToolsExtensions.txt, or to TS4ToolsExtensionCorrections.txt when the legacy Extensions.txt " +
                "names the type, and a type of wrappedWithoutTag that has a tag now, or that no wrapper claims now, " +
                "must leave that list");
    }

    /// <summary>
    /// The tag and the extension of each type that issue #327 named or renamed, so that a later change of one of
    /// them is a visible change of this list.
    /// </summary>
    private static readonly (uint Type, string Tag, string Extension)[] Issue327Entries =
    [
        // Corrections of legacy entries (TS4ToolsExtensionCorrections.txt).
        (0x010FAF71u, "AGMP", ".bnry"),
        (0x033B2B66u, "KDTR", ".bnry"),
        (0x105205BAu, "SPRE", ".bnry"),
        (0x6DFF1A66u, "MTXC", ".bnry"),
        (0x729F6C4Fu, "HDES", ".bnry"),
        (0x78C8BCE4u, "WMRF", ".bnry"),
        (0x8B18FF6Eu, "HOTC", ".bnry"),
        (0xB91E18DBu, "MAGA", ".bnry"),
        (0xB93A9915u, "THIX", ".bnry"),
        (0xC71CA490u, "TXPT", ".bnry"),
        (0xD65DAFF9u, "RDES", ".bnry"),
        (0xE2249422u, "ACCH", ".bnry"),
        (0xEAA32ADDu, "CPRE", ".bnry"),
        // Additions (TS4ToolsExtensions.txt): the magic of the data.
        (0x0119B36Du, "QWMK", ".bnry"),
        (0x1709627Du, "H2OM", ".bnry"),
        (0x3EAAA87Cu, "LDNB", ".bnry"),
        (0x47FDDFBCu, "WMSK", ".bnry"),
        (0x4E71B4E6u, "QWMM", ".bnry"),
        (0x656322B7u, "CMRF", ".bnry"),
        (0xAEE860E4u, "CBTR", ".bnry"),
        // Additions: thumbnails, like the legacy THUM types of the same wrapper.
        (0x8E71065Du, "THUM", ".png"),
        (0xAB19BCBAu, "THUM", ".png"),
        (0xB67673A2u, "THUM", ".png"),
        (0xBD491726u, "THUM", ".png"),
        // Additions: catalog resources.
        (0x13CF0ED2u, "CDTR", ".bnry"),
        (0x1427C109u, "CTTL", ".bnry"),
        (0x5003333Cu, "CPND", ".bnry"),
        (0x99C07284u, "CPTR", ".bnry"),
        (0xCC09004Du, "CLDR", ".bnry"),
        (0xFE33068Eu, "CWTR", ".bnry"),
        (0xFF56010Cu, "COCS", ".bnry"),
        // Additions: the tags of legacy wrapper lists (ImageResources.txt, RCOLResources.txt).
        (0x0580A2CDu, "SNAP", ".png"),
        (0x0580A2CEu, "SNAP", ".png"),
        (0x0580A2CFu, "SNAP", ".png"),
        (0x6B6D837Du, "SNAP", ".png"),
        (0x6B6D837Eu, "SNAP", ".png"),
        (0x6B6D837Fu, "SNAP", ".png"),
        (0x0668F635u, "TWNI", ".png"),
        (0x2F7D0002u, "IMAG", ".jpg"),
        (0x021D7E8Cu, "TREE", ".bnry"),
        (0x63A33EA7u, "ANIM", ".bnry"),
        (0x736884F1u, "VPXY", ".bnry"),
        // Additions: names that TS4Tools gives.
        (0x01942E2Cu, "LDES", ".bnry"),
        (0xA680EA4Bu, "WDES", ".bnry"),
        (0x06AC244Fu, "TLEV", ".bnry"),
        (0x07576A17u, "CUTP", ".bnry"),
        (0x26AF8338u, "PLTL", ".bnry"),
        (0x9D7E7558u, "PLTB", ".bnry"),
        (0xC4DFAE6Du, "PLTP", ".bnry"),
        (0x2D277213u, "SPSC", ".bnry"),
        (0x346CB93Eu, "TDCH", ".bnry"),
        (0x3A1E944Eu, "PATH", ".bnry"),
        (0x9D1AB874u, "SCLP", ".bnry"),
        (0xA7815676u, "CPAL", ".bnry"),
        (0xFD57A8D7u, "CTLD", ".bnry"),
        (0x1B192049u, "SWB2", ".bnry"),
        (0x1B19204Au, "SWH2", ".bnry"),
    ];

    /// <summary>The rows of <see cref="Issue327Entries"/> for the theory.</summary>
    public static TheoryData<uint, string, string> Issue327Types
    {
        get
        {
            var data = new TheoryData<uint, string, string>();
            foreach (var (type, tag, extension) in Issue327Entries)
                data.Add(type, tag, extension);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Issue327Types))]
    public void Issue327Type_HasItsTagAndExtension(uint type, string tag, string ext)
    {
        ExtList.IsKnown(type).Should().BeTrue();
        ExtList.GetTag(type).Should().Be(tag);
        ExtList.GetExtension(type).Should().Be(ext);
        ExtList.KnownTypes.Should().Contain((type, tag));
    }

    [Fact]
    public void Issue327Types_AreTheCorrectionsAndTheNewAdditions()
    {
        // The theory above covers every correction, and none of its types is in both files.
        var types = Issue327Entries.Select(e => $"0x{e.Type:X8}").ToList();
        types.Should().OnlyHaveUniqueItems().And.HaveCount(57);
        types.Should().Contain(ExtList.LoadCorrections().Keys);
        types.Except(ExtList.LoadCorrections().Keys).Should().OnlyContain(k => ExtList.LoadAdditions().ContainsKey(k));
    }

    [Fact]
    public void Corrections_ReplaceLegacyEntries_ThatDiffer()
    {
        var legacy = ExtList.LoadLegacy();
        var corrections = ExtList.LoadCorrections();

        corrections.Should().NotBeEmpty();
        foreach (var (key, parts) in corrections)
        {
            legacy.Should().ContainKey(key, "a correction replaces a legacy entry; a new type belongs in TS4ToolsExtensions.txt");
            parts.Should().NotEqual(legacy[key], $"the correction of {key} must change the legacy entry");
        }
    }

    [Fact]
    public void NoType_IsInTheCorrectionsAndInTheAdditions()
    {
        var additions = ExtList.LoadAdditions();

        ExtList.LoadCorrections().Keys.Should().NotContain(k => additions.ContainsKey(k));
    }

    [Fact]
    public void Corrections_KeepTheirPlaceInTheListOrder()
    {
        // KnownTypes keeps the order of the legacy list for a corrected type, with only the tag changed.
        var legacyOrder = ExtList.LoadLegacy().Keys.Where(k => k != "*").ToList();
        var corrections = ExtList.LoadCorrections();
        var known = ExtList.KnownTypes.Take(legacyOrder.Count).ToList();

        known.Select(t => $"0x{t.ResourceType:X8}").Should().Equal(legacyOrder);
        foreach (var (key, parts) in corrections)
            known[legacyOrder.IndexOf(key)].Tag.Should().Be(parts[0]);
    }

    [Fact]
    public void ApplyCorrections_ReplacesInPlace()
    {
        var legacy = ExtList.Parse(new StringReader("0x00000001 A .a\n0x00000002 B .b\n* UNKN .bnry\n"));
        var corrections = ExtList.Parse(new StringReader("; fix\n0x00000001 X .x\n"));

        var result = ExtList.ApplyCorrections(legacy, corrections);

        result.Keys.Should().Equal("0x00000001", "0x00000002", "*");
        result["0x00000001"].Should().Equal("X", ".x");
        result["0x00000002"].Should().Equal("B", ".b");
    }

    [Fact]
    public void ApplyCorrections_UnknownKey_Throws()
    {
        var legacy = ExtList.Parse(new StringReader("0x00000001 A .a\n* UNKN .bnry\n"));
        var corrections = ExtList.Parse(new StringReader("0x00000002 X .x\n"));

        var act = () => ExtList.ApplyCorrections(legacy, corrections);

        act.Should().Throw<InvalidOperationException>().WithMessage("*0x00000002*");
    }

    [Fact]
    public void ApplyCorrections_FallbackKey_Throws()
    {
        var legacy = ExtList.Parse(new StringReader("0x00000001 A .a\n* UNKN .bnry\n"));
        var corrections = ExtList.Parse(new StringReader("* NONE .none\n"));

        var act = () => ExtList.ApplyCorrections(legacy, corrections);

        act.Should().Throw<InvalidOperationException>().WithMessage("*fallback*");
    }

    [Fact]
    public void CorrectedAndNewTags_HaveTheExpectedValues()
    {
        // The legacy letters WRMF are not the magic of the data (WMRF).
        ExtList.GetTag(0x78C8BCE4).Should().Be("WMRF");
        // 0x12952634 keeps its legacy tag: the type is not in the game install, so no data shows another one. The
        // LDNB magic of 0x3EAAA87C gives that type the same tag. A tag need not be unique.
        ExtList.GetTag(0x12952634).Should().Be("LDNB");
        ExtList.GetTag(0x3EAAA87C).Should().Be("LDNB");
        // The data of 0x6DFF1A66 is never XML.
        ExtList.GetExtension(0x6DFF1A66).Should().Be(".bnry");
        // A thumbnail type with no legacy entry gets the tag and extension of the legacy thumbnail types.
        ExtList.GetTag(0x8E71065D).Should().Be("THUM");
        ExtList.GetExtension(0x8E71065D).Should().Be(".png");
    }

    [Fact]
    public void TS4ToolsEntries_HaveATagAndAPlainExtension()
    {
        // Each entry of the two TS4Tools files has exactly a tag and an extension after the key. The UI joins every
        // field into the file name extension (Tgin.cs, string.Concat(ExtList.Get(type))), so a comment on an entry
        // line would end up in a file name. The rule for the extension is that of SafeExtension in
        // src/TS4Tools.Cli/KeyFormat.cs: a dot, then letters, digits and '_', with at least one letter or '_'.
        var extension = new Regex(@"^\.(?=[0-9]*[A-Za-z_])[A-Za-z0-9_]+$", RegexOptions.CultureInvariant);

        foreach (var (key, parts) in ExtList.LoadAdditions().Concat(ExtList.LoadCorrections()))
        {
            key.Should().MatchRegex("^0x[0-9A-F]{8}$");
            parts.Should().HaveCount(2, $"the line of {key} must be '0xTTTTTTTT  TAG    .ext'");
            parts[0].Should().HaveLength(4, $"the tag of {key} has four characters");
            extension.IsMatch(parts[1]).Should().BeTrue($"the extension '{parts[1]}' of {key} must be plain");
        }
    }

    [Fact]
    public void ImageResourceListTypes_WithoutALegacyEntry_HaveTheTagOfTheList()
    {
        // TS4Tools.Wrappers embeds a copy of the legacy ImageResources.txt as the type list of ImageResource. Its
        // lines have a tag and an extension too. A type of that list that the legacy Extensions.txt does not name
        // gets its tag and extension from TS4ToolsExtensions.txt, so the two files must agree.
        var legacy = ExtList.LoadLegacy();
        using var stream = typeof(TS4Tools.Wrappers.ImageResourceFactory).Assembly
            .GetManifestResourceStream(TS4Tools.Wrappers.ImageResourceFactory.TypeListResourceName)!;
        var list = ExtList.Parse(new StreamReader(stream));

        var checkedTypes = 0;
        foreach (var (key, parts) in list)
        {
            var type = key.TrimStart('\uFEFF');
            if (legacy.ContainsKey(type))
                continue;
            ExtList.LoadAdditions().Should().ContainKey(type, $"ImageResources.txt names {type} with a tag");
            ExtList.LoadAdditions()[type].Should().Equal(parts, $"the line of {type} must agree with ImageResources.txt");
            checkedTypes++;
        }
        checkedTypes.Should().Be(8, "ImageResources.txt names eight types that the legacy Extensions.txt does not");
    }
}
