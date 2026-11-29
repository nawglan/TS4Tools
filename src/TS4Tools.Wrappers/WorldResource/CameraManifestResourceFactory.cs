using TS4Tools.Resources;

namespace TS4Tools.Wrappers.WorldResource;

/// <summary>
/// Factory for creating 0x656322B7 camera manifest resources (Sims4Studio "CameraManifestResource").
/// Source: legacy s4pi registers no handler for type 0x656322B7; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(CameraManifestResource.TypeId)]
public sealed class CameraManifestResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new CameraManifestResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new CameraManifestResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
