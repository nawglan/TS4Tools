using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating CMTX (generic MTX catalog) resources.
/// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 187 (type 0xAC03A936 = CMTX).
/// Legacy s4pi registers no handler for this type; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170.
/// </summary>
[ResourceHandler(GenericMtxResource.TypeId)]
public sealed class GenericMtxResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new GenericMtxResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new GenericMtxResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
