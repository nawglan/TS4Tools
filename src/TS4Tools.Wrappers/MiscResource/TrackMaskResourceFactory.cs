// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/TrackMask.cs lines 160-166 (legacy registers TkMk
// only as an RCOL block; this factory handles the standalone layout the game uses, see TrackMaskResource).

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating TrackMaskResource instances.
/// </summary>
[ResourceHandler(TrackMaskResource.TypeId)]
public sealed class TrackMaskResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new TrackMaskResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new TrackMaskResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
