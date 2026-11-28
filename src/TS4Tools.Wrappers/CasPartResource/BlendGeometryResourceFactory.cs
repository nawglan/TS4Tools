using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Factory for creating blend geometry (BGEO) resources.
/// Source: legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 40 (type 0x067CAA11 = BGEO).
/// Legacy registers no handler for this type (the "BlendGeometryResource" handler comment in
/// legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/BoneResource.cs lines 324-333 sits on the BONE
/// handler); the handler pattern follows that file and DeformerMapResource.cs lines 518-525.
/// </summary>
[ResourceHandler(BlendGeometryResource.TypeId)]
public sealed class BlendGeometryResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new BlendGeometryResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new BlendGeometryResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
