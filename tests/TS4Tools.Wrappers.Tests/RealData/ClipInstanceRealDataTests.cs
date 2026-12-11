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
    /// <summary>The start of the names of the clips that the game does not store under the hash of their name.</summary>
    private const string AdditivePrefix = "_secondaryMotion_additiveClip_";

    /// <summary>The compression label of a deletion record (Compressor.DeletedRecordCompressionType in
    /// TS4Tools.Core, which is internal).</summary>
    private const ushort DeletionRecordLabel = 0xFFE0;

    /// <summary>
    /// Each clip of the base game full build and of the base game delta build is stored under the first value of
    /// <see cref="AsmDocument.ClipInstancesOf"/> for its name: FNV-64 of the lower-case name, with the top bit as the
    /// hash gives it. The legacy routine gives the instance of a part of the clips only: it clears the top bit of
    /// each hash, and it changes the prefix of a name whose prefix has an actor other than <c>a</c> or <c>o</c>.
    /// A deletion record (an entry with no data and the label <see cref="DeletionRecordLabel"/>, by which a delta
    /// build removes a resource of the full build) is not a clip and is left out. The clips whose name starts
    /// with <see cref="AdditivePrefix"/> are the exception to the rule: the game stores them under another instance.
    /// The test lists them, accepts no other exception, and holds their number for each package. No clip, an
    /// exception or not, is under the second value of <see cref="AsmDocument.ClipInstancesOf"/> when it differs
    /// from the first.
    /// </summary>
    [Theory]
    [InlineData("Data/Client/ClientFullBuild0.package", 0)]
    [InlineData("Data/Client/ClientDeltaBuild0.package", 8)]
    public async Task ClipNames_HaveTheInstanceOfTheGame(string relative, int exceptions)
    {
        var path = RealDataCorpus.GamePath(relative);
        Assert.SkipUnless(File.Exists(path), $"{relative} not found");

        int named = 0, child = 0, topBit = 0, legacy = 0, deleted = 0;
        List<string> wrong = [], additive = [], unparsed = [], underSecond = [];
        await using var package = await DbpfPackage.OpenAsync(path);
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == ClipResource.TypeId))
        {
            // The index says which entry is a deletion record. Empty data of any other entry is an error, and the
            // check for a clip that does not parse reports it below.
            if (entry.CompressionType == DeletionRecordLabel && entry.MemorySize == 0)
            {
                deleted++;
                continue;
            }
            var clip = new ClipResource(entry.Key, await package.GetResourceDataAsync(entry));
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
            var (hash, withTopBit) = AsmDocument.ClipInstancesOf(clip.ClipName);
            if (hash != entry.Key.Instance)
            {
                // One list for each clip, so that a failure names the clip one time, with the text for its case.
                var list = withTopBit == entry.Key.Instance ? underSecond
                    : clip.ClipName.StartsWith(AdditivePrefix, StringComparison.Ordinal) ? additive
                    : wrong;
                list.Add($"{clip.ClipName} {entry.Key.Instance:X16}");
            }
        }

        output.WriteLine($"{relative}: {named} clips, {child} of a child, {topBit} with the top bit set, "
            + $"{legacy} that FNV64CLIP.GetHash finds, {deleted} deletion records");
        output.WriteLine($"{additive.Count} clips under another instance: {string.Join(", ", additive)}");
        unparsed.Should().BeEmpty("ClipResource must parse each clip of the package before this test can read "
            + "its name; a clip here is an error of the clip parser, not of the rule for the instance");
        underSecond.Should().BeEmpty("the game stores no clip under the hash with the top bit set when the hash "
            + "has no top bit. A clip here is a change of the game data: look at the names, then correct the "
            + "summary of AsmDocument.ClipInstancesOf, which says to store a clip under the first value");
        additive.Should().HaveCount(exceptions, "the column is the number of these clips in this package. The "
            + "summary of AsmDocument.ClipInstancesOf and docs/agent-guide.md (Hashing) give their number in the "
            + "whole install. Another number here is a change of the game data: correct the column, count the "
            + "clips of the whole install again, and correct those two texts if that number changed");
        wrong.Should().BeEmpty("each clip of the game is under the hash of its lower-case name. A clip here is a "
            + "change of the game data or an error of the rule: look at the names before you add an exception");
        named.Should().BeGreaterThan(9000);
        child.Should().BeGreaterThan(100, "the rule must hold for an actor that is not 'a'");
        topBit.Should().BeGreaterThan(1000, "the rule must hold for a hash with the top bit set");
        legacy.Should().BeLessThan(named / 2, "the legacy routine gives another value for most clips");
    }
}
