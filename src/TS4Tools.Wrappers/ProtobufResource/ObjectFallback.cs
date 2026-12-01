// Source: no legacy s4pi equivalent. The names come from the game's FileSerialization.proto (the game's
// protocolbuffers/FileSerialization_pb2 module): message ObjectFallbackData { optional uint64 guid = 1;
// optional uint64 fallback_guid = 2; }. Magalog (MagalogResource) and blueprint (BlueprintResource) resources store the
// two values as plain uint64 words, not as protobuf.

namespace TS4Tools.Wrappers;

/// <summary>
/// An object fallback (game <c>ObjectFallbackData</c>, Sims4Studio <c>ObjectFallbacks</c> entry): an object definition
/// instance and the instance that replaces it, for example <c>0x188E4</c> to <c>0xA627</c>. Used by
/// <see cref="MagalogResource.ObjectFallbacks"/> and <see cref="BlueprintResource.ObjectFallbacks"/>.
/// </summary>
/// <param name="Guid"><c>ObjectFallbackData.guid</c> (Sims4Studio <c>From</c>): the object definition that is replaced.</param>
/// <param name="FallbackGuid">
/// <c>ObjectFallbackData.fallback_guid</c> (Sims4Studio <c>To</c>): the object definition used instead.
/// </param>
[SuppressMessage("Naming", "CA1720:Identifiers should not contain type names", Justification = "The name of the protobuf field ObjectFallbackData.guid")]
public readonly record struct ObjectFallback(ulong Guid, ulong FallbackGuid);
