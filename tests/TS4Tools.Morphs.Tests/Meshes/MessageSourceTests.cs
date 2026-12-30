// Source: legacy has no counterpart (see src/TS4Tools.Morphs/Meshes/MessageText.cs). This test reads the source of
// the library and checks the rule of MessageText: every interpolated string goes to a parameter of type InvariantText,
// so that its numbers are in the invariant culture.

using AwesomeAssertions;
using TS4Tools.Morphs.Meshes;
using Xunit;

namespace TS4Tools.Morphs.Tests.Meshes;

public class MessageSourceTests
{
    /// <summary>The names of the methods and local functions of the library that take an <see cref="InvariantText"/>.</summary>
    private static HashSet<string> Sinks()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static |
                                 BindingFlags.Instance | BindingFlags.DeclaredOnly;
        foreach (var type in typeof(MessageText).Assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(all))
            {
                if (!method.GetParameters().Any(p => (p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType) == typeof(InvariantText)))
                    continue;
                // A local function is compiled as "<Outer>g__Name|n_m".
                string name = method.Name;
                int local = name.IndexOf("g__", StringComparison.Ordinal);
                if (local >= 0)
                    name = name[(local + 3)..name.IndexOf('|', StringComparison.Ordinal)];
                names.Add(name);
            }
        }

        return names;
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("TS4Tools.sln was not found above the test folder.");
    }

    [Fact]
    public void EveryInterpolatedStringOfTheLibrary_GoesToAnInvariantTextParameter()
    {
        var sinks = Sinks();
        sinks.Should().Contain(["Format", "ArgumentError", "Error", "ObjError", "Ms3dError", "NotFinite", "Bad"]);
        string folder = Path.Combine(RepositoryRoot(), "src", "TS4Tools.Morphs");
        var files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();

        var misses = new List<string>();
        int found = 0;
        foreach (string file in files)
        {
            foreach (var (line, target) in InterpolatedStrings(File.ReadAllText(file)))
            {
                found++;
                if (!sinks.Contains(target))
                    misses.Add($"{Path.GetFileName(file)}:{line}: goes to '{target}', which takes no InvariantText");
            }
        }

        misses.Should().BeEmpty();
        // The scan works: the library has many messages.
        found.Should().BeGreaterThan(150);
    }

    [Fact]
    public void InterpolatedStrings_FindTheTargetOfEachString()
    {
        const string code = """
            // $"comment {x}" is no code
            var a = $"plain {x}";
            throw Error(at, $"one {Foo($"inner {y}")}" + $"two {(c ? "x" : "y")}");
            var b = @"verbatim ""$"" {x}";
            var c = '"';
            var d = Format($@"verbatim {x:X8} ""q"" {{");
            """;

        InterpolatedStrings(code).Should().Equal((2, ""), (3, "Error"), (3, "Foo"), (3, "Error"), (6, "Format"));
    }

    /// <summary>
    /// The line of each interpolated string of C# source, and the name of the method of the innermost open
    /// parenthesis around it ("" when there is none or it follows no name). Raw strings are refused.
    /// </summary>
    internal static List<(int Line, string Target)> InterpolatedStrings(string source)
    {
        var result = new List<(int, string)>();
        var calls = new Stack<string>();
        int i = 0;
        Code(source, ref i, calls, result, inHole: false);
        return result;
    }

    // Reads code up to the end, or for a hole up to its '}' or the ':' of its format, at depth 0.
    private static void Code(string s, ref int i, Stack<string> calls, List<(int, string)> result, bool inHole)
    {
        int depth = 0;
        while (i < s.Length)
        {
            char c = s[i];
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
                    result.Add((LineOf(s, i), calls.Count > 0 ? calls.Peek() : string.Empty));
                i += start.Length;
                Text(s, ref i, calls, result, start.Interpolated, start.Verbatim);
            }
            else if (c == '(')
            {
                calls.Push(NameBefore(s, i));
                depth++;
                i++;
            }
            else if (c == ')')
            {
                if (calls.Count > 0)
                    calls.Pop();
                depth--;
                i++;
            }
            else if (inHole && depth == 0 && c is '}' or ':')
            {
                if (c == ':')
                    i = s.IndexOf('}', i) is int close and >= 0 ? close : throw new InvalidOperationException("A format with no '}'.");
                return;
            }
            else
            {
                if (inHole && c is '{' or '[')
                    depth++;
                else if (inHole && c is '}' or ']')
                    depth--;
                i++;
            }
        }
    }

    // Reads the text of a string after its opening quote, up to and past its closing quote.
    private static void Text(string s, ref int i, Stack<string> calls, List<(int, string)> result, bool interpolated, bool verbatim)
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
                Code(s, ref i, calls, result, inHole: true);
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

    private static string NameBefore(string s, int i)
    {
        int end = i;
        while (end > 0 && char.IsWhiteSpace(s[end - 1]))
            end--;
        int begin = end;
        while (begin > 0 && (char.IsLetterOrDigit(s[begin - 1]) || s[begin - 1] == '_'))
            begin--;
        return s[begin..end];
    }

    private static int LineOf(string s, int i) => 1 + s.AsSpan(0, i).Count('\n');
}
