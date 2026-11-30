using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating audio property (PRPX) resources.
/// Source: legacy s4pi registers no handler for type 0xFD04E3BE; it only names the type in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 271. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(AudioPropertyResource.TypeId)]
public sealed class AudioPropertyResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new AudioPropertyResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new AudioPropertyResource(key, ReadOnlyMemory<byte>.Empty);
}
