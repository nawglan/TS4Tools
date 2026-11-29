using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating 0x47FDDFBC water mask resources (Sims4Studio "WaterMaskResource").
/// Source: legacy s4pi registers no handler for type 0x47FDDFBC and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(WaterMaskResource.TypeId)]
public sealed class WaterMaskResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new WaterMaskResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new WaterMaskResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
