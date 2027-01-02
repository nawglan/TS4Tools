// Source: legacy_references/TS4MorphMaker/src/Form1.cs lines 290-321 (GetTS4Rig: the file name of the rig of a
// species and an age) and lines 323-357 (SelectRig: which of those rigs a species and an age use), with the list of
// rigs of the bone delta tab at lines 187-199.
//
// MorphMaker reads its rigs from .grannyrig files that it ships. TS4Tools ships no game data (DECISIONS.md D-0027), so
// this class gives the name of the game rig that each file is a copy of, and FindAsync loads that rig from the game.
// Each file was compared with the rigs of the game of December 2026 (game version 1.130.87.1020) by the positions and
// orientations of its bones: S4_Adult -> auRig, S4_Child -> cuRig, S4_Toddler -> puRig, S4_Infant -> iuRig,
// S4_AdultCat -> acRig, S4_AdultDog -> adRig, S4_AdultLittleDog -> alRig, S4_AdultHorse -> ahRig, S4_ChildCat ->
// ccRig, S4_ChildDog -> cdRig, S4_ChildHorse -> chRig, S4_AdultFox -> axRig and S4_Werewolf -> suRig. The fox and the
// werewolf files have the same bytes as the game rig; each other file has the same bones as its game rig and is
// nearer to it than to any other game rig, with small differences in some values (an older game version).
//
// Planned differences from legacy:
// - The species are the ones of the game (TS4Tools.Wrappers.Species). MorphMaker has its own enum, in which 4 is
//   LittleDog (the game's SmallDog) and 5 is Werewolf, where the game has Fox. A werewolf is a human with the
//   werewolf flag here. GetTS4Rig gives the werewolf rig for it (line 299-302), and SelectRig the human rig of the
//   age; this class gives the werewolf rig, because it is the one with the bones of a werewolf.
// - MorphMaker ships the fox rig and has no species for it. Fox gives axRig here, for every age, as foxes have one
//   age in the game.
// - SelectRig compares the age with one value. This class takes AgeGenderFlags with exactly one age bit (gender bits
//   do not matter), because a set of ages has no one rig, and refuses Species.Invalid, which SelectRig gives the human
//   rig.

using TS4Tools.FileTable;
using TS4Tools.Morphs.FileTable;
using TS4Tools.Morphs.Meshes;
using TS4Tools.Package;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Morphs.Rigs;

/// <summary>
/// The rig that TS4 MorphMaker uses for a species and an age, and a way to load it from the game.
/// </summary>
/// <remarks>
/// The morph builders take the rig from the caller (DECISIONS.md D-0027); this class is a help to find it.
/// </remarks>
public static class MorphRigs
{
    private const AgeGenderFlags AgeMask = AgeGenderFlags.Baby | AgeGenderFlags.Toddler | AgeGenderFlags.Child |
        AgeGenderFlags.Teen | AgeGenderFlags.YoungAdult | AgeGenderFlags.Adult | AgeGenderFlags.Elder |
        AgeGenderFlags.Infant;

    private const AgeGenderFlags KnownFlags = AgeMask | AgeGenderFlags.Male | AgeGenderFlags.Female;

    /// <summary>
    /// The name of the game rig for a species and an age, for example <c>auRig</c> for an adult human.
    /// </summary>
    /// <param name="species">The species.</param>
    /// <param name="ageGender">Exactly one age, with or without gender flags.</param>
    /// <param name="werewolf">True for a werewolf: a human of age teen, young adult, adult or elder.</param>
    /// <returns>
    /// Human: <c>iuRig</c> (infant), <c>puRig</c> (toddler), <c>cuRig</c> (child), else <c>auRig</c> (also for a baby,
    /// as in MorphMaker); a werewolf <c>suRig</c>. Dog: <c>cdRig</c> (child), else <c>adRig</c>. Small dog:
    /// <c>cdRig</c> (child, the rig of a puppy), else <c>alRig</c>. Cat: <c>ccRig</c> (child), else <c>acRig</c>.
    /// Horse: <c>chRig</c> (child), else <c>ahRig</c>. Fox: <c>axRig</c>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="species"/> is <see cref="Species.Invalid"/> or no
    /// value of the enum, or <paramref name="ageGender"/> has a flag that is no value of the enum.</exception>
    /// <exception cref="ArgumentException"><paramref name="ageGender"/> has no age or more than one, or
    /// <paramref name="werewolf"/> is true for another species than a human or for an age below teen.</exception>
    // Source: Form1.cs lines 323-357 (SelectRig) and 299-302 (the werewolf rig)
    public static string GetRigName(Species species, AgeGenderFlags ageGender, bool werewolf = false)
    {
        if (species == Species.Invalid || !Enum.IsDefined(species))
            throw new ArgumentOutOfRangeException(nameof(species), MessageText.Format($"The species {(uint)species} has no rig. The species with a rig are Human, Dog, Cat, SmallDog, Fox and Horse."));
        if ((ageGender & ~KnownFlags) != 0)
        {
            uint flags = (uint)ageGender;
            throw new ArgumentOutOfRangeException(nameof(ageGender),
                MessageText.Format($"0x{flags:X8} has flags that are no value of AgeGenderFlags."));
        }
        var age = ageGender & AgeMask;
        if (age == 0 || ((uint)age & ((uint)age - 1)) != 0)
        {
            uint flags = (uint)ageGender;
            throw MessageText.ArgumentError(
                $"0x{flags:X8} must have exactly one age flag, because each age has its own rig.", nameof(ageGender));
        }

        if (werewolf)
        {
            if (species != Species.Human)
                throw new ArgumentException("Only a human can be a werewolf.", nameof(werewolf));
            if (age is not (AgeGenderFlags.Teen or AgeGenderFlags.YoungAdult or AgeGenderFlags.Adult or AgeGenderFlags.Elder))
                throw new ArgumentException("A werewolf is a teen, a young adult, an adult or an elder.", nameof(werewolf));
            return "suRig";
        }

        bool child = age == AgeGenderFlags.Child;
        return species switch
        {
            Species.Cat => child ? "ccRig" : "acRig",
            Species.Dog => child ? "cdRig" : "adRig",
            Species.SmallDog => child ? "cdRig" : "alRig",
            Species.Horse => child ? "chRig" : "ahRig",
            Species.Fox => "axRig",
            _ => age switch
            {
                AgeGenderFlags.Infant => "iuRig",
                AgeGenderFlags.Toddler => "puRig",
                AgeGenderFlags.Child => "cuRig",
                _ => "auRig",
            },
        };
    }

    /// <summary>
    /// The key of a game rig: type 0x8EAF13DE, group 0, and the FNV-64 hash of the name in lower case as the
    /// instance, as the game stores its rigs.
    /// </summary>
    /// <param name="rigName">The rig name, for example <c>auRig</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rigName"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="rigName"/> is empty or only white space.</exception>
    public static ResourceKey GetRigKey(string rigName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rigName);
        return new ResourceKey(RigResource.TypeId, 0, FnvHash.Fnv64Lower(rigName));
    }

    /// <summary>
    /// Loads the rig of a species and an age (<see cref="GetRigName"/>) from the game. See
    /// <see cref="FindAsync(string, string?, Action{string, Exception}?, CancellationToken)"/>. The search runs on the
    /// thread pool.
    /// </summary>
    /// <param name="species">The species.</param>
    /// <param name="ageGender">Exactly one age, with or without gender flags.</param>
    /// <param name="werewolf">True for a werewolf.</param>
    /// <param name="gameFolder">The game folder, or null to find the game install.</param>
    /// <param name="onUnreadable">Gets each folder or package that cannot be read and is skipped, with the error; or
    /// null. The callback runs on a thread of the thread pool.</param>
    /// <param name="cancellationToken">Cancels the search: the task is cancelled, also when the token was cancelled
    /// before the call. A search with a cancelled token never answers null.</param>
    /// <returns>The rig, or null when the game has no such rig (see the other overload).</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="species"/> or <paramref name="ageGender"/> has a
    /// value that <see cref="GetRigName"/> refuses. This check and the next one run before the task starts.</exception>
    /// <exception cref="ArgumentException"><paramref name="ageGender"/> or <paramref name="werewolf"/> has a value
    /// that <see cref="GetRigName"/> refuses.</exception>
    /// <exception cref="DirectoryNotFoundException">There is no game folder. This exception and the next three come
    /// through the task, see the other overload.</exception>
    /// <exception cref="InvalidDataException">A package holds the rig and its data cannot be read.</exception>
    /// <exception cref="ResourceFormatException">The data that was found is no rig with bones.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static Task<RigResource?> FindAsync(Species species, AgeGenderFlags ageGender, bool werewolf = false,
        string? gameFolder = null, Action<string, Exception>? onUnreadable = null,
        CancellationToken cancellationToken = default) =>
        FindAsync(GetRigName(species, ageGender, werewolf), gameFolder, onUnreadable, cancellationToken);

    // No legacy equivalent. GameInstallLocator.Find uses no other folder when the variable names one, so the message
    // says that the folder of the variable is the problem. The CLI does not use this text: its commands say it with
    // PackageSearch.NoGameFolder, in the form of their other messages.
    internal static string NoGameInstall(string? named) => string.IsNullOrWhiteSpace(named)
        ? MessageText.Format($"No game install was found. Give the game folder, or set {GameInstallLocator.EnvironmentVariable}.")
        : MessageText.Format($"No game install was found: {GameInstallLocator.EnvironmentVariable} names {named}, which is no game folder (it has no Data/Client/ClientFullBuild0.package). Correct the variable, or give the game folder.");

    /// <summary>
    /// Loads a game rig by its name from the packages below a game folder, in the order of the game: the copy of a
    /// delta build (<c>*DeltaBuild*.package</c>) wins over the copy of a full build, as for <c>ts4tools blender</c>.
    /// The packages are opened read-only. The search runs on the thread pool.
    /// </summary>
    /// <param name="rigName">The rig name, for example <c>auRig</c>.</param>
    /// <param name="gameFolder">The game folder, or null to find the game install (<see cref="GameInstallLocator"/>:
    /// the variable <c>TS4TOOLS_GAME_DIR</c>, then Steam, the EA app and the default folders).</param>
    /// <param name="onUnreadable">Gets each folder or package that cannot be read and is skipped, with the error; or
    /// null. A package that is not a valid package is skipped too. A skipped package can hold the newer copy of the
    /// rig, and the search then gives the older copy of a later package: give this callback to learn of each skip, as
    /// <c>ts4tools blender</c> does with its warning lines. The callback runs on a thread of the thread pool.</param>
    /// <param name="cancellationToken">Cancels the search: the task is cancelled, also when the token was cancelled
    /// before the call. A search with a cancelled token never answers null: it gives the cancelled task, or the rig
    /// when it read the rig before it saw the token.</param>
    /// <returns>The rig, or null when no package below the folder holds it, or when the first package that has an
    /// entry for it has an empty one: a delta build removes a resource of the game with such an entry.</returns>
    /// <exception cref="ArgumentException"><paramref name="rigName"/> is null, empty or only white space. This check
    /// runs before the task starts. The other exceptions come through the task.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="gameFolder"/> is not a folder, or it is null and
    /// no game install was found.</exception>
    /// <exception cref="InvalidDataException">A package holds the rig and its data cannot be read. The search stops,
    /// because a later package holds an older copy.</exception>
    /// <exception cref="ResourceFormatException">The data that was found is no rig with bones.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static Task<RigResource?> FindAsync(string rigName, string? gameFolder = null,
        Action<string, Exception>? onUnreadable = null, CancellationToken cancellationToken = default)
        => FindInAsync(rigName,
            () => GameRoots(gameFolder, GameInstallLocator.Find, Environment.GetEnvironmentVariable),
            onUnreadable, cancellationToken);

    /// <summary>
    /// The search of <see cref="FindAsync(string, string?, Action{string, Exception}?, CancellationToken)"/> below
    /// the folders that <paramref name="roots"/> gives. A test gives its own folders, and sees the thread that asks
    /// for them.
    /// </summary>
    internal static Task<RigResource?> FindInAsync(string rigName, Func<IReadOnlyList<string>> roots,
        Action<string, Exception>? onUnreadable, CancellationToken cancellationToken)
    {
        // The argument check runs before the task starts, as in the builders. The search runs on the thread pool, as
        // their work does: it looks for the game install and lists every folder below it before the first package
        // is opened, and a caller on a user interface thread must not wait for that. A token that is cancelled
        // before the start gives a cancelled task.
        var key = GetRigKey(rigName);
        return Task.Run(() => SearchAsync(rigName, key, roots, onUnreadable, cancellationToken), cancellationToken);
    }

    /// <summary>The folders to search: the game folder of the caller, or the roots of the game install.</summary>
    /// <param name="gameFolder">The game folder of the caller, or null.</param>
    /// <param name="locate">Finds the game install (<see cref="GameInstallLocator.Find()"/>).</param>
    /// <param name="environment">Reads an environment variable, for the message when no install is found.</param>
    /// <exception cref="DirectoryNotFoundException">There is no game folder.</exception>
    internal static IReadOnlyList<string> GameRoots(string? gameFolder, Func<GameInstall?> locate,
        Func<string, string?> environment)
    {
        if (gameFolder is not null)
        {
            if (!Directory.Exists(gameFolder))
            {
                throw new DirectoryNotFoundException(File.Exists(gameFolder)
                    ? MessageText.Format($"The game folder {gameFolder} is a file. Give the folder that holds Data and Delta.")
                    : MessageText.Format($"The game folder {gameFolder} does not exist."));
            }
            return [gameFolder];
        }

        var install = locate() ?? throw new DirectoryNotFoundException(NoGameInstall(
            environment(GameInstallLocator.EnvironmentVariable)));
        return install.Roots;
    }

    private static async Task<RigResource?> SearchAsync(string rigName, ResourceKey key,
        Func<IReadOnlyList<string>> roots, Action<string, Exception>? onUnreadable, CancellationToken cancellationToken)
    {
        var rig = await FirstCopyAsync(rigName, key, roots, onUnreadable, cancellationToken).ConfigureAwait(false);

        // This is the one place that answers "the game has no such rig", for each way in which the search ends with
        // no rig. A search that was cancelled did not read every package, so it must not give that answer: the token
        // is checked here, after the list of the folders and after the last package, whatever the place where the
        // cancel came.
        if (rig is null)
            cancellationToken.ThrowIfCancellationRequested();
        return rig;
    }

    /// <summary>The rig of the first package that has an entry for it, or null when no package has one or when that
    /// entry is empty.</summary>
    private static async Task<RigResource?> FirstCopyAsync(string rigName, ResourceKey key,
        Func<IReadOnlyList<string>> roots, Action<string, Exception>? onUnreadable, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var packages = GamePackages.InGameOrder(roots().SelectMany(root => GamePackages.Below(root, onUnreadable)));
        foreach (var file in packages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DbpfPackage package;
            try
            {
                package = await DbpfPackage.OpenAsync(file, readWrite: false, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is PackageFormatException or IOException or UnauthorizedAccessException)
            {
                onUnreadable?.Invoke(file, ex);
                continue;
            }

            await using (package.ConfigureAwait(false))
            {
                if (package.Find(key) is not { } entry)
                    continue;
                ReadOnlyMemory<byte> data;
                try
                {
                    data = await package.GetResourceDataAsync(entry, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PackageFormatException
                                               or InvalidDataException)
                {
                    throw new InvalidDataException(MessageText.Format(
                        $"{file} holds the rig {MessageText.Quote(rigName)}, and its data cannot be read: {ex.Message} (a later package holds an older copy, so the search stops: repair or replace the file)"), ex);
                }
                return ReadRig(file, rigName, key, data);
            }
        }
        return null;
    }

    /// <summary>
    /// The rig that the data of the first entry for the key gives: null for no data, the rig for data that reads as a
    /// rig with bones (<see cref="TryReadRig"/>), and an error that names the file, the rig and the next step for all
    /// other data.
    /// </summary>
    /// <exception cref="ResourceFormatException">The data is no rig with bones.</exception>
    internal static RigResource? ReadRig(string file, string rigName, ResourceKey key, ReadOnlyMemory<byte> data)
    {
        // An entry with no data is the record with which a delta build removes a resource of the game
        // (Compressor.DeletedRecordCompressionType, see PackageWriter). The newest copy counts, as for the game, so
        // the rig does not exist, and the older copy of a later package is not the answer. No legacy equivalent: s4pi
        // and MorphMaker read one package and do not know the order of the game.
        if (data.IsEmpty)
            return null;

        if (TryReadRig(key, data.ToArray(), out var error) is { } rig)
            return rig;
        string message = error is null
            ? MessageText.Format($"{file} holds {data.Length} bytes under the key of the rig {MessageText.Quote(rigName)} that are no rig with bones (a later package holds an older copy, so the search stops: repair or replace the file)")
            : MessageText.Format($"{file} holds {data.Length} bytes under the key of the rig {MessageText.Quote(rigName)} that are no rig with bones: {error.Message} (a later package holds an older copy, so the search stops: repair or replace the file)");
        throw error is null ? new ResourceFormatException(message) : new ResourceFormatException(message, error);
    }

    /// <summary>
    /// The one rule of "the data is a rig with bones", for this class and for the <c>blender</c> and <c>morph</c>
    /// commands of the CLI, which give their own messages: the rig, or null with the error of the reader (or null when
    /// the reader gave none) for every other data.
    /// </summary>
    /// <remarks>
    /// The reader does one of two things with data that is no rig. Data that starts as the versions of a rig and then
    /// does not fit gives an error of the reader, which names no file. Other data is kept as raw Granny data, so that
    /// a package editor can still open and save it. No game rig has that form (RigFormat), and it has no bones. A bone
    /// delta in global space takes the rotations of the bones from the rig, and with no bone it uses no rotation and
    /// gives no error; an export of a clip with a rig of no bone gives a .blend with no bone. So both kinds, and a rig
    /// with no bone, are no rig with bones. No legacy equivalent: MorphMaker reads the .grannyrig files that it ships.
    /// </remarks>
    /// <param name="key">The key of the rig.</param>
    /// <param name="data">The data, which the rig keeps.</param>
    /// <param name="error">The error of the reader, or null.</param>
    internal static RigResource? TryReadRig(ResourceKey key, byte[] data, out ResourceFormatException? error)
    {
        error = null;
        try
        {
            var rig = new RigResource(key, data);
            if (rig.Format == RigFormat.Clear && rig.Bones.Count > 0)
                return rig;
        }
        catch (ResourceFormatException ex)
        {
            error = ex;
        }
        return null;
    }
}
