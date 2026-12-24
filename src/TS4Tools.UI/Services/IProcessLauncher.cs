namespace TS4Tools.UI.Services;

/// <summary>
/// Starts external programs (text and hex editors) and waits for them to exit.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/MainForm.cs lines 1226-1253 (EditOte starts the text editor
/// with UseShellExecute = false) and legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 259-278.
/// </remarks>
public interface IProcessLauncher
{
    /// <summary>
    /// Runs a program and completes when it exits.
    /// </summary>
    /// <param name="command">The program to run.</param>
    /// <param name="arguments">Its command line.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The exit code.</returns>
    /// <exception cref="InvalidOperationException">The program could not be started.</exception>
    Task<int> RunAsync(string command, string arguments, CancellationToken cancellationToken = default);
}

/// <summary>The operating system implementation of <see cref="IProcessLauncher"/>.</summary>
public sealed class ProcessLauncher : IProcessLauncher
{
    /// <summary>The shared instance.</summary>
    public static ProcessLauncher Instance { get; } = new();

    /// <summary>
    /// The path of a file as the command line of an editor: in quotes when the setting of the editor asks for
    /// them, and also when the path has white space.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="wantsQuotes">The "wants quotes" setting of the editor.</param>
    /// <remarks>
    /// Planned difference from legacy: legacy puts the path in quotes only when the setting is on
    /// (legacy_references/Sims4Tools/s4pi Extras/Helpers/Helpers.cs lines 207-215, HelperManager.Edit: the
    /// variable <c>quote</c> is a quote only when <c>wantsQuotes</c> is true). Its files are in the temporary folder,
    /// whose path has no space on most systems. The files of external edits are now below the Documents folder
    /// (<see cref="ExternalEditFolder"/>), and that path often has a space on Windows (a profile name of two
    /// words, or a OneDrive folder of an organization). A path with white space and no quotes reaches the editor
    /// as two or more arguments, and the editor opens no file. So such a path always gets quotes.
    /// </remarks>
    internal static string PathArgument(string path, bool wantsQuotes) =>
        wantsQuotes || path.Any(char.IsWhiteSpace) ? $"\"{path}\"" : path;

    public async Task<int> RunAsync(string command, string arguments, CancellationToken cancellationToken = default)
    {
        using var process = new Process();
        process.StartInfo.FileName = command;
        process.StartInfo.Arguments = arguments;
        process.StartInfo.UseShellExecute = false;

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to start '{command}': {ErrorText.Of(ex)}", ex);
        }

        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return process.ExitCode;
    }
}
