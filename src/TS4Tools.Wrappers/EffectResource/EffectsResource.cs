// Source: legacy s4pi has no wrapper for type 0x1B192049 and legacy_references/Sims4Tools/s4pi Extras/Extensions/
// Extensions.txt does not name it (its line 256 names the merged library 0xEA5118B0 as _SWB). The layout comes from a
// survey of all 12,213 resources of the type in the game install (see SwarmContainerResource). No code was copied from
// another project.
using TS4Tools.Resources;

namespace TS4Tools.Wrappers;

/// <summary>
/// One split visual effects file (extension <c>.swb2</c>): a Swarm container with a leading format byte that holds 1
/// or more visual effects and the components they use. The game loads it by effect id through
/// <see cref="EffectsIndexResource"/>; its instance is the id of its first visual effect.
/// Type ID: 0x1B192049 (group 0x0051185B in the game)
/// </summary>
/// <remarks>
/// <para>Source: legacy s4pi has no wrapper and Extensions.txt does not list the type. The layout comes from a survey
/// of all 12,213 resources of the type in <c>Data/Client/ClientDeltaBuild0.package</c> (1 to 754 visual effects each),
/// all parsed byte-exactly.</para>
/// <code>
/// uint8   format byte (2)
/// ...     the Swarm container of <see cref="SwarmContainerResource"/>
/// </code>
/// <para>A format byte other than 2 is refused. See <see cref="SwarmContainerResource"/> for the rest of the layout and
/// for what is refused.</para>
/// </remarks>
public sealed class EffectsResource : SwarmContainerResource
{
    /// <summary>Type ID for split visual effects files.</summary>
    public const uint TypeId = 0x1B192049;

    /// <summary>The format byte that starts every resource of this type in game data.</summary>
    public const byte SupportedFormatVersion = 2;

    /// <inheritdoc/>
    public EffectsResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data) { }

    /// <inheritdoc/>
    protected override string Name => "Visual effects";

    /// <summary>The leading format byte (2); 0 when empty.</summary>
    public byte FormatVersion { get; private set; }

    private protected override int ReadPrefix(ReadOnlySpan<byte> data)
    {
        // data is never empty here: TypedResource does not parse empty data.
        byte format = data[0];
        if (format != SupportedFormatVersion)
            throw new UnsupportedResourceVersionException($"{Name} format byte", format, SupportedFormatVersion,
                $"{Name}: format byte {format} has no verified layout (game data has only {SupportedFormatVersion})");
        FormatVersion = format;
        return 1;
    }
}
