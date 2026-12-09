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
    private const string BasePackage = "ClientFullBuild0.package";

    public static readonly CommandSpec Spec = new(
        "blender",
        "ts4tools blender <action> [options]",
        "Find Blender and exchange animations with it (needs Blender 4.5 or later).",
        $$"""
        Actions:
          blender check
              Find Blender and print its version and path. Exit 1 when none is found.
          blender export [<package>] <clip> <out.blend> [--rig <name|key>] [--rigs <path>[,..]]
              Write a .blend with the rig and the animation of a clip, as Sims 4 Studio does: an
              armature 'rig', an action with the clip name, 30 frames per second, frame 0 is the
              first tick. <clip> is a resource key or a clip name. Without <package>, the clip is
              looked for in the game folder (see below).
          blender export-rig <rig> <out.blend> [--rigs <path>[,..]]
              Write a .blend with a rig and no animation. <rig> is a resource key or a rig name
              (auRig, cuRig, ...).

        The rig of a clip is --rig, else the rig of the actor letters at the start of the clip
        name (the text before the first '_' and before a '2'): 'a' is auRig, 'c' is cuRig. The rig
        is looked for in <package>, then in each --rigs path. Without --rigs, the search goes on
        in the game folder: Data/Client/{{BasePackage}} first, then every other package of the
        game. The game folder is the environment variable {{GameInstallLocator.EnvironmentVariable}}, else
        the Steam library, the EA app entry or the default folder. A note on stderr names the
        package of the clip and the game folder of the rig when they come from there.

        This is the only command that needs Blender. The tool looks for it in this order, and uses the
        first place that is given:
          1. --blender <path>
          2. the environment variable {{BlenderLocator.EnvironmentVariable}}
          3. 'blender' on PATH

        Blender runs in the background with --factory-startup and --disable-autoexec: the user's
        Blender settings and add-ons are not used, and no script that a .blend file holds runs.
        All messages, and the lines of Blender's output that the tool shows, go to stderr. The one
        line on stdout is 'Wrote <out.blend>: <n> bones, <m> bones with curves, <ticks> ticks'.

        Options:
          --blender <path>    The Blender executable.
          --rig <name|key>    export: the rig of the clip.
          --rigs <path>[,..]  Packages or folders (searched for *.package) that hold the rig.
          --timeout <seconds> The time limit of the Blender run, 1 to {{MaxTimeoutSeconds}} (default {{DefaultTimeoutSeconds}}).
          --force             Overwrite an existing <out.blend>.
        """,
        1, 4, ["--force"], ["--blender", "--rig", "--rigs", "--timeout"]);

    private static readonly Dictionary<string, string[]> ActionOptions = new(StringComparer.Ordinal)
    {
        ["check"] = ["--blender"],
        ["export"] = ["--blender", "--rig", "--rigs", "--timeout", "--force"],
        ["export-rig"] = ["--blender", "--rigs", "--timeout", "--force"],
    };

    public static Task<int> RunAsync(ParsedArgs args, CliContext context) =>
        RunAsync(args, context, GameInstallLocator.Find);

    /// <summary>For tests: <paramref name="findGame"/> replaces the search for the game install.</summary>
    internal static async Task<int> RunAsync(ParsedArgs args, CliContext context, Func<GameInstall?> findGame)
    {
        string action = args.Positionals[0];
        if (!ActionOptions.TryGetValue(action, out var allowed))
            throw new UsageException($"unknown action '{action}' for 'blender' (check, export, export-rig)");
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
            _ => await ExportRigAsync(args, context, game).ConfigureAwait(false),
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
            context.Err.WriteLine($"Blender {install.Version} at {install.Path}");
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
        var output = CheckOutput(p[^1], args);
        var timeout = ParseTimeout(args);

        var (clipPackage, clipData) = await FindClipAsync(package, clipKey, context, game).ConfigureAwait(false);
        var clip = new ClipResource(clipKey, clipData);
        string clipName = clip.ClipName.Length > 0 ? clip.ClipName : clip.CodecData.ClipName;
        var rig = args.Get("--rig") is { } rigText
            ? ParseRig(rigText)
            : RigOfClip(clipName);

        var rigData = await FindRigAsync(rig, clipPackage is null ? [] : [clipPackage], args, context, game)
            .ConfigureAwait(false);
        ClipAnimation animation;
        try
        {
            animation = ClipAnimation.FromClip(clip, new RigResource(rig.Key, rigData));
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException)
        {
            throw new CliException($"clip {KeyFormat.Compact(clipKey)}: {context.Redactor.Redact(ex.Message)}");
        }
        return await BuildAsync(animation, output, timeout, args, context).ConfigureAwait(false);
    }

    private static async Task<int> ExportRigAsync(ParsedArgs args, CliContext context, Lazy<GameInstall?> game)
    {
        var p = args.Positionals;
        if (p.Count != 3)
            throw new UsageException("'blender export-rig' needs <rig> <out.blend>");
        var rig = ParseRig(p[1]);
        var output = CheckOutput(p[2], args);
        var timeout = ParseTimeout(args);

        var rigData = await FindRigAsync(rig, [], args, context, game).ConfigureAwait(false);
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

    private static async Task<int> BuildAsync(ClipAnimation animation, string output, TimeSpan timeout,
        ParsedArgs args, CliContext context)
    {
        BlenderInstall install;
        try
        {
            install = await BlenderLocator.FindAsync(args.Get("--blender"), context.CancellationToken)
                .ConfigureAwait(false);
        }
        catch (BlenderNotFoundException ex)
        {
            context.Err.WriteLine("error: " + context.Redactor.Redact(ex.Message));
            return ExitCodes.Failure;
        }

        try
        {
            await BlenderClipExchange.BuildAsync(new BlenderRunner(install), animation, output, timeout,
                context.CancellationToken).ConfigureAwait(false);
        }
        catch (BlenderScriptException ex)
        {
            // The first line is the error; the others are the lines of Blender's output that explain it.
            var lines = context.Redactor.Redact(ex.Message).Split('\n');
            context.Err.WriteLine("error: Blender failed: " + lines[0]);
            foreach (var line in lines.Skip(1))
                context.Err.WriteLine("  " + line);
            return ExitCodes.Failure;
        }

        context.Out.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Wrote {output}: {animation.Bones.Count} bones, {animation.Tracks.Count} bones with curves, {animation.TickCount} ticks"));
        return ExitCodes.Success;
    }

    /// <summary>A rig to look for: the text that names it in messages, and its key.</summary>
    private sealed record RigRef(string Label, ResourceKey Key);

    private static RigRef ParseRig(string text)
    {
        var key = ParseKeyOrName(text, RigResource.TypeId, FnvHash.Fnv64Lower, "rig");
        return new RigRef(KeyFormat.TryParseKey(text, out _) ? KeyFormat.Compact(key) : text, key);
    }

    /// <summary>
    /// The rig of the actor of a clip: the letters before the first '_' of the clip name, up to a '2' (in "a2o_..." the
    /// actor is 'a'). Only the adult and the child rig are known. Source: the prefix rule of FNV64CLIP.GetHash
    /// (legacy_references/Sims4Tools/CS System Classes/FNVHash.cs lines 153-196), which reads the same letters.
    /// </summary>
    /// <exception cref="UsageException">The clip name starts with other letters.</exception>
    private static RigRef RigOfClip(string clipName)
    {
        int end = clipName.IndexOf('_', StringComparison.Ordinal);
        string actor = end > 0 ? clipName[..end].Split('2')[0] : "";
        string? rig = actor.ToLowerInvariant() switch
        {
            "a" => "auRig",
            "c" => "cuRig",
            _ => null,
        };
        if (rig is null)
            throw new UsageException(
                $"the rig of clip '{clipName}' is not known from its name (only the actors 'a' and 'c' before the first '_' are); give --rig <name|key>");
        return new RigRef(rig, new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower(rig)));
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

    private static string CheckOutput(string output, ParsedArgs args)
    {
        if (File.Exists(output) && !args.Has("--force"))
            throw new CliException($"output exists: {output} (use --force to overwrite)");
        var folder = Path.GetDirectoryName(Path.GetFullPath(output));
        if (folder is not null && !Directory.Exists(folder))
            throw new CliException($"the folder of the output does not exist: {folder}");
        return output;
    }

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

    /// <summary>The clip from <paramref name="package"/>, or, without one, from the game install.</summary>
    private static async Task<(string? Package, byte[] Data)> FindClipAsync(string? package, ResourceKey key,
        CliContext context, Lazy<GameInstall?> game)
    {
        string compact = KeyFormat.Compact(key);
        if (package is not null)
        {
            var data = await ReadFromPackageAsync(package, key, context.CancellationToken).ConfigureAwait(false);
            return data is not null
                ? (package, data)
                : throw new CliException($"clip {compact} not found in {package}");
        }

        var install = game.Value
            ?? throw new CliException($"clip {compact}: no game folder was found; give the package of the clip, or set {GameInstallLocator.EnvironmentVariable}");
        var found = await FindInPackagesAsync(GamePackages(install), key, context).ConfigureAwait(false)
            ?? throw new CliException($"clip {compact} not found in the game folder {install.Path} ({install.Source})");
        context.Err.WriteLine($"note: clip {compact} from {found.Package}");
        return (null, found.Data);
    }

    /// <summary>
    /// The rig from <paramref name="first"/> (the package of the clip), then from each <c>--rigs</c> path, or, without
    /// <c>--rigs</c>, from the game install.
    /// </summary>
    private static async Task<byte[]> FindRigAsync(RigRef rig, IReadOnlyList<string> first, ParsedArgs args,
        CliContext context, Lazy<GameInstall?> game)
    {
        List<string> searched = [];
        foreach (var package in first)
        {
            searched.Add(package);
            if (await ReadFromPackageAsync(package, rig.Key, context.CancellationToken).ConfigureAwait(false) is { } data)
                return data;
        }

        string where = $"rig {rig.Label} ({KeyFormat.Compact(rig.Key)})";
        string advice = $"give --rigs <path> or set {GameInstallLocator.EnvironmentVariable}";
        if (args.Get("--rigs") is { } list)
        {
            foreach (var path in list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                searched.Add(path);
                if (await FindInPackagesAsync(PackageFiles.PackagesOf(path, "--rigs"), rig.Key, context)
                        .ConfigureAwait(false) is { } found)
                    return found.Data;
            }
            throw new CliException($"{where} not found in {string.Join(", ", searched)}; {advice}");
        }

        var install = game.Value;
        if (install is null)
        {
            string inPackage = searched.Count > 0 ? $" in {string.Join(", ", searched)}" : "";
            throw new CliException($"{where} not found{inPackage}, and no game folder was found; {advice}");
        }
        searched.Add($"the game folder {install.Path}");
        var fromGame = await FindInPackagesAsync(GamePackages(install), rig.Key, context).ConfigureAwait(false)
            ?? throw new CliException($"{where} not found in {string.Join(", ", searched)}; {advice}");
        context.Err.WriteLine($"note: rig {rig.Label} from the game folder {install.Path} ({install.Source})");
        return fromGame.Data;
    }

    /// <summary>The packages of the game: Data/Client/ClientFullBuild0.package first, then every other package of
    /// <see cref="GameInstall.Roots"/>.</summary>
    private static IEnumerable<string> GamePackages(GameInstall install)
    {
        var basePackage = Path.GetFullPath(Path.Combine(install.Path, "Data", "Client", BasePackage));
        yield return basePackage;
        foreach (var root in install.Roots)
        {
            foreach (var file in PackageFiles.PackagesOf(root, "game folder"))
            {
                if (!string.Equals(Path.GetFullPath(file), basePackage, StringComparison.Ordinal))
                    yield return file;
            }
        }
    }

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
