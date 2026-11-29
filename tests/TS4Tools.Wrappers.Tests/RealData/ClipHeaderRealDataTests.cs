// Source: legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/ClipResource.cs lines 170-277 (the CLIP layout that
// CLHD shares); CLHD itself has no legacy wrapper (s4pi Extras/Extensions/Extensions.txt only names 0xBC4A5044).

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;
using Xunit.Abstractions;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Real-data checks for CLHD beyond the generic round-trip of <see cref="RealDataValidationTests"/>: a CLIP-layout
/// resource that fails to parse is kept as raw bytes and still round-trips, so here every sampled header must also
/// parse (<see cref="ClipResource.IsValid"/>, structured codec block) and match the CLIP of the same instance up to the
/// codec length. Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class ClipHeaderRealDataTests(ITestOutputHelper output)
{
    /// <summary>(CLHD package, package holding the CLIPs of the same instances), relative to the game folder.</summary>
    public static TheoryData<string, string> Packages => new()
    {
        { "Data/Client/ClipHeader.package", "Data/Client/ClientDeltaBuild0.package" },         // base game, version 18
        { "Data/Client/ClientFullBuild0.package", "Data/Client/ClientFullBuild0.package" },     // base game, version 14
        { "Delta/EP01/ClipHeader.package", "Delta/EP01/ClientDeltaBuild0.package" },           // expansion delta
        { "GP12/ClientFullBuild0.package", "GP12/ClientFullBuild0.package" },                   // game pack, version 17
    };

    [SkippableTheory]
    [MemberData(nameof(Packages))]
    public async Task ClipHeaders_ParseAndMatchTheirClip(string clhdPackage, string clipPackage)
    {
        var clhdPath = Path.Combine(RealDataCorpus.GameDir, clhdPackage);
        var clipPath = Path.Combine(RealDataCorpus.GameDir, clipPackage);
        Skip.IfNot(File.Exists(clhdPath) && File.Exists(clipPath), $"{clhdPackage} / {clipPackage} not found");

        await using var headers = await DbpfPackage.OpenAsync(clhdPath);
        await using var clips = clipPath == clhdPath ? null : await DbpfPackage.OpenAsync(clipPath);
        var clipSource = clips ?? headers;

        var entries = headers.FindAll(e => e.Key.ResourceType == ClipHeaderResource.TypeId).ToList();
        Skip.If(entries.Count == 0, $"no CLHD in {clhdPackage}");
        int cap = RealDataCorpus.Cap;
        var sample = entries.Count <= cap
            ? entries
            : Enumerable.Range(0, cap).Select(i => entries[(int)(i * ((double)entries.Count / cap))]).ToList();

        int checkedCount = 0, paired = 0;
        var failures = new List<string>();
        foreach (var entry in sample)
        {
            var data = (await headers.GetResourceDataAsync(entry)).ToArray();
            if (data.Length == 0)
                continue;
            checkedCount++;

            var clhd = new ClipHeaderResource(entry.Key, data);
            if (!clhd.IsValid || (clhd.CodecData.RawData.Length > 0 && !clhd.CodecData.HasStructuredData))
            {
                failures.Add($"{entry.Key}: v{clhd.Version} did not parse (IsValid {clhd.IsValid}, codec structured {clhd.CodecData.HasStructuredData})");
                continue;
            }

            if (!clhd.Data.Span.SequenceEqual(data))
                failures.Add($"{entry.Key}: round-trip mismatch");

            var clipEntry = clipSource.Find(ClipResource.TypeId, entry.Key.ResourceGroup, entry.Key.Instance);
            if (clipEntry is null)
                continue;
            var clipData = (await clipSource.GetResourceDataAsync(clipEntry)).ToArray();
            if (clipData.Length == 0)
                continue;
            paired++;

            // The generic harness accepts a CLIP kept as raw bytes, so check here that the paired CLIP itself parses
            // (this is what covers the version-17 clips of GP12).
            var clip = new ClipResource(clipEntry.Key, clipData);
            if (!clip.IsValid || (clip.CodecData.RawData.Length > 0 && !clip.CodecData.HasStructuredData))
                failures.Add($"{clipEntry.Key}: CLIP v{clip.Version} did not parse (IsValid {clip.IsValid}, codec structured {clip.CodecData.HasStructuredData})");

            // Everything before the codec length is the CLIP's own bytes.
            int prefix = data.Length - clhd.CodecData.RawData.Length - 4;
            if (prefix > clipData.Length || !data.AsSpan(0, prefix).SequenceEqual(clipData.AsSpan(0, prefix)))
                failures.Add($"{entry.Key}: header differs from its CLIP before the codec block");
        }

        output.WriteLine($"{clhdPackage}: {entries.Count} CLHD, checked {checkedCount}, paired with a CLIP {paired}, failures {failures.Count}");
        failures.Should().BeEmpty();
        paired.Should().BeGreaterThan(0, "the sampled headers have CLIPs of the same instance");
    }
}
