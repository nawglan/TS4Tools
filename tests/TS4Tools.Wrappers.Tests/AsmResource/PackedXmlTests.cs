using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Tests for PackedXml. Legacy reads the DATA container (DataResource.cs lines 48-72) but not a packed XML document in
/// it. The fixture writes the layout that every binary state machine of the game has; AsmRealDataTests reads the real
/// ones.
/// </summary>
public class PackedXmlTests
{
    private const string Sample = "<ASM name=\"n\" dcc=\"sage\"><Actor name=\"x\" /><State name=\"A\"><description>Two\nlines &amp; &lt;more&gt;</description><Choice value=\"a &quot;b&quot;\" /></State></ASM>";

    [Fact]
    public void Decode_GivesTheTree_WithAttributesInOrder_AndText()
    {
        var root = PackedXml.Decode(PackedXmlFixture.Encode(Sample));

        XNode.DeepEquals(root, XElement.Parse(Sample)).Should().BeTrue(root.ToString());
        root.Attributes().Select(a => a.Name.LocalName).Should().Equal("name", "dcc");
        root.Element("State")!.Element("description")!.Value.Should().Be("Two\nlines & <more>");
    }

    [Fact]
    public void DecodeToText_UsesTheLayoutOfTheGame()
    {
        string text = PackedXml.DecodeToText(PackedXmlFixture.Encode(Sample));

        text.Should().Be(
            "<?xml version=\"1.0\"?>\r\n<ASM name=\"n\" dcc=\"sage\">\r\n  <Actor name=\"x\" />\r\n  <State name=\"A\">\r\n"
            + "    <description>Two\r\nlines &amp; &lt;more&gt;</description>\r\n    <Choice value=\"a &quot;b&quot;\" />\r\n  </State>\r\n</ASM>\r\n");
        XNode.DeepEquals(XElement.Parse(text), XElement.Parse(Sample)).Should().BeTrue();
    }

    [Fact]
    public void HasDataMagic_TellsTheContainer()
    {
        PackedXml.HasDataMagic(PackedXmlFixture.Encode("<a/>")).Should().BeTrue();
        PackedXml.HasDataMagic("<a/>"u8).Should().BeFalse();
        PackedXml.HasDataMagic("DAT"u8).Should().BeFalse();
    }

    [Fact]
    public void TruncatedData_ThrowsAtEachLength_AndNeverAnotherException()
    {
        var data = PackedXmlFixture.Encode(Sample);

        for (int length = 0; length < data.Length; length++)
        {
            var act = () => PackedXml.Decode(data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>($"the data is cut at {length} of {data.Length} bytes");
        }
    }

    [Fact]
    public void DamagedOffsets_GiveAFormatError_OrATree_AndNeverAnotherException()
    {
        var data = PackedXmlFixture.Encode(Sample);
        uint[] values = [0, 1, 4, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF, 0xFFFFFFF0, (uint)data.Length];

        for (int at = 4; at + 4 <= data.Length; at += 4)
        {
            foreach (uint value in values)
            {
                var damaged = (byte[])data.Clone();
                BinaryPrimitives.WriteUInt32LittleEndian(damaged.AsSpan(at), value);
                try
                {
                    PackedXml.Decode(damaged);
                }
                catch (ResourceFormatException)
                {
                    // The expected way to refuse damaged data.
                }
            }
        }
    }

    [Fact]
    public void ANodeThatIsItsOwnChild_StopsAtTheDepthLimit()
    {
        var data = PackedXmlFixture.Encode("<a><b/></a>");
        // Rows: b at the first node row, a (the root) after it. Point the child list entry of 'a' at 'a' itself.
        var root = PackedXml.Decode(data);
        root.Elements().Should().ContainSingle();
        int found = -1;
        for (int at = 4; at + 4 <= data.Length && found < 0; at += 4)
        {
            var damaged = (byte[])data.Clone();
            // Try each relative offset that would make the tree deeper than it is.
            BinaryPrimitives.WriteInt32LittleEndian(damaged.AsSpan(at), BinaryPrimitives.ReadInt32LittleEndian(damaged.AsSpan(at)) + 12);
            try
            {
                PackedXml.Decode(damaged);
            }
            catch (ResourceFormatException ex) when (ex.Message.Contains("deeper", StringComparison.Ordinal))
            {
                found = at;
            }
            catch (ResourceFormatException)
            {
                // Another kind of damage.
            }
        }

        found.Should().BeGreaterThan(0, "one of the offsets is the child pointer of the root, and moving it by one row makes the root its own child");
    }
}
