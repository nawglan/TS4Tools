// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 202 (0xB91E18DB UNKN .bnry) is the only
// mention of the type in legacy s4pi; there is no legacy handler. The layout comes from a survey of every resource of
// the type in the game install (see MagalogResource).
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating magalog (<c>0xB91E18DB</c>) resources.
/// Source: legacy s4pi registers no handler for type 0xB91E18DB; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 202. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(MagalogResource.TypeId)]
public sealed class MagalogResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new MagalogResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new MagalogResource(key, ReadOnlyMemory<byte>.Empty);
}
