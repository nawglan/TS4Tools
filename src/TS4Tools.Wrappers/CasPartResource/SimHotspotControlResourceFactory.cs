using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Factory for creating sim hotspot control resources.
/// Source: legacy s4pi registers no handler for type 0x8B18FF6E (legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 163 lists it only as UNKN .bnry). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SkinToneResource.cs lines 426-432.
/// </summary>
[ResourceHandler(SimHotspotControlResource.TypeId)]
public sealed class SimHotspotControlResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new SimHotspotControlResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new SimHotspotControlResource(key, ReadOnlyMemory<byte>.Empty);
}
