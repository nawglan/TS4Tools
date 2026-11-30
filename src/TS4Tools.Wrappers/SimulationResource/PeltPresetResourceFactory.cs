using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating pelt preset resources.
/// Source: legacy s4pi registers no handler for type 0xC4DFAE6D and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(PeltPresetResource.TypeId)]
public sealed class PeltPresetResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new PeltPresetResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new PeltPresetResource(key, ReadOnlyMemory<byte>.Empty);
}
