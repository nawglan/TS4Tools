using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Blender.Tests;

/// <summary>
/// How <see cref="BlenderLocator"/> finds Blender and reads its version. No legacy counterpart: s4pe has no Blender
/// support. The version line is the one that <c>blender --version</c> of Blender 5.3.1 prints.
/// </summary>
public class BlenderLocatorTests
{
    [Fact]
    public void ParseVersion_ReadsTheFirstLine()
    {
        BlenderLocator.ParseVersion("Blender 5.3.1\n\tbuild date: 2026-11-20\n\tbuild hash: abcdef\n")
            .Should().Be(new Version(5, 3, 1));
        BlenderLocator.ParseVersion("Blender 4.5.0\r\n").Should().Be(new Version(4, 5, 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("blender 5.3.1")]
    [InlineData("Something else\nBlender 5.3.1")]
    [InlineData("Blender five")]
    [InlineData("Blender 99999999999.1.1")]
    public void ParseVersion_OtherText_GivesNull(string text) =>
        BlenderLocator.ParseVersion(text).Should().BeNull();

    [Fact]
    public async Task FindAsync_PathThatDoesNotExist_Throws()
    {
        var missing = Path.Combine(Path.GetTempPath(), "ts4tools-no-such-blender-" + Guid.NewGuid().ToString("N"));

        var act = () => BlenderLocator.FindAsync(missing, CancellationToken.None);

        var ex = (await act.Should().ThrowAsync<BlenderNotFoundException>()).Which;
        ex.Message.Should().Contain(missing).And.Contain(BlenderLocator.EnvironmentVariable)
            .And.Contain("PATH").And.Contain("4.5");
    }

    [Fact]
    public async Task FindAsync_PathIsAFolder_SaysSo()
    {
        var folder = Directory.CreateTempSubdirectory("ts4tools-blender-folder-");
        try
        {
            var act = () => BlenderLocator.FindAsync(folder.FullName, CancellationToken.None);

            var ex = (await act.Should().ThrowAsync<BlenderNotFoundException>()).Which;
            ex.Message.Should().Contain(folder.FullName).And.Contain("it is a folder")
                .And.NotContain("does not exist");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task FindAsync_FileWithoutExecutePermission_GivesTheReasonOfTheSystem()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no execute permission");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "a privileged process starts any file");
        var folder = Directory.CreateTempSubdirectory("ts4tools-blender-noexec-");
        try
        {
            var file = Path.Combine(folder.FullName, "blender");
            await File.WriteAllTextAsync(file, "#!/bin/sh\necho 'Blender 5.3.1'\n");
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);

            var act = () => BlenderLocator.FindAsync(file, CancellationToken.None);

            var ex = (await act.Should().ThrowAsync<BlenderNotFoundException>()).Which;
            ex.Message.Should().MatchRegex(@"the file cannot be started \(.+\)");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task FindAsync_TooOld_Throws()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "the fake Blender is a shell script");
        var folder = Directory.CreateTempSubdirectory("ts4tools-blender-test-");
        try
        {
            var fake = Path.Combine(folder.FullName, "blender");
            await File.WriteAllTextAsync(fake, "#!/bin/sh\necho 'Blender 4.4.3'\necho '\tbuild date: 2025-01-01'\n");
            File.SetUnixFileMode(fake, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            var act = () => BlenderLocator.FindAsync(fake, CancellationToken.None);

            var ex = (await act.Should().ThrowAsync<BlenderNotFoundException>()).Which;
            ex.Message.Should().Contain("4.4.3").And.Contain("4.5").And.Contain(fake);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task FindAsync_ExplicitPathWins()
    {
        var blender = BlenderTestEnv.BlenderPath;
        Assert.SkipWhen(blender is null, $"{BlenderLocator.EnvironmentVariable} is not set");

        var install = await BlenderLocator.FindAsync(blender, CancellationToken.None);

        install.Path.Should().Be(Path.GetFullPath(blender!));
        install.Version.Should().BeGreaterThanOrEqualTo(BlenderLocator.MinimumVersion);
    }
}
