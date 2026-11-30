using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating thumbnail index resources.
/// Source: legacy s4pi registers no handler for type 0xB93A9915; it only names the type in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 203 ("UNKN .bnry"). The layout comes from a
/// survey of every resource of the type in the game install. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(ThumbnailIndexResource.TypeId)]
public sealed class ThumbnailIndexResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new ThumbnailIndexResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new ThumbnailIndexResource(key, ReadOnlyMemory<byte>.Empty);
}
