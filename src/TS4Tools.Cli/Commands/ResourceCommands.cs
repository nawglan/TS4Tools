// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1866-1880 (ExportFile: write one resource's decompressed bytes)
// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1634-1690 (ResourceReplace: package.ReplaceResource(rie, res))
// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 54-88 (SavePackage: in-place save)

using TS4Tools.Package;

namespace TS4Tools.Cli.Commands;

/// <summary>Single-resource <c>extract</c> and <c>replace</c>.</summary>
internal static class ResourceCommands
{
    public static readonly CommandSpec ExtractSpec = new(
        "extract",
        "ts4tools extract <package> <key> [<file>] [--use-s4s-filenames]",
        "Write one resource's decompressed bytes to a file.",
        """
        <key> is TTTTTTTT:GGGGGGGG:IIIIIIIIIIIIIIII (also 0xT-0xG-0xI, 'T:0x.. G:0x.. I:0x..', an
        unpack file name or an S4S file name). The first index entry with that key is used. Put an
        S4S file name in single quotes, because a shell can give '!' a special meaning.

        Options:
          --use-s4s-filenames  Without <file>, write to the current directory the file that
                               'unpack --use-s4s-filenames' writes for the resource: the same name,
                               and SimData as the XML of Sims 4 Studio when that XML gives back the
                               same bytes; else a note line gives the reason. A file that has that
                               name already is not overwritten.
                               With <file>, the option has no effect: the file gets the
                               decompressed bytes, and an existing <file> is overwritten.
        """,
        2, 3, ["--use-s4s-filenames"], []);

    public static readonly CommandSpec ReplaceSpec = new(
        "replace",
        "ts4tools replace <package> <key> <file> [--output <package>] [--force]",
        "Replace one resource's data with a file's bytes (in place, or into a new package).",
        """
        <key> takes the same forms as in 'extract'. For a SimData resource (type 0x545AC67A), a file
        with the SimData XML that Sims 4 Studio exports is converted to the binary form that the game
        reads. XML that cannot be converted changes no package; the message names the line.

        The resource keeps its compression label (0x5A42 entries are re-compressed). Without
        --output the package is saved in place; otherwise it is copied to --output first and the
        original is left untouched.

        Options:
          --output <package>  Write the result here instead of modifying <package>.
          --force             Overwrite an existing --output package.
        """,
        3, 3, ["--force"], ["--output"]);

    public static async Task<int> ExtractAsync(ParsedArgs args, CliContext context)
    {
        var key = KeyFormat.ParseKey(args.Positionals[1]);
        string? file = args.Positionals.Count > 2 ? args.Positionals[2] : null;
        if (file is null && !args.Has("--use-s4s-filenames"))
            throw new UsageException("a file name is required, or give --use-s4s-filenames to name the output");
        await using var package = await PackageFiles.OpenReadAsync(args.Positionals[0], context.CancellationToken)
            .ConfigureAwait(false);
        var entry = package.Find(key) ?? throw new CliException($"resource {KeyFormat.Compact(key)} not found");
        var read = await package.GetResourceDataWithRepairAsync(entry, context.CancellationToken).ConfigureAwait(false);
        var data = read.Data;
        string? binaryReason = null;
        if (file is null)
        {
            // Find returns the first entry with the key, so the name has no duplicate suffix.
            (file, data, _, binaryReason) = S4sName.ToFile(key, 0, data);
            // The user did not type this name, so a file that has it can hold an edit that they want to keep.
            if (File.Exists(file))
                throw new CliException($"output file exists: {file} (give <file> to write over it or to use another name)");
            // CreateNew never writes over a file, also one made after the check above. A failed write removes the
            // file that this run made, so that no part of the resource stays under its name. No temporary name: an
            // S4S name can have the 255 bytes that a file system takes, and a longer temporary name would fail.
            await WriteNewFileAsync(file, data, context.CancellationToken).ConfigureAwait(false);
        }
        else if (NamesStandardOutput(file))
        {
            // The data goes to the standard output stream of the process, not to a new open of the path: a new open
            // of a redirected file starts at offset 0 and truncates it, so ">>" lost the earlier content and "2>&1"
            // let the lines of stderr overwrite the data. Nothing else of this command writes to Out.
            if (context.StandardOutput is null && !OperatingSystem.IsWindows() && StandardOutputWriter.HandleProblem(1) is { } problem)
                throw new CliException(problem);
            await context.Out.FlushAsync(context.CancellationToken).ConfigureAwait(false);
            if (context.StandardOutput is { } given)
            {
                await given.WriteAsync(data, context.CancellationToken).ConfigureAwait(false);
                await given.FlushAsync(context.CancellationToken).ConfigureAwait(false);
            }
            else if (OperatingSystem.IsWindows() || StandardOutputCanSeek())
            {
                // A file, /dev/full or /dev/null: the console stream writes at the offset that stdout shares with
                // stderr, so that "2>&1" keeps the data and the lines in order, and it reports a failed write.
                await using var stdout = Console.OpenStandardOutput();
                await stdout.WriteAsync(data, context.CancellationToken).ConfigureAwait(false);
                await stdout.FlushAsync(context.CancellationToken).ConfigureAwait(false);
            }
            else
            {
                // A pipe, a FIFO, a socket or a terminal, which can be non-blocking (StandardOutputWriter).
                StandardOutputWriter.Write(data.Span, context.CancellationToken);
            }
        }
        else
        {
            // A file that the user names is written as the released tool wrote it: in place, so that a pipe, a
            // symbolic link, and the mode, owner and hard links of an existing file work.
            await using var fs = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            await fs.WriteAsync(data, context.CancellationToken).ConfigureAwait(false);
        }
        if (read.Repair.IsRepaired)
            context.Warn($"{KeyFormat.Compact(key)}: damaged zlib stream, {read.Repair.Describe()}");
        if (binaryReason is not null)
            context.Note($"the SimData keeps the data of the package (.SimData.data): {binaryReason}");
        // When the data went to the standard output, the line goes to stderr, so that stdout holds the data only.
        // On stderr the line follows the rule of the message lines there (CliContext.OneLine): the file can be a
        // symbolic link to the standard output with any name, and that name must not start a false line. On stdout
        // the line shows the path as it is, as every result line does.
        string done = $"Extracted {KeyFormat.Compact(key)} ({data.Length:N0} bytes) to {file}";
        if (NamesStandardOutput(file))
            context.Err.WriteLine(CliContext.OneLine(done));
        else
            context.Out.WriteLine(done);
        return ExitCodes.Success;
    }

    /// <summary>
    /// True when handle 1 can seek (a file, <c>/dev/full</c>, <c>/dev/null</c>). Those go through the console stream: a
    /// file stream writes at its own position (pwrite) and does not move the offset that stdout shares with stderr
    /// under <c>2&gt;&amp;1</c>, so the lines of stderr would overwrite the data. A pipe, a FIFO, a socket or a terminal
    /// cannot seek; the console stream of .NET ignores EPIPE there, so StandardOutputWriter writes to them. The caller
    /// checked with StandardOutputWriter.HandleProblem that handle 1 is open for writing.
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    private static bool StandardOutputCanSeek()
    {
        using var probe = new FileStream(new SafeFileHandle(1, ownsHandle: false), FileAccess.Write, 1);
        return probe.CanSeek;
    }

    /// <summary>The paths of the standard output of the process on Linux and macOS.</summary>
    private static readonly string[] StandardOutputPaths = ["/dev/stdout", "/dev/fd/1", "/proc/self/fd/1"];

    /// <summary>
    /// True when <paramref name="file"/> is the standard output of this process: its full path is <c>/dev/stdout</c>,
    /// <c>/dev/fd/1</c> or <c>/proc/self/fd/1</c>, or a chain of symbolic links from it reaches one of them (at most
    /// 40 links, as the system follows). A path that cannot be read is not the standard output. On Windows no path is.
    /// </summary>
    internal static bool NamesStandardOutput(string file)
    {
        if (OperatingSystem.IsWindows())
            return false;
        try
        {
            string path = Path.GetFullPath(file);
            for (int links = 0; links <= 40; links++)
            {
                if (StandardOutputPaths.Contains(path, StringComparer.Ordinal))
                    return true;
                string? target = new FileInfo(path).LinkTarget;
                if (target is null)
                    return false;
                path = Path.GetFullPath(target, Path.GetDirectoryName(path) ?? "/");
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Writes a new file, and removes it when the write fails.</summary>
    private static async Task WriteNewFileAsync(string path, ReadOnlyMemory<byte> data, CancellationToken ct)
    {
        var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
        try
        {
            await using (fs.ConfigureAwait(false))
            {
                await fs.WriteAsync(data, ct).ConfigureAwait(false);
            }
        }
        catch
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
            throw;
        }
    }

    public static async Task<int> ReplaceAsync(ParsedArgs args, CliContext context)
    {
        var ct = context.CancellationToken;
        string source = args.Positionals[0];
        var key = KeyFormat.ParseKey(args.Positionals[1]);
        string file = args.Positionals[2];
        string? output = args.Get("--output");

        if (!File.Exists(source))
            throw new CliException($"package not found: {source}");
        if (!File.Exists(file))
            throw new CliException($"file not found: {file}");
        byte[] data = await PackCommand.ReadResourceFileAsync(file, ct).ConfigureAwait(false);
        byte[] stored = PackCommand.ToResourceData(key, data, file);
        bool convertedXml = !ReferenceEquals(stored, data);
        data = stored;

        string target = source;
        if (output != null)
        {
            var match = FileIdentity.Compare(output, source);
            if (match == FileMatch.Unknown)
                throw new UsageException("cannot tell whether --output is the same file as <package>; choose another output file");
            if (match == FileMatch.Same)
                throw new UsageException("--output is the same file as <package>; omit --output to replace in place");
            if (File.Exists(output) && !args.Has("--force"))
                throw new CliException($"output package exists: {output} (use --force to overwrite)");
            // Validate the source before copying it.
            await using (var check = await PackageFiles.OpenReadAsync(source, ct).ConfigureAwait(false))
            {
                if (check.Find(key) is null)
                    throw new CliException($"resource {KeyFormat.Compact(key)} not found");
            }
            // Edit a copy next to the output and move it into place only when the save succeeded, so a failure or
            // Ctrl-C never leaves a half-written output or destroys an existing one.
            await PackageFiles.WriteEditedCopyAsync(source, output,
                (temp, token) => ReplaceInPlaceAsync(temp, key, data, token), ct).ConfigureAwait(false);
            target = output;
        }
        else
        {
            await ReplaceInPlaceAsync(target, key, data, ct).ConfigureAwait(false);
        }
        // After the save: a failed save converted nothing that the user can use.
        if (convertedXml)
            context.Note("converted 1 SimData file from XML");
        context.Out.WriteLine($"Replaced {KeyFormat.Compact(key)} with {data.Length:N0} bytes from {file} in {target}");
        return ExitCodes.Success;
    }

    private static async Task ReplaceInPlaceAsync(string path, ResourceKey key, byte[] data, CancellationToken ct)
    {
        DbpfPackage package;
        try
        {
            package = await DbpfPackage.OpenAsync(path, readWrite: true, ct).ConfigureAwait(false);
        }
        catch (PackageFormatException ex)
        {
            throw new CliException($"{path}: not a valid package: {ex.Message}");
        }
        await using (package.ConfigureAwait(false))
        {
            var entry = package.Find(key) ?? throw new CliException($"resource {KeyFormat.Compact(key)} not found");
            package.ReplaceResource(entry, data);
            await package.SaveAsync(ct).ConfigureAwait(false);
        }
    }
}
