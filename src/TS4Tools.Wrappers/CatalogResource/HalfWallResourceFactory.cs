using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating half wall (CWST) resources (type 0x9151E6BC).
/// Source: legacy s4pi has no AResourceHandler for this type (only the CWST tag in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 167); the factory follows the handler
/// pattern of legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170.
/// </summary>
[ResourceHandler(HalfWallResource.TypeId)]
public sealed class HalfWallResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new HalfWallResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new HalfWallResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
