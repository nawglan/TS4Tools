// Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container that the Blender
// exchange carries). This file finds the Blender install that TS4Tools runs.

namespace TS4Tools.Blender;

/// <summary>A Blender executable that <see cref="BlenderLocator"/> found, with its version.</summary>
/// <param name="Path">The full path of the executable.</param>
/// <param name="Version">The version that <c>blender --version</c> printed.</param>
public sealed record BlenderInstall(string Path, Version Version);

/// <summary>Finds a Blender install and checks its version.</summary>
public static partial class BlenderLocator
{
    /// <summary>The environment variable that names the Blender executable.</summary>
    public const string EnvironmentVariable = "TS4TOOLS_BLENDER";

    /// <summary>The oldest Blender that TS4Tools runs (the version that saved the older Sims 4 Studio samples).</summary>
    public static readonly Version MinimumVersion = new(4, 5);

    /// <summary>The seconds of the time limit of <c>blender --version</c>. A constant, so that the help of the command
    /// names the value that the code uses.</summary>
    internal const int VersionTimeoutSeconds = 10;

    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(VersionTimeoutSeconds);
    private const int MaxShownLineLength = 100;

    /// <summary>
    /// Finds Blender. The places, in this order: <paramref name="explicitPath"/> (the <c>--blender</c> option), the
    /// environment variable <see cref="EnvironmentVariable"/>, and <c>blender</c> on <c>PATH</c>. The first place that is
    /// given is the one used: when it does not hold a usable Blender, the method fails and does not try the next place,
    /// so that a wrong setting is reported and not replaced by another Blender in silence. The method runs
    /// <c>&lt;path&gt; --version</c> (10 seconds at most) and reads <c>Blender &lt;major&gt;.&lt;minor&gt;.&lt;patch&gt;</c>
    /// from the first line.
    /// </summary>
    /// <exception cref="BlenderNotFoundException">No usable Blender: the message names the three places, what was
    /// wrong with each, and <see cref="MinimumVersion"/>.</exception>
    public static async Task<BlenderInstall> FindAsync(string? explicitPath, CancellationToken cancellationToken)
    {
        const string ExplicitPlace = "the given path (--blender)";
        const string PathPlace = "'blender' on PATH";
        const string EnvPlace = EnvironmentVariable;

        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            var (install, problem) = await TryAsync(explicitPath, cancellationToken).ConfigureAwait(false);
            return install ?? throw NotFound(
                $"{ExplicitPlace} '{explicitPath}': {problem}",
                $"{EnvPlace}: not used, because --blender was given",
                $"{PathPlace}: not used, because --blender was given");
        }

        var fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment))
        {
            var (install, problem) = await TryAsync(fromEnvironment, cancellationToken).ConfigureAwait(false);
            return install ?? throw NotFound(
                $"{ExplicitPlace}: not given",
                $"{EnvPlace} '{fromEnvironment}': {problem}",
                $"{PathPlace}: not used, because {EnvPlace} is set");
        }

        var onPath = FindOnPath();
        if (onPath is null)
            throw NotFound($"{ExplicitPlace}: not given", $"{EnvPlace}: not set", $"{PathPlace}: not found");
        var (found, reason) = await TryAsync(onPath, cancellationToken).ConfigureAwait(false);
        return found ?? throw NotFound(
            $"{ExplicitPlace}: not given", $"{EnvPlace}: not set", $"{PathPlace} '{onPath}': {reason}");
    }

    /// <summary>
    /// The version in the first line of the output of <c>blender --version</c> (<c>Blender 5.3.1</c>), or null when the
    /// first line is not of that form.
    /// </summary>
    internal static Version? ParseVersion(string versionOutput)
    {
        ArgumentNullException.ThrowIfNull(versionOutput);
        int end = versionOutput.IndexOfAny(['\r', '\n']);
        var firstLine = end < 0 ? versionOutput : versionOutput[..end];
        var match = VersionLine().Match(firstLine);
        if (!match.Success)
            return null;
        var parts = new int[3];
        for (int i = 0; i < 3; i++)
        {
            if (!int.TryParse(match.Groups[i + 1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out parts[i]))
                return null;
        }
        return new Version(parts[0], parts[1], parts[2]);
    }

    [GeneratedRegex(@"^Blender (\d+)\.(\d+)\.(\d+)(?:\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex VersionLine();

    /// <summary>Checks one candidate: the install, or null and the reason that it is not usable.</summary>
    private static async Task<(BlenderInstall? Install, string? Problem)> TryAsync(string path,
        CancellationToken cancellationToken)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (null, "not a valid path");
        }
        if (Directory.Exists(fullPath))
            return (null, "it is a folder; give the Blender executable in it");
        if (!File.Exists(fullPath))
            return (null, "the file does not exist");

        BlenderRunner.ProcessResult result;
        try
        {
            result = await BlenderRunner.RunProcessAsync(fullPath, ["--version"], VersionTimeout, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // The reason of the system says what to repair, for example "Permission denied" for a file that has no
            // execute permission.
            return (null, $"the file cannot be started ({ex.Message})");
        }
        if (result.ExitCode is null)
            return (null, $"'--version' did not finish within {VersionTimeout.TotalSeconds:0} seconds");

        var output = string.Join('\n', result.StdoutLines);
        var version = ParseVersion(output);
        if (version is null)
        {
            var firstLine = result.StdoutLines.Count > 0 ? result.StdoutLines[0] : "";
            if (firstLine.Length > MaxShownLineLength)
                firstLine = firstLine[..MaxShownLineLength] + "...";
            return (null, $"not Blender ('--version' printed '{firstLine}')");
        }
        if (version < MinimumVersion)
            return (null, $"Blender {version} is too old");
        return (new BlenderInstall(fullPath, version), null);
    }

    /// <summary>The first <c>blender</c> (on Windows <c>blender.exe</c>) in the folders of <c>PATH</c>, or null.</summary>
    private static string? FindOnPath()
    {
        var folders = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(folders))
            return null;
        var name = OperatingSystem.IsWindows() ? "blender.exe" : "blender";
        foreach (var folder in folders.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(folder.Trim('"'), name);
                if (File.Exists(candidate))
                    return Path.GetFullPath(candidate);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // A folder name that is not a valid path: skip it.
            }
        }
        return null;
    }

    private static BlenderNotFoundException NotFound(string explicitPlace, string environmentPlace, string pathPlace) =>
        new($"no usable Blender was found; TS4Tools needs Blender {MinimumVersion} or later. "
            + $"Tried, in this order: {explicitPlace}; {environmentPlace}; {pathPlace}. "
            + $"Install Blender, or give its executable with --blender or the environment variable {EnvironmentVariable}.");
}
