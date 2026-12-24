using AwesomeAssertions;
using TS4Tools.UI.ViewModels;
using Xunit;

namespace TS4Tools.UI.Tests;

/// <summary>
/// Tests of the texts of <see cref="StopReport"/>: the status bar text and the dialog text of each kind of stop report
/// (GitHub issue 172). These tests pin the wording. The tests of the commands compare the record, and one test of each
/// command still compares the complete texts in the status bar and the dialog.
/// </summary>
public sealed class StopReportTests
{
    private const string Unsaved = "The package has unsaved changes. Nothing was written to the file.";

    private static readonly StopPackageState NotChanged = new StopPackageState.NotChanged();
    private static readonly StopPackageState UnsavedState = new StopPackageState.Unsaved();

    /// <summary>Checks the status bar text and the dialog text (null: no dialog) of <paramref name="report"/>.</summary>
    private static void Check(StopReport report, string summary, string? dialog)
    {
        report.Summary.Should().Be(summary);
        report.DialogText.Should().Be(dialog);
    }

    // ---- Duplicate ------------------------------------------------------------------------------------------------

    [Fact]
    public void Duplicate_Stopped_ChangedThePackage()
    {
        Check(new StopReport(2, 4, StopUnit.ResourcesDuplicated, UnsavedState),
            "Stopped. 2 of 4 resources duplicated.",
            "Stopped. 2 of 4 resources duplicated.\n\nThe package has unsaved changes. Nothing was written to the file.");
        Check(new StopReport(1, 2, StopUnit.ResourcesDuplicated, UnsavedState),
            "Stopped. 1 of 2 resources duplicated.",
            "Stopped. 1 of 2 resources duplicated.\n\n" + Unsaved);
    }

    [Fact]
    public void Duplicate_ReadFailed_AfterACopy_GivesTheCountAndTheReason()
    {
        Check(new StopReport(1, 3, StopUnit.ResourcesDuplicated, UnsavedState) { ReadFailure = "the file is damaged" },
            "Stopped. 1 of 3 resources duplicated. A resource could not be read: the file is damaged",
            "Stopped. 1 of 3 resources duplicated. A resource could not be read: the file is damaged\n\n" + Unsaved);
    }

    [Fact]
    public void Duplicate_ReadFailed_WithOneItem_SaysTheResourceIsNotDuplicated()
    {
        Check(new StopReport(0, 1, StopUnit.ResourcesDuplicated, NotChanged) { ReadFailure = "the file is damaged" },
            "Resource not duplicated: the file is damaged",
            null);
    }

    // ---- Paste and thumbnails ---------------------------------------------------------------------------------------

    [Fact]
    public void Paste_Stopped()
    {
        Check(new StopReport(3, 4, StopUnit.ResourcesPasted, UnsavedState),
            "Stopped. 3 of 4 resources pasted.",
            "Stopped. 3 of 4 resources pasted.\n\nThe package has unsaved changes. Nothing was written to the file.");
        Check(new StopReport(2, 4, StopUnit.ResourcesPasted, UnsavedState),
            "Stopped. 2 of 4 resources pasted.",
            "Stopped. 2 of 4 resources pasted.\n\nThe package has unsaved changes. Nothing was written to the file.");
        Check(new StopReport(0, 4, StopUnit.ResourcesPasted, NotChanged), "Stopped. 0 of 4 resources pasted.", null);
    }

    [Fact]
    public void Thumbnails_Stopped()
    {
        Check(new StopReport(1, 3, StopUnit.ThumbnailsImported, UnsavedState),
            "Stopped. 1 of 3 thumbnails imported.",
            "Stopped. 1 of 3 thumbnails imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
    }

    // ---- Import of packages ---------------------------------------------------------------------------------------

    [Fact]
    public void PackageImport_Stopped_Unsaved()
    {
        Check(new StopReport(2, 4, StopUnit.SourcePackagesImported, UnsavedState),
            "Stopped. 2 of 4 source packages imported.",
            "Stopped. 2 of 4 source packages imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
        Check(new StopReport(1, 2, StopUnit.SourcePackagesImported, UnsavedState),
            "Stopped. 1 of 2 source packages imported.",
            "Stopped. 1 of 2 source packages imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
    }

    [Fact]
    public void PackageImport_Stopped_NotChanged_HasNoDialog()
    {
        Check(new StopReport(0, 2, StopUnit.SourcePackagesImported, NotChanged),
            "Stopped. 0 of 2 source packages imported.",
            null);
    }

    [Fact]
    public void PackageImport_Stopped_AutoSaved_WithAnUnsavedSource()
    {
        Check(new StopReport(4, 5, StopUnit.SourcePackagesImported, new StopPackageState.AutoSaved(3, 5, 4)),
            "Stopped. 4 of 5 source packages imported.",
            "Stopped. 4 of 5 source packages imported.\n\n" +
            "3 of 5 source packages were imported and saved to the file. " +
            "The resources of the 4th package are in the package but are not saved.");
        Check(new StopReport(1, 2, StopUnit.SourcePackagesImported, new StopPackageState.AutoSaved(0, 2, 1)),
            "Stopped. 1 of 2 source packages imported.",
            "Stopped. 1 of 2 source packages imported.\n\n" +
            "No source package was saved to the file. The resources of the 1st package are in the package but are not saved.");
    }

    [Fact]
    public void PackageImport_Stopped_AutoSaved_AllSaved()
    {
        Check(new StopReport(3, 5, StopUnit.SourcePackagesImported, new StopPackageState.AutoSaved(3, 5, null)),
            "Stopped. 3 of 5 source packages imported.",
            "Stopped. 3 of 5 source packages imported.\n\n3 of 5 source packages were imported and saved to the file.");
        Check(new StopReport(2, 3, StopUnit.SourcePackagesImported, new StopPackageState.AutoSaved(1, 3, null)),
            "Stopped. 2 of 3 source packages imported.",
            "Stopped. 2 of 3 source packages imported.\n\n1 of 3 source packages were imported and saved to the file.");
    }

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(12, "12th")]
    [InlineData(13, "13th")]
    [InlineData(21, "21st")]
    [InlineData(22, "22nd")]
    [InlineData(23, "23rd")]
    [InlineData(111, "111th")]
    public void AutoSaved_NamesTheUnsavedSourceByItsPosition(int position, string ordinal)
    {
        new StopPackageState.AutoSaved(0, 200, position).Text.Should().Be(
            $"No source package was saved to the file. The resources of the {ordinal} package are in the package but " +
            "are not saved.");
    }

    // ---- Import DBC and its clean up ------------------------------------------------------------------------------

    [Fact]
    public void ImportDbc_StoppedBeforeTheCleanUp()
    {
        Check(new StopReport(2, 3, StopUnit.SourcePackagesImported, new StopPackageState.DbcCleanUpNotRun(UnsavedState)),
            "Stopped. 2 of 3 source packages imported.",
            "Stopped. 2 of 3 source packages imported.\n\n" +
            "The package has unsaved changes. Nothing was written to the file.\n\n" +
            "The DBC clean up did not run: duplicate string tables are not merged. " +
            "To merge them, use Resource > Clean Up DBC Import.");
        Check(new StopReport(1, 3, StopUnit.SourcePackagesImported,
                new StopPackageState.DbcCleanUpNotRun(new StopPackageState.AutoSaved(1, 3, null))),
            "Stopped. 1 of 3 source packages imported.",
            "Stopped. 1 of 3 source packages imported.\n\n" +
            "1 of 3 source packages were imported and saved to the file.\n\n" +
            "The DBC clean up did not run: duplicate string tables are not merged. " +
            "To merge them, use Resource > Clean Up DBC Import.");
    }

    [Fact]
    public void ImportDbc_StoppedBeforeTheCleanUp_NotChanged_HasNoDialog()
    {
        Check(new StopReport(0, 3, StopUnit.SourcePackagesImported, new StopPackageState.DbcCleanUpNotRun(NotChanged)),
            "Stopped. 0 of 3 source packages imported.",
            null);
    }

    [Fact]
    public void ImportDbc_CleanUpStopped()
    {
        Check(new StopReport(1, 3, StopUnit.DuplicateStringTablesMerged,
                new StopPackageState.DbcCleanUpNotFinished(2, 2, AutoSave: false)),
            "Stopped. 1 of 3 duplicate string tables merged.",
            "Stopped. 1 of 3 duplicate string tables merged.\n\n" +
            "2 of 2 source packages were imported. The package has unsaved changes. Nothing was written to the file.\n\n" +
            "The DBC clean up did not finish: the other duplicate string tables are not merged. " +
            "To finish it, use Resource > Clean Up DBC Import.");
        Check(new StopReport(1, 3, StopUnit.DuplicateStringTablesMerged,
                new StopPackageState.DbcCleanUpNotFinished(2, 2, AutoSave: true)),
            "Stopped. 1 of 3 duplicate string tables merged.",
            "Stopped. 1 of 3 duplicate string tables merged.\n\n" +
            "2 of 2 source packages were imported and saved to the file. The changes of the clean up are not saved.\n\n" +
            "The DBC clean up did not finish: the other duplicate string tables are not merged. " +
            "To finish it, use Resource > Clean Up DBC Import.");
    }

    [Fact]
    public void CleanUpDbc_Stopped()
    {
        Check(new StopReport(1, 2, StopUnit.DuplicateStringTablesMerged, new StopPackageState.CleanUpNotFinished()),
            "Stopped. 1 of 2 duplicate string tables merged.",
            "Stopped. 1 of 2 duplicate string tables merged.\n\n" +
            "The package has unsaved changes. Nothing was written to the file. " +
            "The other duplicate string tables are not merged.");
        Check(new StopReport(0, 2, StopUnit.DuplicateStringTablesMerged, NotChanged),
            "Stopped. 0 of 2 duplicate string tables merged.",
            null);
    }

    // ---- Batch Import ---------------------------------------------------------------------------------------------

    [Fact]
    public void BatchImport_StoppedInThePackages_NamesTheOtherFiles()
    {
        Check(new StopReport(1, 2, StopUnit.SourcePackagesImported, UnsavedState) { OtherFilesNotImported = 1 },
            "Stopped. 1 of 2 source packages imported. The other file was not imported.",
            "Stopped. 1 of 2 source packages imported. The other file was not imported.\n\n" +
            "The package has unsaved changes. Nothing was written to the file.");
        Check(new StopReport(0, 2, StopUnit.SourcePackagesImported, NotChanged) { OtherFilesNotImported = 1 },
            "Stopped. 0 of 2 source packages imported. The other file was not imported.",
            null);
        Check(new StopReport(0, 2, StopUnit.SourcePackagesImported, NotChanged) { OtherFilesNotImported = 3 },
            "Stopped. 0 of 2 source packages imported. The other 3 files were not imported.",
            null);
    }

    [Fact]
    public void BatchImport_StoppedInTheFiles()
    {
        Check(new StopReport(2, 4, StopUnit.FilesImported, UnsavedState),
            "Stopped. 2 of 4 files imported.",
            "Stopped. 2 of 4 files imported.\n\nThe package has unsaved changes. Nothing was written to the file.");
        Check(new StopReport(1, 2, StopUnit.FilesImported, NotChanged), "Stopped. 1 of 2 files imported.", null);
    }

    [Fact]
    public void BatchImport_StoppedInTheFiles_AfterAutoSavedPackages()
    {
        Check(new StopReport(1, 2, StopUnit.FilesImported, new StopPackageState.AutoSavedThenFilesUnsaved(2, 3)),
            "Stopped. 1 of 2 files imported.",
            "Stopped. 1 of 2 files imported.\n\n" +
            "2 of 3 source packages were imported and saved to the file. " +
            "The files imported after them are in the package but are not saved.");
        Check(new StopReport(0, 2, StopUnit.FilesImported, new StopPackageState.AutoSaved(2, 3, null)),
            "Stopped. 0 of 2 files imported.",
            "Stopped. 0 of 2 files imported.\n\n2 of 3 source packages were imported and saved to the file.");
    }

    [Fact]
    public void BatchImport_AReadThatDidNotAnswer_NamesTheFile()
    {
        const string file = "/loose/00B2D882_00000000_0000000000000006.bin";
        Check(new StopReport(1, 3, StopUnit.FilesImported, UnsavedState) { NoAnswerPath = file },
            $"Stopped waiting for {file}: it did not answer. 1 of 3 files imported.",
            $"Stopped waiting for {file}: it did not answer. 1 of 3 files imported.\n\n" +
            "The package has unsaved changes. Nothing was written to the file.");
    }

    // ---- Export to package ----------------------------------------------------------------------------------------

    [Fact]
    public void ExportToPackage_Stopped_AfterSomeResources()
    {
        Check(new StopReport(2, 4, StopUnit.ResourcesWrittenToPackage, NotChanged) { Target = "target.package" },
            "Stopped. 2 of 4 resources written to target.package.",
            null);
        Check(new StopReport(1, 3, StopUnit.ResourcesWrittenToPackage, NotChanged) { Target = "target.package" },
            "Stopped. 1 of 3 resources written to target.package.",
            null);
    }

    [Fact]
    public void ExportToPackage_Stopped_BeforeTheFirstResource()
    {
        Check(new StopReport(0, 3, StopUnit.ResourcesWrittenToPackage, NotChanged) { Target = "target.package" },
            "Stopped. 0 of 3 resources exported. Nothing was written to target.package.",
            null);
        Check(new StopReport(0, 2, StopUnit.ResourcesWrittenToPackage, NotChanged) { Target = "target.package" },
            "Stopped. 0 of 2 resources exported. Nothing was written to target.package.",
            null);
    }

    [Fact]
    public void ExportToPackage_WithNoTarget_Throws()
    {
        var report = new StopReport(1, 2, StopUnit.ResourcesWrittenToPackage, NotChanged);
        var summary = () => report.Summary;
        summary.Should().Throw<InvalidOperationException>();
    }

    // ---- The record -----------------------------------------------------------------------------------------------

    [Fact]
    public void Equality_ComparesEveryField_AndTheKindOfPackageState()
    {
        var report = new StopReport(1, 2, StopUnit.FilesImported, UnsavedState);
        report.Should().Be(new StopReport(1, 2, StopUnit.FilesImported, new StopPackageState.Unsaved()));
        report.Should().NotBe(report with { PackageState = NotChanged });
        report.Should().NotBe(report with { PackageState = new StopPackageState.CleanUpNotFinished() });
        report.Should().NotBe(report with { Done = 2 });
        report.Should().NotBe(report with { NoAnswerPath = "/a" });
        report.Should().NotBe(report with { OtherFilesNotImported = 1 });
        new StopPackageState.AutoSaved(1, 2, null).Should().NotBe(new StopPackageState.AutoSaved(1, 2, 2));
    }
}
