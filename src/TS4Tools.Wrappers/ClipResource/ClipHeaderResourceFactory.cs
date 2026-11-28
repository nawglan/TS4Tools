// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/ClipResourceHandler.cs lines 25-31 (the CLIP
// handler this mirrors; legacy registers no handler for 0xBC4A5044, which s4pi Extras/Extensions/Extensions.txt only names).

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating ClipHeaderResource instances.
/// </summary>
[ResourceHandler(ClipHeaderResource.TypeId)]
public sealed class ClipHeaderResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new ClipHeaderResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new ClipHeaderResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
