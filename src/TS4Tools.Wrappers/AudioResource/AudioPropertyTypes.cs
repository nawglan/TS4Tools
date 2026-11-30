// Source: legacy s4pi has no wrapper for the audio property resource (0xFD04E3BE); it only names the type in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 271 ("0xFD04E3BE  PRPX   .propx").
// These value types belong to AudioPropertyResource.cs; their layout comes from a survey of the game install (see the
// remarks of AudioPropertyResource).

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>Type code of an <see cref="AudioProperty"/> value (a uint16 in the data).</summary>
public enum AudioPropertyType : ushort
{
    /// <summary>A float32.</summary>
    Real = 1,

    /// <summary>A uint32.</summary>
    Integer32 = 2,

    /// <summary>A uint64.</summary>
    Integer64 = 3,

    /// <summary>A uint8 (0 or 1 in game data).</summary>
    Flag = 4,

    /// <summary>A uint32 byte length, then that many bytes of text.</summary>
    Text = 5,

    /// <summary>A uint32 point count, then that many <see cref="AudioCurvePoint"/> values (20 bytes each).</summary>
    Curve = 6,
}

/// <summary>
/// One point of an <see cref="AudioPropertyType.Curve"/> value: five float32 values.
/// </summary>
/// <param name="X">Position of the point on the curve.</param>
/// <param name="Y">Value at <paramref name="X"/>.</param>
/// <param name="PreviousX">X of the point before (for the first point, X or a value just below it).</param>
/// <param name="PreviousY">Y of the point before (for the first point, its own Y).</param>
/// <param name="Slope">(Y - PreviousY) / (X - PreviousX): the slope of the segment that ends at this point.</param>
public readonly record struct AudioCurvePoint(float X, float Y, float PreviousX, float PreviousY, float Slope)
{
    /// <summary>Serialized size in bytes.</summary>
    public const int Size = 20;

    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"({X}, {Y})");
}

/// <summary>An entry of a list keyed by a uint64: the key and a float32.</summary>
/// <param name="Id">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioIdFloat(ulong Id, float Value)
{
    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"0x{Id:X16} = {Value}");
}

/// <summary>An entry of a list keyed by a uint64: the key and a uint8 (0 or 1 in game data).</summary>
/// <param name="Id">The key.</param>
/// <param name="Flag">The value.</param>
public readonly record struct AudioIdFlag(ulong Id, byte Flag)
{
    /// <inheritdoc/>
    public override string ToString() => $"0x{Id:X16} = {Flag}";
}

/// <summary>An entry of a list keyed by a uint64: the key and a uint32.</summary>
/// <param name="Id">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioIdValue(ulong Id, uint Value)
{
    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"0x{Id:X16} = {Value}");
}

/// <summary>An entry of a list keyed by a uint32 hash: the hash and a uint32.</summary>
/// <param name="Hash">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioHashValue(uint Hash, uint Value)
{
    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"0x{Hash:X8} = {Value}");
}

/// <summary>An entry of a list keyed by a uint32 hash: the hash and a float32.</summary>
/// <param name="Hash">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioHashFloat(uint Hash, float Value)
{
    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"0x{Hash:X8} = {Value}");
}

/// <summary>An entry of a list keyed by a uint32 hash: the hash and a counted list of float32 values.</summary>
/// <param name="Hash">The key.</param>
/// <param name="Values">The values (8 in all game data).</param>
public sealed record AudioHashFloats(uint Hash, IReadOnlyList<float> Values)
{
    /// <inheritdoc/>
    public override string ToString() => $"0x{Hash:X8} = [{string.Join(", ", Values.Select(v => FormattableString.Invariant($"{v}")))}]";
}

/// <summary>
/// One typed property of an <see cref="AudioPropertyResource"/>: a uint32 key, a uint16 type code and a value.
/// </summary>
/// <remarks>
/// The key is the FNV-1 32 hash (<see cref="FnvHash.Fnv32(string)"/>) of a lowercase property name. <see cref="Name"/>
/// gives the name for the keys whose name was found by hashing candidate names (see <see cref="KnownNames"/>); it is
/// null for the others.
/// </remarks>
public sealed class AudioProperty
{
    // Property names whose FNV-1 32 hash matches a key in game data. Each name was found by hashing candidate words;
    // the value type of each one fits the name (for example is_3d is a byte, the distances are floats).
    private static readonly string[] NameList =
    [
        "name", "type", "polyphony", "polyphony_mode", "polyphony_low", "min_distance", "max_distance",
        "distance_attenuation", "distance_low_pass", "distance_high_pass", "fade_in", "fade_out", "is_3d",
        "pitch_semitones", "pitch_cents", "randomize_pitch_semitones", "randomize_pitch_cents", "randomize_gain",
        "randomize_probability", "start_delay", "randomize_start_delay", "cone_in_angle", "cone_out_angle",
        "cone_out_level", "ambient_object", "dialog_pitch_semitones_min", "dialog_pitch_semitones_max",
        "dialog_pitch_cents_min", "dialog_pitch_cents_max",
    ];

    /// <summary>Known property names by key (FNV-1 32 hash of the name).</summary>
    public static IReadOnlyDictionary<uint, string> KnownNames { get; } =
        NameList.ToFrozenDictionary(FnvHash.Fnv32, n => n);

    // The text of 0x247071C8, the most common property (126,561 of 198,961 resources): a line feed and 10 spaces.
    // One shared instance saves an allocation per resource.
    private const string CommonText = "\n          ";

    private readonly ulong _bits;

    private AudioProperty(uint hash, AudioPropertyType type, ulong bits, string? text, AudioCurvePoint[]? curve)
    {
        Hash = hash;
        Type = type;
        _bits = bits;
        Text = text;
        Curve = curve ?? [];
    }

    /// <summary>The key: FNV-1 32 hash of the lowercase property name.</summary>
    public uint Hash { get; }

    /// <summary>The property name when it is known (<see cref="KnownNames"/>); otherwise null.</summary>
    public string? Name => KnownNames.GetValueOrDefault(Hash);

    /// <summary>The value type.</summary>
    public AudioPropertyType Type { get; }

    /// <summary>The value of a <see cref="AudioPropertyType.Real"/> property; 0 for the other types.</summary>
    public float FloatValue => Type == AudioPropertyType.Real ? BitConverter.UInt32BitsToSingle((uint)_bits) : 0f;

    /// <summary>
    /// The value of a <see cref="AudioPropertyType.Integer32"/>, <see cref="AudioPropertyType.Integer64"/> or
    /// <see cref="AudioPropertyType.Flag"/> property; 0 for the other types.
    /// </summary>
    public ulong IntegerValue => Type is AudioPropertyType.Integer32 or AudioPropertyType.Integer64 or AudioPropertyType.Flag
        ? _bits
        : 0;

    /// <summary>The text of a <see cref="AudioPropertyType.Text"/> property (read as UTF-8); null for the other types.</summary>
    public string? Text { get; }

    /// <summary>The points of a <see cref="AudioPropertyType.Curve"/> property; empty for the other types.</summary>
    public IReadOnlyList<AudioCurvePoint> Curve { get; }

    /// <summary>The value as an object: float, uint, ulong, byte, string or the curve points.</summary>
    public object Value => Type switch
    {
        AudioPropertyType.Real => FloatValue,
        AudioPropertyType.Integer32 => (uint)_bits,
        AudioPropertyType.Integer64 => _bits,
        AudioPropertyType.Flag => (byte)_bits,
        AudioPropertyType.Text => Text!,
        _ => Curve,
    };

    /// <inheritdoc/>
    public override string ToString()
    {
        string key = Name is { } name ? $"{name} (0x{Hash:X8})" : $"0x{Hash:X8}";
        string value = Type switch
        {
            AudioPropertyType.Text => $"\"{Text}\"",
            AudioPropertyType.Curve => $"curve [{string.Join(", ", Curve)}]",
            _ => FormattableString.Invariant($"{Value}"),
        };
        return $"{key} {Type} = {value}";
    }

    /// <summary>Smallest size of a property: key, type and a 1-byte value.</summary>
    internal const int MinSize = 7;

    /// <summary>Reads one property; throws <see cref="ResourceFormatException"/> for an unknown type code.</summary>
    internal static AudioProperty Read(ref BoundedSpanReader reader)
    {
        uint hash = reader.ReadUInt32();
        ushort code = reader.ReadUInt16();
        var type = (AudioPropertyType)code;
        switch (type)
        {
            case AudioPropertyType.Real:
            case AudioPropertyType.Integer32:
                return new AudioProperty(hash, type, reader.ReadUInt32(), null, null);
            case AudioPropertyType.Integer64:
                return new AudioProperty(hash, type, reader.ReadUInt64(), null, null);
            case AudioPropertyType.Flag:
                return new AudioProperty(hash, type, reader.ReadByte(), null, null);
            case AudioPropertyType.Text:
            {
                int length = reader.CheckCount(reader.ReadUInt32(), 1, "text bytes");
                var bytes = reader.ReadSpan(length);
                string text = bytes.Length == CommonText.Length && IsCommonText(bytes)
                    ? CommonText
                    : Encoding.UTF8.GetString(bytes);
                return new AudioProperty(hash, type, 0, text, null);
            }
            case AudioPropertyType.Curve:
            {
                int count = reader.CheckCount(reader.ReadUInt32(), AudioCurvePoint.Size, "curve points");
                AudioCurvePoint[] points = count == 0 ? [] : new AudioCurvePoint[count];
                for (int i = 0; i < count; i++)
                    points[i] = new AudioCurvePoint(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
                        reader.ReadSingle(), reader.ReadSingle());
                return new AudioProperty(hash, type, 0, null, points);
            }
            default:
                throw new ResourceFormatException(
                    $"Audio property: unknown value type {code} for property 0x{hash:X8} at offset {reader.Position - 2}");
        }
    }

    private static bool IsCommonText(ReadOnlySpan<byte> bytes)
    {
        if (bytes[0] != (byte)'\n')
            return false;
        for (int i = 1; i < bytes.Length; i++)
        {
            if (bytes[i] != (byte)' ')
                return false;
        }
        return true;
    }
}
