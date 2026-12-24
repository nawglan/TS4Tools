namespace TS4Tools.UI.ViewModels;

/// <summary>
/// The report of a batch that the user stopped: how many items it did, out of how many, what it did to them, and what
/// the stop means for the package. It builds the text of the status bar (<see cref="Summary"/>) and of the dialog
/// (<see cref="DialogText"/>). All the texts of a stop report are made here, so the tests can compare the record and
/// not the text (GitHub issue 172).
/// </summary>
/// <param name="Done">Items done before the stop.</param>
/// <param name="Total">Items the batch had to do.</param>
/// <param name="Unit">The items and what was done to them.</param>
/// <param name="PackageState">What the stop means for the package and its file.</param>
internal sealed record StopReport(int Done, int Total, StopUnit Unit, StopPackageState PackageState)
{
    /// <summary>
    /// The reason why a read of the package failed and ended the batch, or null. Duplicate sets it. With one item the
    /// summary is "Resource not duplicated: reason", else the reason follows the counts.
    /// </summary>
    public string? ReadFailure { get; init; }

    /// <summary>The files of a Batch Import that were not imported because the stop came before them. 0 if none.</summary>
    public int OtherFilesNotImported { get; init; }

    /// <summary>
    /// The file whose read the Stop abandoned because it did not answer, or null. The summary then names the file in
    /// place of "Stopped.".
    /// </summary>
    public string? NoAnswerPath { get; init; }

    /// <summary>The file name of the target package, for <see cref="StopUnit.ResourcesWrittenToPackage"/> only.</summary>
    public string? Target { get; init; }

    /// <summary>The text of the status bar, such as "Stopped. 12 of 40 resources duplicated."</summary>
    /// <exception cref="InvalidOperationException">The unit is
    /// <see cref="StopUnit.ResourcesWrittenToPackage"/> and <see cref="Target"/> is null.</exception>
    public string Summary
    {
        get
        {
            if (ReadFailure is { } reason && Total == 1)
            {
                return $"Resource not {PastParticiple(Unit)}: {reason}";
            }

            var counts = Unit == StopUnit.ResourcesWrittenToPackage
                ? WrittenToPackageCounts()
                : $"{Done:N0} of {Total:N0} {Noun(Unit)} {PastParticiple(Unit)}.";
            var text = NoAnswerPath is { } path
                ? MainWindowViewModel.ReadNoAnswerStatus(path, counts)
                : $"Stopped. {counts}";
            if (ReadFailure != null)
            {
                text += $" A resource could not be read: {ReadFailure}";
            }
            if (OtherFilesNotImported > 0)
            {
                text += OtherFilesNotImported == 1
                    ? " The other file was not imported."
                    : $" The other {OtherFilesNotImported:N0} files were not imported.";
            }
            return text;
        }
    }

    /// <summary>
    /// The text of the dialog: the summary and what the stop means for the package. Null if the batch did not change
    /// the package. Then the status bar is the only report.
    /// </summary>
    public string? DialogText => PackageState.Text is { } state ? $"{Summary}\n\n{state}" : null;

    /// <summary>The counts of an Export to package. When nothing was written, the text says so.</summary>
    private string WrittenToPackageCounts()
    {
        var target = Target ?? throw new InvalidOperationException("An export to a package needs its target.");
        return Done > 0
            ? $"{Done:N0} of {Total:N0} resources written to {target}."
            : $"0 of {Total:N0} resources exported. Nothing was written to {target}.";
    }

    /// <summary>The plural noun of the items, such as "resources".</summary>
    private static string Noun(StopUnit unit) => unit switch
    {
        StopUnit.ResourcesDuplicated or StopUnit.ResourcesPasted or StopUnit.ResourcesWrittenToPackage => "resources",
        StopUnit.SourcePackagesImported => "source packages",
        StopUnit.ThumbnailsImported => "thumbnails",
        StopUnit.FilesImported => "files",
        StopUnit.DuplicateStringTablesMerged => "duplicate string tables",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    /// <summary>What was done to the items, such as "duplicated".</summary>
    private static string PastParticiple(StopUnit unit) => unit switch
    {
        StopUnit.ResourcesDuplicated => "duplicated",
        StopUnit.ResourcesPasted => "pasted",
        StopUnit.SourcePackagesImported or StopUnit.ThumbnailsImported or StopUnit.FilesImported => "imported",
        StopUnit.DuplicateStringTablesMerged => "merged",
        StopUnit.ResourcesWrittenToPackage => "written",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };
}

/// <summary>The items of a stopped batch and what was done to them.</summary>
internal enum StopUnit
{
    /// <summary>"resources duplicated" (Duplicate).</summary>
    ResourcesDuplicated,

    /// <summary>"resources pasted" (Paste).</summary>
    ResourcesPasted,

    /// <summary>"source packages imported" (Import from package, Import DBC, the packages of a Batch Import).</summary>
    SourcePackagesImported,

    /// <summary>"thumbnails imported" (Import thumbnails).</summary>
    ThumbnailsImported,

    /// <summary>"files imported" (the files of a Batch Import that are not packages).</summary>
    FilesImported,

    /// <summary>"duplicate string tables merged" (the DBC clean up).</summary>
    DuplicateStringTablesMerged,

    /// <summary>
    /// "resources written to" the target package (Export to package). It needs <see cref="StopReport.Target"/>.
    /// </summary>
    ResourcesWrittenToPackage,
}

/// <summary>
/// What a stop means for the open package and its file. Each kind makes its own text (<see cref="Text"/>). Null text
/// means that the batch did not change the package, so the stop shows no dialog.
/// </summary>
internal abstract record StopPackageState
{
    /// <summary>The text for a batch that changed the package and did not save it.</summary>
    internal const string UnsavedNothingWritten = "The package has unsaved changes. Nothing was written to the file.";

    /// <summary>The command that runs the DBC clean up on its own, as the message after a stop names it.</summary>
    internal const string DbcCleanUpCommandName = "Resource > Clean Up DBC Import";

    /// <summary>What a DBC import that ended before its clean up means for the string tables.</summary>
    internal const string DbcCleanUpDidNotRun =
        "The DBC clean up did not run: duplicate string tables are not merged. To merge them, use " +
        DbcCleanUpCommandName + ".";

    /// <summary>What a DBC import whose clean up was stopped means for the string tables.</summary>
    internal const string DbcCleanUpDidNotFinish =
        "The DBC clean up did not finish: the other duplicate string tables are not merged. To finish it, use " +
        DbcCleanUpCommandName + ".";

    private StopPackageState()
    {
    }

    /// <summary>What the stop means for the package and its file. Null if the batch did not change the package.</summary>
    public abstract string? Text { get; }

    /// <summary>The batch did not change the package. No dialog.</summary>
    internal sealed record NotChanged : StopPackageState
    {
        /// <inheritdoc/>
        public override string? Text => null;
    }

    /// <summary>The batch changed the package and did not save it.</summary>
    internal sealed record Unsaved : StopPackageState
    {
        /// <inheritdoc/>
        public override string Text => UnsavedNothingWritten;
    }

    /// <summary>
    /// An import with auto-save: which source packages were saved to the file, and which one is in the package but is
    /// not saved.
    /// </summary>
    /// <param name="Saved">The source packages that were imported and saved to the file.</param>
    /// <param name="Sources">The source packages in the list.</param>
    /// <param name="UnsavedPosition">The position (from 1) in the list of the source package whose resources are in
    /// the package but are not saved, or null if none.</param>
    internal sealed record AutoSaved(int Saved, int Sources, int? UnsavedPosition) : StopPackageState
    {
        /// <inheritdoc/>
        public override string Text
        {
            get
            {
                var saved = Saved == 0
                    ? "No source package was saved to the file."
                    : $"{Saved:N0} of {Sources:N0} source packages were imported and saved to the file.";
                return UnsavedPosition is { } unsaved
                    ? $"{saved} The resources of the {Ordinal(unsaved)} package are in the package but are not saved."
                    : saved;
            }
        }
    }

    /// <summary>
    /// A Batch Import with auto-save: some source packages were saved to the file, and the files imported after them
    /// are not saved.
    /// </summary>
    /// <param name="Saved">The source packages that were imported and saved to the file (more than 0).</param>
    /// <param name="Sources">The source packages in the list.</param>
    internal sealed record AutoSavedThenFilesUnsaved(int Saved, int Sources) : StopPackageState
    {
        /// <inheritdoc/>
        public override string Text =>
            $"{Saved:N0} of {Sources:N0} source packages were imported and saved to the file. " +
            "The files imported after them are in the package but are not saved.";
    }

    /// <summary>
    /// An Import DBC that was stopped before its clean up: the state of the import, then that the clean up did not
    /// run. No dialog if the import did not change the package.
    /// </summary>
    /// <param name="Import">The state after the import of the packages.</param>
    internal sealed record DbcCleanUpNotRun(StopPackageState Import) : StopPackageState
    {
        /// <inheritdoc/>
        public override string? Text => Import.Text is { } import ? $"{import}\n\n{DbcCleanUpDidNotRun}" : null;
    }

    /// <summary>
    /// An Import DBC whose clean up was stopped: what was imported (and saved), then that the clean up did not finish.
    /// </summary>
    /// <param name="Imported">The source packages imported. With auto-save, the source packages imported and saved
    /// to the file.</param>
    /// <param name="Sources">The source packages in the list.</param>
    /// <param name="AutoSave">Whether the import saved the package after each source package.</param>
    internal sealed record DbcCleanUpNotFinished(int Imported, int Sources, bool AutoSave) : StopPackageState
    {
        /// <inheritdoc/>
        public override string Text
        {
            get
            {
                var imported = AutoSave
                    ? $"{Imported:N0} of {Sources:N0} source packages were imported and saved to the file. " +
                      "The changes of the clean up are not saved."
                    : $"{Imported:N0} of {Sources:N0} source packages were imported. {UnsavedNothingWritten}";
                return $"{imported}\n\n{DbcCleanUpDidNotFinish}";
            }
        }
    }

    /// <summary>
    /// The command Clean Up DBC Import was stopped after it merged some string tables: they are not saved, and the
    /// others are not merged.
    /// </summary>
    internal sealed record CleanUpNotFinished : StopPackageState
    {
        /// <inheritdoc/>
        public override string Text => $"{UnsavedNothingWritten} The other duplicate string tables are not merged.";
    }

    /// <summary>"1st", "2nd", "3rd", "4th", "11th", "21st", ...</summary>
    private static string Ordinal(int n)
    {
        var suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th",
        };
        return $"{n:N0}{suffix}";
    }
}
