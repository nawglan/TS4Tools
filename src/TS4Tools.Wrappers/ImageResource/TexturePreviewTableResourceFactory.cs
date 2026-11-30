using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating texture preview table resources.
/// Source: legacy s4pi registers no handler for type 0xC71CA490; it only names the type in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 217 ("UNKN .bnry"). The layout comes from a
/// survey of every resource of the type in the game install. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(TexturePreviewTableResource.TypeId)]
public sealed class TexturePreviewTableResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new TexturePreviewTableResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new TexturePreviewTableResource(key, ReadOnlyMemory<byte>.Empty);
}
