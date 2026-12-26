using AwesomeAssertions;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// The project states its own licence in four places, and they must say the same: GPL version 3 and no later version
/// (DECISIONS.md D-0014, GitHub issue 328). This test reads the four places from the repository. No legacy
/// equivalent: s4pe states "version 3 or any later version" in each place.
/// </summary>
public class LicenceStatementTests
{
    private const string LaterVersion = "any later version";

    [Fact]
    public void PackageMetadata_SaysGpl3Only()
    {
        Read("Directory.Build.props").Should()
            .Contain("<PackageLicenseExpression>GPL-3.0-only</PackageLicenseExpression>");
    }

    [Fact]
    public void AboutText_NamesVersion3_AndNoLaterVersion()
    {
        string about = Read("src/TS4Tools.UI/Views/Dialogs/SettingsWindow.axaml");

        about.Should().Contain("GNU General Public License version 3 as published by the Free Software Foundation.");
        about.Should().NotContain("(at your option) any later version");
    }

    [Fact]
    public void Readme_SaysNoLaterVersion()
    {
        string licence = Section(Read("README.md"), "## License", "### Disclaimer");

        licence.Should().Contain("`GPL-3.0-only`");
        licence.Should().NotContain(LaterVersion);
    }

    [Fact]
    public void Notice_OwnStatement_NamesVersion3_AndNoLaterVersion()
    {
        // The notices of the legacy code further down say "or any later version", and that is correct for them.
        string notice = Read("NOTICE");
        string own = notice[..notice.IndexOf("=====", StringComparison.Ordinal)];

        own.Should().Contain("GNU General Public License version 3 as published by the Free");
        own.Should().NotContain(LaterVersion);
    }

    private static string Section(string text, string start, string end)
    {
        int from = text.IndexOf(start, StringComparison.Ordinal);
        from.Should().BeGreaterThanOrEqualTo(0, $"the text has the heading {start}");
        int to = text.IndexOf(end, from, StringComparison.Ordinal);
        to.Should().BeGreaterThan(from, $"the text has the heading {end} after {start}");
        return text[from..to];
    }

    private static string Read(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "TS4Tools.sln")))
            dir = dir.Parent;
        dir.Should().NotBeNull("the test runs from a build folder below the repository");
        return File.ReadAllText(Path.Combine(dir!.FullName, relativePath));
    }
}
