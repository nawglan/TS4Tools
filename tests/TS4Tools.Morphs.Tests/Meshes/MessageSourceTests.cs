// Source: legacy has no counterpart (see src/TS4Tools.Morphs/Meshes/MessageText.cs). This test reads the source of
// the library and checks the rule of MessageText: every interpolated string is an argument at the place of a parameter
// of type InvariantText, so that its numbers are in the invariant culture.
//
// The scan is a small lexer, not a compiler. It keys a sink by the type that declares it, its name and the indices of
// its InvariantText parameters, and it works out the index of an argument by the commas of the call. What it cannot
// see:
// - overloads: the indices of all overloads of one name in one type count for each call of that name;
// - named arguments and commas of generic type arguments at the level of the call (a named argument makes the string
//   a miss; a comma of `Foo<int, int>` would shift the index);
// - an unqualified call of a method of a base type or through `using static`: an unqualified call counts only for a
//   sink of the type whose body holds the call, or of a type around it;
// - the type of a variable before a '.': the scan takes the type of its first declaration in the file
//   (`var join = new GeomMeshJoin(` or `GeomMeshJoin join`), and does not see a second variable of the same name;
// - a number that reaches a message without an interpolated string, for example `"a" + count`. The second test finds
//   `string.Format(`, `string.Concat(` and a `.ToString()` with no culture in the library; a `+` with a number it
//   does not find.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

public class MessageSourceTests
{
    /// <summary>A method that takes an <see cref="InvariantText"/>: its type, its name and the argument indices.</summary>
    internal sealed record Sink(string Type, string Name, IReadOnlySet<int> Arguments);

    /// <summary>An interpolated string of the source and the call that it is an argument of.</summary>
    internal sealed class Hit(int line, string target, string qualifier, int argument, IReadOnlyList<string> types)
    {
        public int Line { get; } = line;

        /// <summary>The types whose bodies hold the string, the innermost first.</summary>
        public IReadOnlyList<string> Types { get; } = types;

        /// <summary>The name of the method of the innermost open parenthesis, or "" when the string is in no call.</summary>
        public string Target { get; } = target;

        /// <summary>The name before the '.' of the call (<c>MessageText</c>), or "".</summary>
        public string Qualifier { get; } = qualifier;

        /// <summary>The index of the argument that holds the string, or -1.</summary>
        public int Argument { get; } = argument;

        /// <summary>True when the whole argument is interpolated strings joined by '+'.</summary>
        public bool Direct { get; set; }
    }

    // A '(' (a call or a group), '[', '{', or 'h' for the hole of an interpolated string.
    private sealed class Frame(char kind, string name = "", string qualifier = "", string type = "")
    {
        public char Kind { get; } = kind;

        /// <summary>For the '{' of the body of a type, its name; else "".</summary>
        public string Type { get; } = type;
        public string Name { get; } = name;
        public string Qualifier { get; } = qualifier;
        public int Argument { get; set; }
        public bool Other { get; set; }
        public List<Hit> Pending { get; } = [];

        public void EndArgument()
        {
            foreach (var hit in Pending)
                hit.Direct = !Other;
            Pending.Clear();
            Other = false;
        }
    }

    /// <summary>The methods and local functions of the library that take an <see cref="InvariantText"/>.</summary>
    private static List<Sink> Sinks()
    {
        var sinks = new Dictionary<(string, string), HashSet<int>>();
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static |
                                 BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var type in typeof(MessageText).Assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(all))
            {
                var parameters = method.GetParameters();
                var indices = Enumerable.Range(0, parameters.Length)
                    .Where(p => (parameters[p].ParameterType.IsByRef ? parameters[p].ParameterType.GetElementType() : parameters[p].ParameterType) == typeof(InvariantText))
                    .ToList();
                if (indices.Count == 0)
                    continue;
                // A local function is compiled as "<Outer>g__Name|n_m", with its own parameters first; its type can
                // be a class of the compiler inside the type of the source.
                string name = method.Name;
                int local = name.IndexOf("g__", StringComparison.Ordinal);
                if (local >= 0)
                    name = name[(local + 3)..name.IndexOf('|', StringComparison.Ordinal)];
                var owner = type;
                while (owner.DeclaringType is not null && owner.Name.Contains('<', StringComparison.Ordinal))
                    owner = owner.DeclaringType;
                var key = (owner.Name, name);
                if (!sinks.TryGetValue(key, out var set))
                    sinks[key] = set = [];
                set.UnionWith(indices);
            }
        }

        return [.. sinks.Select(s => new Sink(s.Key.Item1, s.Key.Item2, s.Value))];
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("TS4Tools.sln was not found above the test folder.");
    }

    private static List<string> LibraryFiles()
    {
        string folder = Path.Combine(RepositoryRoot(), "src", "TS4Tools.Morphs");
        return [.. Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))];
    }

    [Fact]
    public void EveryInterpolatedStringOfTheLibrary_GoesToAnInvariantTextParameter()
    {
        var sinks = Sinks();
        sinks.Should().ContainEquivalentOf(new Sink("MessageText", "Format", new HashSet<int> { 0 }));
        sinks.Should().ContainEquivalentOf(new Sink("MessageText", "ArgumentError", new HashSet<int> { 0 }));
        sinks.Should().ContainEquivalentOf(new Sink("GeomMeshExporter", "NulError", new HashSet<int> { 3 }));
        sinks.Should().ContainEquivalentOf(new Sink("GeomMeshExporter", "Bad", new HashSet<int> { 0 }));

        var misses = new List<string>();
        int found = 0;
        foreach (string file in LibraryFiles())
        {
            var result = Misses(File.ReadAllText(file), sinks);
            found += result.Found;
            misses.AddRange(result.Misses.Select(m => $"{Path.GetFileName(file)}:{m}"));
        }

        misses.Should().BeEmpty();
        // The scan works: the library has many messages.
        found.Should().BeGreaterThan(200);
    }

    // The lines of the library that the second scan accepts, each with its reason.
    private static readonly (string File, string Line, string Reason)[] Allowed =
    [
        ("GeomMeshExporter.cs", "return sb.ToString();", "each part of the builder is formatted with the invariant culture"),
        ("GeomMeshExporter.cs", "text.Length == 0 ? text : string.Concat(char.ToUpperInvariant(text[0]).ToString(), text.AsSpan(1));",
            "a char and a span of text, no number"),
        ("MessageText.cs", "return string.Concat(text.AsSpan(0, head), Ellipsis, text.AsSpan(text.Length - tail));",
            "spans of text, no number"),
    ];

    [Fact]
    public void TheLibrary_FormatsNoTextOutsideInvariantText()
    {
        var misses = new List<string>();
        foreach (string file in LibraryFiles())
        {
            string name = Path.GetFileName(file);
            var lines = File.ReadAllLines(file);
            for (int n = 0; n < lines.Length; n++)
            {
                string line = lines[n].Trim();
                if (FormatsText(line) && !Allowed.Any(a => a.File == name && a.Line == line))
                    misses.Add($"{name}:{n + 1}: {line}");
            }
        }

        misses.Should().BeEmpty();
    }

    [Fact]
    public void FormatsText_FindsTheCallsThatFormatInTheCurrentCulture()
    {
        FormatsText("var a = string.Format(\"{0}\", x);").Should().BeTrue();
        FormatsText("var a = string.Concat(\"n \", x);").Should().BeTrue();
        FormatsText("var a = x.ToString();").Should().BeTrue();
        FormatsText("var a = x.ToString(\"X8\");").Should().BeTrue();
        FormatsText("var a = x.ToString(\"X8\", inv);").Should().BeFalse();
        FormatsText("var a = x.ToString(CultureInfo.InvariantCulture);").Should().BeFalse();
        FormatsText("// x.ToString() in a comment").Should().BeFalse();
    }

    // A line (trimmed) that calls string.Format or string.Concat, or ToString with no argument or a format alone.
    private static bool FormatsText(string line)
    {
        if (line.StartsWith("//", StringComparison.Ordinal))
            return false;
        if (line.Contains("string.Format(", StringComparison.OrdinalIgnoreCase) ||
            line.Contains("string.Concat(", StringComparison.OrdinalIgnoreCase))
            return true;
        for (int at = line.IndexOf(".ToString(", StringComparison.Ordinal); at >= 0;
             at = line.IndexOf(".ToString(", at + 1, StringComparison.Ordinal))
        {
            int i = at + ".ToString(".Length;
            if (i < line.Length && line[i] == '"')
            {
                i = line.IndexOf('"', i + 1);
                if (i < 0)
                    return true;
                i++;
            }

            if (i < line.Length && line[i] == ')')
                return true;
        }

        return false;
    }

    [Fact]
    public void InterpolatedStrings_FindTheCallAndTheArgumentOfEachString()
    {
        const string code = """
            // $"comment {x}" is no code
            var a = $"plain {x}";
            throw Error(at, $"one {Foo($"inner {y}")}" + $"two {(c ? "x" : "y")}");
            var b = @"verbatim ""$"" {x}";
            var c = '"';
            var d = MessageText.Format($@"verbatim {x:X8} ""q"" {{");
            Call(new[] { a, b }, $"three", Other(1, 2), "plain" + $"four");
            """;

        InterpolatedStrings(code).Select(h => (h.Line, h.Target, h.Qualifier, h.Argument, h.Direct)).Should().Equal(
            (2, "", "", -1, false),
            (3, "Error", "", 1, true),
            (3, "Foo", "", 0, true),
            (3, "Error", "", 1, true),
            (6, "Format", "MessageText", 0, true),
            (7, "Call", "", 1, true),
            (7, "Call", "", 3, false));
    }

    [Fact]
    public void Misses_FindEachStringThatCanFormatInTheCurrentCulture()
    {
        // Each miss is a string at a plain string parameter, in no call, or in a call of a method of another type.
        const string code = """
            internal sealed class GeomMeshExporter
            {
                private static ArgumentException NulError(int nul, string where, string? paramName, ref InvariantText what) => null!;
                private static void F(int nul, int count, int i)
                {
                    throw NulError(nul, $"an MS3D joint of {count} bytes", null, $"The name of joint {i}");
                    throw MessageText.ArgumentError($"x", $"groups[{i}]");
                    MessageText.Format(new Holder { Text = $"value {i}" });
                    MessageText.Format(i > 0 ? $"a {i}" : $"b");
                    MessageText.Format($"one {i}" + $"two");
                    throw Error($"value {i}");
                    var self = new GeomMeshExporter();
                    throw self.Error($"value {i}");
                    var other = new Other();
                    throw other.Error($"value {i}");
                }
            }

            internal static class Other
            {
                private static Exception Error(string m) => new(m);
                private static void G(int x) => throw Error($"value {x}");
            }
            """;
        var sinks = new List<Sink>
        {
            new("GeomMeshExporter", "NulError", new HashSet<int> { 3 }),
            new("GeomMeshExporter", "Error", new HashSet<int> { 0 }),
            new("MessageText", "Format", new HashSet<int> { 0 }),
            new("MessageText", "ArgumentError", new HashSet<int> { 0 }),
            new("ObjReader", "Error", new HashSet<int> { 0 }),
        };

        var (found, misses) = Misses(code, sinks);

        found.Should().Be(13);
        misses.Should().Equal(
            "6: argument 1 of NulError, which is no InvariantText parameter",
            "7: argument 1 of MessageText.ArgumentError, which is no InvariantText parameter",
            "8: not the whole argument of a call",
            "9: not the whole argument of a call",
            "9: not the whole argument of a call",
            "15: goes to 'other.Error', which takes no InvariantText",
            "22: goes to 'Error', which takes no InvariantText in its type");
    }

    /// <summary>
    /// The number of interpolated strings of C# source, and one text for each that is not the whole argument of a
    /// call at the place of an <see cref="InvariantText"/> parameter of a sink.
    /// </summary>
    internal static (int Found, List<string> Misses) Misses(string source, IReadOnlyList<Sink> sinks)
    {
        var misses = new List<string>();
        var hits = InterpolatedStrings(source);
        foreach (var hit in hits)
        {
            if (hit.Target.Length == 0 || !hit.Direct)
            {
                misses.Add($"{hit.Line}: not the whole argument of a call");
                continue;
            }

            bool unqualified = hit.Qualifier is "" or "this";
            string type = unqualified ? string.Empty : TypeOf(source, hit.Qualifier, sinks);
            var named = sinks.Where(s => s.Name == hit.Target && (unqualified ? hit.Types.Contains(s.Type) : s.Type == type)).ToList();
            string call = unqualified ? hit.Target : $"{hit.Qualifier}.{hit.Target}";
            if (named.Count == 0)
                misses.Add($"{hit.Line}: goes to '{call}', which takes no InvariantText{(unqualified ? " in its type" : "")}");
            else if (!named.Any(s => s.Arguments.Contains(hit.Argument)))
                misses.Add($"{hit.Line}: argument {hit.Argument} of {call}, which is no InvariantText parameter");
        }

        return (hits.Count, misses);
    }

    // The type of the name before a '.': the name itself when a sink has it as its type, else the type of the first
    // declaration of a variable of that name in the source, else "".
    private static string TypeOf(string source, string name, IReadOnlyList<Sink> sinks)
    {
        if (sinks.Any(s => s.Type == name))
            return name;
        string created = $"var {name} = new ";
        int at = WordAt(source, created);
        var declared = sinks.Select(s => s.Type).Distinct()
            .Select(t => (Type: t, At: WordAt(source, $"{t} {name}")))
            .Where(d => d.At >= 0)
            .OrderBy(d => d.At)
            .FirstOrDefault();
        if (at >= 0 && (declared.Type is null || at < declared.At))
            return new string([.. source[(at + created.Length)..].TakeWhile(c => char.IsLetterOrDigit(c) || c == '_')]);
        return declared.Type ?? string.Empty;
    }

    // The first place of the text with no letter, digit or '_' right before or after it, or -1.
    private static int WordAt(string source, string text)
    {
        for (int at = source.IndexOf(text, StringComparison.Ordinal); at >= 0; at = source.IndexOf(text, at + 1, StringComparison.Ordinal))
        {
            int end = at + text.Length;
            if ((at == 0 || !IsName(source[at - 1])) && (end == source.Length || !IsName(source[end]) || !IsName(source[end - 1])))
                return at;
        }

        return -1;

        static bool IsName(char c) => char.IsLetterOrDigit(c) || c == '_';
    }

    // The name of the type that a '{' at i opens: the first name after "class", "struct", "record" or "interface" in
    // the code since the last ';', '{' or '}' (lines of comments left out), or "" when there is none.
    private static string DeclaredType(string s, int i)
    {
        string[] keywords = ["class", "struct", "record", "interface"];
        int start = s.LastIndexOfAny([';', '{', '}'], i - 1) + 1;
        foreach (string line in s[start..i].Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("//", StringComparison.Ordinal))
                continue;
            var words = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int w = 0; w + 1 < words.Length; w++)
            {
                if (keywords.Contains(words[w]) && !keywords.Contains(words[w + 1]))
                    return new string([.. words[w + 1].TakeWhile(c => char.IsLetterOrDigit(c) || c == '_')]);
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Each interpolated string of C# source with its line, the call of the innermost open parenthesis around it
    /// (none when a '[', '{' or the hole of another string is nearer), the index of its argument, and whether the
    /// whole argument is interpolated strings joined by '+'. Raw strings are refused.
    /// </summary>
    internal static List<Hit> InterpolatedStrings(string source)
    {
        var result = new List<Hit>();
        var frames = new Stack<Frame>();
        int i = 0;
        Code(source, ref i, frames, result, hole: null);
        if (frames.Count != 0)
            throw new InvalidOperationException($"{frames.Count} brackets are not closed at the end.");
        return result;
    }

    // Reads code up to the end, or for a hole up to its '}' or the ':' of its format.
    private static void Code(string s, ref int i, Stack<Frame> frames, List<Hit> result, Frame? hole)
    {
        while (i < s.Length)
        {
            char c = s[i];
            var top = frames.Count > 0 ? frames.Peek() : null;
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                while (i < s.Length && s[i] != '\n')
                    i++;
            }
            else if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                int end = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? s.Length : end + 2;
            }
            else if (c == '\'')
            {
                top?.Other = true;
                i++;
                while (s[i] != '\'')
                    i += s[i] == '\\' ? 2 : 1;
                i++;
            }
            else if (c is '"' or '$' or '@' && StringStart(s, i) is { } start)
            {
                if (start.Raw)
                    throw new InvalidOperationException($"A raw string at line {LineOf(s, i)}: the scan does not read it.");
                if (start.Interpolated)
                {
                    var types = frames.Where(f => f.Type.Length > 0).Select(f => f.Type).ToList();
                    var hit = top is { Kind: '(' }
                        ? new Hit(LineOf(s, i), top.Name, top.Qualifier, top.Argument, types)
                        : new Hit(LineOf(s, i), string.Empty, string.Empty, -1, types);
                    result.Add(hit);
                    top?.Pending.Add(hit);
                }
                else
                {
                    top?.Other = true;
                }

                i += start.Length;
                Text(s, ref i, frames, result, start.Interpolated, start.Verbatim);
            }
            else if (c == '(')
            {
                top?.Other = true;
                frames.Push(new Frame('(', NameBefore(s, i, out string qualifier), qualifier));
                i++;
            }
            else if (c is '[' or '{')
            {
                top?.Other = true;
                frames.Push(c == '{' ? new Frame(c, type: DeclaredType(s, i)) : new Frame(c));
                i++;
            }
            else if (hole is not null && top == hole && c is '}' or ':')
            {
                if (c == ':')
                    i = s.IndexOf('}', i) is int close and >= 0 ? close : throw new InvalidOperationException("A format with no '}'.");
                return;
            }
            else if (c is ')' or ']' or '}')
            {
                char open = c switch { ')' => '(', ']' => '[', _ => '{' };
                if (top is null || top.Kind != open)
                    throw new InvalidOperationException($"A '{c}' with no '{open}' at line {LineOf(s, i)}.");
                top.EndArgument();
                frames.Pop();
                i++;
            }
            else if (c == ',' && top is { Kind: '(' })
            {
                top.EndArgument();
                top.Argument++;
                i++;
            }
            else
            {
                if (!char.IsWhiteSpace(c) && c != '+')
                    top?.Other = true;
                i++;
            }
        }
    }

    // Reads the text of a string after its opening quote, up to and past its closing quote.
    private static void Text(string s, ref int i, Stack<Frame> frames, List<Hit> result, bool interpolated, bool verbatim)
    {
        while (true)
        {
            char c = s[i];
            if (c == '"')
            {
                if (verbatim && i + 1 < s.Length && s[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }

                i++;
                return;
            }

            if (!verbatim && c == '\\')
            {
                i += 2;
            }
            else if (interpolated && c is '{' or '}' && i + 1 < s.Length && s[i + 1] == c)
            {
                i += 2;
            }
            else if (interpolated && c == '{')
            {
                i++;
                var hole = new Frame('h');
                frames.Push(hole);
                Code(s, ref i, frames, result, hole);
                frames.Pop();
                i++;
            }
            else
            {
                i++;
            }
        }
    }

    private static (int Length, bool Interpolated, bool Verbatim, bool Raw)? StringStart(string s, int i)
    {
        int j = i;
        bool dollar = false, at = false;
        while (j < s.Length && s[j] is '$' or '@')
        {
            dollar |= s[j] == '$';
            at |= s[j] == '@';
            j++;
        }

        if (j >= s.Length || s[j] != '"')
            return null;
        // A '$' or '@' that belongs to a name, for example @class, is no string start; neither is a quote of a name.
        if (j > i && i > 0 && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] == '_'))
            return null;
        bool raw = s.AsSpan(j).StartsWith("\"\"\"", StringComparison.Ordinal) || s.AsSpan(i, j - i).Count('$') > 1;
        return (j - i + 1, dollar, at, raw);
    }

    // The name before a '(' and, when a '.' comes before the name, the name before the '.'.
    private static string NameBefore(string s, int i, out string qualifier)
    {
        int end = Skip(s, i);
        int begin = Word(s, end);
        int dot = Skip(s, begin);
        qualifier = dot > 0 && s[dot - 1] == '.' ? s[Word(s, Skip(s, dot - 1))..Skip(s, dot - 1)] : string.Empty;
        return s[begin..end];

        static int Skip(string s, int at)
        {
            while (at > 0 && char.IsWhiteSpace(s[at - 1]))
                at--;
            return at;
        }

        static int Word(string s, int at)
        {
            while (at > 0 && (char.IsLetterOrDigit(s[at - 1]) || s[at - 1] == '_'))
                at--;
            return at;
        }
    }

    private static int LineOf(string s, int i) => 1 + s.AsSpan(0, i).Count('\n');
}
