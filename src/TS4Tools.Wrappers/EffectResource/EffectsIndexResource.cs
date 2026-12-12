// Source: legacy s4pi has no wrapper for type 0x1B19204A and legacy_references/Sims4Tools/s4pi Extras/Extensions/
// Extensions.txt does not name it (its line 256 names only the merged library 0xEA5118B0). The layout comes from a
// survey of the one resource of the type in the game install. Sims4Studio calls the type
// VisualEffectsInstanceMapResource and names its members Version, Items, EffectHash and EffectResource; the names here
// follow a Sims4Studio export of that resource. No code was copied from another project.
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>One entry of the visual effects index: an effect id and the instance of the file that holds it.</summary>
/// <param name="EffectHash">The effect id (FNV-1 64 of the effect name).</param>
/// <param name="EffectResource">Instance of the <see cref="EffectsResource"/> (0x1B192049) that holds the effect.</param>
public readonly record struct EffectsIndexItem(ulong EffectHash, ulong EffectResource)
{
    /// <summary>The size in bytes.</summary>
    public const int Size = 16;

    /// <inheritdoc/>
    public override string ToString() => $"0x{EffectHash:X16} -> 0x{EffectResource:X16}";
}

/// <summary>
/// The visual effects index (extension <c>.swh2</c>; Sims4Studio <c>VisualEffectsInstanceMapResource</c>): maps
/// each effect id to the instance of the <see cref="EffectsResource"/> (0x1B192049) that holds the effect.
/// Type ID: 0x1B19204A (group 0x0051185B in the game)
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper and Extensions.txt does not list the type. The layout comes from a survey of
/// the one resource of the type in the game install, <c>1B19204A:0051185B:5A1E6D0162252B3E</c> (535,532 bytes, 33,469
/// items, 12,213 files), which parses byte-exactly. All integers are big-endian.</para>
/// <code>
/// uint16  version (2)
/// uint32  file count (the number of distinct EffectResource values; Sims4Studio does not show it)
/// uint32  item count N
/// N x { uint64 EffectHash, uint64 EffectResource }
/// uint16  Unknown1 (Sims4Studio S1)
/// uint32  Unknown2, Unknown3, Unknown4, Unknown5 (Sims4Studio U1 to U4)
/// </code>
/// <para>The 18 bytes at the end are <c>0, 0, 1, 0, 0xFFFF</c> in the game. They match the empty auxiliary sections of
/// a Swarm file (aux 0 version 0 count 0, aux 1 version 0 count 0, end marker 0xFFFF), but that is a hint, not proof:
/// the values are kept and not checked. Sims4Studio shows the same values as S1, U1, U2, U3 and U4.</para>
/// <para>A Sims4Studio export of this resource from a newer game version has 33,852 items for 12,430 files; 33,468 of
/// the 33,469 installed items are in it with the same file, and its first items are in the same order.</para>
/// <para>The items are not sorted, so their order is kept. Every effect id occurs once in game data; the wrapper does
/// not enforce it (<see cref="TryGetEffectResource"/> returns the first match). The file count is kept as read. The
/// wrapper refuses a version other than 2, an item count that does not fit the data, and data that is not exactly 18
/// bytes after the items. The original bytes are written back unchanged. A resource of length 0 is valid and stays
/// empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public sealed class EffectsIndexResource : TypedResource
{
    /// <summary>Type ID for the visual effects index.</summary>
    public const uint TypeId = 0x1B19204A;

    /// <summary>The highest version found in game data (the only one).</summary>
    public const uint MaxSupportedVersion = 2;

    /// <summary>The versions the wrapper reads: 2, the only one in game data.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [2];

    /// <summary>The number of bytes after the items.</summary>
    public const int TrailerSize = 18;

    private const int HeaderSize = 10;
    private const string Name = "Visual effects index";

    private byte[] _raw = [];
    private Dictionary<ulong, ulong>? _lookup;

    /// <inheritdoc/>
    public EffectsIndexResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <summary>Format version (2); 0 when empty.</summary>
    public ushort Version { get; private set; }

    /// <summary>The number of effects files (distinct <see cref="EffectsIndexItem.EffectResource"/> values: 12,213 in the game).</summary>
    public uint FileCount { get; private set; }

    /// <summary>The items in file order.</summary>
    public IReadOnlyList<EffectsIndexItem> Items { get; private set; } = [];

    /// <summary>A uint16 after the items (Sims4Studio S1; 0 in the game).</summary>
    public ushort Unknown1 { get; private set; }

    /// <summary>A uint32 (Sims4Studio U1; 0 in the game).</summary>
    public uint Unknown2 { get; private set; }

    /// <summary>A uint32 (Sims4Studio U2; 1 in the game).</summary>
    public uint Unknown3 { get; private set; }

    /// <summary>A uint32 (Sims4Studio U3; 0 in the game).</summary>
    public uint Unknown4 { get; private set; }

    /// <summary>A uint32 (Sims4Studio U4; 0xFFFF in the game).</summary>
    public uint Unknown5 { get; private set; }

    /// <summary>
    /// Finds the instance of the <see cref="EffectsResource"/> that holds the effect with id <paramref name="effectHash"/>.
    /// </summary>
    public bool TryGetEffectResource(ulong effectHash, out ulong effectResource)
    {
        if (_lookup is null)
        {
            var map = new Dictionary<ulong, ulong>(Items.Count);
            foreach (var item in Items) map.TryAdd(item.EffectHash, item.EffectResource);
            _lookup = map;
        }
        return _lookup.TryGetValue(effectHash, out effectResource);
    }

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        if (data.Length < HeaderSize + TrailerSize)
            throw new ResourceFormatException($"{Name}: {data.Length} bytes are less than the {HeaderSize + TrailerSize} bytes of the header and the end");
        ushort version = BinaryPrimitives.ReadUInt16BigEndian(data);
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);
        uint fileCount = BinaryPrimitives.ReadUInt32BigEndian(data[2..]);
        uint count = BinaryPrimitives.ReadUInt32BigEndian(data[6..]);
        long expected = HeaderSize + (long)count * EffectsIndexItem.Size + TrailerSize;
        if (expected != data.Length)
        {
            throw new ResourceFormatException(
                $"{Name}: {count} items need {expected} bytes with the header and the end, but the data has {data.Length}");
        }

        var items = new EffectsIndexItem[count];
        int pos = HeaderSize;
        for (int i = 0; i < items.Length; i++, pos += EffectsIndexItem.Size)
        {
            items[i] = new EffectsIndexItem(
                BinaryPrimitives.ReadUInt64BigEndian(data[pos..]),
                BinaryPrimitives.ReadUInt64BigEndian(data[(pos + 8)..]));
        }

        _raw = data.ToArray();
        Version = version;
        FileCount = fileCount;
        Items = items;
        Unknown1 = BinaryPrimitives.ReadUInt16BigEndian(data[pos..]);
        Unknown2 = BinaryPrimitives.ReadUInt32BigEndian(data[(pos + 2)..]);
        Unknown3 = BinaryPrimitives.ReadUInt32BigEndian(data[(pos + 6)..]);
        Unknown4 = BinaryPrimitives.ReadUInt32BigEndian(data[(pos + 10)..]);
        Unknown5 = BinaryPrimitives.ReadUInt32BigEndian(data[(pos + 14)..]);
        _lookup = null;
    }

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
