using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MiscResource;

/// <summary>
/// Factory for creating crossblended texture (CBTR) resources.
/// Source: legacy s4pi registers no handler for type 0xAEE860E4 and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// The type name follows Sims4Studio.
/// </summary>
[ResourceHandler(CrossblendedTextureResource.TypeId)]
public sealed class CrossblendedTextureResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new CrossblendedTextureResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new CrossblendedTextureResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
