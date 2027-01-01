// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and asks for an output file in a save
// dialog. These are the checks of an output file that 'blender' and 'morph' make before their work starts, so that the
// work is not lost to an output that cannot be written.

using TS4Tools.IO;
using TS4Tools.Package;

namespace TS4Tools.Cli;

/// <summary>Checks of an output file that a command makes before it reads its inputs or starts a long task.</summary>
internal static class OutputFiles
{
    /// <summary>Refuses an output that is a folder, an existing file without <c>--force</c>, or a path whose folder does
    /// not exist or takes no new file. Runs before the work starts (for example a run of Blender or a morph build), so
    /// that the work is not lost to an output that cannot be written. <paramref name="temporaryNames"/> is the number
    /// of temporary names that the write puts one on the other beside the output (TemporaryFile.Beside); the last of
    /// them must be a name that the folder takes.</summary>
    public static string CheckOutput(string output, ParsedArgs args, CliContext context, int temporaryNames)
    {
        CheckNotEmpty(output);
        if (Directory.Exists(output))
            throw new CliException($"the output is a folder: {output}");
        if (File.Exists(output) && !args.Has("--force"))
            throw new CliException($"output exists: {output} (use --force to overwrite)");
        var folder = Path.GetDirectoryName(Path.GetFullPath(output));
        if (folder is null)
            return output;
        if (!Directory.Exists(folder))
            throw new CliException($"the folder of the output does not exist: {folder}");
        // A temporary name is cut to fit a file name, so an output name that is too long is refused by its length:
        // the rename at the end would fail after the work. The limit is 255 UTF-8 bytes (255 UTF-16 units on
        // Windows).
        string name = Path.GetFileName(Path.GetFullPath(output));
        if ((OperatingSystem.IsWindows() ? name.Length : Encoding.UTF8.GetByteCount(name)) > 255)
            throw new CliException($"the name of the output is too long: {Path.GetFileName(output)}");
        // The output is written as a new file beside its final name and renamed, so the folder must take a new file
        // with the last temporary name. The probe has that name; it is empty and is deleted when it closes.
        string probe = Path.GetFullPath(output);
        for (int i = 0; i < temporaryNames; i++)
            probe = TemporaryFile.Beside(probe);
        try
        {
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1,
                FileOptions.DeleteOnClose);
        }
        catch (PathTooLongException)
        {
            throw new CliException($"the path of the output is too long: {output}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new CliException($"the folder of the output cannot be written: {folder} ({context.Redactor.Redact(ex.Message)})");
        }
        return output;
    }

    /// <summary>Refuses an empty or white-space output path, which .NET refuses with an argument error that names no
    /// option. <see cref="CheckOutput"/> runs it first; a command runs it before any other use of the path.</summary>
    /// <exception cref="UsageException">The path is empty or white space.</exception>
    public static void CheckNotEmpty(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            throw new UsageException("the output path is empty");
    }

    /// <summary>
    /// Refuses an output that is the same file as one of <paramref name="inputs"/>, or that may be: with --force the
    /// output would replace that input (for example a package of the game, of --base or --rigs, a .blend or a mesh
    /// file). Runs before the work starts. The rule of <c>replace --output</c> against its package.
    /// </summary>
    public static void CheckNotAnInput(string output, IEnumerable<string> inputs)
    {
        // An output that does not exist is no file, so it is no input: each input was read, or is a file that a walk
        // listed. The inputs are a lazy list, so the folders of --rigs and --base are not walked for this case.
        if (!File.Exists(output))
            return;
        foreach (var input in inputs.Distinct(StringComparer.Ordinal))
        {
            var match = FileIdentity.Compare(output, input);
            if (match == FileMatch.Unknown)
                throw new UsageException($"cannot tell whether the output is the same file as the input {input}; choose another output file");
            if (match == FileMatch.Same)
                throw new UsageException($"the output is the same file as the input {input}; choose another output file");
        }
    }
}
