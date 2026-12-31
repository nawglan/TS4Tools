// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and has no Blender support. The nearest
// legacy code is the clip container that the Blender exchange carries:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs. Finding and running Blender is in
// TS4Tools.Blender (BlenderLocator, BlenderRunner, BlenderClipExchange). This is the only command that needs Blender.

using TS4Tools.Blender;
using TS4Tools.FileTable;
using TS4Tools.IO;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools blender &lt;action&gt; ...</c>: work with Blender (4.5 or later).</summary>
internal static class BlenderCommand
{
    private const int MaxTimeoutSeconds = 86400;

    private const ushort ZlibCompression = 0x5A42;

    public static readonly CommandSpec Spec = new(
        "blender",
        "ts4tools blender <action> [options]",
        "Find Blender and exchange animations with it (needs Blender 4.5 or later).",
        $$"""
        Actions:
          blender check
              Find Blender and print its version and path on stdout. Exit 1 when none is found.
          blender export [<package>] <clip> <out.blend> [--rig <name|key>] [--rigs <path>[,..]]
              Write a .blend with the rig and the animation of a clip, as Sims 4 Studio does: an
              armature 'rig', an action with the clip name, 30 frames per second, frame 0 is the
              first tick. <clip> is a resource key or a clip name. Without <package>, the clip is
              looked for in the game folder (see below). A clip whose tick is not 1/30 second is
              refused.
          blender export-rig <rig> <out.blend> [--rigs <path>[,..]]
              Write a .blend with a rig and no animation. <rig> is a resource key or a rig name
              (auRig, cuRig, ...).
          blender import <in.blend> <package> <clip> --output <new.package> [--base <path>[,..]]
                  [--name <clip name>] [--action <name>] [--armature <object>] [--keep-ik]
              Replace the bone movement of the clip <clip> (a resource key or a clip name) with the
              action of the armature in the .blend, and write <package> with the result to
              <new.package>. The clip keeps its events, slot assignments and other data. The
              clip is read from <package>, else from each --base path. Without --base, it is read
              from the game folder after <package>. The output holds the resources of <package>
              and the new clip, and nothing else of a --base path or the game. The clip header of
              the clip is updated and stored with it: for a clip of <package>, the header in
              <package>; for a clip of a folder, the header in <package> if it holds one, else
              the header of the ClipHeader.package files below that folder, else the one in the
              package of the clip. With no header, a warning.

        Game order. The packages of a folder (the game folder, or a folder of --base or --rigs) are
        read in the order of the game (Data/Client/Resource.cfg): ClipHeader.package, then
        *DeltaBuild*.package, then *FullBuild*.package, then the others. So a clip or a rig that
        has a newer copy in a delta build comes from the delta build, as in the game. A package
        file that is given is read as it is.

        The rig of a clip is --rig, else the rig of the actor of the clip name. The actor is in the
        text before the first '_': in a name like 'a2c_..' the letters before the '2' are the first
        actor and the letters after it the second actor. A name that ends in '_y' takes the second
        actor, any other name the first. 'a' and 't' are auRig, 'c' is cuRig; other letters need
        --rig. A note on stderr names the rig. The rig is looked for in <package>, then in each
        --rigs path. Without --rigs, the search goes on in the game folder. The game folder is the
        environment variable {{GameInstallLocator.EnvironmentVariable}}, else the Steam library,
        the EA app entry or the default folder. A note on stderr names the package of the clip and
        the game folder of the rig when they come from there.

        Import reads the armature --armature, or the only one in the file, and the action --action,
        or the action of the armature. An armature with no action of its own (moved only by
        constraints) needs --action: import assigns that action to the armature for the read, and
        the constraints apply on top. The keys of the action give the length of the clip: the
        first key is tick 0, the last key the last tick; a frame range set on the action does not
        change that (a warning says when keys lie outside it). The scene must run at 30 frames
        per second. A bone gets a channel if the clip had one for it, or if it moves away from its
        rest pose. IK channels are removed, as Sims 4 Studio does, unless --keep-ik. A note says
        when the tick count differs from the clip, and a warning counts the events of the clip
        that lie after the new end (they are kept). The one line on stdout of import is
        'Wrote <new.package>: <key>, <ticks> ticks, <n> bone channels'.

        A clip name stands for the instance that the game gives a clip of that name: the FNV-64
        hash of the lower-case name. If <package> holds another clip under the instance of --name,
        the output holds the new clip in its place, and a warning says so; a clip header of that
        other clip is taken out of the output when the new clip has no header. A folder or a
        package file that cannot be read gets a warning, and the search goes on with the others.
        A package that holds the clip or the rig but cannot give its data stops the run: a later
        package holds an older copy. So does data under the key of the rig that is no rig with
        bones. An empty entry is the record with which a delta build of the game removes a
        resource: the search of a folder stops at it with a note, and the clip, rig or clip header
        counts as not found there. In a package file that you give, an empty entry counts as no
        entry, and the search goes on. A file that you give and that also lies below a folder of
        the search is read again there, as a package of that folder. A --rigs or --base path that does
        not exist is an error. An armature in rest position is read in pose position, a solo NLA track
        is read with solo turned off, and a scene with time stretching is read without it, each with a
        warning. A pose that differs from the keys of the action (an NLA strip that Blender blends in,
        a driver, a muted curve) gets a warning, and so does a value that only an NLA strip moves. The
        result holds the pose as Blender shows it. Ctrl+C, Ctrl+\, SIGTERM or SIGHUP cancel the run
        and stop Blender, and a second one ends the tool at once.

        This is the only command that needs Blender. The tool looks for it in this order, and uses the
        first place that is given:
          1. --blender <path>
          2. the environment variable {{BlenderLocator.EnvironmentVariable}}
          3. 'blender' on PATH

        Blender runs in the background with --factory-startup and --disable-autoexec: the user's
        Blender settings and add-ons are not used, and no script that a .blend file holds runs (a
        warning says when the file has scripts or drivers that did not run). All messages, and the
        lines of Blender's output that the tool shows, go to stderr. The one line on stdout of export
        is 'Wrote <out.blend>: <n> bones, <m> bones with curves, <ticks> ticks'.

        Options:
          --blender <path>    The Blender executable.
          --rig <name|key>    export: the rig of the clip.
          --rigs <path>[,..]  Packages or folders (searched for *.package) that hold the rig.
          --output <path>     import: the new package (required; not <package>).
          --base <path>[,..]  import: packages or folders (searched for *.package) that hold the clip
                              when <package> does not, for example the game folder. With --base,
                              the game folder is not searched.
          --name <clip name>  import: store the clip with this name, under the instance of the name;
                              if <package> holds the old clip, the output holds it too.
          --action <name>     import: the action to read.
          --armature <object> import: the armature object to read.
          --keep-ik           import: keep the IK channels of the clip.
          --timeout <seconds> export, export-rig, import: the time limit of the Blender run that
                              builds or reads the .blend, 1 to {{MaxTimeoutSeconds}} (default {{BlenderRunner.DefaultTimeoutSeconds}}). The
                              version check at the start has a fixed limit of {{BlenderLocator.VersionTimeoutSeconds}} seconds.
          --force             Overwrite an existing output file.
        """,
        1, 4, ["--force", "--keep-ik"],
        ["--blender", "--rig", "--rigs", "--timeout", "--output", "--base", "--name", "--action", "--armature"]);

    private static readonly Dictionary<string, string[]> ActionOptions = new(StringComparer.Ordinal)
    {
        ["check"] = ["--blender"],
        ["export"] = ["--blender", "--rig", "--rigs", "--timeout", "--force"],
        ["export-rig"] = ["--blender", "--rigs", "--timeout", "--force"],
        ["import"] =
        [
            "--blender", "--output", "--base", "--name", "--action", "--armature", "--keep-ik", "--timeout", "--force",
        ],
    };

    public static Task<int> RunAsync(ParsedArgs args, CliContext context) =>
        RunAsync(args, context, GameInstallLocator.Find);

    /// <summary>For tests: <paramref name="findGame"/> replaces the search for the game install.</summary>
    internal static async Task<int> RunAsync(ParsedArgs args, CliContext context, Func<GameInstall?> findGame)
    {
        string action = args.Positionals[0];
        if (!ActionOptions.TryGetValue(action, out var allowed))
            throw new UsageException($"unknown action '{action}' for 'blender' (check, export, export-rig, import)");
        foreach (var option in Spec.Flags.Concat(Spec.ValueOptions))
        {
            if (!allowed.Contains(option) && (args.Has(option) || args.Get(option) is not null))
                throw new UsageException($"option {option} is not used by 'blender {action}'");
        }

        var sources = new Sources(findGame, context);
        return action switch
        {
            "check" => await CheckAsync(args, context).ConfigureAwait(false),
            "export" => await ExportAsync(args, context, sources).ConfigureAwait(false),
            "export-rig" => await ExportRigAsync(args, context, sources).ConfigureAwait(false),
            _ => await ImportAsync(args, context, sources).ConfigureAwait(false),
        };
    }

    private static async Task<int> CheckAsync(ParsedArgs args, CliContext context)
    {
        if (args.Positionals.Count != 1)
            throw new UsageException("'blender check' takes no arguments");
        try
        {
            var install = await BlenderLocator.FindAsync(args.Get("--blender"), context.CancellationToken)
                .ConfigureAwait(false);
            // The answer is the result of the command, as the "Wrote" line of export: stdout. Errors go to stderr.
            context.Out.WriteLine($"Blender {install.Version} at {install.Path}");
            return ExitCodes.Success;
        }
        catch (BlenderNotFoundException ex)
        {
            context.Err.WriteLine("error: " + context.Redactor.Redact(ex.Message));
            return ExitCodes.Failure;
        }
    }

    private static async Task<int> ExportAsync(ParsedArgs args, CliContext context, Sources sources)
    {
        var p = args.Positionals;
        if (p.Count is not (3 or 4))
            throw new UsageException("'blender export' needs [<package>] <clip> <out.blend>");
        string? package = p.Count == 4 ? p[1] : null;
        var clipKey = ParseKeyOrName(p[^2], ClipResource.TypeId, ClipInstanceOf, "clip");
        var (timeout, output) = CheckRigOutput(p[^1], args, context);

        var (clipPackage, clipFrom, clipData) = await FindClipAsync(package, clipKey, context, sources).ConfigureAwait(false);
        string compact = KeyFormat.Compact(clipKey);
        var clip = new ClipResource(clipKey, clipData);
        if (!clip.IsValid)
            throw new CliException($"clip {compact} in {clipFrom} does not parse; it is not a valid clip");
        // Blender plays the file at 30 frames per second, one frame for each tick, and import refuses another rate.
        // The library has the same rule (BlenderClipExchange.BuildAsync); the check is here too, before the rig search.
        if (clip.CodecData.HasStructuredData && !BlenderClipExchange.HasExchangeTicks(clip.CodecData.TickLength))
        {
            throw new CliException(string.Create(CultureInfo.InvariantCulture,
                $"clip {compact}: its tick is {clip.CodecData.TickLength} seconds; export needs a clip with ticks of 1/30 second"));
        }
        string clipName = clip.ClipName.Length > 0 ? clip.ClipName : clip.CodecData.ClipName;
        RigRef rig;
        if (args.Get("--rig") is { } rigText)
        {
            rig = ParseRig(rigText);
            context.Err.WriteLine($"note: rig {rig.Label} (--rig)");
        }
        else
        {
            var (rule, actor) = RigOfClip(clipName);
            rig = rule;
            context.Err.WriteLine($"note: rig {rig.Label} (the actor '{actor}' of the clip name)");
        }

        return await BuildWithRigAsync(rig, clipPackage, clipFrom, r => ClipAnimation.FromClip(clip, r), $"clip {compact}",
            output, timeout, args, context, sources).ConfigureAwait(false);
    }

    /// <summary>
    /// The part that <c>export</c> and <c>export-rig</c> share: finds the rig (in <paramref name="clipPackage"/> first,
    /// when there is one), makes sure that the output is none of the inputs, makes the animation from the rig with
    /// <paramref name="animate"/> and writes the .blend. <paramref name="what"/> names the source in a message ("clip
    /// ..", "rig ..").
    /// </summary>
    private static async Task<int> BuildWithRigAsync(RigRef rig, string? clipPackage, string? clipFrom,
        Func<RigResource, ClipAnimation> animate, string what, string output, TimeSpan timeout, ParsedArgs args,
        CliContext context, Sources sources)
    {
        var (rigFrom, rigData, rigPlace) = await FindRigAsync(rig, clipPackage is null ? [] : [clipPackage], args, context, sources)
            .ConfigureAwait(false);
        var inputs = RigsPackages(args, sources).Prepend(rigFrom);
        CheckNotAnInput(output, clipFrom is null ? inputs : inputs.Prepend(clipFrom));
        var rigResource = ReadRig(rig, rigFrom, rigData, rigPlace, context);
        ClipAnimation animation;
        try
        {
            animation = animate(rigResource);
        }
        // ClipAnimation throws InvalidDataException and NotSupportedException. The clip and the rig are read before
        // this point (the rig in ReadRig), so no reader runs here.
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException)
        {
            throw new CliException($"{what}: {context.Redactor.Redact(ex.Message)}");
        }
        if (animation.KeysAfterEnd > 0)
        {
            // Not all of these keys are lost: a channel whose keys all lie there keeps the value of its first key.
            context.Warn(string.Create(CultureInfo.InvariantCulture,
                $"{what}: {animation.KeysAfterEnd} keys lie at or after the end of the clip ({animation.TickCount} ticks); the .blend does not have them (a channel whose keys all lie there keeps the value of its first key)"));
        }
        return await BuildAsync(animation, output, timeout, args, context, what).ConfigureAwait(false);
    }

    /// <summary>
    /// The rig that the data gives. The RIG reader throws for data that starts as a rig and does not fit, and it
    /// keeps other data that is no rig as raw Granny data with no bone, so that an editor can open and save it.
    /// ClipAnimation refuses raw Granny data with a message that names no package, and it takes a rig with no bone,
    /// which gives a .blend with no bone. All three kinds are refused here with one message that names the package. No legacy equivalent: s4pe has no such export. MorphRigs.ReadRig has the same rule for the
    /// library.
    /// </summary>
    /// <exception cref="CliException">The data is no rig with bones.</exception>
    private static RigResource ReadRig(RigRef rig, string package, byte[] data, RigPlace place, CliContext context)
    {
        // The next step depends on the place of the data. The package of the clip is read before every --rigs path,
        // so --rigs cannot help there. With --rigs, the game folder is not searched.
        string next = place switch
        {
            RigPlace.ClipPackage => "the package of the clip is read first for the rig, before each --rigs path: repair or remove that entry, or export the clip from a package that does not hold the rig",
            RigPlace.RigsPath => "the search stops at the first package that holds the key: repair or replace the file, or give a package that holds a good copy before it with --rigs",
            _ => "the search stops at the first package that holds the key, because a later package of the game holds an older copy: repair the files of the game, or give a package that holds a good copy with --rigs (the game folder is then not searched)",
        };
        string detail = "";
        try
        {
            var resource = new RigResource(rig.Key, data);
            if (resource.Format == RigFormat.Clear && resource.Bones.Count > 0)
                return resource;
        }
        catch (ResourceFormatException ex)
        {
            detail = $": {context.Redactor.Redact(ex.Message)}";
        }
        throw new CliException(string.Create(CultureInfo.InvariantCulture,
            $"rig {rig.Label} ({KeyFormat.Compact(rig.Key)}): {package} holds {data.Length} bytes under that key that are no rig with bones{detail} ({next})"));
    }

    private static async Task<int> ExportRigAsync(ParsedArgs args, CliContext context, Sources sources)
    {
        var p = args.Positionals;
        if (p.Count != 3)
            throw new UsageException("'blender export-rig' needs <rig> <out.blend>");
        var rig = ParseRig(p[1]);
        var (timeout, output) = CheckRigOutput(p[2], args, context);

        return await BuildWithRigAsync(rig, null, null, ClipAnimation.FromRig, $"rig {rig.Label}", output, timeout, args,
            context, sources).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>blender import</c>: replaces the bone movement of a clip with the action of a .blend and writes a copy of
    /// <c>&lt;package&gt;</c> with the result. Every package is read and every check is made before Blender starts. The
    /// save is the one of <c>replace --output</c> (<see cref="PackageFiles.WriteEditedCopyAsync"/>).
    /// </summary>
    private static async Task<int> ImportAsync(ParsedArgs args, CliContext context, Sources sources)
    {
        var ct = context.CancellationToken;
        var p = args.Positionals;
        if (p.Count != 4)
            throw new UsageException("'blender import' needs <in.blend> <package> <clip> --output <new.package>");
        string blend = p[1];
        string package = p[2];
        var clipKey = ParseKeyOrName(p[3], ClipResource.TypeId, ClipInstanceOf, "clip");
        string output = args.Get("--output")
            ?? throw new UsageException("'blender import' needs --output <new.package>: it never changes <package>");
        string? name = args.Get("--name");
        if (name is not null && string.IsNullOrWhiteSpace(name))
            throw new UsageException("--name is empty");
        var timeout = ParseTimeout(args);
        var match = FileIdentity.Compare(output, package);
        if (match == FileMatch.Unknown)
            throw new UsageException("cannot tell whether --output is the same file as <package>; choose another output file");
        if (match == FileMatch.Same)
            throw new UsageException("--output is the same file as <package>; import never changes its input package");
        CheckListPaths(args, "--base");
        // Two temporary names, one on the other: the copy of <package> beside the output, and the file that the save
        // of that copy writes beside it.
        CheckOutput(output, args, context, temporaryNames: 2);
        if (!File.Exists(blend))
            throw new CliException($"file not found: {blend}");
        CheckNotAnInput(output, [blend]);

        string compact = KeyFormat.Compact(clipKey);
        var found = await FindBaseClipAsync(package, clipKey, args, context, sources).ConfigureAwait(false);
        var clip = new ClipResource(clipKey, found.Data);
        if (!clip.IsValid)
            throw new CliException($"clip {compact} in {found.Package} is not a valid clip");
        var headerKey = new ResourceKey(ClipHeaderResource.TypeId, clipKey.ResourceGroup, clipKey.Instance);
        var headerFound = await ReadHeaderAsync(headerKey, found.HeaderPackages, context, sources).ConfigureAwait(false);
        var header = headerFound?.Resource;
        if (header is null)
            context.Warn($"no clip header {KeyFormat.Compact(headerKey)} was found for the clip, so the output has none");
        // With --force the output would replace an input: the package of the clip or of its header (a game package
        // when the clip came from the game), or a package of a --base path.
        var inputs = ListPaths(args.Get("--base")).SelectMany(b => sources.Of(b, "--base")).Select(l => l.File)
            .Prepend(found.Package);
        if (headerFound is { } h)
            inputs = inputs.Append(h.Package);
        CheckNotAnInput(output, inputs);
        // The key of the new clip, and what a new name replaces in <package>. Both are known before Blender starts.
        var newKey = name is null ? clipKey : clipKey with { Instance = ClipInstanceOf(name) };
        var removed = name is null || newKey == clipKey
            ? []
            : await ReplacedByNameAsync(package, name, newKey, headerKey with { Instance = newKey.Instance },
                header is not null, context).ConfigureAwait(false);

        if (await FindBlenderAsync(args, context).ConfigureAwait(false) is not { } runner)
            return ExitCodes.Failure;
        BlendContent content;
        try
        {
            content = await BlenderClipExchange.ReadAsync(runner, blend, args.Get("--armature"), args.Get("--action"),
                timeout, ct).ConfigureAwait(false);
        }
        catch (BlenderScriptException ex)
        {
            ReportBlenderFailure(ex, context);
            return ExitCodes.Failure;
        }
        catch (InvalidDataException ex)
        {
            throw new CliException($"{blend}: {context.Redactor.Redact(ex.Message)}");
        }
        foreach (var warning in content.Warnings)
            context.Warn(warning);
        if (content.Action is null)
            throw new CliException($"the armature '{content.Armature}' has no action; use --action");

        ClipApplyResult result;
        try
        {
            result = content.Animation.ApplyTo(clip, new ClipApplyOptions { KeepIk = args.Has("--keep-ik") });
            if (header is not null)
                ClipAnimation.ApplyToHeader(header, clip);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            throw new CliException($"clip {compact}: {context.Redactor.Redact(ex.Message)}");
        }

        if (name is not null)
        {
            clip.ClipName = name;
            clip.CodecData.ClipName = name;
            if (header is not null)
            {
                header.ClipName = name;
                // A version 16 header can have no codec block, and so no second name.
                if (header.CodecData.HasStructuredData)
                    header.CodecData.ClipName = name;
            }
        }

        List<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources = [(newKey, clip.Data)];
        if (header is not null)
            resources.Add((headerKey with { Instance = newKey.Instance }, header.Data));
        await SaveCopyAsync(package, output, resources, removed, ct).ConfigureAwait(false);

        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {output}: {KeyFormat.Compact(newKey)}, {content.Animation.TickCount} ticks, {result.BoneChannelsWritten} bone channels"));
        if (result.IkChannelsRemoved > 0)
            context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"note: removed {result.IkChannelsRemoved} IK channels (use --keep-ik to keep them)"));
        if (result.BaseTickCount != content.Animation.TickCount)
        {
            string dropped = result.FramesDroppedAfterEnd > 0
                ? $"; {result.FramesDroppedAfterEnd} frames after the new end were removed from the channels that import keeps"
                : "";
            context.Err.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"note: the clip now has {content.Animation.TickCount} ticks; the base clip had {result.BaseTickCount}{dropped}"));
        }
        if (result.EventsAfterEnd > 0)
            context.Warn(string.Create(CultureInfo.InvariantCulture,
                $"{result.EventsAfterEnd} events of the clip lie after its new end; they are kept"));
        if (result.ChannelsKeptWithoutBone > 0)
        {
            // Root motion is not exchanged: clip headers copy two channels of a target that is no bone of auRig.
            context.Warn(string.Create(CultureInfo.InvariantCulture,
                $"kept {result.ChannelsKeptWithoutBone} channels whose target is no bone of the armature (for example the root motion channels of a walk clip); they keep the movement of the base clip"));
        }
        return ExitCodes.Success;
    }

    /// <summary>
    /// What a new name takes the place of in <paramref name="package"/>, when the name gives another key than the clip
    /// has. If the package holds a clip under <paramref name="newKey"/>, the output holds the new clip in its place: a
    /// warning says so. If it holds a clip header under <paramref name="newHeaderKey"/> and the new clip brings no
    /// header (<paramref name="hasHeader"/> is false), that header would stay under the key of the new clip with the
    /// values of the clip that is replaced: its key is returned, to be taken out of the output, with a warning. Only
    /// the index of the package is read.
    /// </summary>
    private static async Task<List<ResourceKey>> ReplacedByNameAsync(string package, string name, ResourceKey newKey,
        ResourceKey newHeaderKey, bool hasHeader, CliContext context)
    {
        List<ResourceKey> removed = [];
        await using var opened = await PackageFiles.OpenReadAsync(package, context.CancellationToken).ConfigureAwait(false);
        if (opened.Find(newKey) is not null)
            context.Warn($"{package} holds a clip {KeyFormat.Compact(newKey)} already, the instance of the name '{name}'; the output holds the new clip in its place");
        if (!hasHeader && opened.Find(newHeaderKey) is not null)
        {
            removed.Add(newHeaderKey);
            context.Warn($"{package} holds a clip header {KeyFormat.Compact(newHeaderKey)} for the name '{name}', and the new clip has none; the output does not hold that header");
        }
        return removed;
    }

    /// <summary>
    /// Writes <paramref name="output"/> as a copy of <paramref name="source"/> in which each resource replaces the entry
    /// with its key, or is added with ZLIB compression (<see cref="PackageFiles.WriteEditedCopyAsync"/>), and the
    /// entries with the keys of <paramref name="removed"/> are taken out.
    /// </summary>
    private static Task SaveCopyAsync(string source, string output,
        IReadOnlyList<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources, IReadOnlyList<ResourceKey> removed,
        CancellationToken ct) =>
        PackageFiles.WriteEditedCopyAsync(source, output, async (temp, token) =>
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
                    package.ReplaceResource(entry, data);
                else
                    package.SetCompression(package.AddResource(key, data)!, ZlibCompression);
            }
            await package.SaveAsync(token).ConfigureAwait(false);
        }, ct);

    /// <summary>Where the base clip of an import was found, and the packages that can hold its clip header, in the
    /// order to look at them.</summary>
    private sealed record BaseClip(string Package, byte[] Data, IEnumerable<Listed> HeaderPackages);

    /// <summary>
    /// The base clip of an import: from <paramref name="package"/>, else from each <c>--base</c> path in order, else,
    /// without <c>--base</c>, from the game install (with a note line).
    /// </summary>
    private static async Task<BaseClip> FindBaseClipAsync(string package, ResourceKey key, ParsedArgs args,
        CliContext context, Sources sources)
    {
        if (await ReadFromPackageAsync(package, key, context.CancellationToken).ConfigureAwait(false) is { } data)
            return new BaseClip(package, data, [Listed.Given(package)]);

        string where = $"clip {KeyFormat.Compact(key)}";
        List<string> searched = [package];
        if (args.Get("--base") is { } list)
        {
            foreach (var path in ListPaths(list))
            {
                searched.Add(path);
                if (await FindInPackagesAsync(sources.Of(path, "--base"), key, context, sources)
                        .ConfigureAwait(false) is { } found)
                {
                    return new BaseClip(found.Package, found.Data,
                        HeaderPackages(package, found.Package, Directory.Exists(path) ? [path] : [], sources));
                }
            }
            throw new CliException($"{where} not found in {string.Join(", ", searched)}");
        }

        string advice = $"give --base <path> or set {GameInstallLocator.EnvironmentVariable}";
        var install = sources.Game
            ?? throw new CliException($"{where} not found in {package}, and {NoGameFolderHere()}; {advice}");
        var fromGame = await FindInPackagesAsync(sources.OfGame(install), key, context, sources).ConfigureAwait(false)
            ?? throw new CliException($"{where} not found in {package} or in the game folder {install.Path} ({install.Source}); {advice}");
        context.Err.WriteLine($"note: {where} from {fromGame.Package} in the game folder {install.Path} ({install.Source})");
        return new BaseClip(fromGame.Package, fromGame.Data,
            HeaderPackages(package, fromGame.Package, install.Roots, sources));
    }

    /// <summary>
    /// The packages that can hold the clip header of a clip that was found in <paramref name="clipPackage"/>, outside
    /// <paramref name="package"/>, in the order to look at them. First <paramref name="package"/> itself: the output
    /// is a copy of it, so a header that it holds for the clip is the header of the output, and it must follow the
    /// new clip. Then, in the order of the game (<see cref="GamePackages.InGameOrder"/>), the ClipHeader.package
    /// files below <paramref name="folders"/> (priority -15) and the package of the clip (a delta or full build, -20
    /// or -30). The game keeps most headers with their clip and in ClipHeader.package files (see ClipHeaderResource);
    /// other packages are not searched, so that a clip with no header does not open every package of the game. The
    /// folders are not walked again: the list of each one is the list of the search for the clip.
    /// </summary>
    private static IEnumerable<Listed> HeaderPackages(string package, string clipPackage, IReadOnlyList<string> folders,
        Sources sources)
    {
        var clipFull = Path.GetFullPath(clipPackage);
        var headers = folders.SelectMany(sources.Below).Where(GamePackages.IsClipHeaderPackage)
            .Where(f => !string.Equals(Path.GetFullPath(f), clipFull, StringComparison.Ordinal));
        // <package> is a file that the command line names. With no folder, the package of the clip is a file of
        // --base, which the command line names too. The packages of a folder keep the rule of a folder, also when
        // one of them is <package>: it is then in the list two times, one time under each rule.
        bool clipGiven = folders.Count == 0;
        var rest = GamePackages.InGameOrder([.. headers, clipPackage]).Select(f => new Listed(f, clipGiven));
        return rest.Prepend(Listed.Given(package)).Distinct();
    }

    /// <summary>The first clip header with the key in <paramref name="packages"/>, parsed, and its package, or null when
    /// none has one.</summary>
    private static async Task<(string Package, ClipHeaderResource Resource)?> ReadHeaderAsync(ResourceKey key,
        IEnumerable<Listed> packages, CliContext context, Sources sources)
    {
        if (await FindInPackagesAsync(packages, key, context, sources).ConfigureAwait(false) is not { } found)
            return null;
        string where = $"clip header {KeyFormat.Compact(key)} in {found.Package}";
        ClipHeaderResource header;
        try
        {
            header = new ClipHeaderResource(key, found.Data);
        }
        catch (UnsupportedResourceVersionException ex)
        {
            throw new CliException($"{where}: {context.Redactor.Redact(ex.Message)}");
        }
        return header.IsValid ? (found.Package, header) : throw new CliException($"{where} is not a valid clip header");
    }

    /// <summary>Writes the animation as a .blend. <paramref name="what"/> names the source in an error ("clip ..",
    /// "rig ..").</summary>
    private static async Task<int> BuildAsync(ClipAnimation animation, string output, TimeSpan timeout,
        ParsedArgs args, CliContext context, string what)
    {
        if (await FindBlenderAsync(args, context).ConfigureAwait(false) is not { } runner)
            return ExitCodes.Failure;
        try
        {
            await BlenderClipExchange.BuildAsync(runner, animation, output, timeout, context.CancellationToken)
                .ConfigureAwait(false);
        }
        catch (BlenderScriptException ex)
        {
            ReportBlenderFailure(ex, context);
            return ExitCodes.Failure;
        }
        catch (InvalidDataException ex)
        {
            // A value that the exchange file cannot hold, for example a rest pose or a key that is not a finite number.
            throw new CliException($"{what}: {context.Redactor.Redact(ex.Message)}");
        }

        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {output}: {animation.Bones.Count} bones, {animation.Tracks.Count} bones with curves, {animation.TickCount} ticks"));
        return ExitCodes.Success;
    }

    /// <summary>A runner for the Blender of <c>--blender</c>, else of the variable or PATH, or null after an error
    /// line when there is none.</summary>
    private static async Task<BlenderRunner?> FindBlenderAsync(ParsedArgs args, CliContext context)
    {
        try
        {
            var install = await BlenderLocator.FindAsync(args.Get("--blender"), context.CancellationToken)
                .ConfigureAwait(false);
            return new BlenderRunner(install);
        }
        catch (BlenderNotFoundException ex)
        {
            context.Err.WriteLine("error: " + context.Redactor.Redact(ex.Message));
            return null;
        }
    }

    private static void ReportBlenderFailure(BlenderScriptException ex, CliContext context)
    {
        // The first line is the error; the others are the lines of Blender's output that explain it.
        var lines = context.Redactor.Redact(ex.Message).Split('\n');
        context.Err.WriteLine("error: Blender failed: " + lines[0]);
        foreach (var line in lines.Skip(1))
            context.Err.WriteLine("  " + line);
        if (ex.TimedOut)
            context.Err.WriteLine($"  use --timeout <seconds> for a longer limit (1 to {MaxTimeoutSeconds})");
    }

    /// <summary>
    /// The instance of a clip name: FNV-64 of the lower-case name, as <see cref="AsmDocument.ClipInstancesOf"/> gives.
    /// Planned difference from legacy: s4pe computes the instance of a clip with FNV64CLIP.GetHash
    /// (legacy_references/Sims4Tools/CS System Classes/FNVHash.cs lines 156-198), which clears the top bit and, for an
    /// actor other than 'a' and 'o', hashes the name with the prefix 'a' and puts the age of the actor into the top
    /// bits. The game does not: of the 51,722 clips of a game install, 51,714 have the plain hash of their name as
    /// their instance, and FNV64CLIP gives that value for 13,883 of them only (the names with the actors 'a' and 'o'
    /// whose hash has no top bit). A state machine names a clip by its name, so a clip under the legacy instance is
    /// never played. BlenderCommandTests.ClipNames_HaveTheInstanceOfTheGame keeps this rule against the game.
    /// </summary>
    internal static ulong ClipInstanceOf(string name) => AsmDocument.ClipInstancesOf(name).Hash;

    /// <summary>A rig to look for: the text that names it in messages, and its key.</summary>
    private sealed record RigRef(string Label, ResourceKey Key);

    private static RigRef ParseRig(string text)
    {
        var key = ParseKeyOrName(text, RigResource.TypeId, FnvHash.Fnv64Lower, "rig");
        return new RigRef(KeyFormat.TryParseKey(text, out _) ? KeyFormat.Compact(key) : text, key);
    }

    /// <summary>
    /// The rig of the actor of a clip, and the letters of that actor. The prefix is the text before the first '_'. In a
    /// prefix with a '2' (a clip of two actors, "a2c_..."), the letters before the '2' are the first actor and the letters
    /// after it the second; a name that ends in "_y" is the clip of the second actor, every other name the clip of the
    /// first. 'a' (adult) and 't' (teen) use auRig, 'c' (child) uses cuRig. Source: the prefix rule of FNV64CLIP.GetHash
    /// (legacy_references/Sims4Tools/CS System Classes/FNVHash.cs lines 156-198), which reads the same letters. Planned
    /// difference from that rule, which looks only at the first actor: game data shows that a "_y" clip moves the second
    /// actor (the root of a2c_*_y clips is at the height of a child at tick 0, of c2a_*_y clips at that of an adult).
    /// </summary>
    /// <exception cref="UsageException">The actor has other letters.</exception>
    private static (RigRef Rig, string Actor) RigOfClip(string clipName)
    {
        int end = clipName.IndexOf('_', StringComparison.Ordinal);
        string prefix = end > 0 ? clipName[..end] : "";
        string[] actors = prefix.Split('2');
        string actor = actors.Length >= 2 && clipName.EndsWith("_y", StringComparison.OrdinalIgnoreCase)
            ? actors[1]
            : actors[0];
        string? rig = actor.ToLowerInvariant() switch
        {
            "a" or "t" => "auRig",
            "c" => "cuRig",
            _ => null,
        };
        if (rig is null)
            throw new UsageException(
                $"the rig of clip '{clipName}' is not known from its name (only the actors 'a', 't' and 'c' are); give --rig <name|key>");
        return (new RigRef(rig, new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower(rig))), actor);
    }

    /// <summary>A key in a form that <see cref="KeyFormat.ParseKey"/> accepts, of the type <paramref name="type"/>; any
    /// other text is a name, with the instance <paramref name="hash"/>(name) and group 0.</summary>
    private static ResourceKey ParseKeyOrName(string text, uint type, Func<string, ulong> hash, string what)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new UsageException($"the {what} is empty");
        if (!KeyFormat.TryParseKey(text, out var key))
            return new ResourceKey(type, 0, hash(text));
        if (key.ResourceType != type)
            throw new UsageException($"'{text}' is not a {what} key (type {KeyFormat.Hex32(type)})");
        return key;
    }

    /// <summary>Refuses an output that is a folder, an existing file without <c>--force</c>, or a path whose folder does
    /// not exist or takes no new file. Runs before Blender starts, so that a run of Blender is not lost to an output
    /// that cannot be written. <paramref name="temporaryNames"/> is the number of temporary names that the write puts
    /// one on the other beside the output (TemporaryFile.Beside); the last of them must be a name that the folder
    /// takes.</summary>
    private static string CheckOutput(string output, ParsedArgs args, CliContext context, int temporaryNames)
    {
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
        // the rename at the end would fail after the run of Blender. The limit is 255 UTF-8 bytes (255 UTF-16 units
        // on Windows).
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

    /// <summary>
    /// Refuses an output that is the same file as one of <paramref name="inputs"/>, or that may be: with --force the
    /// output would replace that input (a package of the game, of --base or --rigs, or the .blend). Runs before Blender
    /// starts. The rule of <c>replace --output</c> against its package.
    /// </summary>
    private static void CheckNotAnInput(string output, IEnumerable<string> inputs)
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

    /// <summary>The paths of a list option (<c>--rigs</c>, <c>--base</c>): separated by ',', empty ones left out.</summary>
    private static string[] ListPaths(string? list) =>
        list is null ? [] : list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The checks of <c>export</c> and <c>export-rig</c> that need no package: the time limit, the
    /// <c>--rigs</c> paths and the output. Returns the time limit and the output.</summary>
    private static (TimeSpan Timeout, string Output) CheckRigOutput(string output, ParsedArgs args, CliContext context)
    {
        var timeout = ParseTimeout(args);
        CheckListPaths(args, "--rigs");
        // One temporary name: the built .blend is copied beside the output and renamed.
        return (timeout, CheckOutput(output, args, context, temporaryNames: 1));
    }

    /// <summary>Refuses a path of a list option (<c>--rigs</c>, <c>--base</c>) that does not exist, before any search:
    /// a search stops at the first hit, so it does not reach every path.</summary>
    private static void CheckListPaths(ParsedArgs args, string option)
    {
        foreach (var path in ListPaths(args.Get(option)))
        {
            if (!Directory.Exists(path) && !File.Exists(path))
                throw new CliException($"{option} path not found: {path}");
        }
    }

    /// <summary>Every package file of each <c>--rigs</c> path.</summary>
    private static IEnumerable<string> RigsPackages(ParsedArgs args, Sources sources) =>
        ListPaths(args.Get("--rigs")).SelectMany(r => sources.Of(r, "--rigs")).Select(l => l.File);

    private static TimeSpan ParseTimeout(ParsedArgs args)
    {
        var text = args.Get("--timeout");
        if (text is null)
            return BlenderRunner.DefaultTimeout;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
            || seconds < 1 || seconds > MaxTimeoutSeconds)
            throw new UsageException($"--timeout must be a whole number of seconds from 1 to {MaxTimeoutSeconds}: '{text}'");
        return TimeSpan.FromSeconds(seconds);
    }

    /// <summary>The clip from <paramref name="package"/>, or, without one, from the game install. Package is
    /// <paramref name="package"/>; From is the package that holds the clip.</summary>
    private static async Task<(string? Package, string From, byte[] Data)> FindClipAsync(string? package, ResourceKey key,
        CliContext context, Sources sources)
    {
        string compact = KeyFormat.Compact(key);
        if (package is not null)
        {
            var data = await ReadFromPackageAsync(package, key, context.CancellationToken).ConfigureAwait(false);
            return data is not null
                ? (package, package, data)
                : throw new CliException($"clip {compact} not found in {package}");
        }

        var install = sources.Game
            ?? throw new CliException($"clip {compact}: {NoGameFolderHere()}; give the package of the clip, or set {GameInstallLocator.EnvironmentVariable}");
        var found = await FindInPackagesAsync(sources.OfGame(install), key, context, sources).ConfigureAwait(false)
            ?? throw new CliException($"clip {compact} not found in the game folder {install.Path} ({install.Source})");
        context.Err.WriteLine($"note: clip {compact} from {found.Package}");
        return (null, found.Package, found.Data);
    }

    /// <summary>Where <see cref="FindRigAsync"/> found the rig. The advice of an error about its data depends on it.</summary>
    private enum RigPlace
    {
        /// <summary>The package of the clip, which is read first.</summary>
        ClipPackage,

        /// <summary>A file or a package of a folder of <c>--rigs</c>.</summary>
        RigsPath,

        /// <summary>A package of the game folder.</summary>
        Game,
    }

    /// <summary>
    /// The rig from <paramref name="first"/> (the package of the clip), then from each <c>--rigs</c> path, or, without
    /// <c>--rigs</c>, from the game install. Returns the package that holds the rig, its data, and the place of the package in the search.
    /// </summary>
    private static async Task<(string Package, byte[] Data, RigPlace Place)> FindRigAsync(RigRef rig, IReadOnlyList<string> first, ParsedArgs args,
        CliContext context, Sources sources)
    {
        List<string> searched = [];
        foreach (var package in first)
        {
            searched.Add(package);
            if (await ReadFromPackageAsync(package, rig.Key, context.CancellationToken).ConfigureAwait(false) is { } data)
                return (package, data, RigPlace.ClipPackage);
        }

        string where = $"rig {rig.Label} ({KeyFormat.Compact(rig.Key)})";
        string advice = $"give --rigs <path> or set {GameInstallLocator.EnvironmentVariable}";
        if (args.Get("--rigs") is { } list)
        {
            foreach (var path in ListPaths(list))
            {
                searched.Add(path);
                if (await FindInPackagesAsync(sources.Of(path, "--rigs"), rig.Key, context, sources)
                        .ConfigureAwait(false) is { } found)
                    return (found.Package, found.Data, RigPlace.RigsPath);
            }
            throw new CliException($"{where} not found in {string.Join(", ", searched)}; {advice}");
        }

        var install = sources.Game;
        if (install is null)
        {
            string inPackage = searched.Count > 0 ? $" in {string.Join(", ", searched)}" : "";
            throw new CliException($"{where} not found{inPackage}, and {NoGameFolderHere()}; {advice}");
        }
        searched.Add($"the game folder {install.Path}");
        var fromGame = await FindInPackagesAsync(sources.OfGame(install), rig.Key, context, sources).ConfigureAwait(false)
            ?? throw new CliException($"{where} not found in {string.Join(", ", searched)}; {advice}");
        context.Err.WriteLine($"note: rig {rig.Label} from the game folder {install.Path} ({install.Source})");
        return (fromGame.Package, fromGame.Data, RigPlace.Game);
    }

    private static string NoGameFolderHere() =>
        NoGameFolder(Environment.GetEnvironmentVariable(GameInstallLocator.EnvironmentVariable));

    /// <summary>Why there is no game folder: "no game folder was found", or, when <paramref name="named"/> (the value of
    /// the environment variable) is a folder that is not a game folder, that folder (the search uses no other folder
    /// then).</summary>
    internal static string NoGameFolder(string? named)
    {
        if (!string.IsNullOrWhiteSpace(named)
            && !File.Exists(Path.Combine(named, "Data", "Client", "ClientFullBuild0.package")))
        {
            return $"no game folder was found: {GameInstallLocator.EnvironmentVariable} names {named}, which has no Data/Client/ClientFullBuild0.package";
        }
        return "no game folder was found";
    }

    /// <summary>
    /// What one run knows about the places that it reads: the game install, which is looked for one time, and the
    /// packages below each folder, which is walked one time. A folder that cannot be read gets one warning line and the
    /// walk goes on, so that one such folder does not hide the packages of the others.
    /// </summary>
    private sealed class Sources(Func<GameInstall?> findGame, CliContext context)
    {
        private readonly Lazy<GameInstall?> _game = new(findGame);
        private readonly Dictionary<string, IReadOnlyList<string>> _byFolder = new(StringComparer.Ordinal);

        private readonly HashSet<string> _warned = new(StringComparer.Ordinal);

        /// <summary>The game install, or null when there is none.</summary>
        public GameInstall? Game => _game.Value;

        /// <summary>Writes a warning about a file one time in a run: the searches for the clip, the rig and the clip
        /// header read the same package lists.</summary>
        public void WarnOnce(string file, string message)
        {
            if (_warned.Add(file))
                context.Warn(message);
        }

        /// <summary>The packages below a folder, in the order of the game (<see cref="GamePackages.InGameOrder"/>): the
        /// first package that holds a key has the copy that the game uses.</summary>
        public IReadOnlyList<string> Below(string folder)
        {
            string full = Path.GetFullPath(folder);
            if (!_byFolder.TryGetValue(full, out var list))
            {
                list = GamePackages.InGameOrder(GamePackages.Below(folder, (unreadable, ex) => context.Warn(
                    $"the folder {unreadable} cannot be read, so its packages are not searched: {context.Redactor.Redact(ex.Message)}")));
                _byFolder.Add(full, list);
            }
            return list;
        }

        /// <summary>The packages of one path of a list option (<c>--rigs</c>, <c>--base</c>): the path itself when it
        /// is a file, read as it is, else the packages below the folder (<see cref="Below"/>).</summary>
        /// <exception cref="CliException">The path does not exist.</exception>
        public IReadOnlyList<Listed> Of(string path, string option)
        {
            if (Directory.Exists(path))
                return Listed.InFolder(Below(path));
            if (File.Exists(path))
                return [Listed.Given(path)];
            throw new CliException($"{option} path not found: {path}");
        }

        /// <summary>The packages below each of <see cref="GameInstall.Roots"/>, in the order of the game.</summary>
        public IReadOnlyList<Listed> OfGame(GameInstall install) => Listed.InFolder(
            install.Roots.Count == 1 ? Below(install.Roots[0]) : GamePackages.InGameOrder(install.Roots.SelectMany(Below)));
    }

    /// <summary>
    /// One package of a list to search. <paramref name="AsGiven"/> is true for a package file that the command line
    /// names (<c>&lt;package&gt;</c>, or a file of <c>--rigs</c> or <c>--base</c>): it is read as it is. It is false for
    /// a package that the tool found below a folder: such a package is one of those that the game reads in its
    /// order, and an empty entry in it removes the resource. The rule belongs to the place in the list and not to the
    /// file: a file that is named and that also lies below a folder of the list is searched under each rule in turn.
    /// </summary>
    private readonly record struct Listed(string File, bool AsGiven)
    {
        public static Listed Given(string file) => new(file, true);

        public static IReadOnlyList<Listed> InFolder(IEnumerable<string> files) => [.. files.Select(f => new Listed(f, false))];
    }

    /// <summary>The data of the resource with the key in the package (the package must be valid), or null. An entry
    /// with no data gives null too: it is the record that removes a resource (see
    /// <see cref="FindInPackagesAsync"/>), so the package holds no clip or rig under the key.</summary>
    private static async Task<byte[]?> ReadFromPackageAsync(string path, ResourceKey key, CancellationToken ct)
    {
        await using var package = await PackageFiles.OpenReadAsync(path, ct).ConfigureAwait(false);
        if (package.Find(key) is not { } entry)
            return null;
        var data = await package.GetResourceDataAsync(entry, ct).ConfigureAwait(false);
        return data.IsEmpty ? null : data.ToArray();
    }

    /// <summary>
    /// The first package that holds the key, and the data of that resource. Each package is opened read-only and only
    /// its index is read until the key is found. A file that is not a valid package, or that cannot be opened, is
    /// skipped with one warning in a run, as <c>asm --clips</c> does for a file that is not valid. A package that holds
    /// the key but cannot give its data stops the search with an error: the packages come in the order of the game, so
    /// a copy in a later package is an older copy, which the game does not use. An entry with no data is the record
    /// with which a delta build removes a resource of the game (the compression label 0xFFE0, <c>Compressor.DeletedRecordCompressionType</c>):
    /// the search stops there too and answers null, with a note line, because the game has no such resource and the
    /// copy of a later package is the one that was removed. This holds for the packages of a folder. A package that
    /// the command line names (<see cref="Listed.AsGiven"/>) is read as it is: an empty entry there counts as no
    /// entry, and the search goes on. No legacy equivalent: s4pe reads one package.
    /// </summary>
    /// <exception cref="CliException">A package holds the key, and its data cannot be read.</exception>
    private static async Task<(string Package, byte[] Data)?> FindInPackagesAsync(IEnumerable<Listed> packages,
        ResourceKey key, CliContext context, Sources sources)
    {
        var ct = context.CancellationToken;
        foreach (var (file, asGiven) in packages)
        {
            ct.ThrowIfCancellationRequested();
            DbpfPackage package;
            try
            {
                package = await DbpfPackage.OpenAsync(file, readWrite: false, ct).ConfigureAwait(false);
            }
            catch (PackageFormatException ex)
            {
                sources.WarnOnce(file, $"{file}: not a valid package, skipped: {context.Redactor.Redact(ex.Message)}");
                continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // As for a folder that cannot be read: one file (no permission, or in use by another program) must
                // not hide the packages after it.
                sources.WarnOnce(file, $"{file}: cannot be read, skipped: {context.Redactor.Redact(ex.Message)}");
                continue;
            }

            await using (package.ConfigureAwait(false))
            {
                if (package.Find(key) is not { } entry)
                    continue;
                try
                {
                    var data = await package.GetResourceDataAsync(entry, ct).ConfigureAwait(false);
                    if (data.IsEmpty)
                    {
                        // A package that the command line names is read as it is, as ReadFromPackageAsync reads it:
                        // an empty entry there is no clip, rig or header, and the search goes on.
                        if (asGiven)
                            continue;
                        context.Err.WriteLine(
                            $"note: {file} removes {KeyFormat.Compact(key)} (its entry is empty), so the search of its folder stops there: a later package of the folder can only hold the copy that was removed");
                        return null;
                    }
                    return (file, data.ToArray());
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PackageFormatException
                                               or InvalidDataException)
                {
                    throw new CliException(
                        $"{file} holds {KeyFormat.Compact(key)}, but its data cannot be read: {context.Redactor.Redact(ex.Message)} (a later package holds an older copy, so the search stops: repair or replace the file, or give a package that holds a good copy)");
                }
            }
        }
        return null;
    }
}
