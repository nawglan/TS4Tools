// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and has no Blender support. The nearest
// legacy code is the clip container that the Blender exchange carries:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs. Finding and running Blender is in
// TS4Tools.Blender (BlenderLocator, BlenderRunner, BlenderClipExchange). This is the only command that needs Blender.

using TS4Tools.Blender;
using TS4Tools.FileTable;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools blender &lt;action&gt; ...</c>: work with Blender (4.5 or later).</summary>
internal static class BlenderCommand
{
    private const int DefaultTimeoutSeconds = 600;
    private const int MaxTimeoutSeconds = 86400;
    private const string ClipHeaderPackage = "ClipHeader.package";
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
              <package>; for a clip of a folder, the header of the ClipHeader.package files below
              that folder, else the one in the package of the clip. With no header, a warning.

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
          --timeout <seconds> The time limit of the Blender run, 1 to {{MaxTimeoutSeconds}} (default {{DefaultTimeoutSeconds}}).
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

        var game = new Lazy<GameInstall?>(findGame);
        return action switch
        {
            "check" => await CheckAsync(args, context).ConfigureAwait(false),
            "export" => await ExportAsync(args, context, game).ConfigureAwait(false),
            "export-rig" => await ExportRigAsync(args, context, game).ConfigureAwait(false),
            _ => await ImportAsync(args, context, game).ConfigureAwait(false),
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

    private static async Task<int> ExportAsync(ParsedArgs args, CliContext context, Lazy<GameInstall?> game)
    {
        var p = args.Positionals;
        if (p.Count is not (3 or 4))
            throw new UsageException("'blender export' needs [<package>] <clip> <out.blend>");
        string? package = p.Count == 4 ? p[1] : null;
        var clipKey = ParseKeyOrName(p[^2], ClipResource.TypeId, FNV64CLIP.GetHash, "clip");
        var timeout = ParseTimeout(args);
        var output = CheckOutput(p[^1], args);

        var (clipPackage, clipFrom, clipData) = await FindClipAsync(package, clipKey, context, game).ConfigureAwait(false);
        string compact = KeyFormat.Compact(clipKey);
        var clip = new ClipResource(clipKey, clipData);
        if (!clip.IsValid)
            throw new CliException($"clip {compact} in {clipFrom} does not parse; it is not a valid clip");
        // Blender plays the file at 30 frames per second, one frame for each tick, and import refuses another rate.
        if (clip.CodecData.HasStructuredData && !(Math.Abs(clip.CodecData.TickLength - 1f / 30f) <= 1e-6f))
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

        var (rigFrom, rigData) = await FindRigAsync(rig, clipPackage is null ? [] : [clipPackage], args, context, game)
            .ConfigureAwait(false);
        CheckNotAnInput(output, [clipFrom, rigFrom, .. RigsPackages(args)]);
        ClipAnimation animation;
        try
        {
            animation = ClipAnimation.FromClip(clip, new RigResource(rig.Key, rigData));
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException)
        {
            throw new CliException($"clip {compact}: {context.Redactor.Redact(ex.Message)}");
        }
        return await BuildAsync(animation, output, timeout, args, context).ConfigureAwait(false);
    }

    private static async Task<int> ExportRigAsync(ParsedArgs args, CliContext context, Lazy<GameInstall?> game)
    {
        var p = args.Positionals;
        if (p.Count != 3)
            throw new UsageException("'blender export-rig' needs <rig> <out.blend>");
        var rig = ParseRig(p[1]);
        var timeout = ParseTimeout(args);
        var output = CheckOutput(p[2], args);

        var (rigFrom, rigData) = await FindRigAsync(rig, [], args, context, game).ConfigureAwait(false);
        CheckNotAnInput(output, [rigFrom, .. RigsPackages(args)]);
        ClipAnimation animation;
        try
        {
            animation = ClipAnimation.FromRig(new RigResource(rig.Key, rigData));
        }
        catch (InvalidDataException ex)
        {
            throw new CliException($"rig {rig.Label}: {context.Redactor.Redact(ex.Message)}");
        }
        return await BuildAsync(animation, output, timeout, args, context).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>blender import</c>: replaces the bone movement of a clip with the action of a .blend and writes a copy of
    /// <c>&lt;package&gt;</c> with the result. Every package is read and every check is made before Blender starts. The
    /// save is the one of <c>replace --output</c> (<see cref="PackageFiles.WriteEditedCopyAsync"/>).
    /// </summary>
    private static async Task<int> ImportAsync(ParsedArgs args, CliContext context, Lazy<GameInstall?> game)
    {
        var ct = context.CancellationToken;
        var p = args.Positionals;
        if (p.Count != 4)
            throw new UsageException("'blender import' needs <in.blend> <package> <clip> --output <new.package>");
        string blend = p[1];
        string package = p[2];
        var clipKey = ParseKeyOrName(p[3], ClipResource.TypeId, FNV64CLIP.GetHash, "clip");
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
        CheckOutput(output, args);
        if (!File.Exists(blend))
            throw new CliException($"file not found: {blend}");
        CheckNotAnInput(output, [blend]);

        string compact = KeyFormat.Compact(clipKey);
        var found = await FindBaseClipAsync(package, clipKey, args, context, game).ConfigureAwait(false);
        var clip = new ClipResource(clipKey, found.Data);
        if (!clip.IsValid)
            throw new CliException($"clip {compact} in {found.Package} is not a valid clip");
        var headerKey = new ResourceKey(ClipHeaderResource.TypeId, clipKey.ResourceGroup, clipKey.Instance);
        var headerFound = await ReadHeaderAsync(headerKey, found.HeaderPackages, context).ConfigureAwait(false);
        var header = headerFound?.Resource;
        if (header is null)
            context.Warn($"no clip header {KeyFormat.Compact(headerKey)} was found for the clip, so the output has none");
        // With --force the output would replace an input: the package of the clip or of its header (a game package
        // when the clip came from the game), or a package of a --base path.
        List<string> inputs =
            [found.Package, .. ListPaths(args.Get("--base")).SelectMany(b => PackageFiles.PackagesOf(b, "--base"))];
        if (headerFound is { } h)
            inputs.Add(h.Package);
        CheckNotAnInput(output, inputs);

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
            result = content.Animation.ApplyTo(clip, new ClipApplyOptions(KeepIk: args.Has("--keep-ik")));
            if (header is not null)
                ClipAnimation.ApplyToHeader(header, clip);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
        {
            throw new CliException($"clip {compact}: {context.Redactor.Redact(ex.Message)}");
        }

        var newKey = clipKey;
        if (name is not null)
        {
            newKey = clipKey with { Instance = FNV64CLIP.GetHash(name) };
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
        await SaveCopyAsync(package, output, resources, ct).ConfigureAwait(false);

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
    /// Writes <paramref name="output"/> as a copy of <paramref name="source"/> in which each resource replaces the entry
    /// with its key, or is added with ZLIB compression (<see cref="PackageFiles.WriteEditedCopyAsync"/>).
    /// </summary>
    private static Task SaveCopyAsync(string source, string output,
        IReadOnlyList<(ResourceKey Key, ReadOnlyMemory<byte> Data)> resources, CancellationToken ct) =>
        PackageFiles.WriteEditedCopyAsync(source, output, async (temp, token) =>
        {
            await using var package = await DbpfPackage.OpenAsync(temp, readWrite: true, token).ConfigureAwait(false);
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
    private sealed record BaseClip(string Package, byte[] Data, IEnumerable<string> HeaderPackages);

    /// <summary>
    /// The base clip of an import: from <paramref name="package"/>, else from each <c>--base</c> path in order, else,
    /// without <c>--base</c>, from the game install (with a note line).
    /// </summary>
    private static async Task<BaseClip> FindBaseClipAsync(string package, ResourceKey key, ParsedArgs args,
        CliContext context, Lazy<GameInstall?> game)
    {
        if (await ReadFromPackageAsync(package, key, context.CancellationToken).ConfigureAwait(false) is { } data)
            return new BaseClip(package, data, [package]);

        string where = $"clip {KeyFormat.Compact(key)}";
        List<string> searched = [package];
        if (args.Get("--base") is { } list)
        {
            foreach (var path in ListPaths(list))
            {
                searched.Add(path);
                if (await FindInPackagesAsync(PackageFiles.PackagesInGameOrder(path, "--base"), key, context)
                        .ConfigureAwait(false) is { } found)
                {
                    return new BaseClip(found.Package, found.Data,
                        HeaderPackages(found.Package, Directory.Exists(path) ? [path] : []));
                }
            }
            throw new CliException($"{where} not found in {string.Join(", ", searched)}");
        }

        string advice = $"give --base <path> or set {GameInstallLocator.EnvironmentVariable}";
        var install = game.Value
            ?? throw new CliException($"{where} not found in {package}, and {NoGameFolderHere()}; {advice}");
        var fromGame = await FindInPackagesAsync(GamePackages(install), key, context).ConfigureAwait(false)
            ?? throw new CliException($"{where} not found in {package} or in the game folder {install.Path} ({install.Source}); {advice}");
        context.Err.WriteLine($"note: {where} from {fromGame.Package} in the game folder {install.Path} ({install.Source})");
        return new BaseClip(fromGame.Package, fromGame.Data, HeaderPackages(fromGame.Package, install.Roots));
    }

    /// <summary>
    /// The packages that can hold the clip header of a clip in <paramref name="clipPackage"/>, in the order of the game
    /// (<see cref="PackageFiles.InGameOrder"/>): the ClipHeader.package files below <paramref name="folders"/> (priority
    /// -15) before the package of the clip (a delta or full build, -20 or -30). Without folders, only the package of the
    /// clip. The game keeps most headers with their clip and in ClipHeader.package files (see ClipHeaderResource); other
    /// packages are not searched, so that a clip with no header does not open every package of the game.
    /// </summary>
    private static IEnumerable<string> HeaderPackages(string clipPackage, IReadOnlyList<string> folders)
    {
        if (folders.Count == 0)
            return [clipPackage];
        var options = new EnumerationOptions
        {
            MatchCasing = MatchCasing.CaseInsensitive,
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
        };
        var clipFull = Path.GetFullPath(clipPackage);
        var headers = folders.SelectMany(f => Directory.EnumerateFiles(f, ClipHeaderPackage, options))
            .Where(f => !string.Equals(Path.GetFullPath(f), clipFull, StringComparison.Ordinal));
        return PackageFiles.InGameOrder([.. headers, clipPackage]).Distinct(StringComparer.Ordinal);
    }

    /// <summary>The first clip header with the key in <paramref name="packages"/>, parsed, and its package, or null when
    /// none has one.</summary>
    private static async Task<(string Package, ClipHeaderResource Resource)?> ReadHeaderAsync(ResourceKey key,
        IEnumerable<string> packages, CliContext context)
    {
        if (await FindInPackagesAsync(packages, key, context).ConfigureAwait(false) is not { } found)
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

    private static async Task<int> BuildAsync(ClipAnimation animation, string output, TimeSpan timeout,
        ParsedArgs args, CliContext context)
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
    }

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
    /// (legacy_references/Sims4Tools/CS System Classes/FNVHash.cs lines 153-196), which reads the same letters. Planned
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
    /// not exist. Runs before Blender starts.</summary>
    private static string CheckOutput(string output, ParsedArgs args)
    {
        if (Directory.Exists(output))
            throw new CliException($"the output is a folder: {output}");
        if (File.Exists(output) && !args.Has("--force"))
            throw new CliException($"output exists: {output} (use --force to overwrite)");
        var folder = Path.GetDirectoryName(Path.GetFullPath(output));
        if (folder is not null && !Directory.Exists(folder))
            throw new CliException($"the folder of the output does not exist: {folder}");
        return output;
    }

    /// <summary>
    /// Refuses an output that is the same file as one of <paramref name="inputs"/>, or that may be: with --force the
    /// output would replace that input (a package of the game, of --base or --rigs, or the .blend). Runs before Blender
    /// starts. The rule of <c>replace --output</c> against its package.
    /// </summary>
    private static void CheckNotAnInput(string output, IEnumerable<string> inputs)
    {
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

    /// <summary>Every package file of each <c>--rigs</c> path.</summary>
    private static IEnumerable<string> RigsPackages(ParsedArgs args) =>
        ListPaths(args.Get("--rigs")).SelectMany(r => PackageFiles.PackagesOf(r, "--rigs"));

    private static TimeSpan ParseTimeout(ParsedArgs args)
    {
        var text = args.Get("--timeout");
        if (text is null)
            return TimeSpan.FromSeconds(DefaultTimeoutSeconds);
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds)
            || seconds < 1 || seconds > MaxTimeoutSeconds)
            throw new UsageException($"--timeout must be a whole number of seconds from 1 to {MaxTimeoutSeconds}: '{text}'");
        return TimeSpan.FromSeconds(seconds);
    }

    /// <summary>The clip from <paramref name="package"/>, or, without one, from the game install. Package is
    /// <paramref name="package"/>; From is the package that holds the clip.</summary>
    private static async Task<(string? Package, string From, byte[] Data)> FindClipAsync(string? package, ResourceKey key,
        CliContext context, Lazy<GameInstall?> game)
    {
        string compact = KeyFormat.Compact(key);
        if (package is not null)
        {
            var data = await ReadFromPackageAsync(package, key, context.CancellationToken).ConfigureAwait(false);
            return data is not null
                ? (package, package, data)
                : throw new CliException($"clip {compact} not found in {package}");
        }

        var install = game.Value
            ?? throw new CliException($"clip {compact}: {NoGameFolderHere()}; give the package of the clip, or set {GameInstallLocator.EnvironmentVariable}");
        var found = await FindInPackagesAsync(GamePackages(install), key, context).ConfigureAwait(false)
            ?? throw new CliException($"clip {compact} not found in the game folder {install.Path} ({install.Source})");
        context.Err.WriteLine($"note: clip {compact} from {found.Package}");
        return (null, found.Package, found.Data);
    }

    /// <summary>
    /// The rig from <paramref name="first"/> (the package of the clip), then from each <c>--rigs</c> path, or, without
    /// <c>--rigs</c>, from the game install. Returns the package that holds the rig, and its data.
    /// </summary>
    private static async Task<(string Package, byte[] Data)> FindRigAsync(RigRef rig, IReadOnlyList<string> first, ParsedArgs args,
        CliContext context, Lazy<GameInstall?> game)
    {
        List<string> searched = [];
        foreach (var package in first)
        {
            searched.Add(package);
            if (await ReadFromPackageAsync(package, rig.Key, context.CancellationToken).ConfigureAwait(false) is { } data)
                return (package, data);
        }

        string where = $"rig {rig.Label} ({KeyFormat.Compact(rig.Key)})";
        string advice = $"give --rigs <path> or set {GameInstallLocator.EnvironmentVariable}";
        if (args.Get("--rigs") is { } list)
        {
            foreach (var path in ListPaths(list))
            {
                searched.Add(path);
                if (await FindInPackagesAsync(PackageFiles.PackagesInGameOrder(path, "--rigs"), rig.Key, context)
                        .ConfigureAwait(false) is { } found)
                    return found;
            }
            throw new CliException($"{where} not found in {string.Join(", ", searched)}; {advice}");
        }

        var install = game.Value;
        if (install is null)
        {
            string inPackage = searched.Count > 0 ? $" in {string.Join(", ", searched)}" : "";
            throw new CliException($"{where} not found{inPackage}, and {NoGameFolderHere()}; {advice}");
        }
        searched.Add($"the game folder {install.Path}");
        var fromGame = await FindInPackagesAsync(GamePackages(install), rig.Key, context).ConfigureAwait(false)
            ?? throw new CliException($"{where} not found in {string.Join(", ", searched)}; {advice}");
        context.Err.WriteLine($"note: rig {rig.Label} from the game folder {install.Path} ({install.Source})");
        return fromGame;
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

    /// <summary>The packages of the game below each of <see cref="GameInstall.Roots"/>, in the order of the game
    /// (<see cref="PackageFiles.InGameOrder"/>): the first package that holds a key has the copy that the game uses.</summary>
    private static IReadOnlyList<string> GamePackages(GameInstall install) =>
        PackageFiles.InGameOrder(install.Roots.SelectMany(
            root => Directory.EnumerateFiles(root, "*.package", SearchOption.AllDirectories)));

    /// <summary>The data of the resource with the key in the package (the package must be valid), or null.</summary>
    private static async Task<byte[]?> ReadFromPackageAsync(string path, ResourceKey key, CancellationToken ct)
    {
        await using var package = await PackageFiles.OpenReadAsync(path, ct).ConfigureAwait(false);
        return package.Find(key) is { } entry
            ? (await package.GetResourceDataAsync(entry, ct).ConfigureAwait(false)).ToArray()
            : null;
    }

    /// <summary>
    /// The first package that holds the key, and the data of that resource. Each package is opened read-only and only
    /// its index is read until the key is found. A file that is not a valid package is skipped with a warning, as
    /// <c>asm --clips</c> does.
    /// </summary>
    private static async Task<(string Package, byte[] Data)?> FindInPackagesAsync(IEnumerable<string> packages,
        ResourceKey key, CliContext context)
    {
        var ct = context.CancellationToken;
        foreach (var file in packages)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await using var package = await DbpfPackage.OpenAsync(file, readWrite: false, ct).ConfigureAwait(false);
                if (package.Find(key) is { } entry)
                    return (file, (await package.GetResourceDataAsync(entry, ct).ConfigureAwait(false)).ToArray());
            }
            catch (PackageFormatException ex)
            {
                context.Warn($"{file}: not a valid package, skipped: {context.Redactor.Redact(ex.Message)}");
            }
        }
        return null;
    }
}
