using Avalonia.Controls;
using Avalonia.Interactivity;
using TS4Tools.Package;
using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Views.Dialogs;

/// <summary>
/// Window displaying package statistics and header information.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/PackageInfo/PackageInfoWidget.cs
/// </remarks>
public partial class PackageStatsWindow : Window
{
    public PackageStatsWindow() : this(null!) { }

    public PackageStatsWindow(DbpfPackage package)
    {
        InitializeComponent();
        if (package == null) return;

        // Basic info
        FilePathText.Text = package.FilePath ?? "(No file path)";
        TotalResourcesText.Text = FormatTotalResources(package);

        this.FindControl<DataGrid>("TypeBreakdownGrid")!.ItemsSource = BuildTypeBreakdown(package);

        // Package Header info
        // Source: legacy_references/Sims4Tools/s4pe/PackageInfo/PackageInfoWidget.cs lines 85-86
        MajorVersionText.Text = package.MajorVersion.ToString(CultureInfo.InvariantCulture);
        MinorVersionText.Text = package.MinorVersion.ToString(CultureInfo.InvariantCulture);
        UserVersionText.Text = $"{package.UserVersionMajor}.{package.UserVersionMinor}";

        // Timestamps - interpret as Unix timestamp if non-zero
        CreationTimeText.Text = FormatTimestamp(package.CreationTime);
        UpdatedTimeText.Text = FormatTimestamp(package.UpdatedTime);

        // Index info
        IndexCountText.Text = package.HeaderIndexCount.ToString("N0", CultureInfo.InvariantCulture);
        IndexPositionText.Text = $"0x{package.HeaderIndexPosition:X8} ({package.HeaderIndexPosition:N0})";
        IndexSizeText.Text = $"{package.HeaderIndexSize:N0} bytes";

        // Read-only status
        ReadOnlyText.Text = package.IsReadOnly ? "Yes" : "No";
    }

    /// <summary>
    /// Formats a Unix timestamp, showing "Not set" for 0.
    /// </summary>
    private static string FormatTimestamp(int timestamp)
    {
        if (timestamp == 0) return "Not set";

        try
        {
            var dateTime = DateTimeOffset.FromUnixTimeSeconds(timestamp).LocalDateTime;
            return dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
        catch
        {
            return $"0x{timestamp:X8}";
        }
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>
    /// The text of "Total Resources": the count of the resources that are not marked deleted, which is the sum of
    /// the counts of <see cref="BuildTypeBreakdown"/>. A resource that is marked deleted stays in the package until
    /// the save (<see cref="DbpfPackage.DeleteResource"/>), so <see cref="DbpfPackage.ResourceCount"/> includes it.
    /// The text names those resources apart, so that the total and the list by type agree.
    /// </summary>
    internal static string FormatTotalResources(DbpfPackage package)
    {
        var deleted = package.Resources.Count(r => r.IsDeleted);
        var live = (package.ResourceCount - deleted).ToString("N0", CultureInfo.InvariantCulture);
        return deleted == 0
            ? live
            : $"{live} (and {deleted.ToString("N0", CultureInfo.InvariantCulture)} marked deleted)";
    }

    /// <summary>
    /// Counts the resources of each type, the largest count first. The name of a type comes from
    /// <see cref="ResourceTypeNames"/>, as in the resource list. Legacy has no counterpart: the legacy widget (see the
    /// class remarks) shows the header fields only.
    /// </summary>
    internal static IReadOnlyList<TypeBreakdownItem> BuildTypeBreakdown(DbpfPackage package) =>
        package.Resources
            .Where(r => !r.IsDeleted)
            .GroupBy(r => r.Key.ResourceType)
            .Select(g => new TypeBreakdownItem
            {
                TypeName = ResourceTypeNames.ShortName(g.Key),
                TypeHex = $"0x{g.Key:X8}",
                Count = g.Count()
            })
            .OrderByDescending(x => x.Count)
            .ToList();

    internal sealed class TypeBreakdownItem
    {
        public required string TypeName { get; init; }
        public required string TypeHex { get; init; }
        public required int Count { get; init; }
    }
}
