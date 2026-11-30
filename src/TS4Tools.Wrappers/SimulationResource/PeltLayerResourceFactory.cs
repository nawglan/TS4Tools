using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating pelt layer resources.
/// Source: legacy s4pi registers no handler for type 0x26AF8338 and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(PeltLayerResource.TypeId)]
public sealed class PeltLayerResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new PeltLayerResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new PeltLayerResource(key, ReadOnlyMemory<byte>.Empty);
}
