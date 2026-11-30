using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating lot description resources.
/// Source: legacy s4pi registers no handler for type 0x01942E2C and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(LotDescriptionResource.TypeId)]
public sealed class LotDescriptionResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new LotDescriptionResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new LotDescriptionResource(key, ReadOnlyMemory<byte>.Empty);
}
