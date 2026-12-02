// Source: no legacy equivalent (report formatting only); tests InstallsTable, which the real-data report uses.

using AwesomeAssertions;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>The "Installs checked" table keeps one row per system across regenerations. Needs no game data.</summary>
public class InstallsTableTests
{
    private static readonly string[] Columns = ["System", "Game version", "Run (UTC)", "Resources"];
    private const string Report = "# Report\n\nIntro.\n\n## Results\n\nBody.\n";

    [Fact]
    public void Merge_NoPrevious_InsertsTableBeforeFirstSection()
    {
        var merged = InstallsTable.Merge(null, Report, Columns, ["macOS", "1.130.60.1230", "2026-12-01", "5"]);

        merged.Should().Be(
            "# Report\n\nIntro.\n\n" +
            "## Installs checked\n\n" +
            "Each row is the latest run of this report on one system. A run replaces the row of its own system and\n" +
            "keeps the others. The sections below come from the latest run: macOS, 2026-12-01.\n\n" +
            "| System | Game version | Run (UTC) | Resources |\n" +
            "|---|---|---|---:|\n" +
            "| macOS | 1.130.60.1230 | 2026-12-01 | 5 |\n\n" +
            "## Results\n\nBody.\n");
    }

    [Fact]
    public void Merge_KeepsOtherSystems_ReplacesOwnRow_SortsBySystem()
    {
        var first = InstallsTable.Merge(null, Report, Columns, ["macOS", "1", "2026-11-30", "1"]);
        var second = InstallsTable.Merge(first, Report, Columns, ["Linux", "2", "2026-12-01", "2"]);
        var third = InstallsTable.Merge(second, Report, Columns, ["macOS", "3", "2026-12-02", "3"]);

        var rows = InstallsTable.ReadRows(third);
        rows.Select(r => string.Join(',', r)).Should().Equal("Linux,2,2026-12-01,2", "macOS,3,2026-12-02,3");
        third.Should().Contain("latest run: macOS, 2026-12-02.");
        third.Split("## Installs checked").Should().HaveCount(2, "the table appears once");
    }

    [Fact]
    public void Merge_DropsRowsOfAnOlderTableLayout()
    {
        var old = "# Report\n\n## Installs checked\n\n| System | Run |\n|---|---|\n| Linux | 2026-01-01 |\n\n## Results\n";

        var merged = InstallsTable.Merge(old, Report, Columns, ["macOS", "1", "2026-12-01", "1"]);

        InstallsTable.ReadRows(merged).Should().ContainSingle().Which[0].Should().Be("macOS");
    }

    [Fact]
    public void Merge_RowOfWrongWidth_Throws()
    {
        var act = () => InstallsTable.Merge(null, Report, Columns, ["macOS"]);

        act.Should().Throw<ArgumentException>();
    }
}
