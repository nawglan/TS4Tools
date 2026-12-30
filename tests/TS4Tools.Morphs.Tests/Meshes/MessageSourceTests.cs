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
// - a call through `?.`, `!.`, an indexer or a call result (`x?.Error(...)`, `arr[0].Error(...)`,
//   `Make().Error(...)`): the scan reads it as an unqualified call, so it counts for a sink of that name in the type
//   around the call;
// - a generic call (`Foo<int>($"...")`): the scan finds no name before the '(' and reports the string as a miss;
// - an interpolated raw string (`$"""..."""`, `$$"""..."""`): the scan stops with an error that names the file and
//   the line; write such a message as a regular interpolated string. A raw string that is not interpolated is read as
//   a plain string;
// - a preprocessor line (`#region`, `#error`, ...) is skipped as a whole, also an apostrophe or a quote in it;
// - a number that reaches a message without an interpolated string, for example `"a" + count`. The second test finds
//   `string.Format(`, `string.Concat(` and a `.ToString(` whose arguments name no culture (`CultureInfo`,
//   `InvariantCulture`, or a variable named `inv`, `provider` or `formatProvider`; the scan trusts that name) in the
//   library, line by line; a `+` with a number it does not find.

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
            var result = FileMisses(Path.GetFileName(file), File.ReadAllText(file), sinks);
            found += result.Found;
            misses.AddRange(result.Misses);
        }

        Assert.True(misses.Count == 0, Failure(misses, InterpolationRule));
        // The scan works: the library has many messages.
        found.Should().BeGreaterThan(200);
    }

    private const string InterpolationRule =
        "Every interpolated string of src/TS4Tools.Morphs must be the whole argument at a parameter of type InvariantText " +
        "(MessageText.Format, MessageText.ArgumentError or an error factory that takes InvariantText), so that its " +
        "numbers are in the invariant culture; the rule is in the remarks of MessageText and InvariantText in " +
        "src/TS4Tools.Morphs/Meshes/MessageText.cs.";

    private const string FormatRule =
        "The library must not format text with string.Format, string.Concat or a ToString that is given no culture, " +
        "because they use the current culture (the rule of MessageText and InvariantText in " +
        "src/TS4Tools.Morphs/Meshes/MessageText.cs): write a message as an interpolated string at an InvariantText " +
        "parameter (MessageText.Format), and pass CultureInfo.InvariantCulture to ToString; a line that formats no " +
        "number goes to the Allowed list of this test with its reason.";

    /// <summary>The text of a failure: the rule, then each miss on a line of its own.</summary>
    internal static string Failure(IReadOnlyList<string> misses, string rule) =>
        $"{rule}{Environment.NewLine}Misses ({misses.Count}):{Environment.NewLine}{string.Join(Environment.NewLine, misses)}";

    /// <summary>
    /// The misses of one file of the library, each with the file name; an error of the scan becomes a miss with the
    /// file name too.
    /// </summary>
    internal static (int Found, List<string> Misses) FileMisses(string name, string source, IReadOnlyList<Sink> sinks)
    {
        try
        {
            var (found, misses) = Misses(source, sinks);
            return (found, [.. misses.Select(m => $"{name}:{m}")]);
        }
        catch (InvalidOperationException e)
        {
            return (0, [$"{name}: the scan cannot read the file: {e.Message}"]);
        }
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

        Assert.True(misses.Count == 0, Failure(misses, FormatRule));
    }

    [Fact]
    public void FormatsText_FindsTheCallsThatFormatInTheCurrentCulture()
    {
        FormatsText("var a = string.Format(\"{0}\", x);").Should().BeTrue();
        FormatsText("var a = string.Concat(\"n \", x);").Should().BeTrue();
        FormatsText("var a = x.ToString();").Should().BeTrue();
        FormatsText("var a = x.ToString( );").Should().BeTrue();
        FormatsText("var a = x.ToString(\"X8\");").Should().BeTrue();
        FormatsText("var a = x.ToString(fmt);").Should().BeTrue();
        FormatsText("var a = x.ToString(\"X8\", other);").Should().BeTrue();
        FormatsText("var a = x.ToString(\"X8\", inv);").Should().BeFalse();
        FormatsText("var a = x.ToString(fmt, provider);").Should().BeFalse();
        FormatsText("var a = x.ToString(formatProvider);").Should().BeFalse();
        FormatsText("var a = x.ToString(CultureInfo.InvariantCulture);").Should().BeFalse();
        FormatsText("var a = x.ToString(inv) + y.ToString(fmt);").Should().BeTrue();
        FormatsText("// x.ToString() in a comment").Should().BeFalse();
    }

    // The names of an argument that give ToString a culture. The scan trusts a variable of such a name.
    private static readonly HashSet<string> CultureNames = ["CultureInfo", "InvariantCulture", "inv", "provider", "formatProvider"];

    // A line (trimmed) that calls string.Format or string.Concat, or ToString with arguments that name no culture.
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
            // The text of the arguments, up to the ')' that closes the call or the end of the line.
            int start = at + ".ToString(".Length, end = start;
            for (int depth = 0; end < line.Length && (depth > 0 || line[end] != ')'); end++)
                depth += line[end] == '(' ? 1 : line[end] == ')' ? -1 : 0;
            var names = line[start..end].Split(" ,.()[]{}<>\"'+-*/?!:;".ToCharArray(), StringSplitOptions.RemoveEmptyEntries);
            if (!names.Any(CultureNames.Contains))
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
    public void InterpolatedStrings_SkipARawStringThatIsNotInterpolatedAndAPreprocessorLine()
    {
        string code =
            "#region it's a \"region\n" +
            "var h = \"\"\"# Header ( [ { $\"{x}\" ) \"\"\";\n" +
            "var m = \"\"\"\"\n  a \"\"\" b $\"{y}\"\n  \"\"\"\";\n" +
            "    #endregion\n" +
            "var d = MessageText.Format($\"a {i}\");\n";

        InterpolatedStrings(code).Select(h => (h.Line, h.Target, h.Qualifier, h.Argument, h.Direct)).Should().Equal(
            (7, "Format", "MessageText", 0, true));
    }

    [Fact]
    public void InterpolatedStrings_ReadAVerbatimStringThatStartsWithAQuoteAsVerbatim()
    {
        string code =
            "var a = @\"\"\"q\"\" t\";\n" +
            "var m = $\"x {n}\";\n" +
            "var z = @\"a\"\"\";\n" +
            "var d = MessageText.Format($@\"\"\"q\"\" {n}\");\n";

        InterpolatedStrings(code).Select(h => (h.Line, h.Target, h.Qualifier, h.Argument, h.Direct)).Should().Equal(
            (2, "", "", -1, false),
            (4, "Format", "MessageText", 0, true));
    }

    [Fact]
    public void FileMisses_NameTheFileOfAnInterpolatedRawString()
    {
        var (found, misses) = FileMisses("ObjWriter.cs", "var a = 1;\nvar b = $\"\"\"n {a}\"\"\";\n", []);

        found.Should().Be(0);
        misses.Should().Equal(
            "ObjWriter.cs: the scan cannot read the file: An interpolated raw string at line 2: the scan does not read it. " +
            "Write the message as a regular interpolated string ($\"...\").");
    }

    [Fact]
    public void Failure_ShowsTheRuleAndEveryMiss()
    {
        var (_, misses) = FileMisses("ObjReader.cs", "var a = $\"one {x}\";\nvar b = $\"two {y}\";\n", []);

        string text = Failure(misses, InterpolationRule);

        text.Split(Environment.NewLine).Should().Equal(
            InterpolationRule,
            "Misses (2):",
            "ObjReader.cs:1: not the whole argument of a call",
            "ObjReader.cs:2: not the whole argument of a call");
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
    /// whole argument is interpolated strings joined by '+'. An interpolated raw string is refused.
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
            else if (c == '#' && hole is null && AtLineStart(s, i))
            {
                // A preprocessor line, as a whole.
                while (i < s.Length && s[i] != '\n')
                    i++;
            }
            else if (c is '"' or '$' or '@' && StringStart(s, i) is { } start)
            {
                if (start.Raw && start.Interpolated)
                {
                    throw new InvalidOperationException(
                        $"An interpolated raw string at line {LineOf(s, i)}: the scan does not read it. Write the message as a regular interpolated string ($\"...\").");
                }

                if (start.Raw)
                {
                    // A raw string that is not interpolated ends at the first run of as many quotes as opened it.
                    top?.Other = true;
                    int quotes = 0;
                    while (i + start.Length - 1 + quotes < s.Length && s[i + start.Length - 1 + quotes] == '"')
                        quotes++;
                    int close = s.IndexOf(new string('"', quotes), i + start.Length - 1 + quotes, StringComparison.Ordinal);
                    if (close < 0)
                        throw new InvalidOperationException($"A raw string at line {LineOf(s, i)} has no end.");
                    i = close + quotes;
                    continue;
                }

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
        // C# has no verbatim raw string: @"""a"" b" is a verbatim string whose text starts with a quote.
        bool raw = !at && (s.AsSpan(j).StartsWith("\"\"\"", StringComparison.Ordinal) || s.AsSpan(i, j - i).Count('$') > 1);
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

    // True when only spaces and tabs come before i on its line.
    private static bool AtLineStart(string s, int i)
    {
        while (i > 0 && s[i - 1] is ' ' or '\t')
            i--;
        return i == 0 || s[i - 1] == '\n';
    }

    private static int LineOf(string s, int i) => 1 + s.AsSpan(0, i).Count('\n');
}
