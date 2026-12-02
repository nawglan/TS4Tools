namespace TS4Tools.Package;

/// <summary>
/// The stage of a package save that a <see cref="PackageSaveProgress"/> report describes.
/// </summary>
/// <remarks>
/// No legacy counterpart: legacy s4pi saves without reporting progress (Package.cs lines 54-174) and s4pe only
/// shows a wait cursor (MainForm.cs lines 853-863).
/// A later version can add phases, and a new phase can count in a different unit. A receiver must not treat an
/// unknown phase as one that it knows: show it without a unit, for example as a share of the total.
/// </remarks>
public enum PackageSavePhase
{
    /// <summary>
    /// The resources are being written to the new package image. <see cref="PackageSaveProgress.Completed"/> and
    /// <see cref="PackageSaveProgress.Total"/> count resources; entries marked deleted are not counted.
    /// </summary>
    WritingResources,

    /// <summary>
    /// An in-place save (<see cref="DbpfPackage.SaveAsync(IProgress{PackageSaveProgress}?, CancellationToken)"/>) is
    /// copying the finished image from its temporary file over the package's own file.
    /// <see cref="PackageSaveProgress.Completed"/> and <see cref="PackageSaveProgress.Total"/> count bytes.
    /// </summary>
    ReplacingFile,
}

/// <summary>
/// Progress of a package save, reported through an <see cref="IProgress{T}"/> passed to
/// <see cref="DbpfPackage.SaveAsync(IProgress{PackageSaveProgress}?, CancellationToken)"/>,
/// <see cref="DbpfPackage.SaveAsAsync(string, IProgress{PackageSaveProgress}?, CancellationToken)"/> or
/// <see cref="DbpfPackage.SaveToStreamAsync(Stream, IProgress{PackageSaveProgress}?, CancellationToken)"/>.
/// </summary>
/// <remarks>
/// Each phase starts with a report of 0 and ends with a report where <see cref="Completed"/> equals
/// <see cref="Total"/>. In between, reports are thinned out (about one per 0.1 %), so a package with tens of
/// thousands of resources does not produce one report per resource.
/// No legacy counterpart: legacy s4pi saves without reporting progress (Package.cs lines 54-174).
/// The three positional members are fixed. A later version adds data only as properties with an init accessor, so
/// that the constructor and the deconstruction that callers use do not change.
/// </remarks>
/// <param name="Phase">The stage of the save; it sets the unit of <see cref="Completed"/> and <see cref="Total"/>.</param>
/// <param name="Completed">Resources written, or bytes copied, so far.</param>
/// <param name="Total">Resources to write, or bytes to copy, in this phase.</param>
public readonly record struct PackageSaveProgress(PackageSavePhase Phase, long Completed, long Total);

/// <summary>
/// Thins out the progress reports of one save phase: it reports the first and the last value and otherwise only
/// when the completed share moves to the next 1/1000.
/// </summary>
/// <remarks>No legacy counterpart (see <see cref="PackageSaveProgress"/>).</remarks>
internal sealed class SaveProgressThrottle
{
    private const long Steps = 1000;

    private IProgress<PackageSaveProgress>? _progress;
    private readonly PackageSavePhase _phase;
    private readonly long _total;
    private readonly bool _ignoreReporterErrors;
    private long _lastStep = -1;

    /// <param name="progress">The caller's progress; null reports nothing.</param>
    /// <param name="phase">The phase all reports carry.</param>
    /// <param name="total">The total of the phase.</param>
    /// <param name="ignoreReporterErrors">
    /// Swallow an exception thrown by <paramref name="progress"/> and stop reporting. Used while a save overwrites the
    /// package's own file: that copy must not be interrupted, or the file would be left half-written.
    /// </param>
    public SaveProgressThrottle(IProgress<PackageSaveProgress>? progress, PackageSavePhase phase, long total, bool ignoreReporterErrors = false)
    {
        _progress = progress;
        _phase = phase;
        _total = Math.Max(total, 0);
        _ignoreReporterErrors = ignoreReporterErrors;
    }

    /// <summary>Reports <paramref name="completed"/> if it reaches a new step or completes the phase.</summary>
    public void Report(long completed)
    {
        if (_progress == null) return;

        long step = _total == 0 ? Steps : Math.Clamp(completed, 0, _total) * Steps / _total;
        if (step == _lastStep && completed != _total) return;
        _lastStep = step;

        var value = new PackageSaveProgress(_phase, completed, _total);
        if (!_ignoreReporterErrors)
        {
            _progress.Report(value);
            return;
        }

        try
        {
            _progress.Report(value);
        }
#pragma warning disable CA1031 // A progress reporter must not be able to interrupt the overwrite of the package file.
        catch (Exception)
#pragma warning restore CA1031
        {
            _progress = null;
        }
    }
}
