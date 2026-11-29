using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating <see cref="CatalogValueResource"/> resources (terrain tool and pond catalog entries).
/// Source: legacy s4pi registers no handler for these types and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list them; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170. Type names follow
/// Sims4Studio.
/// </summary>
[ResourceHandler(TerrainToolType)]
[ResourceHandler(PondType)]
public sealed class CatalogValueResourceFactory : IResourceFactory
{
    /// <summary>Terrain tool catalog entry (Sims4Studio "TerrainToolResource").</summary>
    public const uint TerrainToolType = 0x1427C109;

    /// <summary>Pond catalog entry (Sims4Studio "PondResource").</summary>
    public const uint PondType = 0x5003333C;

    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new CatalogValueResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new CatalogValueResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
