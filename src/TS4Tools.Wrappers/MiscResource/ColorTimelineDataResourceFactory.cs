using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating color timeline data resources.
/// Source: legacy s4pi registers no handler for type 0xFD57A8D7. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineDataResource.cs lines 563-569.
/// </summary>
[ResourceHandler(ColorTimelineDataResource.TypeId)]
public sealed class ColorTimelineDataResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new ColorTimelineDataResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new ColorTimelineDataResource(key, ReadOnlyMemory<byte>.Empty);
}
