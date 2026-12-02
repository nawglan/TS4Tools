// Source: legacy s4pi has no wrapper for 0xD33C281E (s4pi Extras/Extensions/Extensions.txt line 222 only names it);
// the picture is the JFIF+ALFA layout of legacy_references/Sims4Tools/s4pi Wrappers/ImageResource/ThumbnailResource.cs
// lines 119-123.

using AwesomeAssertions;
using TS4Tools.Package;
using Xunit;

namespace TS4Tools.Wrappers.Tests.RealData;

/// <summary>
/// Real-data checks for blueprint images (<see cref="BlueprintImageResource"/>). The generic harness does not open the
/// packages that hold them, so this test reads every one of them: each must parse, round-trip byte-identically and
/// decode to a JFIF picture with an ALFA PNG, whose size matches the group (300 x 200 for group 0x00000002,
/// 591 x 394 for 0x0000NN03). Skipped when the game is not installed.
/// </summary>
[Trait("Category", "RealData")]
public class BlueprintImageRealDataTests(ITestOutputHelper output)
{
    /// <summary>Every package of the game install that holds the type, relative to the game folder or the packs folder.</summary>
    public static TheoryData<string> Packages => new()
    {
        "Data/Client/ClientDeltaBuild0.package",
        "Delta/EP04/ClientDeltaBuild0.package",
        "Delta/EP20/ClientDeltaBuild0.package",
        "EP02/ClientFullBuild0.package",   // no trailer, Unknown4 set
        "EP03/ClientFullBuild0.package",
        "EP04/ClientFullBuild0.package",
        "EP15/ClientFullBuild0.package",
        "EP20/ClientFullBuild0.package",
        "GP02/ClientFullBuild0.package",
        "GP03/ClientFullBuild0.package",   // Unknown3 1 with a trailer
        "GP05/ClientFullBuild0.package",   // non-zero Unknown1
        "GP11/ClientFullBuild0.package",
        "SP06/ClientFullBuild0.package",
        "SP10/ClientFullBuild0.package",
        "SP16/ClientFullBuild0.package",
        "SP18/ClientFullBuild0.package",
    };

    [Theory]
    [MemberData(nameof(Packages))]
    public async Task BlueprintImages_ParseRoundTripAndDecode(string package)
    {
        var path = RealDataCorpus.GamePath(package);
        Assert.SkipUnless(File.Exists(path), $"{package} not found");

        await using var pkg = await DbpfPackage.OpenAsync(path);
        var entries = pkg.FindAll(e => e.Key.ResourceType == BlueprintImageResource.TypeId).ToList();
        Assert.SkipWhen(entries.Count == 0, $"no blueprint images in {package}");

        int checkedCount = 0;
        var failures = new List<string>();
        foreach (var entry in entries)
        {
            var data = (await pkg.GetResourceDataAsync(entry)).ToArray();
            if (data.Length == 0)
                continue;
            checkedCount++;

            BlueprintImageResource bpi;
            try
            {
                bpi = new BlueprintImageResource(entry.Key, data);
            }
            catch (ResourceFormatException ex)
            {
                failures.Add($"{entry.Key}: {ex.Message}");
                continue;
            }

            if (!bpi.Data.Span.SequenceEqual(data))
                failures.Add($"{entry.Key}: round-trip mismatch");

            var picture = bpi.Picture.Span;
            if (!picture.StartsWith(JfifStart))
                failures.Add($"{entry.Key}: picture does not start with a JFIF header");
            if (!bpi.HasEmbeddedAlpha || !bpi.AlphaPngData.Span.StartsWith(PngSignature))
                failures.Add($"{entry.Key}: no ALFA PNG");
            if (bpi.Trailer.Length is not (0 or 8))
                failures.Add($"{entry.Key}: trailer of {bpi.Trailer.Length} bytes");

            var (width, height) = FrameSize(picture);
            uint group = entry.Key.ResourceGroup;
            bool knownGroup = group == 2 || ((group & 0xFF) == 3 && group <= 0x0503);
            var expected = group == 2 ? (300, 200) : (591, 394);
            if (!knownGroup || (width, height) != expected)
                failures.Add($"{entry.Key}: {width} x {height} picture");
        }

        output.WriteLine($"{package}: {entries.Count} entries, checked {checkedCount}, failures {failures.Count}");
        failures.Should().BeEmpty();
        checkedCount.Should().BeGreaterThan(0);
    }

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>SOI, then the start of a JFIF APP0 segment (length 16, "JFIF", 0).</summary>
    private static ReadOnlySpan<byte> JfifStart => [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00];

    /// <summary>The width and height of the baseline frame header (SOF0), or (0, 0) when there is none.</summary>
    private static (int Width, int Height) FrameSize(ReadOnlySpan<byte> jpeg)
    {
        int pos = 2;
        while (pos + 9 < jpeg.Length && jpeg[pos] == 0xFF)
        {
            byte marker = jpeg[pos + 1];
            if (marker == 0xC0)
                return (BinaryPrimitives.ReadUInt16BigEndian(jpeg[(pos + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(jpeg[(pos + 5)..]));
            if (marker == 0xDA)
                break;
            pos += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg[(pos + 2)..]);
        }

        return (0, 0);
    }
}
