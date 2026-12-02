namespace TS4Tools.Package;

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
