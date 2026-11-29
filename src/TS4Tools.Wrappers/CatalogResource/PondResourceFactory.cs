using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating <see cref="PondResource"/> resources.
/// Source: legacy s4pi registers no handler for type 0x5003333C and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/CatalogResource/CFTRResource.cs lines 164-170. The type name follows
/// Sims4Studio.
/// </summary>
[ResourceHandler(PondResource.TypeId)]
public sealed class PondResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new PondResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new PondResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
