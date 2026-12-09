// Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container that the Blender
// exchange carries) and S3CLIP/Frame.cs lines 173-180 (the Sims 3 Unpack/Pack of frame values). This file moves
// rigs and animations between TS4Tools and a .blend file through the script mode of Scripts/ts4tools_blender.py.

using TS4Tools.Wrappers;

namespace TS4Tools.Blender;

/// <summary>
/// What a .blend holds. CurveKeyCounts: for each bone that has curves, the number of keys of its location,
/// rotation_quaternion and scale curves (the largest count over the components).
/// </summary>
/// <param name="Animation">The rest pose of the armature and, when there is an action, one key for each tick and
/// bone, in game coordinates.</param>
/// <param name="Armature">The name of the armature object that was read.</param>
/// <param name="Action">The name of the action that was read, or null when the armature has none.</param>
/// <param name="CurveKeyCounts">The key counts of the curves of the action, by bone name.</param>
public sealed record BlendContent(ClipAnimation Animation, string Armature, string? Action,
    IReadOnlyDictionary<string, (int Location, int Rotation, int Scale)> CurveKeyCounts)
{
    /// <summary>The text of each <c>TS4TOOLS-WARNING: </c> line of the script, without the prefix (for example: the
    /// armature object is moved, rotated or scaled in the scene).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Reads and writes .blend files with Blender (<see cref="BlenderRunner"/>).</summary>
public static partial class BlenderClipExchange
{
    private const string WarningPrefix = "TS4TOOLS-WARNING: ";

    /// <summary>The most keys that a curve can report (a key count above the tick limit is not a clip).</summary>
    private const int MaxCurveKeys = 1_000_000;

    /// <summary>
    /// Reads the armature and its action from a .blend. Blender opens the file and does not save it. The armature is
    /// <paramref name="armature"/>, or the only armature object of the file; the action is <paramref name="action"/>,
    /// or the action of the armature. Each frame of the action becomes a tick, the first frame tick 0.
    /// </summary>
    /// <exception cref="BlenderScriptException">The script refused the file (no armature or several, an unknown action,
    /// a scene that does not run at 30 frames per second) or Blender failed.</exception>
    /// <exception cref="InvalidDataException">The exchange file that the script wrote is not valid.</exception>
    public static async Task<BlendContent> ReadAsync(BlenderRunner runner, string blendPath, string? armature,
        string? action, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentException.ThrowIfNullOrWhiteSpace(blendPath);
        if (!File.Exists(blendPath))
            throw new FileNotFoundException("The .blend file does not exist.", blendPath);
        // A full path: a relative name that starts with '-' would reach Blender as an option. The other paths of the
        // run (the script, the exchange file, the built file) are full paths in a temporary folder.
        blendPath = Path.GetFullPath(blendPath);

        var folder = Directory.CreateTempSubdirectory("ts4tools-blend-read-");
        try
        {
            var json = Path.Combine(folder.FullName, "exchange.json");
            List<string> args = [json];
            if (armature is not null)
                args.AddRange(["--armature", armature]);
            if (action is not null)
                args.AddRange(["--action", action]);

            var output = await runner.RunAsync("read", blendPath, args, timeout, cancellationToken).ConfigureAwait(false);
            var warnings = output.Split('\n').Select(l => l.TrimEnd('\r'))
                .Where(l => l.StartsWith(WarningPrefix, StringComparison.Ordinal))
                .Select(l => l[WarningPrefix.Length..]).ToList();

            if (!File.Exists(json))
                throw new InvalidDataException("Blender finished but wrote no exchange file.");
            ClipAnimation animation;
            await using (var stream = File.OpenRead(json))
                animation = BlenderExchange.Read(stream);
            await using (var stream = File.OpenRead(json))
            {
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                var root = document.RootElement;
                return new BlendContent(animation, ReadArmature(root), ReadAction(root), ReadCurveKeyCounts(root))
                {
                    Warnings = warnings,
                };
            }
        }
        finally
        {
            DeleteFolder(folder);
        }
    }

    /// <summary>
    /// Builds a .blend with the rig of <paramref name="animation"/> and, when it has ticks, an action with its keys,
    /// in the layout of a Sims 4 Studio export: an armature object <c>rig</c>, an action with the clip name, 30 frames
    /// per second, one keyframe for each key with constant interpolation, the curves of a bone in a group with the bone
    /// name. Writes <paramref name="blendPath"/> and replaces an existing file. Blender saves into a temporary folder
    /// and the file is moved into place only after the run succeeded, so a failed run leaves an existing file as it was,
    /// and Blender's backup copy (<c>.blend1</c>) of a replaced file is never made.
    /// </summary>
    /// <exception cref="BlenderScriptException">The script failed or Blender did not finish within
    /// <paramref name="timeout"/>.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static async Task BuildAsync(BlenderRunner runner, ClipAnimation animation, string blendPath,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentException.ThrowIfNullOrWhiteSpace(blendPath);
        var target = Path.GetFullPath(blendPath);

        var folder = Directory.CreateTempSubdirectory("ts4tools-blend-build-");
        try
        {
            var json = Path.Combine(folder.FullName, "exchange.json");
            await using (var stream = File.Create(json))
                BlenderExchange.Write(stream, animation);
            var built = Path.Combine(folder.FullName, "built.blend");

            await runner.RunAsync("build", null, [json, built], timeout, cancellationToken).ConfigureAwait(false);

            if (!File.Exists(built))
                throw new BlenderScriptException("Blender finished but wrote no .blend file.");
            File.Move(built, target, overwrite: true);
        }
        finally
        {
            DeleteFolder(folder);
        }
    }

    private static void DeleteFolder(DirectoryInfo folder)
    {
        try
        {
            folder.Delete(recursive: true);
        }
        catch (IOException)
        {
            // Best effort: the folder is in the temporary folder of the system.
        }
        catch (UnauthorizedAccessException)
        {
            // Same.
        }
    }

    private static string ReadArmature(JsonElement root)
    {
        if (!root.TryGetProperty("armature", out var e) || e.ValueKind != JsonValueKind.String
            || string.IsNullOrEmpty(e.GetString()))
            throw Bad("armature is missing or not a name");
        return e.GetString()!;
    }

    private static string? ReadAction(JsonElement root)
    {
        if (!root.TryGetProperty("action", out var e) || e.ValueKind == JsonValueKind.Null)
            return null;
        if (e.ValueKind != JsonValueKind.String || string.IsNullOrEmpty(e.GetString()))
            throw Bad("action is not a name or null");
        return e.GetString();
    }

    private static Dictionary<string, (int Location, int Rotation, int Scale)> ReadCurveKeyCounts(JsonElement root)
    {
        var result = new Dictionary<string, (int, int, int)>(StringComparer.Ordinal);
        if (!root.TryGetProperty("curveKeyCounts", out var e) || e.ValueKind == JsonValueKind.Null)
            return result;
        if (e.ValueKind != JsonValueKind.Object)
            throw Bad("curveKeyCounts is not an object");
        foreach (var bone in e.EnumerateObject())
        {
            if (bone.Name.Length == 0)
                throw Bad("curveKeyCounts has an empty bone name");
            if (result.Count >= BlenderExchange.MaxBones)
                throw Bad($"curveKeyCounts has more than {BlenderExchange.MaxBones} bones");
            var counts = bone.Value;
            if (counts.ValueKind != JsonValueKind.Array || counts.GetArrayLength() != 3)
                throw Bad($"curveKeyCounts of {bone.Name} is not a list of 3 numbers");
            var n = new int[3];
            int i = 0;
            foreach (var c in counts.EnumerateArray())
            {
                if (c.ValueKind != JsonValueKind.Number || !c.TryGetInt32(out n[i]) || n[i] < 0 || n[i] > MaxCurveKeys)
                    throw Bad($"curveKeyCounts of {bone.Name} has a value that is not a count");
                i++;
            }
            if (!result.TryAdd(bone.Name, (n[0], n[1], n[2])))
                throw Bad($"curveKeyCounts names {bone.Name} twice");
        }
        return result;
    }

    private static InvalidDataException Bad(string reason) => new($"The exchange file is not valid: {reason}.");
}
