// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/ClipResource.cs lines 170-277 (CLIP Parse/UnParse,
// whose layout CLHD shares) and S3CLIP.cs lines 55-142 (codec block); the type itself is only named in
// legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt (0xBC4A5044 CLHD .bnry). Legacy has no CLHD wrapper.

namespace TS4Tools.Wrappers;

/// <summary>
/// Animation clip header resource (CLHD). Resource Type: 0xBC4A5044.
/// </summary>
/// <remarks>
/// <para>
/// No legacy wrapper exists; the layout was determined from the game data. A CLHD is a copy of the CLIP
/// (<see cref="ClipResource.TypeId"/>) with the same instance, byte for byte up to the codec length (version, flags,
/// duration, offsets, namespaces, IK slots, events and, from version 17, the post-events value), followed by a reduced
/// S3CLIP codec block. Verified against the installed game (all 174,119 non-empty CLHDs whose CLIP is stored in the same package,
/// or in the sibling ClientDeltaBuild0.package for ClipHeader.package): the prefix is identical in every pair, and the
/// codec block keeps the CLIP's codec header (token, version, flags, tick length, tick count) and names but holds
/// </para>
/// <list type="bullet">
/// <item>no channels and no palette (the common case: 48-byte header followed by the two names), or</item>
/// <item>two of the CLIP's channels (same target, type, sub-target and frame count): orientation and translation of
/// the target hash 0x2AF0A8AE, plus the palette they index. Every channel-bearing header in the game has exactly
/// this pair; that the target is the root bone (i.e. root motion) is inferred, not verified, or</item>
/// <item>nothing (codec length 0; 152 version-16 headers).</item>
/// </list>
/// <para>
/// Because the layout is the CLIP layout, the parsing, fields and byte-identical serialization of
/// <see cref="ClipResource"/> (and <see cref="ClipCodecData"/>) are reused. Versions 14, 16, 17 and 18 occur in the
/// game. Versions up to 14 follow the legacy CLIP layout; 15 and anything above 18 have no verified layout and are
/// refused with <see cref="UnsupportedResourceVersionException"/>.
/// </para>
/// </remarks>
public sealed class ClipHeaderResource : ClipResource
{
    /// <summary>Resource type identifier.</summary>
    public new const uint TypeId = 0xBC4A5044;

    /// <summary>Highest version with a verified layout.</summary>
    public const uint MaxSupportedVersion = 18;

    /// <summary>
    /// Whether <paramref name="version"/> has a known layout: the legacy CLIP versions (up to 14, ClipResource.cs
    /// lines 173-213) and the game-verified 16 (no post-events value), 17 and 18 (post-events value, see
    /// <see cref="ClipResource.PostEventsValueVersion"/>).
    /// </summary>
    public static bool IsSupportedVersion(uint version) => version <= 14 || (version >= 16 && version <= MaxSupportedVersion);

    /// <summary>
    /// Creates a new clip header resource by parsing data.
    /// </summary>
    /// <exception cref="UnsupportedResourceVersionException">The version has no verified layout.</exception>
    public ClipHeaderResource(ResourceKey key, ReadOnlyMemory<byte> data) : base(key, data)
    {
    }

    /// <summary>Creates a clip header for a read of its name; see the internal constructor of <see cref="ClipResource"/>.</summary>
    internal ClipHeaderResource(ResourceKey key, ReadOnlyMemory<byte> data, bool codecStructure) : base(key, data, codecStructure)
    {
    }

    /// <summary>
    /// Whether the codec block keeps any of the clip's channels (false for the common header with no channels).
    /// </summary>
    /// <remarks>
    /// When the codec block was kept as raw bytes (<see cref="ClipCodecData.HasStructuredData"/> is false) no channel
    /// was parsed, so this reports the channel count stored in the codec header, which is then unverified.
    /// </remarks>
    public bool HasChannels => CodecData.HasStructuredData ? CodecData.Channels.Count > 0 : CodecData.ChannelCount > 0;

    /// <inheritdoc/>
    protected override void Parse(ReadOnlySpan<byte> data)
    {
        // Shorter data cannot hold the fixed CLIP header; the base parser keeps it as raw bytes (IsValid = false).
        if (data.Length >= 4)
        {
            uint version = BinaryPrimitives.ReadUInt32LittleEndian(data);
            if (!IsSupportedVersion(version))
                throw new UnsupportedResourceVersionException("CLHD", version, MaxSupportedVersion);
        }

        base.Parse(data);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The version has no verified layout.</exception>
    protected override ReadOnlyMemory<byte> Serialize()
    {
        // Same gate as Parse: a version with no known layout would be written with a neighbouring layout and then
        // refused on the next load. Data kept as raw bytes cannot get here with such a version: Parse has already
        // refused it, and the Version setter refuses edits to unparsed data.
        if (!IsSupportedVersion(Version))
            throw new InvalidOperationException($"CLHD version {Version} has no known layout and cannot be written.");

        return base.Serialize();
    }
}
