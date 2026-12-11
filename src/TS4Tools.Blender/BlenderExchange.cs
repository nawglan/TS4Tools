// Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
// legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container, lines 232-906).
// This file defines the JSON file through which TS4Tools and the Blender script exchange a rig and its animation.
// All values are in game coordinates, relative to the parent bone. A quaternion is x, y, z, w.

using TS4Tools.Wrappers;

namespace TS4Tools.Blender;

/// <summary>
/// The JSON exchange file for a rig and one animation. <see cref="Read(Stream)"/> ignores properties that it does not know, at
/// every level, so that the Blender script can add information (for example the curve key counts) without a new version.
/// </summary>
public static class BlenderExchange
{
    /// <summary>The value of the <c>format</c> property.</summary>
    public const string FormatName = "ts4tools-blender-exchange";

    /// <summary>The value of the <c>version</c> property.</summary>
    public const int FormatVersion = 1;

    /// <summary>The most bones that a file may hold.</summary>
    public const int MaxBones = 4096;

    /// <summary>The most ticks that a clip may have (a key tick is a 16-bit value).</summary>
    public const int MaxTicks = 65535;

    /// <summary>
    /// Writes the animation as an exchange file (UTF-8, no byte order mark). The animation must be one that
    /// <see cref="Read(Stream)"/> accepts, so that a file from here can always be read back: nothing is written for an
    /// animation that is not.
    /// </summary>
    /// <exception cref="InvalidDataException">The animation has a value that an exchange file cannot hold: a number that
    /// is not finite, a key at or after the tick count, key ticks that do not ascend, a parent or a track that names no
    /// bone, a bone name that is empty, used twice or longer than the 63 bytes that Blender keeps. The message names
    /// the bone.</exception>
    public static void Write(Stream stream, ClipAnimation animation)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(animation);
        Validate(animation);
        using var w = new Utf8JsonWriter(stream);
        w.WriteStartObject();
        w.WriteString("format", FormatName);
        w.WriteNumber("version", FormatVersion);
        if (animation.ClipName is null)
            w.WriteNull("clipName");
        else
            w.WriteString("clipName", animation.ClipName);
        w.WriteNumber("tickCount", animation.TickCount);
        w.WriteNumber("tickLength", animation.TickLength);

        w.WriteStartArray("bones");
        foreach (var b in animation.Bones)
        {
            w.WriteStartObject();
            w.WriteString("name", b.Name);
            w.WriteNumber("parent", b.Parent);
            WriteFloats(w, "t", b.Tx, b.Ty, b.Tz);
            WriteFloats(w, "r", b.Rx, b.Ry, b.Rz, b.Rw);
            WriteFloats(w, "s", b.Sx, b.Sy, b.Sz);
            w.WriteEndObject();
        }
        w.WriteEndArray();

        w.WriteStartArray("tracks");
        foreach (var track in animation.Tracks)
        {
            w.WriteStartObject();
            w.WriteNumber("bone", track.Bone);
            WriteKeys(w, "t", track.Translation, withW: false);
            WriteKeys(w, "r", track.Rotation, withW: true);
            WriteKeys(w, "s", track.Scale, withW: false);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    /// <summary>Reads an exchange file.</summary>
    /// <exception cref="InvalidDataException">The file is not valid JSON, or a value is missing or out of range.</exception>
    public static ClipAnimation Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(stream);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"The exchange file is not valid JSON: {e.Message}", e);
        }

        using (document)
            return Read(document.RootElement);
    }

    /// <summary>Reads the root element of an exchange file that is parsed already. The result holds no part of the
    /// document.</summary>
    /// <exception cref="InvalidDataException">A value is missing or out of range.</exception>
    internal static ClipAnimation Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            throw Bad("the document is not an object");
        if (Required(root, "format", JsonValueKind.String, "").GetString() != FormatName)
            throw Bad($"the format is not {FormatName}");
        if (!Required(root, "version", JsonValueKind.Number, "").TryGetInt32(out int version) || version != FormatVersion)
            throw Bad($"the version is not {FormatVersion}");

        string? clipName = null;
        if (root.TryGetProperty("clipName", out var nameElement) && nameElement.ValueKind != JsonValueKind.Null)
        {
            if (nameElement.ValueKind != JsonValueKind.String)
                throw Bad("clipName is not a string or null");
            clipName = nameElement.GetString();
        }

        int tickCount = ToInt(Required(root, "tickCount", JsonValueKind.Number, ""), "tickCount");
        if (tickCount < 0 || tickCount > MaxTicks)
            throw Bad($"tickCount {tickCount} is not in 0 to {MaxTicks}");
        float tickLength = ToFloat(Required(root, "tickLength", JsonValueKind.Number, ""), "tickLength");
        if (!(tickLength > 0))
            throw Bad($"tickLength {tickLength} is not positive");

        var bones = ReadBones(Required(root, "bones", JsonValueKind.Array, ""));
        var tracks = new List<ClipBoneTrack>();
        if (root.TryGetProperty("tracks", out var tracksElement))
        {
            if (tracksElement.ValueKind != JsonValueKind.Array)
                throw Bad("tracks is not an array");
            var seen = new HashSet<int>();
            int n = 0;
            foreach (var track in tracksElement.EnumerateArray())
                tracks.Add(ReadTrack(track, n++, bones.Length, tickCount, seen));
        }

        return new ClipAnimation
        {
            ClipName = clipName,
            TickCount = tickCount,
            TickLength = tickLength,
            Bones = bones,
            Tracks = tracks,
        };
    }

    private static ClipRestBone[] ReadBones(JsonElement array)
    {
        int count = array.GetArrayLength();
        if (count > MaxBones)
            throw Bad($"{count} bones is more than {MaxBones}");
        var bones = new ClipRestBone[count];
        int i = 0;
        foreach (var e in array.EnumerateArray())
        {
            string where = $"bone {i}";
            if (e.ValueKind != JsonValueKind.Object)
                throw Bad($"{where} is not an object");
            string name = Required(e, "name", JsonValueKind.String, where).GetString() ?? "";
            int parent = ToInt(Required(e, "parent", JsonValueKind.Number, where), $"{where} parent");
            var t = Floats(Required(e, "t", JsonValueKind.Array, where), 3, $"{where} t");
            var r = Floats(Required(e, "r", JsonValueKind.Array, where), 4, $"{where} r");
            var s = Floats(Required(e, "s", JsonValueKind.Array, where), 3, $"{where} s");
            bones[i++] = new ClipRestBone(name, parent, t[0], t[1], t[2], r[0], r[1], r[2], r[3], s[0], s[1], s[2]);
        }
        CheckBones(bones, Bad);
        return bones;
    }

    /// <summary>The most bytes of a bone name in UTF-8. Blender cuts a longer name, and then the script does not find
    /// the bone that it made. Not public: a constant is copied into the code that reads it.</summary>
    internal const int MaxBoneNameBytes = 63;

    /// <summary>
    /// The rules for the bones of an exchange file, for <see cref="Read(Stream)"/> and for <see cref="Write"/>, so that
    /// the two cannot differ: at most <see cref="MaxBones"/> bones; each name is not empty, is used one time and fits a
    /// Blender bone name; each parent is -1 or the index of another bone; the parents have no cycle.
    /// </summary>
    private static void CheckBones(IReadOnlyList<ClipRestBone> bones, Func<string, InvalidDataException> bad)
    {
        int count = bones.Count;
        if (count > MaxBones)
            throw bad($"{count} bones is more than {MaxBones}");
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            var bone = bones[i];
            if (string.IsNullOrEmpty(bone.Name))
                throw bad($"bone {i} has an empty name");
            if (Encoding.UTF8.GetByteCount(bone.Name) > MaxBoneNameBytes)
                throw bad($"the bone name {bone.Name} is longer than {MaxBoneNameBytes} bytes, the limit of Blender");
            if (!names.Add(bone.Name))
                throw bad($"the bone name {bone.Name} is used twice");
            if (bone.Parent < -1 || bone.Parent >= count || bone.Parent == i)
                throw bad($"bone {i} ({bone.Name}) has the parent {bone.Parent}, which is not -1 or the index of another bone");
        }

        // A parent chain that has no end must not reach the same bone twice. Each bone has one parent, so a walk of at
        // most `count` steps from any bone ends at -1 when there is no cycle.
        for (int b = 0; b < count; b++)
        {
            int cursor = b;
            for (int steps = 0; cursor != -1; steps++)
            {
                if (steps > count)
                    throw bad($"the parent chain of bone {b} ({bones[b].Name}) has a cycle");
                cursor = bones[cursor].Parent;
            }
        }
    }

    private static ClipBoneTrack ReadTrack(JsonElement e, int index, int boneCount, int tickCount, HashSet<int> seen)
    {
        string where = $"track {index}";
        if (e.ValueKind != JsonValueKind.Object)
            throw Bad($"{where} is not an object");
        int bone = ToInt(Required(e, "bone", JsonValueKind.Number, where), $"{where} bone");
        if (bone < 0 || bone >= boneCount)
            throw Bad($"{where} names the bone {bone}, which is not in the bone list");
        if (!seen.Add(bone))
            throw Bad($"the bone {bone} has two tracks");
        return new ClipBoneTrack(bone,
            ReadKeys(e, "t", 3, tickCount, where),
            ReadKeys(e, "r", 4, tickCount, where),
            ReadKeys(e, "s", 3, tickCount, where));
    }

    private static ClipKey[]? ReadKeys(JsonElement track, string property, int values, int tickCount, string where)
    {
        if (!track.TryGetProperty(property, out var array) || array.ValueKind == JsonValueKind.Null)
            return null;
        string name = $"{where} {property}";
        if (array.ValueKind != JsonValueKind.Array)
            throw Bad($"{name} is not an array");
        var keys = new List<ClipKey>(array.GetArrayLength());
        int previous = -1;
        foreach (var k in array.EnumerateArray())
        {
            if (k.ValueKind != JsonValueKind.Array || k.GetArrayLength() != values + 1)
                throw Bad($"a key of {name} does not have {values + 1} numbers");
            var numbers = Floats(k, values + 1, name, keepFirstAsDouble: true, out double tickValue);
            if (tickValue != Math.Floor(tickValue) || tickValue < 0 || tickValue >= tickCount)
                throw Bad($"a key of {name} has the tick {tickValue.ToString(CultureInfo.InvariantCulture)}, which is not an integer in 0 to {tickCount - 1}");
            int tick = (int)tickValue;
            if (tick <= previous)
                throw Bad($"a key of {name} has the tick {tick}, which is not above the tick before it");
            previous = tick;
            keys.Add(new ClipKey((ushort)tick, numbers[1], numbers[2], numbers[3], values == 4 ? numbers[4] : 0f));
        }
        if (keys.Count == 0)
            throw Bad($"{name} has no keys; leave the list out instead");
        return keys.ToArray();
    }

    private static float[] Floats(JsonElement array, int count, string name) =>
        Floats(array, count, name, keepFirstAsDouble: false, out _);

    private static float[] Floats(JsonElement array, int count, string name, bool keepFirstAsDouble, out double first)
    {
        first = 0;
        if (array.GetArrayLength() != count)
            throw Bad($"{name} does not have {count} numbers");
        var result = new float[count];
        int i = 0;
        foreach (var n in array.EnumerateArray())
        {
            if (n.ValueKind != JsonValueKind.Number || !n.TryGetDouble(out double d) || !double.IsFinite(d))
                throw Bad($"{name} has a value that is not a finite number");
            if (i == 0 && keepFirstAsDouble)
                first = d;
            float f = (float)d;
            if (!float.IsFinite(f))
                throw Bad($"{name} has a value that is too big for a float");
            result[i++] = f;
        }
        return result;
    }

    private static JsonElement Required(JsonElement parent, string property, JsonValueKind kind, string where)
    {
        string name = where.Length == 0 ? property : $"{where} {property}";
        if (!parent.TryGetProperty(property, out var value))
            throw Bad($"{name} is missing");
        if (value.ValueKind != kind)
            throw Bad($"{name} is not a {kind.ToString().ToLowerInvariant()}");
        return value;
    }

    private static int ToInt(JsonElement number, string name)
    {
        if (!number.TryGetDouble(out double d) || !double.IsFinite(d) || d != Math.Floor(d) || d < int.MinValue || d > int.MaxValue)
            throw Bad($"{name} is not an integer");
        return (int)d;
    }

    private static float ToFloat(JsonElement number, string name)
    {
        if (!number.TryGetDouble(out double d) || !float.IsFinite((float)d))
            throw Bad($"{name} is not a finite number");
        return (float)d;
    }

    private static InvalidDataException Bad(string reason) => new($"The exchange file is not valid: {reason}.");

    /// <summary>The checks of <see cref="Read(Stream)"/>, on an animation that is about to be written.</summary>
    private static void Validate(ClipAnimation animation)
    {
        static InvalidDataException NotValid(string reason) => new($"The animation cannot be exchanged: {reason}.");

        int tickCount = animation.TickCount;
        if (tickCount < 0 || tickCount > MaxTicks)
            throw NotValid($"the tick count {tickCount} is not in 0 to {MaxTicks}");
        if (!(animation.TickLength > 0) || !float.IsFinite(animation.TickLength))
            throw NotValid("the tick length is not a positive number");
        var bones = animation.Bones;
        CheckBones(bones, NotValid);
        foreach (var b in bones)
        {
            if (!AllFinite(b.Tx, b.Ty, b.Tz, b.Rx, b.Ry, b.Rz, b.Rw, b.Sx, b.Sy, b.Sz))
                throw NotValid($"the rest pose of the bone {b.Name} has a value that is not a finite number");
        }

        var seen = new HashSet<int>();
        foreach (var track in animation.Tracks)
        {
            if (track.Bone < 0 || track.Bone >= bones.Count)
                throw NotValid($"a track names the bone {track.Bone}, which is not in the bone list");
            string bone = bones[track.Bone].Name;
            if (!seen.Add(track.Bone))
                throw NotValid($"the bone {bone} has two tracks");
            ValidateKeys(track.Translation, "translation", bone, tickCount, NotValid);
            ValidateKeys(track.Rotation, "rotation", bone, tickCount, NotValid);
            ValidateKeys(track.Scale, "scale", bone, tickCount, NotValid);
        }
    }

    private static void ValidateKeys(IReadOnlyList<ClipKey>? keys, string channel, string bone, int tickCount,
        Func<string, InvalidDataException> notValid)
    {
        if (keys is null)
            return;
        if (keys.Count == 0)
            throw notValid($"the {channel} channel of the bone {bone} has no keys");
        int previous = -1;
        foreach (var k in keys)
        {
            if (k.Tick >= tickCount)
                throw notValid($"the {channel} channel of the bone {bone} has a key at tick {k.Tick}, but the clip has {tickCount} ticks");
            if (k.Tick <= previous)
                throw notValid($"the {channel} channel of the bone {bone} has a key at tick {k.Tick}, which is not above the tick before it");
            previous = k.Tick;
            if (!AllFinite(k.X, k.Y, k.Z, k.W))
                throw notValid($"the {channel} channel of the bone {bone} has a value that is not a finite number at tick {k.Tick}");
        }
    }

    private static bool AllFinite(params ReadOnlySpan<float> values)
    {
        foreach (float v in values)
        {
            if (!float.IsFinite(v))
                return false;
        }
        return true;
    }

    private static void WriteFloats(Utf8JsonWriter w, string name, params float[] values)
    {
        w.WriteStartArray(name);
        foreach (var v in values)
            w.WriteNumberValue(v);
        w.WriteEndArray();
    }

    private static void WriteKeys(Utf8JsonWriter w, string name, IReadOnlyList<ClipKey>? keys, bool withW)
    {
        if (keys is null)
            return;
        w.WriteStartArray(name);
        foreach (var k in keys)
        {
            w.WriteStartArray();
            w.WriteNumberValue(k.Tick);
            w.WriteNumberValue(k.X);
            w.WriteNumberValue(k.Y);
            w.WriteNumberValue(k.Z);
            if (withW)
                w.WriteNumberValue(k.W);
            w.WriteEndArray();
        }
        w.WriteEndArray();
    }
}
