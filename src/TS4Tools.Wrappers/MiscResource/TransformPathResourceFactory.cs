using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating transform path resources.
/// Source: legacy s4pi registers no handler for type 0x3A1E944E and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(TransformPathResource.TypeId)]
public sealed class TransformPathResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new TransformPathResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new TransformPathResource(key, ReadOnlyMemory<byte>.Empty);
}
