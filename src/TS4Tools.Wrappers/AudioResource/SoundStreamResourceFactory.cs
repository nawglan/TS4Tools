using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating sound stream (EA SNS) resources.
/// Source: legacy s4pi registers no handler for type 0x01EEF63A; it only names the type in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 11 (".sns", tag _AUD). The handler pattern
/// follows legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(SoundStreamResource.TypeId)]
public sealed class SoundStreamResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new SoundStreamResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new SoundStreamResource(key, ReadOnlyMemory<byte>.Empty);
}
