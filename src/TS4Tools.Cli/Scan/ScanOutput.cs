// Report rendering for `ts4tools scan` (console table, JSON, Markdown).
// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/ExtList.cs lines 32-82 (type tags shown in every table)

using TS4Tools.Extensions;

namespace TS4Tools.Cli.Scan;

internal static class ScanOutput
{
    /// <summary>The name of a class in every report. A new class without a name fails here, in every test run.</summary>
    public static string ClassName(ScanClass cls) => cls switch
    {
        ScanClass.Ok => "ok",
        ScanClass.Unwrapped => "unwrapped",
        ScanClass.UnsupportedVersion => "unsupported-version",
        ScanClass.ParseError => "parse-error",
        ScanClass.RoundtripMismatch => "roundtrip-mismatch",
        ScanClass.Empty => "empty",
        ScanClass.LegacyNormalized => "legacy-normalized",
        ScanClass.RepairedRead => "repaired-read",
        _ => throw new ArgumentOutOfRangeException(nameof(cls), cls, "Scan class without a report name."),
    };

    private static long Count(TypeStats t, ScanClass cls) => t.Counts[(int)cls];

    private static string Tag(uint type) => ExtList.GetTag(type);

    private static long LegacyCount(TypeStats t) => t.Counts[(int)ScanClass.LegacyNormalized];

    private static long RepairedCount(TypeStats t) => t.Counts[(int)ScanClass.RepairedRead];

    /// <summary>Resources that are not problems but are not ok either: legacy-normalized and repaired-read.</summary>
    private static long NotedCount(TypeStats t) => LegacyCount(t) + RepairedCount(t);

    /// <summary>Types the console table lists by default: problems, and types with noted resources.</summary>
    private static IEnumerable<TypeStats> NoteworthyTypes(ScanReport report) =>
        report.Types.Values.Where(t => t.Problems > 0 || NotedCount(t) > 0)
            .OrderByDescending(t => t.Problems).ThenByDescending(NotedCount).ThenBy(t => t.ResourceType);

    private static IEnumerable<TypeStats> ProblemTypes(ScanReport report) =>
        report.Types.Values.Where(t => t.Problems > 0)
            .OrderByDescending(t => t.Problems).ThenBy(t => t.ResourceType);

    public static void WriteConsole(ScanReport report, TextWriter o, bool all)
    {
        o.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Scanned {report.PackagesScanned} package(s), {report.Resources:N0} resource(s), {report.Types.Count} type(s) in {report.Elapsed.TotalSeconds:F1}s{(report.Roundtrip ? " (round-trip checked)" : "")}"));
        o.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  ok {report.Count(ScanClass.Ok):N0}, unwrapped {report.Count(ScanClass.Unwrapped):N0}, unsupported-version {report.Count(ScanClass.UnsupportedVersion):N0}, parse-error {report.Count(ScanClass.ParseError):N0}, roundtrip-mismatch {report.Count(ScanClass.RoundtripMismatch):N0}, empty {report.Count(ScanClass.Empty):N0}, legacy-normalized {report.Count(ScanClass.LegacyNormalized):N0}, repaired-read {report.Count(ScanClass.RepairedRead):N0}"));
        o.WriteLine();

        var rows = (all ? report.Types.Values.OrderBy(t => t.ResourceType) : NoteworthyTypes(report)).ToList();
        if (rows.Count > 0)
        {
            o.WriteLine($"{"TYPE",-10} {"TAG",-5} {"WRAPPER",-28} {"TOTAL",9} {"OK",9} {"UNWRAP",9} {"UNSUPV",8} {"PARSE",8} {"RTRIP",8} {"EMPTY",8} {"LEGACY",8} {"REPAIR",8}");
            foreach (var t in rows)
            {
                string wrapper = t.Wrapper.Length > 28 ? t.Wrapper[..27] + "~" : t.Wrapper;
                o.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{KeyFormat.Hex32(t.ResourceType),-10} {Tag(t.ResourceType),-5} {wrapper,-28} {t.Total,9} {Count(t, ScanClass.Ok),9} {Count(t, ScanClass.Unwrapped),9} {Count(t, ScanClass.UnsupportedVersion),8} {Count(t, ScanClass.ParseError),8} {Count(t, ScanClass.RoundtripMismatch),8} {Count(t, ScanClass.Empty),8} {LegacyCount(t),8} {RepairedCount(t),8}"));
                foreach (var ((resource, version, max), count) in t.Versions.OrderBy(v => v.Key.Version))
                    o.WriteLine(string.Create(CultureInfo.InvariantCulture,
                        $"{"",17}{resource} version 0x{version:X} ({(version > max ? "" : "no verified layout; ")}max 0x{max:X}): {count}"));
            }
        }
        int okTypes = report.Types.Values.Count(t => t.Problems == 0 && NotedCount(t) == 0);
        if (!all && okTypes > 0)
            o.WriteLine($"({okTypes} type(s) fully ok not shown; use --all)");
        if (report.Count(ScanClass.LegacyNormalized) > 0)
            o.WriteLine("legacy-normalized: the output differs from the file only in fields that the legacy writer (s4pi, or TS4 MorphMaker for the chunk index of a BOND in its header layout) always recomputes; not counted as a problem (see --json or --markdown for samples).");
        if (report.Count(ScanClass.RepairedRead) > 0)
            o.WriteLine("repaired-read: the stored zlib stream had a wrong checksum or was shorter than the index size (filled with zeros); the wrapper handled the repaired data. Not counted as a problem, but the file is damaged (see --json or --markdown for samples).");

        if (report.FailedPackages.Count > 0)
        {
            o.WriteLine();
            o.WriteLine($"Packages that failed to open: {report.FailedPackages.Count}");
            foreach (var f in report.FailedPackages.Take(20))
                o.WriteLine($"  {f.Package}: {f.Message}");
            if (report.FailedPackages.Count > 20)
                o.WriteLine($"  ... {report.FailedPackages.Count - 20} more");
        }
    }

    public static async Task WriteJsonAsync(ScanReport report, string path, CancellationToken ct)
    {
        await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
        await using var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true });
        w.WriteStartObject();
        w.WriteNumber("formatVersion", 1);
        w.WriteString("generatedUtc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
        w.WriteStartArray("roots");
        foreach (var r in report.Roots) w.WriteStringValue(r);
        w.WriteEndArray();
        // What each name in roots stands for: the positions of its path arguments, and whether it has a number.
        w.WriteStartArray("rootDetails");
        foreach (var r in report.RootDetails)
        {
            w.WriteStartObject();
            w.WriteString("name", r.Name);
            w.WriteStartArray("pathArguments");
            foreach (int a in r.PathArguments) w.WriteNumberValue(a);
            w.WriteEndArray();
            w.WriteBoolean("generatedName", r.GeneratedName);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteBoolean("roundtrip", report.Roundtrip);
        if (report.TypeFilter != null)
        {
            w.WriteStartArray("typeFilter");
            foreach (var t in report.TypeFilter.Order()) w.WriteStringValue(KeyFormat.Hex32(t));
            w.WriteEndArray();
        }
        w.WriteNumber("packagesScanned", report.PackagesScanned);
        w.WriteNumber("resources", report.Resources);
        w.WriteNumber("elapsedSeconds", Math.Round(report.Elapsed.TotalSeconds, 1));
        w.WriteStartObject("totals");
        foreach (ScanClass c in Enum.GetValues<ScanClass>()) w.WriteNumber(ClassName(c), report.Count(c));
        w.WriteEndObject();
        // Which classes count as problems changes when a class is added, so the report says it itself:
        // a reader must not work it out from the class names. hasProblems is the exit code: true when
        // problemResources is above zero or failedPackages is not empty.
        w.WriteBoolean("hasProblems", report.HasProblems);
        w.WriteNumber("problemResources", report.Types.Values.Sum(t => t.Problems));

        w.WriteStartArray("failedPackages");
        foreach (var f in report.FailedPackages)
        {
            w.WriteStartObject();
            w.WriteString("package", f.Package);
            w.WriteString("message", f.Message);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        w.WriteStartArray("types");
        foreach (var t in report.Types.Values)
        {
            w.WriteStartObject();
            w.WriteString("type", KeyFormat.Hex32(t.ResourceType));
            w.WriteString("tag", Tag(t.ResourceType));
            w.WriteString("wrapper", t.Wrapper);
            w.WriteNumber("total", t.Total);
            w.WriteNumber("problemResources", t.Problems);
            w.WriteStartObject("counts");
            foreach (ScanClass c in Enum.GetValues<ScanClass>()) w.WriteNumber(ClassName(c), t.Counts[(int)c]);
            w.WriteEndObject();
            w.WriteStartArray("unsupportedVersions");
            foreach (var ((resource, version, max), count) in t.Versions.OrderBy(v => v.Key.Version))
            {
                w.WriteStartObject();
                w.WriteString("resource", resource);
                w.WriteString("version", "0x" + version.ToString("X", CultureInfo.InvariantCulture));
                w.WriteString("maxSupported", "0x" + max.ToString("X", CultureInfo.InvariantCulture));
                w.WriteNumber("count", count);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("parseErrors");
            foreach (var (message, count) in t.Messages.OrderByDescending(m => m.Value).ThenBy(m => m.Key, StringComparer.Ordinal))
            {
                w.WriteStartObject();
                w.WriteString("message", message);
                w.WriteNumber("count", count);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartObject("samples");
            foreach (ScanClass c in Enum.GetValues<ScanClass>())
            {
                if (c is ScanClass.Ok or ScanClass.Empty || t.Samples[(int)c].Count == 0) continue;
                w.WriteStartArray(ClassName(c));
                foreach (var s in t.Samples[(int)c])
                {
                    w.WriteStartObject();
                    w.WriteString("key", KeyFormat.Compact(s.Key));
                    w.WriteString("package", s.Package);
                    if (s.Detail.Length > 0) w.WriteString("detail", s.Detail);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            w.WriteEndObject();
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
        await w.FlushAsync(ct).ConfigureAwait(false);
    }

    private static string Md(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    /// <summary>
    /// Text outside a code span. A message can hold two paths that start with '~' (the user profile), and GitHub
    /// renders text between two tildes as strikethrough, so '~' is escaped. Inside a code span use <see cref="Md"/>:
    /// a backslash there is shown as it is.
    /// </summary>
    private static string MdText(string text) => Md(text).Replace("~", "\\~", StringComparison.Ordinal);

    /// <summary>The rule of the generated root names, in the Markdown preamble when a root has one (GitHub issue 193).</summary>
    internal const string GeneratedNamesSentence =
        "The roots are in command-line order. When two roots have the same folder name, the second one gets the number " +
        "`#2`, a third one `#3` (`Mods#2`, `x#2.package`). A root whose folder name is a name that the report uses for " +
        "a hidden folder (`~` on Linux and macOS, `%USERPROFILE%` on Windows, `{Documents}` for a Documents folder " +
        "outside the profile) gets a number too.";

    private static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    public static async Task WriteMarkdownAsync(ScanReport report, string path, CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Resource wrapper coverage scan");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture,
            $"Generated by `ts4tools scan{(report.Roundtrip ? " --roundtrip" : "")}` on {DateTime.UtcNow:yyyy-MM-dd} (UTC) over: {string.Join(", ", report.Roots.Select(r => $"`{Md(r)}`"))}.");
        sb.AppendLine("Package paths are relative to the scanned folder. Regenerate with `scripts/scan-unsupported.sh`.");
        if (report.RootDetails.Exists(r => r.GeneratedName))
            sb.AppendLine(GeneratedNamesSentence);
        sb.AppendLine();
        sb.AppendLine("Classes: **ok** (a TS4Tools wrapper parsed it" + (report.Roundtrip ? " and re-serialised it byte-identically" : "") +
                      "), **unwrapped** (no TS4Tools wrapper for the type; handled as raw bytes), **unsupported-version** " +
                      "(the wrapper refused a newer format version), **parse-error** (the wrapper threw), " +
                      "**roundtrip-mismatch** (parsed, but the re-serialised bytes differ" + (report.Roundtrip ? "" : "; not checked in this run") + "), **empty** (zero-length resource such as a 0xFFE0 deletion record in a Delta package; nothing to parse, not a problem)" +
                      ", **legacy-normalized** (the re-serialised bytes differ from the file only in a field that the legacy writer (s4pi, or TS4 MorphMaker for the chunk index of a BOND in its header layout) always recomputes, and in nothing else; the file stores another value; not a problem, not counted as ok" + (report.Roundtrip ? "" : "; not checked in this run") + ")" +
                      ", **repaired-read** (the stored zlib stream had a wrong checksum or was shorter than the index size and was filled with zeros; the wrapper handled the repaired data; not a problem, not counted as ok).");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| | Count |");
        sb.AppendLine("|---|---:|");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Packages scanned | {N(report.PackagesScanned)} |");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Packages that failed to open | {N(report.FailedPackages.Count)} |");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Resources | {N(report.Resources)} |");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Resource types | {N(report.Types.Count)} |");
        foreach (ScanClass c in Enum.GetValues<ScanClass>())
            sb.AppendLine(CultureInfo.InvariantCulture, $"| {ClassName(c)} | {N(report.Count(c))} |");
        sb.AppendLine();

        var problems = ProblemTypes(report).Where(t => t.Problems > 0 && t.Counts[(int)ScanClass.Unwrapped] < t.Problems).ToList();
        sb.AppendLine("## Wrapped types with problems");
        sb.AppendLine();
        if (problems.Count == 0)
        {
            sb.AppendLine("None.");
        }
        else
        {
            sb.AppendLine("| Type | Tag | Wrapper | Total | ok | unsupported-version | parse-error | roundtrip-mismatch | empty | legacy-normalized | repaired-read |");
            sb.AppendLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|");
            foreach (var t in problems)
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| `{KeyFormat.Hex32(t.ResourceType)}` | {Md(Tag(t.ResourceType))} | {Md(t.Wrapper)} | {N(t.Total)} | {N(Count(t, ScanClass.Ok))} | {N(Count(t, ScanClass.UnsupportedVersion))} | {N(Count(t, ScanClass.ParseError))} | {N(Count(t, ScanClass.RoundtripMismatch))} | {N(Count(t, ScanClass.Empty))} | {N(LegacyCount(t))} | {N(RepairedCount(t))} |");
        }
        sb.AppendLine();

        var legacyTypes = report.Types.Values.Where(t => LegacyCount(t) > 0).OrderByDescending(LegacyCount).ThenBy(t => t.ResourceType).ToList();
        if (legacyTypes.Count > 0)
        {
            sb.AppendLine("## Legacy-normalized resources");
            sb.AppendLine();
            sb.AppendLine("These resources store a value that the legacy writer (s4pi, or TS4 MorphMaker for the chunk index of a BOND in its header layout) always recomputes; TS4Tools follows legacy, so saving them changes only that field. They are not problems.");
            sb.AppendLine();
            sb.AppendLine("| Type | Tag | Wrapper | Count | Sample |");
            sb.AppendLine("|---|---|---|---:|---|");
            foreach (var t in legacyTypes)
            {
                var s = t.Samples[(int)ScanClass.LegacyNormalized].FirstOrDefault();
                string sample = s is null ? "" : $"`{KeyFormat.Compact(s.Key)}` in `{Md(s.Package)}`";
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| `{KeyFormat.Hex32(t.ResourceType)}` | {Md(Tag(t.ResourceType))} | {Md(t.Wrapper)} | {N(LegacyCount(t))} | {sample} |");
            }
            sb.AppendLine();
        }

        var repairedTypes = report.Types.Values.Where(t => RepairedCount(t) > 0).OrderByDescending(RepairedCount).ThenBy(t => t.ResourceType).ToList();
        if (repairedTypes.Count > 0)
        {
            sb.AppendLine("## Repaired reads");
            sb.AppendLine();
            sb.AppendLine("The stored zlib stream of these resources is damaged: its checksum is wrong, or it holds fewer bytes than the index size. TS4Tools ignores the checksum and fills the missing bytes with zeros, because the game was seen to use such data. Replacing the resource, changing its compression label, or `unpack` then `pack`, stores the repaired data with a correct checksum; a save that does not touch the resource keeps the damaged stream. Types without a wrapper are not read, so they are not checked.");
            sb.AppendLine();
            sb.AppendLine("| Type | Tag | Wrapper | Count | Sample |");
            sb.AppendLine("|---|---|---|---:|---|");
            foreach (var t in repairedTypes)
            {
                var s = t.Samples[(int)ScanClass.RepairedRead].FirstOrDefault();
                string sample = s is null ? "" : $"`{KeyFormat.Compact(s.Key)}` in `{Md(s.Package)}`{(s.Detail.Length > 0 ? " — " + MdText(s.Detail) : "")}";
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| `{KeyFormat.Hex32(t.ResourceType)}` | {Md(Tag(t.ResourceType))} | {Md(t.Wrapper)} | {N(RepairedCount(t))} | {sample} |");
            }
            sb.AppendLine();
        }

        var versioned = report.Types.Values.Where(t => t.Versions.Count > 0).ToList();
        if (versioned.Count > 0)
        {
            sb.AppendLine("## Unsupported versions");
            sb.AppendLine();
            sb.AppendLine("| Type | Tag | Wrapper | Version found | Max supported | Count |");
            sb.AppendLine("|---|---|---|---:|---:|---:|");
            foreach (var t in versioned)
                foreach (var ((resource, version, max), count) in t.Versions.OrderBy(v => v.Key.Version))
                    sb.AppendLine(CultureInfo.InvariantCulture,
                        $"| `{KeyFormat.Hex32(t.ResourceType)}` | {Md(Tag(t.ResourceType))} | {Md(resource)} | 0x{version:X} ({version}){(version > max ? "" : ", no verified layout")} | 0x{max:X} ({max}) | {N(count)} |");
            sb.AppendLine();
        }

        var details = problems.ToList();
        if (details.Count > 0)
        {
            sb.AppendLine("## Problem details");
            sb.AppendLine();
            foreach (var t in details)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"### `{KeyFormat.Hex32(t.ResourceType)}` {Md(Tag(t.ResourceType))} ({Md(t.Wrapper)})");
                sb.AppendLine();
                if (t.Messages.Count > 0)
                {
                    sb.AppendLine("Parse errors (numbers shown as `#`):");
                    sb.AppendLine();
                    foreach (var (message, count) in t.Messages.OrderByDescending(m => m.Value).ThenBy(m => m.Key, StringComparer.Ordinal))
                        sb.AppendLine(CultureInfo.InvariantCulture, $"- {N(count)} × `{Md(message)}`");
                    sb.AppendLine();
                }
                sb.AppendLine("Samples:");
                sb.AppendLine();
                foreach (ScanClass c in new[] { ScanClass.UnsupportedVersion, ScanClass.ParseError, ScanClass.RoundtripMismatch })
                    foreach (var s in t.Samples[(int)c])
                        sb.AppendLine(CultureInfo.InvariantCulture,
                            $"- {ClassName(c)}: `{KeyFormat.Compact(s.Key)}` in `{Md(s.Package)}`{(s.Detail.Length > 0 ? " — " + MdText(s.Detail) : "")}");
                sb.AppendLine();
            }
        }

        var unwrapped = report.Types.Values.Where(t => t.Counts[(int)ScanClass.Unwrapped] > 0)
            .OrderByDescending(t => t.Counts[(int)ScanClass.Unwrapped]).ThenBy(t => t.ResourceType).ToList();
        sb.AppendLine("## Unwrapped types (no TS4Tools wrapper)");
        sb.AppendLine();
        if (unwrapped.Count == 0)
        {
            sb.AppendLine("None.");
        }
        else
        {
            sb.AppendLine("| Type | Tag | Count | Sample |");
            sb.AppendLine("|---|---|---:|---|");
            foreach (var t in unwrapped)
            {
                var s = t.Samples[(int)ScanClass.Unwrapped].FirstOrDefault();
                string sample = s is null ? "" : $"`{KeyFormat.Compact(s.Key)}` in `{Md(s.Package)}`";
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| `{KeyFormat.Hex32(t.ResourceType)}` | {Md(Tag(t.ResourceType))} | {N(t.Counts[(int)ScanClass.Unwrapped])} | {sample} |");
            }
        }
        sb.AppendLine();

        var okTypes = report.Types.Values.Where(t => t.Problems == 0 && NotedCount(t) == 0).ToList();
        sb.AppendLine("## Fully supported types");
        sb.AppendLine();
        if (okTypes.Count == 0)
        {
            sb.AppendLine("None.");
        }
        else
        {
            sb.AppendLine("| Type | Tag | Wrapper | Count |");
            sb.AppendLine("|---|---|---|---:|");
            foreach (var t in okTypes)
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| `{KeyFormat.Hex32(t.ResourceType)}` | {Md(Tag(t.ResourceType))} | {Md(t.Wrapper)} | {N(t.Total)} |");
        }
        sb.AppendLine();

        sb.AppendLine("## Packages that failed to open");
        sb.AppendLine();
        if (report.FailedPackages.Count == 0)
            sb.AppendLine("None.");
        foreach (var f in report.FailedPackages)
            sb.AppendLine(CultureInfo.InvariantCulture, $"- `{Md(f.Package)}`: {MdText(f.Message)}");

        await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(false), ct).ConfigureAwait(false);
    }
}
