using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// Factory for creating Scaleform GFx (<c>_GFX</c>) resources.
/// Source: legacy s4pi registers no handler for type 0x62ECC59A; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 138. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(ScaleformResource.TypeId)]
public sealed class ScaleformResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new ScaleformResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new ScaleformResource(key, ReadOnlyMemory<byte>.Empty);
}
