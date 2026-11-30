using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating CAS color palette resources.
/// Source: legacy s4pi registers no handler for type 0xA7815676 and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(CasColorPaletteResource.TypeId)]
public sealed class CasColorPaletteResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new CasColorPaletteResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new CasColorPaletteResource(key, ReadOnlyMemory<byte>.Empty);
}
