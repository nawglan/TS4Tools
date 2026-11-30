using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating blueprint image (<c>_BPI</c>) resources.
/// Source: legacy s4pi registers no handler for type 0xD33C281E; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 222 and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs line 40 ("bpi" -> 0xd33c281e).
/// The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(BlueprintImageResource.TypeId)]
public sealed class BlueprintImageResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new BlueprintImageResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new BlueprintImageResource(key, ReadOnlyMemory<byte>.Empty);
}
