using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CombinedTuning;

/// <summary>
/// Factory for creating combined tuning (<c>_XML .bnry</c>) resources.
/// Source: legacy s4pi registers no handler for type 0x62E94D38; it is only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt line 137. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/DataResource/DataResource.cs lines 806-812 (DataResourceHandler).
/// </summary>
[ResourceHandler(CombinedTuningResource.TypeId)]
public sealed class CombinedTuningResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new CombinedTuningResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new CombinedTuningResource(key, ReadOnlyMemory<byte>.Empty);
}
