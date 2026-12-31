// Source: no legacy counterpart (test helper). The order is the one of the game's Data/Client/Resource.cfg. The product
// has the rule in GamePackages.InGameOrder (src/TS4Tools.Core/FileTable/GamePackages.cs). This file states the rule a
// second time on purpose, in its own words and for Data/Client only: the tests compare what the commands read with
// what this helper reads, so a change of the product rule that takes another copy of a clip fails a test.

using TS4Tools.Package;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// The copy of a base game resource that the game uses. Data/Client/Resource.cfg gives ClipHeader.package priority -15,
/// ClientDeltaBuild*.package -20 and ClientFullBuild*.package -30: the delta build holds the current copy of a resource
/// whose old copy is still in the full build. Sims 4 Studio reads the current copy too.
/// </summary>
internal static class GameCopies
{
    /// <summary>The package files of Data/Client of the game folder, in the order of the game.</summary>
    public static IReadOnlyList<string> ClientPackages(string gameDir)
    {
        var client = Path.Combine(gameDir, "Data", "Client");
        if (!Directory.Exists(client))
            return [];
        static int Rank(string file)
        {
            var name = Path.GetFileName(file);
            if (name.Equals("ClipHeader.package", StringComparison.OrdinalIgnoreCase))
                return 0;
            if (name.StartsWith("ClientDeltaBuild", StringComparison.OrdinalIgnoreCase))
                return 1;
            return name.StartsWith("ClientFullBuild", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
        }
        return [.. Directory.EnumerateFiles(client, "*.package").OrderBy(Rank).ThenBy(f => f, StringComparer.Ordinal)];
    }

    /// <summary>The data of the copy of <paramref name="key"/> that the game uses, or null when Data/Client has none.</summary>
    public static async Task<byte[]?> ReadAsync(string gameDir, ResourceKey key)
    {
        foreach (var file in ClientPackages(gameDir))
        {
            await using var package = await DbpfPackage.OpenAsync(file, readWrite: false);
            if (package.Find(key) is { } entry)
                return (await package.GetResourceDataAsync(entry)).ToArray();
        }
        return null;
    }
}
