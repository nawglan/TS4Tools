// Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container that the Blender
// exchange carries) and S3CLIP/Frame.cs lines 173-180 (the Sims 3 Unpack/Pack of frame values). This file moves
// rigs and animations between TS4Tools and a .blend file through the script mode of Scripts/ts4tools_blender.py.

using TS4Tools.IO;
using TS4Tools.Wrappers;

namespace TS4Tools.Blender;

/// <summary>What a .blend holds. The properties are read by name, so that a new one does not change the code of a
/// caller.</summary>
public sealed record BlendContent
{
    /// <summary>The rest pose of the armature and, when there is an action, one key for each tick and bone, in game
    /// coordinates.</summary>
    public required ClipAnimation Animation { get; init; }

    /// <summary>The name of the armature object that was read.</summary>
    public required string Armature { get; init; }

    /// <summary>The name of the action that was read, or null when the armature has none.</summary>
    public string? Action { get; init; }

    /// <summary>
    /// For each bone that has curves, by bone name, the number of keys of its location, rotation_quaternion and scale
    /// curves (the largest count over the components). The counts are for diagnostics and for tests: they show which
    /// keys the file stores, where <see cref="Animation"/> has one key for each tick. No command reads them.
    /// </summary>
    public IReadOnlyDictionary<string, (int Location, int Rotation, int Scale)> CurveKeyCounts { get; init; } =
        new Dictionary<string, (int Location, int Rotation, int Scale)>();

    /// <summary>The text of each <c>TS4TOOLS-WARNING: </c> line of the script, without the prefix (for example: the
    /// armature object is moved, rotated or scaled in the scene).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Reads and writes .blend files with Blender (<see cref="BlenderRunner"/>).</summary>
public static class BlenderClipExchange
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
            // One parse for the animation and for the three properties that only this class reads.
            await using var stream = File.OpenRead(json);
            JsonDocument document;
            try
            {
                document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (JsonException e)
            {
                throw new InvalidDataException($"The exchange file is not valid JSON: {e.Message}", e);
            }

            using (document)
            {
                var root = document.RootElement;
                var animation = BlenderExchange.Read(root);
                return new BlendContent
                {
                    Animation = animation,
                    Armature = ReadArmature(root),
                    Action = ReadAction(root),
                    CurveKeyCounts = ReadCurveKeyCounts(root),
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
    /// name. Writes <paramref name="blendPath"/> and replaces an existing file. Blender saves into a temporary folder,
    /// so Blender's backup copy (<c>.blend1</c>) of a replaced file is never made. After the run succeeded, the file is
    /// copied to a temporary name beside <paramref name="blendPath"/> and renamed into place. A failed run, and a copy
    /// that fails (a full disk), leave an existing file as it was: the temporary folder of the system can be on another
    /// file system, where a move is a copy over the old file.
    /// </summary>
    /// <exception cref="ArgumentException">The animation has ticks that are not <see cref="TickLength"/> long. Blender
    /// plays one frame for each tick at 30 frames per second, so another tick would play at the wrong speed.</exception>
    /// <exception cref="InvalidDataException">The animation has a value that the exchange file cannot hold
    /// (<see cref="BlenderExchange.Write"/>).</exception>
    /// <exception cref="BlenderScriptException">The script failed or Blender did not finish within
    /// <paramref name="timeout"/>.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public static async Task BuildAsync(BlenderRunner runner, ClipAnimation animation, string blendPath,
        TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentException.ThrowIfNullOrWhiteSpace(blendPath);
        if (animation.TickCount > 0 && !HasExchangeTicks(animation.TickLength))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The tick of the animation is {animation.TickLength} seconds; a .blend needs ticks of 1/30 second."),
                nameof(animation));
        }
        var target = Path.GetFullPath(blendPath);
        string? staged = null;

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
            // The copy can fail half way; the rename inside one folder cannot leave half a file. The temporary file is
            // made new (never an existing file or link) and written through its one open, so the cleanup deletes only
            // a file of this run. Blender wrote `built` in the private folder above, by its path.
            await using (var copy = TemporaryFile.CreateBeside(target, FileAccess.Write, FileOptions.Asynchronous))
            {
                staged = copy.Name;
                await using var source = new FileStream(built, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                await source.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
                // Private while it is written; the output gets the mode of the file of Blender, as File.Copy gave it.
                TemporaryFile.SetFinalMode(copy,
                    OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(source.SafeFileHandle));
            }
            File.Move(staged, target, overwrite: true);
            staged = null;
        }
        finally
        {
            DeleteFolder(folder);
            // Best effort: the file is gone after a rename, and is a leftover beside the target after a failure.
            TemporaryFile.TryDelete(staged);
        }
    }

    /// <summary>The length of one tick, in seconds, of an animation that a .blend can hold: one frame at 30 frames per
    /// second.</summary>
    public const float TickLength = 1f / 30f;

    /// <summary>True when <paramref name="tickLength"/> is <see cref="TickLength"/>, within 1e-6 second.</summary>
    public static bool HasExchangeTicks(float tickLength) => Math.Abs(tickLength - TickLength) <= 1e-6f;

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
