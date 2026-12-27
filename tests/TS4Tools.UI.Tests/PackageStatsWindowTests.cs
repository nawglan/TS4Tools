using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.UI.ViewModels;
using TS4Tools.UI.Views.Dialogs;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests for the type breakdown of <see cref="PackageStatsWindow"/> and for <see cref="ResourceTypeNames"/>, which
/// gives the window and the resource list their type names (issue #327).
/// </summary>
public class PackageStatsWindowTests
{
    [Fact]
    public void BuildTypeBreakdown_NamesEachTypeAsTheResourceListDoes_LargestCountFirst()
    {
        using var package = DbpfPackage.CreateNew();
        // 0x78C8BCE4: a tag from the TS4Tools corrections. 0x0119B36D: a tag from the TS4Tools additions.
        // 0x545AC67A: a friendly name (the window called it "Audio (SNR)" before). 0x02D5DF13: a legacy tag (the
        // window called it "SimData" before). 0xDEADBEEF: no entry.
        package.AddResource(new ResourceKey(0x78C8BCE4, 0, 1), new byte[] { 1 });
        package.AddResource(new ResourceKey(0x78C8BCE4, 0, 2), new byte[] { 1 });
        package.AddResource(new ResourceKey(0x78C8BCE4, 0, 3), new byte[] { 1 });
        package.AddResource(new ResourceKey(0x0119B36D, 0, 1), new byte[] { 1 });
        package.AddResource(new ResourceKey(0x0119B36D, 0, 2), new byte[] { 1 });
        package.AddResource(new ResourceKey(0x545AC67A, 0, 1), new byte[] { 1 });
        package.AddResource(new ResourceKey(0x02D5DF13, 0, 1), new byte[] { 1 });
        package.AddResource(new ResourceKey(0xDEADBEEF, 0, 1), new byte[] { 1 });

        var breakdown = PackageStatsWindow.BuildTypeBreakdown(package);

        breakdown.Select(item => (item.TypeName, item.TypeHex, item.Count)).Should().BeEquivalentTo(
        [
            ("WMRF", "0x78C8BCE4", 3),
            ("QWMK", "0x0119B36D", 2),
            ("SimData (DATA)", "0x545AC67A", 1),
            ("JAZZ", "0x02D5DF13", 1),
            ("Unknown", "0xDEADBEEF", 1),
        ]);
        breakdown.Take(2).Select(item => item.Count).Should().Equal(3, 2);
    }

    [Fact]
    public void FormatTotalResources_CountsTheResourcesOfTheBreakdown_AndNamesTheDeletedOnesApart()
    {
        using var package = DbpfPackage.CreateNew();
        package.AddResource(new ResourceKey(0x78C8BCE4, 0, 1), new byte[] { 1 });
        package.AddResource(new ResourceKey(0x78C8BCE4, 0, 2), new byte[] { 1 });
        var deleted = package.AddResource(new ResourceKey(0x0119B36D, 0, 1), new byte[] { 1 })!;

        PackageStatsWindow.FormatTotalResources(package).Should().Be("3");

        // A deleted resource stays in the package until the save, so ResourceCount still gives 3.
        package.DeleteResource(deleted);

        package.ResourceCount.Should().Be(3);
        PackageStatsWindow.FormatTotalResources(package).Should().Be("2 (and 1 marked deleted)");
        PackageStatsWindow.BuildTypeBreakdown(package).Select(item => item.Count).Should().Equal(2);
    }

    [Theory]
    [InlineData(0x220557DAu, "String Table (STBL)", "String Table (STBL)")]
    [InlineData(0x6017E896u, "Buff Tuning (XML)", "Buff Tuning (XML)")]
    [InlineData(0x73E93EEBu, "Manifest (XML)", "Manifest (XML)")]
    [InlineData(0x010FAF71u, "AGMP", "AGMP (0x010FAF71)")]
    [InlineData(0x8E71065Du, "THUM", "THUM (0x8E71065D)")]
    [InlineData(0xDEADBEEFu, "Unknown", "Unknown (0xDEADBEEF)")]
    public void ResourceTypeNames_GiveTheFriendlyName_ThenTheTag_ThenUnknown(uint type, string shortName, string withId)
    {
        ResourceTypeNames.ShortName(type).Should().Be(shortName);
        ResourceTypeNames.NameWithId(type).Should().Be(withId);
        new ResourceItemViewModel(new ResourceKey(type, 0, 0), 1).TypeName.Should().Be(withId);
    }
}
