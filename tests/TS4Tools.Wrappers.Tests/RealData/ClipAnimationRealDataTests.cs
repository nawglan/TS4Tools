// Source: no legacy counterpart (see ClipValueCodec.cs).

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// A game clip and the copy that Sims 4 Studio wrote store different numbers for the same movement. Both must decode to the
/// same values, so a decoder with a wrong offset, scale or bit layout fails here. Skipped when the game or the sample
/// file is absent.
/// </summary>
[Trait("Category", "RealData")]
public class ClipAnimationRealDataTests
{
    private const uint ClipType = 0x6B20C4F3;
    private const ulong AdultRigInstance = 0xD057FCC534C1BCBB;
    private static readonly string[] EyelidBones = ["b__L_LoLid__", "b__R_LoLid__", "b__L_UpLid__", "b__R_UpLid__"];

    public static TheoryData<ulong, ulong> Pairs => new()
    {
        { 0x2200D68D84C323C0, 0x6CE1BB6113D60924 },   // dance
        { 0x09FD43436D5E0B95, 0x6CE1BB6113D60927 },   // walk
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public async Task GameClipAndStudioCopy_DecodeToTheSameValues(ulong gameInstance, ulong studioInstance)
    {
        var gamePath = RealDataCorpus.GamePath("Data/Client/ClientFullBuild0.package");
        var studioPath = S4sSamples.Path("tmp3.package");
        Assert.SkipUnless(File.Exists(gamePath), "ClientFullBuild0.package not found");
        Assert.SkipUnless(studioPath is not null, "tmp3.package not found");

        await using var game = await DbpfPackage.OpenAsync(gamePath);
        await using var studio = await DbpfPackage.OpenAsync(studioPath!);

        var rigEntry = game.Find(new ResourceKey(RigResource.TypeId, 0, AdultRigInstance));
        rigEntry.Should().NotBeNull();
        var rig = new RigResource(rigEntry!.Key, (await game.GetResourceDataAsync(rigEntry)).ToArray());
        var gameClip = await LoadClip(game, gameInstance);
        var studioClip = await LoadClip(studio, studioInstance);

        var a = ClipAnimation.FromClip(gameClip, rig);
        var b = ClipAnimation.FromClip(studioClip, rig);

        int compared = 0;
        int ticks = Math.Min(a.TickCount, b.TickCount);
        foreach (var ta in a.Tracks)
        {
            var tb = b.Tracks.FirstOrDefault(t => t.Bone == ta.Bone);
            if (tb is null)
                continue;
            string name = a.Bones[ta.Bone].Name;
            if (ta.Translation is not null && tb.Translation is not null)
            {
                compared++;
                for (int tick = 0; tick < ticks; tick++)
                {
                    var (x1, y1, z1) = a.TranslationAt(ta.Bone, tick);
                    var (x2, y2, z2) = b.TranslationAt(ta.Bone, tick);
                    x1.Should().BeApproximately(x2, 0.002f, $"{name} translation X at tick {tick}");
                    y1.Should().BeApproximately(y2, 0.002f, $"{name} translation Y at tick {tick}");
                    z1.Should().BeApproximately(z2, 0.002f, $"{name} translation Z at tick {tick}");
                }
            }

            if (ta.Rotation is not null && tb.Rotation is not null && !EyelidBones.Contains(name))
            {
                compared++;
                for (int tick = 0; tick < ticks; tick++)
                {
                    var (x1, y1, z1, w1) = a.RotationAt(ta.Bone, tick);
                    var (x2, y2, z2, w2) = b.RotationAt(ta.Bone, tick);
                    float sign = x1 * x2 + y1 * y2 + z1 * z2 + w1 * w2 < 0 ? -1f : 1f;
                    x1.Should().BeApproximately(sign * x2, 0.002f, $"{name} rotation X at tick {tick}");
                    y1.Should().BeApproximately(sign * y2, 0.002f, $"{name} rotation Y at tick {tick}");
                    z1.Should().BeApproximately(sign * z2, 0.002f, $"{name} rotation Z at tick {tick}");
                    w1.Should().BeApproximately(sign * w2, 0.002f, $"{name} rotation W at tick {tick}");
                }
            }
        }

        compared.Should().BeGreaterThanOrEqualTo(120);
    }

    private static async Task<ClipResource> LoadClip(DbpfPackage package, ulong instance)
    {
        var entry = package.FindAll(e => e.Key.ResourceType == ClipType && e.Key.Instance == instance).SingleOrDefault();
        entry.Should().NotBeNull($"clip {instance:X16} is in the package");
        return new ClipResource(entry!.Key, (await package.GetResourceDataAsync(entry)).ToArray());
    }
}
