using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating ladder resources (type 0xCC09004D).
/// Source: legacy s4pi has no AResourceHandler for this type; the factory follows the handler pattern of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170.
/// </summary>
[ResourceHandler(LadderResource.TypeId)]
public sealed class LadderResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new LadderResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new LadderResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
