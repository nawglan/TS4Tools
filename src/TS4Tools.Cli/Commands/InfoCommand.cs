// Source: legacy_references/Sims4Tools/s4pi/Package/Package.cs lines 263-338 (header fields shown)
// Source: legacy_references/Sims4Tools/s4pe/PackageInfo/PackageInfoWidget.cs (s4pe "Package info" panel, the GUI equivalent)

using TS4Tools.IO;
using TS4Tools.Package;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools info &lt;package&gt; [--json]</c>: header fields and resource count.</summary>
internal static class InfoCommand
{
    public static readonly CommandSpec Spec = new(
        "info",
        "ts4tools info <package> [--json]",
        "Show the DBPF header fields and resource count of a package.",
        """
        Options:
          --json    Write the header as a JSON object instead of text.
        """,
        1, 1, ["--json"], []);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        string path = args.Positionals[0];
        await using var package = await PackageFiles.OpenReadAsync(path, context.CancellationToken).ConfigureAwait(false);
        var h = ManifestHeader.From(package);

        if (args.Has("--json"))
        {
            using var json = new JsonOutput(context.Out);
            var w = json.Writer;
            w.WriteStartObject();
            w.WriteString("file", Path.GetFileName(path));
            w.WriteNumber("fileLength", new FileInfo(path).Length);
            w.WriteString("magic", h.Magic);
            w.WriteNumber("major", h.Major);
            w.WriteNumber("minor", h.Minor);
            w.WriteNumber("userVersionMajor", h.UserVersionMajor);
            w.WriteNumber("userVersionMinor", h.UserVersionMinor);
            w.WriteNumber("unused1", h.Unused1);
            w.WriteNumber("creationTime", h.CreationTime);
            w.WriteNumber("updatedTime", h.UpdatedTime);
            w.WriteNumber("unused2", h.Unused2);
            w.WriteNumber("indexCount", h.IndexCount);
            w.WriteNumber("indexRecordPositionLow", h.IndexRecordPositionLow);
            w.WriteNumber("indexSize", h.IndexSize);
            w.WriteNumber("unused3", h.Unused3);
            w.WriteNumber("unused4", h.Unused4);
            w.WriteNumber("indexPosition", h.IndexPosition);
            w.WriteString("unused5", h.Unused5);
            w.WriteString("indexType", h.IndexType);
            w.WriteNumber("resourceCount", package.ResourceCount);
            w.WriteEndObject();
            return ExitCodes.Success;
        }

        var o = context.Out;
        o.WriteLine($"File:              {Path.GetFileName(path)} ({new FileInfo(path).Length:N0} bytes)");
        o.WriteLine($"Magic:             {h.Magic}");
        o.WriteLine($"Version:           {h.Major}.{h.Minor}");
        o.WriteLine($"User version:      {h.UserVersionMajor}.{h.UserVersionMinor}");
        o.WriteLine($"Creation time:     {h.CreationTime}");
        o.WriteLine($"Updated time:      {h.UpdatedTime}");
        o.WriteLine($"Unused1/2/3/4:     {h.Unused1} / {h.Unused2} / {h.Unused3} / {h.Unused4}");
        o.WriteLine($"Unused5:           {h.Unused5}");
        o.WriteLine($"Index type:        {h.IndexType}");
        o.WriteLine($"Index count:       {h.IndexCount}");
        o.WriteLine($"Index size:        {h.IndexSize}");
        o.WriteLine($"Index position:    {h.IndexPosition} (low field {h.IndexRecordPositionLow})");
        o.WriteLine($"Resources:         {package.ResourceCount}");
        return ExitCodes.Success;
    }
}

/// <summary>Opening packages with friendly errors.</summary>
internal static class PackageFiles
{
    /// <exception cref="CliException">The file does not exist.</exception>
    public static async Task<DbpfPackage> OpenReadAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
            throw new CliException($"package not found: {path}");
        return await OpenCheckedAsync(path, ct => DbpfPackage.OpenAsync(path, readWrite: false, ct), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Opens the package in <paramref name="stream"/>, which stays open after the package is disposed.</summary>
    /// <param name="stream">The open file of the package, positioned anywhere.</param>
    /// <param name="path">The path of the file, for the error text.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="CliException">The file is not a valid package.</exception>
    public static Task<DbpfPackage> OpenReadAsync(Stream stream, string path, CancellationToken cancellationToken) =>
        OpenCheckedAsync(path, ct => DbpfPackage.OpenAsync(stream, leaveOpen: true, ct), cancellationToken);

    private static async Task<DbpfPackage> OpenCheckedAsync(string path, Func<CancellationToken, Task<DbpfPackage>> open,
        CancellationToken cancellationToken)
    {
        try
        {
            return await open(cancellationToken).ConfigureAwait(false);
        }
        catch (PackageFormatException ex)
        {
            throw new CliException($"{path}: not a valid package: {ex.Message}");
        }
    }

    /// <summary>
    /// Writes <paramref name="output"/> as an edited copy of <paramref name="source"/>: copies the source to a temporary
    /// file next to the output, runs <paramref name="edit"/> on that file, and moves it into place only when the edit
    /// succeeded. A failure or Ctrl-C never leaves a half-written output and keeps an existing one. Used by
    /// <c>replace --output</c>, <c>simdata update</c> (a package with <c>--output</c>), <c>blender import</c> and
    /// <c>morph</c>.
    /// </summary>
    public static async Task WriteEditedCopyAsync(string source, string output,
        Func<string, CancellationToken, Task> edit, CancellationToken cancellationToken,
        Func<string, CancellationToken, Task>? copy = null, Action? beforeMove = null)
    {
        string fullOutput = Path.GetFullPath(output);
        string temp = TemporaryFile.Beside(fullOutput);
        try
        {
            // copy: writes the bytes of the source to the new temporary file, in place of a copy of the path (the
            // write of 'simdata update' copies the bytes that it read, from the open handle).
            if (copy is null)
                File.Copy(source, temp);
            else
                await copy(temp, cancellationToken).ConfigureAwait(false);
            // The copy inherits a read-only source's attributes; the copy itself must be writable.
            File.SetAttributes(temp, File.GetAttributes(temp) & ~FileAttributes.ReadOnly);
            await edit(temp, cancellationToken).ConfigureAwait(false);
            // beforeMove: a test seam (CliContext.BeforeOutputRename), which runs when the edited copy is complete.
            beforeMove?.Invoke();
            // A cancel that came during the edit stops the run here, before the output is replaced.
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, fullOutput, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* best effort */ }
        }
    }

    /// <summary>The compression label of a resource that a command adds to a package: ZLIB.</summary>
    public const ushort ZlibCompression = 0x5A42;

    /// <summary>
    /// Writes <paramref name="output"/> as a copy of <paramref name="source"/> in which each resource replaces the entry
    /// with its key, or is added with ZLIB compression (<see cref="WriteEditedCopyAsync"/>), and the entries with the
    /// keys of <paramref name="removed"/> are taken out. Used by <c>blender import</c> and <c>morph</c>.
    /// </summary>
    /// <param name="oneEntryPerKey">
    /// True (<c>morph</c>): a resource replaces the first entry with its key in index order, and each other entry with
    /// that key is removed, so that the output holds exactly one entry under the key. False (<c>blender import</c>):
    /// only the first entry is replaced and the others stay, the behavior of the releases up to 0.7.0, which
    /// <c>blender import</c> keeps (as <c>replace</c> keeps its own, in <c>ResourceCommands</c>).
    /// </param>
    public static Task WriteCopyWithResourcesAsync(string source, string output,
        IReadOnlyList<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources, IReadOnlyList<ResourceKey> removed,
        CancellationToken ct, Action? beforeMove = null, bool oneEntryPerKey = false) =>
        WriteEditedCopyAsync(source, output, async (temp, token) =>
        {
            await using var package = await DbpfPackage.OpenAsync(temp, readWrite: true, token).ConfigureAwait(false);
            foreach (var key in removed)
            {
                if (package.Find(key) is { } old)
                    package.DeleteResource(old);
            }
            foreach (var (key, data) in resources)
            {
                if (package.Find(key) is { } entry)
                {
                    package.ReplaceResource(entry, data);
                    if (oneEntryPerKey)
                    {
                        foreach (var other in package.FindAll(e => e.Key == key && !ReferenceEquals(e, entry)).ToList())
                            package.DeleteResource(other);
                    }
                }
                else
                {
                    package.SetCompression(package.AddResource(key, data)!, ZlibCompression);
                }
            }
            await package.SaveAsync(token).ConfigureAwait(false);
        }, ct, beforeMove: beforeMove);

    /// <summary>
    /// The packages of one path of a list option (<c>asm --clips</c>): the path itself when it is a file, else every
    /// <c>*.package</c> below the folder, in ordinal order of the path. A folder that cannot be read is an error: a
    /// check must not leave a folder out. (<c>blender</c> looks for one resource and has its own list, which warns
    /// and goes on.)
    /// </summary>
    /// <exception cref="CliException">The path does not exist.</exception>
    public static IEnumerable<string> PackagesOf(string path, string option)
    {
        if (Directory.Exists(path))
            return Directory.EnumerateFiles(path, "*.package", SearchOption.AllDirectories).Order(StringComparer.Ordinal);
        if (File.Exists(path))
            return [path];
        throw new CliException($"{option} path not found: {path}");
    }
}

/// <summary>An indented UTF-8 JSON writer onto a <see cref="TextWriter"/>.</summary>
internal sealed class JsonOutput : IDisposable
{
    private readonly TextWriter _target;
    private readonly MemoryStream _buffer = new();

    public JsonOutput(TextWriter target)
    {
        _target = target;
        Writer = new Utf8JsonWriter(_buffer, new JsonWriterOptions { Indented = true });
    }

    public Utf8JsonWriter Writer { get; }

    /// <summary>Moves what has been written so far to the target, keeping memory bounded for long outputs.</summary>
    public void Drain()
    {
        Writer.Flush();
        _target.Write(Encoding.UTF8.GetString(_buffer.GetBuffer(), 0, (int)_buffer.Length));
        _buffer.SetLength(0);
    }

    public void Dispose()
    {
        Drain();
        _target.WriteLine();
        Writer.Dispose();
        _buffer.Dispose();
    }
}
