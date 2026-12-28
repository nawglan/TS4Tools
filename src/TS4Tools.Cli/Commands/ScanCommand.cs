// Source: legacy_references/Sims4Tools/s4pi/WrapperDealer/WrapperDealer.cs lines 53-67 (wrapper resolution being audited)
// See Scan/ScanEngine.cs for the classification.

using TS4Tools.Cli.Scan;

namespace TS4Tools.Cli.Commands;

/// <summary>
/// <c>ts4tools scan &lt;path&gt;... [--json f] [--markdown f] [--roundtrip] [--parallel N] [--types ..]</c>.
/// </summary>
internal static class ScanCommand
{
    public static readonly CommandSpec Spec = new(
        "scan",
        "ts4tools scan <path>... [--json <file>] [--markdown <file>] [--roundtrip] [--parallel N] [--types 0xT,0xT] [--all] [--quiet]",
        "Report which resources TS4Tools wrappers cannot handle, per resource type.",
        """
        Every *.package under the given paths (recursive; a path may also be one package) is opened
        and every resource is classified:
          ok                  a TS4Tools wrapper parsed it
          unwrapped           no TS4Tools wrapper for the type (raw bytes only; data is not read)
          unsupported-version the wrapper refused a newer format version (version recorded)
          parse-error         the wrapper threw (message recorded)
          roundtrip-mismatch  with --roundtrip: re-serialised bytes differ from the original
          empty               zero-length resource (e.g. 0xFFE0 deletion record); not a problem
          legacy-normalized   with --roundtrip: the bytes differ only in a field the legacy writer
                              always recomputes (RCOL chunk index, STBL string data length, RMAP object
                              length, the GEOM TGI offset that TS4 MorphMaker writes too small) and
                              nothing else; the legacy writer is the one of s4pi, or the one of TS4
                              MorphMaker for the chunk index of a BOND in its header layout; not a
                              problem, not counted as ok
          repaired-read       the stored zlib stream had a wrong checksum or was shorter than the index
                              size (filled with zeros), and the wrapper handled the repaired data; not
                              a problem, not counted as ok. Types without a wrapper are not read, so
                              they are not checked
        The summary lists, per type: tag, wrapper, counts per class, the unsupported-version
        histogram and up to 3 sample keys+packages per problem class. Packages that fail to open
        are listed. Exit code 1 if any resource is unwrapped,
        unsupported-version, parse-error or roundtrip-mismatch, or a package failed to open
        (empty, legacy-normalized and repaired-read resources do not count).
        The output and the reports do not show the user profile folder: it is shown as '~' (on
        Windows '%USERPROFILE%'), and messages show each scanned path as the folder name that
        'roots' in the report has. When two scanned paths have the same folder name, the
        second one shows as 'Mods#2' (for the name 'Mods'), a third one as 'Mods#3'. For a
        root name that ends in '.package', the number goes before the extension: 'x#2.package'.
        A folder whose name is the token that the report uses for a hidden folder gets a number
        too ('~#2'). The tokens are '~' on Linux and macOS, '%USERPROFILE%' on Windows, and
        '{Documents}' for a Documents folder outside the profile. 'rootDetails' in the JSON
        report gives, for each root, its 'pathArguments' and whether its name has a number. A
        position is 1-based among the path arguments, and options do not count. Paths that name
        the same folder or file are one root, scanned one time, with a warning for each other
        path. The file system decides it: a symbolic link, the letter case on a file system that
        ignores case, 'Mods' and './Mods', and a Windows short name of an existing folder
        ('C:\Users\JOHNSM~1') are one root. The root keeps the first path that is a hidden
        folder, else the first path above a hidden folder, else the first path. A root that is a
        hidden folder takes the folder's token, also when the path is a symbolic link to it. A
        hard link to a package file counts as another file. When scan cannot list the parent
        folder of a path, it does not match another letter case of the path's name. When one
        root is below another root, a package goes to the deepest root that holds it, in any
        command-line order: for 'scan /a /a/Mods', the path of '/a/Mods/x.package' is
        'Mods/x.package'. A hidden folder below a root that is a symbolic link shows as its token
        too: when '/tmp/alias' is a link to '/home', 'scan /tmp/alias' gives '~/Mods/x.package'.

        Options:
          --json <file>       Write the full report as JSON.
          --markdown <file>   Write the report as Markdown.
          --roundtrip         Also check that wrapper Data reproduces the original bytes.
          --parallel N        Packages scanned concurrently (default: CPU count).
          --types 0xT,0xT     Only scan these resource types.
          --all               Console table lists every type, not only those with problems.
          --quiet             No progress on stderr.
        """,
        1, int.MaxValue, ["--roundtrip", "--all", "--quiet"], ["--json", "--markdown", "--parallel", "--types"]);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        var options = new ScanOptions(
            args.Has("--roundtrip"),
            UnpackCommand.ParseParallel(args.Get("--parallel"), Environment.ProcessorCount),
            args.Get("--types") is { } types ? KeyFormat.ParseTypeList(types) : null);

        var registry = ScanEngine.CreateRegistry();
        bool quiet = args.Has("--quiet");
        var lastReport = Stopwatch.StartNew();
        void Progress(int done, int total)
        {
            if (quiet) return;
            if (done == total || lastReport.Elapsed.TotalSeconds >= 5)
            {
                context.Err.WriteLine($"scan: {done}/{total} packages");
                lastReport.Restart();
            }
        }

        // Not progress: --quiet does not hide it, because the report has fewer roots than the command line has paths.
        // It names positions and the root name, not a typed path: the redactor cannot hide every spelling of the profile.
        void DroppedRoot(ScanDroppedRoot dropped) =>
            context.Warn($"scan: path {dropped.PathArgument} is the same {(dropped.IsFile ? "file" : "folder")} as path " +
                         $"{dropped.KeptPathArgument} (root '{dropped.Name}') and is scanned one time");

        var report = await ScanEngine.ScanAsync(
                args.Positionals, options, registry, context.Redactor, Progress, DroppedRoot, context.CancellationToken)
            .ConfigureAwait(false);

        ScanOutput.WriteConsole(report, context.Out, args.Has("--all"));
        if (args.Get("--json") is { } json)
        {
            CreateParent(json);
            await ScanOutput.WriteJsonAsync(report, json, context.CancellationToken).ConfigureAwait(false);
            context.Out.WriteLine($"JSON report: {context.Redactor.Redact(json)}");
        }
        if (args.Get("--markdown") is { } md)
        {
            CreateParent(md);
            await ScanOutput.WriteMarkdownAsync(report, md, context.CancellationToken).ConfigureAwait(false);
            context.Out.WriteLine($"Markdown report: {context.Redactor.Redact(md)}");
        }
        return report.HasProblems ? ExitCodes.Failure : ExitCodes.Success;
    }

    private static void CreateParent(string file)
    {
        string? parent = Path.GetDirectoryName(Path.GetFullPath(file));
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
    }
}
