// Source: legacy_references/Sims4Tools/CS System Classes/FNVHash.cs lines 161-198 (FNV64CLIP.GetHash, the s4pe rule for
// the instance of a clip name). Planned difference from legacy: the game does not use that rule. This file is the
// evidence: it reads the names and the instances of the clips of a game install.

using AwesomeAssertions;
using TS4Tools.Package;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// The rule that turns a clip name into an instance, against the game. Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class ClipInstanceRealDataTests(ITestOutputHelper output)
{
    /// <summary>
    /// Each clip of the base game full build and of the base game delta build is stored under the first value of
    /// <see cref="AsmDocument.ClipInstancesOf"/> for its name: FNV-64 of the lower-case name, with the top bit as the
    /// hash gives it. The legacy routine gives the instance of a part of the clips only: it clears the top bit of
    /// each hash, and it changes the prefix of a name whose prefix has an actor other than <c>a</c> or <c>o</c>.
    /// An entry with no data is not a clip and is left out: the delta build has some. The clips whose name starts
    /// with <see cref="AdditivePrefix"/> are the exception to the rule: the game stores them under another instance.
    /// The test lists them and accepts no other exception.
    /// </summary>
    /// <summary>The start of the names of the clips that the game does not store under the hash of their name.</summary>
    private const string AdditivePrefix = "_secondaryMotion_additiveClip_";

    [Theory]
    [InlineData("Data/Client/ClientFullBuild0.package")]
    [InlineData("Data/Client/ClientDeltaBuild0.package")]
    public async Task ClipNames_HaveTheInstanceOfTheGame(string relative)
    {
        var path = RealDataCorpus.GamePath(relative);
        Assert.SkipUnless(File.Exists(path), $"{relative} not found");

        int named = 0, child = 0, topBit = 0, legacy = 0, empty = 0;
        List<string> wrong = [], additive = [], unparsed = [];
        await using var package = await DbpfPackage.OpenAsync(path);
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == ClipResource.TypeId))
        {
            var data = await package.GetResourceDataAsync(entry);
            if (data.Length == 0)
            {
                empty++;
                continue;
            }
            var clip = new ClipResource(entry.Key, data);
            if (!clip.IsValid)
            {
                // A clip that does not parse can have no name or a part of its data only, so the test does not
                // read the rule from it. It is an error of the clip parser (ClipResource), not of the rule, and
                // the test fails for it: a clip that is left out with no report makes the test weaker.
                unparsed.Add(entry.Key.ToString());
                continue;
            }
            named++;
            if (clip.ClipName.StartsWith("c_", StringComparison.Ordinal))
                child++;
            if (entry.Key.Instance >> 63 != 0)
                topBit++;
            if (FNV64CLIP.GetHash(clip.ClipName) == entry.Key.Instance)
                legacy++;
            if (AsmDocument.ClipInstancesOf(clip.ClipName).Hash != entry.Key.Instance)
            {
                var known = clip.ClipName.StartsWith(AdditivePrefix, StringComparison.Ordinal);
                (known ? additive : wrong).Add($"{clip.ClipName} {entry.Key.Instance:X16}");
            }
        }

        output.WriteLine($"{relative}: {named} clips, {child} of a child, {topBit} with the top bit set, "
            + $"{legacy} that FNV64CLIP.GetHash finds, {empty} entries with no data");
        output.WriteLine($"{additive.Count} clips under another instance: {string.Join(", ", additive)}");
        unparsed.Should().BeEmpty("ClipResource must parse each clip of the package before this test can read "
            + "its name; a clip here is an error of the clip parser, not of the rule for the instance");
        wrong.Should().BeEmpty();
        named.Should().BeGreaterThan(9000);
        child.Should().BeGreaterThan(100, "the rule must hold for an actor that is not 'a'");
        topBit.Should().BeGreaterThan(1000, "the rule must hold for a hash with the top bit set");
        legacy.Should().BeLessThan(named / 2, "the legacy routine gives another value for most clips");
    }
}
