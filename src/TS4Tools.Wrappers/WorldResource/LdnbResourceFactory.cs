using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating LDNB (0x3EAAA87C) resources.
/// Source: legacy s4pi registers no handler for type 0x3EAAA87C and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(LdnbResource.TypeId)]
public sealed class LdnbResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new LdnbResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new LdnbResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
