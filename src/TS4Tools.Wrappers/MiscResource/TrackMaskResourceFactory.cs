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
        // Legacy registers this type as an RCOL (TrackMask.cs lines 160-166). The game stores the standalone
        // layout, recognised by its magic; anything else is handed to the RCOL wrapper as legacy would, so a
        // resource in the RCOL form (TrackMaskBlock) still opens.
        if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data.Span) != TrackMaskResource.Magic)
            return new RcolResource(key, data);

        return new TrackMaskResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new TrackMaskResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
