// Source: legacy_references/Sims4Tools/s4pi Wrappers (each entry cites the legacy code that makes byte-identical round-trip impossible)

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Places where the legacy s4pi wrapper itself does not reproduce the original bytes, and the port follows it.
/// </summary>
/// <remarks>
/// Every entry cites the legacy code responsible. An entry here states that the port is faithful and the
/// difference is inherited from legacy - it is not a place to park unexplained failures. Entries are as
/// narrow as possible: <see cref="LegacyRewrite"/> predicts legacy's exact output, and a key list limits an
/// accepted mismatch to the resources it was verified on.
/// </remarks>
internal static class KnownLegacyLimitations
{
    /// <summary>One documented limitation.</summary>
    /// <param name="Reason">Explanation with legacy file/line references.</param>
    /// <param name="Instances">When set, only these instances may mismatch (must still be re-parse stable).</param>
    /// <param name="AcceptParseFailure">Legacy fails to parse these resources too.</param>
    internal sealed record Limitation(string Reason, IReadOnlySet<ulong>? Instances = null, bool AcceptParseFailure = false);

    private static readonly Dictionary<uint, Limitation> Entries = new()
    {
    };

    public static IReadOnlyDictionary<uint, Limitation> All => Entries;

    public static string? Reason(uint resourceType) => Entries.TryGetValue(resourceType, out var r) ? r.Reason : null;

    /// <summary>Whether a re-parse-stable mismatch of this resource is a documented legacy limitation.</summary>
    public static bool AcceptsMismatch(ResourceKey key) =>
        Entries.TryGetValue(key.ResourceType, out var l) && !l.AcceptParseFailure &&
        (l.Instances is null || l.Instances.Contains(key.Instance));

    /// <summary>Whether a parse failure of this type is a documented legacy limitation.</summary>
    public static bool AcceptsParseFailure(uint resourceType) =>
        Entries.TryGetValue(resourceType, out var l) && l.AcceptParseFailure;

    /// <summary>Description of <see cref="LegacyRewrite"/> for the report.</summary>
    public const string LegacyRewriteReason =
        "Fields legacy always recomputes (`LegacyNormalization`; some mod files store another value): " +
        "RCOL chunk index entries - one chunk gets Position = 0x2C + externalCount * 16 and Length = rest of the " +
        "stream (`GenericRCOLResource.cs` lines 84-89; for a BOND in the header layout of TS4 MorphMaker, which " +
        "stores external keys before the delay-load keys, Position = 0x2C + (external keys + delay-load keys) * 16, " +
        "as the MorphMaker writer computes it, `BOND.cs` lines 109-110), several chunks are each padded to 4 bytes and re-indexed " +
        "(UnParse, lines 125-137); STBL header string data length = sum of (string length + 1) " +
        "(`StblResource.cs` lines 144-152, 168-171); RMAP object position and length (`GEOMListResource.cs` lines " +
        "112-117); the TGI offset of a GEOM of version 0x0E or 0x0F, which TS4 MorphMaker writes too small " +
        "(s4pi `GEOM.cs` lines 187-189 and 233, `DependentList.cs` lines 714-727 write it again). The harness applies " +
        "exactly this change to the original before comparing. Legacy also replaces " +
        "a chunk TGI type of 0 with the type for the chunk's tag (lines 90-94) and writes it; TS4Tools infers the " +
        "type in memory but writes the stored 0 back, so every standalone GEOM (all store 0) is byte-identical.";

    /// <summary>
    /// Predicts the output for a resource whose original bytes legacy is known to normalize and the port
    /// follows it, or returns <paramref name="original"/> unchanged (same reference). This is legacy's
    /// normalisation minus the one deliberate difference: legacy also rewrites a stored chunk type of 0, which
    /// TS4Tools does not. The single implementation is <c>TS4Tools.Wrappers.LegacyNormalization</c>.
    /// </summary>
    public static byte[] LegacyRewrite(Type factoryType, byte[] original) =>
        LegacyNormalization.Predict(LegacyNormalization.FamilyOf(factoryType), original);
}
