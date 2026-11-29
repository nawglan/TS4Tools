using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating platform trim resources (S4S "PlatformResource").
/// Source: legacy s4pi has no handler for type 0x99C07284; this follows the handler pattern of
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFLTResource.cs lines 167-173.
/// </summary>
[ResourceHandler(PlatformTrimResource.TypeId)]
public sealed class PlatformTrimResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new PlatformTrimResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new PlatformTrimResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
