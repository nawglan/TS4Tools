using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating wall trim resources (S4S "WallTrimResource").
/// Source: legacy s4pi has no handler for type 0xFE33068E; this follows the handler pattern of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 167-173.
/// </summary>
[ResourceHandler(WallTrimResource.TypeId)]
public sealed class WallTrimResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new WallTrimResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new WallTrimResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
