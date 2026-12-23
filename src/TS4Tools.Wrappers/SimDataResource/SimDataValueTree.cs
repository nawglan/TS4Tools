// Source: legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 48-72, 211-236, 416-427 and
// 572-593 (the structures of SimData). Legacy has no counterpart of this tree: it reads the tables and does not follow
// objects, vectors and variants. The tree is read from the XML of SimDataXml.ToXml, the form of Sims 4 Studio, which
// the conversion tests check against game data.

namespace TS4Tools.Wrappers;

/// <summary>The kind of a value of a SimData instance, as the XML form of Sims 4 Studio writes it.</summary>
internal enum SimDataValueKind
{
    /// <summary><c>&lt;T&gt;</c>: a number, a text, a key or a vector of floats.</summary>
    Text,

    /// <summary><c>&lt;U&gt;</c>: an object with columns.</summary>
    Object,

    /// <summary><c>&lt;L&gt;</c>: a vector.</summary>
    Vector,

    /// <summary><c>&lt;V&gt;</c>: a variant (a choice hash and an optional value).</summary>
    Variant,
}

/// <summary>One value of a SimData instance.</summary>
internal sealed class SimDataValue
{
    /// <summary>The kind of the element.</summary>
    public SimDataValueKind Kind { get; init; }

    /// <summary>The type of the value (the column type, or the type of a vector item or variant value); null when unknown.</summary>
    public SimDataType? Type { get; init; }

    /// <summary>The text of a <see cref="SimDataValueKind.Text"/> value (empty for an empty text).</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>The schema of an object, or of the object of a variant.</summary>
    public string? Schema { get; init; }

    /// <summary>The columns of an object, or of the object of a variant (when <see cref="Schema"/> is set).</summary>
    public List<KeyValuePair<string, SimDataValue>> Columns { get; } = [];

    /// <summary>The items of a vector.</summary>
    public List<SimDataValue> Items { get; } = [];

    /// <summary>The choice hash of a variant.</summary>
    public uint Choice { get; init; }

    /// <summary>The value of a variant that holds a value other than an object; null when it holds none.</summary>
    public SimDataValue? Value { get; set; }

    /// <summary>True for a variant that holds a value (an object or another value).</summary>
    public bool HasVariantValue => Value is not null || Schema is not null;

    /// <summary>
    /// The XML element that the value was read from, when the tree keeps its elements (see
    /// <see cref="SimDataValueTree.Read(ReadOnlyMemory{byte}, bool, out ReadOnlyMemory{byte})"/>); else null.
    /// </summary>
    public XElement? Element { get; init; }
}

/// <summary>One instance (one row of a named table) of a SimData resource.</summary>
internal sealed class SimDataInstanceValue
{
    public required string Name { get; init; }

    public required string Schema { get; init; }

    public List<KeyValuePair<string, SimDataValue>> Columns { get; } = [];

    /// <summary>The <c>&lt;I&gt;</c> element of the instance, when the tree keeps its elements; else null.</summary>
    public XElement? Element { get; init; }
}

/// <summary>The instances of a SimData resource as a tree, read from the XML that <see cref="SimDataXml.ToXml"/> writes.</summary>
internal sealed class SimDataValueTree
{
    private SimDataValueTree(List<SimDataInstanceValue> instances, XDocument? document)
    {
        Instances = instances;
        Document = document;
    }

    public List<SimDataInstanceValue> Instances { get; }

    /// <summary>
    /// The XML document that the tree was read from, when the tree keeps its elements; else null. A change of the text
    /// of an element and <see cref="SimDataXml.FromXml"/> of the document write a value (see <see cref="SimDataTuningUpdate"/>).
    /// </summary>
    public XDocument? Document { get; }

    /// <summary>
    /// Reads SimData in the binary form, or in the XML form of Sims 4 Studio (data that starts with <c>&lt;</c> after a
    /// byte order mark and white space). The XML form is converted to binary and back, so that it gets the checks of
    /// the conversion and the same tree as the binary form.
    /// </summary>
    /// <exception cref="ResourceFormatException">The data is not valid SimData, or passes a limit of the conversion.</exception>
    public static SimDataValueTree Read(ReadOnlyMemory<byte> data) => Read(data, keepElements: false, out _);

    /// <summary>
    /// <see cref="Read(ReadOnlyMemory{byte})"/>, and the binary form of the data. With <paramref name="keepElements"/>
    /// the tree keeps its XML document and each value its element, so that an update can change the text of a value.
    /// The check does not keep them: the document would stay in memory for the whole comparison.
    /// </summary>
    /// <exception cref="ResourceFormatException">The data is not valid SimData, or passes a limit of the conversion.</exception>
    public static SimDataValueTree Read(ReadOnlyMemory<byte> data, bool keepElements, out ReadOnlyMemory<byte> binary)
    {
        binary = IsXml(data.Span) ? SimDataXml.FromXml(data) : data;
        return Parse(SimDataXml.ToXml(binary), keepElements);
    }

    /// <summary>True for data that starts with <c>&lt;</c> after a byte order mark (UTF-8 or UTF-16) and white space.</summary>
    internal static bool IsXml(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith("\uFEFF"u8))
            data = data[3..];
        else if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || data.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
            data = data[2..];
        return data.TrimStart(" \t\r\n\0"u8).StartsWith("<"u8);
    }

    private static SimDataValueTree Parse(byte[] xml, bool keepElements)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreWhitespace = true,
            IgnoreComments = true,
        };
        using var stream = new MemoryStream(xml, writable: false);
        var document = XDocument.Load(XmlReader.Create(stream, settings));
        var root = document.Root ?? throw new ResourceFormatException("The SimData XML has no root.");

        // The column types of each schema. Two schemas can have one name (two versions); a column whose type differs
        // between them has no known type.
        var types = new Dictionary<string, Dictionary<string, SimDataType?>>(StringComparer.Ordinal);
        foreach (var schema in root.Element("Schemas")?.Elements("Schema") ?? [])
        {
            string name = (string?)schema.Attribute("name") ?? string.Empty;
            if (!types.TryGetValue(name, out var columns))
                types.Add(name, columns = new Dictionary<string, SimDataType?>(StringComparer.Ordinal));
            foreach (var column in schema.Element("Columns")?.Elements("Column") ?? [])
            {
                string columnName = (string?)column.Attribute("name") ?? string.Empty;
                SimDataType? type = SimDataTypes.TryParse((string?)column.Attribute("type") ?? string.Empty, out var t) ? t : null;
                if (columns.TryGetValue(columnName, out var known) && known != type)
                    type = null;
                columns[columnName] = type;
            }
        }

        var instances = new List<SimDataInstanceValue>();
        foreach (var element in root.Element("Instances")?.Elements("I") ?? [])
        {
            var instance = new SimDataInstanceValue
            {
                Name = (string?)element.Attribute("name") ?? string.Empty,
                Schema = (string?)element.Attribute("schema") ?? string.Empty,
                Element = keepElements ? element : null,
            };
            ReadColumns(element, instance.Schema, instance.Columns, types, keepElements);
            instances.Add(instance);
        }

        return new SimDataValueTree(instances, keepElements ? document : null);
    }

    private static void ReadColumns(XElement parent, string schema, List<KeyValuePair<string, SimDataValue>> columns,
        Dictionary<string, Dictionary<string, SimDataType?>> types, bool keep)
    {
        types.TryGetValue(schema, out var columnTypes);
        foreach (var child in parent.Elements())
        {
            string name = (string?)child.Attribute("name") ?? string.Empty;
            SimDataType? type = columnTypes is not null && columnTypes.TryGetValue(name, out var t) ? t : null;
            columns.Add(new(name, Value(child, type, types, keep)));
        }
    }

    private static SimDataValue Value(XElement element, SimDataType? type, Dictionary<string, Dictionary<string, SimDataType?>> types,
        bool keep)
    {
        var kept = keep ? element : null;
        // An item of a vector and the value of a variant name their type; a column takes it from its schema.
        if (element.Attribute("type") is { } typeAttribute && SimDataTypes.TryParse(typeAttribute.Value, out var own))
            type = own;
        switch (element.Name.LocalName)
        {
            case "U":
            {
                var value = new SimDataValue
                {
                    Kind = SimDataValueKind.Object,
                    Type = SimDataType.Object,
                    Schema = (string?)element.Attribute("schema"),
                    Element = kept,
                };
                ReadColumns(element, value.Schema ?? string.Empty, value.Columns, types, keep);
                return value;
            }

            case "L":
            {
                var value = new SimDataValue { Kind = SimDataValueKind.Vector, Type = SimDataType.Vector, Element = kept };
                foreach (var item in element.Elements())
                    value.Items.Add(Value(item, null, types, keep));
                return value;
            }

            case "V":
            {
                string choiceText = (string?)element.Attribute("variant") ?? "0";
                uint.TryParse(choiceText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? choiceText[2..] : choiceText,
                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint choice);
                var value = new SimDataValue
                {
                    Kind = SimDataValueKind.Variant,
                    Type = SimDataType.Variant,
                    Choice = choice,
                    Schema = (string?)element.Attribute("schema"),
                    Element = kept,
                };
                if (value.Schema is not null)
                    ReadColumns(element, value.Schema, value.Columns, types, keep);
                else if (element.Elements().FirstOrDefault() is { } inner)
                    value.Value = Value(inner, null, types, keep);
                return value;
            }

            default:
                return new SimDataValue { Kind = SimDataValueKind.Text, Type = type, Text = element.Value, Element = kept };
        }
    }
}
