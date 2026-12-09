// No legacy equivalent: s4pe (legacy_references/Sims4Tools/s4pe/) is GUI-only and has no Blender support. The nearest
// legacy code is the clip container that the Blender exchange carries:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs. Finding and running Blender is in
// TS4Tools.Blender (BlenderLocator, BlenderRunner). This is the only command that needs Blender.

using TS4Tools.Blender;

namespace TS4Tools.Cli.Commands;

/// <summary><c>ts4tools blender &lt;action&gt; ...</c>: work with Blender (4.5 or later).</summary>
internal static class BlenderCommand
{
    public static readonly CommandSpec Spec = new(
        "blender",
        "ts4tools blender <action> [options]",
        "Find Blender and exchange animations with it (needs Blender 4.5 or later).",
        $$"""
        Actions:
          blender check   Find Blender and print its version and path. Exit 1 when none is found.

        This is the only command that needs Blender. The tool looks for it in this order, and uses the
        first place that is given:
          1. --blender <path>
          2. the environment variable {{BlenderLocator.EnvironmentVariable}}
          3. 'blender' on PATH

        Blender runs in the background with --factory-startup and --disable-autoexec: the user's
        Blender settings and add-ons are not used, and no script that a .blend file holds runs.
        All messages, and the lines of Blender's output that the tool shows, go to stderr.

        Options:
          --blender <path>  The Blender executable.
        """,
        1, 1, [], ["--blender"]);

    public static async Task<int> RunAsync(ParsedArgs args, CliContext context)
    {
        string action = args.Positionals[0];
        return action switch
        {
            "check" => await CheckAsync(args, context).ConfigureAwait(false),
            _ => throw new UsageException($"unknown action '{action}' for 'blender' (check)"),
        };
    }

    private static async Task<int> CheckAsync(ParsedArgs args, CliContext context)
    {
        try
        {
            var install = await BlenderLocator.FindAsync(args.Get("--blender"), context.CancellationToken)
                .ConfigureAwait(false);
            context.Err.WriteLine($"Blender {install.Version} at {install.Path}");
            return ExitCodes.Success;
        }
        catch (BlenderNotFoundException ex)
        {
            context.Err.WriteLine("error: " + context.Redactor.Redact(ex.Message));
            return ExitCodes.Failure;
        }
    }
}
