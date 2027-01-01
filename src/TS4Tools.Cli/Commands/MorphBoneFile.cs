// No legacy equivalent. TS4 MorphMaker takes the values of a bone delta in a form, one bone at a time
// (legacy_references/TS4MorphMaker/src/MakeBoneDelta.cs lines 215-264, SaveBone: the nine values of the offset, the
// scale and the rotation of a bone, which a new bone has as 0, lines 353-375). A command line has no form, so
// 'morph bonedelta' reads the same values for each bone from a JSON file. Planned differences from legacy:
// - The file names a bone by its name or by its FNV-32 hash, where MorphMaker picks it from the list of the bones of
//   its rig.
// - A file that names one bone twice (by name or by hash) is refused. MorphMaker adds a new adjustment each time
//   (BOND_NewBone_button_Click, MakeBoneDelta.cs lines 169-192) and checks no bone against the others (SaveBone,
//   lines 215-264), so its BOND can hold two adjustments for one slot hash, and the library builder takes them too
//   (BoneDeltaBuilder.Build). Reason: in a file that a user writes by hand, a second entry for a bone is most likely a
//   mistake (a copied entry whose bone was not changed), and one entry holds all the values of a bone. No BOND with
//   two adjustments for one bone was tried in the game.
// - A file with no bone is refused. MorphMaker can save a BOND with no adjustment when the user deletes every row
//   (BOND_dataGridView_CellClick, lines 145-157, and SaveBone, line 217). Reason: a BOND with no adjustment moves no
//   bone, so such a file is most likely a mistake.
// - The file has at most 16 MiB and at most 10,000 bones (the most that the BOND reader takes). MorphMaker has no such
//   limit. Reason: the tool reads the whole file into memory, and a BOND with more adjustments does not read back.

using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli.Commands;

/// <summary>One bone of the file: the values, and the text that names the entry in a message.</summary>
internal sealed record MorphBoneEntry(BoneEdit Edit, string Label);

/// <summary>
/// The JSON file of <c>morph bonedelta</c>: <c>{ "bones": [ { "bone": "b__Head__", "offset": [x, y, z], "scale":
/// [x, y, z], "rotation": [x, y, z] } ] }</c>. A bone is <c>"bone"</c> (a name) or <c>"hash"</c> (a number, or a text
/// <c>0x...</c>), exactly one of them. The file is read strictly: an unknown or repeated property, a value of the
/// wrong type, an array with another number of items than 3, a number that is not finite, the same bone twice, no
/// bone, or more bones than a BOND holds is an error that names the entry (counted from 1) and the property.
/// </summary>
internal static class MorphBoneFile
{
    /// <summary>The largest file that is read (16 MiB): a BOND of the most bones takes a small part of it.</summary>
    internal const long MaxFileBytes = 16L * 1024 * 1024;

    /// <summary>Reads the file.</summary>
    /// <exception cref="CliException">The file is missing, too large, or not a valid bone file.</exception>
    public static async Task<List<MorphBoneEntry>> ReadAsync(string path, CliContext context)
    {
        byte[] data = await LimitedFile.ReadAsync(path, MaxFileBytes, "a bone file", context.CancellationToken)
            .ConfigureAwait(false);
        try
        {
            return Parse(data);
        }
        catch (FormatException ex)
        {
            throw new CliException($"{path}: {context.Redactor.Redact(ex.Message)}");
        }
        catch (JsonException ex)
        {
            throw new CliException($"{path}: not valid JSON{JsonPlace(ex)}: {JsonText(context.Redactor.Redact(ex.Message))}");
        }
    }

    /// <summary>
    /// The place of a JSON error as a user counts it: the line and the byte in the line, both from 1. The reader counts
    /// both from 0, and its message gives them in that form, so that an editor shows the fault one line later.
    /// </summary>
    internal static string JsonPlace(JsonException ex) => ex.LineNumber is long line && ex.BytePositionInLine is long at
        ? string.Create(CultureInfo.InvariantCulture, $" (line {line + 1}, byte {at + 1})")
        : "";

    /// <summary>
    /// The message of the reader without its own place (<see cref="JsonPlace"/> gives the place) and without its advice
    /// to change the reader options, which a user of the command cannot do. <paramref name="text"/> is the message
    /// after the redactor.
    /// </summary>
    internal static string JsonText(string text)
    {
        const string Place = " LineNumber: ";
        const string Advice = " Change the reader options.";
        int place = text.IndexOf(Place, StringComparison.Ordinal);
        if (place >= 0)
            text = text[..place];
        text = text.TrimEnd();
        return text.EndsWith(Advice, StringComparison.Ordinal) ? text[..^Advice.Length] : text;
    }

    /// <summary>The bones of the file data.</summary>
    /// <exception cref="FormatException">The data is valid JSON but no valid bone file.</exception>
    /// <exception cref="JsonException">The data is not valid JSON.</exception>
    internal static List<MorphBoneEntry> Parse(ReadOnlySpan<byte> data)
    {
        // A UTF-8 byte order mark is not JSON, and an editor can write one.
        if (data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            data = data[3..];
        var reader = new Utf8JsonReader(data, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,
        });
        Next(ref reader);
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new FormatException("the file must hold one JSON object with the property \"bones\"");

        List<MorphBoneEntry>? bones = null;
        while (true)
        {
            Next(ref reader);
            if (reader.TokenType == JsonTokenType.EndObject)
                break;
            string property = Text(ref reader, "a property name of the file");
            if (property != "bones")
                throw new FormatException($"the file has the property \"{Name(property)}\"; the only property is \"bones\"");
            if (bones is not null)
                throw new FormatException("the file has the property \"bones\" more than once");
            Next(ref reader);
            bones = ReadBones(ref reader);
        }
        // Valid JSON has nothing after the object; the reader refuses more data.
        if (reader.Read())
            throw new FormatException("the file has data after its object");
        if (bones is null)
            throw new FormatException("the file has no property \"bones\"");
        // Planned difference from legacy (see the file header): MorphMaker can save a BOND with no adjustment.
        if (bones.Count == 0)
            throw new FormatException("\"bones\" has no bone");
        return bones;
    }

    private static List<MorphBoneEntry> ReadBones(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new FormatException("\"bones\" must be an array of objects");
        List<MorphBoneEntry> bones = [];
        var first = new Dictionary<uint, int>();
        while (true)
        {
            Next(ref reader);
            if (reader.TokenType == JsonTokenType.EndArray)
                return bones;
            int number = bones.Count + 1;
            if (bones.Count == BondBlock.MaxAdjustmentCount)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture,
                    $"bone entry {number}: \"bones\" has more than {BondBlock.MaxAdjustmentCount} bones, the most that a BOND holds"));
            }
            var entry = ReadBone(ref reader, number);
            // Planned difference from legacy (see the file header): MorphMaker takes two adjustments for one bone.
            if (first.TryGetValue(entry.Edit.BoneHash, out int earlier))
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Label}: the bone of bone entry {earlier} again (the same hash); name each bone one time"));
            }
            first.Add(entry.Edit.BoneHash, number);
            bones.Add(entry);
        }
    }

    private static MorphBoneEntry ReadBone(ref Utf8JsonReader reader, int number)
    {
        string at = string.Create(CultureInfo.InvariantCulture, $"bone entry {number}");
        if (reader.TokenType != JsonTokenType.StartObject)
            throw new FormatException($"{at}: an entry of \"bones\" must be an object");
        string? name = null;
        uint? hash = null;
        double[]? offset = null, scale = null, rotation = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (true)
        {
            Next(ref reader);
            if (reader.TokenType == JsonTokenType.EndObject)
                break;
            string property = Text(ref reader, $"{at}: a property name");
            if (!seen.Add(property))
                throw new FormatException($"{at}: the property \"{Name(property)}\" is given more than once");
            Next(ref reader);
            switch (property)
            {
                case "bone":
                    if (reader.TokenType != JsonTokenType.String)
                        throw new FormatException($"{at}: \"bone\" must be a text, the bone name");
                    name = Text(ref reader, $"{at}: \"bone\"");
                    if (name.Length == 0)
                        throw new FormatException($"{at}: \"bone\" is empty");
                    break;
                case "hash":
                    hash = ReadHash(ref reader, at);
                    break;
                case "offset":
                    offset = ReadVector(ref reader, at, property);
                    break;
                case "scale":
                    scale = ReadVector(ref reader, at, property);
                    break;
                case "rotation":
                    rotation = ReadVector(ref reader, at, property);
                    break;
                default:
                    throw new FormatException(
                        $"{at}: the property \"{Name(property)}\" is not known (the properties are \"bone\", \"hash\", \"offset\", \"scale\" and \"rotation\")");
            }
        }
        if ((name is null) == (hash is null))
            throw new FormatException($"{at}: give \"bone\" (a name) or \"hash\", exactly one of them");

        uint boneHash = hash ?? BoneDeltaBuilder.BoneHash(name!);
        string label = name is not null
            ? $"{at} ('{Name(name)}')"
            : string.Create(CultureInfo.InvariantCulture, $"{at} (hash 0x{boneHash:X8})");
        var edit = new BoneEdit
        {
            BoneHash = boneHash,
            OffsetX = offset?[0] ?? 0,
            OffsetY = offset?[1] ?? 0,
            OffsetZ = offset?[2] ?? 0,
            ScaleX = scale?[0] ?? 0,
            ScaleY = scale?[1] ?? 0,
            ScaleZ = scale?[2] ?? 0,
            RotationX = rotation?[0] ?? 0,
            RotationY = rotation?[1] ?? 0,
            RotationZ = rotation?[2] ?? 0,
        };
        return new MorphBoneEntry(edit, label);
    }

    /// <summary>A hash: a number from 0 to 0xFFFFFFFF, or a text "0x" and 1 to 8 hex digits.</summary>
    private static uint ReadHash(ref Utf8JsonReader reader, string at)
    {
        if (reader.TokenType == JsonTokenType.Number && TryUInt32(ref reader, $"{at}: \"hash\"", out uint number))
            return number;
        if (reader.TokenType == JsonTokenType.String)
        {
            string text = Text(ref reader, $"{at}: \"hash\"");
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && text.Length is > 2 and <= 10
                && uint.TryParse(text.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
                return value;
        }
        throw new FormatException($"{at}: \"hash\" must be a number from 0 to 4294967295, or a text '0x' and 1 to 8 hex digits");
    }

    /// <summary>An array of exactly 3 finite numbers.</summary>
    private static double[] ReadVector(ref Utf8JsonReader reader, string at, string property)
    {
        string rule = $"{at}: \"{property}\" must be an array of 3 numbers";
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new FormatException(rule);
        List<double> values = [];
        while (true)
        {
            Next(ref reader);
            if (reader.TokenType == JsonTokenType.EndArray)
                break;
            if (reader.TokenType != JsonTokenType.Number)
                throw new FormatException(rule);
            if (!TryDouble(ref reader, $"{at}: \"{property}\"", out double value) || !double.IsFinite(value))
                throw new FormatException($"{at}: \"{property}\" has a number that is too large for a double");
            if (values.Count == 3)
                throw new FormatException(rule + ", and it has more");
            values.Add(value);
        }
        if (values.Count != 3)
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{rule}, and it has {values.Count}"));
        return [.. values];
    }

    /// <summary>
    /// A text of the file (a property name, a bone name) for a message: at most 40 characters
    /// (<see cref="TS4Tools.Morphs.Meshes.MessageText.Quote"/>), with each character that a reader cannot see as it is
    /// written as an escape (<see cref="MessageText.Printable"/>), so that a name with a line end or ESC cannot forge
    /// a line of stderr or send a terminal sequence.
    /// </summary>
    private static string Name(string text) => MessageText.Printable(TS4Tools.Morphs.Meshes.MessageText.Quote(text));

    // Every value of the file is read through one of the three methods below. The reader throws
    // InvalidOperationException for a text that is not valid UTF-8 or that holds the escape of half a surrogate pair
    // (\ud800), and for a read of a token of another type. Each method turns that into the FormatException that names
    // the place, so that the message names the file (ReadAsync) and the entry, and never only an exception type.

    /// <summary>The text of the current token: a property name or a string value.</summary>
    /// <param name="reader">The reader, at a property name or a string.</param>
    /// <param name="place">The place for the message: <c>bone entry 2: "bone"</c>.</param>
    /// <exception cref="FormatException">The text is not valid.</exception>
    private static string Text(ref Utf8JsonReader reader, string place)
    {
        try
        {
            return reader.GetString() ?? throw new FormatException($"{place} is not a text");
        }
        catch (InvalidOperationException)
        {
            throw new FormatException(
                $"{place} is not valid text: it has bytes that are not UTF-8, or the escape of half a surrogate pair");
        }
    }

    /// <summary><see cref="Utf8JsonReader.TryGetUInt32"/>, with the rule of <see cref="Text"/> for a reader failure.</summary>
    private static bool TryUInt32(ref Utf8JsonReader reader, string place, out uint value)
    {
        try
        {
            return reader.TryGetUInt32(out value);
        }
        catch (InvalidOperationException)
        {
            throw new FormatException($"{place} is not a number");
        }
    }

    /// <summary><see cref="Utf8JsonReader.TryGetDouble"/>, with the rule of <see cref="Text"/> for a reader failure.</summary>
    private static bool TryDouble(ref Utf8JsonReader reader, string place, out double value)
    {
        try
        {
            return reader.TryGetDouble(out value);
        }
        catch (InvalidOperationException)
        {
            throw new FormatException($"{place} is not a number");
        }
    }

    /// <summary>Reads the next token. The end of the data before the end of the object is an error.</summary>
    private static void Next(ref Utf8JsonReader reader)
    {
        if (!reader.Read())
            throw new FormatException("the file ends before the end of its object");
    }
}
