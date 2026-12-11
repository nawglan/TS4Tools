using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// The one scripted <see cref="IProcessLauncher"/> of the tests: it starts no program. It records each run in
/// <see cref="Runs"/>, calls the callback, and returns exit code 0.
/// </summary>
/// <remarks>
/// An exception of the callback reaches the caller of <see cref="RunAsync"/> as a faulted task, for a callback that
/// throws at once and for one that throws after an await. A test uses that to make the start of the program fail.
/// The view model catches the exception and reports it in the status bar, so an assertion that fails inside the
/// callback does not reach the test that way. It still fails the test: see <see cref="FakeFailures"/>.
/// </remarks>
/// <param name="onRun">The callback that gets the command and the arguments, or null for a run that does nothing.</param>
public sealed class FakeLauncher(Func<string, string, Task>? onRun = null) : IProcessLauncher
{
    /// <summary>Makes a launcher with a callback that gets only the arguments.</summary>
    public FakeLauncher(Func<string, Task> onRun) : this((_, arguments) => onRun(arguments)) { }

    /// <summary>The command and the arguments of every run, in order.</summary>
    public List<(string Command, string Arguments)> Runs { get; } = [];

    /// <inheritdoc/>
    public async Task<int> RunAsync(string command, string arguments, CancellationToken cancellationToken = default)
    {
        Runs.Add((command, arguments));
        if (onRun != null)
        {
            await FakeFailures.RunAsync(nameof(FakeLauncher), () => onRun(command, arguments), FakeFailureScope.AssertionsOnly);
        }
        return 0;
    }
}
