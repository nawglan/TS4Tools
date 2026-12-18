// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72 (DATA header), lines
//   211-236 (structure and field table), lines 416-427 (field); Util.cs line 12 (null offset 0x80000000).
// Legacy has no writer for a packed XML document. The layout written here is the one that every binary state
// machine of the game has (see src/TS4Tools.Wrappers/AsmResource/PackedXml.cs).

namespace TS4Tools.TestShared;

/// <summary>
/// Builds the binary (packed XML) form of an XML tree for tests: a DATA container with one document row, the node and
/// attribute rows, the pointer lists and the string table. Nothing is shared between nodes, except a child with a
/// <see cref="Repeat"/> annotation.
/// </summary>
internal static class PackedXmlFixture
{
    private const uint Null = 0x80000000;

    /// <summary>The position of the document row in the data that <see cref="Encode(XElement)"/> writes.</summary>
    public const int DocumentRowAt = 56;

    /// <summary>The offset of the <c>string_table</c> field (its pointer, then its count) in the document row.</summary>
    public const int StringTableField = 12;

    /// <summary>
    /// An annotation for a child element: its parent lists it <paramref name="Count"/> times, so that the decoded tree
    /// has that many copies of one stored element (the sharing that the game uses for equal subtrees).
    /// </summary>
    public sealed record Repeat(int Count);

    /// <summary>Encodes <paramref name="xml"/> (white space between elements is dropped).</summary>
    public static byte[] Encode(string xml) => Encode(XElement.Parse(xml));

    public static byte[] Encode(XElement root)
    {
        var strings = new List<string>();
        var stringIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        int Str(string value)
        {
            if (!stringIndex.TryGetValue(value, out int index))
            {
                strings.Add(value);
                index = strings.Count - 1;
                stringIndex[value] = index;
            }
            return index;
        }

        // Text nodes come first in the node rows, then the elements; the root is the last row.
        var texts = root.DescendantNodesAndSelf().OfType<XText>().Where(t => !string.IsNullOrWhiteSpace(t.Value)).ToList();
        var elements = root.DescendantsAndSelf().Reverse().ToList();
        var rows = new List<XNode>([.. texts, .. elements]);
        var rowIndex = new Dictionary<XNode, int>(ReferenceEqualityComparer.Instance);
        foreach (var row in rows)
            rowIndex[row] = rowIndex.Count;

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var fixups = new List<(long At, Func<long> Target)>();
        void Rel(Func<long> target)
        {
            fixups.Add((ms.Position, target));
            w.Write(0u);
        }

        long tableInfo = 0, documentRow = 0, nodeRows = 0, attrRows = 0, stringTable = 0, schemas = 0;
        var attrIndex = new Dictionary<XAttribute, int>();
        foreach (var attribute in elements.SelectMany(e => e.Attributes()))
            attrIndex[attribute] = attrIndex.Count;
        var attrLists = new Dictionary<XElement, long>();
        var childLists = new Dictionary<XElement, long>();
        var stringOffsets = new List<long>();
        var names = new Dictionary<string, long>();

        // Header (version 0x101 has one unused value after the counts).
        w.Write("DATA"u8);
        w.Write(0x101u);
        Rel(() => tableInfo);
        w.Write(1);
        Rel(() => schemas);
        w.Write(3);
        w.Write(0xFFFFFFFFu);

        // One table: the document.
        tableInfo = ms.Position;
        Rel(() => names["documents"]);
        w.Write(0u);
        Rel(() => schemas);
        w.Write(13u);
        w.Write(20u);
        Rel(() => documentRow);
        w.Write(1u);

        documentRow = ms.Position;
        if (documentRow != DocumentRowAt)
            throw new InvalidOperationException($"the document row is at {documentRow}, not at {DocumentRowAt}");
        Rel(() => nodeRows + 12L * texts.Count);                 // first_element
        Rel(() => nodeRows + 12L * (rows.Count - 1));            // top_element
        w.Write((uint)elements.Count);                           // element_count
        Rel(() => stringTable);                                  // string_table
        long stringCountAt = ms.Position;
        w.Write(0u);

        nodeRows = ms.Position;
        foreach (var node in rows)
        {
            if (node is XText text)
            {
                w.Write((uint)Str(text.Value));
                w.Write(Null);
                w.Write(Null);
                continue;
            }
            var element = (XElement)node;
            w.Write((uint)Str(element.Name.LocalName));
            if (element.HasAttributes) Rel(() => attrLists[element]);
            else w.Write(Null);
            if (element.Nodes().Any(n => n is XElement || (n is XText t && !string.IsNullOrWhiteSpace(t.Value)))) Rel(() => childLists[element]);
            else w.Write(Null);
        }

        attrRows = ms.Position;
        foreach (var attribute in attrIndex.Keys)
        {
            w.Write((uint)Str(attribute.Name.LocalName));
            w.Write((uint)Str(attribute.Value));
        }

        foreach (var element in elements)
        {
            if (element.HasAttributes)
            {
                attrLists[element] = ms.Position;
                foreach (var attribute in element.Attributes())
                {
                    long target = attrRows + 8L * attrIndex[attribute];
                    Rel(() => target);
                }
                w.Write(Null);
            }
            var children = element.Nodes().Where(n => n is XElement || (n is XText t && !string.IsNullOrWhiteSpace(t.Value))).ToList();
            if (children.Count > 0)
            {
                childLists[element] = ms.Position;
                foreach (var child in children)
                {
                    long target = nodeRows + 12L * rowIndex[child];
                    int times = child.Annotation<Repeat>()?.Count ?? 1;
                    for (int i = 0; i < times; i++)
                        Rel(() => target);
                }
                w.Write(Null);
            }
        }

        stringTable = ms.Position;
        for (int i = 0; i < strings.Count; i++)
        {
            int index = i;
            Rel(() => stringOffsets[index]);
        }
        foreach (var value in strings)
        {
            stringOffsets.Add(ms.Position);
            w.Write(Encoding.UTF8.GetBytes(value));
            w.Write((byte)0);
        }
        while (ms.Position % 4 != 0) w.Write((byte)0);

        // Structures, their fields and the names.
        (string Name, int Size, (string Field, int Offset)[] Fields)[] layout =
        [
            ("PackedXmlDocument", 20, [("element_count", 8), ("first_element", 0), ("top_element", 4), ("string_table", 12)]),
            ("PackedXmlNode", 12, [("children", 8), ("text", 0), ("attrs", 4)]),
            ("PackedXmlAttribute", 8, [("value", 4), ("name", 0)]),
        ];
        var fieldTables = new long[layout.Length];
        schemas = ms.Position;
        for (int i = 0; i < layout.Length; i++)
        {
            int index = i;
            Rel(() => names[layout[index].Name]);
            w.Write(0u);
            w.Write(0u);
            w.Write((uint)layout[i].Size);
            Rel(() => fieldTables[index]);
            w.Write((uint)layout[i].Fields.Length);
        }
        for (int i = 0; i < layout.Length; i++)
        {
            fieldTables[i] = ms.Position;
            foreach (var (field, offset) in layout[i].Fields)
            {
                string key = layout[i].Name + "." + field;
                Rel(() => names[key]);
                w.Write(0u);
                w.Write((ushort)7);
                w.Write((ushort)0);
                w.Write((uint)offset);
                w.Write(Null);
            }
        }
        void Name(string key, string value)
        {
            names[key] = ms.Position;
            w.Write(Encoding.UTF8.GetBytes(value));
            w.Write((byte)0);
        }
        Name("documents", "documents");
        foreach (var (name, _, fields) in layout)
        {
            Name(name, name);
            foreach (var (field, _) in fields)
                Name(name + "." + field, field);
        }

        w.Flush();
        var bytes = ms.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)stringCountAt), (uint)strings.Count);
        foreach (var (at, target) in fixups)
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan((int)at), (int)(target() - at));
        return bytes;
    }
}
