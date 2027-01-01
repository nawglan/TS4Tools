// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) reads one package that the user opens, and TS4
// MorphMaker (legacy_references/TS4MorphMaker/) reads the .grannyrig files that it ships. This is the search for a
// resource in packages and folders in the order of the game that 'blender' and 'morph' share: the game install, the
// paths of a list option (--rigs, --base), and the rig that both commands read. One copy of it serves both commands,
// so that a rig comes from the same place with the same messages in each one.

using TS4Tools.Cli.Commands;
using TS4Tools.FileTable;
using TS4Tools.Morphs.Rigs;
using TS4Tools.Package;
using TS4Tools.Wrappers;

namespace TS4Tools.Cli;

/// <summary>A rig to look for: the text that names it in messages, and its key.</summary>
internal sealed record RigRef(string Label, ResourceKey Key);

/// <summary>Where <see cref="PackageSearch.FindRigAsync"/> found the rig. The advice of an error about its data
/// depends on it.</summary>
internal enum RigPlace
{
    /// <summary>The package of the clip, which is read first.</summary>
    ClipPackage,

    /// <summary>A file or a package of a folder of <c>--rigs</c>.</summary>
    RigsPath,

    /// <summary>A package of the game folder.</summary>
    Game,
}

/// <summary>
/// One package of a list to search. <paramref name="AsGiven"/> is true for a package file that the command line
/// names (<c>&lt;package&gt;</c>, or a file of <c>--rigs</c> or <c>--base</c>): it is read as it is. It is false for
/// a package that the tool found below a folder: such a package is one of those that the game reads in its
/// order, and an empty entry in it removes the resource. The rule belongs to the place in the list and not to the
/// file: a file that is named and that also lies below a folder of the list is searched under each rule in turn.
/// </summary>
internal readonly record struct ListedPackage(string File, bool AsGiven)
{
    public static ListedPackage Given(string file) => new(file, true);

    public static IReadOnlyList<ListedPackage> InFolder(IEnumerable<string> files) => [.. files.Select(f => new ListedPackage(f, false))];
}

/// <summary>
/// What one run knows about the places that it reads: the game install, which is looked for one time, and the
/// packages below each folder, which is walked one time. A folder that cannot be read gets one warning line and the
/// walk goes on, so that one such folder does not hide the packages of the others.
/// </summary>
internal sealed class PackageSources(Func<GameInstall?> findGame, CliContext context)
{
    private readonly Lazy<GameInstall?> _game = new(findGame);
    private readonly Dictionary<string, IReadOnlyList<string>> _byFolder = new(StringComparer.Ordinal);

    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);

    /// <summary>The game install, or null when there is none.</summary>
    public GameInstall? Game => _game.Value;

    /// <summary>True when <see cref="Game"/> was looked for in this run.</summary>
    public bool GameSearched => _game.IsValueCreated;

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
    public IReadOnlyList<ListedPackage> Of(string path, string option)
    {
        if (Directory.Exists(path))
            return ListedPackage.InFolder(Below(path));
        if (File.Exists(path))
            return [ListedPackage.Given(path)];
        throw new CliException($"{option} path not found: {path}");
    }

    /// <summary>The packages below each of <see cref="GameInstall.Roots"/>, in the order of the game.</summary>
    public IReadOnlyList<ListedPackage> OfGame(GameInstall install) => ListedPackage.InFolder(
        install.Roots.Count == 1 ? Below(install.Roots[0]) : GamePackages.InGameOrder(install.Roots.SelectMany(Below)));
}

/// <summary>The search of a resource and of a rig in packages, folders and the game install.</summary>
internal static class PackageSearch
{
    /// <summary>The paths of a list option (<c>--rigs</c>, <c>--base</c>): separated by ',', empty ones left out.</summary>
    public static string[] ListPaths(string? list) =>
        list is null ? [] : list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Refuses a path of a list option (<c>--rigs</c>, <c>--base</c>) that does not exist, before any search:
    /// a search stops at the first hit, so it does not reach every path.</summary>
    public static void CheckListPaths(ParsedArgs args, string option)
    {
        foreach (var path in ListPaths(args.Get(option)))
        {
            if (!Directory.Exists(path) && !File.Exists(path))
                throw new CliException($"{option} path not found: {path}");
        }
    }

    /// <summary>Every package file of each <c>--rigs</c> path.</summary>
    public static IEnumerable<string> RigsPackages(ParsedArgs args, PackageSources sources) =>
        ListPaths(args.Get("--rigs")).SelectMany(r => sources.Of(r, "--rigs")).Select(l => l.File);

    /// <summary>
    /// The rig from <paramref name="first"/> (the package of the clip), then from each <c>--rigs</c> path, or, without
    /// <c>--rigs</c>, from the game install. Returns the package that holds the rig, its data, and the place of the package in the search.
    /// </summary>
    public static async Task<(string Package, byte[] Data, RigPlace Place)> FindRigAsync(RigRef rig, IReadOnlyList<string> first, ParsedArgs args,
        CliContext context, PackageSources sources)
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

    /// <summary>
    /// Every package that the rig search of this run could read: the package files of each <c>--rigs</c> path, and, when the search looked in the game install, every package below it. An output that is
    /// one of them is refused (<see cref="OutputFiles.CheckNotAnInput"/>), so that no run writes into the game install
    /// or over a package of <c>--rigs</c>. The list is lazy: the check reads it only for an output that exists, and the
    /// folders are walked one time in a run (<see cref="PackageSources.Below"/>).
    /// </summary>
    public static IEnumerable<string> RigSearchPackages(ParsedArgs args, PackageSources sources)
    {
        var packages = RigsPackages(args, sources);
        return args.Get("--rigs") is null
            ? packages.Concat(GamePackagesIfSearched(sources))
            : packages;
    }

    private static IEnumerable<string> GamePackagesIfSearched(PackageSources sources)
    {
        if (sources.GameSearched && sources.Game is { } install)
        {
            foreach (var listed in sources.OfGame(install))
                yield return listed.File;
        }
    }

    /// <summary>
    /// The rig that the data gives, by the rule of the library (<see cref="MorphRigs.TryReadRig"/>): the RIG reader
    /// throws for data that starts as a rig and does not fit, and it keeps other data that is no rig as raw Granny data
    /// with no bone, so that an editor can open and save it. ClipAnimation refuses raw Granny data with a message that
    /// names no package, and it takes a rig with no bone, which gives a .blend with no bone. All three kinds are
    /// refused here with one message that names the package and the next step for the place of the package in the
    /// search. No legacy equivalent: s4pe has no such export.
    /// </summary>
    /// <exception cref="CliException">The data is no rig with bones.</exception>
    public static RigResource ReadRig(RigRef rig, string package, byte[] data, RigPlace place, CliContext context)
    {
        // The next step depends on the place of the data. The package of the clip is read before every --rigs path,
        // so --rigs cannot help there. With --rigs, the game folder is not searched.
        string next = place switch
        {
            RigPlace.ClipPackage => "the package of the clip is read first for the rig, before each --rigs path: repair or remove that entry, or export the clip from a package that does not hold the rig",
            RigPlace.RigsPath => "the search stops at the first package that holds the key: repair or replace the file, or give a package that holds a good copy before it with --rigs",
            _ => "the search stops at the first package that holds the key, because a later package of the game holds an older copy: repair the files of the game, or give a package that holds a good copy with --rigs (the game folder is then not searched)",
        };
        if (MorphRigs.TryReadRig(rig.Key, data, out var error) is { } resource)
            return resource;
        string detail = error is null ? "" : $": {context.Redactor.Redact(error.Message)}";
        throw new CliException(string.Create(CultureInfo.InvariantCulture,
            $"rig {rig.Label} ({KeyFormat.Compact(rig.Key)}): {package} holds {data.Length} bytes under that key that are no rig with bones{detail} ({next})"));
    }

    /// <summary>Why there is no game folder, for the environment variable of this process (<see cref="NoGameFolder"/>).</summary>
    public static string NoGameFolderHere() =>
        NoGameFolder(Environment.GetEnvironmentVariable(GameInstallLocator.EnvironmentVariable));

    /// <summary>Why there is no game folder: "no game folder was found", or, when <paramref name="named"/> (the value of
    /// the environment variable) is a folder that is not a game folder, that folder (the search uses no other folder
    /// then).</summary>
    public static string NoGameFolder(string? named)
    {
        if (!string.IsNullOrWhiteSpace(named)
            && !File.Exists(Path.Combine(named, "Data", "Client", "ClientFullBuild0.package")))
        {
            return $"no game folder was found: {GameInstallLocator.EnvironmentVariable} names {named}, which has no Data/Client/ClientFullBuild0.package";
        }
        return "no game folder was found";
    }

    /// <summary>The data of the resource with the key in the package (the package must be valid), or null. An entry
    /// with no data gives null too: it is the record that removes a resource (see
    /// <see cref="FindInPackagesAsync"/>), so the package holds no clip or rig under the key.</summary>
    public static async Task<byte[]?> ReadFromPackageAsync(string path, ResourceKey key, CancellationToken ct)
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
    /// the command line names (<see cref="ListedPackage.AsGiven"/>) is read as it is: an empty entry there counts as no
    /// entry, and the search goes on. No legacy equivalent: s4pe reads one package.
    /// </summary>
    /// <exception cref="CliException">A package holds the key, and its data cannot be read.</exception>
    public static async Task<(string Package, byte[] Data)?> FindInPackagesAsync(IEnumerable<ListedPackage> packages,
        ResourceKey key, CliContext context, PackageSources sources)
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
