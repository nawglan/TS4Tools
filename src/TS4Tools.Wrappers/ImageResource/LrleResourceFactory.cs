using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// Factory for creating LRLE image resources.
/// Source: legacy_references/TS4MorphMaker/src/LRLE.cs lines 18-91 (the wrapper that MorphMaker has for the type).
/// Legacy s4pi registers no handler for type 0x2BC04EDF, and neither
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt nor
/// legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ImageResources.txt lists it; the handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/RLEResource.cs lines 940-946.
/// </summary>
/// <remarks>
/// All game resources of this type start with <c>LRLE</c>, but mods also store DXT5-based RLE2 textures (the format
/// of legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/RLEResource.cs) under this type id. Data that starts
/// with the <c>DXT5</c> FourCC is therefore handed to <see cref="RleResource"/>, so such resources stay readable
/// and round-trip instead of being refused for a wrong magic.
/// </remarks>
[ResourceHandler(LrleResource.TypeId)]
public sealed class LrleResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        // Mods put RLE2/RLES (DXT5) textures under the LRLE type id; route those to the RLE wrapper.
        if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data.Span) == RleResource.FourCcDxt5)
            return new RleResource(key, data);

        return new LrleResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new LrleResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
