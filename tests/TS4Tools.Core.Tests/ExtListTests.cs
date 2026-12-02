using AwesomeAssertions;
using TS4Tools.Extensions;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Tests for <see cref="ExtList"/>.
/// Expected values taken from legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt, plus the
/// TS4Tools additions (TS4ToolsExtensions.txt) for types legacy does not name.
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
        var act = () => ExtList.Parse(new StringReader("0x00000001 A .a\n0x00000001 B .b\n"));

        act.Should().Throw<InvalidOperationException>().WithMessage("*0x00000001*");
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
        // list or an attribute), so a type dropped from the TextResource list loses its tag too.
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
    public void Additions_NameOnlyTypesLegacyDoesNot()
    {
        // An addition for a legacy type would be silently ignored (legacy wins), so none may exist.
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
}
