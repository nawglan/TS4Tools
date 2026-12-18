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
        bool overwrite = true;
        string? binaryReason = null;
        if (file is null)
        {
            // Find returns the first entry with the key, so the name has no duplicate suffix.
            (file, data, _, binaryReason) = S4sName.ToFile(key, 0, data);
            // The user did not type this name, so a file that has it can hold an edit that they want to keep.
            if (File.Exists(file))
                throw new CliException($"output file exists: {file} (give <file> to write over it or to use another name)");
            overwrite = false;
        }
        // A temporary file next to the output, then a rename: a failed write leaves no partial file and keeps an
        // existing output as it was.
        string temp = Path.GetFullPath(file) + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            await using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true))
            {
                await fs.WriteAsync(data, context.CancellationToken).ConfigureAwait(false);
            }
            File.Move(temp, file, overwrite);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
        }
        if (read.Repair.IsRepaired)
            context.Warn($"{KeyFormat.Compact(key)}: damaged zlib stream, {read.Repair.Describe()}");
        if (binaryReason is not null)
            context.Err.WriteLine($"note: the SimData keeps the data of the package (.SimData.data): {binaryReason}");
        context.Out.WriteLine($"Extracted {KeyFormat.Compact(key)} ({data.Length:N0} bytes) to {file}");
        return ExitCodes.Success;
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
            context.Err.WriteLine("note: converted 1 SimData file from XML");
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
