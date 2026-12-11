// Source: no legacy counterpart (test helper; s4pe has no Blender support). Runs Scripts/make_test_blend.py, the
// test-only script that makes a changed copy of a .blend. TS4Tools.Cli.Tests links this file (one copy of the code).

namespace TS4Tools.Blender.Tests;

/// <summary>Makes test .blend files that need a change inside Blender (see Scripts/make_test_blend.py).</summary>
internal static class TestBlendMaker
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Opens <paramref name="source"/> in <paramref name="blender"/>, applies <paramref name="changes"/> in order and
    /// saves a copy to <paramref name="output"/>. Blender never saves <paramref name="source"/>.
    /// </summary>
    /// <param name="changes">Names of the changes of make_test_blend.py: second-armature, fps24, shift10, extend40,
    /// manual-range, move-object, unassign-slot (and the others that the script lists).</param>
    public static async Task MakeAsync(string blender, string source, string output, params string[] changes)
    {
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(output), StringComparison.Ordinal))
            throw new ArgumentException("The output must not be the source file.", nameof(output));
        if (File.Exists(output))
            throw new ArgumentException("The output must be a new file.", nameof(output));
        var script = Path.Combine(AppContext.BaseDirectory, "Scripts", "make_test_blend.py");

        var start = new ProcessStartInfo(blender)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // The Blender arguments of the plan, in its order.
        string[] arguments =
        [
            "--background", "--factory-startup", "--disable-autoexec", "--python-exit-code", "1", source,
            "--python", script, "--", output, .. changes,
        ];
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Blender did not start.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using (var limit = new CancellationTokenSource(s_timeout))
        {
            try
            {
                await process.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException($"make_test_blend.py did not finish within {s_timeout}.");
            }
        }
        string text = await stdout + await stderr;
        if (process.ExitCode != 0 || !File.Exists(output))
            throw new InvalidOperationException($"make_test_blend.py failed with exit code {process.ExitCode}:\n{text}");
    }
}
