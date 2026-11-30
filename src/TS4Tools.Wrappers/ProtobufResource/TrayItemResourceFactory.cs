using TS4Tools.Resources;

namespace TS4Tools.Wrappers.ProtobufResource;

/// <summary>
/// Factory for creating tray item metadata (<c>TRAY</c>) resources.
/// Source: legacy s4pi registers no handler for type 0x2A8A5E22; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 79. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(TrayItemResource.TypeId)]
public sealed class TrayItemResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new TrayItemResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new TrayItemResource(key, ReadOnlyMemory<byte>.Empty);
}
