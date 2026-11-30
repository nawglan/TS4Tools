using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating sync point schema resources.
/// Source: legacy s4pi registers no handler for type 0x2D277213 and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(SyncPointSchemaResource.TypeId)]
public sealed class SyncPointSchemaResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new SyncPointSchemaResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new SyncPointSchemaResource(key, ReadOnlyMemory<byte>.Empty);
}
