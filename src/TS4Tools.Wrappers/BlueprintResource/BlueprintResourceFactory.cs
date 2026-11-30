using TS4Tools.Resources;

namespace TS4Tools.Wrappers.Blueprint;

/// <summary>
/// Factory for creating blueprint (<c>_BPT</c>) resources.
/// Source: legacy s4pi registers no handler for type 0x3924DE26; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 102 and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/FileNameConverter.cs line 39 ("blueprint" -> 0x3924de26).
/// The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(BlueprintResource.TypeId)]
public sealed class BlueprintResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new BlueprintResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new BlueprintResource(key, ReadOnlyMemory<byte>.Empty);
}
