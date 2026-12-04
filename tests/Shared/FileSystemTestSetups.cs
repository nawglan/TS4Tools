using Xunit;

namespace TS4Tools.TestShared;

/// <summary>
/// Test setups that touch the file system: a symbolic link, a folder that cannot be listed, and a path with more
/// links than the walk follows. One copy, linked into the Core, CLI and UI tests (GitHub issue 216).
/// </summary>
internal static class FileSystemTestSetups
{
    /// <summary>
    /// The number of links in <see cref="PathOverLinkLimit"/>. It must stay above the limit of the walk, which is
    /// <c>PathCanonicalizer.MaxLinks</c> in <c>src/TS4Tools.Core/Package/FileIdentity.cs</c>: 40, and 32 on macOS.
    /// The production constant is private, so a change of it needs a change here.
    /// </summary>
    private const int LinksOverTheLimit = 41;

    /// <summary>Creates a folder link, or skips the test when the system does not allow it.</summary>
    /// <param name="link">The path of the new link.</param>
    /// <param name="target">The target of the link, as the link stores it. A relative target stays relative.</param>
    public static void CreateFolderLinkOrSkip(string link, string target) =>
        CreateLinkOrSkip(() => Directory.CreateSymbolicLink(link, target));

    /// <summary>Creates a file link, or skips the test when the system does not allow it.</summary>
    /// <param name="link">The path of the new link.</param>
    /// <param name="target">The target of the link, as the link stores it. A relative target stays relative.</param>
    public static void CreateFileLinkOrSkip(string link, string target) =>
        CreateLinkOrSkip(() => File.CreateSymbolicLink(link, target));

    /// <summary>Runs <paramref name="create"/>, and skips the test when the system does not allow the link.</summary>
    private static void CreateLinkOrSkip(Action create)
    {
        try
        {
            create();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip($"symbolic links not supported here: {ex.Message}");
        }
    }

    /// <summary>
    /// Skips the test when <paramref name="folder"/> can still be listed. The caller removes the read permission
    /// first. A process that runs as root can list the folder anyway, and the test skips.
    /// </summary>
    /// <param name="folder">The folder that the test made unlistable.</param>
    public static void SkipUnlessUnlistable(string folder)
    {
        bool canList;
        try { _ = Directory.EnumerateFileSystemEntries(folder).Any(); canList = true; }
        catch (UnauthorizedAccessException) { canList = false; }
        Assert.SkipWhen(canList, "the folder can still be listed (running as root?)");
    }

    /// <summary>
    /// Builds a path with more links than the walk follows. The path is <paramref name="root"/>, then
    /// <paramref name="linkName"/> 41 times, then <paramref name="tail"/>. The caller makes the folder link
    /// <paramref name="linkName"/> in <paramref name="root"/> that points back to <paramref name="root"/>.
    /// </summary>
    /// <param name="root">The folder that holds the link.</param>
    /// <param name="linkName">The name of the link.</param>
    /// <param name="tail">The names after the last link.</param>
    public static string PathOverLinkLimit(string root, string linkName, params string[] tail) =>
        Path.Join([root, .. Enumerable.Repeat(linkName, LinksOverTheLimit), .. tail]);
}
