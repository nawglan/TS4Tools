// Source: legacy s4pi has no wrapper for the Swarm visual effect types; legacy_references/Sims4Tools/s4pi Extras/
// Extensions/Extensions.txt line 256 names only 0xEA5118B0 ("_SWB"). The version 16 visual effect layout comes from a
// survey of all 33,469 visual effects (231,612 blocks) of the game install, all parsed byte-exactly. Version 3 comes
// from the 3,704 visual effects (14,056 blocks) of the older library in ClientFullBuild0.package. The field names
// follow Gibbed.Sims4's Swarm reader (VisualEffect and its block "description"; zlib licence, see NOTICE) and the Sims 3
// s3pi EffectResource wrapper; the fields without a known meaning are UnknownN in file order. No code was copied from
// another project.

namespace TS4Tools.Wrappers;

/// <summary>Scales that a block applies at one level of detail.</summary>
/// <param name="EmitScale">Emit scale.</param>
/// <param name="SizeScale">Size scale.</param>
/// <param name="AlphaScale">Alpha scale.</param>
public readonly record struct SwarmLodScale(float EmitScale, float SizeScale, float AlphaScale)
{
    /// <summary>The size in bytes.</summary>
    public const int Size = 12;
}

/// <summary>
/// One block of a visual effect: a reference from the effect to one component (or to another visual effect) with
/// its local transform and level-of-detail settings. Fields are in file order.
/// </summary>
public sealed class SwarmVisualEffectBlock
{
    /// <summary>The smallest size of a block in bytes of version 16 (all lists empty).</summary>
    public const int MinSize = 163;

    /// <summary>The smallest size of a block in bytes of version 3 (all lists empty).</summary>
    public const int MinSizeVersion3 = 115;

    /// <summary>The kind of the referenced component; <see cref="SwarmComponentType.VisualEffect"/> references another visual effect.</summary>
    public SwarmComponentType ComponentType { get; init; }

    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Local transform.</summary>
    public SwarmTransform LocalTransform { get; init; }

    /// <summary>First level of detail (1 to 8 in game data).</summary>
    public byte LodBegin { get; init; }

    /// <summary>Last level of detail (2 to 9 in game data).</summary>
    public byte LodEnd { get; init; }

    /// <summary>Scales per level of detail.</summary>
    public IReadOnlyList<SwarmLodScale> LodScales { get; init; } = [];

    /// <summary>Emit scale at the first level of detail (version 3 only; null in version 16).</summary>
    public float? EmitScaleBegin { get; init; }

    /// <summary>Emit scale at the last level of detail (version 3 only; null in version 16).</summary>
    public float? EmitScaleEnd { get; init; }

    /// <summary>Size scale at the first level of detail (version 3 only; null in version 16).</summary>
    public float? SizeScaleBegin { get; init; }

    /// <summary>Size scale at the last level of detail (version 3 only; null in version 16).</summary>
    public float? SizeScaleEnd { get; init; }

    /// <summary>Alpha scale at the first level of detail (version 3 only; null in version 16).</summary>
    public float? AlphaScaleBegin { get; init; }

    /// <summary>Alpha scale at the last level of detail (version 3 only; null in version 16).</summary>
    public float? AlphaScaleEnd { get; init; }

    /// <summary>App flags (0 in game data).</summary>
    public uint AppFlags { get; init; }

    /// <summary>App flags mask (0 in game data).</summary>
    public uint AppFlagsMask { get; init; }

    /// <summary>Selection group.</summary>
    public ushort SelectionGroup { get; init; }

    /// <summary>Selection chance as a fraction of 0xFFFF.</summary>
    public ushort SelectionChance { get; init; }

    /// <summary>Time scale.</summary>
    public float TimeScale { get; init; }

    /// <summary>
    /// Index of the referenced item in the section of <see cref="ComponentType"/>, or in the visual effect list for
    /// <see cref="SwarmComponentType.VisualEffect"/>. The resource checks that it is inside that list.
    /// </summary>
    public int ComponentIndex { get; init; }

    /// <summary>A byte (1, 2, 3 or 0x17 in game data).</summary>
    public byte Unknown1 { get; init; }

    /// <summary>A byte (0xFF, 1 to 4 or 0x17 in game data).</summary>
    public byte Unknown2 { get; init; }

    /// <summary>A curve.</summary>
    public IReadOnlyList<float> Unknown3 { get; init; } = [];

    /// <summary>A 64-bit value (all bits set in nearly all blocks; otherwise a small bit mask). Version 16 only; null in version 3.</summary>
    public ulong? Unknown4 { get; init; }

    /// <summary>A big-endian float, perhaps a rate (1.0 in most blocks). Version 16 only; null in version 3.</summary>
    public float? Unknown5 { get; init; }

    /// <summary>A big-endian uint32 (0 in game data). Version 16 only; null in version 3.</summary>
    public uint? Unknown6 { get; init; }

    /// <summary>A big-endian uint32 (0 or 1 in game data). Version 16 only; null in version 3.</summary>
    public uint? Unknown7 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown8 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown9 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown10 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown11 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown12 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown13 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown14 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown15 { get; init; }

    /// <summary>A curve (empty in game data). Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown16 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown17 { get; init; }

    /// <summary>A curve. Version 16 only; null in version 3.</summary>
    public IReadOnlyList<float>? Unknown18 { get; init; }

    /// <summary>A big-endian float (0.5 by default). Version 16 only; null in version 3.</summary>
    public float? Unknown19 { get; init; }

    /// <summary>A big-endian float (2.0 by default). Version 16 only; null in version 3.</summary>
    public float? Unknown20 { get; init; }

    internal static SwarmVisualEffectBlock Read(ref SwarmReader r, ushort version)
    {
        bool current = version >= 16;
        var type = (SwarmComponentType)r.U8();
        uint flags = r.U32();
        var transform = SwarmTransform.Read(ref r);
        byte lodBegin = r.U8();
        byte lodEnd = r.U8();
        var lodScales = ReadLodScales(ref r);
        var block = new SwarmVisualEffectBlock
        {
            ComponentType = type,
            Flags = flags,
            LocalTransform = transform,
            LodBegin = lodBegin,
            LodEnd = lodEnd,
            LodScales = lodScales,
            EmitScaleBegin = current ? null : r.FloatBE(),
            EmitScaleEnd = current ? null : r.FloatBE(),
            SizeScaleBegin = current ? null : r.FloatBE(),
            SizeScaleEnd = current ? null : r.FloatBE(),
            AlphaScaleBegin = current ? null : r.FloatBE(),
            AlphaScaleEnd = current ? null : r.FloatBE(),
            AppFlags = r.U32(),
            AppFlagsMask = r.U32(),
            SelectionGroup = r.U16(),
            SelectionChance = r.U16(),
            TimeScale = r.FloatBE(),
            ComponentIndex = ReadIndex(ref r),
            Unknown1 = r.U8(),
            Unknown2 = r.U8(),
            Unknown3 = r.FloatList("block Unknown3"),
        };
        if (!current)
            return block;

        return new SwarmVisualEffectBlock
        {
            ComponentType = block.ComponentType,
            Flags = block.Flags,
            LocalTransform = block.LocalTransform,
            LodBegin = block.LodBegin,
            LodEnd = block.LodEnd,
            LodScales = block.LodScales,
            AppFlags = block.AppFlags,
            AppFlagsMask = block.AppFlagsMask,
            SelectionGroup = block.SelectionGroup,
            SelectionChance = block.SelectionChance,
            TimeScale = block.TimeScale,
            ComponentIndex = block.ComponentIndex,
            Unknown1 = block.Unknown1,
            Unknown2 = block.Unknown2,
            Unknown3 = block.Unknown3,
            Unknown4 = r.U64(),
            Unknown5 = r.FloatBE(),
            Unknown6 = r.U32(),
            Unknown7 = r.U32(),
            Unknown8 = r.FloatList("block Unknown8"),
            Unknown9 = r.FloatList("block Unknown9"),
            Unknown10 = r.FloatList("block Unknown10"),
            Unknown11 = r.FloatList("block Unknown11"),
            Unknown12 = r.FloatList("block Unknown12"),
            Unknown13 = r.FloatList("block Unknown13"),
            Unknown14 = r.FloatList("block Unknown14"),
            Unknown15 = r.FloatList("block Unknown15"),
            Unknown16 = r.FloatList("block Unknown16"),
            Unknown17 = r.FloatList("block Unknown17"),
            Unknown18 = r.FloatList("block Unknown18"),
            Unknown19 = r.FloatBE(),
            Unknown20 = r.FloatBE(),
        };
    }

    /// <summary>The smallest size of a block in bytes for a visual effect version (all lists empty).</summary>
    internal static int MinSizeFor(ushort version) => version >= 16 ? MinSize : MinSizeVersion3;

    private static SwarmLodScale[] ReadLodScales(ref SwarmReader r)
    {
        int n = r.Count(SwarmLodScale.Size, "block LOD scales");
        var v = n == 0 ? [] : new SwarmLodScale[n];
        for (int i = 0; i < n; i++) v[i] = new SwarmLodScale(r.FloatBE(), r.FloatBE(), r.FloatBE());
        return v;
    }

    // A section holds at most SwarmContainerResource.MaxSectionCount items, so a larger index can never be valid.
    private static int ReadIndex(ref SwarmReader r)
    {
        int at = r.Position;
        uint index = r.U32();
        if (index >= SwarmContainerResource.MaxSectionCount)
            throw r.Error($"block component index {index} at offset {at} is outside every section");
        return (int)index;
    }
}

/// <summary>
/// One visual effect (version 16, or 3 in the older library): settings and the blocks that place its components.
/// Fields are in file order; a field that a version does not have is null.
/// </summary>
public sealed class SwarmVisualEffect
{
    /// <summary>The smallest size of a visual effect in bytes of version 16 (no LOD distances and no blocks).</summary>
    public const int MinSize = 53;

    /// <summary>The smallest size of a visual effect in bytes of version 3 (no LOD distances and no blocks).</summary>
    public const int MinSizeVersion3 = 49;

    /// <summary>Flags.</summary>
    public uint Flags { get; init; }

    /// <summary>Component app flags mask.</summary>
    public uint ComponentAppFlagsMask { get; init; }

    /// <summary>Notify message id (0 in game data).</summary>
    public uint NotifyMessageId { get; init; }

    /// <summary>Screen size range.</summary>
    public SwarmVector2 ScreenSizeRange { get; init; }

    /// <summary>Cursor active distance (little-endian float).</summary>
    public float CursorActiveDistance { get; init; }

    /// <summary>Cursor button (0 in game data).</summary>
    public byte CursorButton { get; init; }

    /// <summary>A big-endian uint32 (0 in nearly all effects, otherwise 204 or 216). Version 16 only; null in version 3.</summary>
    public uint? Unknown1 { get; init; }

    /// <summary>LOD distances.</summary>
    public IReadOnlyList<float> LodDistances { get; init; } = [];

    /// <summary>Extended LOD weights (0 in game data).</summary>
    public SwarmVector3 ExtendedLodWeights { get; init; }

    /// <summary>Seed (0 in game data).</summary>
    public uint Seed { get; init; }

    /// <summary>The blocks, in file order.</summary>
    public IReadOnlyList<SwarmVisualEffectBlock> Blocks { get; init; } = [];

    internal static SwarmVisualEffect Read(ref SwarmReader r, ushort version) => new()
    {
        Flags = r.U32(),
        ComponentAppFlagsMask = r.U32(),
        NotifyMessageId = r.U32(),
        ScreenSizeRange = r.Vector2(),
        CursorActiveDistance = r.FloatLE(),
        CursorButton = r.U8(),
        Unknown1 = version >= 16 ? r.U32() : null,
        LodDistances = r.FloatList("visual effect LOD distances"),
        ExtendedLodWeights = r.Vector3(),
        Seed = r.U32(),
        Blocks = ReadBlocks(ref r, version),
    };

    private static SwarmVisualEffectBlock[] ReadBlocks(ref SwarmReader r, ushort version)
    {
        int n = r.Count(SwarmVisualEffectBlock.MinSizeFor(version), "visual effect blocks");
        var v = n == 0 ? [] : new SwarmVisualEffectBlock[n];
        for (int i = 0; i < n; i++) v[i] = SwarmVisualEffectBlock.Read(ref r, version);
        return v;
    }
}
