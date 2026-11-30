using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating color timeline resources.
/// Source: legacy s4pi registers no handler for type 0xFD57A8D7. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(ColorTimelineResource.TypeId)]
public sealed class ColorTimelineResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new ColorTimelineResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new ColorTimelineResource(key, ReadOnlyMemory<byte>.Empty);
}
