using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating modifier variant tables.
/// Source: legacy s4pi registers no handler for type 0x010FAF71; it only names the type in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 4 ("UNKN .bnry"). The layout comes from a
/// survey of every resource of the type in the game install. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(ModifierVariantTableResource.TypeId)]
public sealed class ModifierVariantTableResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new ModifierVariantTableResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new ModifierVariantTableResource(key, ReadOnlyMemory<byte>.Empty);
}
