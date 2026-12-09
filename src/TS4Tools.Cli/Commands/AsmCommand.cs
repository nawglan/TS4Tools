// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and shows a state machine as text
// (legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4, "0x02D5DF13 JAZZ tuning").
// The model, the rules and the edits are in TS4Tools.Wrappers (AsmDocument, AsmValidator, AsmTuningReference).

using TS4Tools.Package;
using TS4Tools.Privacy;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools asm &lt;action&gt; ...</c>: list, check and edit animation state machines.</summary>
internal static class AsmCommand
{
    public static readonly CommandSpec Spec = new(
        "asm",
        "ts4tools asm <action> <path>... [options]",
        "List, check and edit animation state machines (type 0x02D5DF13).",
        """
        Actions that read (a <path> is a package, an unpack folder or one state machine file):
          asm list  <path>...   One line per state machine: key, form, name and counts.
          asm check <path>...   Report references that do not resolve. Exit 1 when there is an error.

        Actions that edit (the <path> is an unpack folder or one state machine file, changed in place):
          asm rename-state <path> <old> <new>   Rename a state, in its connections too.
          asm rename-actor <path> <old> <new>   Rename an actor, in targets, parameters and selectors too.
          asm replace-clip <path> <old> <new>   Play another clip in each controller that plays <old>.
          asm connect      <path> <from> <to>   Add a connection ('entry' and 'exit' are built-in states).
          asm disconnect   <path> <from> <to>   Remove a connection.
          asm clone-state  <path> <state> <new> Copy a state with its content and its connections.
          asm add-state    <path> <new> --actor <actor> --clip <clip>
                                                Add a state that plays one clip on one actor.

        clone-state gives the copy new unique_id values. Change the copy with --swap-clip and --set, or
        later with replace-clip --state <new>. add-state copies the attributes of the last state and
        of the first controller of the file, and adds no connection unless --from or --to is given.

        To edit a package: 'ts4tools unpack', then the edit on the unpack folder, then 'ts4tools pack'.
        In an unpack folder, rename-state and rename-actor also change the tuning files that name the
        state machine (begin_states, end_states, actor_name, target_name, ...).
        An edit that adds an error to a state machine is not written, unless --force is given.

        Both forms are read: XML, and the binary DATA form (packed XML) of later packs and delta
        builds. An edit of a binary state machine writes it in the XML form, which the game reads too.
        For a binary state machine, a line number is a line of the XML that 'asm to-xml' writes.
        In an XML file, text that is not changed keeps its bytes: line ends, quotes, '<X/>' or '<X />'.

          asm to-xml <path>... --output <folder>
                                Write each state machine as XML into <folder>, named by its key.

        Rules of 'check' (E error, W warning, N note):
          ASM001 E  not readable as a state machine
          ASM002 E  the ASM element has no name
          ASM010 E  a Connection names a state that does not exist
          ASM011 E  a state is declared twice or has two bodies
          ASM012 W  a state has a declaration and no body, or a body and no declaration
          ASM013 W  a state cannot be reached from 'entry'
          ASM014 W  'exit' cannot be reached from 'entry'
          ASM020 E  two actors have the same name
          ASM021 E  a target, MapNamespace or PostureManifest names an actor that does not exist
          ASM030 E  two parameters have the same name
          ASM031 E  a ParameterSelector uses a parameter that is not declared
          ASM032 W  a Choice value is not a label of its parameter
          ASM033 E  a PostureSelector parameter is not declared and is not '<actor>:posture'
          ASM034 W  the prefix of a parameter name is not an actor
          ASM040 E  a controller expression cannot be read
          ASM041 W  a clip was not found (only with --clips)
          ASM050 N  two or more elements have the same unique_id
          ASM060 N  the instance ID is not the FNV-64 hash of the name (the top bit is not compared)
          ASM071 E  tuning names a state that the state machine does not have
          ASM072 E  tuning names an actor that the state machine does not have

        Options:
          --clips <path>[,..]  Packages or folders (searched for *.package, for example the game
                               folder) whose clips exist. With it, 'check' reports each clip that is
                               in none of them and not in the checked paths, and 'replace-clip'
                               refuses a new clip that is not found.
          --asm <name|key>     Edit only this state machine: its name, its instance ID in hex, or its
                               file name. Required when an edit other than replace-clip finds more
                               than one state machine.
          --output <folder>    to-xml: the folder for the XML files. It is created when missing.
          --json               'list' and 'check': write JSON.
          --dry-run            Edit actions: report the changes and write nothing.
          --force              Edit actions: write also when the edit adds an error.
          --no-tuning          rename-state and rename-actor: do not change tuning files.
          --state <state>      replace-clip: change only the controllers of this state.
          --no-connections     clone-state: do not copy the connections of the source state.
          --swap-clip <old>=<new>[,..]
                               clone-state: play other clips in the copy.
          --set <attribute>=<value>[,..]
                               clone-state: set attributes of the copy's State elements.
          --actor <actor>      add-state: the actor that the clip plays on.
          --clip <clip>        add-state: the clip.
          --from <state>[,..]  add-state: add a connection from each of these states to the new one.
          --to <state>[,..]    add-state: add a connection from the new state to each of these.
        """,
        2, int.MaxValue, ["--json", "--dry-run", "--force", "--no-tuning", "--no-connections"],
        ["--clips", "--asm", "--state", "--swap-clip", "--set", "--actor", "--clip", "--from", "--to", "--output"]);

    private static readonly string[] EditOnlyOptions =
        ["--dry-run", "--force", "--no-tuning", "--asm", "--state", "--no-connections", "--swap-clip", "--set", "--actor", "--clip", "--from", "--to", "--output"];

    /// <summary>The options that each edit action takes besides --asm, --dry-run and --force.</summary>
    private static readonly Dictionary<string, string[]> ActionOptions = new(StringComparer.Ordinal)
    {
        ["rename-state"] = ["--no-tuning"],
        ["rename-actor"] = ["--no-tuning"],
        ["replace-clip"] = ["--clips", "--state"],
        ["connect"] = [],
        ["disconnect"] = [],
        ["clone-state"] = ["--clips", "--no-connections", "--swap-clip", "--set"],
        ["add-state"] = ["--clips", "--actor", "--clip", "--from", "--to"],
    };

    private const int MaxTuningSize = 4 * 1024 * 1024;

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        string action = args.Positionals[0];
        var rest = args.Positionals.Skip(1).ToList();
        switch (action)
        {
            case "list":
            case "check":
                RejectOptions(args, action, EditOnlyOptions);
                if (action == "list" && args.Get("--clips") is not null)
                    throw new UsageException("option --clips is not used by 'asm list'");
                var workspace = await Workspace.LoadAsync(rest, withTuning: action == "check", context).ConfigureAwait(false);
                return action == "list"
                    ? List(workspace, args.Has("--json"), context)
                    : await CheckAsync(workspace, args, context).ConfigureAwait(false);
            case "to-xml":
            {
                string output = args.Get("--output") ?? throw new UsageException("'asm to-xml' needs --output <folder>");
                RejectOptions(args, action, [.. EditOnlyOptions.Where(o => o != "--output" && o != "--force"), "--json", "--clips"]);
                var source = await Workspace.LoadAsync(rest, withTuning: false, context).ConfigureAwait(false);
                return await ToXmlAsync(source, output, args.Has("--force"), context).ConfigureAwait(false);
            }
            case "rename-state":
            case "rename-actor":
            case "replace-clip":
            case "connect":
            case "disconnect":
            case "clone-state":
            case "add-state":
                if (action == "add-state")
                {
                    if (rest.Count != 2)
                        throw new UsageException("'asm add-state' needs <path> and the new name; usage: ts4tools asm add-state <path> <new> --actor <actor> --clip <clip>");
                    if (args.Get("--actor") is null || args.Get("--clip") is null)
                        throw new UsageException("'asm add-state' needs --actor <actor> and --clip <clip>");
                    rest.Add(string.Empty);
                }
                else if (rest.Count != 3)
                {
                    throw new UsageException($"'asm {action}' needs <path> and two names; usage: ts4tools asm {action} <path> <a> <b>");
                }
                string[] allowed = ["--asm", "--dry-run", "--force", .. ActionOptions[action]];
                RejectOptions(args, action, [.. Spec.Flags.Concat(Spec.ValueOptions).Except(allowed)]);
                return await EditAsync(action, rest[0], rest[1], rest[2], args, context).ConfigureAwait(false);
            default:
                throw new UsageException(
                    $"unknown action '{action}' for 'asm' (list, check, to-xml, rename-state, rename-actor, replace-clip, connect, disconnect, clone-state, add-state)");
        }
    }

    private static void RejectOptions(ParsedArgs args, string action, params string[] options)
    {
        foreach (var option in options)
        {
            if (args.Has(option) || args.Get(option) is not null)
                throw new UsageException($"option {option} is not used by 'asm {action}'");
        }
    }

    // ---- what the paths hold ----

    private sealed class Machine
    {
        public required string Source { get; init; }
        public ResourceKey? Key { get; init; }
        public string? FilePath { get; init; }
        public AsmForm Form { get; init; }
        public AsmDocument? Document { get; init; }
        public string? Error { get; init; }
    }

    private sealed class Tuning
    {
        public required string Source { get; init; }
        public string? FilePath { get; init; }
        public required StyledXml Xml { get; init; }
        public required IReadOnlyList<AsmTuningReference> References { get; init; }
    }

    private sealed class Workspace
    {
        public List<Machine> Machines { get; } = [];
        public List<Tuning> TuningFiles { get; } = [];
        public HashSet<ulong> Clips { get; } = [];

        /// <summary>The number of state machine resources without data (the deletion records of a delta build).</summary>
        public int Empty { get; private set; }

        public static async Task<Workspace> LoadAsync(IReadOnlyList<string> paths, bool withTuning, CliContext context)
        {
            var workspace = new Workspace();
            foreach (var path in paths)
            {
                if (Directory.Exists(path))
                    await workspace.AddFolderAsync(path, withTuning, context).ConfigureAwait(false);
                else if (!File.Exists(path))
                    throw new CliException($"path not found: {path}");
                else if (await IsPackageAsync(path, context.CancellationToken).ConfigureAwait(false))
                    await workspace.AddPackageAsync(path, withTuning, context).ConfigureAwait(false);
                else
                    await workspace.AddFileAsync(path, path, alwaysMachine: true, withTuning, context).ConfigureAwait(false);
            }
            return workspace;
        }

        private async Task AddPackageAsync(string path, bool withTuning, CliContext context)
        {
            var ct = context.CancellationToken;
            await using var package = await PackageFiles.OpenReadAsync(path, ct).ConfigureAwait(false);
            foreach (var entry in package.Resources)
            {
                ct.ThrowIfCancellationRequested();
                var key = entry.Key;
                if (key.ResourceType == AsmDocument.ClipTypeId)
                {
                    Clips.Add(key.Instance);
                    continue;
                }
                bool isMachine = key.ResourceType == AsmDocument.TypeId;
                if (!isMachine && (!withTuning || entry.MemorySize > MaxTuningSize))
                    continue;
                var data = await package.GetResourceDataAsync(entry, ct).ConfigureAwait(false);
                string source = path + ":" + KeyFormat.Compact(key);
                if (isMachine && data.Length == 0)
                    Empty++;   // A delta build removes a resource with an entry that has no data.
                else if (isMachine)
                    Machines.Add(ReadMachine(source, key, null, data, context.Redactor));
                else if (ReadTuning(source, null, data) is { } tuning)
                    TuningFiles.Add(tuning);
            }
        }

        private async Task AddFolderAsync(string path, bool withTuning, CliContext context)
        {
            string resources = Path.Combine(path, PackageManifest.ResourcesDirectory);
            string folder = Directory.Exists(resources) ? resources : path;
            foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                await AddFileAsync(file, file, alwaysMachine: false, withTuning, context).ConfigureAwait(false);
            }
        }

        private async Task AddFileAsync(string file, string source, bool alwaysMachine, bool withTuning, CliContext context)
        {
            var ct = context.CancellationToken;
            ResourceKey? key = KeyFormat.TryParseFileName(Path.GetFileName(file), out var parsed, out _) ? parsed : null;
            if (key?.ResourceType == AsmDocument.ClipTypeId)
            {
                Clips.Add(key.Value.Instance);
                return;
            }
            bool isMachine = alwaysMachine || key?.ResourceType == AsmDocument.TypeId;
            if (!isMachine)
            {
                // Without a key in the name, the content decides: XML with an ASM root, or tuning that names one.
                if (new FileInfo(file).Length > MaxTuningSize)
                    return;
                var head = new byte[512];
                int read;
                await using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true))
                    read = await fs.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct).ConfigureAwait(false);
                if (AsmDocument.DetectForm(head.AsSpan(0, read)) != AsmForm.Xml)
                    return;
                isMachine = key is null && head.AsSpan(0, read).IndexOf("<ASM"u8) >= 0;
                if (!isMachine && !withTuning)
                    return;
            }
            var data = await File.ReadAllBytesAsync(file, ct).ConfigureAwait(false);
            if (isMachine && data.Length == 0)
                Empty++;
            else if (isMachine)
                Machines.Add(ReadMachine(source, key, file, data, context.Redactor));
            else if (ReadTuning(source, file, data) is { } tuning)
                TuningFiles.Add(tuning);
        }

        private static Machine ReadMachine(string source, ResourceKey? key, string? file, ReadOnlyMemory<byte> data, PathRedactor redactor)
        {
            var form = AsmDocument.DetectForm(data.Span);
            if (form == AsmForm.Unknown)
                return new Machine { Source = source, Key = key, FilePath = file, Form = form, Error = "not XML and not the binary DATA form" };
            try
            {
                return new Machine { Source = source, Key = key, FilePath = file, Form = form, Document = AsmDocument.Parse(data) };
            }
            catch (ResourceFormatException ex)
            {
                return new Machine { Source = source, Key = key, FilePath = file, Form = form, Error = redactor.Redact(ex.Message) };
            }
        }

        private static Tuning? ReadTuning(string source, string? file, ReadOnlyMemory<byte> data)
        {
            if (AsmDocument.DetectForm(data.Span) != AsmForm.Xml || data.Span.IndexOf("asm_key"u8) < 0)
                return null;
            try
            {
                var xml = StyledXml.Parse(data);
                var references = AsmTuningReference.Find(xml.Root);
                return references.Count == 0 ? null : new Tuning { Source = source, FilePath = file, Xml = xml, References = references };
            }
            catch (ResourceFormatException)
            {
                // Not this command's subject: 'asm' reports state machines, and a damaged tuning file names none.
                return null;
            }
        }

        public async Task AddClipsAsync(string list, CliContext context)
        {
            var ct = context.CancellationToken;
            foreach (var path in list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                IEnumerable<string> packages;
                if (Directory.Exists(path))
                {
                    foreach (var file in Directory.EnumerateFiles(path))
                    {
                        if (KeyFormat.TryParseFileName(Path.GetFileName(file), out var key, out _) && key.ResourceType == AsmDocument.ClipTypeId)
                            Clips.Add(key.Instance);
                    }
                    string resources = Path.Combine(path, PackageManifest.ResourcesDirectory);
                    if (Directory.Exists(resources))
                    {
                        foreach (var file in Directory.EnumerateFiles(resources))
                        {
                            if (KeyFormat.TryParseFileName(Path.GetFileName(file), out var key, out _) && key.ResourceType == AsmDocument.ClipTypeId)
                                Clips.Add(key.Instance);
                        }
                    }
                    packages = Directory.EnumerateFiles(path, "*.package", SearchOption.AllDirectories);
                }
                else if (File.Exists(path))
                {
                    packages = [path];
                }
                else
                {
                    throw new CliException($"--clips path not found: {path}");
                }

                foreach (var file in packages)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        await using var package = await DbpfPackage.OpenAsync(file, readWrite: false, ct).ConfigureAwait(false);
                        foreach (var entry in package.Resources)
                        {
                            if (entry.Key.ResourceType == AsmDocument.ClipTypeId)
                                Clips.Add(entry.Key.Instance);
                        }
                    }
                    catch (PackageFormatException ex)
                    {
                        context.Warn($"{file}: not a valid package, skipped: {context.Redactor.Redact(ex.Message)}");
                    }
                }
            }
        }

        /// <summary>
        /// The game finds a clip by the FNV-64 hash of its lower-case name. Some clip resources have that hash with
        /// the top bit set (the same rule as for tuning instance IDs), so both forms count.
        /// </summary>
        public bool ClipExists(string name)
        {
            ulong hash = FnvHash.Fnv64Lower(name);
            return Clips.Contains(hash) || Clips.Contains(hash | 0x8000_0000_0000_0000UL);
        }
    }

    private static async Task<bool> IsPackageAsync(string path, CancellationToken ct)
    {
        var magic = new byte[4];
        await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        int read = await fs.ReadAtLeastAsync(magic, 4, throwOnEndOfStream: false, ct).ConfigureAwait(false);
        return read == 4 && magic.AsSpan().SequenceEqual("DBPF"u8);
    }

    // ---- list ----

    private static int List(Workspace workspace, bool asJson, CliContext context)
    {
        if (asJson)
        {
            using var json = new JsonOutput(context.Out);
            var w = json.Writer;
            w.WriteStartArray();
            foreach (var machine in workspace.Machines)
            {
                w.WriteStartObject();
                w.WriteString("source", machine.Source);
                if (machine.Key is { } key) w.WriteString("key", KeyFormat.Compact(key));
                w.WriteString("form", FormName(machine));
                if (machine.Error is not null) w.WriteString("error", machine.Error);
                if (machine.Document is { } d)
                {
                    w.WriteString("name", d.Name);
                    w.WriteStartArray("actors");
                    foreach (var actor in d.Actors) w.WriteStringValue(actor.Name);
                    w.WriteEndArray();
                    w.WriteStartArray("parameters");
                    foreach (var parameter in d.Parameters) w.WriteStringValue(parameter.Name);
                    w.WriteEndArray();
                    w.WriteStartArray("states");
                    foreach (var state in d.States) w.WriteStringValue(state.Name);
                    w.WriteEndArray();
                    w.WriteStartArray("connections");
                    foreach (var connection in d.Connections)
                    {
                        w.WriteStartObject();
                        w.WriteString("from", connection.From);
                        w.WriteString("to", connection.To);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteStartArray("clips");
                    foreach (var clip in d.ClipNames) w.WriteStringValue(clip);
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            return ExitCodes.Success;
        }

        foreach (var machine in workspace.Machines)
        {
            if (machine.Document is { } d)
            {
                context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{machine.Source} {FormName(machine)} {d.Name} actors={d.Actors.Count} parameters={d.Parameters.Count} states={d.States.Count} connections={d.Connections.Count} clips={d.ClipNames.Count}"));
            }
            else
            {
                context.Out.WriteLine($"{machine.Source} {FormName(machine)}{(machine.Error is null ? "" : " " + machine.Error)}");
            }
        }
        return ExitCodes.Success;
    }

    private static string FormName(Machine machine) => machine.Form switch
    {
        AsmForm.Xml when machine.Document is not null => "xml",
        AsmForm.BinaryData when machine.Document is not null => "binary",
        _ => "unreadable",
    };

    // ---- check ----

    private sealed record Finding(string Source, AsmIssue Issue);

    private static async Task<int> CheckAsync(Workspace workspace, ParsedArgs args, CliContext context)
    {
        bool withClips = args.Get("--clips") is not null;
        if (args.Get("--clips") is { } clipPaths)
            await workspace.AddClipsAsync(clipPaths, context).ConfigureAwait(false);

        var findings = new List<Finding>();
        int xml = 0, binary = 0, clipNames = 0, clipsHere = 0;
        var byInstance = new Dictionary<ulong, AsmDocument>();
        foreach (var machine in workspace.Machines)
        {
            if (machine.Document is not { } document)
            {
                findings.Add(new Finding(machine.Source, new AsmIssue("ASM001", AsmSeverity.Error, machine.Error ?? "not readable", 0, 0)));
                continue;
            }
            if (machine.Form == AsmForm.BinaryData) binary++;
            else xml++;
            if (machine.Key is { } key)
                byInstance.TryAdd(key.Instance, document);
            foreach (var clip in document.ClipNames)
            {
                clipNames++;
                if (workspace.ClipExists(clip)) clipsHere++;
            }
            var options = new AsmValidationOptions
            {
                Instance = machine.Key?.Instance,
                ClipExists = withClips ? workspace.ClipExists : null,
            };
            foreach (var issue in AsmValidator.Validate(document, options))
                findings.Add(new Finding(machine.Source, issue));
        }

        int references = 0, external = 0;
        foreach (var tuning in workspace.TuningFiles)
        {
            foreach (var reference in tuning.References)
            {
                if (reference.Key.ResourceType != AsmDocument.TypeId)
                    continue;
                references++;
                if (!byInstance.TryGetValue(reference.Key.Instance, out var target))
                {
                    external++;
                    continue;
                }
                foreach (var issue in reference.Validate(target))
                    findings.Add(new Finding(tuning.Source, issue));
            }
        }

        int errors = findings.Count(f => f.Issue.Severity == AsmSeverity.Error);
        int warnings = findings.Count(f => f.Issue.Severity == AsmSeverity.Warning);
        int notes = findings.Count(f => f.Issue.Severity == AsmSeverity.Note);

        if (args.Has("--json"))
        {
            using var json = new JsonOutput(context.Out);
            var w = json.Writer;
            w.WriteStartObject();
            w.WriteStartObject("summary");
            w.WriteNumber("stateMachines", workspace.Machines.Count);
            w.WriteNumber("xml", xml);
            w.WriteNumber("binary", binary);
            w.WriteNumber("emptySkipped", workspace.Empty);
            w.WriteNumber("tuningReferences", references);
            w.WriteNumber("tuningReferencesToOtherPackages", external);
            w.WriteNumber("clipNames", clipNames);
            w.WriteNumber("clipNamesFound", clipsHere);
            w.WriteBoolean("clipsChecked", withClips);
            w.WriteNumber("errors", errors);
            w.WriteNumber("warnings", warnings);
            w.WriteNumber("notes", notes);
            w.WriteEndObject();
            w.WriteStartArray("issues");
            foreach (var (source, issue) in findings)
            {
                // The text of an issue is made by the validator from names in the resource; it is not exception text.
                var (rule, severity, text, line, column) = issue;
                w.WriteStartObject();
                w.WriteString("source", source);
                w.WriteString("rule", rule);
                w.WriteString("severity", SeverityName(severity));
                w.WriteString("message", text);
                w.WriteNumber("line", line);
                w.WriteNumber("column", column);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        else
        {
            foreach (var (source, issue) in findings)
            {
                var (rule, severity, text, line, column) = issue;
                string at = line > 0 ? string.Create(CultureInfo.InvariantCulture, $"({line},{column})") : "";
                context.Out.WriteLine($"{source}{at}: {SeverityName(severity)} {rule}: {text}");
            }
            context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Checked {xml + binary} state machine(s) ({xml} XML, {binary} binary): {errors} error(s), {warnings} warning(s), {notes} note(s)"));
            if (workspace.Empty > 0)
                context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"Skipped {workspace.Empty} state machine resource(s) without data (deletion records)"));
            context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Tuning references: {references}, of which {external} name a state machine outside the checked paths (not checked)"));
            context.Out.WriteLine(withClips
                ? string.Create(CultureInfo.InvariantCulture, $"Clips: {clipNames} name(s), {clipsHere} found")
                : string.Create(CultureInfo.InvariantCulture,
                    $"Clips: {clipNames} name(s), {clipsHere} in the checked paths, the others not checked (give --clips <game folder>)"));
        }
        return errors > 0 ? ExitCodes.Failure : ExitCodes.Success;
    }

    private static string SeverityName(AsmSeverity severity) => severity switch
    {
        AsmSeverity.Error => "error",
        AsmSeverity.Warning => "warning",
        _ => "note",
    };

    // ---- to-xml ----

    private static async Task<int> ToXmlAsync(Workspace workspace, string output, bool force, CliContext context)
    {
        Directory.CreateDirectory(output);
        int written = 0, failed = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var machine in workspace.Machines)
        {
            if (machine.Document is not { } document)
            {
                failed++;
                context.Err.WriteLine($"error: {machine.Source}: {machine.Error ?? "not readable"}");
                continue;
            }
            string name = machine.Key is { } key
                ? KeyFormat.FileName(key, 0)
                : Path.GetFileName(machine.FilePath ?? machine.Source);
            if (!names.Add(name))
            {
                context.Warn($"{machine.Source}: a state machine with the name {name} was written already, skipped");
                continue;
            }
            string target = Path.Combine(output, name);
            if (File.Exists(target) && !force)
                throw new CliException($"{target} exists (give --force to overwrite it)");
            await WriteFileAsync(target, document.ToXmlBytes(), context.CancellationToken).ConfigureAwait(false);
            written++;
        }
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Wrote {written} state machine(s) as XML to {output}"));
        return failed > 0 ? ExitCodes.Failure : ExitCodes.Success;
    }

    // ---- edits ----

    private static async Task<int> EditAsync(string action, string path, string first, string second, ParsedArgs args, CliContext context)
    {
        var ct = context.CancellationToken;
        if (File.Exists(path) && await IsPackageAsync(path, ct).ConfigureAwait(false))
            throw new UsageException($"'asm {action}' does not edit a package; run 'ts4tools unpack', edit the folder, then 'ts4tools pack'");
        bool dryRun = args.Has("--dry-run");
        bool tuningToo = !args.Has("--no-tuning") && action is "rename-state" or "rename-actor";
        var workspace = await Workspace.LoadAsync([path], withTuning: tuningToo, context).ConfigureAwait(false);
        var swaps = ParsePairs(args.Get("--swap-clip"), "--swap-clip");
        var sets = ParsePairs(args.Get("--set"), "--set");
        if (args.Get("--clips") is { } clipPaths)
        {
            await workspace.AddClipsAsync(clipPaths, context).ConfigureAwait(false);
            IEnumerable<string> newClips = action switch
            {
                "replace-clip" => [second],
                "add-state" => [args.Get("--clip")!],
                _ => swaps.Select(p => p.Value),
            };
            foreach (var clip in newClips)
            {
                if (!workspace.ClipExists(clip) && !args.Has("--force"))
                    throw new CliException($"clip '{clip}' was not found in the --clips paths or in '{path}' (give --force to use it)");
            }
        }

        var machines = workspace.Machines.Where(m => m.Document is not null && m.FilePath is not null).ToList();
        if (args.Get("--asm") is { } filter)
        {
            machines = [.. machines.Where(m => Matches(m, filter))];
            if (machines.Count == 0)
                throw new CliException($"no state machine matches --asm '{filter}'");
        }
        if (machines.Count == 0)
            throw new CliException($"no state machine in '{path}'");
        if (action == "replace-clip" && args.Get("--state") is null)
        {
            machines = [.. machines.Where(m => m.Document!.ClipNames.Contains(first, StringComparer.OrdinalIgnoreCase))];
            if (machines.Count == 0)
                throw new CliException($"no state machine plays clip '{first}'");
        }
        else if (machines.Count > 1)
        {
            throw new UsageException($"'{path}' has {machines.Count} state machines; give --asm <name|key> to choose one");
        }

        string verb = dryRun ? "would change" : "changed";
        int written = 0;
        bool refused = false;
        foreach (var machine in machines)
        {
            var document = machine.Document!;
            var before = ErrorSet(document);
            string what;
            try
            {
                switch (action)
                {
                    case "rename-state":
                        what = string.Create(CultureInfo.InvariantCulture, $"state '{first}' -> '{second}' in {document.RenameState(first, second)} attribute(s)");
                        break;
                    case "rename-actor":
                        what = string.Create(CultureInfo.InvariantCulture, $"actor '{first}' -> '{second}' in {document.RenameActor(first, second)} attribute(s)");
                        break;
                    case "replace-clip":
                        what = string.Create(CultureInfo.InvariantCulture, $"clip '{first}' -> '{second}' in {document.ReplaceClip(first, second, args.Get("--state"))} controller(s)");
                        break;
                    case "clone-state":
                    {
                        int connections = document.CloneState(first, second, copyConnections: !args.Has("--no-connections"));
                        int controllers = 0, attributes = 0;
                        foreach (var (oldClip, newClip) in swaps)
                            controllers += document.ReplaceClip(oldClip, newClip, second);
                        foreach (var (attribute, value) in sets)
                            attributes += document.SetStateAttribute(second, attribute, value);
                        what = string.Create(CultureInfo.InvariantCulture,
                            $"cloned state '{first}' as '{second}' with {connections} connection(s), {controllers} clip(s) swapped, {attributes} attribute(s) set");
                        break;
                    }
                    case "add-state":
                    {
                        document.AddState(first, args.Get("--actor")!, args.Get("--clip")!);
                        int connections = 0;
                        foreach (var from in SplitList(args.Get("--from")))
                        {
                            document.AddConnection(from, first);
                            connections++;
                        }
                        foreach (var to in SplitList(args.Get("--to")))
                        {
                            document.AddConnection(first, to);
                            connections++;
                        }
                        what = string.Create(CultureInfo.InvariantCulture,
                            $"added state '{first}' (actor '{args.Get("--actor")}', clip '{args.Get("--clip")}') with {connections} connection(s)");
                        break;
                    }
                    case "connect":
                        document.AddConnection(first, second);
                        what = $"added connection '{first}' -> '{second}'";
                        break;
                    default:
                        what = string.Create(CultureInfo.InvariantCulture, $"removed {document.RemoveConnection(first, second)} connection(s) '{first}' -> '{second}'");
                        break;
                }
            }
            catch (AsmEditException ex)
            {
                throw new CliException($"{machine.Source}: {context.Redactor.Redact(ex.Message)}");
            }

            var added = ErrorSet(document);
            added.ExceptWith(before);
            if (added.Count > 0 && !args.Has("--force"))
            {
                refused = true;
                foreach (var error in added.Order(StringComparer.Ordinal))
                    context.Err.WriteLine($"error: {machine.Source}: the edit adds: {error}");
                context.Err.WriteLine($"error: {machine.Source}: not written (give --force to write it)");
                continue;
            }
            foreach (var error in added.Order(StringComparer.Ordinal))
                context.Warn($"{machine.Source}: the edit adds: {error}");

            // The tuning files that name this state machine follow a rename.
            var tuningChanges = new List<(Tuning File, int Count)>();
            if (tuningToo && machine.Key is { } key)
            {
                foreach (var tuning in workspace.TuningFiles.Where(t => t.FilePath is not null))
                {
                    int count = 0;
                    foreach (var reference in tuning.References.Where(r => r.Key.ResourceType == AsmDocument.TypeId && r.Key.Instance == key.Instance))
                    {
                        foreach (var element in action == "rename-state" ? reference.States : reference.Actors)
                            count += SetDirectText(element, first, second);
                    }
                    if (count > 0)
                        tuningChanges.Add((tuning, count));
                }
            }

            if (document.Xml.IsModified)
            {
                if (!dryRun)
                    await WriteFileAsync(machine.FilePath!, document.ToBytes(), ct).ConfigureAwait(false);
                written++;
                context.Out.WriteLine($"{machine.Source}: {verb}: {what}{(document.SourceForm == AsmForm.BinaryData ? " (binary form, written as XML)" : "")}");
            }
            else
            {
                context.Out.WriteLine($"{machine.Source}: no change: {what}");
            }
            foreach (var (tuning, count) in tuningChanges)
            {
                if (!dryRun)
                    await WriteFileAsync(tuning.FilePath!, tuning.Xml.ToBytes(), ct).ConfigureAwait(false);
                written++;
                context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{tuning.Source}: {verb}: {count} tuning value(s) '{first}' -> '{second}'"));
            }
        }
        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{(dryRun ? "Would write" : "Wrote")} {written} file(s)"));
        return refused ? ExitCodes.Failure : ExitCodes.Success;
    }

    private static string[] SplitList(string? list) =>
        list?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];

    /// <summary>Parses <c>a=b[,c=d]</c>.</summary>
    /// <exception cref="UsageException">A part has no '=' or an empty side.</exception>
    private static List<(string Key, string Value)> ParsePairs(string? list, string option)
    {
        var pairs = new List<(string, string)>();
        foreach (var part in SplitList(list))
        {
            int eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0 || eq == part.Length - 1)
                throw new UsageException($"option {option} needs <name>=<value>[,..]; '{part}' is not that");
            pairs.Add((part[..eq].Trim(), part[(eq + 1)..].Trim()));
        }
        return pairs;
    }

    private static bool Matches(Machine machine, string filter)
    {
        if (string.Equals(machine.Document!.Name, filter, StringComparison.OrdinalIgnoreCase))
            return true;
        if (machine.FilePath is { } file && string.Equals(Path.GetFileName(file), filter, StringComparison.OrdinalIgnoreCase))
            return true;
        if (machine.Key is not { } key)
            return false;
        if (KeyFormat.TryParseHex64(filter, out ulong instance) && instance == key.Instance)
            return true;
        return ResourceKey.TryParse(filter, out var parsed) && parsed == key;
    }

    private static HashSet<string> ErrorSet(AsmDocument document) =>
        AsmValidator.Validate(document)
            .Where(i => i.Severity == AsmSeverity.Error)
            .Select(i =>
            {
                var (rule, _, text, _, _) = i;
                return rule + ": " + text;
            })
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Changes the text of a tuning value and keeps the comment that can follow it
    /// (<c>&lt;T&gt;old&lt;!--note--&gt;&lt;/T&gt;</c>).
    /// </summary>
    private static int SetDirectText(XElement element, string oldValue, string newValue)
    {
        if (AsmTuningReference.DirectText(element) != oldValue)
            return 0;
        var texts = element.Nodes().OfType<XText>().ToList();
        texts[0].Value = texts[0].Value.Replace(oldValue, newValue, StringComparison.Ordinal);
        return 1;
    }

    private static async Task WriteFileAsync(string path, byte[] data, CancellationToken ct)
    {
        // A temporary file next to the target, then a rename: a failure leaves the target as it was.
        string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllBytesAsync(temp, data, ct).ConfigureAwait(false);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
