// Source: legacy s4pi has no wrapper for the Swarm visual effect types. legacy_references/Sims4Tools/s4pi Extras/
// Extensions/Extensions.txt line 256 ("0xEA5118B0  _SWB   .bnry") is the only mention; 0x1B192049 is not listed. The
// container layout comes from a survey of every resource of both types in the game install (12,213 resources of type
// 0x1B192049 and the one 0xEA5118B0 resource): each one parses with the layout below, consumes every byte, and its
// parsed values re-serialize byte for byte. The container order and names (component sections, auxiliary sections,
// visual effects) follow Gibbed.Sims4's Swarm reader (zlib licence, see NOTICE). No code was copied from another
// project.
using TS4Tools.Resources;
using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.Wrappers;

/// <summary>
/// The Swarm visual effect container that both <see cref="EffectsResource"/> (0x1B192049) and
/// <see cref="EffectsLibraryResource"/> (0xEA5118B0) hold: component sections, visual effects, and the id and name
/// tables of the effects.
/// </summary>
/// <remarks>
/// <para>The encoding is mixed-endian and not aligned: integers, counts and scalar floats are big-endian; vectors,
/// bounding boxes, matrices and colours are little-endian floats; strings are zero-terminated ASCII.</para>
/// <code>
/// uint16  Swarm version (2)
/// repeat: uint16 type, uint16 version, uint32 count, count items     component sections, then uint16 0xFFFF
/// repeat: uint16 type, uint16 version, uint32 count, count items     auxiliary sections, then uint16 0xFFFF
/// uint16  visual effect version (16), uint32 N, N visual effects
/// repeat: uint32 index, uint64 effect id                             id table, then uint32 0xFFFFFFFF
/// repeat: uint32 index, zero-terminated name                         name table, then uint32 0xFFFFFFFF
/// </code>
/// <para>Every file of the game writes all 14 component sections (types 1 to 15 without 10) in ascending order with
/// the versions of <see cref="SectionVersions"/>, then the two auxiliary sections (0 = maps, 1 = material, version
/// 0), even when a section is empty. The wrapper accepts a missing section but refuses a type out of order, an unknown
/// type, a version other than the one in the game, and items in a section that is always empty in the game (camera,
/// model, screen, fast particle and both auxiliary sections), because their layout cannot be verified. Each id and
/// name table entry names an index below N, each index occurs once in each table, and both tables have N entries.
/// Every block of a visual effect must reference an item inside its section (or another visual effect).</para>
/// <para>One older resource, the <see cref="EffectsLibraryResource"/> copy in <c>ClientFullBuild0.package</c>, uses
/// the older versions of <see cref="OlderSectionVersions"/> and visual effect version 3 (<see cref="SwarmLayout.Older"/>).
/// Its layout comes from a survey of that file: every byte is read, it re-serializes byte for byte, all 14,056 block
/// references are in range and all 3,704 ids are FNV-1 64 of their names. Only <see cref="EffectsLibraryResource"/>
/// accepts it, and only when every section and the visual effects use the older versions. The fields that the older
/// versions lack are null.</para>
/// <para>Limits: lists hold at most 4,096 items, strings at most 512 bytes, sections at most 65,536 items (the game's
/// largest are 316, 79 and 36,901). A count must also fit in the bytes that remain.</para>
/// <para>The whole resource is walked and validated when it is created, but the items are kept as offsets into the
/// original bytes: <see cref="SwarmItemList{T}"/> parses an item when it is read. The original bytes are written back
/// unchanged. A resource of length 0 is valid and stays empty.</para>
/// </remarks>
// The writer returns the stored bytes (Serialize), so a property grid edit would never be saved.
[ReadOnly(true)]
public abstract class SwarmContainerResource : TypedResource
{
    /// <summary>The Swarm version the wrapper reads (the only one in game data).</summary>
    public const uint MaxSupportedVersion = 2;

    /// <summary>The Swarm versions the wrapper reads.</summary>
    public static IReadOnlyList<uint> SupportedVersions { get; } = [2];

    /// <summary>The visual effect version the wrapper reads (the only one in game data).</summary>
    public const ushort SupportedVisualEffectVersion = 16;

    /// <summary>Most items accepted in one section, or visual effects in one file.</summary>
    public const int MaxSectionCount = 65536;

    /// <summary>The version of each component section in game data; any other version is refused.</summary>
    public static IReadOnlyDictionary<SwarmComponentType, ushort> SectionVersions { get; } =
        new Dictionary<SwarmComponentType, ushort>
        {
            [SwarmComponentType.Particle] = 27,
            [SwarmComponentType.Metaparticle] = 4,
            [SwarmComponentType.Decal] = 2,
            [SwarmComponentType.Sequence] = 1,
            [SwarmComponentType.Sound] = 10,
            [SwarmComponentType.Shake] = 1,
            [SwarmComponentType.Camera] = 1,
            [SwarmComponentType.Model] = 1,
            [SwarmComponentType.Screen] = 1,
            [SwarmComponentType.Game] = 1,
            [SwarmComponentType.FastParticle] = 1,
            [SwarmComponentType.Distribute] = 1,
            [SwarmComponentType.Ribbon] = 3,
            [SwarmComponentType.Sprite] = 5,
        }.ToFrozenDictionary();

    /// <summary>
    /// The section versions of the older layout, which only the <see cref="EffectsLibraryResource"/> copy in
    /// <c>ClientFullBuild0.package</c> has. That file has no sprite section, so a sprite section is not accepted in
    /// this layout.
    /// </summary>
    public static IReadOnlyDictionary<SwarmComponentType, ushort> OlderSectionVersions { get; } =
        new Dictionary<SwarmComponentType, ushort>
        {
            [SwarmComponentType.Particle] = 7,
            [SwarmComponentType.Metaparticle] = 1,
            [SwarmComponentType.Decal] = 2,
            [SwarmComponentType.Sequence] = 1,
            [SwarmComponentType.Sound] = 2,
            [SwarmComponentType.Shake] = 1,
            [SwarmComponentType.Camera] = 1,
            [SwarmComponentType.Model] = 1,
            [SwarmComponentType.Screen] = 1,
            [SwarmComponentType.Game] = 1,
            [SwarmComponentType.FastParticle] = 1,
            [SwarmComponentType.Distribute] = 1,
            [SwarmComponentType.Ribbon] = 2,
        }.ToFrozenDictionary();

    /// <summary>The visual effect version of the older layout.</summary>
    public const ushort OlderVisualEffectVersion = 3;

    private const ushort EndOfSections = 0xFFFF;
    private const uint EndOfTable = 0xFFFF_FFFF;

    private byte[] _raw = [];
    private Dictionary<ulong, int>? _indexByIid;

    /// <inheritdoc/>
    protected SwarmContainerResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <summary>The name used in messages.</summary>
    protected abstract string Name { get; }

    /// <summary>True when the resource holds no data.</summary>
    public bool IsEmpty => _raw.Length == 0;

    /// <summary>Length of the data in bytes.</summary>
    public int Length => _raw.Length;

    /// <summary>The Swarm version (2); 0 when empty.</summary>
    public ushort Version { get; private set; }

    /// <summary>The visual effect version (16, or 3 in the older layout); 0 when empty.</summary>
    public ushort VisualEffectVersion { get; private set; }

    /// <summary>Which set of section versions the resource uses; <see cref="SwarmLayout.Current"/> when empty.</summary>
    public SwarmLayout Layout { get; private set; }

    /// <summary>
    /// True when the type accepts <see cref="SwarmLayout.Older"/>. Only <see cref="EffectsLibraryResource"/> does,
    /// because only one resource of that type has it.
    /// </summary>
    private protected virtual bool AcceptsOlderLayout => false;

    /// <summary>
    /// The visual effects by index, each with its id and name. The id is FNV-1 64 of the name in all game data (see
    /// <see cref="ComputeEffectIid"/>); the wrapper does not enforce it.
    /// </summary>
    public IReadOnlyList<SwarmEffectName> Effects { get; private set; } = [];

    /// <summary>The section headers in file order (component sections first, then auxiliary sections).</summary>
    public IReadOnlyList<SwarmSection> Sections { get; private set; } = [];

    /// <summary>The visual effects.</summary>
    public SwarmItemList<SwarmVisualEffect> VisualEffects { get; private set; } = SwarmItemList<SwarmVisualEffect>.Empty;

    /// <summary>Particle emitters (section 1).</summary>
    public SwarmItemList<SwarmParticleEffect> Particles { get; private set; } = SwarmItemList<SwarmParticleEffect>.Empty;

    /// <summary>Metaparticle emitters (section 2).</summary>
    public SwarmItemList<SwarmMetaparticleEffect> Metaparticles { get; private set; } = SwarmItemList<SwarmMetaparticleEffect>.Empty;

    /// <summary>Decals (section 3).</summary>
    public SwarmItemList<SwarmDecalEffect> Decals { get; private set; } = SwarmItemList<SwarmDecalEffect>.Empty;

    /// <summary>Sequences (section 4).</summary>
    public SwarmItemList<SwarmSequenceEffect> Sequences { get; private set; } = SwarmItemList<SwarmSequenceEffect>.Empty;

    /// <summary>Sounds (section 5).</summary>
    public SwarmItemList<SwarmSoundEffect> Sounds { get; private set; } = SwarmItemList<SwarmSoundEffect>.Empty;

    /// <summary>Camera shakes (section 6).</summary>
    public SwarmItemList<SwarmShakeEffect> Shakes { get; private set; } = SwarmItemList<SwarmShakeEffect>.Empty;

    /// <summary>Game message effects (section 11).</summary>
    public SwarmItemList<SwarmGameEffect> Games { get; private set; } = SwarmItemList<SwarmGameEffect>.Empty;

    /// <summary>Distribute effects (section 13).</summary>
    public SwarmItemList<SwarmDistributeEffect> Distributes { get; private set; } = SwarmItemList<SwarmDistributeEffect>.Empty;

    /// <summary>Ribbons (section 14).</summary>
    public SwarmItemList<SwarmRibbonEffect> Ribbons { get; private set; } = SwarmItemList<SwarmRibbonEffect>.Empty;

    /// <summary>Sprites and beams (section 15).</summary>
    public SwarmItemList<SwarmSpriteEffect> Sprites { get; private set; } = SwarmItemList<SwarmSpriteEffect>.Empty;

    /// <summary>The id table in file order (not sorted; the order is kept).</summary>
    public IReadOnlyList<SwarmIdEntry> IdTable { get; private set; } = [];

    /// <summary>The name table in file order (not sorted; the order is kept).</summary>
    public IReadOnlyList<SwarmNameEntry> NameTable { get; private set; } = [];

    /// <summary>The effect id of a name: FNV-1 64 (not FNV-1a) of the lower-case name, as in all game data.</summary>
    public static ulong ComputeEffectIid(string name) => FnvHash.Fnv64(name);

    /// <summary>Finds the visual effect with the effect id <paramref name="iid"/>.</summary>
    public bool TryGetEffect(ulong iid, out SwarmEffectName effect)
    {
        if (_indexByIid is null)
        {
            var map = new Dictionary<ulong, int>(Effects.Count);
            foreach (var e in Effects) map.TryAdd(e.Iid, e.Index);
            _indexByIid = map;
        }
        if (_indexByIid.TryGetValue(iid, out int index))
        {
            effect = Effects[index];
            return true;
        }
        effect = default;
        return false;
    }

    /// <summary>Finds the visual effect named <paramref name="name"/> in the name table (exact match).</summary>
    public bool TryGetEffect(string name, out SwarmEffectName effect)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var e in Effects)
        {
            if (string.Equals(e.Name, name, StringComparison.Ordinal))
            {
                effect = e;
                return true;
            }
        }
        effect = default;
        return false;
    }

    /// <summary>The number of items of a component type (or of visual effects for <see cref="SwarmComponentType.VisualEffect"/>).</summary>
    public int GetComponentCount(SwarmComponentType type) => type switch
    {
        SwarmComponentType.VisualEffect => VisualEffects.Count,
        SwarmComponentType.Particle => Particles.Count,
        SwarmComponentType.Metaparticle => Metaparticles.Count,
        SwarmComponentType.Decal => Decals.Count,
        SwarmComponentType.Sequence => Sequences.Count,
        SwarmComponentType.Sound => Sounds.Count,
        SwarmComponentType.Shake => Shakes.Count,
        SwarmComponentType.Game => Games.Count,
        SwarmComponentType.Distribute => Distributes.Count,
        SwarmComponentType.Ribbon => Ribbons.Count,
        SwarmComponentType.Sprite => Sprites.Count,
        _ => 0,
    };

    /// <summary>
    /// The item that a block references: a <see cref="SwarmVisualEffect"/> for
    /// <see cref="SwarmComponentType.VisualEffect"/>, otherwise the component record of that family.
    /// </summary>
    public object GetComponent(SwarmVisualEffectBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return GetComponent(block.ComponentType, block.ComponentIndex);
    }

    /// <summary>The item at <paramref name="index"/> of the section of <paramref name="type"/>.</summary>
    public object GetComponent(SwarmComponentType type, int index) => type switch
    {
        SwarmComponentType.VisualEffect => VisualEffects[index],
        SwarmComponentType.Particle => Particles[index],
        SwarmComponentType.Metaparticle => Metaparticles[index],
        SwarmComponentType.Decal => Decals[index],
        SwarmComponentType.Sequence => Sequences[index],
        SwarmComponentType.Sound => Sounds[index],
        SwarmComponentType.Shake => Shakes[index],
        SwarmComponentType.Game => Games[index],
        SwarmComponentType.Distribute => Distributes[index],
        SwarmComponentType.Ribbon => Ribbons[index],
        SwarmComponentType.Sprite => Sprites[index],
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "No items of this type are read"),
    };

    /// <summary>Reads the bytes before the Swarm version (the leading byte of <see cref="EffectsResource"/>).</summary>
    private protected abstract int ReadPrefix(ReadOnlySpan<byte> data);

    /// <inheritdoc/>
    protected sealed override void Parse(ReadOnlySpan<byte> data)
    {
        // Layout verified against game data (see class remarks); no legacy parser exists.
        var raw = data.ToArray();
        int start = ReadPrefix(raw);
        var r = new SwarmReader(raw, Name, start);

        ushort version = r.U16();
        if (!SupportedVersions.Contains(version))
            throw new UnsupportedResourceVersionException(Name, version, MaxSupportedVersion);

        var sections = new List<SwarmSection>(16);
        var offsets = new Dictionary<SwarmComponentType, int[]>();
        var versions = new Dictionary<SwarmComponentType, ushort>();
        // A file must use one layout for all its sections: each flag stays true while every version read so far
        // belongs to that layout.
        bool current = true;
        bool older = AcceptsOlderLayout;
        int last = 0;
        while (true)
        {
            int at = r.Position;
            ushort type = r.U16();
            if (type == EndOfSections) break;
            var kind = (SwarmComponentType)type;
            if (type <= last || type > byte.MaxValue || !SectionVersions.TryGetValue(kind, out ushort expected))
                throw r.Error($"component section type {type} at offset {at} is unknown or out of order (after {last})");
            last = type;
            ushort sectionVersion = r.U16();
            current &= sectionVersion == expected;
            older &= OlderSectionVersions.TryGetValue(kind, out ushort olderVersion) && sectionVersion == olderVersion;
            if (!current && !older)
            {
                throw new UnsupportedResourceVersionException($"{Name} {kind} section", sectionVersion, expected,
                    $"{Name}: {kind} section version {sectionVersion} has no verified layout together with the sections " +
                    $"before it (game data has version {expected})");
            }
            int minSize = MinItemSize(kind, sectionVersion);
            int count = r.Count(minSize, $"{kind} section", MaxSectionCount);
            if (count != 0 && minSize == 0)
                throw r.Error($"{kind} section has {count} items, but this section is empty in all game data and its layout is unknown");
            sections.Add(new SwarmSection(type, sectionVersion, count, r.Position, false));
            versions[kind] = sectionVersion;
            offsets[kind] = WalkItems(ref r, count, kind, sectionVersion);
        }

        int lastAux = -1;
        while (true)
        {
            int at = r.Position;
            ushort type = r.U16();
            if (type == EndOfSections) break;
            if (type <= lastAux || type > 1)
                throw r.Error($"auxiliary section type {type} at offset {at} is unknown or out of order");
            lastAux = type;
            ushort auxVersion = r.U16();
            if (auxVersion != 0)
            {
                throw new UnsupportedResourceVersionException($"{Name} auxiliary section {type}", auxVersion, 0,
                    $"{Name}: auxiliary section {type} version {auxVersion} has no verified layout (game data has only version 0)");
            }
            uint count = r.U32();
            if (count != 0)
                throw r.Error($"auxiliary section {type} has {count} items, but it is empty in all game data and its layout is unknown");
            sections.Add(new SwarmSection(type, auxVersion, 0, r.Position, true));
        }

        ushort veVersion = r.U16();
        current &= veVersion == SupportedVisualEffectVersion;
        older &= veVersion == OlderVisualEffectVersion;
        if (!current && !older)
        {
            throw new UnsupportedResourceVersionException($"{Name} visual effect", veVersion, SupportedVisualEffectVersion,
                $"{Name}: visual effect version {veVersion} has no verified layout together with the sections before it " +
                $"(game data has version {SupportedVisualEffectVersion})");
        }
        int effectCount = r.Count(
            veVersion >= SupportedVisualEffectVersion ? SwarmVisualEffect.MinSize : SwarmVisualEffect.MinSizeVersion3,
            "visual effects", MaxSectionCount);
        var effectOffsets = new int[effectCount];
        for (int i = 0; i < effectCount; i++)
        {
            effectOffsets[i] = r.Position;
            var effect = SwarmVisualEffect.Read(ref r, veVersion);
            // A block of type VisualEffect may reference its own effect, and such references may form a cycle; only
            // the range is checked here. Code that follows these references needs a visited set.
            for (int b = 0; b < effect.Blocks.Count; b++)
            {
                var block = effect.Blocks[b];
                int available = block.ComponentType == SwarmComponentType.VisualEffect
                    ? effectCount
                    : offsets.TryGetValue(block.ComponentType, out var o) ? o.Length : -1;
                if (available < 0 && !SectionVersions.ContainsKey(block.ComponentType))
                    throw r.Error($"visual effect {i} block {b} references unknown component type {(byte)block.ComponentType}");
                if (block.ComponentIndex >= available)
                {
                    throw r.Error($"visual effect {i} block {b} references {block.ComponentType} {block.ComponentIndex}, " +
                        $"but the section has {Math.Max(available, 0)} items");
                }
            }
        }

        var iids = new ulong[effectCount];
        var idTable = new List<SwarmIdEntry>(effectCount);
        var seen = new bool[effectCount];
        while (true)
        {
            int at = r.Position;
            uint index = r.U32();
            if (index == EndOfTable) break;
            if (index >= (uint)effectCount || seen[index])
                throw r.Error($"id table index {index} at offset {at} is out of range or repeated ({effectCount} visual effects)");
            seen[index] = true;
            ulong iid = r.U64();
            iids[index] = iid;
            idTable.Add(new SwarmIdEntry((int)index, iid));
        }
        if (idTable.Count != effectCount)
            throw r.Error($"id table has {idTable.Count} entries for {effectCount} visual effects");

        var names = new string[effectCount];
        var nameTable = new List<SwarmNameEntry>(effectCount);
        Array.Clear(seen);
        while (true)
        {
            int at = r.Position;
            uint index = r.U32();
            if (index == EndOfTable) break;
            if (index >= (uint)effectCount || seen[index])
                throw r.Error($"name table index {index} at offset {at} is out of range or repeated ({effectCount} visual effects)");
            seen[index] = true;
            string name = r.String();
            names[index] = name;
            nameTable.Add(new SwarmNameEntry((int)index, name));
        }
        if (nameTable.Count != effectCount)
            throw r.Error($"name table has {nameTable.Count} entries for {effectCount} visual effects");
        r.ExpectEnd();

        var effects = new SwarmEffectName[effectCount];
        for (int i = 0; i < effectCount; i++) effects[i] = new SwarmEffectName(i, iids[i], names[i]);

        _raw = raw;
        Version = version;
        VisualEffectVersion = veVersion;
        Layout = current ? SwarmLayout.Current : SwarmLayout.Older;
        Effects = effects;
        Sections = sections;
        VisualEffects = new SwarmItemList<SwarmVisualEffect>(raw, effectOffsets, SwarmVisualEffect.Read, Name, veVersion);
        Particles = MakeList<SwarmParticleEffect>(raw, offsets, versions, SwarmComponentType.Particle, SwarmParticleEffect.Read);
        Metaparticles = MakeList<SwarmMetaparticleEffect>(raw, offsets, versions, SwarmComponentType.Metaparticle, SwarmMetaparticleEffect.Read);
        Decals = MakeList<SwarmDecalEffect>(raw, offsets, versions, SwarmComponentType.Decal, SwarmDecalEffect.Read);
        Sequences = MakeList<SwarmSequenceEffect>(raw, offsets, versions, SwarmComponentType.Sequence, SwarmSequenceEffect.Read);
        Sounds = MakeList<SwarmSoundEffect>(raw, offsets, versions, SwarmComponentType.Sound, SwarmSoundEffect.Read);
        Shakes = MakeList<SwarmShakeEffect>(raw, offsets, versions, SwarmComponentType.Shake, SwarmShakeEffect.Read);
        Games = MakeList<SwarmGameEffect>(raw, offsets, versions, SwarmComponentType.Game, SwarmGameEffect.Read);
        Distributes = MakeList<SwarmDistributeEffect>(raw, offsets, versions, SwarmComponentType.Distribute, SwarmDistributeEffect.Read);
        Ribbons = MakeList<SwarmRibbonEffect>(raw, offsets, versions, SwarmComponentType.Ribbon, SwarmRibbonEffect.Read);
        Sprites = MakeList<SwarmSpriteEffect>(raw, offsets, versions, SwarmComponentType.Sprite, SwarmSpriteEffect.Read);
        IdTable = idTable;
        NameTable = nameTable;
        _indexByIid = null;
    }

    private SwarmItemList<T> MakeList<T>(byte[] raw, Dictionary<SwarmComponentType, int[]> offsets,
        Dictionary<SwarmComponentType, ushort> versions, SwarmComponentType type, SwarmItemList<T>.ItemReader read) =>
        offsets.TryGetValue(type, out var o) && o.Length > 0
            ? new SwarmItemList<T>(raw, o, read, Name, versions[type])
            : SwarmItemList<T>.Empty;

    // Walks and validates every item of a section; the parsed items are dropped, only their offsets are kept.
    private static int[] WalkItems(ref SwarmReader r, int count, SwarmComponentType kind, ushort version)
    {
        var offsets = count == 0 ? [] : new int[count];
        for (int i = 0; i < count; i++)
        {
            offsets[i] = r.Position;
            switch (kind)
            {
                case SwarmComponentType.Particle: SwarmParticleEffect.Read(ref r, version); break;
                case SwarmComponentType.Metaparticle: SwarmMetaparticleEffect.Read(ref r, version); break;
                case SwarmComponentType.Decal: SwarmDecalEffect.Read(ref r, version); break;
                case SwarmComponentType.Sequence: SwarmSequenceEffect.Read(ref r, version); break;
                case SwarmComponentType.Sound: SwarmSoundEffect.Read(ref r, version); break;
                case SwarmComponentType.Shake: SwarmShakeEffect.Read(ref r, version); break;
                case SwarmComponentType.Game: SwarmGameEffect.Read(ref r, version); break;
                case SwarmComponentType.Distribute: SwarmDistributeEffect.Read(ref r, version); break;
                case SwarmComponentType.Ribbon: SwarmRibbonEffect.Read(ref r, version); break;
                case SwarmComponentType.Sprite: SwarmSpriteEffect.Read(ref r, version); break;
                default: throw r.Error($"{kind} items cannot be read");
            }
        }
        return offsets;
    }

    // A lower bound of the item size of each family (all lists and strings empty), used to check section counts
    // before anything is read. 0 marks a family that is empty in all game data.
    private static int MinItemSize(SwarmComponentType kind, ushort version) => kind switch
    {
        SwarmComponentType.Sound when version < 10 => 25,
        SwarmComponentType.Particle => 300,
        SwarmComponentType.Metaparticle => 250,
        SwarmComponentType.Decal => 75,
        SwarmComponentType.Sequence => 8,
        SwarmComponentType.Sound => 51,
        SwarmComponentType.Shake => 25,
        SwarmComponentType.Game => 45,
        SwarmComponentType.Distribute => 200,
        SwarmComponentType.Ribbon => 150,
        SwarmComponentType.Sprite => 150,
        _ => 0,
    };

    /// <inheritdoc/>
    protected override ReadOnlyMemory<byte> Serialize() => _raw;
}
