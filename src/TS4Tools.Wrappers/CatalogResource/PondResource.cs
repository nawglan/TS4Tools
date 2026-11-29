using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CatalogResource;

/// <summary>
/// Pond catalog entry (Sims4Studio "PondResource"): version 1, the common block, one uint32.
/// Type ID: 0x5003333C
/// </summary>
/// <remarks>
/// Source: legacy s4pi has no wrapper for this type and
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt does not list it; the layout and its legacy
/// models (CFTRResource.cs lines 115-145, CatalogCommon.cs lines 342-441) are described on
/// <see cref="CatalogValueResource"/>.
/// </remarks>
public sealed class PondResource : CatalogValueResource
{
    /// <summary>Type ID for pond catalog entries.</summary>
    public const uint TypeId = 0x5003333C;

    /// <summary>
    /// Creates a new pond resource by parsing data.
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="data">The resource data.</param>
    public PondResource(ResourceKey key, ReadOnlyMemory<byte> data)
        : base(key, data)
    {
    }
}
