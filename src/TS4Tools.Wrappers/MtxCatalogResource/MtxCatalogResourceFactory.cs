// Source: legacy s4pi registers no handler for type 0x6DFF1A66; it is only named in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141. The handler pattern follows
// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.

using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating MTX catalog (<c>UNKN</c> 0x6DFF1A66, Sims4Studio <c>MTXCatalogResource</c>) resources.
/// Source: legacy s4pi registers no handler for type 0x6DFF1A66; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 141. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(MtxCatalogResource.TypeId)]
public sealed class MtxCatalogResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new MtxCatalogResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new MtxCatalogResource(key, ReadOnlyMemory<byte>.Empty);
}
