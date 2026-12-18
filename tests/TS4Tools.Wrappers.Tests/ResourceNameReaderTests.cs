using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests for <see cref="ResourceNameReader"/>: the name that a tuning, a clip or a state machine holds in its data
/// (GitHub issue 268). Legacy has no counterpart: s4pe takes names from the name map only
/// (legacy_references/Sims4Tools/s4pe/BrowserWidget/BrowserWidget.cs lines 227-234). The clip layout up to the name
/// follows legacy ClipResource.cs lines 170-194. All data is built in the tests.
/// </summary>
public class ResourceNameReaderTests
{
    private const uint TuningType = 0x03B33DDF;          // Tuning (legacy TextResources.txt)
    private const uint ObjectTuningType = 0xB61DE6B4;    // Object tuning
    private const uint StblType = 0x220557DA;

    /// <summary>A clip or clip header up to its name, in the layout of ClipResource.Parse.</summary>
    internal static byte[] ClipPrefix(uint version, string name, int? lengthOverride = null)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        w.Write(version);
        w.Write(0u);                 // flags
        w.Write(1.5f);               // duration
        w.Write(0f); w.Write(0f); w.Write(0f); w.Write(1f); // offset quaternion
        w.Write(0f); w.Write(0f); w.Write(0f);              // offset vector
        if (version >= 5) w.Write(0x11111111u);
        if (version >= 10) { w.Write(0x22222222u); w.Write(0x33333333u); }
        if (version >= 11) w.Write(0x44444444u);
        var bytes = Encoding.ASCII.GetBytes(name);
        w.Write(lengthOverride ?? bytes.Length);
        w.Write(bytes);
        w.Write(0);                  // rig namespace length (not read by the name reader)
        return stream.ToArray();
    }

    [Theory]
    [InlineData(TuningType, ResourceNameSource.Tuning)]
    [InlineData(ObjectTuningType, ResourceNameSource.Tuning)]
    [InlineData(0x6B20C4F3u, ResourceNameSource.Clip)]
    [InlineData(0xBC4A5044u, ResourceNameSource.ClipHeader)]
    [InlineData(0x02D5DF13u, ResourceNameSource.StateMachine)]
    [InlineData(StblType, ResourceNameSource.None)]
    [InlineData(0x545AC67Au, ResourceNameSource.None)]   // SimData: takes the name of its tuning by instance
    [InlineData(CombinedTuningResource.TypeId, ResourceNameSource.None)]
    public void SourceOf_GivesTheKindOfName(uint type, ResourceNameSource expected) =>
        ResourceNameReader.SourceOf(type).Should().Be(expected);

    [Theory]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<I c=\"Buff\" i=\"buff\" m=\"buffs.buff\" n=\"mod:Buff_Happy\" s=\"12345\">\r\n  <T n=\"x\">1</T>\r\n</I>", "mod:Buff_Happy")]
    [InlineData("<M n=\"sims.module\"><T n=\"a\">1</T></M>", "sims.module")]
    [InlineData("<!-- a comment first --><I n=\"Commented\" />", "Commented")]
    [InlineData("<I n=\"a &amp; b\" />", "a & b")]
    public void ReadName_Tuning_GivesTheNAttributeOfTheRoot(string xml, string expected) =>
        ResourceNameReader.ReadName(TuningType, Encoding.UTF8.GetBytes(xml)).Should().Be(expected);

    [Fact]
    public void ReadName_Tuning_WithABom_GivesTheName()
    {
        byte[] data = [.. Encoding.UTF8.GetPreamble(), .. "<I n=\"WithBom\" />"u8.ToArray()];
        ResourceNameReader.ReadName(TuningType, data).Should().Be("WithBom");
    }

    [Fact]
    public void ReadName_Tuning_ReadsOnlyTheStartOfALargeDocument()
    {
        // The rest of the document is not well-formed: the reader stops at the start tag of the root.
        var xml = "<I n=\"Big\">" + string.Concat(Enumerable.Repeat("<T n=\"x\">1</T>", 100_000)) + "<broken";
        ResourceNameReader.ReadName(TuningType, Encoding.UTF8.GetBytes(xml)).Should().Be("Big");
    }

    [Theory]
    [InlineData("<I s=\"1\" />")]                                      // no n
    [InlineData("<I n=\"\" />")]                                       // empty
    [InlineData("<I n=\"  \" />")]                                     // blank
    [InlineData("<I n=\"a&#x1;b\" />")]                                // control character
    [InlineData("not xml at all")]
    [InlineData("<I n=\"unterminated")]
    [InlineData("<!DOCTYPE I [<!ENTITY e \"x\">]><I n=\"&e;\" />")]    // DTD refused
    public void ReadName_Tuning_WithNoUsableName_GivesNull(string xml) =>
        ResourceNameReader.ReadName(TuningType, Encoding.UTF8.GetBytes(xml)).Should().BeNull();

    [Fact]
    public void ReadName_Tuning_WithANameLongerThanTheLimit_GivesNull()
    {
        var xml = $"<I n=\"{new string('a', ResourceNameReader.MaxNameLength + 1)}\" />";
        ResourceNameReader.ReadName(TuningType, Encoding.UTF8.GetBytes(xml)).Should().BeNull();
    }

    [Fact]
    public void ReadName_Binary_GarbageInATuningType_GivesNull()
    {
        var data = new byte[256];
        new Random(268).NextBytes(data);
        ResourceNameReader.ReadName(TuningType, data).Should().BeNull();
    }

    [Fact]
    public void ReadName_TypeWithNoName_GivesNull() =>
        ResourceNameReader.ReadName(StblType, "<I n=\"x\" />"u8.ToArray()).Should().BeNull();

    [Fact]
    public void ReadName_Empty_GivesNull() =>
        ResourceNameReader.ReadName(TuningType, ReadOnlyMemory<byte>.Empty).Should().BeNull();

    [Theory]
    [InlineData(7u)]
    [InlineData(10u)]
    [InlineData(14u)]
    [InlineData(18u)]
    public void ReadName_Clip_GivesTheClipName(uint version) =>
        ResourceNameReader.ReadName(ClipResource.TypeId, ClipPrefix(version, "a_walk_test_x"))
            .Should().Be("a_walk_test_x");

    [Fact]
    public void ReadName_ClipHeader_GivesTheClipName() =>
        ResourceNameReader.ReadName(ClipHeaderResource.TypeId, ClipPrefix(14, "c_idle_x")).Should().Be("c_idle_x");

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(1000)]         // longer than the data
    public void ReadName_Clip_WithABadNameLength_GivesNull(int length) =>
        ResourceNameReader.ReadName(ClipResource.TypeId, ClipPrefix(14, "abc", length)).Should().BeNull();

    [Fact]
    public void ReadName_Clip_Truncated_GivesNull()
    {
        var data = ClipPrefix(14, "a_clip");
        for (int length = 0; length < 44; length++)
        {
            ResourceNameReader.ReadName(ClipResource.TypeId, data.AsMemory(0, length)).Should().BeNull($"length {length}");
        }
    }

    [Theory]
    [InlineData(15u)]       // no verified layout
    [InlineData(19u)]       // newer than the newest verified version
    [InlineData(0xFFFFu)]
    public void ReadName_Clip_OfAVersionWithNoKnownLayout_GivesNull(uint version)
    {
        // The data holds a printable name where the known layout has it. A guess would give it to every row of the
        // instance; the reader gives no name.
        ResourceNameReader.ReadName(ClipResource.TypeId, ClipPrefix(version, "a_guessed_name_x")).Should().BeNull();
        ResourceNameReader.ReadName(ClipHeaderResource.TypeId, ClipPrefix(version, "a_guessed_name_x")).Should().BeNull();
        ClipResource.TryReadClipName(ClipPrefix(version, "a_guessed_name_x"), out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(7u)]
    [InlineData(14u)]
    [InlineData(16u)]
    [InlineData(18u)]
    public void TryReadClipName_KnownVersion_GivesTheName(uint version)
    {
        ClipResource.TryReadClipName(ClipPrefix(version, "a_walk_x"), out var name).Should().BeTrue();
        name.Should().Be("a_walk_x");
    }

    [Fact]
    public void ReadName_Tuning_WithARootTagLongerThanTheLimit_GivesNull()
    {
        var xml = "<I " + string.Concat(Enumerable.Range(0, 120_000).Select(i => $"a{i}=\"x\" ")) + "n=\"Late\" />";
        Encoding.UTF8.GetByteCount(xml).Should().BeGreaterThan((int)ResourceNameReader.MaxXmlCharacters);
        ResourceNameReader.ReadName(TuningType, Encoding.UTF8.GetBytes(xml)).Should().BeNull();
    }

    [Fact]
    public void ReadName_Clip_WithAnEmptyNameAndNoCodecData_GivesNull() =>
        // The name is then in the codec data; this data has none, so the full parse fails and gives no name.
        ResourceNameReader.ReadName(ClipResource.TypeId, ClipPrefix(14, "")).Should().BeNull();

    [Fact]
    public void ReadName_StateMachine_Xml_GivesTheNameOfTheAsmRoot() =>
        ResourceNameReader.ReadName(TextResourceFactory.JazzTuningType,
            "<?xml version=\"1.0\"?>\r\n<ASM name=\"sim_dance\" dcc=\"sage\"><Actor name=\"x\" type=\"Sim\" /></ASM>"u8.ToArray())
            .Should().Be("sim_dance");

    [Fact]
    public void ReadName_StateMachine_Binary_GivesTheNameOfTheAsmRoot() =>
        ResourceNameReader.ReadName(TextResourceFactory.JazzTuningType,
            PackedXmlFixture.Encode("<ASM name=\"object_sit\" dcc=\"sage\"><State name=\"entry\" /></ASM>"))
            .Should().Be("object_sit");

    [Theory]
    [InlineData("<NotAsm name=\"x\" />")]
    [InlineData("<ASM dcc=\"sage\" />")]
    public void ReadName_StateMachine_WithNoAsmName_GivesNull(string xml)
    {
        ResourceNameReader.ReadName(TextResourceFactory.JazzTuningType, Encoding.UTF8.GetBytes(xml)).Should().BeNull();
        ResourceNameReader.ReadName(TextResourceFactory.JazzTuningType, PackedXmlFixture.Encode(xml)).Should().BeNull();
    }

    [Fact]
    public void ReadName_StateMachine_DamagedBinary_GivesNull()
    {
        var data = PackedXmlFixture.Encode("<ASM name=\"object_sit\"><State name=\"entry\" /></ASM>");
        for (int length = 4; length < data.Length; length += 7)
        {
            ResourceNameReader.ReadName(TextResourceFactory.JazzTuningType, data.AsMemory(0, length)).Should().BeNull($"length {length}");
        }
    }

    [Fact]
    public void PackedXml_DecodeRoot_GivesTheRootAttributesWithoutChildren()
    {
        var root = PackedXml.DecodeRoot(PackedXmlFixture.Encode("<ASM name=\"n\" dcc=\"sage\"><Actor name=\"x\" /></ASM>"));
        root.Name.LocalName.Should().Be("ASM");
        root.Attributes().Select(a => $"{a.Name}={a.Value}").Should().Equal("name=n", "dcc=sage");
        root.HasElements.Should().BeFalse();
    }

    [Fact]
    public void PackedXml_DecodeRoot_ManyAttributesWithOneLongString_DecodesTheStringOnce()
    {
        // Review of issue 268: a decode for each use gave a new copy of the string for each attribute.
        var value = new string('v', 20_000);
        var attributes = string.Concat(Enumerable.Range(0, 200).Select(i => $" a{i}=\"{value}\""));
        var data = PackedXmlFixture.Encode($"<ASM name=\"big\"{attributes}><State name=\"entry\" /></ASM>");

        var root = PackedXml.DecodeRoot(data);

        root.Attributes().Should().HaveCount(201);
        root.Attributes().Skip(1).Select(a => a.Value).Distinct(ReferenceEqualityComparer.Instance).Should().ContainSingle(
            "every attribute holds the same string object");
        ResourceNameReader.ReadName(TextResourceFactory.JazzTuningType, data).Should().Be("big");
    }

    [Fact]
    public void PackedXml_DecodeRoot_RootWithMoreStringCharactersThanTheLimit_IsRefused()
    {
        var attributes = string.Concat(Enumerable.Range(0, 5).Select(i => $" a{i}=\"{new string((char)('a' + i), 20_000)}\""));
        var data = PackedXmlFixture.Encode($"<ASM name=\"big\"{attributes} />");

        var act = () => PackedXml.DecodeRoot(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*longer than*");
        ResourceNameReader.ReadName(TextResourceFactory.JazzTuningType, data).Should().BeNull();
        PackedXml.Decode(data).Attributes().Should().HaveCount(6, "the full decode has no such limit");
    }
}
