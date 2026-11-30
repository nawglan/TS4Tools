using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating pelt brush resources.
/// Source: legacy s4pi registers no handler for type 0x9D7E7558 and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(PeltBrushResource.TypeId)]
public sealed class PeltBrushResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new PeltBrushResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new PeltBrushResource(key, ReadOnlyMemory<byte>.Empty);
}
