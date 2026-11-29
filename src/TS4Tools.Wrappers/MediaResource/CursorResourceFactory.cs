using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// Factory for creating cursor (<c>_CUR</c>) resources.
/// Source: legacy s4pi registers no handler for type 0x26978421; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 76. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(CursorResource.TypeId)]
public sealed class CursorResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new CursorResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new CursorResource(key, ReadOnlyMemory<byte>.Empty);
}
