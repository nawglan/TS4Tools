using AwesomeAssertions;
using TS4Tools.Resources;
using Xunit;

namespace TS4Tools.Wrappers.Tests.CombinedTuning;

/// <summary>
/// Tests for <see cref="CombinedTuningResource"/> (<c>_XML .bnry</c> 0x62E94D38).
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; the type is only named in
///   legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 137 (0x62E94D38 _XML .bnry).
/// - The binary form is a SimData container read like legacy
///   legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs (header lines 44-75, Structure.Parse
///   lines 211-223, Field.Parse lines 416-427, Data.Parse lines 572-593; relative offsets as in Util.cs lines 39-45).
/// - Game data (269 resources): 266 are DATA version 0x101 holding a packed XML document (schemas
///   PackedXmlDocument, PackedXmlNode, PackedXmlAttribute; 7 tables: documents, nodes, attributes, node pointer lists,
///   attribute pointer lists, string table, string bytes); 3 are plain XML text starting with &lt;combined&gt;.
///   Text nodes come before first_element in the node table; identical subtrees are shared.
/// - The decoded text matches the Sims4Studio export format (declaration, no whitespace, " /&gt;" for empty
///   elements, XmlWriter escaping). The DATA samples here are built in code by <see cref="PackedXml"/>.
/// - The wrapper keeps the original bytes, so a round trip is byte-identical in both forms.
/// </summary>
public class CombinedTuningResourceTests
{
    private static readonly ResourceKey Key = new(CombinedTuningResource.TypeId, 0, 0x1);

    /// <summary>A small combined document: a pool entry shared twice, a shared text node, and escaping.</summary>
    private static PackedXml.Built Sample()
    {
        var shared = new PackedXml.Element("T", [("x", "0")], ["15116"]);
        var root = new PackedXml.Element("combined", [],
        [
            new PackedXml.Element("g", [("s", "merged")], [shared, new PackedXml.Element("r", [("x", "0")], [])]),
            new PackedXml.Element("R", [("n", "a&b \"q\"")],
            [
                new PackedXml.Element("I", [("n", "x"), ("s", "15116")], ["a < b > c", shared, "15116"]),
                shared,
            ]),
        ]);
        return PackedXml.Build(root);
    }

    private const string SampleXml =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><combined><g s=\"merged\"><T x=\"0\">15116</T><r x=\"0\" /></g>"
        + "<R n=\"a&amp;b &quot;q&quot;\"><I n=\"x\" s=\"15116\">a &lt; b &gt; c<T x=\"0\">15116</T>15116</I>"
        + "<T x=\"0\">15116</T></R></combined>";

    [Fact]
    public void Parse_Data_ReadsContainerFactsAndRoundTrips()
    {
        var built = Sample();

        var resource = new CombinedTuningResource(Key, built.Data);

        resource.IsXml.Should().BeFalse();
        resource.IsEmpty.Should().BeFalse();
        resource.Version.Should().Be(0x101u);
        resource.TableCount.Should().Be(7);
        resource.SchemaCount.Should().Be(3);
        resource.ElementCount.Should().Be(built.ElementCount);
        resource.StringCount.Should().Be(built.StringCount);
        resource.Text.Should().BeEmpty();
        resource.Length.Should().Be(built.Data.Length);
        resource.Data.ToArray().Should().Equal(built.Data);
    }

    [Fact]
    public void ToXml_Data_DecodesPackedTree()
    {
        new CombinedTuningResource(Key, Sample().Data).ToXml().Should().Be(SampleXml);
    }

    [Fact]
    public void WriteXml_Data_StreamsSameText()
    {
        var resource = new CombinedTuningResource(Key, Sample().Data);
        using var writer = new StringWriter();

        resource.WriteXml(writer);

        writer.ToString().Should().Be(SampleXml);
    }

    [Theory]
    [InlineData("<combined><g s=\"merged\"><T x=\"0\">1</T></g></combined>")]
    [InlineData("﻿<combined />")]
    [InlineData("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<combined>\n</combined>")]
    [InlineData("  <combined\n/>")]
    public void Parse_XmlText_IsAccepted(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);

        var resource = new CombinedTuningResource(Key, data);

        resource.IsXml.Should().BeTrue();
        resource.Text.Should().Be(text.TrimStart('﻿'));
        resource.ToXml().Should().Be(resource.Text);
        resource.Version.Should().Be(0u);
        resource.TableCount.Should().Be(0);
        resource.Data.ToArray().Should().Equal(data);
    }

    [Theory]
    [InlineData("<tuning />")]
    [InlineData("<combinedx />")]
    [InlineData("<combined")]
    [InlineData("<?xml version=\"1.0\"<combined />")]
    [InlineData("hello")]
    [InlineData("DAT")]
    public void Parse_NotCombinedText_IsRefused(string text)
    {
        var act = () => new CombinedTuningResource(Key, Encoding.UTF8.GetBytes(text));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_InvalidUtf8Text_IsRefused()
    {
        byte[] data = [.. "<combined>"u8, 0xC3, 0x28, .. "</combined>"u8];

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void EmptyData_IsEmptyAndRoundTripsEmpty()
    {
        var resource = new CombinedTuningResource(Key, ReadOnlyMemory<byte>.Empty);

        resource.IsEmpty.Should().BeTrue();
        resource.IsXml.Should().BeFalse();
        resource.ToXml().Should().BeEmpty();
        resource.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Parse_BadMagic_IsRefused()
    {
        var data = Sample().Data;
        data[0] = (byte)'X';

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(0x100u)]
    [InlineData(0x102u)]
    [InlineData(0u)]
    public void Parse_UnsupportedVersion_IsRefused(uint version)
    {
        var data = Sample().Data;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), version);

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(4)]
    [InlineData(23)]
    [InlineData(100)]
    public void Parse_TruncatedData_IsRefused(int length)
    {
        var act = () => new CombinedTuningResource(Key, Sample().Data.AsMemory(0, length));

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TruncatedTail_IsRefused()
    {
        // Cut into the strings at the end: the last string loses its NUL terminator or name offsets leave the data.
        var data = Sample().Data;

        var act = () => new CombinedTuningResource(Key, data.AsMemory(0, data.Length - 1));

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(8, 0x80000000u)]    // table directory offset null
    [InlineData(8, 0x7FFFFFF0u)]    // table directory outside the data
    [InlineData(12, 4097u)]         // table count not plausible
    [InlineData(12, 400u)]          // table directory runs past the end
    [InlineData(16, 0xFFFFFF00u)]   // schema directory before the start
    [InlineData(20, 0xFFFFFFFFu)]   // schema count not plausible
    public void Parse_BadHeaderField_IsRefused(int position, uint value)
    {
        var data = Sample().Data;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(position), value);

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData(20, 0x80000000u)]   // table 0 rows null (legacy Data.Parse refuses this too)
    [InlineData(24, 0x7FFFFFFFu)]   // table 0 row count runs past the end
    [InlineData(16, 21u)]           // documents row size changed: no documents table
    [InlineData(28 + 16, 13u)]      // node table row size changed: top element not in a node table
    [InlineData(2 * 28 + 16, 12u)]  // attribute table row size changed: no attribute table
    public void Parse_BadTableEntry_IsRefused(int offsetInDirectory, uint value)
    {
        var built = Sample();
        var data = built.Data;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(built.TableDirectory + offsetInDirectory), value);

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_MissingPackedXmlSchema_IsRefused()
    {
        // Rename "PackedXmlNode" so the schema is not found.
        var data = Sample().Data;
        int at = data.AsSpan().IndexOf("PackedXmlNode"u8);
        data[at] = (byte)'Q';

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_ElementCountMismatch_IsRefused()
    {
        var built = Sample();
        var data = built.Data;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(built.DocumentRow + 8), (uint)built.ElementCount + 1);

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_StringTableOutsideData_IsRefused()
    {
        var built = Sample();
        var data = built.Data;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(built.DocumentRow + 16), 0x10000000);

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void Parse_TableSchemaOffsetNotAtSchemaEntry_IsAccepted()
    {
        // One game resource (EP01 SimulationFullBuild0) has table schema offsets that miss the schema entries.
        var built = Sample();
        var data = built.Data;
        int field = built.TableDirectory + 28 + 8;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(field),
            BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(field)) + 0x20);

        new CombinedTuningResource(Key, data).ToXml().Should().Be(SampleXml);
    }

    [Fact]
    public void ToXml_ChildPointerNotAtNodeRow_IsRefused()
    {
        var built = Sample();
        var data = built.Data;
        int entry = built.FirstChildListEntry;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(entry),
            BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry)) + 2);
        var resource = new CombinedTuningResource(Key, data);

        var act = () => resource.ToXml();

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void ToXml_CyclicTree_IsRefused()
    {
        // Point the top element's first child back at the top element: depth grows until MaxDepth.
        var built = Sample();
        var data = built.Data;
        int entry = built.TopChildListEntry;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(entry), (uint)(built.TopElement - entry));
        var resource = new CombinedTuningResource(Key, data);

        var act = () => resource.ToXml();

        act.Should().Throw<ResourceFormatException>().WithMessage("*deeper*");
    }

    [Fact]
    public void ToXml_StringIndexOutsideTable_IsRefused()
    {
        var built = Sample();
        var data = built.Data;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(built.TopElement), (uint)built.StringCount);
        var resource = new CombinedTuningResource(Key, data);

        var act = () => resource.ToXml();

        act.Should().Throw<ResourceFormatException>();
    }

    [Theory]
    [InlineData("1abc")]    // not an XML name
    [InlineData("a b")]
    [InlineData("")]        // XmlConvert.VerifyName throws ArgumentNullException for this one
    public void ToXml_InvalidElementName_IsRefused(string name)
    {
        var resource = new CombinedTuningResource(Key, PackedXml.Build(new PackedXml.Element(name, [], [])).Data);

        var act = () => resource.ToXml();

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void ToXml_EmptyAttributeName_IsRefused()
    {
        var resource = new CombinedTuningResource(Key,
            PackedXml.Build(new PackedXml.Element("combined", [("", "v")], [])).Data);

        var act = () => resource.ToXml();

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void WriteXml_SharedSubtreesThatExpandPastTheLimit_AreRefused()
    {
        // 31 nested elements that each hold the next one twice: a few kilobytes describe 2^31 elements.
        var element = new PackedXml.Element(new string('a', 64), [], []);
        for (int i = 0; i < 30; i++)
            element = new PackedXml.Element(element.Name, [], [element, element]);
        var resource = new CombinedTuningResource(Key, PackedXml.Build(element).Data);

        var act = () => resource.WriteXml(TextWriter.Null);

        act.Should().Throw<ResourceFormatException>().WithMessage("*longer than*characters*");
    }

    [Fact]
    public void WriteXml_SharedEmptyTextNodesPastTheLimit_AreRefused()
    {
        // An empty text node writes no characters. The root holds many pointers to one leaf, and the leaf holds as
        // many pointers to one empty text node: a few kilobytes of data and of output, but millions of visits. Each
        // visit counts as EmptyTextCost characters, so the count below is just past what MaxXmlChars allows.
        int pointers = (int)Math.Sqrt(CombinedTuningResource.MaxXmlChars / CombinedTuningResource.EmptyTextCost) + 1;
        var leaf = new PackedXml.Element("a", [], Enumerable.Repeat<object>(string.Empty, pointers).ToArray());
        var root = new PackedXml.Element("a", [], Enumerable.Repeat<object>(leaf, pointers).ToArray());
        var resource = new CombinedTuningResource(Key, PackedXml.Build(root).Data);

        var act = () => resource.WriteXml(TextWriter.Null);

        act.Should().Throw<ResourceFormatException>().WithMessage("*longer than*characters*");
    }

    [Fact]
    public void WriteXml_FewEmptyTextNodes_AreWrittenAsNothing()
    {
        var resource = new CombinedTuningResource(Key,
            PackedXml.Build(new PackedXml.Element("combined", [], [string.Empty, "a", string.Empty])).Data);

        resource.ToXml().Should().Be("<?xml version=\"1.0\" encoding=\"utf-8\"?><combined>a</combined>");
    }

    [Fact]
    public void Parse_SchemaNameLongerThanTheLimit_IsRefused()
    {
        // Point the first schema's name at a 300-byte string: names are limited so that a hostile resource cannot
        // make every name read scan a large part of the data.
        var data = PackedXml.Build(new PackedXml.Element("combined", [], [new string('x', 300)])).Data;
        int longString = data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(new string('x', 300)));
        int schema = 16 + (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(schema), (uint)(longString - schema));

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*schema name*longer than*");
    }

    [Fact]
    public void Parse_MoreColumnsInAllThanTheLimit_IsRefused()
    {
        // Each schema may declare 4096 columns and several schemas may share one column table, so the sum has its
        // own limit. Here the third schema raises the sum to 4 + 3 + 4096.
        var data = Sample().Data;
        int schema = 16 + (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(schema + 2 * 24 + 20), 4096);

        var act = () => new CombinedTuningResource(Key, data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*columns in all*");
    }

    [Fact]
    public void ToXml_VeryLongInvalidName_IsRefusedWithAShortMessage()
    {
        // A name has no length limit in the data; the message must not carry all of it.
        var resource = new CombinedTuningResource(Key,
            PackedXml.Build(new PackedXml.Element("1" + new string('a', 100_000), [], [])).Data);

        var act = () => resource.ToXml();

        act.Should().Throw<ResourceFormatException>().Which.Message.Length.Should().BeLessThan(400);
    }

    [Fact]
    public void ToXml_LongInvalidNameWithASurrogatePairAtTheCut_IsQuotedWithoutHalfAPair()
    {
        // The 256th and 257th UTF-16 units of the name are one character outside the BMP (U+1F600).
        var resource = new CombinedTuningResource(Key,
            PackedXml.Build(new PackedXml.Element("1" + new string('a', 254) + "\U0001F600" + "tail", [], [])).Data);

        var act = () => resource.ToXml();

        string message = act.Should().Throw<ResourceFormatException>().Which.Message;
        message.Should().Contain(new string('a', 254) + "...");
        message.Any(char.IsSurrogate).Should().BeFalse();
    }

    [Fact]
    public void ToXml_ControlCharacter_IsRefused()
    {
        var resource = new CombinedTuningResource(Key,
            PackedXml.Build(new PackedXml.Element("combined", [], ["a\u0001b"])).Data);

        var act = () => resource.ToXml();

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void ToXml_WhitespaceInAttribute_IsEscapedLikeXmlWriter()
    {
        var resource = new CombinedTuningResource(Key,
            PackedXml.Build(new PackedXml.Element("combined", [("n", "a\tb\nc\rd")], ["e\nf\rg"])).Data);

        resource.ToXml().Should().Be(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><combined n=\"a&#x9;b&#xA;c&#xD;d\">e\nf&#xD;g</combined>");
    }

    [Fact]
    public void ToXml_EmptyElement_UsesSpaceSlash()
    {
        var resource = new CombinedTuningResource(Key, PackedXml.Build(new PackedXml.Element("combined", [], [])).Data);

        resource.ToXml().Should().Be("<?xml version=\"1.0\" encoding=\"utf-8\"?><combined />");
    }

    [Fact]
    public void Registry_ResolvesTypeToFactory()
    {
        var registry = ResourceHandlerRegistry.CreateDefault();

        CombinedTuningResource.TypeId.Should().Be(0x62E94D38);
        registry.GetWrapperType(CombinedTuningResource.TypeId).Should().Be<CombinedTuningResourceFactory>();

        var data = Sample().Data;
        var resource = registry.CreateResource(Key, data, alwaysDefault: false);

        resource.Should().BeOfType<CombinedTuningResource>();
        resource.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Factory_CreateEmpty_IsEmptyResource()
    {
        var resource = new CombinedTuningResourceFactory().CreateEmpty(Key);

        resource.Should().BeOfType<CombinedTuningResource>().Which.IsEmpty.Should().BeTrue();
        resource.Data.Length.Should().Be(0);
    }

    /// <summary>
    /// Builds a packed XML DATA container with the game's layout: header, 7-entry table directory, 3 schemas with
    /// their columns, then the document row, node rows (text nodes first, elements in post-order so the root is
    /// last), attribute rows, null-terminated pointer lists, the string table and the strings.
    /// </summary>
    private static class PackedXml
    {
        /// <summary>An element; each child is an <see cref="Element"/> (shared when the same instance repeats) or a string.</summary>
        public sealed record Element(string Name, (string Name, string Value)[] Attributes, object[] Children);

        public sealed record Built(
            byte[] Data, int TableDirectory, int DocumentRow, int TopElement, int TopChildListEntry,
            int FirstChildListEntry, int ElementCount, int StringCount);

        private const uint Null = 0x80000000;

        public static Built Build(Element root)
        {
            var strings = new List<string>();
            var stringIndex = new Dictionary<string, int>(StringComparer.Ordinal);
            int Str(string s)
            {
                if (!stringIndex.TryGetValue(s, out int i))
                {
                    stringIndex[s] = i = strings.Count;
                    strings.Add(s);
                }
                return i;
            }

            var texts = new List<int>();
            var textIndex = new Dictionary<int, int>();
            var elements = new List<Element>();
            var elementIndex = new Dictionary<Element, int>(ReferenceEqualityComparer.Instance);
            void Visit(Element e)
            {
                if (elementIndex.ContainsKey(e))
                    return;
                Str(e.Name);
                foreach (var (n, v) in e.Attributes)
                {
                    Str(n);
                    Str(v);
                }
                foreach (var c in e.Children)
                {
                    if (c is Element ce)
                        Visit(ce);
                    else if (!textIndex.ContainsKey(Str((string)c)))
                    {
                        textIndex[Str((string)c)] = texts.Count;
                        texts.Add(Str((string)c));
                    }
                }
                elementIndex[e] = elements.Count;
                elements.Add(e);
            }
            Visit(root);

            int attrCount = elements.Sum(e => e.Attributes.Length);
            int childListBytes = elements.Sum(e => e.Children.Length == 0 ? 0 : 4 * (e.Children.Length + 1));
            int attrListBytes = elements.Sum(e => e.Attributes.Length == 0 ? 0 : 4 * (e.Attributes.Length + 1));
            string[] names = ["documents", "PackedXmlDocument", "PackedXmlNode", "PackedXmlAttribute",
                "first_element", "top_element", "element_count", "string_table", "text", "attrs", "children",
                "name", "value"];

            const int tableDir = 0x20;
            int schemaDir = tableDir + 7 * 28;
            int docCols = schemaDir + 3 * 24;
            int nodeCols = docCols + 4 * 20;
            int attrCols = nodeCols + 3 * 20;
            int docRow = attrCols + 2 * 20;
            int nodes = docRow + 20;
            int nodeCount = texts.Count + elements.Count;
            int attrRows = nodes + 12 * nodeCount;
            int childLists = attrRows + 8 * attrCount;
            int attrLists = childLists + childListBytes;
            int stringTable = attrLists + attrListBytes;
            int stringBytes = stringTable + 4 * strings.Count;
            var encoded = strings.Select(Encoding.UTF8.GetBytes).ToList();
            int nameBytes = stringBytes + encoded.Sum(b => b.Length + 1);
            int total = nameBytes + names.Sum(n => n.Length + 1);
            var d = new byte[total];

            void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(at), v);
            void Rel(int at, int target) => U32(at, (uint)(target - at));
            var nameAt = new Dictionary<string, int>();
            int np = nameBytes;
            foreach (var n in names)
            {
                nameAt[n] = np;
                Encoding.ASCII.GetBytes(n).CopyTo(d, np);
                np += n.Length + 1;
            }
            int stringPos = stringBytes;
            for (int i = 0; i < encoded.Count; i++)
            {
                Rel(stringTable + 4 * i, stringPos);
                encoded[i].CopyTo(d, stringPos);
                stringPos += encoded[i].Length + 1;
            }

            // Header. Source: DataResource.cs lines 44-75.
            "DATA"u8.CopyTo(d);
            U32(4, 0x101);
            Rel(8, tableDir);
            U32(12, 7);
            Rel(16, schemaDir);
            U32(20, 3);

            // Schemas and columns.
            void Schema(int i, string name, uint size, int cols, (string Name, uint Type, uint Offset)[] columns)
            {
                int p = schemaDir + 24 * i;
                Rel(p, nameAt[name]);
                U32(p + 12, size);
                Rel(p + 16, cols);
                U32(p + 20, (uint)columns.Length);
                for (int c = 0; c < columns.Length; c++)
                {
                    int cp = cols + 20 * c;
                    Rel(cp, nameAt[columns[c].Name]);
                    U32(cp + 8, columns[c].Type);
                    U32(cp + 12, columns[c].Offset);
                    U32(cp + 16, Null);
                }
            }
            Schema(0, "PackedXmlDocument", 20, docCols,
                [("element_count", 7, 8), ("first_element", 13, 0), ("top_element", 13, 4), ("string_table", 14, 12)]);
            Schema(1, "PackedXmlNode", 12, nodeCols, [("children", 13, 8), ("text", 7, 0), ("attrs", 13, 4)]);
            Schema(2, "PackedXmlAttribute", 8, attrCols, [("value", 7, 4), ("name", 7, 0)]);

            // Tables: name, hash, schema, type, row size, rows, row count.
            void Table(int i, string? name, int schema, uint type, uint rowSize, int rows, int rowCount)
            {
                int p = tableDir + 28 * i;
                if (name is null)
                    U32(p, Null);
                else
                    Rel(p, nameAt.TryGetValue(name, out int at) ? at : nameBytes - 1); // "" -> a NUL byte
                if (schema < 0)
                    U32(p + 8, Null);
                else
                    Rel(p + 8, schemaDir + 24 * schema);
                U32(p + 12, type);
                U32(p + 16, rowSize);
                Rel(p + 20, rows);
                U32(p + 24, (uint)rowCount);
            }
            Table(0, "documents", 0, 13, 20, docRow, 1);
            Table(1, "", 1, 13, 12, nodes, nodeCount);
            Table(2, "", 2, 13, 8, attrRows, attrCount);
            Table(3, "", -1, 13, 4, childLists, childListBytes / 4);
            Table(4, "", -1, 13, 4, attrLists, attrListBytes / 4);
            Table(5, "", -1, 11, 4, stringTable, strings.Count);
            Table(6, null, -1, 1, 1, stringBytes, nameBytes - stringBytes);

            int NodeAt(object child) => child is Element e
                ? nodes + 12 * (texts.Count + elementIndex[e])
                : nodes + 12 * textIndex[Str((string)child)];

            for (int t = 0; t < texts.Count; t++)
            {
                U32(nodes + 12 * t, (uint)texts[t]);
                U32(nodes + 12 * t + 4, Null);
                U32(nodes + 12 * t + 8, Null);
            }
            int attrRow = attrRows, childList = childLists, attrList = attrLists;
            int topChildListEntry = -1, firstChildListEntry = -1;
            foreach (var e in elements)
            {
                int p = NodeAt(e);
                U32(p, (uint)Str(e.Name));
                if (e.Attributes.Length == 0)
                    U32(p + 4, Null);
                else
                {
                    Rel(p + 4, attrList);
                    foreach (var (n, v) in e.Attributes)
                    {
                        U32(attrRow, (uint)Str(n));
                        U32(attrRow + 4, (uint)Str(v));
                        Rel(attrList, attrRow);
                        attrRow += 8;
                        attrList += 4;
                    }
                    U32(attrList, Null);
                    attrList += 4;
                }
                if (e.Children.Length == 0)
                    U32(p + 8, Null);
                else
                {
                    Rel(p + 8, childList);
                    if (firstChildListEntry < 0)
                        firstChildListEntry = childList;
                    if (ReferenceEquals(e, root))
                        topChildListEntry = childList;
                    foreach (var c in e.Children)
                    {
                        Rel(childList, NodeAt(c));
                        childList += 4;
                    }
                    U32(childList, Null);
                    childList += 4;
                }
            }

            int top = NodeAt(root);
            Rel(docRow, nodes + 12 * texts.Count);
            Rel(docRow + 4, top);
            U32(docRow + 8, (uint)elements.Count);
            Rel(docRow + 12, stringTable);
            U32(docRow + 16, (uint)strings.Count);

            return new Built(d, tableDir, docRow, top, topChildListEntry, firstChildListEntry, elements.Count,
                strings.Count);
        }
    }
}
