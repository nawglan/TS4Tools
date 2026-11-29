using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating object catalog set resources (type 0xFF56010C).
/// Source: legacy s4pi has no AResourceHandler for this type; the factory follows the handler pattern of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170.
/// </summary>
[ResourceHandler(ObjectCatalogSetResource.TypeId)]
public sealed class ObjectCatalogSetResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new ObjectCatalogSetResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new ObjectCatalogSetResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
