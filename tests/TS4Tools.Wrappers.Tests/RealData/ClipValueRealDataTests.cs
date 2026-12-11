// Source: no legacy counterpart (see ClipValueCodec.cs).

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>Every bone channel of every game clip must decode to finite values, in tick order, with unit rotations.</summary>
[Trait("Category", "RealData")]
public class ClipValueRealDataTests(ITestOutputHelper output)
{
    [Fact]
    public async Task AllBoneChannels_Decode()
    {
        var path = RealDataCorpus.GamePath("Data/Client/ClientFullBuild0.package");
        Assert.SkipUnless(File.Exists(path), "ClientFullBuild0.package not found");

        await using var package = await DbpfPackage.OpenAsync(path);
        var failures = new List<string>();
        var undecodable = new Dictionary<ClipChannelType, int>();
        int clips = 0, channels = 0;
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == ClipResource.TypeId).ToList())
        {
            var data = (await package.GetResourceDataAsync(entry)).ToArray();
            if (data.Length == 0)
                continue;
            var codec = new ClipResource(entry.Key, data).CodecData;
            clips++;
            foreach (var ch in codec.Channels)
            {
                bool rotation = ch.SubTarget == ClipSubTargetType.Orientation;
                if (!rotation && ch.SubTarget is not (ClipSubTargetType.Translation or ClipSubTargetType.Scale))
                    continue;
                channels++;
                if (!ClipValueCodec.CanDecode(ch.ChannelType))
                {
                    undecodable[ch.ChannelType] = undecodable.GetValueOrDefault(ch.ChannelType) + 1;
                    continue;
                }
                try
                {
                    var keys = ClipValueCodec.Decode(ch, codec.F1Palette);
                    if (keys[0].Tick != 0)
                        failures.Add($"{entry.Key} {ch.Target:X8}: first key at tick {keys[0].Tick}");
                    for (int i = 0; i < keys.Length; i++)
                    {
                        var k = keys[i];
                        if (!float.IsFinite(k.X) || !float.IsFinite(k.Y) || !float.IsFinite(k.Z) || !float.IsFinite(k.W))
                            failures.Add($"{entry.Key} {ch.Target:X8}: non-finite value at key {i}");
                        if (i > 0 && k.Tick <= keys[i - 1].Tick)
                            failures.Add($"{entry.Key} {ch.Target:X8}: ticks not ascending at key {i}");
                        // ClipAnimation.FromClip leaves such a key out (KeysAfterEnd); the game has none.
                        if (k.Tick >= codec.NumTicks)
                            failures.Add($"{entry.Key} {ch.Target:X8}: key {i} at tick {k.Tick}, at or after the {codec.NumTicks} ticks of the clip");
                        if (rotation)
                        {
                            double len = Math.Sqrt((double)k.X * k.X + (double)k.Y * k.Y + (double)k.Z * k.Z + (double)k.W * k.W);
                            if (Math.Abs(len - 1) > 1e-3)
                                failures.Add($"{entry.Key} {ch.Target:X8}: rotation length {len:F5} at key {i}");
                        }
                    }
                }
                catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
                {
                    failures.Add($"{entry.Key} {ch.Target:X8}: {ex.Message}");
                }
            }
        }

        output.WriteLine($"{clips} clips, {channels} bone channels, undecodable: {string.Join(", ", undecodable.Select(p => $"{p.Key}={p.Value}"))}, failures {failures.Count}");
        foreach (var f in failures.Take(20))
            output.WriteLine(f);
        undecodable.Should().BeEmpty();
        failures.Should().BeEmpty();
    }
}
