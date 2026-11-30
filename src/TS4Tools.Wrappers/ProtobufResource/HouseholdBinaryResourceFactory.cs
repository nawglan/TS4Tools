using TS4Tools.Resources;

namespace TS4Tools.Wrappers.ProtobufResource;

/// <summary>
/// Factory for creating household template (<c>HHBN</c>) resources.
/// Source: legacy s4pi registers no handler for type 0xB3C438F0; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 195. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(HouseholdBinaryResource.TypeId)]
public sealed class HouseholdBinaryResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new HouseholdBinaryResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new HouseholdBinaryResource(key, ReadOnlyMemory<byte>.Empty);
}
