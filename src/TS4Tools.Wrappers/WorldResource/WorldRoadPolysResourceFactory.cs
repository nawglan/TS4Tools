using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating 0x6F40796A world road polys resources (Sims4Studio "WorldRoadPolysResource").
/// Source: legacy s4pi registers no handler for type 0x6F40796A; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(WorldRoadPolysResource.TypeId)]
public sealed class WorldRoadPolysResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new WorldRoadPolysResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new WorldRoadPolysResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
