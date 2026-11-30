using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating household description resources.
/// Source: legacy s4pi registers no handler for type 0x729F6C4F; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 148. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(HouseholdDescriptionResource.TypeId)]
public sealed class HouseholdDescriptionResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new HouseholdDescriptionResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new HouseholdDescriptionResource(key, ReadOnlyMemory<byte>.Empty);
}
