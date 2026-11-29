// Source: no legacy equivalent. Legacy s4pi has no wrapper for 0x376840D7 (_AVI) or 0x26978421 (_CUR); both are only
// named in legacy_references/Sims4Tools/s4pi Extras/Extensions/Extensions.txt (lines 99 and 76). This shared record
// describes one tagged block of the container formats those wrappers read.

namespace TS4Tools.Wrappers.MediaResource;

/// <summary>
/// One tagged block or chunk of a container (an EA <c>SCxx</c>/<c>MVxx</c> block or a RIFF chunk).
/// </summary>
/// <param name="Tag">The four-character tag.</param>
/// <param name="Offset">Offset of the block's 8-byte header in the resource data.</param>
/// <param name="Size">Size of the block's payload in bytes (without the 8-byte header and any RIFF pad byte).</param>
public readonly record struct MediaBlock(string Tag, int Offset, int Size);
