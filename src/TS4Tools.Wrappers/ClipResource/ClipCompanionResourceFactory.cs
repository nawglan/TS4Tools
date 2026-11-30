using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating clip companion resources.
/// Source: legacy s4pi registers no handler for type 0x06AC244F and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(ClipCompanionResource.TypeId)]
public sealed class ClipCompanionResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new ClipCompanionResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new ClipCompanionResource(key, ReadOnlyMemory<byte>.Empty);
}
