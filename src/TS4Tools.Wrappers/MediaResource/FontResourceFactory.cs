using TS4Tools.Resources;

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// Factory for creating font (<c>_TTF</c>, <c>_OTF</c>) resources.
/// Source: legacy s4pi registers no handler for types 0x276CA4B9 and 0x25796DCA; they are only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt lines 77 (_TTF) and 71 (_OTF). The handler
/// pattern follows legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs
/// lines 563-569.
/// </summary>
[ResourceHandler(FontResource.TtfTypeId)]
[ResourceHandler(FontResource.OtfTypeId)]
public sealed class FontResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new FontResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new FontResource(key, ReadOnlyMemory<byte>.Empty);
}
