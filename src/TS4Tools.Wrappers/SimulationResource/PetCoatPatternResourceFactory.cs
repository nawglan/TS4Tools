using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating pet coat pattern resources.
/// Source: legacy s4pi registers no handler for type 0xC4DFAE6D and does not name the type. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(PetCoatPatternResource.TypeId)]
public sealed class PetCoatPatternResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new PetCoatPatternResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new PetCoatPatternResource(key, ReadOnlyMemory<byte>.Empty);
}
