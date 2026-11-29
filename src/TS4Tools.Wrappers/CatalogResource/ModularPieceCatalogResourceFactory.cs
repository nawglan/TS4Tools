using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating modular piece (CPMP) catalog resources (type 0xA0451CBD).
/// Source: legacy s4pi has no AResourceHandler for this type (only the CPMP tag in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 181); the factory follows the handler
/// pattern of legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170.
/// </summary>
[ResourceHandler(ModularPieceCatalogResource.TypeId)]
public sealed class ModularPieceCatalogResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new ModularPieceCatalogResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new ModularPieceCatalogResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
