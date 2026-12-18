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
    /// <remarks>
    /// Two more numbers in <c>tests/TS4Tools.Core.Tests/FileIdentityTests.cs</c> depend on the same limit, and a
    /// change of the limit needs a look at them too: a path with 30 links, which is below the limit on each system
    /// (<c>CanonicalPath_TooManyLinks_GivesThePathAsGiven</c>), and a chain of 45 links, which is above it
    /// (<c>CreateLongLinkChain</c>).
    /// </remarks>
    private const int LinksOverTheLimit = 41;

    /// <summary>Creates a folder link, or skips the test when the system does not allow it.</summary>
    /// <param name="link">The path of the new link.</param>
    /// <param name="target">The target of the link, as the link stores it. A relative target stays relative.</param>
    public static void CreateFolderLinkOrSkip(string link, string target) =>
        SkipUnlessCreated(LinkRefusal(() => Directory.CreateSymbolicLink(link, target)));

    /// <summary>Creates a file link, or skips the test when the system does not allow it.</summary>
    /// <param name="link">The path of the new link.</param>
    /// <param name="target">The target of the link, as the link stores it. A relative target stays relative.</param>
    public static void CreateFileLinkOrSkip(string link, string target) =>
        SkipUnlessCreated(LinkRefusal(() => File.CreateSymbolicLink(link, target)));

    /// <summary>
    /// Creates a folder link, for a test that must continue without the link and not skip. False when the system
    /// does not allow it.
    /// </summary>
    /// <param name="link">The path of the new link.</param>
    /// <param name="target">The target of the link, as the link stores it. A relative target stays relative.</param>
    public static bool TryCreateFolderLink(string link, string target) =>
        LinkRefusal(() => Directory.CreateSymbolicLink(link, target)) is null;

    /// <summary>
    /// Runs <paramref name="create"/>. Returns null when it made the link, and the text of the exception when the
    /// system does not allow the link. This is the one place that decides which exceptions mean that.
    /// </summary>
    private static string? LinkRefusal(Action create)
    {
        try
        {
            create();
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return ex.Message;
        }
    }

    /// <summary>Skips the test when <paramref name="refusal"/> is the text of a refused link.</summary>
    private static void SkipUnlessCreated(string? refusal) =>
        Assert.SkipWhen(refusal is not null, $"symbolic links not supported here: {refusal}");

    /// <summary>
    /// Skips the test when <paramref name="folder"/> can still be listed. The caller removes the read permission
    /// first. A process that runs as root can list the folder anyway, and the test skips.
    /// </summary>
    /// <remarks>
    /// Only <see cref="UnauthorizedAccessException"/> counts as "cannot be listed". Linux and macOS give it for a
    /// folder without read permission. Each other exception fails the test, so a system that refuses the listing in
    /// another way shows up as a failure.
    /// </remarks>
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
    /// <paramref name="linkName"/> <see cref="LinksOverTheLimit"/> times, then <paramref name="tail"/>. The caller makes the folder link
    /// <paramref name="linkName"/> in <paramref name="root"/> that points back to <paramref name="root"/>.
    /// </summary>
    /// <param name="root">The folder that holds the link.</param>
    /// <param name="linkName">The name of the link.</param>
    /// <param name="tail">The names after the last link.</param>
    public static string PathOverLinkLimit(string root, string linkName, params string[] tail) =>
        Path.Join([root, .. Enumerable.Repeat(linkName, LinksOverTheLimit), .. tail]);

    /// <summary>
    /// <paramref name="name"/> in <paramref name="folder"/>, after a check that the file system takes it: a test of a
    /// long file name (255 bytes) skips on a file system with a shorter limit (eCryptfs: 143 bytes) or a path that is
    /// too long. The file is created and removed again.
    /// </summary>
    public static string LongNameOrSkip(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        try
        {
            using (File.Create(path))
            {
            }
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"the file system does not take a file name of {name.Length} characters here: {ex.GetType().Name}");
        }
        return path;
    }
}
