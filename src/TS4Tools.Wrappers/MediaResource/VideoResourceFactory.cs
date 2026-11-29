using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// Factory for creating video (<c>_AVI</c>) resources.
/// Source: legacy s4pi registers no handler for type 0x376840D7; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 99. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(VideoResource.TypeId)]
public sealed class VideoResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new VideoResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new VideoResource(key, ReadOnlyMemory<byte>.Empty);
}
