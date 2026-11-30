// Source: legacy s4pi has no wrapper for type 0xEA5118B0. It is only named in legacy_references/Sims4Tools/s4pi Extras/
// Extensions/Extensions.txt line 256 ("0xEA5118B0  _SWB   .bnry"). The layout comes from a survey of the one resource
// of the type in the game install (see SwarmContainerResource). No code was copied from another project.
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// The merged visual effects library (tag <c>_SWB</c>, extension <c>.swb</c>): one Swarm container that holds every
/// visual effect of the game. It has the layout of <see cref="EffectsResource"/> without the leading format byte.
/// Type ID: 0xEA5118B0 (group 0x0051185B in the game)
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper; Extensions.txt line 256 names the type. The game has two resources with
/// the key <c>EA5118B0:0051185B:6F6664543F71A573</c>. The current one, in <c>ClientDeltaBuild0.package</c> (63,904,125
/// bytes, 33,469 visual effects, sections of up to 36,901 items), parses byte-exactly with the layout of
/// <see cref="SwarmContainerResource"/>. The copy in <c>ClientFullBuild0.package</c> is an older library (5,812,112
/// bytes) that the delta package replaces; its particle section has version 7, a layout that the survey did not
/// verify, so the wrapper refuses it with <see cref="UnsupportedResourceVersionException"/>.</para>
/// <para>The whole resource is validated when it is created, but each item is parsed only when it is read, so the
/// wrapper keeps the original bytes plus one offset per item.</para>
/// </remarks>
public sealed class EffectsLibraryResource : SwarmContainerResource
{
    /// <summary>Type ID for the merged visual effects library.</summary>
    public const uint TypeId = 0xEA5118B0;

    /// <inheritdoc/>
    public EffectsLibraryResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override string Name => "Visual effects library";

    private protected override int ReadPrefix(ReadOnlySpan<byte> data) => 0;
}
