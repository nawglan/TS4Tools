using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating audio configuration (PRPX) resources.
/// Source: legacy s4pi registers no handler for type 0xFD04E3BE; it only names the type in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 271. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(AudioConfigurationResource.TypeId)]
public sealed class AudioConfigurationResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new AudioConfigurationResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new AudioConfigurationResource(key, ReadOnlyMemory<byte>.Empty);
}
