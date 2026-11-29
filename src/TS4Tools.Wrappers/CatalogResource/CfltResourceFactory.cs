using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Factory for creating CFLT (Catalog Floor Trim) resources.
/// Source: CFLTResource.cs lines 167-173
/// </summary>
/// <remarks>
/// Also claims <see cref="PlatformTrimType"/>, which legacy does not handle: the game's platform trim resources
/// (Sims4Studio "PlatformResource") have the CFLT layout field for field.
/// </remarks>
[ResourceHandler(0x84C23219)]
[ResourceHandler(PlatformTrimType)]
public sealed class CfltResourceFactory : IResourceFactory
{
    /// <summary>
    /// Platform trim (Sims4Studio "PlatformResource"). No legacy handler; same layout as CFLT.
    /// </summary>
    public const uint PlatformTrimType = 0x99C07284;

    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data)
    {
        return new CfltResource(key, data);
    }

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key)
    {
        return new CfltResource(key, ReadOnlyMemory<byte>.Empty);
    }
}
