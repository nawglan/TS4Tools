using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating 0x0119B36D queryable world mask resources (name inferred from the QWMK magic; Sims4Studio shows an image mask).
/// Source: legacy s4pi registers no handler for type 0x0119B36D and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(QueryableWorldMaskResource.TypeId)]
public sealed class QueryableWorldMaskResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new QueryableWorldMaskResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new QueryableWorldMaskResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
