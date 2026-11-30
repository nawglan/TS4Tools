using TS4Tools.Resources;

namespace TS4Tools.Wrappers.PickleResource;

/// <summary>
/// Factory for creating versioned Python pickle resources (types 0x1C99B344, 0xE2249422, 0x346CB93E).
/// Source: legacy s4pi registers no handler for these types; 0x1C99B344 and 0xE2249422 are only named in
/// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt lines 64 (ANCH) and 245 (UNKN), and
/// 0x346CB93E is not named anywhere in legacy. The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/MiscellaneousResource/WorldColorTimelineResource.cs lines 563-569.
/// </summary>
[ResourceHandler(PythonPickleResource.AnchTypeId)]
[ResourceHandler(PythonPickleResource.E2249422TypeId)]
[ResourceHandler(PythonPickleResource.Type346CB93EId)]
public sealed class PythonPickleResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new PythonPickleResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new PythonPickleResource(key, ReadOnlyMemory<byte>.Empty);
}
