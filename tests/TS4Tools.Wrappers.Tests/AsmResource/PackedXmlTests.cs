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

    // Review round 4 of #294: two bounds of work and output for a crafted document.

    private const uint NullOffset = 0x80000000;

    /// <summary>
    /// A DATA container with <paramref name="schemaCount"/> structures, all named <c>PackedXmlNode</c>, that share one
    /// field table of <paramref name="fieldCount"/> fields. With <paramref name="nodeFields"/> the first three are the
    /// fields of a node (text, attrs, children); the others have a name that the reader does not use.
    /// </summary>
    private static byte[] StructuresSharingAFieldTable(int schemaCount, int fieldCount, bool nodeFields = false)
    {
        const int header = 28, schemaSize = 24, columnSize = 20;
        int schemas = header;
        int name = schemas + schemaCount * schemaSize;
        int fields = name + 16;
        int fieldName = fields + fieldCount * columnSize;
        var data = new byte[fieldName + 40];
        void I32(int at, int value) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(at), value);
        "DATA"u8.CopyTo(data);
        I32(4, 0x101);
        I32(8, header - 8);                     // table list (no table), relative to its own position
        I32(12, 0);
        I32(16, schemas - 16);
        I32(20, schemaCount);
        I32(24, -1);
        for (int i = 0; i < schemaCount; i++)
        {
            int schema = schemas + i * schemaSize;
            I32(schema, name - schema);
            I32(schema + 12, 12);                // size
            I32(schema + 16, fields - (schema + 16));
            I32(schema + 20, fieldCount);
        }
        "PackedXmlNode\0"u8.CopyTo(data.AsSpan(name));
        for (int i = 0; i < fieldCount; i++)
        {
            int column = fields + i * columnSize;
            int target = nodeFields && i < 3 ? fieldName + 8 * (i + 1) : fieldName;
            I32(column, target - column);
            I32(column + 12, 4 * i);             // offset in the row
            I32(column + 16, unchecked((int)NullOffset));
        }
        "other\0"u8.CopyTo(data.AsSpan(fieldName));
        "text\0"u8.CopyTo(data.AsSpan(fieldName + 8));
        "attrs\0"u8.CopyTo(data.AsSpan(fieldName + 16));
        "children\0"u8.CopyTo(data.AsSpan(fieldName + 24));
        return data;
    }

    [Fact]
    public void Decode_AKnownStructureTwice_IsRefused()
    {
        var data = StructuresSharingAFieldTable(schemaCount: 2, fieldCount: 3, nodeFields: true);

        FluentActions.Invoking(() => PackedXml.Decode(data)).Should().Throw<ResourceFormatException>().WithMessage("*more than once*");
    }

    [Fact]
    public void Decode_AKnownStructureWithMoreFieldsThanTheLimit_IsRefused()
    {
        var data = StructuresSharingAFieldTable(schemaCount: 1, fieldCount: PackedXml.MaxFields + 1);

        FluentActions.Invoking(() => PackedXml.Decode(data)).Should().Throw<ResourceFormatException>().WithMessage("*fields*");
    }

    [Fact]
    public void Decode_ManyStructuresSharingALargeFieldTable_IsRefusedQuickly()
    {
        // Each structure walked the whole field table: 2,000 x 50,000 fields, about a billion comparisons for a
        // document of 1 MB. The data is 1 MB, so the code without the fix allocates little and only takes time.
        var data = StructuresSharingAFieldTable(schemaCount: 2000, fieldCount: 50_000, nodeFields: true);

        var watch = Stopwatch.StartNew();
        FluentActions.Invoking(() => PackedXml.Decode(data)).Should().Throw<ResourceFormatException>();
        FluentActions.Invoking(() => PackedXml.DecodeRoot(data)).Should().Throw<ResourceFormatException>();
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2), "the refusal comes at the first structure");
    }

    private static long Allocated(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Fact]
    public void Decode_OneLongAttributeValueAtManyNodes_IsRefused()
    {
        // 1,500 elements use one value of 4,000 quotes: 36 million characters of XML with its escapes, from about 46 KB
        // of data. The code without the fix writes all of it (about 70 MB as a string, more while it grows).
        var value = new string('"', 4000);
        var children = string.Concat(Enumerable.Repeat($"<S a=\"{System.Security.SecurityElement.Escape(value)}\" />", 1500));
        var data = PackedXmlFixture.Encode($"<ASM name=\"n\">{children}</ASM>");

        long allocated = Allocated(() => FluentActions.Invoking(() => PackedXml.DecodeToText(data)).Should()
            .Throw<ResourceFormatException>().WithMessage("*characters of XML*"));
        allocated.Should().BeLessThan(40L * 1024 * 1024);
        FluentActions.Invoking(() => PackedXml.Decode(data)).Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Decode_OneLongTextAtManyNodes_IsRefused()
    {
        // 2,000 elements hold one text of 15,000 characters: 30 million characters of XML from about 80 KB of data.
        var text = new string('a', 15_000);
        var children = string.Concat(Enumerable.Repeat($"<S>{text}</S>", 2000));
        var data = PackedXmlFixture.Encode($"<ASM name=\"n\">{children}</ASM>");

        long allocated = Allocated(() => FluentActions.Invoking(() => PackedXml.DecodeToText(data)).Should()
            .Throw<ResourceFormatException>().WithMessage("*characters of XML*"));
        allocated.Should().BeLessThan(40L * 1024 * 1024);
    }

    // Review round 5 of #294.

    [Fact]
    public void Decode_ATreeWhoseTextPassesTheFlatOutputLimit_IsRefused()
    {
        // Each element writes its name of 2,000 characters twice: 4,500 elements give about 18.1 million characters,
        // above the flat limit of 16 Mi. The data has about 76 KB, and the limit of round 4 (64 characters for each
        // byte plus 16 Mi) took the document. 4,000 elements stay below the limit.
        string name = new('e', 2000);
        byte[] Document(int elements) =>
            PackedXmlFixture.Encode($"<ASM name=\"n\">{string.Concat(Enumerable.Repeat($"<{name} />", elements))}</ASM>");

        FluentActions.Invoking(() => PackedXml.Decode(Document(4500))).Should().Throw<ResourceFormatException>()
            .WithMessage($"*more than {PackedXml.MaxOutputCharacters} characters of XML*");
        PackedXml.Decode(Document(4000)).Elements().Should().HaveCount(4000);
    }

    [Fact]
    public void Decode_SharedElementsWithMoreNodesThanTheLimit_AreRefused()
    {
        // One element with 256 attributes, listed 62 times by one element that its parent lists 64 times: 64 x 62 x 257
        // = 1,019,776 nodes in the leaves (each leaf and its attributes) from a few KB of data, and 8 million characters
        // of XML, below the output limit. AsmDocument.Parse needs about 230 bytes for each attribute of such a tree.
        // 61 copies stay below the limit: 61 x 62 x 257 = 971,974 nodes in the leaves, 972,037 with the 61 middle
        // elements, the root and its attribute.
        string attributes = string.Concat(Enumerable.Range(0, 256).Select(i => $" a{i}=\"\""));
        byte[] Document(int copies)
        {
            var leaf = XElement.Parse($"<L{attributes} />");
            leaf.AddAnnotation(new PackedXmlFixture.Repeat(62));
            var middle = new XElement("M", leaf);
            middle.AddAnnotation(new PackedXmlFixture.Repeat(copies));
            return PackedXmlFixture.Encode(new XElement("ASM", new XAttribute("name", "n"), middle));
        }

        FluentActions.Invoking(() => PackedXml.Decode(Document(64))).Should().Throw<ResourceFormatException>()
            .WithMessage($"*more than {PackedXml.MaxNodes} nodes*");
        PackedXml.Decode(Document(61)).Elements().Should().HaveCount(61);
    }

    [Fact]
    public void Decode_AnElementWithMoreAttributesThanTheLimit_IsRefusedAtOnce()
    {
        // XElement looks for a duplicate at each added attribute: 12,000 names on one element were 72 million
        // comparisons, and elements that share the list multiplied that.
        var attributes = string.Concat(Enumerable.Range(0, 12_000).Select(i => $" a{i}=\"v\""));
        var data = PackedXmlFixture.Encode($"<ASM name=\"n\"><S{attributes} /></ASM>");

        var watch = Stopwatch.StartNew();
        FluentActions.Invoking(() => PackedXml.Decode(data)).Should().Throw<ResourceFormatException>().WithMessage($"*more than {PackedXml.MaxAttributes} attributes*");
        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));

        var atTheLimit = string.Concat(Enumerable.Range(0, PackedXml.MaxAttributes).Select(i => $" a{i}=\"v\""));
        PackedXml.Decode(PackedXmlFixture.Encode($"<ASM name=\"n\"><S{atTheLimit} /></ASM>")).Element("S")!.Attributes()
            .Should().HaveCount(PackedXml.MaxAttributes);
    }

    [Fact]
    public void Decode_AStringTableOfManyEmptyStrings_MakesNoEntryForEach()
    {
        // A table of 1,000,000 pointers at distinct zero bytes made one cache entry for each empty string (about
        // 50 MB of dictionary). An empty string now needs no entry.
        const int entries = 1_000_000;
        var valid = PackedXmlFixture.Encode("<ASM name=\"n\"><State name=\"entry\" /></ASM>");
        var data = new byte[(valid.Length + 3) / 4 * 4 + 4 * entries + entries];
        valid.CopyTo(data, 0);
        int table = (valid.Length + 3) / 4 * 4;
        int zeros = table + 4 * entries;
        for (int i = 0; i < entries; i++)
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(table + 4 * i), zeros + i - (table + 4 * i));

        // Point the string table of the document row at the table of empty strings.
        const int stringTableAt = PackedXmlFixture.DocumentRowAt + PackedXmlFixture.StringTableField;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(stringTableAt), table - stringTableAt);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(stringTableAt + 4), entries);

        // Every name of the tree is now empty, so the decode is refused after the table is read: XElement refuses an
        // empty name with an ArgumentException.
        long allocated = Allocated(() => FluentActions.Invoking(() => PackedXml.Decode(data)).Should()
            .Throw<ResourceFormatException>().WithMessage("packed XML has a value that XML cannot hold"));
        allocated.Should().BeLessThan(16L * 1024 * 1024, "the table of a million string references is 8 MB, and nothing else grows with it");
    }
}
