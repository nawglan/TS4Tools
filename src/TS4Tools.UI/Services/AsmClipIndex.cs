// Source: legacy_references/Sims4Tools/s4pi Wrappers/TextResource/TextResources.txt line 4 (0x02D5DF13 "JAZZ tuning")
// Legacy has no counterpart for this file: it answers whether a clip named by a state machine exists.

using TS4Tools.Wrappers;
using TS4Tools.Wrappers.Hashing;

namespace TS4Tools.UI.Services;

/// <summary>Where a clip was found.</summary>
public enum AsmClipSource
{
    /// <summary>The clip is in neither place.</summary>
    NotFound,

    /// <summary>The clip is in the open package.</summary>
    Package,

    /// <summary>The clip is in a package of the installed game.</summary>
    Game,
}

/// <summary>The clips of the open package and, when it was scanned, of the installed game.</summary>
public sealed class AsmClipIndex
{
    private const ulong TopBit = 0x8000_0000_0000_0000UL;

    private readonly HashSet<ulong> _package;
    private readonly IReadOnlyDictionary<ulong, string>? _game;

    /// <summary>Creates an index over clip instances of the package and, if scanned, of the game.</summary>
    public AsmClipIndex(IEnumerable<ulong> packageClips, IReadOnlyDictionary<ulong, string>? gameClips = null)
    {
        ArgumentNullException.ThrowIfNull(packageClips);
        _package = [.. packageClips];
        _game = gameClips;
    }

    /// <summary>True when the game was scanned (even if it holds no clip).</summary>
    public bool GameChecked => _game is not null;

    /// <summary>
    /// Finds a clip by name. The package wins over the game. The pack label is set for the game only.
    /// </summary>
    public (AsmClipSource Source, string? Pack) Find(string clipName)
    {
        ulong hash = FnvHash.Fnv64Lower(clipName);
        ulong top = hash | TopBit;
        if (_package.Contains(hash) || _package.Contains(top)) return (AsmClipSource.Package, null);
        if (_game is not null)
        {
            if (_game.TryGetValue(hash, out var pack) || _game.TryGetValue(top, out pack))
                return (AsmClipSource.Game, pack);
        }
        return (AsmClipSource.NotFound, null);
    }

    /// <summary>Gives an index with the same package clips and the given game clips.</summary>
    public AsmClipIndex WithGame(IReadOnlyDictionary<ulong, string>? gameClips) => new(_package, gameClips);

    /// <summary>The instances of the keys that are clips.</summary>
    public static IEnumerable<ulong> ClipInstances(IEnumerable<ResourceKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        return keys.Where(k => k.ResourceType == AsmDocument.ClipTypeId).Select(k => k.Instance);
    }
}
