using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating decorative trim resources (S4S "DecoTrimResource").
/// Source: legacy s4pi has no handler for type 0x13CF0ED2; this follows the handler pattern of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 167-173.
/// </summary>
[ResourceHandler(DecoTrimResource.TypeId)]
public sealed class DecoTrimResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new DecoTrimResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new DecoTrimResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
