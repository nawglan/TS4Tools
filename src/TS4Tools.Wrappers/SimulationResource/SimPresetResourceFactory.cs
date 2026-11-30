using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating sim preset resources.
/// Source: legacy s4pi registers no handler for type 0x105205BA (Extensions.txt lists it only as UNKN). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(SimPresetResource.TypeId)]
public sealed class SimPresetResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new SimPresetResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new SimPresetResource(key, ReadOnlyMemory<byte>.Empty);
}
