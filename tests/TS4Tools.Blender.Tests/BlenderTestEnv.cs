// Source: no legacy counterpart (test helper; s4pe has no Blender support).

using TS4Tools.Wrappers.Tests.RealData;

namespace TS4Tools.Blender.Tests;

/// <summary>
/// The outside files that the Blender tests need. None of them is part of the repository, and each test that needs
/// one skips when it is absent: Blender (<c>TS4TOOLS_BLENDER</c>), the Sims 4 Studio samples
/// (<c>TS4TOOLS_S4S_SAMPLES</c>) and the game install (<c>TS4TOOLS_GAME_DIR</c>).
/// </summary>
internal static class BlenderTestEnv
{
    /// <summary>The Blender executable that <see cref="BlenderLocator.EnvironmentVariable"/> names, or null when the
    /// variable is not set or the file does not exist.</summary>
    public static string? BlenderPath
    {
        get
        {
            var path = Environment.GetEnvironmentVariable(BlenderLocator.EnvironmentVariable);
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
        }
    }

    /// <summary>A runner for <see cref="BlenderPath"/>. Call it after a skip on a null <see cref="BlenderPath"/>.</summary>
    public static async Task<BlenderRunner> RunnerAsync()
    {
        var path = BlenderPath ?? throw new InvalidOperationException(
            $"{BlenderLocator.EnvironmentVariable} does not name a Blender executable");
        var install = await BlenderLocator.FindAsync(path, CancellationToken.None);
        return new BlenderRunner(install);
    }

    /// <summary>The full path of a Sims 4 Studio sample, or null when it does not exist (the rule of
    /// <see cref="S4sSamples.Path"/>).</summary>
    public static string? Sample(string fileName) => S4sSamples.Path(fileName);

    /// <summary>The full path of a file of the game install (<c>TS4TOOLS_GAME_DIR</c>), or null when the variable is
    /// not set or the file does not exist.</summary>
    public static string? GamePackage(string relative)
    {
        var gameDir = Environment.GetEnvironmentVariable("TS4TOOLS_GAME_DIR");
        if (string.IsNullOrWhiteSpace(gameDir))
            return null;
        var path = Path.Combine(gameDir, relative);
        return File.Exists(path) ? path : null;
    }
}
