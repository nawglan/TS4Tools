using TS4Tools.Resources;

namespace TS4Tools.Wrappers.CasPartResource;

/// <summary>
/// Factory for creating CAS preset resources.
/// Source: legacy s4pi registers no handler for type 0xEAA32ADD (legacy_references/Sims4Tools/s4pi Extras/Extensions/
/// Extensions.txt line 257 lists it only as UNKN .bnry). The handler pattern follows
/// legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/SkinToneResource.cs lines 426-432.
/// </summary>
[ResourceHandler(CasPresetResource.TypeId)]
public sealed class CasPresetResourceFactory : IResourceFactory
{
    /// <inheritdoc/>
    public IResource Create(ResourceKey key, ReadOnlyMemory<byte> data) => new CasPresetResource(key, data);

    /// <inheritdoc/>
    public IResource CreateEmpty(ResourceKey key) => new CasPresetResource(key, ReadOnlyMemory<byte>.Empty);
}
