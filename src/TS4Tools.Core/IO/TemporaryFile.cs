// Source: legacy has no counterpart for the name: s4pi/Package/Package.cs lines 64-79 (Save) writes to
//   Path.GetTempFileName() in the system folder and copies back. TS4Tools writes beside the output and renames, so that
//   a failure never destroys the output, and the rename needs the same folder.

namespace TS4Tools.IO;

/// <summary>
/// The name of a temporary file beside an output: in the same folder, so that the rename into place stays on one file
/// system, and short, so that it fits beside any name that the file system takes.
/// </summary>
/// <remarks>
/// The name was <c>&lt;output&gt;.tmp-xxxxxxxx</c> before. That name is 13 bytes longer than the output, so an output name
/// of 243 to 255 bytes (an S4S name can have 255) could not be written. The new name has 22 bytes and does not depend
/// on the output name. A run that is killed can leave such a file in the folder of the output.
/// </remarks>
public static class TemporaryFile
{
    /// <summary>The start of each temporary name.</summary>
    public const string Prefix = ".ts4tools-";

    /// <summary>The end of each temporary name.</summary>
    public const string Extension = ".tmp";

    /// <summary>The pattern of <see cref="Directory.GetFiles(string, string)"/> that finds the temporary files of a folder.</summary>
    public const string SearchPattern = Prefix + "*" + Extension;

    /// <summary>
    /// A new temporary name in the folder of <paramref name="path"/>: <c>.ts4tools-xxxxxxxx.tmp</c> with 8 random hex
    /// digits. The file does not exist yet: create it with <see cref="FileMode.CreateNew"/>.
    /// </summary>
    /// <param name="path">The output, or any path in the folder.</param>
    /// <returns>The full path of the temporary name.</returns>
    public static string Beside(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string folder = Path.GetDirectoryName(Path.GetFullPath(path)) ?? Path.GetPathRoot(Path.GetFullPath(path))!;
        return Path.Combine(folder, Prefix + Guid.NewGuid().ToString("N")[..8] + Extension);
    }
}
