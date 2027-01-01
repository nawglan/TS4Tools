using AwesomeAssertions;
using TS4Tools.Cli.Scan;
using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;
using Xunit;

namespace TS4Tools.Cli.Tests;

/// <summary>Runs the CLI in-process and builds synthetic packages in a per-test scratch directory.</summary>
internal sealed class Scratch : IDisposable
{
    public Scratch()
    {
        // Under the test output folder rather than /tmp (which may be RAM-backed).
        Root = Path.Combine(AppContext.BaseDirectory, "scratch", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string PathOf(params string[] parts) => Path.Combine([Root, .. parts]);

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { /* best effort */ }
    }
}

/// <summary>The result of a run. <paramref name="Data"/> is what the run wrote to its standard output as bytes
/// (<c>extract</c> to <c>/dev/stdout</c>), after the text of <paramref name="Out"/>.</summary>
internal sealed record CliRun(int ExitCode, string Out, string Err, byte[]? Data = null);

internal static class CliRunner
{
    /// <summary>
    /// Runs the CLI with <see cref="PathRedactor.None"/>: the output does not depend on where the repository is
    /// checked out (a scratch folder below the real profile would otherwise show as <c>~</c>). Tests of the redaction
    /// pass a fake profile to <see cref="RunAsync(PathRedactor, string[])"/>.
    /// </summary>
    public static Task<CliRun> RunAsync(params string[] args) => RunAsync(PathRedactor.None, args);

    /// <summary>
    /// Runs the CLI with <paramref name="redactor"/> in place of the one built from the user's profile, and with no
    /// tuning cache (<see cref="AsmTuningCache.None"/>): a test never reads or writes the cache folder of the user.
    /// </summary>
    public static Task<CliRun> RunAsync(PathRedactor redactor, params string[] args) =>
        RunAsync(redactor, AsmTuningCache.None, args);

    /// <summary>
    /// Runs the CLI with <see cref="PathRedactor.None"/> and the tuning cache <paramref name="cache"/>, which a test
    /// makes in its scratch folder (<c>new AsmTuningCache(scratch.PathOf("cache"))</c>).
    /// </summary>
    public static Task<CliRun> RunAsync(AsmTuningCache cache, params string[] args) => RunAsync(PathRedactor.None, cache, args);

    /// <summary>
    /// Runs the CLI with the tuning cache <paramref name="cache"/> and the text <paramref name="tuningCacheProblem"/>
    /// that the program gives for a <c>TS4TOOLS_CACHE_DIR</c> that it ignores. A test passes the text here and never
    /// sets the environment variable: the variable is process-wide and the tests run in parallel.
    /// </summary>
    public static Task<CliRun> RunWithCacheProblemAsync(string? tuningCacheProblem, AsmTuningCache cache, params string[] args) =>
        RunAsync(PathRedactor.None, cache, args, tuningCacheProblem);

    /// <summary>
    /// Runs the CLI with <paramref name="beforeSourceCheck"/> as <see cref="CliContext.BeforeSourceCheck"/>: a test
    /// changes the source package just before the check of <c>unpack --type</c> or <c>pack</c>.
    /// </summary>
    public static Task<CliRun> RunWithSourceCheckAsync(Action<string> beforeSourceCheck, params string[] args) =>
        RunAsync(PathRedactor.None, AsmTuningCache.None, args, beforeSourceCheck: beforeSourceCheck);

    private static async Task<CliRun> RunAsync(PathRedactor redactor, AsmTuningCache cache, string[] args,
        string? tuningCacheProblem = null, Action<string>? beforeSourceCheck = null)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        using var data = new MemoryStream();
        int code = await CliApp.RunAsync(args, stdout, stderr, redactor, cache, tuningCacheProblem, data,
            CancellationToken.None, beforeSourceCheck);
        return new CliRun(code, stdout.ToString(), stderr.ToString(), data.ToArray());
    }
}

/// <summary>A resource to put in a synthetic package.</summary>
internal sealed record TestResource(ResourceKey Key, byte[] Data, ushort Compression = 0x5A42, ushort Unknown2 = 1);

internal static class TestPackages
{
    /// <summary>The resource type of a string table (STBL).</summary>
    public const uint StblType = 0x220557DA;

    /// <summary>The bytes of an empty string table that the TS4Tools wrapper parses and writes back unchanged.</summary>
    public static byte[] ValidStbl() =>
        ScanEngine.CreateRegistry().CreateNewResource(new ResourceKey(StblType, 0, 1)).Data.ToArray();

    /// <summary>Creates the folder of <paramref name="path"/> and a package there with one valid string table.</summary>
    public static async Task<string> StblPackageAsync(string path, ulong instance)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return await CreateAsync(path, [new(new ResourceKey(StblType, 0, instance), ValidStbl())]);
    }

    public static byte[] Compressible(int size, int seed = 7) =>
        Enumerable.Range(0, size).Select(i => (byte)(i % seed)).ToArray();

    public static byte[] Random(int size, int seed)
    {
        var bytes = new byte[size];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    public static async Task<string> CreateAsync(string path, IEnumerable<TestResource> resources,
        Action<DbpfPackage>? configure = null)
    {
        using var package = DbpfPackage.CreateNew();
        configure?.Invoke(package);
        foreach (var r in resources)
        {
            var entry = package.AddResource(r.Key, r.Data, rejectDuplicates: false)!;
            package.SetCompression(entry, r.Compression);
            package.SetUnknown2(entry, r.Unknown2);
        }
        await package.SaveAsAsync(path);
        return path;
    }

    /// <summary>The settable header fields, as a tuple for equality checks.</summary>
    public static object HeaderFields(DbpfPackage p) => (p.MajorVersion, p.MinorVersion, p.UserVersionMajor,
        p.UserVersionMinor, p.Unused1, p.CreationTime, p.UpdatedTime, p.Unused2, p.Unused3, p.Unused4,
        Convert.ToHexString(p.Unused5.Span));
}

internal static class ScanRoots
{
    /// <summary>
    /// The roots in <paramref name="roots"/> (full paths separated by <c>|</c>), named as the scan names them. The
    /// identity is the path text without separators at the end, so these cases test the names, not the file system.
    /// </summary>
    public static IReadOnlyList<ScanRoot> Named(PathRedactor redactor, string roots) => Set(redactor, roots).Roots;

    /// <summary>
    /// <see cref="Named"/> with its redactor, for <see cref="ScanPaths.WithRoots"/>. No hidden folder has an identity,
    /// so the redactor is <paramref name="redactor"/>.
    /// </summary>
    public static ScanRootSet Set(PathRedactor redactor, string roots) =>
        ScanRootSet.Create(redactor, roots.Split('|').Select(r =>
            (r, r, redactor.Rules.IsRootOrEmpty(r) ? r : redactor.Rules.TrimSeparators(r))), []);
}

/// <summary>
/// Runs the real program, or another program, in a process of its own: for a test that needs a working directory of
/// its own or a standard stream that is a file, pipe or FIFO. Each run has a time limit and kills the whole process tree
/// when it ends, so that a test that fails never leaves a process that waits.
/// </summary>
internal static class ChildProcess
{
    /// <summary>The time limit of a run.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>The <c>dotnet</c> host that runs this test; the test skips when it is not there.</summary>
    public static string Host
    {
        get
        {
            var host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..",
                OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
            Assert.SkipUnless(File.Exists(host), $"the dotnet host is not at {host}");
            return host;
        }
    }

    /// <summary>The program <c>ts4tools.dll</c> beside the tests.</summary>
    public static string Tool => Path.Combine(AppContext.BaseDirectory, "ts4tools.dll");

    /// <summary>Runs <c>ts4tools</c> with <paramref name="args"/> in <paramref name="workingDirectory"/>.</summary>
    public static Task<(int ExitCode, string Out, string Err)> RunToolAsync(string workingDirectory, params string[] args) =>
        RunAsync(Host, [Tool, .. args], workingDirectory);

    /// <summary>
    /// Runs <paramref name="program"/>, reads its standard output and error as text, and waits at most
    /// <see cref="Limit"/>. A run that is still going at the end is killed with its children.
    /// </summary>
    public static async Task<(int ExitCode, string Out, string Err)> RunAsync(string program, IEnumerable<string> args,
        string? workingDirectory = null)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (workingDirectory is not null)
            start.WorkingDirectory = workingDirectory;
        foreach (var argument in args)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync().WaitAsync(Limit);
            return (process.ExitCode, await stdout, await stderr);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }
}

/// <summary>
/// Checks of output that must hold no control character. The text of a failure shows the output with each control
/// character, format character and lone surrogate as <c>&lt;U+XXXX&gt;</c>: 'dotnet test' drops the result of a test
/// whose failure text holds a raw ESC, so a failure with the raw output would not show up at all. The rule is the one
/// of the lines of stderr (<c>CliContext.OneLine</c>): it goes by code point, so a valid surrogate pair (an emoji) is
/// no such character unless its code point is a control or format character, and U+200C and U+200D (the zero width
/// non-joiner and joiner, which the lines keep) are none.
/// </summary>
internal static class ControlText
{
    private static bool IsHidden(int codePoint) =>
        codePoint is not (0x200C or 0x200D)
        && (codePoint is >= 0xD800 and <= 0xDFFF
            || Rune.GetUnicodeCategory(new Rune(codePoint)) is UnicodeCategory.Control or UnicodeCategory.Format);

    /// <summary>The code points of the text, with a lone surrogate as its own value.</summary>
    private static IEnumerable<(int CodePoint, string Text)> CodePoints(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                yield return (char.ConvertToUtf32(text[i], text[i + 1]), text.Substring(i, 2));
                i++;
            }
            else
            {
                yield return (text[i], text[i].ToString());
            }
        }
    }

    /// <summary>The text with each code point of <see cref="IsHidden"/> but the line end as <c>&lt;U+XXXX&gt;</c>.</summary>
    public static string Shown(string text) =>
        string.Concat(CodePoints(text).Select(c => c.CodePoint != '\n' && IsHidden(c.CodePoint) ? $"<U+{c.CodePoint:X4}>" : c.Text));

    /// <summary>Fails when the text has such a code point outside its line ends.</summary>
    public static void ShouldHaveNone(string text) =>
        CodePoints(text.Replace(Environment.NewLine, "", StringComparison.Ordinal)).Where(c => IsHidden(c.CodePoint))
            .Select(c => $"U+{c.CodePoint:X4}").Should().BeEmpty(Shown(text));
}
