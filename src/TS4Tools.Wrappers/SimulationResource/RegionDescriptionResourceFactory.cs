using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating region description resources.
/// Source: legacy s4pi registers no handler for type 0xD65DAFF9; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 225. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(RegionDescriptionResource.TypeId)]
public sealed class RegionDescriptionResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new RegionDescriptionResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new RegionDescriptionResource(key, ReadOnlyMemory<byte>.Empty);
}
