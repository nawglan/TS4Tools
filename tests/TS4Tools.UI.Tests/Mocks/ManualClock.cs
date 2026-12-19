using TS4Tools.UI.ViewModels;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>A clock that a test moves by hand (<see cref="MainWindowViewModel.Clock"/>).</summary>
internal sealed class ManualClock : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _ticks;

    public void Advance(TimeSpan time) => _ticks += time.Ticks;

    /// <summary>Moves the clock past the quiet time of the exit question.</summary>
    public void PassQuietTime() => Advance(MainWindowViewModel.ExitOfferQuietTime);
}
