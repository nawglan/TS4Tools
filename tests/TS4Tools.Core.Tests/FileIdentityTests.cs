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
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.SkipWhen(true, $"symbolic links not supported here: {ex.Message}");
        }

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
            bool canList;
            try { _ = Directory.EnumerateFileSystemEntries(folder).Any(); canList = true; }
            catch (UnauthorizedAccessException) { canList = false; }
            Assert.SkipWhen(canList, "the folder can still be listed (running as root?)");

            FileIdentity.Compare(upper, lower).Should().Be(FileMatch.Unknown);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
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

    private static void CreateFolderLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.SkipWhen(true, $"symbolic links not supported here: {ex.Message}");
        }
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
        CreateFolderLink(link, target);

        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_FolderLinkInParent_GivesTarget()
    {
        string target = CreateFolder("Target", "Sub");
        string link = Path.Combine(_dir, "Link");
        CreateFolderLink(link, Path.Combine(_dir, "Target"));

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
        CreateFolderLink(link, Path.Combine("..", "Target"));

        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_LinkToLink_GivesFinalTarget()
    {
        string target = CreateFolder("Target");
        string first = Path.Combine(_dir, "First");
        string second = Path.Combine(_dir, "Second");
        CreateFolderLink(first, target);
        CreateFolderLink(second, first);

        FileIdentity.CanonicalPath(second).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_FileLink_GivesTarget()
    {
        string target = CreateFile("target.package");
        string link = Path.Combine(_dir, "link.package");
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.SkipWhen(true, $"symbolic links not supported here: {ex.Message}");
        }

        FileIdentity.CanonicalPath(link).Should().Be(FileIdentity.CanonicalPath(target));
    }

    [Fact]
    public void CanonicalPath_LinkLoop_KeepsTheLinkAsGiven()
    {
        string a = Path.Combine(_dir, "a");
        string b = Path.Combine(_dir, "b");
        CreateFolderLink(a, b);
        CreateFolderLink(b, a);

        string result = FileIdentity.CanonicalPath(Path.Combine(a, "x"));

        // The part before the loop is canonical (macOS: /private/var), the loop and the rest stay as given.
        result.Should().Be(Path.Join(FileIdentity.CanonicalPath(_dir), "a", "x"));
    }

    [Fact]
    public void CanonicalPath_BrokenLink_KeepsTheLinkAsGiven()
    {
        string link = Path.Combine(_dir, "Broken");
        CreateFolderLink(link, Path.Combine(_dir, "NoSuchTarget"));
        string root = FileIdentity.CanonicalPath(_dir);

        FileIdentity.CanonicalPath(link).Should().Be(Path.Join(root, "Broken"));
        FileIdentity.CanonicalPath(Path.Combine(link, "x")).Should().Be(Path.Join(root, "Broken", "x"));
    }

    [Fact]
    public void CanonicalPath_TooManyLinks_GivesThePathAsGiven()
    {
        // "Self" points to the canonical test folder, so each "Self" component is one link to follow.
        string root = FileIdentity.CanonicalPath(_dir);
        CreateFolderLink(Path.Combine(_dir, "Self"), root);
        CreateFolder("Target");

        string under = Path.Join([_dir, .. Enumerable.Repeat("Self", 30), "Target"]);
        FileIdentity.CanonicalPath(under).Should().Be(Path.Join(root, "Target"));

        string over = Path.Join([_dir, .. Enumerable.Repeat("Self", 41), "Target"]);
        FileIdentity.CanonicalPath(over + Path.DirectorySeparatorChar).Should().Be(Path.GetFullPath(over));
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
            bool canList;
            try { _ = Directory.EnumerateFileSystemEntries(folder).Any(); canList = true; }
            catch (UnauthorizedAccessException) { canList = false; }
            Assert.SkipWhen(canList, "the folder can still be listed (running as root?)");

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
        bool hasLink = true;
        try
        {
            Directory.CreateSymbolicLink(link, mods);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            hasLink = false;
        }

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
