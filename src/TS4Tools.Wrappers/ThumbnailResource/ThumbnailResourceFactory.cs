namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating ThumbnailResource instances.
/// Handles JFIF+ALFA format thumbnails used for visual previews.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs lines 329-335
/// <para>The first nine types are the legacy ThumbnailResourceHandler list. 0x8E71065D, 0xA1FF2FC4, 0xAB19BCBA,
/// 0xB67673A2 and 0xBD491726 are newer game thumbnail types with no legacy handler. Only 0xA1FF2FC4 is listed
/// (as THUM) in legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt; the other four have no legacy
/// entry at all and are claimed on game data alone: every sample in the game's thumbnails.package files is JFIF
/// with an ALFA alpha-PNG block, i.e. the same payload.</para>
/// </remarks>
[ResourceHandler(0x0D338A3A)]
[ResourceHandler(0x16CCF748)]
[ResourceHandler(0x3BD45407)]
[ResourceHandler(0x3C1AF1F2)]
[ResourceHandler(0x3C2A8647)]
[ResourceHandler(0x5B282D45)]
[ResourceHandler(0x8E71065D)]
[ResourceHandler(0xA1FF2FC4)]
[ResourceHandler(0xAB19BCBA)]
[ResourceHandler(0xB67673A2)]
[ResourceHandler(0xBD491726)]
[ResourceHandler(0xCD9DE247)]
[ResourceHandler(0xE18CAEE2)]
[ResourceHandler(0xE254AE6E)]
public sealed class ThumbnailResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new ThumbnailResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new ThumbnailResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
