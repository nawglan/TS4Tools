using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// FileIdentity.Compare decides whether "save as" targets the open package. A string comparison (legacy s4pe
/// MainForm.cs FileSaveAs) misses links and gets case folding wrong on case-sensitive file systems.
/// </summary>
public sealed class FileIdentityTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ts4tools-fileid-" + Guid.NewGuid().ToString("N"));

    public FileIdentityTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best effort */ }
    }

    private string CreateFile(string name, string content = "x")
    {
        string path = Path.Combine(_dir, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Theory]
    [InlineData(@"\\server\share\x", true)]
    [InlineData("//server/share/x", true)]
    [InlineData(@"\\.\PhysicalDrive0", true)]
    [InlineData(@"\\?\C:\x", true)]
    [InlineData(@"\??\UNC\server\share", true)]
    [InlineData("/?/x", true)]
    [InlineData("/home/al", false)]
    [InlineData(@"C:\Users\al", false)]
    [InlineData(@"\Users\al", false)]
    [InlineData("al", false)]
    [InlineData("/", false)]
    [InlineData("", false)]
    public void IsNetworkOrDevicePath_JudgesTheText(string path, bool expected) =>
        FileIdentity.IsNetworkOrDevicePath(path).Should().Be(expected);

    [Fact]
    public void IdenticalPaths_AreSame()
    {
        string path = CreateFile("a.package");

        FileIdentity.Compare(path, path).Should().Be(FileMatch.Same);
    }

    [Fact]
    public void RelativeAndAbsolutePaths_AreSame()
    {
        string path = CreateFile("a.package");
        FileIdentity.Compare(Path.Combine(_dir, ".", "a.package"), path).Should().Be(FileMatch.Same);
        FileIdentity.Compare(Path.Combine(_dir, "sub", "..", "a.package"), path).Should().Be(FileMatch.Same);

        // A path relative to the working directory exists only when both are on the same volume (on Windows CI the
        // checkout is on D: and the temp folder on C:, where GetRelativePath returns the absolute path).
        string relative = Path.GetRelativePath(Environment.CurrentDirectory, path);
        if (!Path.IsPathRooted(relative))
            FileIdentity.Compare(relative, path).Should().Be(FileMatch.Same);
    }

    [Fact]
    public void DifferentFiles_AreNotSame()
    {
        string a = CreateFile("a.package");
        string b = CreateFile("b.package");

        FileIdentity.Compare(a, b).Should().Be(FileMatch.Different);
    }

    [Fact]
    public void SymbolicLinkToFile_IsSame()
    {
        string target = CreateFile("target.package");
        string link = Path.Combine(_dir, "link.package");
        FileSystemTestSetups.CreateFileLinkOrSkip(link, target);

        FileIdentity.Compare(link, target).Should().Be(FileMatch.Same);
        FileIdentity.Compare(target, link).Should().Be(FileMatch.Same);
    }

    [Fact]
    public void CaseSensitiveFileSystem_FilesDifferingOnlyByCase_AreNotSame()
    {
        string lower = CreateFile("case.package", "lower");
        string upper = Path.Combine(_dir, "CASE.package");
        File.WriteAllText(upper, "upper");
        // On a case-insensitive file system the second write replaced the first file's content.
        Assert.SkipWhen(File.ReadAllText(lower) == "upper", "temp directory is on a case-insensitive file system");

        FileIdentity.Compare(lower, upper).Should().Be(FileMatch.Different);
    }

    [Fact]
    public void CaseInsensitiveFileSystem_PathsDifferingOnlyByCase_AreSame()
    {
        string lower = CreateFile("fold.package", "lower");
        string upper = Path.Combine(_dir, "FOLD.package");
        Assert.SkipUnless(File.Exists(upper), "temp directory is on a case-sensitive file system");

        FileIdentity.Compare(lower, upper).Should().Be(FileMatch.Same);
    }

    [Fact]
    public void MissingFilesDifferingOnlyByCase_AreNotSame()
    {
        // Neither exists, so they cannot be shown to be one file.
        FileIdentity.Compare(Path.Combine(_dir, "none.package"), Path.Combine(_dir, "NONE.package"))
            .Should().Be(FileMatch.Different);
    }

    [Fact]
    public void CaseInsensitiveFileSystem_FolderDifferingOnlyByCase_IsSame()
    {
        // Same file name, folder spelled differently: the case-folding decision must look at the folder component.
        string folder = Path.Combine(_dir, "Mods");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "a.package");
        File.WriteAllText(path, "x");
        string otherSpelling = Path.Combine(_dir, "mods", "a.package");
        Assert.SkipUnless(File.Exists(otherSpelling), "temp directory is on a case-sensitive file system");

        FileIdentity.Compare(otherSpelling, path).Should().Be(FileMatch.Same);
    }

    [Fact]
    public void CaseSensitiveFileSystem_FoldersDifferingOnlyByCase_AreNotSame()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Mods"));
        string upper = Path.Combine(_dir, "Mods", "a.package");
        File.WriteAllText(upper, "upper");
        Directory.CreateDirectory(Path.Combine(_dir, "mods"));
        string lower = Path.Combine(_dir, "mods", "a.package");
        Assert.SkipWhen(File.Exists(lower) && File.ReadAllText(lower) == "upper",
            "temp directory is on a case-insensitive file system");
        File.WriteAllText(lower, "lower");

        FileIdentity.Compare(lower, upper).Should().Be(FileMatch.Different);
    }

    [Fact]
    public void CaseInsensitiveFileSystem_FolderAndFileDifferingOnlyByCase_AreSame()
    {
        string folder = Path.Combine(_dir, "Mods");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "A.package");
        File.WriteAllText(path, "x");
        string otherSpelling = Path.Combine(_dir, "mods", "a.package");
        Assert.SkipUnless(File.Exists(otherSpelling), "temp directory is on a case-sensitive file system");

        FileIdentity.Compare(otherSpelling, path).Should().Be(FileMatch.Same);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void UnlistableFolder_CaseOnlyDifference_IsUnknown()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        string folder = Path.Combine(_dir, "locked");
        Directory.CreateDirectory(folder);
        string upper = Path.Combine(folder, "A.package");
        string lower = Path.Combine(folder, "a.package");
        File.WriteAllText(upper, "upper");
        File.WriteAllText(lower, "lower");
        Assert.SkipWhen(File.ReadAllText(upper) == "lower", "temp directory is on a case-insensitive file system");

        // Search (execute) but no read permission: files can be opened, the folder cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            FileIdentity.Compare(upper, lower).Should().Be(FileMatch.Unknown);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // Compare is built on the canonical path, so a symbolic link in a parent folder is followed (issue 208).

    [Fact]
    public void Compare_LinkInParentFolder_IsSame()
    {
        string real = CreateFolder("real");
        string file = Path.Combine(real, "p.package");
        File.WriteAllText(file, "x");
        string link = Path.Combine(_dir, "link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, real);

        FileIdentity.Compare(Path.Combine(link, "p.package"), file).Should().Be(FileMatch.Same);
        FileIdentity.Compare(file, Path.Combine(link, "p.package")).Should().Be(FileMatch.Same);
    }

    [Fact]
    public void Compare_OtherFileThroughLinkInParentFolder_IsDifferent()
    {
        string real = CreateFolder("real");
        File.WriteAllText(Path.Combine(real, "p.package"), "p");
        string other = CreateFolder("other");
        File.WriteAllText(Path.Combine(other, "p.package"), "other");
        string link = Path.Combine(_dir, "link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, other);

        FileIdentity.Compare(Path.Combine(link, "p.package"), Path.Combine(real, "p.package"))
            .Should().Be(FileMatch.Different);
    }

    [Fact]
    public void Compare_MissingFileUnderFolderSpelledInAnotherCase_FollowsTheFileSystem()
    {
        CreateFolder("Mods");
        string a = Path.Combine(_dir, "Mods", "missing.package");
        string b = Path.Combine(_dir, "mods", "missing.package");

        // On a file system that folds case, both paths name one place in one folder, so a write to one reaches the
        // other. Otherwise "mods" does not exist.
        FileMatch expected = Directory.Exists(Path.Combine(_dir, "mods")) ? FileMatch.Same : FileMatch.Different;
        FileIdentity.Compare(a, b).Should().Be(expected);
    }

    [Fact]
    public void Compare_BrokenLinkAndItsMissingTarget_AreDifferent()
    {
        // 0.5.0 compared the missing final target of a broken link and returned Same. A broken link stays as given:
        // a write to it replaces the link and does not create the target.
        string missing = Path.Combine(_dir, "missing.package");
        string dangling = Path.Combine(_dir, "dangling.package");
        FileSystemTestSetups.CreateFileLinkOrSkip(dangling, missing);

        FileIdentity.Compare(dangling, missing).Should().Be(FileMatch.Different);
    }

    [Fact]
    public void CaseInsensitiveFileSystem_Compare_LinkUnderAnotherCase_FollowsTheSameLink()
    {
        CreateFolder("Mods");
        string real = CreateFolder("real");
        string file = Path.Combine(real, "p.package");
        File.WriteAllText(file, "p");
        File.WriteAllText(Path.Combine(real, "other.package"), "other");
        Assert.SkipUnless(Directory.Exists(Path.Combine(_dir, "MODS")), "temp directory is on a case-sensitive file system");
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "Mods", "Link"), Path.Combine("..", "real"));
        string upper = Path.Combine(_dir, "MODS", "LINK", "p.package");

        FileIdentity.Compare(Path.Combine(_dir, "Mods", "Link", "p.package"), upper).Should().Be(FileMatch.Same);
        FileIdentity.Compare(upper, file).Should().Be(FileMatch.Same);
        FileIdentity.Compare(upper, Path.Combine(real, "other.package")).Should().Be(FileMatch.Different);
    }

    [Fact]
    public void Compare_DifferentFileNames_ListsNoFolder()
    {
        // A pass that decides the letter case would list the parent of "\u00C9\u00E9" on every file system. Compare
        // must not run such a pass for paths that differ in more than letter case (review of PR 211).
        string folder = CreateFolder("\u00C9\u00E9");
        string a = Path.Combine(folder, "a.package");
        string b = Path.Combine(folder, "b.package");
        File.WriteAllText(a, "a");
        File.WriteAllText(b, "b");

        FileIdentity.CompareCounting(a, b, out int listings).Should().Be(FileMatch.Different);
        listings.Should().Be(0);
    }

    [Fact]
    public void Compare_CaseOnlyDifference_RunsTheFullPass()
    {
        SkipUnlessCaseSensitive();
        string folder = CreateFolder("Mix");
        File.WriteAllText(Path.Combine(folder, "File"), "upper");
        File.WriteAllText(Path.Combine(folder, "file"), "lower");

        // The probe of each name exists as a second entry, so the full pass lists "Mix" to decide.
        FileIdentity.CompareCounting(Path.Combine(folder, "File"), Path.Combine(folder, "file"), out int listings)
            .Should().Be(FileMatch.Different);
        listings.Should().Be(1);
    }

    [Fact]
    public void Compare_PathOverTheLinkLimit_IsUnknown()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the system limit of links in one lookup is the one of Linux and macOS");
        string root = FileIdentity.CanonicalPath(_dir);
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "Self"), root);
        string target = CreateFolder("Target");
        File.WriteAllText(Path.Combine(target, "p.package"), "x");

        // Each "Self" opens on its own, but the path has more of them than one lookup may follow.
        string over = FileSystemTestSetups.PathOverLinkLimit(_dir, "Self", "Target", "p.package");
        File.Exists(over).Should().BeFalse("the system also refuses more than its limit of links");

        FileIdentity.Compare(over, Path.Combine(target, "p.package")).Should().Be(FileMatch.Unknown);
    }

    [Fact]
    public void Compare_WindowsChainOverTheLinkLimit_IsUnknown()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "only Windows opens a chain of more than 40 links, and counts them one by one");
        string root = FileIdentity.CanonicalPath(_dir);
        string target = CreateFolder("Target");

        // L0 is a link to L1, and so on to L44, which is a link to Target. Each target is relative. Windows opens
        // the whole chain (its limit is 63 reparse points), but the walk follows one link at a time, and it counts
        // 45 links where the limit is 40.
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "L44"), "Target");
        for (int i = 43; i >= 0; i--)
            FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, $"L{i}"), $"L{i + 1}");
        // A file below the first link can only be found when Windows opens every link of the chain. A test of the
        // link itself is true also for a chain that Windows refuses, because it reads the link and does not follow it.
        File.WriteAllText(Path.Combine(target, "marker.txt"), "x");
        File.Exists(Path.Combine(root, "L0", "marker.txt")).Should().BeTrue("Windows opens the chain of 45 links");

        FileIdentity.Compare(Path.Combine(_dir, "L0"), target).Should().Be(FileMatch.Unknown);
    }

    [Fact]
    public void CompareCaseOnly_PathOverTheLinkLimit_IsUnknown()
    {
        string root = FileIdentity.CanonicalPath(_dir);
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "L"), root);

        // The walk gives up on both paths, so both results are the paths as given. Their texts differ only in the
        // letter case of the missing last name, and the results hold no names to pair.
        string over = FileSystemTestSetups.PathOverLinkLimit(_dir, "L");
        string upper = Path.Join(over, "File");
        string lower = Path.Join(over, "file");

        FileIdentity.CompareCaseOnly(upper, lower, new PathCanonicalizer()).Should().Be(FileMatch.Unknown);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void CanonicalPath_FolderWithoutSearchPermission_NameCountsAsMissing()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        string folder = CreateFolder("noexec");
        File.WriteAllText(Path.Combine(folder, "A.package"), "x");
        string link = Path.Combine(_dir, "Link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, Path.Combine("noexec", "A.package"));
        string root = FileIdentity.CanonicalPath(_dir);

        // Read but no search (execute) permission: the folder can be listed, but no name in it can be opened.
        File.SetUnixFileMode(folder, UnixFileMode.UserRead);
        try
        {
            bool canOpen = File.Exists(Path.Combine(folder, "A.package"));
            Assert.SkipWhen(canOpen, "the file can still be opened (running as root?)");

            // The name counts as missing, so it and the rest stay as given.
            FileIdentity.CanonicalPath(Path.Combine(folder, "A.package", "x"))
                .Should().Be(Path.Join(root, "noexec", "A.package", "x"));
            // A link whose target is in that folder is broken, as the system says.
            FileIdentity.CanonicalPath(link).Should().Be(Path.Join(root, "Link"));
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void UnlistableFolderAboveTheDifference_CaseOnlyDifference_IsDecided()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        string folder = CreateFolder("locked", "sub");
        string upper = Path.Combine(folder, "A.package");
        string lower = Path.Combine(folder, "a.package");
        File.WriteAllText(upper, "upper");
        File.WriteAllText(lower, "lower");
        Assert.SkipWhen(File.ReadAllText(upper) == "lower", "temp directory is on a case-insensitive file system");
        string locked = Path.Combine(_dir, "locked");
        // "Sub" next to "sub" makes the walk try to list "locked" to decide the spelling of "sub".
        CreateFolder("locked", "Sub");
        File.WriteAllText(Path.Combine(locked, "Sub", "A.package"), "other");
        // Two names whose probes ("ab.package", "AB.package") do not exist: the folder keeps case apart for them.
        File.WriteAllText(Path.Combine(locked, "Ab.package"), "Ab");
        File.WriteAllText(Path.Combine(locked, "aB.package"), "aB");

        // "locked" cannot be listed, so "sub" stays undecided. But the names that differ are in "sub", which can be
        // listed.
        File.SetUnixFileMode(locked, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(locked);

            FileIdentity.Compare(upper, lower).Should().Be(FileMatch.Different);

            // A name that differs in the folder that cannot be listed is Unknown.
            FileIdentity.Compare(Path.Combine(locked, "sub", "A.package"), Path.Combine(locked, "Sub", "A.package"))
                .Should().Be(FileMatch.Unknown);
            // Also when the file under one spelling does not exist: the folders above it still differ only in case.
            FileIdentity.Compare(Path.Combine(locked, "sub", "new.package"), Path.Combine(locked, "Sub", "new.package"))
                .Should().Be(FileMatch.Unknown);

            // The probes show that the folder keeps case apart for these names, so no listing is needed.
            FileIdentity.Compare(Path.Combine(locked, "Ab.package"), Path.Combine(locked, "aB.package"))
                .Should().Be(FileMatch.Different);
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // CanonicalPath gives one spelling per existing folder, so scan roots given twice are scanned once (issue 194).
    // The temp folder itself can sit behind a link (macOS /var -> /private/var), so expectations start from
    // CanonicalPath(_dir) and never from the raw text.

    private string CreateFolder(params string[] names)
    {
        string path = Path.Combine([_dir, .. names]);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void CanonicalPath_Null_Throws()
    {
        var act = () => FileIdentity.CanonicalPath(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void CanonicalPath_SameSpelling_ComesBack()
    {
        string folder = CreateFolder("Mods");
        string canonical = FileIdentity.CanonicalPath(folder);

        FileIdentity.CanonicalPath(canonical).Should().Be(canonical);
        canonical.Should().Be(Path.Combine(FileIdentity.CanonicalPath(_dir), "Mods"));
    }

    [Fact]
    public void CanonicalPath_DotsAndEndSeparator_AreRemoved()
    {
        string folder = CreateFolder("Mods");
        string expected = FileIdentity.CanonicalPath(folder);

        FileIdentity.CanonicalPath(folder + Path.DirectorySeparatorChar).Should().Be(expected);
        FileIdentity.CanonicalPath(Path.Combine(_dir, ".", "Mods")).Should().Be(expected);
        FileIdentity.CanonicalPath(Path.Combine(_dir, "Mods", "..", "Mods", ".")).Should().Be(expected);
    }

    [Fact]
    public void CanonicalPath_RelativePath_IsResolved()
    {
        string folder = CreateFolder("Mods");

        // Only on the same volume (Windows CI: checkout on D:, temp folder on C:).
        string relative = Path.GetRelativePath(Environment.CurrentDirectory, folder);
        Assert.SkipWhen(Path.IsPathRooted(relative), "temp folder is on another volume than the working directory");

        FileIdentity.CanonicalPath(relative).Should().Be(FileIdentity.CanonicalPath(folder));
    }

    [Fact]
    public void CanonicalPath_FileSystemRoot_StaysRoot()
    {
        string root = Path.GetPathRoot(Path.GetFullPath(_dir))!;

        string canonical = FileIdentity.CanonicalPath(root);

        canonical.Should().BeEquivalentTo(root);
        Path.GetPathRoot(canonical).Should().Be(canonical);
    }

    [Fact]
    public void CanonicalPath_MissingTail_IsKeptAsGiven()
    {
        string folder = CreateFolder("Mods");

        string result = FileIdentity.CanonicalPath(Path.Combine(folder, "NoSuch", "deeper", "x.package"));

        result.Should().Be(Path.Combine(FileIdentity.CanonicalPath(folder), "NoSuch", "deeper", "x.package"));
    }

    [Fact]
    public void CanonicalPath_NameWithPatternCharacters_IsNotAPattern()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows names cannot hold '*' or '?'");
        CreateFolder("abc");
        CreateFolder("a?c");
        string root = FileIdentity.CanonicalPath(_dir);

        FileIdentity.CanonicalPath(Path.Combine(_dir, "a*c")).Should().Be(Path.Combine(root, "a*c"));
        FileIdentity.CanonicalPath(Path.Combine(_dir, "a?c")).Should().Be(Path.Combine(root, "a?c"));
    }

    [Fact]
    public void CanonicalPath_FolderLinkAtEnd_GivesTarget()
    {
        string target = CreateFolder("Target");
        string link = Path.Combine(_dir, "Link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, target);

        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_FolderLinkInParent_GivesTarget()
    {
        string target = CreateFolder("Target", "Sub");
        string link = Path.Combine(_dir, "Link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, Path.Combine(_dir, "Target"));

        FileIdentity.CanonicalPath(Path.Combine(link, "Sub")).Should().Be(FileIdentity.CanonicalPath(target));
        FileIdentity.CanonicalPath(Path.Combine(link, "Sub", "missing"))
            .Should().Be(Path.Combine(FileIdentity.CanonicalPath(target), "missing"));
    }

    [Fact]
    public void CanonicalPath_RelativeLinkTarget_IsRelativeToTheLinkFolder()
    {
        string target = CreateFolder("Target");
        string holder = CreateFolder("Holder");
        string link = Path.Combine(holder, "Link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, Path.Combine("..", "Target"));

        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_LinkToLink_GivesFinalTarget()
    {
        string target = CreateFolder("Target");
        string first = Path.Combine(_dir, "First");
        string second = Path.Combine(_dir, "Second");
        FileSystemTestSetups.CreateFolderLinkOrSkip(first, target);
        FileSystemTestSetups.CreateFolderLinkOrSkip(second, first);

        FileIdentity.CanonicalPath(second).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_FileLink_GivesTarget()
    {
        string target = CreateFile("target.package");
        string link = Path.Combine(_dir, "link.package");
        FileSystemTestSetups.CreateFileLinkOrSkip(link, target);

        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_LinkLoop_KeepsTheLinkAsGiven()
    {
        string a = Path.Combine(_dir, "a");
        string b = Path.Combine(_dir, "b");
        FileSystemTestSetups.CreateFolderLinkOrSkip(a, b);
        FileSystemTestSetups.CreateFolderLinkOrSkip(b, a);

        string result = FileIdentity.CanonicalPath(Path.Combine(a, "x"));

        // The part before the loop is canonical (macOS: /private/var), the loop and the rest stay as given.
        result.Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "a", "x"));
    }

    [Fact]
    public void CanonicalPath_BrokenLink_KeepsTheLinkAsGiven()
    {
        string link = Path.Combine(_dir, "Broken");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, Path.Combine(_dir, "NoSuchTarget"));
        string root = FileIdentity.CanonicalPath(_dir);

        FileIdentity.CanonicalPath(link).Should().Be(Path.Join(root, "Broken"));
        FileIdentity.CanonicalPath(Path.Combine(link, "x")).Should().Be(Path.Join(root, "Broken", "x"));
    }

    [Fact]
    public void CanonicalPath_TooManyLinks_GivesThePathAsGiven()
    {
        // "Self" points to the canonical test folder, so each "Self" component is one link to follow.
        string root = FileIdentity.CanonicalPath(_dir);
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "Self"), root);
        CreateFolder("Target");

        string under = Path.Join([_dir, .. Enumerable.Repeat("Self", 30), "Target"]);
        FileIdentity.CanonicalPath(under).Should().Be(Path.Join(root, "Target"));

        string over = FileSystemTestSetups.PathOverLinkLimit(_dir, "Self", "Target");
        FileIdentity.CanonicalPath(over + Path.DirectorySeparatorChar).Should().Be(Path.GetFullPath(over));
    }

    // A link target that holds ".." (GitHub issue 209). Linux and macOS follow a link in the target before they take
    // the parent with "..". Windows removes "x\.." from a relative target as text (Microsoft Learn, "Creating Symbolic
    // Links"). The tests prove which folder the system opens with a marker file, not with the algorithm under test.

    /// <summary>Writes a marker file with a unique text into <paramref name="folder"/> and returns the text.</summary>
    private static string PutMarker(string folder)
    {
        string text = Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(folder, "marker"), text);
        return text;
    }

    [Fact]
    public void CanonicalPath_LinkTargetWithDotDotAfterLink_GivesTheFolderThatTheSystemOpens()
    {
        // Issue 209: Mods -> sub/inner/../Mods2, and sub/inner -> elsewhere/x.
        string physical = CreateFolder("elsewhere", "Mods2");
        CreateFolder("elsewhere", "x");
        string text = CreateFolder("sub", "Mods2");
        string physicalMarker = PutMarker(physical);
        string textMarker = PutMarker(text);
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "sub", "inner"), Path.Combine(_dir, "elsewhere", "x"));
        string link = Path.Combine(_dir, "Mods");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, Path.Combine("sub", "inner", "..", "Mods2"));

        string canonical = FileIdentity.CanonicalPath(link);

        // The marker read through the link is the marker in the folder that CanonicalPath names.
        string opened = File.ReadAllText(Path.Combine(link, "marker"));
        File.ReadAllText(Path.Combine(canonical, "marker")).Should().Be(opened);
        FileIdentity.CanonicalPath(Path.Combine(link, "marker")).Should().Be(Path.Join(canonical, "marker"));
        new PathCanonicalizer().Resolve(link).Should().Be(canonical);
        if (!OperatingSystem.IsWindows())
        {
            opened.Should().Be(physicalMarker, "Linux and macOS follow sub/inner before they apply ..");
            canonical.Should().Be(FileIdentity.CanonicalPath(physical));
        }
        else
        {
            opened.Should().Be(textMarker, "Windows removes inner\\.. from a relative target as text");
        }
    }

    [Fact]
    public void CanonicalPath_LinkTargetWithDotDotAfterFolder_GivesTarget()
    {
        // No link in the target: the text rule and the system agree.
        string target = CreateFolder("Target");
        CreateFolder("Sub");
        string marker = PutMarker(target);
        string link = Path.Combine(_dir, "Link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, Path.Combine("Sub", ".", "..", "Target"));

        File.ReadAllText(Path.Combine(link, "marker")).Should().Be(marker);
        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_AbsoluteLinkTargetWithDotDotAfterLink_GivesTheFolderThatTheSystemOpens()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the rule for '..' after a link is the one of Linux and macOS");
        string physical = CreateFolder("elsewhere", "Mods2");
        CreateFolder("elsewhere", "x");
        string text = CreateFolder("sub", "Mods2");
        string physicalMarker = PutMarker(physical);
        PutMarker(text);
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "sub", "inner"), Path.Combine(_dir, "elsewhere", "x"));
        string link = Path.Combine(_dir, "Mods");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, _dir + "/sub/inner/../Mods2");

        File.ReadAllText(Path.Combine(link, "marker")).Should().Be(physicalMarker);
        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(physical));
    }

    [Fact]
    public void CanonicalPath_LinkTargetWithDotDotAfterMissingName_KeepsTheLinkAsGiven()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows removes 'missing\\..' as text");
        CreateFolder("Target");
        string link = Path.Combine(_dir, "Link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, "missing/../Target");

        // Linux and macOS look up "missing" first, so the link is broken.
        Directory.Exists(link).Should().BeFalse();
        FileIdentity.CanonicalPath(link).Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "Link"));
    }

    [Fact]
    public void CanonicalPath_LinkTargetWithDotDotAfterFile_KeepsTheLinkAsGiven()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows removes 'file\\..' as text");
        CreateFolder("Target");
        CreateFile("file");
        string link = Path.Combine(_dir, "Link");
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, "file/../Target");

        // A file has no parent entry "..": the system cannot open the target.
        Directory.Exists(link).Should().BeFalse();
        FileIdentity.CanonicalPath(link).Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "Link"));
    }

    [Fact]
    public void CanonicalPath_LinkTargetWithDotDotAboveTheRoot_StaysAtTheRoot()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows fails a link target that climbs above the root");
        string target = CreateFolder("Target");
        string marker = PutMarker(target);
        string root = FileIdentity.CanonicalPath(_dir);
        int depth = root.Split('/', StringSplitOptions.RemoveEmptyEntries).Length;
        string link = Path.Combine(_dir, "Link");
        // More ".." than the link folder has parents, then the path of Target from the root.
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, string.Concat(Enumerable.Repeat("../", depth + 3)) + root.TrimStart('/') + "/Target");

        File.ReadAllText(Path.Combine(link, "marker")).Should().Be(marker);
        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void PathCanonicalizer_LongLinkChain_IsNotFollowedAndAShortPartOfItIs()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the limit of links in one lookup is the one of Linux and macOS");
        string target = CreateLongLinkChain();
        string root = FileIdentity.CanonicalPath(_dir);

        // 45 links in one lookup are too many for Linux (40) and macOS (32). 15 links are not.
        Directory.Exists(Path.Combine(_dir, "L0")).Should().BeFalse();
        Directory.Exists(Path.Combine(_dir, "L30")).Should().BeTrue();

        // In one batch: the failed chain of L0 must not mark the links after it as broken.
        var canonicalizer = new PathCanonicalizer();
        canonicalizer.Resolve(Path.Combine(_dir, "L0")).Should().Be(Path.Join(root, "L0"));
        canonicalizer.Resolve(Path.Combine(_dir, "L30")).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_LoopThroughDotDot_KeepsTheLinkAsGiven()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the rule for '..' after a link is the one of Linux and macOS");
        CreateFolder("Sub");
        string link = Path.Combine(_dir, "Sub", "Link");
        // Link -> Link/../Link: the system must follow Link to resolve Link.
        FileSystemTestSetups.CreateFolderLinkOrSkip(link, "Link/../Link");

        Directory.Exists(link).Should().BeFalse();
        FileIdentity.CanonicalPath(link).Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "Sub", "Link"));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void CanonicalPath_UnlistableFolder_KeepsExistingNameAsGiven()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        string folder = CreateFolder("locked");
        File.WriteAllText(Path.Combine(folder, "A.package"), "x");
        string root = FileIdentity.CanonicalPath(_dir);

        // Search (execute) but no read permission: files can be opened, the folder cannot be listed.
        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            FileIdentity.CanonicalPath(Path.Combine(folder, "A.package"))
                .Should().Be(Path.Join(root, "locked", "A.package"));
            FileIdentity.CanonicalPath(Path.Combine(folder, "missing", "x.package"))
                .Should().Be(Path.Join(root, "locked", "missing", "x.package"));
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void PathCanonicalizer_Batch_GivesTheSameResultsAsCanonicalPath()
    {
        string mods = CreateFolder("Mods");
        CreateFolder("Mods", "Sub");
        File.WriteAllText(Path.Combine(mods, "a.package"), "x");
        File.WriteAllText(Path.Combine(mods, "b.package"), "x");
        string link = Path.Combine(_dir, "Link");
        // The test continues without the link when the system does not allow one.
        bool hasLink = FileSystemTestSetups.TryCreateFolderLink(link, mods);

        List<string> paths =
        [
            mods,
            Path.Combine(mods, "a.package"),
            Path.Combine(mods, "b.package"),
            Path.Combine(mods, "Sub"),
            Path.Combine(mods, "missing", "x.package"),
            Path.Combine(_dir, "MODS", "a.package"),
        ];
        if (hasLink)
            paths.AddRange([link, Path.Combine(link, "a.package"), Path.Combine(link, "missing")]);
        // A second call for a path that the batch has already resolved.
        paths.Add(Path.Combine(mods, "a.package"));

        var canonicalizer = new PathCanonicalizer();
        foreach (string path in paths)
            canonicalizer.Resolve(path).Should().Be(FileIdentity.CanonicalPath(path), path);
    }

    [Fact]
    public void PathCanonicalizer_ManyFilesInOneFolder_AreResolved()
    {
        string mods = CreateFolder("Mods");
        string root = FileIdentity.CanonicalPath(mods);
        var canonicalizer = new PathCanonicalizer();
        for (int i = 0; i < 300; i++)
            File.WriteAllText(Path.Combine(mods, $"{i:D3}.package"), "x");

        for (int i = 0; i < 300; i++)
            canonicalizer.Resolve(Path.Combine(mods, $"{i:D3}.package")).Should().Be(Path.Join(root, $"{i:D3}.package"));
    }

    // PathCanonicalizer lists a folder only when the listing can change the result (GitHub issue 210).

    /// <summary>Skips the test when the temp folder folds letter case.</summary>
    private void SkipUnlessCaseSensitive()
    {
        CreateFile("case-probe", "lower");
        Assert.SkipWhen(File.Exists(Path.Combine(_dir, "CASE-PROBE")), "temp directory is on a case-insensitive file system");
    }

    [Fact]
    public void PathCanonicalizer_CaseSensitiveFileSystem_ListsNoFolder()
    {
        SkipUnlessCaseSensitive();
        string folder = CreateFolder("Alpha", "Beta", "Gamma");
        string file = Path.Combine(folder, "File.package");
        File.WriteAllText(file, "x");
        var canonicalizer = new PathCanonicalizer();

        string result = canonicalizer.Resolve(file);

        result.Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "Alpha", "Beta", "Gamma", "File.package"));
        canonicalizer.ListingCount.Should().Be(0, "no listing can change the spelling on a case-sensitive file system");
    }

    [Fact]
    public void PathCanonicalizer_CaseSensitiveFileSystem_ListsAFolderThatHoldsAnotherCase()
    {
        SkipUnlessCaseSensitive();
        string folder = CreateFolder("Mix");
        File.WriteAllText(Path.Combine(folder, "File"), "upper");
        File.WriteAllText(Path.Combine(folder, "file"), "lower");
        var canonicalizer = new PathCanonicalizer();

        // The probe "file" exists as a second entry, so the folder must decide.
        string result = canonicalizer.Resolve(Path.Combine(folder, "File"));

        result.Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "Mix", "File"));
        canonicalizer.ListingCount.Should().Be(1);
        canonicalizer.Resolve(Path.Combine(folder, "file")).Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "Mix", "file"));
        canonicalizer.ListingCount.Should().Be(1, "the batch keeps the listing");
    }

    [Fact]
    public void PathCanonicalizer_CaseSensitiveFileSystem_ListsOnlyForANonAsciiCasedName()
    {
        SkipUnlessCaseSensitive();
        string digits = CreateFolder("123");
        string accented = CreateFolder("123", "\u00C9\u00E9");
        string root = FileIdentity.CanonicalPath(_dir);

        // A name without a cased letter has one spelling.
        var first = new PathCanonicalizer();
        first.Resolve(digits).Should().Be(Path.Join(root, "123"));
        first.ListingCount.Should().Be(0);

        // A name with a cased letter but no ASCII letter: a probe could miss the fold of the file system.
        var second = new PathCanonicalizer();
        second.Resolve(accented).Should().Be(Path.Join(root, "123", "\u00C9\u00E9"));
        second.ListingCount.Should().Be(1);
    }

    // An existing name that stays as given without proof from the listing is undecided (review of PR 211). No file
    // system here gives such a listing, so the rule is tested on its own.

    [Theory]
    [InlineData(new[] { "Foo", "foo" }, "FOO", "FOO", false)] // two listed names fold to it: the server picks
    [InlineData(new[] { "bar" }, "FOO", "FOO", false)] // no listed name folds to it by the .NET rule
    [InlineData(new[] { "foo" }, "FOO", "foo", true)] // one listed name folds to it
    [InlineData(new[] { "Foo" }, "Foo", "Foo", true)] // listed as given
    [InlineData(new[] { "Foo", "foo" }, "Foo", "Foo", true)] // listed exactly: proof, also next to another case
    public void FolderListing_SpellingOf_DecidesOnlyWithProof(string[] listed, string name, string spelling, bool decided)
    {
        var listing = PathCanonicalizer.FolderListing.FromNames(listed);

        listing.SpellingOf(name).Should().Be((spelling, decided));
    }

    // The walk marks a name undecided when the listing does not prove its spelling. The seam UseListing gives the
    // batch a listing that no file system here gives. The files exist under the given spellings, and a second entry
    // makes the probe of each name exist, so the walk asks the listing.

    [Theory]
    [InlineData(new[] { "Foo.package", "foo.package" }, "FOO.package", false)]
    [InlineData(new[] { "bar" }, "FOO.package", false)]
    [InlineData(new[] { "foo.package" }, "foo.package", true)]
    public void PathCanonicalizer_GivenListing_MarksAnUnprovedNameUndecided(string[] listed, string spelling, bool decided)
    {
        SkipUnlessCaseSensitive();
        string folder = CreateFolder("d");
        File.WriteAllText(Path.Combine(folder, "FOO.package"), "x");
        File.WriteAllText(Path.Combine(folder, "fOO.package"), "probe");
        var canonicalizer = new PathCanonicalizer();
        string canonicalFolder = FileIdentity.CanonicalPath(folder);
        canonicalizer.UseListing(canonicalFolder, PathCanonicalizer.FolderListing.FromNames(listed));

        PathCanonicalizer.Resolution resolution = canonicalizer.ResolveNames(Path.Combine(folder, "FOO.package"));
        string result = resolution.Path.Text;

        result.Should().Be(Path.Join(canonicalFolder, spelling));
        // The walk marks the last name of the result. An undecided name stays as given.
        resolution.Path.Undecided.Should().Be(!decided);
    }

    [Fact]
    public void CompareCaseOnly_GivenListingThatProvesNothing_IsUnknown()
    {
        SkipUnlessCaseSensitive();
        string folder = CreateFolder("d");
        File.WriteAllText(Path.Combine(folder, "FOO.package"), "upper");
        File.WriteAllText(Path.Combine(folder, "fOO.package"), "probe");
        File.WriteAllText(Path.Combine(folder, "Foo.package"), "open");
        var canonicalizer = new PathCanonicalizer();
        canonicalizer.UseListing(FileIdentity.CanonicalPath(folder),
            PathCanonicalizer.FolderListing.FromNames(["Foo.package", "foo.package"]));

        // A mount that ignores case over a share that keeps case apart: the server picks which entry FOO.package
        // opens, so a write can reach the open Foo.package.
        FileIdentity.CompareCaseOnly(Path.Combine(folder, "FOO.package"), Path.Combine(folder, "Foo.package"), canonicalizer)
            .Should().Be(FileMatch.Unknown);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void PathCanonicalizer_UnlistableFolder_UndecidedDoesNotDependOnOrder(bool digitsFirst)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "folder permissions are set with Unix file modes");
        SkipUnlessCaseSensitive();
        string folder = CreateFolder("locked");
        File.WriteAllText(Path.Combine(folder, "A.package"), "upper");
        File.WriteAllText(Path.Combine(folder, "a.package"), "lower");
        File.WriteAllText(Path.Combine(folder, "123"), "digits");
        string root = FileIdentity.CanonicalPath(_dir);
        string letters = Path.Join(root, "locked", "A.package");
        string digits = Path.Join(root, "locked", "123");

        File.SetUnixFileMode(folder, UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        try
        {
            FileSystemTestSetups.SkipUnlessUnlistable(folder);

            var canonicalizer = new PathCanonicalizer();
            var undecided = new Dictionary<string, bool>();
            foreach (string path in digitsFirst ? new[] { digits, letters } : [letters, digits])
            {
                PathCanonicalizer.Resolution resolution = canonicalizer.ResolveNames(path);
                resolution.Path.Text.Should().Be(path);
                undecided[path] = resolution.Path.Undecided;
            }

            // "A.package" needs the listing, which fails. "123" has one spelling, whatever the batch saw before.
            undecided[letters].Should().BeTrue();
            undecided[digits].Should().BeFalse();
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // The walk gives the undecided mark with each name of the result (GitHub issue 213), so Compare does not find it
    // through the text. The mark of a name in a link target goes with the target that the batch keeps.

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PathCanonicalizer_GivenListing_UndecidedNameInLinkTargetKeepsItsMark(bool linkFirst)
    {
        string folder = CreateFolder("d");
        string upper = Path.Combine(folder, "FOO.package");
        File.WriteAllText(upper, "upper");
        if (!File.Exists(Path.Combine(folder, "fOO.package")))
        {
            // The file system keeps case apart: a second entry makes the probe exist, and "Foo.package" must exist.
            File.WriteAllText(Path.Combine(folder, "fOO.package"), "probe");
            File.WriteAllText(Path.Combine(folder, "Foo.package"), "open");
        }
        string link = Path.Combine(_dir, "Link");
        FileSystemTestSetups.CreateFileLinkOrSkip(link, Path.Combine("d", "FOO.package"));
        string canonicalFolder = FileIdentity.CanonicalPath(folder);
        var canonicalizer = new PathCanonicalizer();
        // Two listed names fold to "FOO.package", so the listing proves nothing for it.
        canonicalizer.UseListing(canonicalFolder, PathCanonicalizer.FolderListing.FromNames(["Foo.package", "foo.package"]));

        PathCanonicalizer.Resolution first = canonicalizer.ResolveNames(linkFirst ? link : upper);
        PathCanonicalizer.Resolution second = canonicalizer.ResolveNames(linkFirst ? upper : link);
        PathCanonicalizer.Resolution again = canonicalizer.ResolveNames(link);

        foreach (PathCanonicalizer.Resolution resolution in new[] { first, second, again })
        {
            resolution.GaveUp.Should().BeFalse();
            resolution.Path.Text.Should().Be(Path.Join(canonicalFolder, "FOO.package"));
            resolution.Path.Undecided.Should().BeTrue();
            resolution.Path.Parent!.Undecided.Should().BeFalse("only the name in \"d\" is undecided");
        }
        FileIdentity.CompareCaseOnly(link, Path.Combine(folder, "Foo.package"), canonicalizer)
            .Should().Be(FileMatch.Unknown);
    }

    [Fact]
    public void CompareCaseOnly_GivenListing_UndecidedFolderAboveMissingName_IsUnknown()
    {
        string parent = CreateFolder("p");
        string upper = CreateFolder("p", "SUB");
        if (!Directory.Exists(Path.Combine(parent, "sUB")))
        {
            // The file system keeps case apart: a second entry makes the probe exist, and "Sub" must exist.
            CreateFolder("p", "sUB");
            CreateFolder("p", "Sub");
        }
        var canonicalizer = new PathCanonicalizer();
        canonicalizer.UseListing(FileIdentity.CanonicalPath(parent),
            PathCanonicalizer.FolderListing.FromNames(["Sub", "sub"]));

        // "SUB" is undecided and the names below it are missing: the mark of the folder decides.
        FileIdentity.CompareCaseOnly(
                Path.Combine(upper, "new.package"), Path.Combine(parent, "Sub", "new.package"), canonicalizer)
            .Should().Be(FileMatch.Unknown);
        // The same names differ only in the missing file name, which is not undecided.
        FileIdentity.CompareCaseOnly(
                Path.Combine(upper, "new.package"), Path.Combine(upper, "NEW.package"), canonicalizer)
            .Should().Be(FileMatch.Different);
    }

    // A batch asks the file system about a name one time (GitHub issue 214). FileSystemCalls counts each call, so the
    // tests compare exact counts.

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PathCanonicalizer_SecondPathWithSameParentFolders_AsksOnlyAboutItsOwnName(bool decideCase)
    {
        string folder = CreateFolder("Alpha", "Beta", "Gamma");
        string first = Path.Combine(folder, "1");
        string second = Path.Combine(folder, "2");
        File.WriteAllText(first, "x");
        File.WriteAllText(second, "x");

        var batch = new PathCanonicalizer(decideCase);
        batch.Resolve(first);
        int afterFirst = batch.FileSystemCalls;
        batch.Resolve(second).Should().Be(new PathCanonicalizer(decideCase).Resolve(second));
        int forSecond = batch.FileSystemCalls - afterFirst;

        // The work for the name "2" alone: a path with "2" less the path without it, each in a new batch.
        var withoutName = new PathCanonicalizer(decideCase);
        withoutName.Resolve(folder);
        var withName = new PathCanonicalizer(decideCase);
        withName.Resolve(second);
        forSecond.Should().Be(withName.FileSystemCalls - withoutName.FileSystemCalls);
        // "2" has no cased letter, so it needs one link test and one existence test, and no probe.
        forSecond.Should().Be(2);

        // A path that the batch has resolved asks nothing.
        batch.Resolve(second);
        batch.FileSystemCalls.Should().Be(afterFirst + forSecond);
    }

    /// <summary>Makes the links L0 to L44 in the test folder, each to the next, and L44 to the folder Target.</summary>
    private string CreateLongLinkChain()
    {
        string target = CreateFolder("Target");
        FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, "L44"), target);
        for (int i = 43; i >= 0; i--)
            FileSystemTestSetups.CreateFolderLinkOrSkip(Path.Combine(_dir, $"L{i}"), $"L{i + 1}");
        return target;
    }

    [Fact]
    public void PathCanonicalizer_LinkWithTooLongChain_IsReadOneTimePerBatch()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the limit of links in one lookup is the one of Linux and macOS");
        CreateLongLinkChain();
        string link = Path.Combine(_dir, "L0");
        string under = Path.Combine(link, "x");
        string root = FileIdentity.CanonicalPath(_dir);

        var batch = new PathCanonicalizer();
        batch.Resolve(link).Should().Be(Path.Join(root, "L0"));
        int afterFirst = batch.FileSystemCalls;
        batch.Resolve(under).Should().Be(Path.Join(root, "L0", "x"));
        int forSecond = batch.FileSystemCalls - afterFirst;

        // The second use of L0 reads none of its chain: only the work for "x" is new.
        var withoutName = new PathCanonicalizer();
        withoutName.Resolve(link);
        var withName = new PathCanonicalizer();
        withName.Resolve(under);
        forSecond.Should().Be(withName.FileSystemCalls - withoutName.FileSystemCalls);
        (withoutName.FileSystemCalls - afterFirst).Should().Be(0, "a new batch does the same work for the first path");
        afterFirst.Should().BeGreaterThan(32, "the first use reads the whole chain");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PathCanonicalizer_LongLinkChain_ResultsDoNotDependOnOrder(bool shortFirst)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the limit of links in one lookup is the one of Linux and macOS");
        string target = CreateLongLinkChain();
        string root = FileIdentity.CanonicalPath(_dir);
        string longChain = Path.Combine(_dir, "L0");
        string shortChain = Path.Combine(_dir, "L30");
        string expectedLong = Path.Join(root, "L0");
        string expectedShort = FileIdentity.CanonicalPath(target);

        var canonicalizer = new PathCanonicalizer();
        foreach (string path in shortFirst
            ? new[] { shortChain, longChain, shortChain, longChain }
            : [longChain, shortChain, longChain, shortChain])
        {
            canonicalizer.Resolve(path).Should().Be(path == longChain ? expectedLong : expectedShort, path);
        }
    }

    [Fact]
    public void PathCanonicalizer_Null_Throws()
    {
        var act = () => new PathCanonicalizer().Resolve(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void CaseInsensitiveFileSystem_CanonicalPath_GivesListedSpelling()
    {
        string folder = CreateFolder("Mods");
        Assert.SkipUnless(Directory.Exists(Path.Combine(_dir, "mODS")), "temp directory is on a case-sensitive file system");
        string expected = FileIdentity.CanonicalPath(folder);
        expected.Should().Be(Path.Combine(FileIdentity.CanonicalPath(_dir), "Mods"));

        FileIdentity.CanonicalPath(Path.Combine(_dir, "mODS")).Should().Be(expected);
        FileIdentity.CanonicalPath(Path.Combine(_dir, "mods")).Should().Be(expected);

        // Another letter case of a parent folder (the test folder's own name) also gives the listed spelling.
        string parent = Path.GetDirectoryName(_dir)!;
        string upperDir = Path.Combine(parent, Path.GetFileName(_dir).ToUpperInvariant());
        FileIdentity.CanonicalPath(Path.Combine(upperDir, "MODS")).Should().Be(expected);
        FileIdentity.CanonicalPath(upperDir).Should().Be(FileIdentity.CanonicalPath(_dir));
    }

    [Fact]
    public void CaseInsensitiveFileSystem_CanonicalPath_OfFileGivesListedSpelling()
    {
        CreateFolder("Mods");
        string file = Path.Combine(_dir, "Mods", "A.package");
        File.WriteAllText(file, "x");
        string otherSpelling = Path.Combine(_dir, "MODS", "a.PACKAGE");
        Assert.SkipUnless(File.Exists(otherSpelling), "temp directory is on a case-sensitive file system");

        FileIdentity.CanonicalPath(otherSpelling).Should().Be(FileIdentity.CanonicalPath(file));
    }

    [Fact]
    public void CaseSensitiveFileSystem_CanonicalPath_KeepsFoldersDifferingOnlyByCaseApart()
    {
        string upper = CreateFolder("Mods");
        File.WriteAllText(Path.Combine(upper, "marker"), "upper");
        string lower = CreateFolder("mods");
        Assert.SkipWhen(File.Exists(Path.Combine(lower, "marker")), "temp directory is on a case-insensitive file system");

        string a = FileIdentity.CanonicalPath(upper);
        string b = FileIdentity.CanonicalPath(lower);

        a.Should().NotBe(b);
        a.Should().Be(Path.Combine(FileIdentity.CanonicalPath(_dir), "Mods"));
        b.Should().Be(Path.Combine(FileIdentity.CanonicalPath(_dir), "mods"));
    }

    [Fact]
    public void CaseSensitiveFileSystem_CanonicalPath_MissingOtherCaseIsKeptAsGiven()
    {
        CreateFolder("Mods");
        Assert.SkipWhen(Directory.Exists(Path.Combine(_dir, "mods")), "temp directory is on a case-insensitive file system");

        FileIdentity.CanonicalPath(Path.Combine(_dir, "mods"))
            .Should().Be(Path.Combine(FileIdentity.CanonicalPath(_dir), "mods"));
    }

    [Fact]
    public void Windows_CanonicalPath_ExpandsShortNameOfExistingPath_IfThisFailsTheDocStatementIsWrong()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "8.3 short names exist on Windows only");
        string? tempText = Environment.GetEnvironmentVariable("TEMP");
        Assert.SkipWhen(string.IsNullOrEmpty(tempText) || !HasShortNameSegment(tempText) || !ExpandsOnFullPath(tempText),
            "the TEMP folder has no 8.3 short name that Path.GetFullPath expands");

        string name = "ts4tools-short-" + Guid.NewGuid().ToString("N");
        string shortSpelling = Path.Combine(tempText!, name);
        Directory.CreateDirectory(shortSpelling);
        try
        {
            string canonical = FileIdentity.CanonicalPath(shortSpelling);

            // The docs of PathCanonicalizer.Resolve say that Path.GetFullPath expands the short name of an existing
            // path. This test decides whether that statement is true on Windows.
            canonical.Should().NotContain("~", "the doc of Resolve says a short name of an existing path gives the long name");
            canonical.Should().EndWith(name);
            Directory.Exists(canonical).Should().BeTrue("the canonical path names the folder that was created");
        }
        finally
        {
            try { Directory.Delete(shortSpelling, recursive: true); }
            catch (IOException) { /* best effort */ }
        }
    }

    /// <summary>True when one segment of <paramref name="text"/> has the 8.3 form: a tilde followed by a digit.</summary>
    private static bool HasShortNameSegment(string text) =>
        text.Split('\\', '/').Any(segment => Regex.IsMatch(segment, "~[0-9]"));

    /// <summary>True when <c>Path.GetFullPath</c> changes the text, apart from a separator at the end and the letter case.</summary>
    private static bool ExpandsOnFullPath(string text) =>
        !string.Equals(
            Path.GetFullPath(text).TrimEnd('\\'),
            text.Replace('/', '\\').TrimEnd('\\'),
            StringComparison.OrdinalIgnoreCase);
}
