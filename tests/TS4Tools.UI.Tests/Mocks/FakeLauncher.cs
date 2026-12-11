using TS4Tools.UI.Services;

namespace TS4Tools.UI.Tests.Mocks;

/// <summary>
/// The one scripted <see cref="IProcessLauncher"/> of the tests: it starts no program. It records each run in
/// <see cref="Runs"/>, calls the callback, and returns exit code 0. An exception of the callback is not hidden: it
/// reaches the caller of <see cref="RunAsync"/> as a faulted task, for a callback that throws at once and for one that
/// throws after an await. The test then fails where the callback failed.
/// </summary>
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
        if (onRun != null) await onRun(command, arguments);
        return 0;
    }
}
