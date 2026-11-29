using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating 0x07576A17 cutout polygon resources (Sims4Studio "CutoutPolyResource").
/// Source: legacy s4pi registers no handler for type 0x07576A17 and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(CutoutPolyResource.TypeId)]
public sealed class CutoutPolyResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new CutoutPolyResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new CutoutPolyResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
