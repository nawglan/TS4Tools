using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Factory for creating sculpt (SCLP) resources.
/// Source: legacy s4pi registers no handler for type 0x9D1AB874 (Extensions.txt does not list it). TS4 MorphMaker
/// names it Sculpt (legacy_references/TS4MorphMaker/src/Enums.cs line 247). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(SculptResource.TypeId)]
public sealed class SculptResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new SculptResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new SculptResource(key, ReadOnlyMemory<byte>.Empty);
}
