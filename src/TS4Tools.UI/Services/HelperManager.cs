using TS4Tools.Extensions;

namespace TS4Tools.UI.Services;

/// <summary>
/// Manages external helper programs for editing resources.
/// Parses *.helper configuration files and executes external editors.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs
/// Helper file format: legacy_references/Sims4Tools/s4pe/Helpers/Helpers.txt
/// </remarks>
public sealed class HelperManager
{
    private static readonly string[] ReservedKeywords = ["wrapper", "label", "desc", "command", "arguments", "readonly", "ignorewritetimestamp"];
    private static readonly string[] CommentMarkers = ["#", ";", "//"];

    private static HelperManager? _instance;
    private static readonly object Lock = new();

    private readonly List<HelperDefinition> _allHelpers = [];
    private readonly string _helpersFolder;
    private volatile bool _loaded;

    /// <summary>
    /// Gets the singleton instance of the HelperManager.
    /// </summary>
    public static HelperManager Instance
    {
        get
        {
            if (_instance == null)
            {
                lock (Lock)
                {
                    _instance ??= new HelperManager();
                }
            }
            return _instance;
        }
    }

    /// <summary>
    /// Gets all loaded helper definitions.
    /// </summary>
    public IReadOnlyList<HelperDefinition> AllHelpers
    {
        get
        {
            EnsureLoaded();
            return _allHelpers;
        }
    }

    private HelperManager()
    {
        // Helpers folder is next to the executable
        var appDir = AppContext.BaseDirectory;
        _helpersFolder = Path.Combine(appDir, "Helpers");
    }

    /// <summary>Creates a manager that reads the *.helper files of a given folder (for tests).</summary>
    internal HelperManager(string helpersFolder)
    {
        _helpersFolder = helpersFolder;
    }

    /// <summary>
    /// Loads the helper definitions on a worker thread, so the Helpers folder is not read on the
    /// UI thread when the first resource is selected.
    /// </summary>
    public Task PreloadAsync() => _loaded ? Task.CompletedTask : Task.Run(EnsureLoaded);

    /// <summary>
    /// Reloads all helper definitions from disk.
    /// </summary>
    public void Reload()
    {
        lock (Lock)
        {
            _allHelpers.Clear();
            _loaded = false;
            EnsureLoaded();
        }
    }

    /// <summary>
    /// Gets helpers that match the given resource type and wrapper name.
    /// </summary>
    /// <param name="resourceType">The resource type ID.</param>
    /// <param name="resourceGroup">The resource group ID.</param>
    /// <param name="instance">The resource instance ID.</param>
    /// <param name="wrapperName">The wrapper class name (e.g., "StblResource").</param>
    /// <returns>List of matching helpers.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 140-174
    /// </remarks>
    public List<HelperInstance> GetHelpersForResource(uint resourceType, uint resourceGroup, ulong instance, string? wrapperName)
    {
        EnsureLoaded();

        var result = new List<HelperInstance>();
        var wrapperLower = wrapperName?.ToLowerInvariant() ?? "";

        foreach (var helper in _allHelpers)
        {
            if (HelperMatchesResource(helper, resourceType, resourceGroup, instance, wrapperLower))
            {
                result.Add(new HelperInstance(helper, resourceType, resourceGroup, instance));
            }
        }

        return result;
    }

    private static bool HelperMatchesResource(HelperDefinition helper, uint resourceType, uint resourceGroup, ulong instance, string wrapperLower)
    {
        // Check wrapper match
        if (helper.Wrappers.Count > 0)
        {
            if (helper.Wrappers.Contains("*"))
                return true;

            if (!string.IsNullOrEmpty(wrapperLower) && helper.Wrappers.Any(w => string.Equals(w, wrapperLower, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        // Check ResourceType match
        if (helper.ResourceTypes.Count > 0)
        {
            if (helper.ResourceTypes.Contains("*"))
                return true;

            var typeHex = $"0x{resourceType:X8}";
            if (helper.ResourceTypes.Contains(typeHex))
                return true;
        }

        // Check ResourceGroup match
        if (helper.ResourceGroups.Count > 0)
        {
            if (helper.ResourceGroups.Contains("*"))
                return true;

            var groupHex = $"0x{resourceGroup:X8}";
            if (helper.ResourceGroups.Contains(groupHex))
                return true;
        }

        // Check Instance match
        if (helper.Instances.Count > 0)
        {
            if (helper.Instances.Contains("*"))
                return true;

            var instanceHex = $"0x{instance:X16}";
            if (helper.Instances.Contains(instanceHex))
                return true;
        }

        return false;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;

        lock (Lock)
        {
            if (_loaded) return;

            LoadHelpers();
            _loaded = true;
        }
    }

    /// <summary>
    /// Loads all *.helper files from the Helpers folder.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 21-84
    /// Legacy calls <c>Directory.GetFiles(folder, "*.helper")</c> (line 31) with no catch, so a folder that
    /// cannot be listed (or a missing one) throws out of its one-time setup.
    /// Planned difference from legacy: this port loads the helpers lazily, on each selection and at startup. A
    /// throw here would repeat on each selection (<c>_loaded</c> stays false) and would stop the startup steps
    /// after it. So a folder that cannot be listed is treated like a folder that does not exist: no helpers,
    /// one line in Debug, and the folder is not read again until <see cref="Reload"/>. The listing is made
    /// complete first, because <c>EnumerateFiles</c> is lazy and can fail in the middle. Then no helper is
    /// kept from a failed listing, the same as for a missing folder. Only errors of the file system and of
    /// access rights are caught (a folder that is removed after the check is a <c>DirectoryNotFoundException</c>,
    /// which is an <c>IOException</c>). The Debug lines hide the user profile folder in the paths that they name
    /// (<see cref="ErrorText.Redact"/>), as the error text of the application does: the Helpers folder is beside the
    /// executable, which can be below the profile.
    /// </remarks>
    private void LoadHelpers()
    {
        _allHelpers.Clear();

        if (!Directory.Exists(_helpersFolder))
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Helpers folder not found: {ErrorText.Redact(_helpersFolder)}");
            return;
        }

        List<string> files;
        try
        {
            files = Directory.EnumerateFiles(_helpersFolder, "*.helper").ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Helpers folder cannot be listed: {ErrorText.Redact(_helpersFolder)}: {ErrorText.Of(ex)}");
            return;
        }

        foreach (var file in files)
        {
            try
            {
                var helper = ParseHelperFile(file);
                if (helper != null && !string.IsNullOrEmpty(helper.Command))
                {
                    _allHelpers.Add(helper);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TS4Tools] Failed to parse helper file {ErrorText.Redact(file)}: {ErrorText.Of(ex)}");
            }
        }

        System.Diagnostics.Debug.WriteLine($"[TS4Tools] Loaded {_allHelpers.Count} helper definitions");
    }

    /// <summary>
    /// Parses a single .helper file.
    /// </summary>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 31-83
    /// </remarks>
    private static HelperDefinition? ParseHelperFile(string filePath)
    {
        var id = Path.GetFileNameWithoutExtension(filePath);
        var config = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["file"] = id
        };

        var inCommentBlock = false;

        using var reader = new StreamReader(filePath);
        while (reader.ReadLine() is { } line)
        {
            line = line.Trim();

            // Handle block comments
            if (inCommentBlock)
            {
                var endIdx = line.IndexOf("*/", StringComparison.Ordinal);
                if (endIdx >= 0)
                {
                    line = line[(endIdx + 2)..].Trim();
                    inCommentBlock = false;
                }
                else
                {
                    continue;
                }
            }

            // Handle line comments
            foreach (var marker in CommentMarkers)
            {
                var idx = line.IndexOf(marker, StringComparison.Ordinal);
                if (idx >= 0)
                {
                    line = line[..idx].Trim();
                }
            }

            if (string.IsNullOrEmpty(line)) continue;

            // Handle start of block comment
            var blockStart = line.IndexOf("/*", StringComparison.Ordinal);
            if (blockStart >= 0)
            {
                line = line[..blockStart].Trim();
                inCommentBlock = true;
            }

            if (string.IsNullOrEmpty(line)) continue;

            // Parse key: value or key=value
            var separatorIdx = line.IndexOfAny([':', '=']);
            if (separatorIdx < 0) continue;

            var key = line[..separatorIdx].Trim();
            var value = line[(separatorIdx + 1)..].Trim();

            // Normalize reserved keywords to lowercase
            if (ReservedKeywords.Contains(key.ToLowerInvariant()))
            {
                key = key.ToLowerInvariant();
            }

            // Don't overwrite existing keys
            config.TryAdd(key, value);
        }

        // Must have a command to be valid
        if (!config.ContainsKey("command"))
        {
            return null;
        }

        return new HelperDefinition
        {
            Id = id,
            Label = config.GetValueOrDefault("label", ""),
            Description = config.GetValueOrDefault("desc", ""),
            Command = config.GetValueOrDefault("command", ""),
            Arguments = config.GetValueOrDefault("arguments", ""),
            // Source: Helpers.cs lines 107-110 (a flag is set only when it has a value)
            IsReadOnly = config.GetValueOrDefault("readonly", "").Length > 0,
            IgnoreWriteTimestamp = config.GetValueOrDefault("ignorewritetimestamp", "").Length > 0,
            Wrappers = ParseSpaceSeparatedList(config.GetValueOrDefault("wrapper", "")),
            ResourceTypes = ParseSpaceSeparatedList(config.GetValueOrDefault("ResourceType", "")),
            ResourceGroups = ParseSpaceSeparatedList(config.GetValueOrDefault("ResourceGroup", "")),
            Instances = ParseSpaceSeparatedList(config.GetValueOrDefault("Instance", ""))
        };
    }

    private static List<string> ParseSpaceSeparatedList(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];

        return [.. value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }
}

/// <summary>
/// Represents a helper definition loaded from a .helper file.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 104-130
/// </remarks>
public sealed class HelperDefinition
{
    /// <summary>
    /// Unique identifier (filename without extension).
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Display label for the helper button.
    /// </summary>
    public string Label { get; init; } = "";

    /// <summary>
    /// Description/tooltip for the helper.
    /// </summary>
    public string Description { get; init; } = "";

    /// <summary>
    /// Command to execute (executable path or name).
    /// </summary>
    public required string Command { get; init; }

    /// <summary>
    /// Arguments to pass to the command. {} is replaced with the path of the file of the run.
    /// </summary>
    public string Arguments { get; init; } = "";

    /// <summary>
    /// If true, changes from the helper won't be imported back.
    /// </summary>
    public bool IsReadOnly { get; init; }

    /// <summary>
    /// If true, always assume file was modified (don't check timestamp).
    /// </summary>
    public bool IgnoreWriteTimestamp { get; init; }

    /// <summary>
    /// Wrapper class names this helper applies to.
    /// </summary>
    public List<string> Wrappers { get; init; } = [];

    /// <summary>
    /// Resource types (as hex strings like 0x12345678) this helper applies to.
    /// </summary>
    public List<string> ResourceTypes { get; init; } = [];

    /// <summary>
    /// Resource groups (as hex strings) this helper applies to.
    /// </summary>
    public List<string> ResourceGroups { get; init; } = [];

    /// <summary>
    /// Resource instances (as hex strings) this helper applies to.
    /// </summary>
    public List<string> Instances { get; init; } = [];

    /// <summary>
    /// Gets whether this helper exchanges data through a file (has {} in command or arguments).
    /// Otherwise the resource is passed on the clipboard.
    /// </summary>
    /// <remarks>Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs line 106 (export)</remarks>
    public bool UsesFileExport => Command.Contains("{}", StringComparison.Ordinal) || Arguments.Contains("{}", StringComparison.Ordinal);
}

/// <summary>
/// Result of executing a helper program.
/// </summary>
public sealed class HelperExecutionResult
{
    /// <summary>
    /// Whether the helper executed successfully.
    /// </summary>
    public bool Success { get; init; }

    /// <summary>
    /// Modified resource data if the helper modified the file.
    /// Null if readonly or no changes detected.
    /// </summary>
    public byte[]? ModifiedData { get; init; }

    /// <summary>
    /// Error message if execution failed.
    /// </summary>
    public string? ErrorMessage { get; init; }

    /// <summary>
    /// The file of the helper, if the helper ended, the file can hold changes, and nothing read them; else null.
    /// That happens when the read of the file failed, when the helper exited with a code that is not zero, and when
    /// the processExited callback threw. The file is the only copy of the changes, so it is not deleted: the caller
    /// tells the user where it is. Legacy deletes the file in each of these cases
    /// (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 187-188 and 203).
    /// </summary>
    public HelperUnreadFile? UnreadFile { get; init; }

    /// <summary>
    /// The file of a run that returned changed data (<see cref="ModifiedData"/> differs from the data that the helper
    /// received), with its write time at the read of that data; else null. It is null too when that write time
    /// could not be read: nothing can then tell if a program wrote to the file later, so no caller may delete it.
    /// The helper deleted the file one time before it returned, and that delete can have failed (a sync client held
    /// the file). A failed delete leaves the file: it can be the only copy of the data, and the caller has not
    /// applied that data yet. A caller that applied, declined or stored the data can delete the file again with
    /// <see cref="ExternalEditFileCleanup.DeleteIfNotWrittenSinceAsync"/> (issue #377). A file that is gone makes
    /// that delete a no-op. No legacy counterpart: legacy deletes the file once and reports nothing about it
    /// (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 201-204).
    /// </summary>
    public HelperRunFile? RunFile { get; init; }
}

/// <summary>
/// The file of a helper run that returned changed data, and the write time that the file had when the data was read.
/// The two go together: a second delete of the file is right only while the file still has this write time. A
/// program can save into the file after the helper ended (a helper that only starts another program, for example),
/// and the file then holds data that nothing read.
/// </summary>
/// <param name="Path">The path of the file.</param>
/// <param name="WriteTimeUtc">The write time of the file in UTC, read right before its data was read.</param>
public sealed record HelperRunFile(string Path, DateTime WriteTimeUtc);

/// <summary>
/// A helper file that was kept because it can hold changes that nothing read: the read of the file after the helper
/// ended failed, the helper exited with a code that is not zero, or the processExited callback threw. The changes of a
/// helper that exited with an error code are not applied: the helper did not finish, and the user can import the file.
/// </summary>
/// <param name="Path">The path of the file.</param>
/// <param name="Changed">
/// True if the file holds changes: its write time changed while the helper ran, or its content is known to differ
/// from the data that the helper received (compared after an exit with an error code). False if the file can hold
/// changes but its content was not compared (a read that failed after a normal exit, or a processExited callback
/// that threw) or could not be read.
/// </param>
public sealed record HelperUnreadFile(string Path, bool Changed);

/// <summary>
/// A helper instance bound to a specific resource for execution.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 116-128
/// </remarks>
public sealed class HelperInstance
{
    private readonly HelperDefinition _definition;
    private readonly uint _resourceType;
    private readonly uint _resourceGroup;
    private readonly ulong _instance;

    public HelperInstance(HelperDefinition definition, uint resourceType, uint resourceGroup, ulong instance)
    {
        _definition = definition;
        _resourceType = resourceType;
        _resourceGroup = resourceGroup;
        _instance = instance;
    }

    public string Id => _definition.Id;
    public string Label => !string.IsNullOrEmpty(_definition.Label) ? _definition.Label : _definition.Id;
    public string Description => _definition.Description;
    public string Command => _definition.Command;
    public string Arguments => _definition.Arguments;
    public bool IsReadOnly => _definition.IsReadOnly;

    /// <summary>Only a helper that exchanges a file can ignore the file's write time.</summary>
    /// <remarks>Source: Helpers.cs line 107</remarks>
    public bool IgnoreWriteTimestamp => UsesFileExport && _definition.IgnoreWriteTimestamp;

    public bool UsesFileExport => _definition.UsesFileExport;

    /// <summary>
    /// Makes the name of the file for one run of this helper. Every call gives a new name (see
    /// <see cref="ExternalEditFile"/>). The file goes to the folder of kept edits, or to the temporary folder of the
    /// system when that folder takes no file (<see cref="ExternalEditFolder"/>).
    /// </summary>
    /// <param name="resourceName">Optional resource name.</param>
    /// <param name="clock">The clock for the time in the name; null for the clock of the system.</param>
    /// <returns>The name of the file, with no folder.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 126-127 (the file is in the
    /// temporary folder and has the TGIN name) and legacy_references/Sims4Tools/s4pi Extras/Extensions/TGIN.cs
    /// lines 160-181 (the name ends in the extension of the type, so that the helper program knows the kind of the
    /// file). <see cref="ExternalEditFile"/> states the planned difference from legacy in the name, and
    /// <see cref="ExternalEditFolder"/> the one in the folder.
    /// </remarks>
    internal string NewRunFileName(string? resourceName = null, TimeProvider? clock = null) =>
        ExternalEditFile.NewName(
            new ResourceKey(_resourceType, _resourceGroup, _instance),
            ExtList.GetExtension(_resourceType),
            resourceName,
            clock);

    /// <summary>
    /// Expands command and arguments with the actual filename and resource properties.
    /// </summary>
    /// <param name="filename">The path of the file of the run to substitute for {}; null when the helper does not use a file.</param>
    /// <param name="properties">
    /// The resource's field values by lower case name; <c>{name}</c> in the arguments is replaced by the value.
    /// </param>
    /// <returns>Tuple of (expanded command, expanded arguments).</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 252-257: {} is replaced in
    /// the command and the arguments, then every <c>{field}</c> of the resource in the arguments only.
    /// </remarks>
    public (string Command, string Arguments) ExpandCommandLine(string? filename, IReadOnlyDictionary<string, string>? properties = null)
    {
        var cmd = Command;
        var args = Arguments;

        if (filename != null)
        {
            cmd = cmd.Replace("{}", filename, StringComparison.Ordinal);
            args = args.Replace("{}", filename, StringComparison.Ordinal);
        }

        if (properties != null)
        {
            foreach (var (name, value) in properties)
            {
                args = args.Replace("{" + name.ToLowerInvariant() + "}", value, StringComparison.OrdinalIgnoreCase);
            }
        }

        return (cmd, args);
    }

    /// <summary>
    /// Expands the command and arguments into an argv list for execution.
    /// </summary>
    /// <remarks>
    /// Same substitutions as <see cref="ExpandCommandLine"/> (Source: legacy Helpers.cs lines 252-257), but the
    /// helper's own argument template is tokenised FIRST and each placeholder is substituted inside a single argv
    /// element. Resource field values come from untrusted package files, so they must never be able to add,
    /// split or quote arguments; control characters are also stripped from them. Legacy built one string and
    /// had this weakness.
    /// </remarks>
    public (string Command, IReadOnlyList<string> Arguments) ExpandArgumentList(
        string? filename, IReadOnlyDictionary<string, string>? properties = null)
    {
        var cmd = filename != null ? Command.Replace("{}", filename, StringComparison.Ordinal) : Command;
        var result = new List<string>();

        foreach (var token in TokenizeArguments(Arguments))
        {
            var arg = token;
            if (filename != null)
                arg = arg.Replace("{}", filename, StringComparison.Ordinal);

            if (properties != null)
            {
                foreach (var (name, value) in properties)
                {
                    arg = arg.Replace("{" + name.ToLowerInvariant() + "}", SanitizeArgumentValue(value),
                        StringComparison.OrdinalIgnoreCase);
                }
            }

            result.Add(arg);
        }

        return (cmd, result);
    }

    /// <summary>
    /// Splits an argument template on whitespace outside double quotes. Quotes are removed; <c>\"</c> is a literal quote.
    /// </summary>
    internal static List<string> TokenizeArguments(string template)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false, hasToken = false;

        for (int i = 0; i < template.Length; i++)
        {
            char c = template[i];
            if (c == '\\' && i + 1 < template.Length && template[i + 1] == '"')
            {
                current.Append('"');
                hasToken = true;
                i++;
            }
            else if (c == '"')
            {
                inQuotes = !inQuotes;
                hasToken = true;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (hasToken)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                    hasToken = false;
                }
            }
            else
            {
                current.Append(c);
                hasToken = true;
            }
        }

        if (hasToken)
            tokens.Add(current.ToString());

        return tokens;
    }

    private static string SanitizeArgumentValue(string value) =>
        string.Concat(value.Where(ch => !char.IsControl(ch)));

    /// <summary>
    /// Executes the helper with the given resource data.
    /// </summary>
    /// <param name="resourceData">The resource data to edit.</param>
    /// <param name="resourceName">Optional resource name for the name of the file of the run.</param>
    /// <param name="properties">The resource's field values for <c>{field}</c> arguments.</param>
    /// <param name="clipboard">
    /// Used when the command line has no <c>{}</c>: the resource is placed on the clipboard for the helper and the
    /// helper's result is read back from it.
    /// </param>
    /// <param name="processExited">
    /// Called when the helper program has ended, before its result is read from its file or the clipboard. That
    /// read is an await, and the helper's own file is deleted after it (a file that can hold changes that nothing
    /// read is kept, see <see cref="HelperExecutionResult.UnreadFile"/>), so from this call until the result is
    /// returned the changes exist only here. The caller can use it to keep its window open meanwhile. It is called
    /// on the synchronization context that this method was called on, and before the read starts: if the code
    /// after the exit runs on another thread, the call is sent to that context and waited for
    /// (<see cref="OnCallerContext"/>). No legacy counterpart: legacy blocks its window.
    /// </param>
    /// <param name="clock">
    /// The clock for the time in the name of the helper file, so that it is the clock of the other files of
    /// external edits; null for the clock of the system.
    /// </param>
    /// <param name="processStarted">
    /// Called right before the helper program starts, with the path of the helper file, or null for a helper that
    /// uses the clipboard. The caller can record the program as open until <paramref name="processExited"/>, so that
    /// a close of its window can ask first (issue #324). It is called on the synchronization context of the caller,
    /// as <paramref name="processExited"/> is (<see cref="OnCallerContext{T}"/>). If it throws, the helper does not
    /// start: the result is a failure with the message of the exception, and the file is deleted, as for a helper
    /// that cannot start. No legacy counterpart: legacy blocks its window.
    /// </param>
    /// <param name="nothingToApply">
    /// Called when the run returns no data and keeps no file, right before the file of the run is deleted. A caller
    /// that counts the edit as pending from <paramref name="processExited"/> can end the count here: the delete can
    /// wait for a network share, and nothing is left to apply (issue #374). It is not called for a helper that uses
    /// the clipboard, which has no file. Data that the helper returned as it received it counts as no data here,
    /// also when the result holds it. It is called on the synchronization context of the caller, as
    /// <paramref name="processExited"/> is. If it throws, the exception is ignored and the file is still deleted.
    /// No legacy counterpart: legacy blocks its window.
    /// </param>
    /// <param name="fileCleanup">
    /// Deletes the file of the run when it holds nothing to keep, with <see cref="FileSystem"/>, and deletes it again
    /// when the owner of the cleanup ends (the window closes), if the delete failed (a sync client holds the file) or
    /// has not ended then (issue #377). A file whose delete failed is not deleted again when the program wrote to it
    /// since, or when its write time cannot be read. Null deletes the file with <see cref="FileSystem"/> alone: a failed delete then
    /// leaves the file. The file of a run that returns changed data does not go to the cleanup here: the caller has
    /// not applied that data yet, so the file is deleted one time, and a failed delete leaves it. The result names
    /// that file (<see cref="HelperExecutionResult.RunFile"/>), so that the caller can give it to the cleanup when the
    /// data is applied, declined or stored. No legacy counterpart: legacy deletes the file once, in a finally block,
    /// and keeps no list of files that stay (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines
    /// 201-204).
    /// </param>
    /// <returns>
    /// The result. After a normal exit it holds data when the helper can have changed it: the write time of its file
    /// changed or cannot be read, the helper ignores the write time, or it uses the clipboard. That data can be the
    /// data that the helper received, and the caller compares the two. After an exit with an error code it holds no
    /// data. A file that can hold changes that nothing read is kept and named in
    /// <see cref="HelperExecutionResult.UnreadFile"/>.
    /// </returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 176-205 (execHelper),
    /// 252-279 (Execute). With a file the change is detected by the file's write time; with the clipboard
    /// there is nothing to compare, so whatever the helper leaves on the clipboard is taken as the new data.
    /// </remarks>
    public async Task<HelperExecutionResult> ExecuteAsync(
        ReadOnlyMemory<byte> resourceData,
        string? resourceName = null,
        IReadOnlyDictionary<string, string>? properties = null,
        IClipboardService? clipboard = null,
        Action? processExited = null,
        TimeProvider? clock = null,
        Action<string?>? processStarted = null,
        Action? nothingToApply = null,
        ExternalEditFileCleanup? fileCleanup = null)
    {
        var exited = OnCallerContext(processExited);
        var started = OnCallerContext(processStarted);
        var nothing = OnCallerContext(nothingToApply);
        return UsesFileExport
            ? await ExecuteWithFileAsync(resourceData, resourceName, properties, started, exited, clock, nothing,
                fileCleanup)
            : await ExecuteWithClipboardAsync(resourceData, properties, clipboard, started, exited);
    }

    /// <summary>
    /// Makes a callback run on the synchronization context of the caller (the UI thread in the application), also
    /// when the code that calls it runs on another thread. The view model counts a pending edit in this callback
    /// with a plain field that only the UI thread may change (issue #179). Today every await of this class returns
    /// to that context, but nothing made sure of it: one <c>ConfigureAwait(false)</c> would move the call to a
    /// thread pool thread.
    /// </summary>
    /// <param name="callback">The callback of the caller; null for none.</param>
    /// <returns>A callback that runs <paramref name="callback"/> on the context of the caller and returns when it
    /// ran, or null.</returns>
    /// <remarks>
    /// The call is sent (<see cref="SynchronizationContext.Send"/>), not posted: it must end before the result of the
    /// helper is read, else the edit is not counted as pending during that read. The UI thread does not wait for
    /// this method synchronously, so the send cannot block it. With no context (a test, a console) the callback
    /// runs where it is called. No legacy counterpart: legacy blocks its window while the helper runs.
    /// <para>
    /// The test with <see cref="object.ReferenceEquals"/> is only a shortcut. Avalonia gives a different context
    /// object for each dispatcher priority, so code on the UI thread can find another context object than the one
    /// captured here. The code then relies on the <c>Send</c> of the context: called on the thread of the context
    /// (the Avalonia dispatcher checks the thread), it runs the callback in place and does not wait for itself.
    /// </para>
    /// </remarks>
    internal static Action? OnCallerContext(Action? callback)
    {
        if (callback == null) return null;
        var context = SynchronizationContext.Current;
        if (context == null) return callback;
        return () =>
        {
            if (ReferenceEquals(SynchronizationContext.Current, context)) callback();
            else context.Send(static state => ((Action)state!)(), callback);
        };
    }

    /// <summary>
    /// <see cref="OnCallerContext(Action?)"/> for a callback with a value: it runs on the synchronization context of
    /// the caller and returns when it ran. An exception of the callback reaches the code that called it.
    /// </summary>
    /// <param name="callback">The callback of the caller; null for none.</param>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <returns>A callback that runs <paramref name="callback"/> on the context of the caller, or null.</returns>
    /// <remarks>No legacy counterpart: legacy blocks its window while the helper runs.</remarks>
    internal static Action<T>? OnCallerContext<T>(Action<T>? callback)
    {
        if (callback == null) return null;
        var context = SynchronizationContext.Current;
        if (context == null) return callback;
        return value =>
        {
            if (ReferenceEquals(SynchronizationContext.Current, context))
            {
                callback(value);
                return;
            }

            ExceptionDispatchInfo? failure = null;
            context.Send(_ =>
            {
                try
                {
                    callback(value);
                }
                catch (Exception ex)
                {
                    failure = ExceptionDispatchInfo.Capture(ex);
                }
            }, null);
            failure?.Throw();
        };
    }

    private async Task<HelperExecutionResult> ExecuteWithFileAsync(
        ReadOnlyMemory<byte> resourceData,
        string? resourceName,
        IReadOnlyDictionary<string, string>? properties,
        Action<string?>? processStarted,
        Action? processExited,
        TimeProvider? clock,
        Action? nothingToApply,
        ExternalEditFileCleanup? fileCleanup)
    {
        // True when the result holds data of the file that differs from the data of the resource: the caller still has
        // to apply it. Data that the helper returned as it received it is no edit (the caller compares too).
        var returnsData = false;

        // Every run has a file of its own: a file that could not be read is kept, and a later run for the same
        // resource must not write over it or delete it (see ExternalEditFile).
        var fileName = NewRunFileName(resourceName, clock);
        string? tempFile = null;

        // What the file can hold. It is NoChanges until the helper ended, so an exception before that keeps no file.
        // After that, the only step that can throw is the read of a file that can hold changes (or the processExited
        // callback, see below), so the catch block keeps the file by this state alone.
        var state = HelperFileState.NoChanges;
        HelperUnreadFile? keptFile = null;

        // True while the processExited callback runs. The program has ended, so its file can hold its changes, and
        // nothing has read them: a callback that throws (a Send of OnCallerContext at shutdown, for example) must not
        // make the finally block delete the file (issue #179).
        var inExitCallback = false;
        var lastWriteTime = DateTime.MinValue;

        try
        {
            // Write the resource data to the file of the run, in the folder of kept edits (or in the temporary folder
            // when that folder takes no file). The path is known before each write, so that the finally block deletes
            // a file that a failed write left.
            tempFile = await ExternalEditFolder.WriteNewFileAsync(FileSystem, fileName,
                resourceData.ToArray(), path => tempFile = path, fileCleanup);
            lastWriteTime = await FileSystem.GetLastWriteTimeUtcAsync(tempFile);

            // Expand command line
            var (cmd, args) = ExpandArgumentList(tempFile, properties);

            // The caller records the helper as open (issue #324). A callback that throws stops the run here: the
            // state is still NoChanges, so the catch block keeps no file and the finally block deletes it.
            processStarted?.Invoke(tempFile);

            // Execute the helper
            var exitCode = await ExecuteProcessAsync(cmd, args);
            inExitCallback = true;
            processExited?.Invoke();
            inExitCallback = false;

            state = await CheckFileAsync(tempFile, lastWriteTime);
            if (exitCode != 0)
            {
                // Planned difference from legacy: legacy reads nothing after an exit code that is not zero and
                // deletes the file (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 187-188 and
                // 203, Execute line 278), and AfterEdit then does nothing (legacy_references/Sims4Tools/s4pe/MainForm.cs
                // lines 3160 and 3219), so a change that the helper saved before it failed is lost with no word. Here a
                // file that can hold changes is kept, and the result names it (issue #179). Its data is not applied:
                // the helper did not finish, so the user decides, and can import the file.
                keptFile = await KeepFileAsync(tempFile, state, resourceData);
                return new HelperExecutionResult
                {
                    Success = false,
                    ErrorMessage = ExitCodeMessage(exitCode),
                    UnreadFile = keptFile
                };
            }

            // Check for modifications. A file that is gone is read too, as before: the read fails and says so.
            if (state != HelperFileState.NoChanges)
            {
                // The write time comes before the data: a save during or after the read then shows as a newer time,
                // and the caller does not delete the file again (HelperRunFile.WriteTimeUtc).
                var readTime = await TryReadWriteTimeAsync(tempFile);
                var modifiedData = await FileSystem.ReadAllBytesAsync(tempFile);
                returnsData = !modifiedData.AsSpan().SequenceEqual(resourceData.Span);
                return new HelperExecutionResult
                {
                    Success = true,
                    ModifiedData = modifiedData,
                    RunFile = returnsData && readTime is { } time ? new HelperRunFile(tempFile, time) : null
                };
            }

            return new HelperExecutionResult { Success = true };
        }
        catch (Exception ex)
        {
            // The file was the only copy of the changes of the helper: it is kept, not deleted (as the file of the
            // text and the hex editor, issue #160).
            // With no path, the run stopped before the write of its file: there is no file to keep.
            if (tempFile != null)
            {
                if (inExitCallback) state = await CheckFileAsync(tempFile, lastWriteTime);
                keptFile = await KeepFileAsync(tempFile, state, given: null);
            }

            return new HelperExecutionResult
            {
                Success = false,
                ErrorMessage = ErrorText.Of(ex),
                UnreadFile = keptFile
            };
        }
        finally
        {
            // Delete the file of the run, unless it is kept. The delete does nothing for a missing file and ignores a
            // failure. The cleanup of the caller looks for the file afterward and deletes it again when the window
            // closes, also when the window closes during the delete (issue #377). The try block is for a fault of the
            // service itself: no cleanup error may leave this method.
            try
            {
                if (keptFile == null && tempFile != null)
                {
                    // Nothing is left to apply or keep, so the caller need not count the edit as pending during
                    // the delete, which can wait for a network share. A callback that throws (a Send of
                    // OnCallerContext at shutdown, as for processExited) must not stop the delete.
                    try
                    {
                        if (!returnsData) nothingToApply?.Invoke();
                    }
                    catch
                    {
                        // The file holds nothing to keep: it goes in every case.
                    }

                    // The cleanup deletes a file again when the window closes, so it gets only a file that holds
                    // nothing to keep. A file whose data the caller still has to apply (returnsData) is deleted one
                    // time here, as before issue #377: when that delete fails and the caller then can neither apply
                    // the data nor write its copy, the file is the only copy of the edit, and it must stay. The
                    // result names the file (RunFile): the caller gives it to the cleanup when the data is safe.
                    await (returnsData || fileCleanup == null
                        ? FileSystem.DeleteFileAsync(tempFile)
                        : fileCleanup.DeleteAsync(FileSystem, tempFile));
                }
            }
            catch
            {
                // Ignore cleanup errors
            }
        }
    }

    /// <summary>
    /// The write time of the file of the run, or null when it cannot be read. Every failure gives null, as in
    /// <see cref="CheckFileAsync"/>: the time is then not known, and the result names no file to delete again.
    /// </summary>
    private async Task<DateTime?> TryReadWriteTimeAsync(string file)
    {
        try
        {
            return await WriteTimeReader(file);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>What the file of a helper that ended can hold; see <see cref="CheckFileAsync"/>.</summary>
    internal enum HelperFileState
    {
        /// <summary>The helper is read-only, or the write time did not change and the helper does not ignore it.</summary>
        NoChanges,

        /// <summary>The write time did not change and the helper ignores it, or the time could not be read.</summary>
        MaybeChanged,

        /// <summary>The write time changed: the file holds changes.</summary>
        Changed,

        /// <summary>The file is gone: there is nothing to keep.</summary>
        Gone
    }

    /// <summary>
    /// The one rule for what the file of a helper that ended can hold (issue #179). The read after a normal exit, the
    /// exit with an error code and a processExited callback that throws all use it: a file that is
    /// <see cref="HelperFileState.Changed"/> or <see cref="HelperFileState.MaybeChanged"/> holds changes that nothing
    /// may delete before they are read, applied or kept.
    /// </summary>
    /// <param name="file">The file of the helper.</param>
    /// <param name="writtenTime">The write time of the file when it was written for the helper.</param>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 188 (a read-only helper gives no
    /// data) and 239-250 (copyFrom: the file is read when the helper ignores the write time or the time changed).
    /// Planned difference from legacy: a write time that cannot be read counts as one that can hold changes, so the
    /// file is read or kept. Legacy lets the exception end the edit and deletes the file.
    /// </remarks>
    internal async Task<HelperFileState> CheckFileAsync(string file, DateTime writtenTime)
    {
        if (IsReadOnly) return HelperFileState.NoChanges;
        if (!await FileSystem.FileExistsAsync(file)) return HelperFileState.Gone;
        try
        {
            if (await WriteTimeReader(file) != writtenTime) return HelperFileState.Changed;
        }
        catch (Exception)
        {
            // Every failure, not only IOException and UnauthorizedAccessException (issue #179): an exception that
            // left this method would make the caller delete a file that can hold the change of the helper, or leave
            // ExecuteAsync from its catch block with no result. The time is then not known, so the file can hold
            // changes. No cancellation token exists here, so no OperationCanceledException is expected to pass.
            return HelperFileState.MaybeChanged;
        }

        return IgnoreWriteTimestamp ? HelperFileState.MaybeChanged : HelperFileState.NoChanges;
    }

    /// <summary>
    /// The file to keep when its changes were not read: after an exit with an error code, after a read that failed,
    /// and after a processExited callback that threw. Each of these places builds the kept file here, so that they
    /// cannot differ. Null if there is nothing to keep: the file is <see cref="HelperFileState.NoChanges"/>, gone
    /// (also when it went away after <see cref="CheckFileAsync"/> or during the comparison), or known to hold the data
    /// that the helper received.
    /// </summary>
    /// <param name="file">The file of the helper.</param>
    /// <param name="state">What <see cref="CheckFileAsync"/> said about the file.</param>
    /// <param name="given">
    /// The data that was written for the helper, to compare a <see cref="HelperFileState.MaybeChanged"/> file with;
    /// null for no comparison. Only the exit with an error code compares (issue #179). That exit reads nothing
    /// else, and a helper that ignores the write time would otherwise leave a full copy of the resource in the
    /// folder of kept edits at each error exit, also when it changed nothing. The normal exit reads the file anyway,
    /// and the view model compares the data (IsUnchanged).
    /// </param>
    /// <returns>
    /// The kept file. <see cref="HelperUnreadFile.Changed"/> is true when the write time changed or the content is
    /// known to differ, and false when the file can hold changes but its content was not compared or could not be
    /// read.
    /// </returns>
    private async Task<HelperUnreadFile?> KeepFileAsync(string file, HelperFileState state,
        ReadOnlyMemory<byte>? given)
    {
        if (state is not (HelperFileState.Changed or HelperFileState.MaybeChanged) || !await FileSystem.FileExistsAsync(file)) return null;
        if (state == HelperFileState.Changed || given is not { } data) return new HelperUnreadFile(file, state == HelperFileState.Changed);

        try
        {
            // The length first, so that a file of another size is not read.
            if (await FileSystem.GetFileLengthAsync(file) != data.Length) return new HelperUnreadFile(file, true);
            var content = await ContentReader(file);
            return content.AsSpan().SequenceEqual(data.Span) ? null : new HelperUnreadFile(file, true);
        }
        catch (Exception)
        {
            // The content is not known: the file can hold changes. Every failure counts, as in CheckFileAsync: this
            // method also runs in the catch block of ExecuteWithFileAsync, where an exception would leave ExecuteAsync
            // with no result and the file would be deleted. No cancellation token exists here. A file that went away
            // during the comparison is not kept: the result would name a file that does not exist.
            return await FileSystem.FileExistsAsync(file) ? new HelperUnreadFile(file, false) : null;
        }
    }

    /// <summary>
    /// The file system for every call on the file of the run. The file is in the folder of kept edits below the
    /// Documents folder, which can be a network share, so each call runs off the calling thread (GitHub issue 374,
    /// see the remarks of <see cref="IFileSystemService"/>). The real service by default. Tests can replace it. The
    /// view model does not give its own service here: its tests run helpers on real files with a mock file system.
    /// The delete of the file through the cleanup of the caller (the fileCleanup parameter of
    /// <see cref="ExecuteAsync"/>) uses this service too, also when the window closes.
    /// </summary>
    internal IFileSystemService FileSystem { get; set; } = FileSystemService.Instance;

    private Func<string, Task<byte[]>>? _contentReader;
    private Func<string, Task<DateTime>>? _writeTimeReader;

    /// <summary>
    /// Reads the content of the helper file for the comparison after an error exit (replaceable for tests). By
    /// default <see cref="FileSystem"/> reads it.
    /// </summary>
    internal Func<string, Task<byte[]>> ContentReader
    {
        get => _contentReader ?? (path => FileSystem.ReadAllBytesAsync(path));
        set => _contentReader = value;
    }

    /// <summary>
    /// Reads the write time of the helper file after the helper ended (replaceable for tests). By default
    /// <see cref="FileSystem"/> reads it. The read of the write time right after the write of the file does not use
    /// it.
    /// </summary>
    internal Func<string, Task<DateTime>> WriteTimeReader
    {
        get => _writeTimeReader ?? FileSystem.GetLastWriteTimeUtcAsync;
        set => _writeTimeReader = value;
    }

    private async Task<HelperExecutionResult> ExecuteWithClipboardAsync(
        ReadOnlyMemory<byte> resourceData,
        IReadOnlyDictionary<string, string>? properties,
        IClipboardService? clipboard,
        Action<string?>? processStarted,
        Action? processExited)
    {
        if (clipboard == null)
        {
            return new HelperExecutionResult
            {
                Success = false,
                ErrorMessage = "The clipboard is not available to pass the resource to the helper"
            };
        }

        try
        {
            await clipboard.SetHelperDataAsync(resourceData.ToArray());

            var (cmd, args) = ExpandArgumentList(null, properties);

            // The caller records the helper as open (issue #324). A callback that throws stops the run here, before
            // the start, and the catch block reports it.
            processStarted?.Invoke(null);
            var exitCode = await ExecuteProcessAsync(cmd, args);
            processExited?.Invoke();
            if (exitCode != 0)
            {
                return new HelperExecutionResult
                {
                    Success = false,
                    ErrorMessage = ExitCodeMessage(exitCode)
                };
            }

            if (IsReadOnly) return new HelperExecutionResult { Success = true };

            var result = await clipboard.GetHelperDataAsync();
            return new HelperExecutionResult { Success = true, ModifiedData = result };
        }
        catch (Exception ex)
        {
            return new HelperExecutionResult
            {
                Success = false,
                ErrorMessage = ErrorText.Of(ex)
            };
        }
    }

    /// <summary>
    /// The error message for a helper that exited with a code that is not zero: "Helper process exited with code N".
    /// A negative code (on Windows a crash code such as -1073741819) also gets its hex form, such as 0xC0000005,
    /// which is the form that Windows documents and that a search finds.
    /// </summary>
    /// <param name="exitCode">The exit code of the helper.</param>
    /// <remarks>
    /// Planned difference from legacy: legacy Execute returns only whether the code is 0
    /// (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs line 278) and says nothing about it. The code
    /// tells the user or the author of the helper why it failed, and the edit of an error exit is now kept, so the
    /// user needs to know what happened.
    /// </remarks>
    internal static string ExitCodeMessage(int exitCode) => exitCode < 0
        ? string.Create(CultureInfo.InvariantCulture, $"Helper process exited with code {exitCode} (0x{exitCode:X8})")
        : string.Create(CultureInfo.InvariantCulture, $"Helper process exited with code {exitCode}");

    /// <summary>
    /// Executes a process and waits for it to exit.
    /// </summary>
    /// <returns>The exit code of the process; 0 means that it finished.</returns>
    /// <remarks>
    /// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 259-278
    /// </remarks>
    private static async Task<int> ExecuteProcessAsync(string command, IReadOnlyList<string> arguments)
    {
        using var process = new Process();
        process.StartInfo.FileName = command;
        foreach (var argument in arguments)
            process.StartInfo.ArgumentList.Add(argument);
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.CreateNoWindow = false;

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[TS4Tools] Failed to start helper: {ErrorText.Of(ex)}");
            throw new InvalidOperationException($"Failed to start '{command}': {ErrorText.Of(ex)}", ex);
        }

        await process.WaitForExitAsync();

        return process.ExitCode;
    }
}

/// <summary>The binary clipboard format used to exchange a resource with helpers.</summary>
public static class HelperClipboardFormat
{
    /// <summary>Name of the application specific clipboard format.</summary>
    public const string Name = "application/x-ts4tools-resource";
}

/// <summary>
/// Builds the <c>{field}</c> values a helper's arguments can use from a resource wrapper.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 254-256: every content field of the
/// resource is available as <c>{fieldname}</c> (lower case) with the field's text value.
/// </remarks>
public static class HelperProperties
{
    private const int MaxValueLength = 4096;

    /// <summary>Gets the simple (text, number, flag, enum) public properties of a resource by lower case name.</summary>
    public static IReadOnlyDictionary<string, string> From(object? resource)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (resource == null) return result;

        foreach (var property in resource.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length != 0) continue;
            if (!IsSimple(property.PropertyType)) continue;

            object? value;
            try
            {
                value = property.GetValue(resource);
            }
            catch (TargetInvocationException)
            {
                continue;
            }

            var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            result[property.Name.ToLowerInvariant()] = text.Length > MaxValueLength ? text[..MaxValueLength] : text;
        }

        return result;
    }

    private static bool IsSimple(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal);
    }
}
