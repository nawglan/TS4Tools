using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// A clock that a test moves by hand (<see cref="MainWindowViewModel.Clock"/>). The timestamp, which measures
/// spans of time, and the time of day are set apart: <see cref="Advance"/> moves the first, and
/// <see cref="UtcNow"/> sets the second. With <see cref="AdvanceOnRead"/>, each read of the timestamp moves it first,
/// as if each step of the work that reads it took that time.
/// </summary>
internal sealed class ManualClock : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Add(ref _ticks, AdvanceOnRead.Ticks);

    public void Advance(TimeSpan time) => Interlocked.Add(ref _ticks, time.Ticks);

    /// <summary>The time that each read of the timestamp (<see cref="GetTimestamp"/>) moves it by first; zero by default.</summary>
    public TimeSpan AdvanceOnRead { get; set; }

    /// <summary>The time of day that <see cref="GetUtcNow"/> gives; null for the time of the system.</summary>
    public DateTimeOffset? UtcNow { get; set; }

    public override DateTimeOffset GetUtcNow() => UtcNow ?? base.GetUtcNow();

    /// <summary>Moves the clock past the quiet time of the exit question.</summary>
    public void PassQuietTime() => Advance(MainWindowViewModel.ExitOfferQuietTime);
}
