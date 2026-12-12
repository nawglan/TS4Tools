using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Pelt brush (Sims4Studio <c>PeltBrushResource</c>): two image references and the scalar values of one brush of the
/// pet paint mode.
/// Type ID: 0x9D7E7558
/// The game calls this type PELT_BRUSH (<c>sims4/resources.pyc</c> <c>Types</c> in <c>Data/Simulation/Gameplay/core.zip</c>).
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper for this type, and the type id does not appear anywhere in
/// legacy_references/Sims4Tools/ (not in s4pi Extras/Extensions/Extensions.txt either).</para>
/// <para>The layout was verified against every resource of this type in the game install (464 resources with data, 232
/// distinct contents; 182 more are empty). Two versions exist, each with one fixed size:</para>
/// <code>
/// version 6 (41 bytes): uint32 version, uint64 brushImageKey, uint64 thumbnailKey, uint8 unknown1, float unknown2..unknown6
/// version 8 (49 bytes): the same, then uint32 gameplayLockedDescriptionKey, uint32 unknown7
/// </code>
/// <para>The names come from Sims4Studio JSON exports of <c>9D7E7558:00000000:000000000001FC47</c> and
/// <c>9D7E7558:00000000:0000000000075B1A</c> (both version 8); the keys and the six scalars of both exports match the
/// bytes. Sims4Studio labels the scalars only <c>B1</c> and <c>F1</c> to <c>F5</c>, so they have neutral names here:
/// <see cref="Unknown1"/> is "B1" and <see cref="Unknown2"/> to <see cref="Unknown6"/> are "F1" to "F5".</para>
/// <para>For the 8 bytes that version 8 adds, Sims4Studio lists <c>GameplayLockedDescriptionKey</c> and <c>U1</c>. An
/// export of <c>9D7E7558:00000000:000000000006DC85</c> shows the key 0x37EC212A, which is the first uint32. The
/// second (<see cref="Unknown7"/>) is 0 in all game data.</para>
/// <para>Other versions have no verified layout and are refused. The original bytes are kept and written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class PeltBrushResource : TypedResource
{
    /// <summary>Type ID for pelt brushes.</summary>
    public const uint TypeId = 0x9D7E7558;

    /// <summary>The older version found in game data.</summary>
    public const uint Version6 = 6;

    /// <summary>The newer version found in game data.</summary>
    public const uint Version8 = 8;

    /// <summary>The highest version found in game data.</summary>
    public const uint MaxSupportedVersion = Version8;

    /// <summary>
    /// The versions the wrapper reads, in ascending order. A version below <see cref="MaxSupportedVersion"/> that is
    /// not in this list has no verified layout and is refused.
    /// </summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [Version6, Version8];

    private byte[] _raw = [];

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Format version (6 or 8); 0 when empty.</summary>
    public uint Version { get; private set; }

    /// <summary>Sims4Studio "BrushImageKey": instance id of the brush image.</summary>
    public ulong BrushImageKey { get; private set; }

    /// <summary>Sims4Studio "ThumbnailKey": instance id of the thumbnail.</summary>
    public ulong ThumbnailKey { get; private set; }

    /// <summary>Sims4Studio "B1" (0 to 4, or 9, in game data; meaning not established).</summary>
    public byte Unknown1 { get; private set; }

    /// <summary>Sims4Studio "F1" (meaning not established).</summary>
    public float Unknown2 { get; private set; }

    /// <summary>Sims4Studio "F2" (meaning not established).</summary>
    public float Unknown3 { get; private set; }

    /// <summary>Sims4Studio "F3" (meaning not established).</summary>
    public float Unknown4 { get; private set; }

    /// <summary>Sims4Studio "F4" (meaning not established).</summary>
    public float Unknown5 { get; private set; }

    /// <summary>Sims4Studio "F5" (meaning not established).</summary>
    public float Unknown6 { get; private set; }

    /// <summary>
    /// Sims4Studio "GameplayLockedDescriptionKey": string table key of the text shown while the brush is locked; null
    /// in version 6.
    /// </summary>
    public uint? GameplayLockedDescriptionKey { get; private set; }

    /// <summary>Sims4Studio "U1": last value of version 8 (0 in all game data); null in version 6.</summary>
    public uint? Unknown7 { get; private set; }

    /// <inheritdoc/>
    public PeltBrushResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var reader = new BoundedSpanReader(data, "Pelt brush");
        uint version = reader.ReadUInt32();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException("Pelt brush", version, MaxSupportedVersion);

        ulong brushImageKey = reader.ReadUInt64();
        ulong thumbnailKey = reader.ReadUInt64();
        byte unknown1 = reader.ReadByte();
        float unknown2 = reader.ReadSingle();
        float unknown3 = reader.ReadSingle();
        float unknown4 = reader.ReadSingle();
        float unknown5 = reader.ReadSingle();
        float unknown6 = reader.ReadSingle();
        uint? lockedKey = null;
        uint? unknown7 = null;
        if (version == Version8)
        {
            lockedKey = reader.ReadUInt32();
            unknown7 = reader.ReadUInt32();
        }
        reader.ExpectEnd();

        _raw = data.ToArray();
        Version = version;
        BrushImageKey = brushImageKey;
        ThumbnailKey = thumbnailKey;
        Unknown1 = unknown1;
        Unknown2 = unknown2;
        Unknown3 = unknown3;
        Unknown4 = unknown4;
        Unknown5 = unknown5;
        Unknown6 = unknown6;
        GameplayLockedDescriptionKey = lockedKey;
        Unknown7 = unknown7;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
