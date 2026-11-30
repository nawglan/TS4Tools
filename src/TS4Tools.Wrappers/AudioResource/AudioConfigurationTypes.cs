// Source: legacy s4pi has no wrapper for the audio configuration resource (0xFD04E3BE); it only names the type in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 271 ("0xFD04E3BE  PRPX   .propx").
// These value types belong to AudioConfigurationResource.cs; their layout comes from a survey of the game install (see
// the remarks of AudioConfigurationResource).

using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>
/// Type code of an <see cref="AudioConfigEntry"/> value (a uint16 in the data; Sims4Studio <c>DataType</c>).
/// </summary>
/// <remarks>
/// The Sims4Studio exports show all six codes: 1 "Float" (<see cref="Real"/>), 2 "UInt32" (<see cref="Integer32"/>),
/// 3 "UInt64" (<see cref="Integer64"/>), 4 "Boolean" (<see cref="Flag"/>), 5 "String" (<see cref="Text"/>) and 6
/// "Curve" (<see cref="Curve"/>). The C# names other than <see cref="Curve"/> differ because code analysis (CA1720)
/// does not allow type names as identifiers.
/// </remarks>
public enum AudioConfigDataType : ushort
{
    /// <summary>A float32.</summary>
    Real = 1,

    /// <summary>A uint32 (Sims4Studio "UInt32").</summary>
    Integer32 = 2,

    /// <summary>A uint64.</summary>
    Integer64 = 3,

    /// <summary>A uint8 (0 or 1 in game data).</summary>
    Flag = 4,

    /// <summary>A uint32 byte length, then that many bytes of text (Sims4Studio "String").</summary>
    Text = 5,

    /// <summary>A uint32 point count, then that many <see cref="AudioCurvePoint"/> values (20 bytes each).</summary>
    Curve = 6,
}

/// <summary>
/// One point of an <see cref="AudioConfigDataType.Curve"/> value (Sims4Studio shows the curve as a list of these
/// points): five float32 values.
/// </summary>
/// <param name="InputValue">Sims4Studio <c>InputValue</c>: the position of the point on the curve.</param>
/// <param name="OutputValue">Sims4Studio <c>OutputValue</c>: the value at <paramref name="InputValue"/>.</param>
/// <param name="PreviousInputValue">
/// Sims4Studio <c>PreviousInputValue</c>: the input of the point before (for the first point, its own input or a value
/// just below it).
/// </param>
/// <param name="PreviousOutputValue">
/// Sims4Studio <c>PreviousOutputValue</c>: the output of the point before (for the first point, its own output).
/// </param>
/// <param name="DeltaRatio">
/// Sims4Studio <c>DeltaRatio</c>: (output - previous output) / (input - previous input), the slope of the segment that
/// ends at this point.
/// </param>
public readonly record struct AudioCurvePoint(
    float InputValue, float OutputValue, float PreviousInputValue, float PreviousOutputValue, float DeltaRatio)
{
    /// <summary>Serialized size in bytes.</summary>
    public const int Size = 20;

    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"({InputValue}, {OutputValue})");
}

/// <summary>An entry of a list keyed by a uint64: the key and a float32.</summary>
/// <param name="Id">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioIdFloat(ulong Id, float Value)
{
    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"0x{Id:X16} = {Value}");
}

/// <summary>
/// An entry of a list keyed by a uint64: the key and a uint8 (0 or 1 in game data). Sims4Studio shows the entries of
/// <see cref="AudioConfigurationResource.MoodPlays"/> as <c>Key</c> and <c>Value</c> (a boolean).
/// </summary>
/// <param name="Key">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioIdFlag(ulong Key, byte Value)
{
    /// <inheritdoc/>
    public override string ToString() => $"0x{Key:X16} = {Value}";
}

/// <summary>An entry of a list keyed by a uint64: the key and a uint32.</summary>
/// <param name="Id">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioIdValue(ulong Id, uint Value)
{
    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"0x{Id:X16} = {Value}");
}

/// <summary>
/// An entry of a list keyed by a uint32 hash: the hash and a float32. Sims4Studio shows the entries of the two
/// vuMeter lists of <see cref="AudioConfigurationResource"/> as <c>Key</c> and <c>Value</c>.
/// </summary>
/// <param name="Key">The key.</param>
/// <param name="Value">The value.</param>
public readonly record struct AudioHashFloat(uint Key, float Value)
{
    /// <inheritdoc/>
    public override string ToString() => FormattableString.Invariant($"0x{Key:X8} = {Value}");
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
/// One typed entry (Sims4Studio <c>ConfigEntries</c>) of <see cref="AudioConfigurationResource.Properties"/> or of a
/// <see cref="AudioConfigurationResource.GlobalConditions"/> group: a uint32 key, a uint16 type code and a value.
/// </summary>
/// <remarks>
/// The key is the FNV-1 32 hash (<see cref="FnvHash.Fnv32(string)"/>) of a lowercase property name. <see cref="Name"/>
/// gives the name for the keys whose name was found by hashing candidate names (see <see cref="KnownNames"/>); it is
/// null for the others.
/// </remarks>
public sealed class AudioConfigEntry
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

    private AudioConfigEntry(uint key, AudioConfigDataType dataType, ulong bits, string? text, AudioCurvePoint[]? curve)
    {
        Key = key;
        DataType = dataType;
        _bits = bits;
        Text = text;
        Curve = curve ?? [];
    }

    /// <summary>Sims4Studio <c>Key</c>: FNV-1 32 hash of the lowercase property name.</summary>
    public uint Key { get; }

    /// <summary>The property name when it is known (<see cref="KnownNames"/>); otherwise null.</summary>
    public string? Name => KnownNames.GetValueOrDefault(Key);

    /// <summary>Sims4Studio <c>DataType</c>: the value type.</summary>
    public AudioConfigDataType DataType { get; }

    /// <summary>The value of a <see cref="AudioConfigDataType.Real"/> property; 0 for the other types.</summary>
    public float FloatValue => DataType == AudioConfigDataType.Real ? BitConverter.UInt32BitsToSingle((uint)_bits) : 0f;

    /// <summary>
    /// The value of a <see cref="AudioConfigDataType.Integer32"/>, <see cref="AudioConfigDataType.Integer64"/> or
    /// <see cref="AudioConfigDataType.Flag"/> property; 0 for the other types.
    /// </summary>
    public ulong IntegerValue => DataType is AudioConfigDataType.Integer32 or AudioConfigDataType.Integer64 or AudioConfigDataType.Flag
        ? _bits
        : 0;

    /// <summary>The text of a <see cref="AudioConfigDataType.Text"/> property (read as UTF-8); null for the other types.</summary>
    public string? Text { get; }

    /// <summary>The points of a <see cref="AudioConfigDataType.Curve"/> property; empty for the other types.</summary>
    public IReadOnlyList<AudioCurvePoint> Curve { get; }

    /// <summary>Sims4Studio <c>Data</c>: the value as an object: float, uint, ulong, byte, string or the curve points.</summary>
    public object Data => DataType switch
    {
        AudioConfigDataType.Real => FloatValue,
        AudioConfigDataType.Integer32 => (uint)_bits,
        AudioConfigDataType.Integer64 => _bits,
        AudioConfigDataType.Flag => (byte)_bits,
        AudioConfigDataType.Text => Text!,
        _ => Curve,
    };

    /// <inheritdoc/>
    public override string ToString()
    {
        string key = Name is { } name ? $"{name} (0x{Key:X8})" : $"0x{Key:X8}";
        string value = DataType switch
        {
            AudioConfigDataType.Text => $"\"{Text}\"",
            AudioConfigDataType.Curve => $"curve [{string.Join(", ", Curve)}]",
            _ => FormattableString.Invariant($"{Data}"),
        };
        return $"{key} {DataType} = {value}";
    }

    /// <summary>Smallest size of an entry: key, type and a 1-byte value.</summary>
    internal const int MinSize = 7;

    /// <summary>Reads one entry; throws <see cref="ResourceFormatException"/> for an unknown type code.</summary>
    internal static AudioConfigEntry Read(ref BoundedSpanReader reader)
    {
        uint hash = reader.ReadUInt32();
        ushort code = reader.ReadUInt16();
        var type = (AudioConfigDataType)code;
        switch (type)
        {
            case AudioConfigDataType.Real:
            case AudioConfigDataType.Integer32:
                return new AudioConfigEntry(hash, type, reader.ReadUInt32(), null, null);
            case AudioConfigDataType.Integer64:
                return new AudioConfigEntry(hash, type, reader.ReadUInt64(), null, null);
            case AudioConfigDataType.Flag:
                return new AudioConfigEntry(hash, type, reader.ReadByte(), null, null);
            case AudioConfigDataType.Text:
            {
                int length = reader.CheckCount(reader.ReadUInt32(), 1, "text bytes");
                var bytes = reader.ReadSpan(length);
                string text = bytes.Length == CommonText.Length && IsCommonText(bytes)
                    ? CommonText
                    : Encoding.UTF8.GetString(bytes);
                return new AudioConfigEntry(hash, type, 0, text, null);
            }
            case AudioConfigDataType.Curve:
            {
                int count = reader.CheckCount(reader.ReadUInt32(), AudioCurvePoint.Size, "curve points");
                AudioCurvePoint[] points = count == 0 ? [] : new AudioCurvePoint[count];
                for (int i = 0; i < count; i++)
                    points[i] = new AudioCurvePoint(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
                        reader.ReadSingle(), reader.ReadSingle());
                return new AudioConfigEntry(hash, type, 0, null, points);
            }
            default:
                throw new ResourceFormatException(
                    $"Audio configuration: unknown value type {code} for property 0x{hash:X8} at offset {reader.Position - 2}");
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
