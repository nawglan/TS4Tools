// Source: legacy s4pi has no LRLE (0x2BC04EDF) wrapper; the reference is Sims4Studio (see LrleResource.DecodeMipRgba
// remarks). The expected hashes were computed from Sims4Studio's PNG exports of these resources, not from this decoder.

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Checks <see cref="LrleResource.DecodeMipRgba"/> against a reference decoder: mip 0 of two game resources must
/// equal, byte for byte, the PNG that Sims4Studio exports for them. The constants are the SHA-256 of each PNG decoded
/// to straight RGBA (8 bits per channel, rows top to bottom), so no image file is kept in the repository. Skipped when
/// the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class LrleRealDataTests(ITestOutputHelper output)
{
    private const string Package = "Data/Client/ClientDeltaBuild6.package";

    /// <summary>(instance, version, SHA-256 of the Sims4Studio export as RGBA); both are 1024 x 2048, group 0.</summary>
    public static TheoryData<string, string, string> Samples => new()
    {
        { "CC4F406CB33CB2C9", "0", "a1219a0cb916ed7498488b7729016289a6a64bee3418442466cb17854910b328" },
        { "B782B6C14B7B7056", "V002", "e165558dc508b37a90407fa98ef7559f5ae84b03eef6c492c50fce44d55d3e40" },
    };

    [Theory]
    [MemberData(nameof(Samples))]
    public async Task Mip0_MatchesSims4StudioExport(string instance, string version, string expectedSha256)
    {
        var path = Path.Combine(RealDataCorpus.GameDir, Package);
        Assert.SkipUnless(File.Exists(path), $"{Package} not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var key = new ResourceKey(LrleResource.TypeId, 0,
            ulong.Parse(instance, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        var entry = package.Find(key);
        Assert.SkipWhen(entry is null, $"{key} is not in {Package} (game update?)");

        var lrle = new LrleResource(key, await package.GetResourceDataAsync(entry!));
        lrle.Version.Should().Be(version == "0" ? LrleResource.VersionZero : LrleResource.VersionV002);
        lrle.Width.Should().Be(1024);
        lrle.Height.Should().Be(2048);

        var rgba = lrle.DecodeMipRgba(0);
        var hash = Convert.ToHexStringLower(SHA256.HashData(rgba));

        output.WriteLine($"{key}: {lrle.Width}x{lrle.Height} {version}, mip 0 RGBA SHA-256 {hash}");
        hash.Should().Be(expectedSha256);
    }
}
