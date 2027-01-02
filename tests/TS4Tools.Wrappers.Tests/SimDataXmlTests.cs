using AwesomeAssertions;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Wrappers.Tests;

/// <summary>
/// Tests of the conversion of SimData XML (the form that Sims 4 Studio exports) to the binary form of the game.
/// </summary>
public class SimDataXmlTests
{
    internal const string SampleXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <SimData version="0x00000101" u="0x00000000">
          <Instances>
            <I name="sample" schema="Sample" type="Object">
              <T name="label">Hi</T>
              <L name="numbers">
                <T type="Int64">5</T>
                <T type="Int64">-1</T>
              </L>
              <V name="pick" variant="0x00000010" schema="Flags">
                <T name="a">1</T>
                <T name="b">0</T>
                <T name="c">1</T>
              </V>
              <T name="size">0.1</T>
            </I>
          </Instances>
          <Schemas>
            <Schema name="Sample" schema_hash="0x11111111">
              <Columns>
                <Column name="label" type="String" flags="0x00000000"/>
                <Column name="numbers" type="Vector" flags="0x00000000"/>
                <Column name="pick" type="Variant" flags="0x00000000"/>
                <Column name="size" type="Single" flags="0x00000000"/>
              </Columns>
            </Schema>
            <Schema name="Flags" schema_hash="0x22222222">
              <Columns>
                <Column name="a" type="Boolean" flags="0x00000000"/>
                <Column name="b" type="Boolean" flags="0x00000000"/>
                <Column name="c" type="Boolean" flags="0x00000000"/>
              </Columns>
            </Schema>
          </Schemas>
        </SimData>
        """;

    internal const string SampleHex =
        "44415441010100001800000004000000E0000000020000000000000000000000" +
        "B7010000FF98DA23C80000000D000000180000006C0000000100000000000080" +
        "C59D1C81C40000000D00000003000000700000000100000000000080C59D1C81" +
        "000000800100000001000000640000000300000000000080C59D1C8100000080" +
        "0800000008000000580000000200000000000000000000000000000000000000" +
        "300000003C000000020000001400000010000000CDCCCC3D0000000000000000" +
        "0100010000000000000000000000000048690000000000000000000000000000" +
        "0500000000000000FFFFFFFFFFFFFFFFD4000000FF98DA231111111118000000" +
        "2000000004000000C900000032F6CD6822222222030000005800000003000000" +
        "9F000000729FFE230A00000014000000000000807E0000006D0864660E000000" +
        "0400000000000080720000006633E780150000000C0000000000008050000000" +
        "7D7A86E10B00000000000000000000805F0000007C5D0C050000000002000000" +
        "00000080490000007D5D0C05000000000100000000000080330000007E5D0C05" +
        "0000000000000000000000806C6162656C006E756D62657273007069636B0073" +
        "697A650053616D706C6500610062006300466C6167730073616D706C6500";

    // A checkout on Windows can turn the line ends of this file into \r\n. The bytes must not depend on that.
    private static string Sample => SampleXml.ReplaceLineEndings("\n");

    private static byte[] ToBinary(string xml) => SimDataXml.FromXml(Encoding.UTF8.GetBytes(xml));

    [Fact]
    public void FromXml_Sample_GivesTheGameLayout()
    {
        ToBinary(Sample).Should().Equal(Convert.FromHexString(SampleHex));
    }

    [Theory]
    [InlineData("Boolean", "1", "01")]
    [InlineData("Int8", "-1", "FF")]
    [InlineData("UInt8", "200", "C8")]
    [InlineData("Int16", "-2", "FEFF")]
    [InlineData("UInt16", "65535", "FFFF")]
    [InlineData("Int32", "-3", "FDFFFFFF")]
    [InlineData("UInt32", "4", "04000000")]
    [InlineData("Int64", "-1", "FFFFFFFFFFFFFFFF")]
    [InlineData("UInt64", "1", "0100000000000000")]
    [InlineData("TableSetReference", "258", "0201000000000000")]
    [InlineData("LocalizationKey", "0x4CAF0020", "2000AF4C")]
    [InlineData("Single", "0.5", "0000003F")]
    [InlineData("Float2", "1,2", "0000803F00000040")]
    [InlineData("Float3", "1,2,0.5", "0000803F000000400000003F")]
    [InlineData("Float4", "1,2,0.5,0", "0000803F000000400000003F00000000")]
    [InlineData("ResourceKey", "00B2D882-00000001-0000000000000002", "020000000000000082D8B20001000000")]
    public void FromXml_EachType_StoresTheValue(string type, string text, string rowHex)
    {
        var xml = $"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="one" schema="S" type="Object">
                  <T name="x">{text}</T>
                </I>
              </Instances>
              <Schemas>
                <Schema name="S" schema_hash="0x00000001">
                  <Columns>
                    <Column name="x" type="{type}" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """;

        var data = ToBinary(xml);

        // The first entry of the table list is at 32. Its row offset is at 52, relative to its own position.
        var rows = 52 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(52));
        var expected = Convert.FromHexString(rowHex);
        data.AsSpan(rows, expected.Length).ToArray().Should().Equal(expected);
    }

    [Fact]
    public void FromXml_CommaCulture_ReadsThePoint()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            ToBinary(Sample).Should().Equal(Convert.FromHexString(SampleHex));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void FromXml_Utf16OrBom_GivesTheSameBytes()
    {
        var expected = Convert.FromHexString(SampleHex);
        byte[] utf8 = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Sample)];
        var utf16Text = Sample.Replace("encoding=\"utf-8\"", "encoding=\"utf-16\"", StringComparison.Ordinal);
        byte[] utf16 = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(utf16Text)];

        SimDataXml.FromXml(utf8).Should().Equal(expected);
        SimDataXml.FromXml(utf16).Should().Equal(expected);
    }

    [Theory]
    [InlineData(">5<", ">abc<", "'abc'")]
    [InlineData(">5<", ">abc<", "Int64")]
    [InlineData("name=\"a\">1<", "name=\"a\">2<", "Boolean")]
    [InlineData("<T name=\"size\">0.1</T>", "", "size")]
    [InlineData("name=\"size\">", "name=\"sise\">", "sise")]
    [InlineData("<T type=\"Int64\">-1</T>", "<T type=\"Int32\">-1</T>", "one type")]
    [InlineData("schema=\"Flags\"", "schema=\"None\"", "None")]
    [InlineData("type=\"Single\"", "type=\"Double\"", "Double")]
    public void FromXml_BadInput_NamesTheLine(string oldText, string newText, string part)
    {
        Sample.Split(oldText).Should().HaveCount(2, "the text to replace must occur once");
        var xml = Sample.Replace(oldText, newText, StringComparison.Ordinal);

        var act = () => ToBinary(xml);

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        message.Should().Contain(part);
        message.Should().MatchRegex(@"line \d+");
    }

    [Theory]
    [InlineData("<I/>")]
    [InlineData("")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\"><Instances>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE SimData [<!ENTITY x \"y\">]><SimData/>")]
    public void FromXml_NotSimData_Throws(string xml)
    {
        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void FromXml_TooDeep_Throws()
    {
        // 64 variants that hold an object, and one without a value inside them: 65 nested levels.
        const int Levels = 64;
        var nested = new StringBuilder();
        for (var i = 0; i < Levels; i++)
        {
            nested.Append("<V name=\"v\" variant=\"0x00000001\" schema=\"N\">");
        }

        nested.Append("<V name=\"v\" variant=\"0x00000001\"/>");
        for (var i = 0; i < Levels; i++)
        {
            nested.Append("</V>");
        }

        var xml = $"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="deep" schema="R" type="Object">{nested}</I>
              </Instances>
              <Schemas>
                <Schema name="R" schema_hash="0x00000002">
                  <Columns>
                    <Column name="v" type="Variant" flags="0x00000000"/>
                  </Columns>
                </Schema>
                <Schema name="N" schema_hash="0x00000001">
                  <Columns>
                    <Column name="v" type="Variant" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """;

        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>().WithMessage("*64*");
    }

    [Fact]
    public void FromXml_WideRowsInAVector_StopsAtTheByteLimit()
    {
        // 1,000 ResourceKey columns give a row of 16,000 bytes. 7,000 empty items would need 112,000,000 bytes,
        // more than the limit of 104,857,600. The XML is about 300 KB. The limit must stop the conversion before the
        // rows are added, so the message is not the one about the missing columns of the first item.
        var columns = new StringBuilder();
        for (var i = 0; i < 1_000; i++)
        {
            columns.Append(CultureInfo.InvariantCulture, $"<Column name=\"k{i}\" type=\"ResourceKey\" flags=\"0x00000000\"/>");
        }

        var items = new StringBuilder();
        for (var i = 0; i < 7_000; i++)
        {
            items.Append("\n<U type=\"Object\" schema=\"Big\"/>");
        }

        var xml = $"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="wide" schema="List" type="Object">
                  <L name="items">{items}</L>
                </I>
              </Instances>
              <Schemas>
                <Schema name="List" schema_hash="0x00000001">
                  <Columns>
                    <Column name="items" type="Vector" flags="0x00000000"/>
                  </Columns>
                </Schema>
                <Schema name="Big" schema_hash="0x00000002">
                  <Columns>{columns}</Columns>
                </Schema>
              </Schemas>
            </SimData>
            """;

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var act = () => ToBinary(xml);

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        // The vector is on line 4 and each item on a line of its own: the check of the vector stopped it.
        message.Should().Be("The element on line 4 makes the SimData larger than the limit of 104,857,600 bytes.");
        allocated.Should().BeLessThan(32L * 1024 * 1024);
    }

    private static byte[] SampleData => Convert.FromHexString(SampleHex);

    [Theory]
    [InlineData("")]
    [InlineData("de-DE")]
    public void ToXml_Sample_GivesTheS4sForm(string cultureName)
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);
            var xml = SimDataXml.ToXml(SampleData);

            // UTF-8 with no byte order mark, \n line ends and one line end at the end, as Sims 4 Studio writes it.
            xml[0].Should().Be((byte)'<');
            Encoding.UTF8.GetString(xml).Should().Be(Sample + "\n");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void TryToExactXml_Sample_IsTrue()
    {
        SimDataXml.TryToExactXml(SampleData, out var xml).Should().BeTrue();

        Encoding.UTF8.GetString(xml!).Should().Be(Sample + "\n");
        SimDataXml.FromXml(xml).Should().Equal(SampleData);
    }

    [Theory]
    [InlineData("  a ", "  a ")]
    [InlineData("a\nb", "a\nb")]
    [InlineData("a\r\nb", "a&#xD;\nb")]
    [InlineData("<&>\"", "&lt;&amp;&gt;\"")]
    [InlineData("\u00E9", "\u00E9")]
    public void TryToExactXml_Text_ComesBack(string text, string xmlText)
    {
        var xml = Sample.Replace(">Hi<", $">{xmlText}<", StringComparison.Ordinal);
        var data = ToBinary(xml);
        byte[] stored = [.. Encoding.UTF8.GetBytes(text), 0];
        data.AsSpan().IndexOf(stored).Should().BePositive("the XML must give the text");

        SimDataXml.TryToExactXml(data, out var result).Should().BeTrue();

        Encoding.UTF8.GetString(result!).Should().Be(xml + "\n");
        SimDataXml.FromXml(result).Should().Equal(data);
    }

    [Fact]
    public void TryToExactXml_TextThatXmlCannotHold_IsRefused()
    {
        // The text "Hi" of the column label, with the H changed to the control character 0x01.
        var data = SampleData;
        var text = data.AsSpan().IndexOf("Hi\0"u8);
        data[text] = 0x01;

        SimDataXml.TryToExactXml(data, out var xml).Should().BeFalse();
        xml.Should().BeNull();
        var act = () => SimDataXml.ToXml(data);
        act.Should().Throw<ResourceFormatException>();
    }

    [Fact]
    public void FromXml_SchemaWithNoColumns_IsRefused()
    {
        // A row of a schema with no columns has no bytes, so nothing tells such rows or tables apart. 860,000 such
        // objects took 188 bytes of binary and gave 32 MiB of XML.
        var xml = Document(
            [("one", new Obj("S", [("v", new Vec([new Obj("E", []), new Obj("E", [])]))]))],
            [new SchemaDef("S", 1, [("v", "Vector")]), new SchemaDef("E", 2, [])]);

        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>()
            .WithMessage("The schema 'E' on line 17 has no columns.*");
    }

    [Fact]
    public void ToXml_TableWithRowsOfNoBytes_IsRefused()
    {
        // The sample, with the schema Flags and its table changed to rows of no bytes and no columns.
        var data = SampleData;
        var schemaList = 16 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(16));
        var tableCount = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        var flags = -1;
        for (var i = 0; i < 2; i++)
        {
            var entry = schemaList + (24 * i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry + 8)) == 0x22222222)
            {
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry + 12), 0);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry + 20), 0);
                flags = entry;
            }
        }

        for (var i = 0; i < tableCount; i++)
        {
            var entry = 32 + (28 * i);
            var schema = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry + 8));
            if (schema != 0x80000000 && entry + 8 + (int)schema == flags)
            {
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry + 16), 0);
            }
        }

        var act = () => SimDataXml.ToXml(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*rows of no bytes*");
        SimDataXml.TryToExactXml(data, out var result).Should().BeFalse();
        result.Should().BeNull();
    }

    [Fact]
    public void TryToExactXml_DamagedData_IsFalse()
    {
        var sample = SampleData;
        var damaged = new List<(string Name, byte[] Data)> { ("empty", []) };
        for (var length = 1; length < sample.Length; length++)
        {
            damaged.Add(($"cut to {length} bytes", sample[..length]));
        }

        var tableCount = SampleData;
        BinaryPrimitives.WriteInt32LittleEndian(tableCount.AsSpan(12), 0x7FFFFFFF);
        damaged.Add(("table count 0x7FFFFFFF", tableCount));

        // The column pick (a Variant at position 12 of the instance row) points to the instance row itself, so the
        // object holds itself without end. The entry of the first table holds the offset of its rows at 52.
        var loop = SampleData;
        var row = 52 + BinaryPrimitives.ReadInt32LittleEndian(loop.AsSpan(52));
        BinaryPrimitives.WriteInt32LittleEndian(loop.AsSpan(row + 12), -12);
        damaged.Add(("variant that holds its own object", loop));

        foreach (var (name, data) in damaged)
        {
            SimDataXml.TryToExactXml(data, out var xml).Should().BeFalse(name);
            xml.Should().BeNull(name);
            var act = () => SimDataXml.ToXml(data);
            act.Should().Throw<ResourceFormatException>(name);
        }
    }

    [Fact]
    public void TryToExactXml_RandomDamage_NeverThrows()
    {
        var sample = SampleData;
        var random = new Random(20261217);
        var exact = 0;
        for (var i = 0; i < 5_000; i++)
        {
            var data = (byte[])sample.Clone();
            var changes = random.Next(1, 5);
            for (var j = 0; j < changes; j++)
            {
                data[random.Next(data.Length)] = (byte)random.Next(256);
            }

            if (SimDataXml.TryToExactXml(data, out var xml))
            {
                SimDataXml.FromXml(xml).Should().Equal(data);
                exact++;
            }
        }

        // Some changes hit a value, and the result is still SimData that comes back exactly.
        exact.Should().BePositive();
    }

    // ---- The XML form that ToXml writes, built in tests (duel review round 1) ----

    /// <summary>A value of a SimData document, written in the exact form that <see cref="SimDataXml.ToXml"/> gives.</summary>
    private abstract record Value(string Type);

    private sealed record Number(string NumberType, string Text) : Value(NumberType);

    private sealed record Obj(string Schema, List<(string Name, Value Value)> Columns) : Value("Object");

    private sealed record Vec(List<Value> Items) : Value("Vector");

    private sealed record Var(uint Variant, Value? Content) : Value("Variant");

    private sealed record SchemaDef(string Name, uint Hash, List<(string Name, string Type)> Columns);

    private static string Document(List<(string Name, Obj Value)> instances, List<SchemaDef> schemas)
    {
        var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<SimData version=\"0x00000101\" u=\"0x00000000\">\n");
        if (instances.Count == 0)
        {
            xml.Append("  <Instances/>\n");
        }
        else
        {
            xml.Append("  <Instances>\n");
            foreach (var (name, value) in instances)
            {
                xml.Append(CultureInfo.InvariantCulture, $"    <I name=\"{name}\" schema=\"{value.Schema}\" type=\"Object\"");
                Columns(xml, value, 0, "I");
            }

            xml.Append("  </Instances>\n");
        }

        xml.Append("  <Schemas>\n");
        foreach (var schema in schemas)
        {
            xml.Append(CultureInfo.InvariantCulture, $"    <Schema name=\"{schema.Name}\" schema_hash=\"0x{schema.Hash:X8}\">\n      <Columns>\n");
            foreach (var (name, type) in schema.Columns)
            {
                xml.Append(CultureInfo.InvariantCulture, $"        <Column name=\"{name}\" type=\"{type}\" flags=\"0x00000000\"/>\n");
            }

            xml.Append("      </Columns>\n    </Schema>\n");
        }

        xml.Append("  </Schemas>\n</SimData>\n");
        return xml.ToString();
    }

    private static string Indent(int depth) => new(' ', 2 * (depth + 2));

    private static void Columns(StringBuilder xml, Obj value, int depth, string tag)
    {
        if (value.Columns.Count == 0)
        {
            xml.Append("/>\n");
            return;
        }

        xml.Append(">\n");
        foreach (var (name, column) in value.Columns)
        {
            Write(xml, column, depth + 1, name);
        }

        xml.Append(Indent(depth)).Append("</").Append(tag).Append(">\n");
    }

    private static void Write(StringBuilder xml, Value value, int depth, string? name)
    {
        var tag = value switch { Obj => "U", Vec => "L", Var => "V", _ => "T" };
        xml.Append(Indent(depth)).Append('<').Append(tag);
        xml.Append(name is not null ? $" name=\"{name}\"" : $" type=\"{value.Type}\"");
        switch (value)
        {
            case Obj obj:
                xml.Append(CultureInfo.InvariantCulture, $" schema=\"{obj.Schema}\"");
                Columns(xml, obj, depth, "U");
                break;
            case Vec { Items.Count: 0 }:
                xml.Append("/>\n");
                break;
            case Vec vec:
                xml.Append(">\n");
                foreach (var item in vec.Items)
                {
                    Write(xml, item, depth + 1, null);
                }

                xml.Append(Indent(depth)).Append("</L>\n");
                break;
            case Var { Content: null } variant:
                xml.Append(CultureInfo.InvariantCulture, $" variant=\"0x{variant.Variant:X8}\"/>\n");
                break;
            case Var { Content: Obj obj } variant:
                xml.Append(CultureInfo.InvariantCulture, $" variant=\"0x{variant.Variant:X8}\" schema=\"{obj.Schema}\"");
                Columns(xml, obj, depth, "V");
                break;
            case Var variant:
                xml.Append(CultureInfo.InvariantCulture, $" variant=\"0x{variant.Variant:X8}\">\n");
                Write(xml, variant.Content!, depth + 1, null);
                xml.Append(Indent(depth)).Append("</V>\n");
                break;
            case Number { Text.Length: 0 }:
                xml.Append("/>\n");
                break;
            case Number number:
                xml.Append('>').Append(number.Text).Append("</T>\n");
                break;
        }
    }

    private static Number Int32Value(int value) => new("Int32", value.ToString(CultureInfo.InvariantCulture));

    private static void ShouldComeBack(string xml)
    {
        var data = ToBinary(xml);
        Encoding.UTF8.GetString(SimDataXml.ToXml(data)).Should().Be(xml);
        SimDataXml.TryToExactXml(data, out var exact).Should().BeTrue();
        Encoding.UTF8.GetString(exact!).Should().Be(xml);

        // TryToExactXml skips the check of the structure, but pack runs FromXml with it on the same text.
        SimDataXml.FromXml(exact).Should().Equal(data);
    }

    [Fact]
    public void FromXml_VectorOfVectorsOfVectors_KeepsEveryCount()
    {
        // The items of the inner vectors are rows of the Vector table, which also holds the slot of each middle
        // vector. 2 x 10 x 8 bytes of rows pass the first 64 bytes of the table and its doublings.
        var outer = new Vec([]);
        for (var i = 0; i < 2; i++)
        {
            var middle = new Vec([]);
            for (var j = 0; j < 10; j++)
            {
                middle.Items.Add(new Vec([Int32Value((i * 100) + j), Int32Value(-j)]));
            }

            outer.Items.Add(middle);
        }

        ShouldComeBack(Document(
            [("deep", new Obj("Root", [("v", outer)]))],
            [new SchemaDef("Root", 1, [("v", "Vector")])]));
    }

    [Fact]
    public void FromXml_VectorOfObjectsOfItsOwnSchema_KeepsEveryItem()
    {
        // The rows of the 20 children go into the table of Node, which holds the slot of the vector that lists them.
        var children = new Vec([]);
        for (var i = 0; i < 20; i++)
        {
            var grandchildren = new Vec([]);
            for (var j = 0; j < i % 4; j++)
            {
                grandchildren.Items.Add(new Obj("Node", [("children", new Vec([])), ("value", Int32Value(j))]));
            }

            children.Items.Add(new Obj("Node", [("children", grandchildren), ("value", Int32Value(i))]));
        }

        ShouldComeBack(Document(
            [("tree", new Obj("Root", [("node", new Obj("Node", [("children", children), ("value", Int32Value(-1))]))]))],
            [
                new SchemaDef("Root", 1, [("node", "Object")]),
                new SchemaDef("Node", 2, [("children", "Vector"), ("value", "Int32")]),
            ]));
    }

    [Fact]
    public void FromXml_RandomNestedDocuments_ComeBack()
    {
        var random = new Random(20261218);
        for (var i = 0; i < 60; i++)
        {
            var xml = new RandomDocument(random).Build();
            try
            {
                ShouldComeBack(xml);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                throw new InvalidOperationException($"Document {i} does not come back:\n{xml}", ex);
            }
        }
    }

    /// <summary>A random document of nested vectors, objects, variants and texts.</summary>
    private sealed class RandomDocument(Random random)
    {
        // Counts around 64 bytes (the start size of a table) and its doublings, for rows of 1 to 16 bytes.
        private static readonly int[] Counts = [0, 1, 2, 3, 4, 5, 7, 8, 9, 15, 16, 17, 31, 33, 63, 65, 129];
        private static readonly string[] NumberTypes =
            ["Boolean", "Char8", "Int8", "UInt8", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64",
                "LocalizationKey", "TableSetReference", "ResourceKey"];
        private static readonly string[] ColumnTypes =
            [.. NumberTypes, "String", "HashedString", "Vector", "Variant", "Object", "Vector", "Variant"];

        private const int MaxDepth = 6;
        private List<SchemaDef> _nested = [];
        private int _values;

        public string Build()
        {
            // Nested schemas: an Object column holds an object of a later schema, so that it ends. A vector or a
            // variant can hold an object of any nested schema, its own included, and ends by the depth.
            var count = random.Next(1, 5);
            _nested = [];
            for (var i = 0; i < count; i++)
            {
                _nested.Add(RandomSchema($"N{i}", 0x100u + (uint)i, allowObject: i < count - 1));
            }

            var schemas = new List<SchemaDef>();
            var instances = new List<(string, Obj)>();
            var instanceCount = random.Next(1, 4);
            for (var i = 0; i < instanceCount; i++)
            {
                var schema = RandomSchema($"I{i}", (uint)i + 1, allowObject: true);
                schemas.Add(schema);
                instances.Add(($"inst{i}", Fill(schema, -1, 0)));
            }

            return Document(instances, [.. schemas, .. _nested]);
        }

        private SchemaDef RandomSchema(string name, uint hash, bool allowObject)
        {
            var columns = new List<(string, string)>();
            var count = random.Next(1, 6);
            for (var i = 0; i < count; i++)
            {
                string type;
                do
                {
                    type = ColumnTypes[random.Next(ColumnTypes.Length)];
                }
                while (type == "Object" && !allowObject);
                columns.Add(($"c{i}", type));
            }

            return new SchemaDef(name, hash, columns);
        }

        /// <summary>An object of <paramref name="schema"/>, which is nested schema <paramref name="index"/> (-1 for an instance).</summary>
        private Obj Fill(SchemaDef schema, int index, int depth)
        {
            var obj = new Obj(schema.Name, []);
            foreach (var (name, type) in schema.Columns)
            {
                obj.Columns.Add((name, ValueOf(type, index, depth + 1)));
            }

            return obj;
        }

        private Value ValueOf(string type, int index, int depth)
        {
            _values++;
            switch (type)
            {
                case "Object":
                {
                    var next = random.Next(index + 1, _nested.Count);
                    return Fill(_nested[next], next, depth);
                }

                case "Vector":
                {
                    var vector = new Vec([]);
                    if (depth >= MaxDepth || _values > 3_000)
                    {
                        return vector;
                    }

                    var itemType = ItemType();
                    var schema = random.Next(_nested.Count);
                    var count = Counts[random.Next(Counts.Length)];
                    for (var i = 0; i < count; i++)
                    {
                        vector.Items.Add(Item(itemType, schema, depth + 1));
                    }

                    return vector;
                }

                case "Variant":
                {
                    var variant = (uint)random.Next();
                    if (depth >= MaxDepth || _values > 3_000 || random.Next(4) == 0)
                    {
                        return new Var(variant, null);
                    }

                    var itemType = ItemType();
                    return new Var(variant, Item(itemType, random.Next(_nested.Count), depth + 1));
                }

                case "String":
                case "HashedString":
                    return new Number(type, RandomText());

                default:
                    return new Number(type, RandomNumber(type));
            }
        }

        private string ItemType() => random.Next(5) switch
        {
            0 => "Object",
            1 => "Vector",
            2 => "Variant",
            3 => "String",
            _ => NumberTypes[random.Next(NumberTypes.Length)],
        };

        private Value Item(string type, int schema, int depth) =>
            type == "Object" ? Fill(_nested[schema], schema, depth) : ValueOf(type, schema, depth);

        private string RandomText()
        {
            var length = Counts[random.Next(Counts.Length)];
            var text = new char[length];
            for (var i = 0; i < length; i++)
            {
                text[i] = (char)random.Next('a', 'z' + 1);
            }

            return new string(text);
        }

        private string RandomNumber(string type)
        {
            var bytes = new byte[16];
            random.NextBytes(bytes);
            var value = BinaryPrimitives.ReadUInt64LittleEndian(bytes);
            var c = CultureInfo.InvariantCulture;
            return type switch
            {
                "Boolean" => (value & 1).ToString(c),
                "Char8" or "UInt8" => ((byte)value).ToString(c),
                "Int8" => ((sbyte)value).ToString(c),
                "Int16" => ((short)value).ToString(c),
                "UInt16" => ((ushort)value).ToString(c),
                "Int32" => ((int)value).ToString(c),
                "UInt32" => ((uint)value).ToString(c),
                "Int64" => ((long)value).ToString(c),
                "LocalizationKey" => $"0x{(uint)value:X8}",
                "ResourceKey" => $"{(uint)value:X8}-{(uint)(value >> 32):X8}-{BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(8)):X16}",
                _ => value.ToString(c),
            };
        }
    }

    [Theory]
    [InlineData("object, then instance", true, "<U name=\"o\" schema=\"S\"><T name=\"x\">1</T></U>", "Object")]
    [InlineData("instance, then object", false, "<U name=\"o\" schema=\"S\"><T name=\"x\">1</T></U>", "Object")]
    [InlineData("vector item, then instance", true, "<L name=\"o\"><U type=\"Object\" schema=\"S\"><T name=\"x\">1</T></U></L>", "Vector")]
    [InlineData("instance, then vector item", false, "<L name=\"o\"><U type=\"Object\" schema=\"S\"><T name=\"x\">1</T></U></L>", "Vector")]
    [InlineData("variant, then instance", true, "<V name=\"o\" variant=\"0x00000001\" schema=\"S\"><T name=\"x\">1</T></V>", "Variant")]
    [InlineData("instance, then variant", false, "<V name=\"o\" variant=\"0x00000001\" schema=\"S\"><T name=\"x\">1</T></V>", "Variant")]
    public void FromXml_NestedObjectWithTheSchemaOfAnInstance_IsRefused(string order, bool nestedFirst, string value, string type)
    {
        // Every row of the table of an instance is an instance, so a nested object of that schema would come back as
        // one more instance.
        var holder = $"<I name=\"holder\" schema=\"R\" type=\"Object\">\n{value}\n</I>";
        var instance = "<I name=\"one\" schema=\"S\" type=\"Object\">\n<T name=\"x\">2</T>\n</I>";
        var xml = $"""
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
            {(nestedFirst ? holder : instance)}
            {(nestedFirst ? instance : holder)}
              </Instances>
              <Schemas>
                <Schema name="R" schema_hash="0x00000001">
                  <Columns>
                    <Column name="o" type="{type}" flags="0x00000000"/>
                  </Columns>
                </Schema>
                <Schema name="S" schema_hash="0x00000002">
                  <Columns>
                    <Column name="x" type="Int32" flags="0x00000000"/>
                  </Columns>
                </Schema>
              </Schemas>
            </SimData>
            """;

        var act = () => ToBinary(xml);

        var message = act.Should().Throw<ResourceFormatException>(order).Which.Message;
        message.Should().Contain("'S'").And.Contain("'one'").And.MatchRegex(@"line \d+");
    }

    /// <summary>
    /// A small SimData whose rows many references share: a chain of <paramref name="length"/> Node rows, where the
    /// vector of each row lists the next three rows. Each row holds a text of <paramref name="labelLength"/> letters.
    /// The XML holds each row once for each reference, so it grows by a factor of about 1.8 for each row.
    /// </summary>
    private static byte[] SharedRows(int length, int labelLength)
    {
        Value Chain(int i) => new Obj("Node",
        [
            ("kids", i + 1 < length ? new Vec([Chain(i + 1)]) : new Vec([])),
            ("label", new Number("String", new string('x', labelLength))),
        ]);

        var data = ToBinary(Document(
            [("root", new Obj("Root", [("kids", new Vec([Chain(0)]))]))],
            [
                new SchemaDef("Root", 1, [("kids", "Vector")]),
                new SchemaDef("Node", 2, [("kids", "Vector"), ("label", "String")]),
            ]));

        // Find the table of Node rows by its row count, and give the vector of each row 3 items.
        var tableCount = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        for (var i = 0; i < tableCount; i++)
        {
            var entry = 32 + (28 * i);
            if (BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entry + 24)) != length)
                continue;

            var rowSize = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entry + 16));
            var rows = entry + 20 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entry + 20));
            for (var row = 0; row + 3 < length; row++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(rows + (row * rowSize) + 4), 3);
            }

            return data;
        }

        throw new InvalidOperationException("The table of Node rows was not found.");
    }

    /// <summary>
    /// A SimData of one instance with a vector of <paramref name="items"/> Node rows. When <paramref name="listed"/> is
    /// less than <paramref name="items"/>, the count of the vector is cut to that number: the last rows stay in their
    /// table and no value points at them, as in two SimData of the game (issue #343).
    /// </summary>
    private static byte[] RowsNoValuePointsAt(int items, int listed) => RowsNoValuePointsAt(items, listed, out _);

    /// <summary>
    /// <see cref="RowsNoValuePointsAt(int, int)"/>, with the position of the first row of the vector in
    /// <paramref name="firstRow"/>.
    /// </summary>
    private static byte[] RowsNoValuePointsAt(int items, int listed, out int firstRow)
    {
        var data = ToBinary(Document(
            [("root", new Obj("Root", [("kids", new Vec([.. Enumerable.Range(0, items).Select(i => (Value)new Obj("Node", [("x", new Number("Int32", i.ToString(CultureInfo.InvariantCulture)))]))]))]))],
            [
                new SchemaDef("Root", 1, [("kids", "Vector")]),
                new SchemaDef("Node", 2, [("x", "Int32")]),
            ]));

        firstRow = CutVectorOfTheInstance(data, listed);
        return data;
    }

    /// <summary>
    /// Sets the count of the vector in the first column of the instance to <paramref name="listed"/>, and returns the
    /// position of the first row of that vector. The offset of the vector stays as it is.
    /// </summary>
    private static int CutVectorOfTheInstance(byte[] data, int listed)
    {
        // The only column of the instance is the vector: offset, then count.
        var row = InstanceRow(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(row + 4), listed);
        return row + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(row));
    }

    /// <summary>The position of the first row of the table of the instances: the only table with a name.</summary>
    private static int InstanceRow(byte[] data)
    {
        var tableCount = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12));
        for (var i = 0; i < tableCount; i++)
        {
            var entry = 32 + (28 * i);
            if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(entry)) != 0x80000000)
                return entry + 20 + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entry + 20));
        }

        throw new InvalidOperationException("The table of the instances was not found.");
    }

    /// <summary>
    /// Exchanges the entries <paramref name="a"/> and <paramref name="b"/> of the list of tables. The rows stay where
    /// they are, so the order of the list then differs from the order of the rows in the data.
    /// </summary>
    private static void SwapTableEntries(byte[] data, int a, int b)
    {
        var first = data.AsSpan(32 + (28 * a), 28).ToArray();
        var second = data.AsSpan(32 + (28 * b), 28).ToArray();
        Move(first, 28 * (b - a)).CopyTo(data.AsSpan(32 + (28 * b)));
        Move(second, 28 * (a - b)).CopyTo(data.AsSpan(32 + (28 * a)));

        // The offsets of an entry (name, schema, rows) are relative to their own position, so they change with it.
        static byte[] Move(byte[] entry, int distance)
        {
            foreach (var field in (int[])[0, 8, 20])
            {
                var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(field));
                if (offset != 0x80000000)
                    BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(field), (int)offset - distance);
            }

            return entry;
        }
    }

    [Fact]
    public void TryToExactXml_RowThatNoValuePointsAt_IsFalseWithTheCauseAndThePosition()
    {
        var data = RowsNoValuePointsAt(2, 1, out var firstRow);

        SimDataXml.TryToExactXmlWithReason(data, out var xml, out var reason).Should().BeFalse();

        xml.Should().BeNull();
        // The row of the Node table that is left has 4 bytes (one Int32), and it is the second row of the vector.
        reason.Should().Be($"The SimData holds 4 bytes of rows that no value points at, the first at 0x{firstRow + 4:X}. "
            + "The XML would not hold them and would not give back the same data.");
        var act = () => SimDataDecoder.DecodeExact(data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*rows that no value points at*");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TryToExactXml_RowsOfTwoTablesThatNoValuePointsAt_GivesTheirSumAndTheLowestPosition(bool swapTables)
    {
        // Each Node has a number and a vector of 2 numbers: a row of 12 bytes in the table of Node, and 2 rows of 4
        // bytes in the table of Int32. The cut leaves the second Node and its 2 numbers with no value that points at
        // them: 12 + 8 bytes in two tables.
        var data = ToBinary(Document(
            [("root", new Obj("Root", [("kids", new Vec([.. Enumerable.Range(0, 2).Select(i => (Value)new Obj("Node",
                [("x", new Number("Int32", "7")), ("xs", new Vec([new Number("Int32", "1"), new Number("Int32", "2")]))]))]))]))],
            [
                new SchemaDef("Root", 1, [("kids", "Vector")]),
                new SchemaDef("Node", 2, [("x", "Int32"), ("xs", "Vector")]),
            ]));
        BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12)).Should().Be(3, "the tables are Root, Node and Int32");
        var firstRow = CutVectorOfTheInstance(data, 1);

        // With the entries of Node and Int32 exchanged, the list of tables names the table at the higher position
        // first. The message still gives the lowest position.
        if (swapTables)
            SwapTableEntries(data, 1, 2);

        SimDataXml.TryToExactXmlWithReason(data, out _, out var reason).Should().BeFalse();

        reason.Should().Be($"The SimData holds 20 bytes of rows that no value points at, the first at 0x{firstRow + 12:X}. "
            + "The XML would not hold them and would not give back the same data.");
    }

    [Fact]
    public void TryToExactXml_RowWithATextThatNoValuePointsAt_GivesTheMessageOfTheRows()
    {
        // The cut leaves the second Node with no value that points at it, and so its text. The row is the cause, so
        // the message is the one of the rows: 8 bytes, a number and the offset of the text.
        var data = ToBinary(Document(
            [("root", new Obj("Root", [("kids", new Vec([.. Enumerable.Range(0, 2).Select(i => (Value)new Obj("Node",
                [("s", new Number("String", "abc")), ("x", new Number("Int32", "7"))]))]))]))],
            [
                new SchemaDef("Root", 1, [("kids", "Vector")]),
                new SchemaDef("Node", 2, [("s", "String"), ("x", "Int32")]),
            ]));
        var firstRow = CutVectorOfTheInstance(data, 1);

        SimDataXml.TryToExactXmlWithReason(data, out _, out var reason).Should().BeFalse();

        reason.Should().Be($"The SimData holds 8 bytes of rows that no value points at, the first at 0x{firstRow + 8:X}. "
            + "The XML would not hold them and would not give back the same data.");
    }

    [Fact]
    public void TryToExactXml_TextThatNoValuePointsAt_IsFalseWithTheMessageOfCharacters()
    {
        var data = ToBinary(Document(
            [("root", new Obj("Root", [("label", new Number("String", "abc"))]))],
            [new SchemaDef("Root", 1, [("label", "String")])]));

        // The only column of the instance is the offset of the text. One more makes the text "bc": no value points
        // at the byte of "a", and each row of the other tables is still reached.
        var row = InstanceRow(data);
        var text = row + BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(row));
        data[text].Should().Be((byte)'a');
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(row), text + 1 - row);

        SimDataXml.TryToExactXmlWithReason(data, out _, out var reason).Should().BeFalse();

        reason.Should().Be($"The SimData holds 1 byte of characters (texts or Char8 values) that no value points at, the first at 0x{text:X}. "
            + "The XML would not hold them and would not give back the same data.");
        Encoding.UTF8.GetString(SimDataXml.ToXml(data)).Should().Contain(">bc<");
    }

    [Fact]
    public void TryToExactXml_Char8ItemsThatNoValuePointsAt_IsFalseWithTheMessageOfCharacters()
    {
        // The Char8 items of a list are in the table of characters, as the texts are. The cut leaves 2 of the 3.
        var data = ToBinary(Document(
            [("root", new Obj("Root", [("kids", new Vec([new Number("Char8", "65"), new Number("Char8", "66"), new Number("Char8", "67")]))]))],
            [new SchemaDef("Root", 1, [("kids", "Vector")])]));
        var firstRow = CutVectorOfTheInstance(data, 1);

        SimDataXml.TryToExactXmlWithReason(data, out _, out var reason).Should().BeFalse();

        reason.Should().Be($"The SimData holds 2 bytes of characters (texts or Char8 values) that no value points at, the first at 0x{firstRow + 1:X}. "
            + "The XML would not hold them and would not give back the same data.");
    }

    [Fact]
    public void ToXml_RowThatNoValuePointsAt_StillConverts()
    {
        var data = RowsNoValuePointsAt(2, 1);

        var act = () => SimDataXml.ToXml(data);

        act.Should().NotThrow();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void TryToExactXml_EveryRowIsReached_IsExact(int items)
    {
        var data = RowsNoValuePointsAt(items, items);

        SimDataXml.TryToExactXml(data, out var xml).Should().BeTrue();

        SimDataXml.FromXml(xml!).Should().Equal(data);
    }

    [Fact]
    public void TryToExactXml_SharedRows_IsFalseFast()
    {
        var data = SharedRows(28, 0);
        data.Length.Should().BeLessThan(2_000);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var exact = SimDataXml.TryToExactXml(data, out var xml);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        exact.Should().BeFalse();
        xml.Should().BeNull();
        allocated.Should().BeLessThan(1024 * 1024);
        var act = () => SimDataDecoder.DecodeExact(data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*two times*");
    }

    [Theory]
    [InlineData(0, "*limit of*")]
    [InlineData(1_000, "*limit of 104,857,600 bytes*")]
    public void ToXml_SharedRowsPastTheLimits_Throws(int labelLength, string message)
    {
        var data = SharedRows(28, labelLength);

        var act = () => SimDataXml.ToXml(data);

        act.Should().Throw<ResourceFormatException>().WithMessage(message);
    }

    [Theory]
    [InlineData(-1_000, true)]
    [InlineData(1, false)]
    public void TryToExactXml_XmlLargerThanTheLimit_StaysBinary(int textAboveLimit, bool exact)
    {
        // One text that makes the XML a little smaller or larger than the limit of the exact XML.
        var text = new string('a', SimDataXml.MaxExactXmlCap + textAboveLimit);
        var xml = Document(
            [("big", new Obj("S", [("t", new Number("String", text))]))],
            [new SchemaDef("S", 1, [("t", "String")])]);
        var data = ToBinary(xml);

        SimDataXml.TryToExactXml(data, out var result).Should().Be(exact);

        if (exact)
        {
            result!.Length.Should().Be(Encoding.UTF8.GetByteCount(xml));
        }
        else
        {
            result.Should().BeNull();
            SimDataXml.ToXml(data).Length.Should().BeGreaterThan(SimDataXml.MaxExactXmlCap);
        }
    }

    [Fact]
    public void FromXml_MoreElementsThanValues_StopsBeforeTheTree()
    {
        // 4,000,001 empty elements below <Instances>: 16 MB of text. As a tree they would take about 400 MB.
        var xml = new StringBuilder("<SimData version=\"0x00000101\" u=\"0x00000000\">\n<Instances>\n");
        xml.Insert(xml.Length, "<a/>", SimDataEncoder.MaxValues + 1);
        xml.Append("\n</Instances>\n<Schemas/>\n</SimData>\n");
        var bytes = Encoding.UTF8.GetBytes(xml.ToString());
        xml.Clear();

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var act = () => SimDataXml.FromXml(bytes);

        var error = act.Should().Throw<ResourceFormatException>().Which.Message;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        error.Should().Contain("line 3").And.Contain("4,000,000");
        allocated.Should().BeLessThan(16L * 1024 * 1024);
    }

    private const string Schemas = """
          <Schemas>
            <Schema name="S" schema_hash="0x00000001">
              <Columns>
                <Column name="x" type="Int32" flags="0x00000000"/>
              </Columns>
            </Schema>
          </Schemas>
        """;

    private const string Instances = """
          <Instances>
            <I name="one" schema="S" type="Object">
              <T name="x">1</T>
            </I>
          </Instances>
        """;

    [Theory]
    [InlineData("<Data version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\nSCHEMAS\n</Data>", 1, "<Data>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\n<Instancse/>\nSCHEMAS\n</SimData>", 7, "<Instancse>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\nINSTANCES\nSCHEMAS\n</SimData>", 7, "<Instances>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\nSCHEMAS\nSCHEMAS\n</SimData>", 14, "<Schemas>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\n<Schemas>\n<Columns/>\n</Schemas>\n</SimData>", 8, "<Columns>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\n<Schemas>\n<Schema name=\"S\" schema_hash=\"0x00000001\">\n<Column/>\n</Schema>\n</Schemas>\n</SimData>", 9, "<Column>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\n<Schemas>\n<Schema name=\"S\" schema_hash=\"0x00000001\">\n<Columns>\n<Col/>\n</Columns>\n</Schema>\n</Schemas>\n</SimData>", 10, "<Col>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\n<Schemas>\n<Schema name=\"S\" schema_hash=\"0x00000001\">\n<Columns>\n<Column name=\"x\" type=\"Int32\" flags=\"0x00000000\"><a/></Column>\n</Columns>\n</Schema>\n</Schemas>\n</SimData>", 10, "<a>")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\n<Instances>\n<I name=\"one\" schema=\"S\" type=\"Object\">\nlost <T name=\"x\">1</T>\n</I>\n</Instances>\nSCHEMAS\n</SimData>", 3, "text")]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\n<Instances>\n<I name=\"one\" schema=\"S\" type=\"Object\" a=\"1\">\n<T name=\"x\">1</T>\n</I>\n</Instances>\nSCHEMAS\n</SimData>", 3, "4 attributes")]
    public void FromXml_StructureThatSimDataDoesNotHave_IsRefusedWithItsLine(string xml, int line, string part)
    {
        xml = xml.Replace("INSTANCES", Instances.ReplaceLineEndings("\n"), StringComparison.Ordinal)
            .Replace("SCHEMAS", Schemas.ReplaceLineEndings("\n"), StringComparison.Ordinal);

        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*line {line}*").WithMessage($"*{part}*");
    }

    [Theory]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\nINSTANCES\nSCHEMAS\n</SimData>", 7)]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\n<Instancse/>\nSCHEMAS\n</SimData>", 7)]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">\nINSTANCES\nSCHEMAS\nSCHEMAS\n</SimData>", 14)]
    public void Encode_UnknownOrRepeatedChildOfTheRoot_IsRefused(string xml, int line)
    {
        // The encoder checks the root without the check before the tree.
        xml = xml.Replace("INSTANCES", Instances.ReplaceLineEndings("\n"), StringComparison.Ordinal)
            .Replace("SCHEMAS", Schemas.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        var document = XDocument.Parse(xml, LoadOptions.SetLineInfo);

        var act = () => SimDataEncoder.Encode(document);

        act.Should().Throw<ResourceFormatException>().WithMessage($"*line {line} *");
    }

    [Fact]
    public void FromXml_CommentsXmlDeclarationAndWhiteSpace_AreAccepted()
    {
        var xml = Sample.Replace("?>\n", "?>\n<!-- a comment -->\n", StringComparison.Ordinal)
            .Replace("  <Instances>", "  <!-- instances -->\n  <Instances>", StringComparison.Ordinal);

        ToBinary(xml).Should().Equal(SampleData);
    }

    [Fact]
    public void FromXml_MoreNodesThanValuesOutsideTheInstances_StopsBeforeTheTree()
    {
        // 4,000,001 processing instructions in <Schemas>: the old limit of 24,000,000 nodes took them. Every node that
        // is not white space or the text of a leaf now counts against the limit of 4,000,000 values.
        var xml = new StringBuilder("<SimData version=\"0x00000101\" u=\"0x00000000\">\n<Instances/>\n<Schemas>\n");
        xml.Insert(xml.Length, "<?a?>", SimDataEncoder.MaxValues + 1);
        xml.Append("\n</Schemas>\n</SimData>\n");
        var bytes = Encoding.UTF8.GetBytes(xml.ToString());
        xml.Clear();

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var act = () => SimDataXml.FromXml(bytes);

        var error = act.Should().Throw<ResourceFormatException>().Which.Message;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        error.Should().Contain("line 4").And.Contain("4,000,000");
        allocated.Should().BeLessThan(16L * 1024 * 1024);
    }

    [Fact]
    public void FromXml_100000Levels_StopsFast()
    {
        // XDocument.Load takes time that grows with the square of the depth: 1,000,000 levels took minutes.
        const int Levels = 100_000;
        var xml = new StringBuilder("<SimData version=\"0x00000101\" u=\"0x00000000\">\n<Instances>\n");
        xml.Insert(xml.Length, "<U>", Levels);
        xml.Insert(xml.Length, "</U>", Levels);
        xml.Append("\n</Instances>\n<Schemas/>\n</SimData>\n");
        var bytes = Encoding.UTF8.GetBytes(xml.ToString());

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var act = () => SimDataXml.FromXml(bytes);

        act.Should().Throw<ResourceFormatException>().WithMessage("*line 3*nested*");
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        allocated.Should().BeLessThan(4L * 1024 * 1024);
    }

    [Fact]
    public void TryToExactXml_XmlAboveTheRatioLimit_StaysBinaryFast()
    {
        // Each Boolean is one byte of binary and about 50 bytes of XML, because the long column name is in the XML
        // of each value. That is more than the 32 bytes of XML for each byte that the limit allows.
        var names = Enumerable.Range(0, 8).Select(i => $"a_long_column_name_{i}_xxxxxxxxx").ToList();
        var items = new Vec([]);
        for (var i = 0; i < 15_000; i++)
        {
            items.Items.Add(new Obj("B", [.. names.Select(name => (name, (Value)new Number("Boolean", "1")))]));
        }

        var data = ToBinary(Document(
            [("one", new Obj("S", [("v", items)]))],
            [new SchemaDef("S", 1, [("v", "Vector")]), new SchemaDef("B", 2, [.. names.Select(name => (name, "Boolean"))])]));
        var limit = SimDataXml.MaxExactXmlBytes(data.Length);
        limit.Should().BeLessThan(8 * 1024 * 1024);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        SimDataXml.TryToExactXml(data, out var xml).Should().BeFalse();
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        xml.Should().BeNull();
        allocated.Should().BeLessThan(3L * limit);
        SimDataXml.ToXml(data).Length.Should().BeGreaterThan(limit);
    }

    [Theory]
    [InlineData(0, 64 * 1024)]
    [InlineData(1_000, (32 * 1_000) + (64 * 1024))]
    [InlineData(1_000_000, 8 * 1024 * 1024)]
    public void MaxExactXmlBytes_DependsOnTheDataLength(int length, int expected)
    {
        SimDataXml.MaxExactXmlBytes(length).Should().Be(expected);
    }

    private const string TextSchemas = """
          <Schemas>
            <Schema name="S" schema_hash="0x00000001">
              <Columns>
                <Column name="l" type="Vector" flags="0x00000000"/>
                <Column name="v" type="Variant" flags="0x00000000"/>
                <Column name="w" type="Variant" flags="0x00000000"/>
                <Column name="u" type="Object" flags="0x00000000"/>
              </Columns>
            </Schema>
            <Schema name="O" schema_hash="0x00000002">
              <Columns>
                <Column name="x" type="Int32" flags="0x00000000"/>
              </Columns>
            </Schema>
          </Schemas>
        </SimData>
        """;

    private static string TextDocument(string l, string v, string w, string u, string instancesText = "", string iText = "") =>
        $"""
        <SimData version="0x00000101" u="0x00000000">
          <Instances>{instancesText}
            <I name="one" schema="S" type="Object">{iText}
              {l}
              {v}
              {w}
              {u}
            </I>
          </Instances>

        """ + TextSchemas;

    public static TheoryData<string, string, int> TextInElementsThatTakeChildren() => new()
    {
        { "<L>", TextDocument("<L name=\"l\">1 2 3</L>", "<V name=\"v\" variant=\"0x00000001\"/>", "<V name=\"w\" variant=\"0x00000001\"/>", "<U name=\"u\" schema=\"O\"><T name=\"x\">1</T></U>"), 4 },
        { "<V>", TextDocument("<L name=\"l\"/>", "<V name=\"v\" variant=\"0x00000001\">42</V>", "<V name=\"w\" variant=\"0x00000001\"/>", "<U name=\"u\" schema=\"O\"><T name=\"x\">1</T></U>"), 5 },
        { "<V>", TextDocument("<L name=\"l\"/>", "<V name=\"v\" variant=\"0x00000001\"/>", "<V name=\"w\" variant=\"0x00000001\" schema=\"O\"><![CDATA[7]]><T name=\"x\">1</T></V>", "<U name=\"u\" schema=\"O\"><T name=\"x\">1</T></U>"), 6 },
        { "<U>", TextDocument("<L name=\"l\"/>", "<V name=\"v\" variant=\"0x00000001\"/>", "<V name=\"w\" variant=\"0x00000001\"/>", "<U name=\"u\" schema=\"O\"><T name=\"x\">1</T>junk</U>"), 7 },
        { "<I>", TextDocument("<L name=\"l\"/>", "<V name=\"v\" variant=\"0x00000001\"/>", "<V name=\"w\" variant=\"0x00000001\"/>", "<U name=\"u\" schema=\"O\"><T name=\"x\">1</T></U>", iText: "\n\n  junk"), 3 },
        { "<Instances>", "<SimData version=\"0x00000101\" u=\"0x00000000\">\n  <Instances>junk</Instances>\n" + TextSchemas, 2 },
    };

    [Theory]
    [MemberData(nameof(TextInElementsThatTakeChildren))]
    public void FromXml_TextInAnElementThatTakesChildren_IsRefusedWithItsLine(string element, string xml, int line)
    {
        xml = xml.ReplaceLineEndings("\n");

        var fromXml = () => ToBinary(xml);
        var encode = () => SimDataEncoder.Encode(XDocument.Parse(xml, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace));

        // Only <T> holds text. Both the check before the tree and the encoder refuse it. The words "a <T> holds no
        // elements" are only in the message of the check before the tree, so FromXml must stop there.
        fromXml.Should().Throw<ResourceFormatException>()
            .WithMessage($"The element {element} on line * holds the text that starts on line {line}. Only a <T> element holds text, and a <T> holds no elements.");
        encode.Should().Throw<ResourceFormatException>()
            .WithMessage($"The element {element} on line * holds the text that starts on line {line}. Only a <T> element holds text.");
    }

    [Fact]
    public void FromXml_TextAfterAChild_NamesTheLineWhereTheTextStarts()
    {
        // The text node starts after </T> on line 5. Its first character that is not white space is on line 6, but a
        // character reference like &#10; is a line break in the text and not in the file, so the message names the
        // line where the text starts.
        var xml = """
            <SimData version="0x00000101" u="0x00000000">
              <Instances>
                <I name="one" schema="S" type="Object">
                  <L name="l">
                    <T type="Int32">1</T>
            x</L>
                  <V name="v" variant="0x00000001"/>
                  <V name="w" variant="0x00000001"/>
                  <U name="u" schema="O"><T name="x">1</T></U>
                </I>
              </Instances>

            """ + TextSchemas;

        var act = () => ToBinary(xml.ReplaceLineEndings("\n"));

        act.Should().Throw<ResourceFormatException>().WithMessage("*text that starts on line 5.*");
    }

    [Fact]
    public void Messages_CutLongNamesAndValues()
    {
        // A name of 1,000,000 characters must not give a message of that size.
        var longName = new string('n', 1_000_000);
        var unknownRootChild = $"<SimData version=\"0x00000101\" u=\"0x00000000\"><{longName}/></SimData>";
        var badValue = Sample.Replace(">5<", $">{new string('9', 1_000_000)}<", StringComparison.Ordinal);
        var badInstanceType = Sample.Replace("type=\"Object\"", $"type=\"{longName}\"", StringComparison.Ordinal);

        foreach (var xml in new[] { unknownRootChild, badValue, badInstanceType })
        {
            var act = () => ToBinary(xml);
            var message = act.Should().Throw<ResourceFormatException>().Which.Message;
            message.Length.Should().BeLessThan(400);
            message.Should().Contain("…");
        }

        var encode = () => SimDataEncoder.Encode(XDocument.Parse(unknownRootChild, LoadOptions.SetLineInfo));
        encode.Should().Throw<ResourceFormatException>().Which.Message.Length.Should().BeLessThan(400);
        SimDataEncoder.Cut(new string('a', 64)).Should().Be(new string('a', 64));
        SimDataEncoder.Cut(new string('a', 65)).Should().Be(new string('a', 64) + "…");
    }

    [Fact]
    public void FromXml_LineBreaksAsCharacterReferences_DoNotMoveTheLine()
    {
        var xml = TextDocument("<L name=\"l\">&#10;&#10;&#10;x</L>", "<V name=\"v\" variant=\"0x00000001\"/>",
            "<V name=\"w\" variant=\"0x00000001\"/>", "<U name=\"u\" schema=\"O\"><T name=\"x\">1</T></U>").ReplaceLineEndings("\n");

        var fromXml = () => ToBinary(xml);
        var encode = () => SimDataEncoder.Encode(XDocument.Parse(xml, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace));

        fromXml.Should().Throw<ResourceFormatException>().WithMessage("*text that starts on line 4.*");
        encode.Should().Throw<ResourceFormatException>().WithMessage("*text that starts on line 4.*");
    }

    [Fact]
    public void FromXml_TextAndThenAnElementInT_IsRefusedBeforeTheTree()
    {
        var xml = Sample.Replace("<T name=\"size\">0.1</T>", "<T name=\"size\">0.1\n<T name=\"x\">1</T></T>", StringComparison.Ordinal);

        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>()
            .WithMessage("The element <T> on line 15 holds text and the element <T> on line 16. A <T> holds only text.");
    }

    [Fact]
    public void FromXml_NotXml_MessageIsShortAndNamesTheLine()
    {
        var name = new string('n', 1_000_000);
        var xml = $"<SimData version=\"0x00000101\" u=\"0x00000000\">\n</{name}>";

        var act = () => ToBinary(xml);

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        message.Length.Should().BeLessThan(700);
        message.Should().MatchRegex(@" Line 2, position \d+\.$");
    }

    // ---- J1: no message text on the success path, and names with a limit ----

    /// <summary>
    /// SimData with <paramref name="schemaCount"/> schemas that all have the name of <paramref name="schemaNameLength"/>
    /// bytes and one list of <paramref name="columnCount"/> Int32 columns that all have the name of
    /// <paramref name="columnNameLength"/> bytes. It has no tables.
    /// </summary>
    internal static byte[] SharedNames(int schemaCount, int columnCount, int schemaNameLength, int columnNameLength)
    {
        var schemaList = 32;
        var columnList = schemaList + (24 * schemaCount);
        var schemaName = columnList + (20 * columnCount);
        var columnName = schemaName + schemaNameLength + 1;
        var data = new byte[columnName + columnNameLength + 1];
        "DATA"u8.CopyTo(data);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 0x101);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), 32 - 8);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(12), 0);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), schemaList - 16);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(20), schemaCount);
        for (var i = 0; i < schemaCount; i++)
        {
            var entry = schemaList + (24 * i);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry), schemaName - entry);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry + 12), 4);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry + 16), columnList - (entry + 16));
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry + 20), columnCount);
        }

        for (var i = 0; i < columnCount; i++)
        {
            var entry = columnList + (20 * i);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry), columnName - entry);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(entry + 8), (ushort)SimDataType.Int32);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(entry + 16), 0x80000000);
        }

        data.AsSpan(schemaName, schemaNameLength).Fill((byte)'s');
        data.AsSpan(columnName, columnNameLength).Fill((byte)'c');
        return data;
    }

    [Theory]
    [InlineData(1, 25_000, 8, 500_000)]
    [InlineData(1, 50_000, 1_000_000, 8)]
    [InlineData(20_000, 1, 500_000, 8)]
    [InlineData(1, 50_000, 8, 4_000)]
    [InlineData(1, 50_000, 4_000, 8)]
    public void Decode_SharedNames_TakeTimeAndMemoryInProportionToTheData(int schemas, int columns, int schemaName, int columnName)
    {
        // Each column used to build a message with the names of its schema and itself, before any check: 1 MB of such
        // data took 13 s and 40 GB. A name longer than the limit is refused at once.
        var data = SharedNames(schemas, columns, schemaName, columnName);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        SimDataXml.TryToExactXml(data, out _).Should().BeFalse();
        var exactAllocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        var exactTime = watch.Elapsed;

        allocated = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            SimDataXml.ToXml(data);
        }
        catch (ResourceFormatException)
        {
            // A name longer than the limit, or XML longer than its limit.
        }

        var toXmlAllocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        // Valid data of this shape gives XML of about 3 bytes for each byte of data, and its check reads that XML.
        exactAllocated.Should().BeLessThan((64L * data.Length) + (16 * 1024 * 1024));
        exactTime.Should().BeLessThan(TimeSpan.FromSeconds(5));
        toXmlAllocated.Should().BeLessThan((16L * data.Length) + (3L * SimDataDecoder.MaxXmlBytes));
    }

    [Fact]
    public void Decode_NameLongerThanTheLimit_IsRefused()
    {
        var data = SharedNames(1, 1, SimDataDecoder.MaxNameBytes + 1, 1);

        var act = () => SimDataXml.ToXml(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*name*longer than*4,096 bytes*");
        SimDataXml.ToXml(SharedNames(1, 1, SimDataDecoder.MaxNameBytes, 1)).Should().NotBeEmpty();
    }

    [Fact]
    public void Decode_NamesThatOverlap_AreReadOnceAtMostInAll()
    {
        // 2,000 columns whose names start at 2,000 places in one name of 4,000 bytes: each name ends at the same zero.
        var data = SharedNames(1, 2_000, 8, 4_000);
        var columnList = 32 + 24;
        var nameStart = data.Length - 4_001;
        for (var i = 0; i < 2_000; i++)
        {
            var entry = columnList + (20 * i);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(entry), nameStart + (2 * i) - entry);
        }

        var act = () => SimDataXml.ToXml(data);

        act.Should().Throw<ResourceFormatException>().WithMessage("*names*more bytes than the data*");
    }

    [Fact]
    public void Decode_MessagesCutNamesFromTheData()
    {
        // A column of an unknown type, with a name of 4,000 bytes.
        var data = SharedNames(1, 1, 4_000, 4_000);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(32 + 24 + 8), 99);

        var act = () => SimDataXml.ToXml(data);

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        message.Should().Contain("unknown type 99").And.Contain("…");
        message.Length.Should().BeLessThan(300);
    }

    // ---- Item 1: decimals that do not fit in a float ----

    [Theory]
    [InlineData("1e39", false)]
    [InlineData("-1e39", false)]
    [InlineData("1e-50", false)]
    [InlineData("0.0000000000000000000000000000000000000000000000001", false)]
    [InlineData("Infinity", true)]
    [InlineData("-Infinity", true)]
    [InlineData("NaN", true)]
    [InlineData("infinity", true)]
    [InlineData("+Infinity", true)]
    [InlineData("INFINITY", true)]
    [InlineData("nan", true)]
    [InlineData("-NaN", true)]
    [InlineData("0", true)]
    [InlineData("-0", true)]
    [InlineData("0.0", true)]
    [InlineData("0e10", true)]
    [InlineData("1E-45", true)]
    [InlineData("3.4028235E+38", true)]
    public void FromXml_Single_RefusesAValueThatDoesNotFit(string text, bool valid)
    {
        var xml = Sample.Replace(">0.1<", $">{text}<", StringComparison.Ordinal);

        var act = () => ToBinary(xml);

        if (valid)
            act.Should().NotThrow();
        else
            act.Should().Throw<ResourceFormatException>().WithMessage(
                $"The value '{text}' on line 15 does not fit in a float: it is too large, or too small and not zero.");
    }

    [Fact]
    public void FromXml_InfinitySign_IsNotANumber()
    {
        // .NET reads the word Infinity with the invariant culture, and not the sign ∞.
        var act = () => ToBinary(Sample.Replace(">0.1<", ">\u221E<", StringComparison.Ordinal));

        act.Should().Throw<ResourceFormatException>().WithMessage("The value '\u221E' on line 15 is not a valid Single.");
    }

    [Theory]
    [InlineData("Single", "1,5", "")]
    [InlineData("Float3", "1,2", " It must be 3 numbers with commas between them.")]
    [InlineData("Float4", "1,2,3,4,5", " It must be 4 numbers with commas between them.")]
    public void FromXml_WrongCountOfNumbers_IsNotAValidValue(string type, string text, string hint)
    {
        var xml = Sample
            .Replace("<Column name=\"size\" type=\"Single\"", $"<Column name=\"size\" type=\"{type}\"", StringComparison.Ordinal)
            .Replace(">0.1<", $">{text}<", StringComparison.Ordinal);

        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>().WithMessage($"The value '{text}' on line 15 is not a valid {type}.{hint}");
    }

    [Fact]
    public void FromXml_Float3_NamesTheValueThatDoesNotFit()
    {
        var xml = Sample
            .Replace("<Column name=\"size\" type=\"Single\"", "<Column name=\"size\" type=\"Float3\"", StringComparison.Ordinal)
            .Replace(">0.1<", ">1,1e39,2<", StringComparison.Ordinal);

        var act = () => ToBinary(xml);

        act.Should().Throw<ResourceFormatException>().WithMessage(
            "The value '1,1e39,2' on line 15 does not fit in a float: it is too large, or too small and not zero.");
    }

    // ---- The limit of a name ----

    [Theory]
    [InlineData("schema")]
    [InlineData("column")]
    [InlineData("instance")]
    public void FromXml_NameAtTheLimit_ComesBack_AndOneByteMoreIsRefused(string kind)
    {
        string Xml(int length)
        {
            var name = new string('n', length);
            return kind switch
            {
                "schema" => Sample.Replace("\"Flags\"", $"\"{name}\"", StringComparison.Ordinal),
                "column" => Sample.Replace("name=\"a\"", $"name=\"{name}\"", StringComparison.Ordinal),
                _ => Sample.Replace("name=\"sample\"", $"name=\"{name}\"", StringComparison.Ordinal),
            };
        }

        var data = ToBinary(Xml(SimDataDecoder.MaxNameBytes));
        SimDataXml.TryToExactXml(data, out _).Should().BeTrue();

        var act = () => ToBinary(Xml(SimDataDecoder.MaxNameBytes + 1));
        var line = kind switch { "schema" => 27, "column" => 29, _ => 4 };
        act.Should().Throw<ResourceFormatException>().WithMessage(
            $"*on line {line} has a name of 4,097 bytes. A name has at most 4,096 bytes.");
    }

    [Fact]
    public void FromXml_NameLimit_CountsUtf8Bytes()
    {
        // 2,049 characters of 2 bytes each are 4,098 bytes.
        var act = () => ToBinary(Sample.Replace("name=\"a\"", $"name=\"{new string('\u00E9', 2049)}\"", StringComparison.Ordinal));

        act.Should().Throw<ResourceFormatException>().WithMessage("*4,098 bytes*");
    }

    // ---- Texts that overlap ----

    [Fact]
    public void ToXml_ManyTextsThatOverlap_GivesEachText()
    {
        // 3,000 rows of a String column point at 3,000 successive starts in one text of 3,000 bytes. The texts hold
        // about 4.5 MB, much more than the data, so most of them are read past the cache.
        const int rows = 3_000;
        int tableList = 32, schemaList = tableList + 28, columnList = schemaList + 24, rowStart = columnList + 20;
        int text = rowStart + (4 * rows), names = text + rows + 1;
        var data = new byte[names + 4];
        "DATA"u8.CopyTo(data);
        void Write(int position, int value) => BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(position), value);
        Write(4, 0x101);
        Write(8, tableList - 8);
        Write(12, 1);
        Write(16, schemaList - 16);
        Write(20, 1);
        Write(schemaList, names - schemaList);
        Write(schemaList + 12, 4);
        Write(schemaList + 16, columnList - (schemaList + 16));
        Write(schemaList + 20, 1);
        Write(columnList, names + 2 - columnList);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(columnList + 8), (ushort)SimDataType.String);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(columnList + 16), 0x80000000);
        Write(tableList, names - tableList);
        Write(tableList + 8, schemaList - (tableList + 8));
        Write(tableList + 12, (int)SimDataType.Object);
        Write(tableList + 16, 4);
        Write(tableList + 20, rowStart - (tableList + 20));
        Write(tableList + 24, rows);
        for (var i = 0; i < rows; i++)
        {
            Write(rowStart + (4 * i), text + i - (rowStart + (4 * i)));
        }

        for (var i = 0; i < rows; i++)
        {
            data[text + i] = (byte)('a' + (i % 26));
        }

        data[names] = (byte)'s';
        data[names + 2] = (byte)'c';

        var xml = XDocument.Parse(Encoding.UTF8.GetString(SimDataXml.ToXml(data)));

        var values = xml.Descendants("T").Select(element => element.Value).ToList();
        values.Should().HaveCount(rows);
        var all = Encoding.ASCII.GetString(data, text, rows);
        for (var i = 0; i < rows; i++)
        {
            values[i].Should().Be(all[i..]);
        }
    }

    // ---- The streaming check lists the attributes ----

    [Theory]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">", "<SimData version=\"0x00000101\" u=\"0x00000000\" x=\"1\">", "It can have version, u.")]
    [InlineData("<Instances>", "<Instances a=\"1\">", "It can have no attribute.")]
    [InlineData("<T name=\"label\">", "<T name=\"label\" x=\"String\">", "It can have name, type.")]
    [InlineData("<V name=\"pick\" variant=\"0x00000010\" schema=\"Flags\">", "<V name=\"pick\" variant=\"0x00000010\" shcema=\"Flags\">", "It can have name, variant, schema, type.")]
    public void FromXml_UnknownAttribute_TheCheckBeforeTheTreeListsTheAllowedOnes(string oldText, string newText, string allowed)
    {
        var act = () => ToBinary(Sample.Replace(oldText, newText, StringComparison.Ordinal));

        act.Should().Throw<ResourceFormatException>().WithMessage($"*which SimData XML does not have there. {allowed}");
    }

    // ---- Control characters from the data stay out of messages ----

    private static bool HasControl(string text) =>
        text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029' || char.IsSurrogate(c));

    /// <summary>
    /// The sample with the name "label" replaced by <paramref name="name"/> (5 characters) and the type of its
    /// column set to the unknown 99, so that the decoder refuses it with the name in its message.
    /// </summary>
    internal static byte[] SampleWithBadColumn(string name)
    {
        var data = SampleData;
        var position = data.AsSpan().IndexOf("label\0"u8);
        Encoding.Latin1.GetBytes(name).CopyTo(data, position);
        for (var entry = 0; entry + 20 <= data.Length; entry += 4)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(entry)) + entry == position)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(entry + 8), 99);
                return data;
            }
        }

        throw new InvalidOperationException("The column entry of 'label' is not in the sample.");
    }

    [Fact]
    public void ToXml_ControlCharactersOfAName_AreEscapedInTheMessage()
    {
        var data = SampleWithBadColumn("\u001B\r\nab");

        var act = () => SimDataXml.ToXml(data);

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        message.Should().Be("The column '\\u001B\\r\\nab' of the schema 'Sample' has the unknown type 99.");
        SimDataXml.TryToExactXmlWithReason(data, out _, out var reason).Should().BeFalse();
        reason.Should().Be(message, "the escapes of the message are not escaped again");
    }

    [Fact]
    public void FromXml_ControlCharactersOfAValue_AreEscapedInTheMessage()
    {
        var act = () => ToBinary(Sample.Replace(">0.1<", ">1&#xD;&#xA;error:&#x85;&#x2028;x<", StringComparison.Ordinal));

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        message.Should().Be("The value '1\\r\\nerror:\\u0085\\u2028x' on line 15 is not a valid Single.");
    }

    [Fact]
    public void FromXml_NotXml_MessageHasNoControlCharacter()
    {
        // XML 1.0 has no character U+0001, and the text of the exception repeats it.
        var act = () => ToBinary(Sample.Replace(">0.1<", ">&#x1;<", StringComparison.Ordinal));

        var message = act.Should().Throw<ResourceFormatException>().Which.Message;
        HasControl(message).Should().BeFalse(message);
        message.Should().Contain("Line 15", "the text of the exception names the line").And.StartWith("The SimData file is not valid XML.");
    }

    [Theory]
    [InlineData("label", "label")]
    [InlineData("a\tb", "a\\tb")]
    [InlineData("\u0085", "\\u0085")]
    [InlineData("\uD83D\uDE00", "\uD83D\uDE00")]
    [InlineData("a\\nb", "a\\\\nb")]
    [InlineData("a\u202Eb", "a\\u202Eb")]
    [InlineData("\u2066x\u2069", "\\u2066x\\u2069")]
    [InlineData("\u200E\u200F\u061C\uFEFF\u200B", "\\u200E\\u200F\\u061C\\uFEFF\\u200B")]
    [InlineData("\u00AD", "\\u00AD")]
    public void Cut_EscapesControlCharacters_AndKeepsOtherText(string text, string expected)
    {
        SimDataEncoder.Cut(text).Should().Be(expected);
    }

    [Theory]
    [InlineData(0xE0001)]
    [InlineData(0xE0020)]
    [InlineData(0xE007F)]
    [InlineData(0x1D173)]
    [InlineData(0x1D17A)]
    [InlineData(0x110BD)]
    [InlineData(0x13430)]
    [InlineData(0x1343F)]
    public void Printable_FormatCharacterAboveTheFirstPlane_IsEscapedWithEightDigits(int codePoint)
    {
        var text = "a" + char.ConvertFromUtf32(codePoint) + "b";

        MessageText.Printable(text).Should().Be(string.Create(CultureInfo.InvariantCulture, $"a\\U{codePoint:X8}b"));
        SimDataEncoder.Cut(text).Should().Be(string.Create(CultureInfo.InvariantCulture, $"a\\U{codePoint:X8}b"));
    }

    [Fact]
    public void Printable_CleanText_IsTheSameString_AndAnEmojiStays()
    {
        var text = "caf\u00E9 \uD83D\uDE00 \uD800\uDC00";

        MessageText.Printable(text).Should().BeSameAs(text);
    }

    [Fact]
    public void Printable_EscapesTheJoiners_UnlessTheCallerKeepsThem()
    {
        // The default, which every caller but the stderr lines of the CLI (CliContext.OneLine) uses, escapes U+200C and
        // U+200D as every other format character. keepJoiners keeps those two only.
        MessageText.Printable("a\u200Cb\u200Dc").Should().Be(@"a\u200Cb\u200Dc");
        MessageText.Printable("a\u200Cb\u200Dc", escapeBackslash: false).Should().Be(@"a\u200Cb\u200Dc");
        MessageText.Printable("a\u200Cb\u200Dc\u200B\u202E\\", keepJoiners: true).Should().Be("a\u200Cb\u200Dc" + @"\u200B\u202E\\");
    }

    [Fact]
    public void Cut_DoesNotSplitAFormatCharacterAboveTheFirstPlane()
    {
        // The cut at 64 units falls inside the pair of U+E0001: the pair goes, as for any pair.
        var text = new string('x', 63) + char.ConvertFromUtf32(0xE0001) + "yyy";

        SimDataEncoder.Cut(text).Should().Be(new string('x', 63) + "\u2026");
    }

    [Fact]
    public void Cut_LoneSurrogates_AreEscaped()
    {
        // Not in InlineData: an attribute cannot hold half a pair, the compiler stores U+FFFD.
        SimDataEncoder.Cut("\uD800x").Should().Be("\\uD800x");
        SimDataEncoder.Cut("x\uDC00").Should().Be("x\\uDC00");
    }

    [Fact]
    public void Cut_LongTextOfControlCharacters_StaysShort()
    {
        var cut = SimDataEncoder.Cut(new string('\u001B', 1_000));

        cut.Should().Be(string.Concat(Enumerable.Repeat("\\u001B", 64)) + "\u2026");
    }

    [Fact]
    public void ToXml_InfinityAndNaN_ComeBack()
    {
        foreach (var value in new[] { float.PositiveInfinity, float.NegativeInfinity, float.NaN })
        {
            var data = SampleData;
            var position = data.AsSpan().IndexOf(Convert.FromHexString("CDCCCC3D"));
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(position), value);

            SimDataXml.TryToExactXml(data, out var xml).Should().BeTrue(value.ToString(CultureInfo.InvariantCulture));
            SimDataXml.FromXml(xml).Should().Equal(data);
        }
    }

    // ---- Item 2: only the attributes of SimData XML ----

    [Theory]
    [InlineData("<SimData version=\"0x00000101\" u=\"0x00000000\">", "<SimData version=\"0x00000101\" u=\"0x00000000\" x=\"1\">", 2, "x")]
    [InlineData("<Instances>", "<Instances a=\"1\">", 3, "a")]
    [InlineData("<I name=\"sample\" schema=\"Sample\" type=\"Object\">", "<I name=\"sample\" schema=\"Sample\" typ=\"Object\">", 4, "typ")]
    [InlineData("<T name=\"label\">", "<T name=\"label\" type=\"String\">", 5, "type")]
    [InlineData("<L name=\"numbers\">", "<L name=\"numbers\" schema=\"Flags\">", 6, "schema")]
    [InlineData("<T type=\"Int64\">5</T>", "<T type=\"Int64\" name=\"n\">5</T>", 7, "name")]
    [InlineData("<V name=\"pick\" variant=\"0x00000010\" schema=\"Flags\">", "<V name=\"pick\" variant=\"0x00000010\" shcema=\"Flags\">", 10, "shcema")]
    [InlineData("<Schema name=\"Flags\" schema_hash=\"0x22222222\">", "<Schema name=\"Flags\" schema_hash=\"0x22222222\" xmlns:x=\"urn:x\">", 27, "xmlns:x")]
    [InlineData("<Columns>\n        <Column name=\"a\"", "<Columns xml:space=\"preserve\">\n        <Column name=\"a\"", 28, "xml:space")]
    [InlineData("<Column name=\"a\" type=\"Boolean\" flags=\"0x00000000\"/>", "<Column name=\"a\" type=\"Boolean\" flag=\"0x00000000\"/>", 29, "flag")]
    public void FromXml_AttributeThatSimDataDoesNotHaveThere_IsRefusedWithItsLine(string oldText, string newText, int line, string attribute)
    {
        Sample.Split(oldText).Should().HaveCount(2, "the text to replace must occur once");
        var xml = Sample.Replace(oldText, newText, StringComparison.Ordinal);

        var act = () => ToBinary(xml);
        var encode = () => SimDataEncoder.Encode(XDocument.Parse(xml, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace));

        act.Should().Throw<ResourceFormatException>().WithMessage($"*line {line} has the attribute '{attribute}'*");
        encode.Should().Throw<ResourceFormatException>().WithMessage($"*line {line} has the attribute '{attribute}'*");
    }
}
