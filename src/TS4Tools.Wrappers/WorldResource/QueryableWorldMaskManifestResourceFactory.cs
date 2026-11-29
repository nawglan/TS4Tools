using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating 0x4E71B4E6 queryable world mask manifest resources (Sims4Studio "QueryableWorldMaskManifestResource").
/// Source: legacy s4pi registers no handler for type 0x4E71B4E6 and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(QueryableWorldMaskManifestResource.TypeId)]
public sealed class QueryableWorldMaskManifestResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new QueryableWorldMaskManifestResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new QueryableWorldMaskManifestResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
