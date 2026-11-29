using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating <see cref="TerrainToolResource"/> resources.
/// Source: legacy s4pi registers no handler for type 0x1427C109 and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170. The type name follows
/// Sims4Studio.
/// </summary>
[ResourceHandler(TerrainToolResource.TypeId)]
public sealed class TerrainToolResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new TerrainToolResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new TerrainToolResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
