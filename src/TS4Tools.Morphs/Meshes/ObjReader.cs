// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 185-340 (the constructor OBJ(StreamReader)), with the
// nested types of lines 635-981 that it fills (see ObjMesh.cs).
//
// Planned differences from legacy, each for a file that legacy reads wrong or only after a dialog:
// - Errors. Legacy shows a MessageBox for a line that it cannot read (lines 207-213, 222-228, 238-244, 253-259,
//   310-315) and, after "OK", puts zeros in place of the values or drops the face; "Cancel" leaves a half-built
//   object. A library has no dialog, and a mesh with silent zeros makes a broken morph, so each such line throws
//   MeshFileException with its 1-based line number, and no mesh is returned.
// - Separators. Legacy tests the keyword with StartsWith("v ") and splits on single spaces (lines 194, 199-201),
//   so a line that starts with white space or uses tabs is skipped or misread. Other OBJ writers indent lines and
//   use tabs, so this reader ignores leading spaces and tabs and splits on runs of spaces and tabs.
// - Reading starts at the current position of the stream. Legacy sets BaseStream.Position = 0 (line 187), which
//   fails on a stream that cannot seek.

namespace TS4Tools.Morphs.Meshes;

/// <summary>
/// Reads a Wavefront OBJ file as TS4 MorphMaker does: <c>v</c>, <c>vt</c>, <c>vn</c>, <c>f</c>, <c>g</c> and
/// <c>o</c> lines and the <c>#vid</c> comments of MorphMaker. Other lines are ignored.
/// </summary>
/// <remarks>
/// <para>The text is UTF-8; a byte order mark is accepted (also one of UTF-16 or UTF-32, as the legacy
/// <c>StreamReader</c> does). Bytes that are not valid UTF-8 read as U+FFFD, as in legacy. The stream is read from
/// its current position and is left open.</para>
/// <para>Each line that cannot be read throws <see cref="MeshFileException"/> with
/// <see cref="MeshFileException.Line"/> set. No mesh is returned then.</para>
/// <para>Numbers are read in the invariant culture. A thousands separator is accepted in correct groups of three
/// digits (<c>1,234.500000</c>), because TS4 MorphMaker writes values of 1000 or more that way. NaN and infinity
/// are refused.</para>
/// <para>A face has three corners (one triangle) or four (two triangles: corners 1, 2, 3 and 3, 4, 1). An index
/// counts from 1 and can name an element of a later line: a positive index above the number of elements of the
/// whole file is refused at the end of the file, with the line of the face. A negative index counts back from the
/// last element read so far (-1 is the last one), and one that goes back past the first element is refused at its
/// line, as is index 0. A corner without a texture coordinate or a normal index (<c>1</c>, <c>1//3</c>,
/// <c>1/2/</c>) stores 0 for it.</para>
/// </remarks>
public static class ObjReader
{
    /// <summary>Reads an OBJ file from a stream.</summary>
    /// <param name="stream">The stream, read from its current position. It is left open.</param>
    /// <returns>The mesh.</returns>
    /// <exception cref="MeshFileException">A line of the file cannot be read.</exception>
    public static ObjMesh Read(Stream stream)
    {
        using var reader = OpenReader(stream);
        return Read(reader);
    }

    /// <summary>Reads an OBJ file from a text reader.</summary>
    /// <param name="reader">The reader, read from its current position. It is not disposed.</param>
    /// <returns>The mesh.</returns>
    /// <exception cref="MeshFileException">A line of the file cannot be read.</exception>
    public static ObjMesh Read(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var parser = new ObjParser();
        while (reader.ReadLine() is { } line)
            parser.ParseLine(line);
        return parser.Finish();
    }

    /// <summary>Reads an OBJ file from a stream.</summary>
    /// <param name="stream">The stream, read from its current position. It is left open.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The mesh.</returns>
    /// <exception cref="MeshFileException">A line of the file cannot be read.</exception>
    public static async Task<ObjMesh> ReadAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        using var reader = OpenReader(stream);
        return await ReadAsync(reader, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads an OBJ file from a text reader.</summary>
    /// <param name="reader">The reader, read from its current position. It is not disposed.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The mesh.</returns>
    /// <exception cref="MeshFileException">A line of the file cannot be read.</exception>
    public static async Task<ObjMesh> ReadAsync(TextReader reader, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var parser = new ObjParser();
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            parser.ParseLine(line);
        return parser.Finish();
    }

    private static StreamReader OpenReader(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
            throw new ArgumentException("The stream cannot be read.", nameof(stream));
        return new StreamReader(stream, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true,
            bufferSize: -1, leaveOpen: true);
    }
}

/// <summary>The state of one read of an OBJ file, fed one line at a time.</summary>
// Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 185-340
internal sealed class ObjParser
{
    /// <summary>
    /// The most fields of a line that are stored: the keyword and the four corners of a face. A face with more
    /// corners is only counted, and the other keywords use fewer.
    /// </summary>
    private const int MaxFields = 5;

    /// <summary>The name of the group of faces that come before any <c>g</c> or <c>o</c> line.</summary>
    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 653-657
    internal const string DefaultGroupName = "default";

    private readonly ObjMesh _mesh = new();
    private readonly Dictionary<string, ObjGroup> _groupsByName = new(StringComparer.Ordinal);
    private ObjGroup? _group;
    private int _line;
    private int _firstVertexIdLine;
    private LargestIndex _largestPosition;
    private LargestIndex _largestTexture;
    private LargestIndex _largestNormal;

    /// <summary>Reads the next line of the file.</summary>
    /// <param name="text">The line, without its line break.</param>
    public void ParseLine(string text)
    {
        _line++;
        // Legacy reads the keyword with StartsWith (lines 199-317); see the planned difference on separators at
        // the top of the file. The keyword is found first, and a line with a keyword that is not read (a comment,
        // a material) returns before anything else is read or allocated. A known keyword reads only the fields
        // that it uses: fields after them are ignored (v, vt, vn, #vid, g, o) or only counted (f).
        Span<Range> fields = stackalloc Range[MaxFields];
        int count = Split(text, fields);
        if (count == 0)
            return;
        switch (text.AsSpan()[fields[0]])
        {
            case "v":
                // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 199-214. Fields after the third
                // (the optional w, or vertex colours of some writers) are ignored, as in legacy.
                RequireFields(count, 4, "a position needs 3 numbers");
                _mesh.Positions.Add(new Vector3(
                    ParseFloat(text[fields[1]]), ParseFloat(text[fields[2]]), ParseFloat(text[fields[3]])));
                break;
            case "vt":
                // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 215-229. An optional w is ignored.
                RequireFields(count, 3, "a texture coordinate needs 2 numbers");
                _mesh.TextureCoordinates.Add(new Vector2(ParseFloat(text[fields[1]]), ParseFloat(text[fields[2]])));
                break;
            case "vn":
                // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 230-245
                RequireFields(count, 4, "a normal needs 3 numbers");
                _mesh.Normals.Add(new Vector3(
                    ParseFloat(text[fields[1]]), ParseFloat(text[fields[2]]), ParseFloat(text[fields[3]])));
                break;
            case "#vid":
                // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 246-260
                RequireFields(count, 2, "a #vid line needs a vertex ID");
                if (_mesh.VertexIds.Count == 0)
                    _firstVertexIdLine = _line;
                _mesh.VertexIds.Add(ParseVertexId(text[fields[1]]));
                break;
            case "f":
                ParseFace(text, fields, count);
                break;
            case "g":
            case "o":
                // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 317-338. Only the first name counts, a
                // name that exists (ordinal comparison) selects that group again, and a line with no name is
                // ignored, as in legacy. The dictionary replaces the linear search of lines 323-331, which is
                // quadratic for a file with many groups.
                if (count > 1)
                    _group = GetOrAddGroup(text[fields[1]]);
                break;
            default:
                // Comments, materials, smoothing groups and other keywords: ignored, as in legacy.
                break;
        }
    }

    /// <summary>
    /// Finds the fields of a line (runs of chars other than space and tab) and returns their number. The first
    /// <paramref name="fields"/>.Length fields are stored; the rest are only counted. Only the line of a known
    /// keyword is read past its first field.
    /// </summary>
    internal static int Split(string text, Span<Range> fields)
    {
        int count = 0;
        int i = 0;
        while (true)
        {
            while (i < text.Length && text[i] is ' ' or '\t')
                i++;
            if (i == text.Length)
                return count;
            int start = i;
            while (i < text.Length && text[i] is not (' ' or '\t'))
                i++;
            if (count < fields.Length)
                fields[count] = start..i;
            count++;
            if (count == 1 && !IsKeyword(text.AsSpan(start, i - start)))
                return count;
        }
    }

    // The keywords that ParseLine reads.
    private static bool IsKeyword(ReadOnlySpan<char> word) =>
        word is "v" or "vt" or "vn" or "#vid" or "f" or "g" or "o";

    /// <summary>Checks the whole file and returns the mesh.</summary>
    /// <returns>The mesh.</returns>
    public ObjMesh Finish()
    {
        // Planned difference from legacy: legacy keeps any number of #vid lines (line 251), and a later lookup
        // by position index (lines 141-151) then throws or takes the ID of another vertex. MorphMaker writes one
        // ID for each position (lines 375-383, 414-417), so another count is a damaged file and is refused here.
        if (_mesh.VertexIds.Count != 0 && _mesh.VertexIds.Count != _mesh.Positions.Count)
        {
            throw Error(
                _firstVertexIdLine,
                $"the file has {MessageText.Count(_mesh.VertexIds.Count, "#vid line", "#vid lines")} for {MessageText.Count(_mesh.Positions.Count, "position", "positions")}; "
                + $"it needs one for each position, or none");
        }

        // A positive index can name an element of a later line (legacy resolves the indices after the whole file
        // is read, lines 135-168), so it is checked against the final counts here. When more than one kind of
        // index is too large, the one on the earliest line is reported.
        IndexCheck? worst = null;
        foreach (var check in (ReadOnlySpan<IndexCheck?>)[
                     _largestPosition.Over(_mesh.Positions.Count),
                     _largestTexture.Over(_mesh.TextureCoordinates.Count),
                     _largestNormal.Over(_mesh.Normals.Count)])
        {
            if (check is { } c && (worst is null || c.Line < worst.Value.Line))
                worst = c;
        }

        if (worst is { } w)
        {
            throw Error(
                w.Line,
                $"the {w.Kind} index {w.Index} of the face corner "
                + $"'{MessageText.Quote(w.Field)}' names no {w.Kind}: the file has {w.Count}");
        }

        return _mesh;
    }

    private ObjGroup GetOrAddGroup(string name)
    {
        if (!_groupsByName.TryGetValue(name, out var group))
        {
            group = new ObjGroup(name);
            _groupsByName.Add(name, group);
            _mesh.Groups.Add(group);
        }

        return group;
    }

    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 261-316
    private void ParseFace(string text, ReadOnlySpan<Range> fields, int count)
    {
        // Planned difference from legacy: legacy stores at most 4 corners in a fixed array (line 271). A face
        // with 5 or more corners throws an IndexOutOfRangeException there, and one with fewer than 3 throws in
        // the Face constructor; both end in the dialog of lines 310-315 and the face is dropped. A dropped face
        // leaves a hole in the mesh, so both are refused here with the line number.
        int cornerCount = count - 1;
        if (cornerCount is < 3 or > 4)
            throw Error($"a face needs 3 or 4 corners, this one has {cornerCount}");

        var a = ParseCorner(text[fields[1]]);
        var b = ParseCorner(text[fields[2]]);
        var c = ParseCorner(text[fields[3]]);
        ObjCorner? d = cornerCount == 4 ? ParseCorner(text[fields[4]]) : null;

        // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 263-267: faces before any group go to a
        // group named "default".
        _group ??= GetOrAddGroup(DefaultGroupName);

        // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 304-308: a quad is split into the points
        // 0, 1, 2 and 2, 3, 0.
        _group.Faces.Add(new ObjFace(a, b, c));
        if (d is { } fourth)
            _group.Faces.Add(new ObjFace(c, fourth, a));
    }

    // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 274-302
    private ObjCorner ParseCorner(string field)
    {
        // Planned difference from legacy: legacy reads any number of '/' parts and the Face constructor
        // (lines 948-953) keeps the first three. A fourth part is no OBJ form, so it is refused. The '/' are counted
        // before the split, so that a refused corner of many parts makes no array and no string for each part.
        if (field.AsSpan().Count('/') > 2)
            throw Error($"the face corner '{MessageText.Quote(field)}' has more than 3 parts (more than two '/')");
        var parts = field.Split('/');

        // Planned difference from legacy: legacy stores 0 for an empty position part (lines 278-281), and a
        // later lookup of index 0 - 1 throws. A corner must name a position, so it is refused here.
        if (parts[0].Length == 0)
            throw Error($"the face corner '{MessageText.Quote(field)}' has no position index");

        int position = ParseIndex(parts[0], _mesh.Positions.Count, "position", field, ref _largestPosition);
        int texture = parts.Length > 1 && parts[1].Length > 0
            ? ParseIndex(parts[1], _mesh.TextureCoordinates.Count, "texture coordinate", field, ref _largestTexture)
            : 0;
        int normal = parts.Length > 2 && parts[2].Length > 0
            ? ParseIndex(parts[2], _mesh.Normals.Count, "normal", field, ref _largestNormal)
            : 0;
        return new ObjCorner(position, texture, normal);
    }

    private int ParseIndex(string text, int count, string kind, string field, ref LargestIndex largest)
    {
        // Source: legacy_references/TS4MorphMaker/src/OBJ.cs line 284 (Int32.Parse, invariant culture). Legacy
        // uses NumberStyles.Integer, which also allows white space around the number; a field holds none here.
        if (!int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int index))
        {
            throw IsWholeNumberText(text)
                ? Error($"the {kind} index '{MessageText.Quote(text)}' of the face corner '{MessageText.Quote(field)}' is outside the range -2147483648 to 2147483647")
                : Error($"the {kind} index '{MessageText.Quote(text)}' of the face corner '{MessageText.Quote(field)}' is not a whole number");
        }

        if (index > 0)
        {
            // Legacy resolves a positive index after the whole file is read (GroupPointArray, lines 135-168, called
            // from GEOM.cs line 1155), so a face can name a vertex of a later line. The index is checked against
            // the final counts in Finish; only the largest one of each kind, with its line, is kept for that.
            // Planned difference from legacy: legacy reads past its arrays for an index above the final count
            // and throws an IndexOutOfRangeException; here the error names the index and the line of the face.
            largest.Offer(index, kind, field, _line);
            return index;
        }

        // Planned difference from legacy: legacy adds the count to a negative index (lines 286-300), which gives a
        // 1-based index one too small: -1 names the second-to-last element, and -count gives 0. In OBJ, a negative
        // index counts back from the elements read so far at its line, -1 being the last one, so the 1-based index
        // is count + index + 1. Index 0 names no element.
        int resolved = count + index + 1;
        if (index == 0)
        {
            throw Error(
                $"the {kind} index 0 of the face corner '{MessageText.Quote(field)}' names no {kind}: an OBJ index "
                + $"counts from 1, or back from -1 for the last element read");
        }

        if (resolved < 1)
        {
            throw Error(
                $"the {kind} index {index} of the face corner "
                + $"'{MessageText.Quote(field)}' names no {kind}: {MessageText.Count(count, kind, kind + "s")} {(count == 1 ? "was" : "were")} read before this line");
        }

        return resolved;
    }

    /// <summary>The largest positive index of one kind that a face named, with its line.</summary>
    private struct LargestIndex
    {
        private int _index;
        private string? _kind;
        private string? _field;
        private int _line;

        /// <summary>Keeps the index when it is larger than the largest one so far (the first line wins a tie).</summary>
        public void Offer(int index, string kind, string field, int line)
        {
            if (index <= _index)
                return;
            _index = index;
            _kind = kind;
            // The field is kept as it is; Finish quotes it only for the message.
            _field = field;
            _line = line;
        }

        /// <summary>The index with its line when it is above <paramref name="count"/>, else null.</summary>
        public readonly IndexCheck? Over(int count) =>
            _index > count ? new IndexCheck(_index, _kind!, _field!, _line, count) : null;
    }

    /// <summary>An index that names no element of the whole file.</summary>
    private readonly record struct IndexCheck(int Index, string Kind, string Field, int Line, int Count);

    private float ParseFloat(string text)
    {
        // Source: legacy_references/TS4MorphMaker/src/OBJ.cs lines 204-205 (float.Parse with the invariant
        // culture, so NumberStyles.Float | AllowThousands). The thousands separator is kept because MorphMaker
        // writes it: Position.ToString uses "N6" (lines 744-746), so a value of 1234.5 is in its files as
        // "1,234.500000".
        // Planned difference from legacy: legacy accepts a ',' anywhere in the whole part, so "1,5" (a decimal
        // comma of another culture) reads as 15 with no error. Here a ',' must separate groups of three digits,
        // as "N6" writes it, and any other ',' is refused.
        if (!HasValidThousandsGroups(text))
            throw Error($"the number '{MessageText.Quote(text)}' has a ',' that does not separate groups of three digits");

        if (!float.TryParse(text, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture,
                out float value))
        {
            throw Error($"'{MessageText.Quote(text)}' is not a number");
        }

        // Planned difference from legacy: legacy stores NaN and infinity (float.Parse reads "NaN", "Infinity"
        // and, since .NET Core 3.0, a value too large for a float as infinity). No mesh holds such a value, and
        // it spreads into every morph computed from it, so it is refused.
        // float.TryParse gives infinity also for a number too large for a float (1e39). Such a text has a digit,
        // and "NaN", "Infinity" and "\u221E" have none, so a digit tells the two cases apart.
        if (!float.IsFinite(value))
        {
            throw text.AsSpan().ContainsAnyInRange('0', '9')
                ? Error($"the number '{MessageText.Quote(text)}' is outside the range of a float (-3.4028235E+38 to 3.4028235E+38)")
                : Error($"the number '{MessageText.Quote(text)}' is not finite");
        }

        return value;
    }

    /// <summary>
    /// True when the text has no ',' or each ',' is in the whole part and separates groups of three digits.
    /// </summary>
    internal static bool HasValidThousandsGroups(string text)
    {
        int firstComma = text.IndexOf(',', StringComparison.Ordinal);
        if (firstComma < 0)
            return true;

        int start = text.Length > 0 && text[0] is '+' or '-' ? 1 : 0;
        int end = text.AsSpan().IndexOfAny('.', 'e', 'E');
        if (end < 0)
            end = text.Length;
        if (firstComma > end || text.AsSpan(end).Contains(','))
            return false;

        var whole = text.AsSpan(start, end - start);
        int groupLength = 0;
        bool first = true;
        foreach (char ch in whole)
        {
            if (ch == ',')
            {
                if (first ? groupLength is < 1 or > 3 : groupLength != 3)
                    return false;
                first = false;
                groupLength = 0;
            }
            else if (char.IsAsciiDigit(ch))
            {
                groupLength++;
            }
            else
            {
                return false;
            }
        }

        return groupLength == 3;
    }

    private uint ParseVertexId(string text)
    {
        // Source: legacy_references/TS4MorphMaker/src/OBJ.cs line 251 (int.Parse). A GEOM vertex ID is a uint
        // (legacy_references/TS4MorphMaker/src/GEOM.cs line 45); MorphMaker writes it through an int cast
        // (GEOM.cs lines 625-628, OBJ.cs lines 382 and 414-417), so an ID of 2^31 or more is in its files as a
        // negative number, which GEOM.cs line 1170 casts back to uint.
        // Planned difference from legacy: this reader takes the range of both forms, -2147483648 to 4294967295.
        // A negative value is the int form of MorphMaker and reads as the same 32 bits (-1 is 4294967295). Legacy
        // refuses a value above 2147483647, which no MorphMaker file holds. A value outside that range names no
        // 32-bit ID, and legacy puts 0 in its place after a dialog; it is refused here.
        // A whole number that does not fit in a long is outside the range too, and gets the same message.
        bool parsed = long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value);
        if (!parsed && !IsWholeNumberText(text))
            throw Error($"the vertex ID '{MessageText.Quote(text)}' is not a whole number");
        if (!parsed || value is < int.MinValue or > uint.MaxValue)
            throw Error($"the vertex ID '{MessageText.Quote(text)}' is outside the range -2147483648 to 4294967295");
        return unchecked((uint)value);
    }

    /// <summary>
    /// True for an optional '+' or '-' followed by one or more ASCII digits: the texts that the integer parses of
    /// this class read, so a failed parse of such a text means a number outside the range of the type.
    /// </summary>
    internal static bool IsWholeNumberText(string text)
    {
        int start = text.Length > 0 && text[0] is '+' or '-' ? 1 : 0;
        return text.Length > start && !text.AsSpan(start).ContainsAnyExceptInRange('0', '9');
    }

    /// <summary>Refuses a line with fewer fields than <paramref name="count"/>.</summary>
    /// <param name="fieldCount">The fields of the line.</param>
    /// <param name="count">The fields that the keyword needs.</param>
    /// <param name="message">The message, a constant text.</param>
    private void RequireFields(int fieldCount, int count, string message)
    {
        if (fieldCount < count)
            throw Error($"{message}");
    }

    private MeshFileException Error(ref InvariantText message) => Error(_line, ref message);

    private static MeshFileException Error(int line, ref InvariantText message) =>
        new(MessageText.Format($"OBJ line {line}: {message.ToStringAndClear()}.")) { Line = line };
}
