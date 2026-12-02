// Source: no legacy equivalent (report formatting only). scripts/installs_table.py writes the same table into
// docs/unsupported-resources.md; keep the two in step.

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// The "Installs checked" table at the top of a generated report: one row per system (Linux, macOS, Windows) that ran
/// the report. A run replaces the row of its own system and keeps the rows of the others, so a report regenerated on
/// one machine still shows the latest result of the other.
/// </summary>
internal static class InstallsTable
{
    public const string Heading = "## Installs checked";

    /// <summary>The name of the system this process runs on, as the first column of the table.</summary>
    public static string CurrentSystem =>
        OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsLinux() ? "Linux" : "other";

    /// <summary>
    /// Inserts the table into <paramref name="report"/> before its first <c>## </c> heading. The rows are the rows of
    /// <paramref name="previous"/> (the report as it was before this run, or null) except the one whose first cell is
    /// <paramref name="row"/>[0], plus <paramref name="row"/>, in order of their first cell. Previous rows with another
    /// number of cells (an older layout of the table) are dropped.
    /// </summary>
    public static string Merge(string? previous, string report, IReadOnlyList<string> columns, IReadOnlyList<string> row)
    {
        if (row.Count != columns.Count)
            throw new ArgumentException($"row has {row.Count} cells, the table has {columns.Count} columns", nameof(row));

        var rows = ReadRows(previous)
            .Where(r => r.Count == columns.Count && r[0] != row[0])
            .Append(row)
            .OrderBy(r => r[0], StringComparer.Ordinal)
            .ToList();

        var nl = report.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var table = new StringBuilder();
        table.Append(Heading).Append(nl).Append(nl);
        table.Append("Each row is the latest run of this report on one system. A run replaces the row of its own system and")
            .Append(nl).Append(CultureInfo.InvariantCulture, $"keeps the others. The sections below come from the latest run: {row[0]}, {row[2]}.")
            .Append(nl).Append(nl);
        table.Append("| ").AppendJoin(" | ", columns).Append(" |").Append(nl);
        table.Append('|').AppendJoin('|', columns.Select((_, i) => i < 3 ? "---" : "---:")).Append('|').Append(nl);
        foreach (var r in rows)
            table.Append("| ").AppendJoin(" | ", r).Append(" |").Append(nl);
        table.Append(nl);

        var lines = report.Split(nl);
        var at = Array.FindIndex(lines, l => l.StartsWith("## ", StringComparison.Ordinal));
        if (at < 0)
            return report.TrimEnd() + nl + nl + table.ToString().TrimEnd() + nl;
        var offset = lines.Take(at).Sum(l => l.Length + nl.Length);
        return report.Insert(offset, table.ToString());
    }

    /// <summary>The data rows of the table in <paramref name="document"/>, as cells; empty when there is no table.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> ReadRows(string? document)
    {
        if (document is null) return [];
        var lines = document.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var start = Array.IndexOf(lines, Heading);
        if (start < 0) return [];

        var tableLines = lines.Skip(start + 1)
            .TakeWhile(l => !l.StartsWith("## ", StringComparison.Ordinal))
            .Where(l => l.StartsWith('|'))
            .Skip(2); // header and separator
        return tableLines
            .Select(l => (IReadOnlyList<string>)l.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToList())
            .ToList();
    }
}
