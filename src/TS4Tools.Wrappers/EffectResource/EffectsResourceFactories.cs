// Source: legacy s4pi registers no handler for types 0x1B192049, 0xEA5118B0 and 0x1B19204A; it only names 0xEA5118B0 in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 256 ("_SWB"). The handler pattern follows
// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>Factory for split visual effects files (<see cref="EffectsResource"/>, 0x1B192049).</summary>
[ResourceHandler(EffectsResource.TypeId)]
public sealed class EffectsResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new EffectsResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new EffectsResource(key, ReadOnlyMemory<byte>.Empty);
}

/// <summary>Factory for the merged visual effects library (<see cref="EffectsLibraryResource"/>, 0xEA5118B0).</summary>
[ResourceHandler(EffectsLibraryResource.TypeId)]
public sealed class EffectsLibraryResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new EffectsLibraryResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new EffectsLibraryResource(key, ReadOnlyMemory<byte>.Empty);
}

/// <summary>Factory for the visual effects index (<see cref="EffectsIndexResource"/>, 0x1B19204A).</summary>
[ResourceHandler(EffectsIndexResource.TypeId)]
public sealed class EffectsIndexResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new EffectsIndexResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new EffectsIndexResource(key, ReadOnlyMemory<byte>.Empty);
}
