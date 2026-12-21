// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and opens one package at a time, so it
// never reads a folder of resource files. The rule here is the one that 'simdata check' and 'asm' share for a folder
// that is given as a path (GitHub issues 295 and 320).

using TS4Tools.Package;

namespace TS4Tools.Cli;

/// <summary>
/// The rule for a folder that a command reads as an unpack folder: a folder with a <c>resources</c> folder, or a
/// folder in which a file name holds a resource key. A folder of packages (a Mods folder) is no unpack folder. Without
/// the rule, such a folder gives "Checked 0" and exit code 0, which reads as a check that found nothing. The command
/// walks the files of the folder itself and tells this class what it found.
/// </summary>
internal static class UnpackFolder
{
    /// <summary>The count of package files stops at this number: the message needs no exact count of a large tree.</summary>
    internal const int MaxCountedPackageFiles = 1000;

    /// <summary>The count of package files looks at this many files and folders at most (a home folder given by mistake).</summary>
    internal const int MaxCountedEntries = 100_000;

    /// <summary>The look for files with key names in the subfolders looks at this many subfolders at most.</summary>
    internal const int MaxLookedSubfolders = 1000;

    private enum CountedEntry
    {
        Other,
        Package,
        Folder,
        FolderLink,
    }

    /// <summary>
    /// The folder whose files are the resources: <c>&lt;path&gt;/resources</c> when it exists, else
    /// <paramref name="path"/> itself. <paramref name="hasResourcesFolder"/> tells which.
    /// </summary>
    public static string ResourceFolder(string path, out bool hasResourcesFolder)
    {
        string resources = Path.Combine(path, PackageManifest.ResourcesDirectory);
        hasResourcesFolder = Directory.Exists(resources);
        return hasResourcesFolder ? resources : path;
    }

    /// <summary>
    /// The resource key of a file name in the <c>_</c> form of <c>unpack</c> or in the form of a Sims 4 Studio
    /// export, or null. A command that uses the rule reads its files by this key, so that the rule accepts no name
    /// form that the command does not read.
    /// </summary>
    public static ResourceKey? KeyOf(string fileName) => KeyOf(fileName, out _);

    /// <summary>
    /// As <see cref="KeyOf(string)"/>, with the number that the name gives a second or later file of one key
    /// (<c>.1</c>, <c>.2</c>), or 0.
    /// </summary>
    public static ResourceKey? KeyOf(string fileName, out int duplicateIndex) =>
        KeyFormat.TryParseFileName(fileName, out var key, out duplicateIndex) || S4sName.TryParse(fileName, out key, out duplicateIndex) ? key : null;

    /// <summary>True when a file name holds a resource key (<see cref="KeyOf"/>).</summary>
    public static bool HoldsKey(string fileName) => KeyOf(fileName) is not null;

    /// <summary>
    /// The text of the error for a folder that is no unpack folder: what the folder holds and what to give. It
    /// counts the package files of the tree (<see cref="CountPackageFiles"/>), and it says so when subfolders hold
    /// files with key names, as the root folder of a Sims 4 Studio export does (<see cref="CountKeySubfolders"/>).
    /// The text has no path: the caller puts the path in front of it. The text holds the name of a subfolder as it
    /// is on the disk, so the caller gives the text the form of a message (<c>MessageText.Printable</c>) before it
    /// prints it: a name with a line end or an escape sequence must not break the line or draw on the terminal.
    /// </summary>
    public static string NoUnpackFolderError(string path, CancellationToken cancellationToken)
    {
        var (packageFiles, all) = CountPackageFiles(path, cancellationToken);
        string text = "the folder is no unpack folder: no file name in it holds a resource key. " + (packageFiles > 0
            ? $"It holds {packageFiles}{(all ? "" : " or more")} package file(s), its subfolders included: give each package as a path"
            : "Give a package, an unpack folder, or a file whose name is a key"
                + (all ? "" : ". The search for package files did not read all of the folder: it stops at a limit, and it leaves out a link to a folder, a folder below the fifth level and a folder that it cannot read"));
        var (subfolders, first, allSubfolders) = CountKeySubfolders(path, cancellationToken);
        if (subfolders > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture,
                $". {subfolders}{(allSubfolders ? "" : " or more")} subfolder(s) hold files whose names are keys, as the folders of a Sims 4 Studio export do (for example '{first}'): give each such subfolder as a path");
        }

        return text;
    }

    /// <summary>
    /// The text of the warning for a folder that is read as an unpack folder by its files (their names, or for
    /// <c>asm</c> also their content) and that also holds package files, or null when it holds none. The command
    /// reads no package of such a folder, so a Mods folder with one stray file with a key name would be checked for
    /// that file only, with no word about the packages.
    /// The count is of the tree, as in the error, because a Mods folder keeps most packages in subfolders. It runs
    /// only for a folder with no <c>resources</c> folder: a folder with one was made by <c>unpack</c>, and its
    /// resource files are in <c>resources</c>. A package beside <c>resources</c> is then the output of <c>pack</c>
    /// and no mistake, and the count does not walk the hundreds of thousands of files of an unpack of the game.
    /// The walk is bounded as <see cref="CountPackageFiles"/> says.
    /// The text has no path: the caller puts the path in front of it.
    /// </summary>
    public static string? PackageFilesNotReadWarning(string path, bool hasResourcesFolder, CancellationToken cancellationToken)
    {
        if (hasResourcesFolder)
            return null;
        var (packageFiles, all) = CountPackageFiles(path, cancellationToken);
        return packageFiles == 0
            ? null
            : $"the folder is read as an unpack folder, and its {packageFiles}{(all ? "" : " or more")} package file(s), its subfolders included, are not read: give each package as a path";
    }

    /// <summary>
    /// The number of package files in a folder and its subfolders, for the message about a folder with no resource
    /// file. A Mods folder keeps most packages in subfolders, and the game reads them 5 levels deep. The count goes by
    /// the name only and opens no file. <c>All</c> is false when the count can be too low: it stopped at
    /// <paramref name="maxPackageFiles"/> or after <paramref name="maxEntries"/> entries, it left out a folder
    /// below the fifth level or a link to a folder, or it could not read a folder or a link. The message then says
    /// "or more".
    /// The count does not go into a link to a folder, so a link back to a parent counts no file two times. The test
    /// is the target of the link and not the reparse point attribute, because a folder that a cloud service keeps
    /// (OneDrive) has that attribute too and is no link. (Not tested on such a folder.)
    /// The cancel test runs for each entry: the walk of a large tree with no package must end at Ctrl+C.
    /// The walk reads each folder with a <c>FileSystemEnumerable</c>: on Unix, a <c>FileSystemInfo</c> for each
    /// entry costs one more system call and an object for each file.
    /// </summary>
    internal static (int Count, bool All) CountPackageFiles(string path, CancellationToken cancellationToken,
        int maxEntries = MaxCountedEntries, int maxPackageFiles = MaxCountedPackageFiles)
    {
        const int MaxDepth = 5;
        int count = 0;
        int entries = 0;
        bool all = true;
        var folders = new Stack<(string Path, int Depth)>();
        folders.Push((path, 0));
        while (folders.TryPop(out var folder))
        {
            try
            {
                foreach (var (kind, entryPath) in Entries(folder.Path))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (++entries > maxEntries)
                        return (count, false);
                    switch (kind)
                    {
                        case CountedEntry.Package:
                            if (++count >= maxPackageFiles)
                                return (count, false);
                            break;
                        case CountedEntry.FolderLink:
                            all = false; // not entered, and it can lead to package files
                            break;
                        case CountedEntry.Folder when folder.Depth == MaxDepth:
                            all = false;
                            break;
                        case CountedEntry.Folder:
                            folders.Push((entryPath!, folder.Depth + 1));
                            break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The count is only a hint in an error message: it goes on with the other folders.
                all = false;
            }
        }

        return (count, all);
    }

    /// <summary>
    /// The number of direct subfolders of <paramref name="path"/> that hold a file whose name holds a key
    /// (<see cref="HoldsKey"/>), and the name of the first one in name order. The root folder of a Sims 4 Studio export holds
    /// only such subfolders, one for each type. The look reads one level only, stops in each subfolder at the first
    /// such file, and looks at <paramref name="maxEntries"/> entries and <paramref name="maxSubfolders"/> subfolders at
    /// most. <c>All</c> is false when it stopped at a limit or could not read a folder. It does not go into a link to
    /// a folder, as <see cref="CountPackageFiles"/> does not. It is only a hint, so a folder that it cannot read does
    /// not stop it.
    /// </summary>
    internal static (int Count, string? First, bool All) CountKeySubfolders(string path, CancellationToken cancellationToken,
        int maxEntries = MaxCountedEntries, int maxSubfolders = MaxLookedSubfolders)
    {
        var subfolders = new List<string>();
        int entries = 0;
        bool all = true;
        try
        {
            foreach (var (kind, entryPath) in Entries(path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (++entries > maxEntries || subfolders.Count >= maxSubfolders)
                {
                    all = false;
                    break;
                }
                if (kind == CountedEntry.Folder)
                    subfolders.Add(entryPath!);
                else if (kind == CountedEntry.FolderLink)
                    all = false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            all = false;
        }

        int count = 0;
        string? first = null;
        foreach (var subfolder in subfolders.Order(StringComparer.Ordinal))
        {
            try
            {
                var names = new System.IO.Enumeration.FileSystemEnumerable<string>(subfolder,
                    static (ref System.IO.Enumeration.FileSystemEntry entry) => entry.FileName.ToString(),
                    new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 })
                {
                    ShouldIncludePredicate = static (ref System.IO.Enumeration.FileSystemEntry entry) => !entry.IsDirectory,
                };
                foreach (var name in names)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (++entries > maxEntries)
                        return (count, first, false);
                    if (HoldsKey(name))
                    {
                        count++;
                        first ??= Path.GetFileName(subfolder);
                        break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                all = false;
            }
        }

        return (count, first, all);
    }

    /// <summary>The entries of one folder, each with its kind. No option skips what cannot be read: such a folder throws.</summary>
    private static System.IO.Enumeration.FileSystemEnumerable<(CountedEntry Kind, string? Path)> Entries(string folder) =>
        new(folder, ClassifyCountedEntry, new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 });

    private static (CountedEntry Kind, string? Path) ClassifyCountedEntry(ref System.IO.Enumeration.FileSystemEntry entry)
    {
        if (!entry.IsDirectory)
            return (entry.FileName.EndsWith(".package", StringComparison.OrdinalIgnoreCase) ? CountedEntry.Package : CountedEntry.Other, null);
        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0 && entry.ToFileSystemInfo().LinkTarget is not null)
            return (CountedEntry.FolderLink, null);
        return (CountedEntry.Folder, entry.ToFullPath());
    }
}
