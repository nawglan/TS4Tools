using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating 0x78C8BCE4 world manifest resources (Sims4Studio "WorldManifestResource").
/// Source: legacy s4pi registers no handler for type 0x78C8BCE4; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(WorldManifestResource.TypeId)]
public sealed class WorldManifestResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new WorldManifestResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new WorldManifestResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
