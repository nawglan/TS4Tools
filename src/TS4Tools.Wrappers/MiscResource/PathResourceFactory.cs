using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating path resources.
/// Source: legacy s4pi registers no handler for type 0x3A1E944E and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(PathResource.TypeId)]
public sealed class PathResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new PathResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new PathResource(key, ReadOnlyMemory<byte>.Empty);
}
