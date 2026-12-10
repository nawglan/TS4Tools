using AwesomeAssertions;
using TS4Tools.FileTable;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// <see cref="GamePackages"/>. Legacy has no counterpart (its GameFolders.xml lists Sims 3 packages with no priority).
/// The file names are the ones of a game install; the order is the one of Data/Client/Resource.cfg.
/// </summary>
public sealed class GamePackagesTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "ts4tools-gp-" + Guid.NewGuid().ToString("N"));

    public GamePackagesTests() => Directory.CreateDirectory(_temp);

    public void Dispose()
    {
        try { Directory.Delete(_temp, true); } catch (IOException) { }
    }

    private string Touch(params string[] parts)
    {
        var file = Path.Combine([_temp, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, [1]);
        return file;
    }

    [Fact]
    public void InGameOrder_ClipHeaderThenDeltaThenFullThenOthers()
    {
        string[] files =
        [
            "Data/Client/Strings_ENG_US.package",
            "Data/Client/ClientFullBuild0.package",
            "EP01/ClientFullBuild0.package",
            "Delta/EP01/ClientDeltaBuild0.package",
            "Data/Simulation/SimulationDeltaBuild0.package",
            "Data/Client/ClientDeltaBuild8.package",
            "Data/Client/ClientDeltaBuild0.package",
            "Data/Client/ClipHeader.package",
            "EP01/clipheader.package",
        ];

        GamePackages.InGameOrder(files).Should().Equal(
            "Data/Client/ClipHeader.package",
            "EP01/clipheader.package",
            "Data/Client/ClientDeltaBuild0.package",
            "Data/Client/ClientDeltaBuild8.package",
            "Data/Simulation/SimulationDeltaBuild0.package",
            "Delta/EP01/ClientDeltaBuild0.package",
            "Data/Client/ClientFullBuild0.package",
            "EP01/ClientFullBuild0.package",
            "Data/Client/Strings_ENG_US.package");
    }

    [Fact]
    public void IsClipHeaderPackage_IsTheFileNameInAnyLetterCase()
    {
        GamePackages.IsClipHeaderPackage(Path.Combine("Data", "Client", "ClipHeader.package")).Should().BeTrue();
        GamePackages.IsClipHeaderPackage("CLIPHEADER.PACKAGE").Should().BeTrue();
        GamePackages.IsClipHeaderPackage(Path.Combine("ClipHeader.package", "other.package")).Should().BeFalse();
        GamePackages.IsClipHeaderPackage("MyClipHeader.package").Should().BeFalse();
    }

    [Fact]
    public void Below_GivesEveryPackageOfEveryFolder()
    {
        var a = Touch("Data", "Client", "ClientFullBuild0.package");
        var b = Touch("EP01", "ClientFullBuild0.package");
        var c = Touch("Delta", "EP01", "ClientDeltaBuild0.package");
        var upper = Touch("Data", "Client", "UPPER.PACKAGE");
        Touch("Data", "Client", "Resource.cfg");

        var found = GamePackages.Below(_temp, (folder, _) => Assert.Fail($"{folder} cannot be read"));

        found.Should().BeEquivalentTo([a, b, c, upper]);
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void Below_FolderThatCannotBeRead_IsReportedAndTheWalkGoesOn()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the test takes the permissions of a folder away");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process reads every folder");
        var a = Touch("Data", "Client", "ClientFullBuild0.package");
        Touch("Locked", "hidden.package");
        var b = Touch("ZZ01", "ClientFullBuild0.package");
        var locked = Path.Combine(_temp, "Locked");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            List<(string Folder, Exception Error)> unreadable = [];

            var found = GamePackages.Below(_temp, (folder, error) => unreadable.Add((folder, error)));

            found.Should().BeEquivalentTo([a, b], "the folders before and after the one that cannot be read are walked");
            unreadable.Should().ContainSingle();
            unreadable[0].Folder.Should().Be(locked);
            unreadable[0].Error.Should().BeOfType<UnauthorizedAccessException>();
            // The same walk with the plain recursive enumeration stops at the folder.
            var plain = () => Directory.EnumerateFiles(_temp, "*.package", SearchOption.AllDirectories).ToList();
            plain.Should().Throw<UnauthorizedAccessException>();
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Below_LinkToAFolder_IsFollowed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link needs a privilege on Windows");
        var outside = Path.Combine(Path.GetTempPath(), "ts4tools-gp-pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            File.WriteAllBytes(Path.Combine(outside, "ClientFullBuild0.package"), [1]);
            Touch("Data", "Client", "ClientFullBuild0.package");
            Directory.CreateSymbolicLink(Path.Combine(_temp, "EP02"), outside);

            var found = GamePackages.Below(_temp);

            found.Should().Contain(Path.Combine(_temp, "EP02", "ClientFullBuild0.package"));
            found.Should().HaveCount(2);
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }

    [Fact]
    public void Below_LinkToAParentFolder_ReadsEachFolderOneTime()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link needs a privilege on Windows");
        var a = Touch("ClientFullBuild0.package");
        var b = Touch("EP01", "ClientFullBuild0.package");
        Directory.CreateSymbolicLink(Path.Combine(_temp, "EP01", "up"), "..");

        var found = GamePackages.Below(_temp, (folder, _) => Assert.Fail($"{folder} cannot be read"));

        // The plain recursive enumeration lists each of the two about 40 times here, until the system refuses the path.
        found.Should().BeEquivalentTo([a, b]);
    }

    [Fact]
    public async Task Below_TwoLinksToAParentFolder_Ends()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link needs a privilege on Windows");
        var a = Touch("ClientFullBuild0.package");
        var b = Touch("EP01", "ClientFullBuild0.package");
        var c = Touch("EP02", "ClientFullBuild0.package");
        Directory.CreateSymbolicLink(Path.Combine(_temp, "EP01", "up"), "..");
        Directory.CreateSymbolicLink(Path.Combine(_temp, "EP02", "up"), "..");

        // With two such links the plain recursive enumeration does not end: it has about 2^40 folders to read.
        var walk = Task.Run(() => GamePackages.Below(_temp), TestContext.Current.CancellationToken);

        var first = await Task.WhenAny(walk, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
        first.Should().BeSameAs(walk, "the walk reads each real folder one time");
        (await walk).Should().BeEquivalentTo([a, b, c]);
    }

    [Fact]
    public void Below_TwoLinksToOneFolder_ReadsItOneTime()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "a symbolic link needs a privilege on Windows");
        var outside = Path.Combine(Path.GetTempPath(), "ts4tools-gp-pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            File.WriteAllBytes(Path.Combine(outside, "ClientFullBuild0.package"), [1]);
            Directory.CreateSymbolicLink(Path.Combine(_temp, "EP02"), outside);
            Directory.CreateSymbolicLink(Path.Combine(_temp, "EP03"), outside);

            // Of two ways to one folder, the way that comes first in the order of the names is the one that is read.
            GamePackages.Below(_temp).Should().Equal(Path.Combine(_temp, "EP02", "ClientFullBuild0.package"));
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }

    [Fact]
    public void Below_FolderThatDoesNotExist_IsReported()
    {
        var missing = Path.Combine(_temp, "no-such-folder");
        List<string> unreadable = [];

        var found = GamePackages.Below(missing, (folder, _) => unreadable.Add(folder));

        found.Should().BeEmpty();
        unreadable.Should().Equal(missing);
    }
}
